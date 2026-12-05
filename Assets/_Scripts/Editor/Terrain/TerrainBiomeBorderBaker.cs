#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// A tile a biome border runs through wears its centre biome's palette; this bakes where the other biome is (a mask) and how each
// ground slot's colour changes there (a ratio per slot), which is all the ground shader needs to draw the second biome.
public static class TerrainBiomeBorderBaker
{
    public const int BiomeMaskResolution = 128;
    const string BiomeBorderShaderKeyword = "_GROUND_BIOME_BORDER";
    const string Special1ShaderKeyword = "_GROUND_SPECIAL1";
    const float LowestColourRatio = 0.25f;
    const float HighestColourRatio = 4f;
    const int AverageColourSamplePixels = 8;

    public static string BiomeMaskPath(Vector2Int coordinate)
    {
        return TerrainTileAssets.FolderOf(coordinate) + "/Tile_" + coordinate.x + "_" + coordinate.y + "_BiomeMask.png";
    }

    // Red where the texel belongs to a biome other than the tile's own. The second biome is the commonest of those:
    // where three biomes meet in one tile, the third is drawn as the second.
    public static Color32[] BuildSecondBiomeMask(IReadOnlyList<TerrainBiome> biomes, int seed, Vector2Int coordinate, int resolution,
        out TerrainBiome tileBiome, out TerrainBiome secondBiome)
    {
        Vector2 tileCentreWorld = new Vector2(coordinate.x * TerrainTile.TileSizeMetres, coordinate.y * TerrainTile.TileSizeMetres);
        tileBiome = TerrainBiomeLookup.BiomeAt(biomes, seed, tileCentreWorld).biome;
        secondBiome = null;

        Color32[] mask = new Color32[resolution * resolution];
        Dictionary<int, int> texelCountPerBiomeIndex = new Dictionary<int, int>();
        float texelSizeMetres = TerrainTile.TileSizeMetres / resolution;
        float minCornerX = tileCentreWorld.x - TerrainTile.TileSizeMetres * 0.5f;
        float minCornerZ = tileCentreWorld.y - TerrainTile.TileSizeMetres * 0.5f;
        for (int texelZ = 0; texelZ < resolution; texelZ++)
        {
            for (int texelX = 0; texelX < resolution; texelX++)
            {
                Vector2 texelWorld = new Vector2(minCornerX + (texelX + 0.5f) * texelSizeMetres, minCornerZ + (texelZ + 0.5f) * texelSizeMetres);
                TerrainBiome biomeHere = TerrainBiomeLookup.BiomeAt(biomes, seed, texelWorld).biome;
                bool isOtherBiome = !ReferenceEquals(biomeHere, tileBiome) && !ReferenceEquals(biomeHere, null);
                mask[texelZ * resolution + texelX] = isOtherBiome ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 0, 255);
                if (!isOtherBiome) continue;

                int biomeIndex = IndexOfBiome(biomes, biomeHere);
                int countSoFar;
                texelCountPerBiomeIndex.TryGetValue(biomeIndex, out countSoFar);
                texelCountPerBiomeIndex[biomeIndex] = countSoFar + 1;
            }
        }

