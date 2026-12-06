#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The far-view layer is drawn with the real ground material (same shader, same layer textures, same lighting), so zoomed out looks exactly
// like zoomed in. Only the splat map differs: the tiles' signed-distance splats stitched into one texture per super-chunk.
public static class TerrainStrategicGroundProxy
{
    private const string GroundShaderName = "Painted/Ground";
    private const string SplatMapProperty = "_SplatMap";
    private const string SplatBoundsProperty = "_SplatBounds";
    private const string RoadSignedDistanceProperty = "_RoadSdfMap";
    private const string StrategicProxyProperty = "_StrategicProxy";
    private const int MaximumBiomeMaskPixels = 512;
    private static readonly Rect FlippedSourceRect = new Rect(0f, 1f, 1f, -1f);

    public static Dictionary<Vector2Int, TerrainTile> CollectTilesOfOpenScene()
    {
        Dictionary<Vector2Int, TerrainTile> tiles = new Dictionary<Vector2Int, TerrainTile>();
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
        {
            tiles[tile.tileCoordinate] = tile;
        }
        return tiles;
    }

    // The tile nearest the chunk centre that has a real ground material; null when no tile renders with Painted/Ground.
    public static Material FindTemplateGroundMaterial(IReadOnlyDictionary<Vector2Int, TerrainTile> tiles, Vector2 chunkCentreMetres)
    {
        TerrainTile templateTile = FindTemplateTile(tiles, chunkCentreMetres);
        return templateTile != null ? GroundMaterialOf(templateTile) : null;
    }