        int highestCount = 0;
        foreach (KeyValuePair<int, int> entry in texelCountPerBiomeIndex)
        {
            if (entry.Value <= highestCount || entry.Key < 0) continue;
            highestCount = entry.Value;
            secondBiome = biomes[entry.Key];
        }
        return mask;
    }

    // Returns true when the tile has a second biome in it. Call after the tile's own palette has been applied to its material.
    public static bool Bake(TerrainTile tile, TerrainGenerationProfile profile)
    {
        MeshRenderer tileRenderer = tile != null ? tile.GetComponent<MeshRenderer>() : null;
        Material groundMaterial = tileRenderer != null ? tileRenderer.sharedMaterial : null;
        if (groundMaterial == null) return false;

        TerrainBiome tileBiome = null;
        TerrainBiome secondBiome = null;
        Color32[] mask = null;
        if (profile != null && profile.biomes != null && profile.biomes.Count > 0)
            mask = BuildSecondBiomeMask(profile.biomes, profile.seed, tile.tileCoordinate, BiomeMaskResolution, out tileBiome, out secondBiome);

        bool hasBorder = secondBiome != null && tileBiome != null && tileBiome.palette != null && secondBiome.palette != null;
        if (!hasBorder)
        {
            groundMaterial.DisableKeyword(BiomeBorderShaderKeyword);
            if (groundMaterial.HasProperty("_GroundBiomeBorder")) groundMaterial.SetFloat("_GroundBiomeBorder", 0f);
            EditorUtility.SetDirty(groundMaterial);
            return false;
        }

        string maskPath = BiomeMaskPath(tile.tileCoordinate);
        Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(mask, BiomeMaskResolution, TerrainTile.TileSizeMetres);
        TerrainSplatCodec.WritePng(maskPath, signedDistanceField, BiomeMaskResolution, true);
        groundMaterial.SetTexture("_BiomeMask", AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));

        TerrainPalette ownPalette = tileBiome.palette;
        TerrainPalette otherPalette = secondBiome.palette;
        groundMaterial.SetVector("_BiomeLayerTintBase", ColourRatio(ownPalette.dirt.layerTexture, otherPalette.dirt.layerTexture));
        groundMaterial.SetVector("_BiomeLayerTintR", ColourRatio(ownPalette.grass.layerTexture, otherPalette.grass.layerTexture));
        groundMaterial.SetVector("_BiomeLayerTintG", ColourRatio(ownPalette.forest.layerTexture, otherPalette.forest.layerTexture));
        groundMaterial.SetVector("_BiomeLayerTintB", ColourRatio(ownPalette.stone.layerTexture, otherPalette.stone.layerTexture));

        // The other biome's own ground (wheat) can reach into this tile: without the slot's art here it would draw as dirt.
        Vector4 special1Ratio = Vector4.one;
        if (ownPalette.special1.layerTexture != null && otherPalette.special1.layerTexture != null)
        {
            special1Ratio = ColourRatio(ownPalette.special1.layerTexture, otherPalette.special1.layerTexture);
        }
        else if (otherPalette.special1.layerTexture != null)
        {
            Texture2DArray arrayWithBorrowedSpecial1;
            string arrayProblem;
            if (TerrainPaletteGroundArray.EnsureBakedWithBorrowedSpecial1(ownPalette, otherPalette, out arrayWithBorrowedSpecial1, out arrayProblem))
            {
                groundMaterial.SetTexture("_GroundLayers", arrayWithBorrowedSpecial1);
                groundMaterial.SetVector("_LayerTint4", (Vector4)otherPalette.special1.tint.linear);
            }
            else
            {
                Debug.LogWarning("Biome border tile keeps no borrowed special 1 ground: " + arrayProblem);
            }
            groundMaterial.SetTexture("_LayerATex", otherPalette.special1.layerTexture);
            groundMaterial.SetFloat("_LayerATileMetres", Mathf.Max(otherPalette.special1.tileSizeMetres, 0.1f));
            groundMaterial.EnableKeyword(Special1ShaderKeyword);
            groundMaterial.SetFloat("_GroundSpecial1", 1f);
        }
        groundMaterial.SetVector("_BiomeLayerTintA", special1Ratio);

        groundMaterial.EnableKeyword(BiomeBorderShaderKeyword);
        groundMaterial.SetFloat("_GroundBiomeBorder", 1f);
        EditorUtility.SetDirty(groundMaterial);
        return true;
    }

    // Linear average of the other palette's texture over this palette's, per channel: multiplying this slot's colour by it gives the other's.
    public static Vector4 ColourRatio(Texture2D ownTexture, Texture2D otherTexture)
    {
        if (ownTexture == null || otherTexture == null || ownTexture == otherTexture) return Vector4.one;
        Color ownAverage = AverageLinearColour(ownTexture);
        Color otherAverage = AverageLinearColour(otherTexture);
        return new Vector4(
            Mathf.Clamp(otherAverage.r / Mathf.Max(ownAverage.r, 0.004f), LowestColourRatio, HighestColourRatio),
            Mathf.Clamp(otherAverage.g / Mathf.Max(ownAverage.g, 0.004f), LowestColourRatio, HighestColourRatio),
            Mathf.Clamp(otherAverage.b / Mathf.Max(ownAverage.b, 0.004f), LowestColourRatio, HighestColourRatio),
            1f);
    }

    // Through a small render texture, so a texture that is not readable or is compressed still gives its average.
    static Color AverageLinearColour(Texture2D texture)
    {
        RenderTexture smallTarget = RenderTexture.GetTemporary(AverageColourSamplePixels, AverageColourSamplePixels, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        RenderTexture previousActive = RenderTexture.active;
        Graphics.Blit(texture, smallTarget);
        RenderTexture.active = smallTarget;
        Texture2D readBack = new Texture2D(AverageColourSamplePixels, AverageColourSamplePixels, TextureFormat.RGBAFloat, false, true);
        readBack.ReadPixels(new Rect(0f, 0f, AverageColourSamplePixels, AverageColourSamplePixels), 0, 0);
        readBack.Apply();
        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(smallTarget);

        Color sum = Color.clear;
        Color[] pixels = readBack.GetPixels();
        foreach (Color pixel in pixels) sum += pixel;
        Object.DestroyImmediate(readBack);
        return sum / pixels.Length;
    }

    static int IndexOfBiome(IReadOnlyList<TerrainBiome> biomes, TerrainBiome biome)
    {
        for (int biomeIndex = 0; biomeIndex < biomes.Count; biomeIndex++)
        {
            if (ReferenceEquals(biomes[biomeIndex], biome)) return biomeIndex;
        }
        return -1;
    }
}
#endif