    public static TerrainTile FindTemplateTile(IReadOnlyDictionary<Vector2Int, TerrainTile> tiles, Vector2 chunkCentreMetres)
    {
        TerrainTile best = null;
        float bestDistance = float.MaxValue;
        foreach (KeyValuePair<Vector2Int, TerrainTile> entry in tiles)
        {
            if (GroundMaterialOf(entry.Value) == null)
            {
                continue;
            }
            float distance = (TerrainTile.CenterOfTile(entry.Key) - chunkCentreMetres).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = entry.Value;
            }
        }
        return best;
    }

    // The ground shader samples _BiomeMask with the splat's world mapping, so a per-chunk mask needs no shader change.
    // Null (and null outs) when the chunk touches no biome other than the reference one.
    public static Texture2D BuildBiomeMaskComposite(TerrainGenerationProfile profile, Vector2 chunkMinMetres, float chunkSizeMetres, int pixelsPerSide, TerrainBiome referenceBiome, out TerrainBiome firstOtherBiome, out TerrainBiome secondOtherBiome)
    {
        int resolution = Mathf.Min(pixelsPerSide, MaximumBiomeMaskPixels);
        Color32[] mask = TerrainBiomeBorderBaker.BuildOtherBiomeMasks(profile.biomes, profile.seed, chunkMinMetres, chunkSizeMetres, resolution, referenceBiome, out firstOtherBiome, out secondOtherBiome);
        if (mask == null || firstOtherBiome == null)
        {
            firstOtherBiome = null;
            secondOtherBiome = null;
            return null;
        }
        Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(mask, resolution, chunkSizeMetres);
        Texture2D composite = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false, true);
        composite.SetPixels32(signedDistanceField);
        composite.wrapMode = TextureWrapMode.Clamp;
        composite.filterMode = FilterMode.Bilinear;
        composite.Apply(false);
        EditorUtility.CompressTexture(composite, TextureFormat.BC7, TextureCompressionQuality.Normal);
        return composite;
    }

    private static Material GroundMaterialOf(TerrainTile tile)
    {
        foreach (MeshRenderer meshRenderer in tile.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material material = meshRenderer.sharedMaterial;
            if (material != null && material.shader != null && material.shader.name == GroundShaderName)
            {
                return material;
            }
        }
        return null;
    }

    // One texel per tile-splat texel, so the stitched splat keeps exactly the painted shapes the tiles have.
    public static int NativeSplatPixelsPerSide(IReadOnlyDictionary<Vector2Int, TerrainTile> tiles, int tilesPerSide, int maximumPixels)
    {
        int tileSplatPixels = 256;
        foreach (KeyValuePair<Vector2Int, TerrainTile> entry in tiles)
        {
            if (entry.Value.splatSignedDistanceField != null)
            {
                tileSplatPixels = entry.Value.splatSignedDistanceField.width;
                break;
            }
        }
        return Mathf.Min(maximumPixels, tilesPerSide * tileSplatPixels);
    }

    // Row 0 is the minimum z, like the tile splats, so the ground shader samples it with the same world-to-uv mapping.
    public static Texture2D BuildSplatComposite(IReadOnlyDictionary<Vector2Int, TerrainTile> tiles, Vector2 chunkMinMetres, float chunkSizeMetres, int pixelsPerSide)
    {
        RenderTexture target = RenderTexture.GetTemporary(pixelsPerSide, pixelsPerSide, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = target;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, pixelsPerSide, 0f, pixelsPerSide);
        GL.Clear(true, true, Color.black);

        // Default DrawTexture alpha-blends, which would darken the distance RGB and mangle the Special1 alpha; BlitCopy has blending off.
        Material straightCopyMaterial = new Material(Shader.Find("Hidden/BlitCopy"));

        float pixelsPerMetre = pixelsPerSide / chunkSizeMetres;
        foreach (KeyValuePair<Vector2Int, TerrainTile> entry in tiles)
        {
            Texture2D splat = entry.Value.splatSignedDistanceField;
            if (splat == null)
            {
                continue;
            }
            Vector4 tileRect = TerrainTile.SplatWorldRectOf(entry.Key);
            Rect pixelRect = new Rect(
                (tileRect.x - chunkMinMetres.x) * pixelsPerMetre, (tileRect.y - chunkMinMetres.y) * pixelsPerMetre,
                tileRect.z * pixelsPerMetre, tileRect.w * pixelsPerMetre);
            if (pixelRect.xMax <= 0f || pixelRect.yMax <= 0f || pixelRect.xMin >= pixelsPerSide || pixelRect.yMin >= pixelsPerSide)
            {
                continue;
            }
            // DrawTexture under a pixel matrix lands each tile upside down in its slot (mirrored north-south, so zoomed out showed
            // different turf shapes than the real tiles); the flipped source rect cancels that.
            Graphics.DrawTexture(pixelRect, splat, FlippedSourceRect, 0, 0, 0, 0, Color.white, straightCopyMaterial);
        }
        GL.PopMatrix();
        Object.DestroyImmediate(straightCopyMaterial);

        Texture2D composite = new Texture2D(pixelsPerSide, pixelsPerSide, TextureFormat.RGBA32, false, true);
        composite.ReadPixels(new Rect(0, 0, pixelsPerSide, pixelsPerSide), 0, 0);
        composite.wrapMode = TextureWrapMode.Clamp;
        composite.filterMode = FilterMode.Bilinear;
        // No mip chain, like the tile splats: averaging signed-distance weights in lower mips turns the painted shapes to mush.
        composite.Apply(false);

        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(target);
        return composite;
    }

    // Roads are a separate signed-distance texture on each tile's ground material, sampled with the splat's world mapping; without this the
    // stand-in kept the template tile's road texture stretched over the whole chunk, so roads vanished (or landed wrong) when zoomed out.
    // Black = no road, which is what a tile without a road texture contributes.
    public static Texture2D BuildRoadSignedDistanceComposite(IReadOnlyDictionary<Vector2Int, TerrainTile> tiles, Vector2 chunkMinMetres, float chunkSizeMetres, int pixelsPerSide)
    {
        RenderTexture target = RenderTexture.GetTemporary(pixelsPerSide, pixelsPerSide, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = target;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, pixelsPerSide, 0f, pixelsPerSide);
        GL.Clear(true, true, Color.clear);
        Material straightCopyMaterial = new Material(Shader.Find("Hidden/BlitCopy"));

        float pixelsPerMetre = pixelsPerSide / chunkSizeMetres;
        foreach (KeyValuePair<Vector2Int, TerrainTile> entry in tiles)
        {
            Material groundMaterial = GroundMaterialOf(entry.Value);
            Texture roadSignedDistance = groundMaterial != null && groundMaterial.HasProperty(RoadSignedDistanceProperty) ? groundMaterial.GetTexture(RoadSignedDistanceProperty) : null;
            if (roadSignedDistance == null)
            {
                continue;
            }
            Vector4 tileRect = TerrainTile.SplatWorldRectOf(entry.Key);
            Rect pixelRect = new Rect(
                (tileRect.x - chunkMinMetres.x) * pixelsPerMetre, (tileRect.y - chunkMinMetres.y) * pixelsPerMetre,
                tileRect.z * pixelsPerMetre, tileRect.w * pixelsPerMetre);
            if (pixelRect.xMax <= 0f || pixelRect.yMax <= 0f || pixelRect.xMin >= pixelsPerSide || pixelRect.yMin >= pixelsPerSide)
            {
                continue;
            }
            Graphics.DrawTexture(pixelRect, roadSignedDistance, FlippedSourceRect, 0, 0, 0, 0, Color.white, straightCopyMaterial);
        }
        GL.PopMatrix();
        Object.DestroyImmediate(straightCopyMaterial);

        Texture2D composite = new Texture2D(pixelsPerSide, pixelsPerSide, TextureFormat.RGBA32, false, true);
        composite.ReadPixels(new Rect(0, 0, pixelsPerSide, pixelsPerSide), 0, 0);
        composite.wrapMode = TextureWrapMode.Clamp;
        composite.filterMode = FilterMode.Bilinear;
        composite.Apply(false);

        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(target);

        // Most chunks have no road; they keep the material's black default instead of carrying an empty texture.
        bool anyRoadTexel = false;
        foreach (Color32 texel in composite.GetPixels32())
        {
            if (texel.r == 0) continue;
            anyRoadTexel = true;
            break;
        }
        if (!anyRoadTexel)
        {
            Object.DestroyImmediate(composite);
            return null;
        }
        // Only the red channel is read; one compressed channel is an eighth of the size of the four-channel copy.
        EditorUtility.CompressTexture(composite, TextureFormat.BC4, TextureCompressionQuality.Normal);
        return composite;
    }

    public static void ConfigureStandInMaterial(Material standIn, Texture2D splatComposite, Texture2D roadSignedDistanceComposite, Vector2 chunkMinMetres, float chunkSizeMetres)
    {
        standIn.SetTexture(RoadSignedDistanceProperty, roadSignedDistanceComposite);
        standIn.SetTexture(SplatMapProperty, splatComposite);
        standIn.SetVector(SplatBoundsProperty, new Vector4(chunkMinMetres.x, chunkMinMetres.y, chunkSizeMetres, chunkSizeMetres));
        standIn.SetFloat(StrategicProxyProperty, 1f);
    }
}
#endif
