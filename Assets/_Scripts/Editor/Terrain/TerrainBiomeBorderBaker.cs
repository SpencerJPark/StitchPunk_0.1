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

    // R = commonest other biome (and any third or later), G = second commonest, so a region can carry two foreign biomes.
    // Alpha stays 255: the SDF encoder reads it inverted as Special1 coverage, where 255 means none.
    public static Color32[] BuildOtherBiomeMasks(IReadOnlyList<TerrainBiome> biomes, int seed, Vector2 regionMinWorldXZ, float regionSizeMetres,
        int resolution, TerrainBiome referenceBiome, out TerrainBiome firstOtherBiome, out TerrainBiome secondOtherBiome)
    {
        int biomeCount = biomes.Count;
        int[] otherBiomeIndexPerTexel = new int[resolution * resolution];
        int[][] texelCountPerRowPerBiome = new int[resolution][];
        float texelSizeMetres = regionSizeMetres / resolution;
        System.Threading.Tasks.Parallel.For(0, resolution, delegate (int texelZ)
        {
            int[] rowCounts = new int[biomeCount];
            for (int texelX = 0; texelX < resolution; texelX++)
            {
                Vector2 texelWorld = new Vector2(regionMinWorldXZ.x + (texelX + 0.5f) * texelSizeMetres, regionMinWorldXZ.y + (texelZ + 0.5f) * texelSizeMetres);
                TerrainBiome biomeHere = TerrainBiomeLookup.BiomeAt(biomes, seed, texelWorld).biome;
                int biomeIndex = -1;
                if (!ReferenceEquals(biomeHere, null) && !ReferenceEquals(biomeHere, referenceBiome)) biomeIndex = IndexOfBiome(biomes, biomeHere);
                otherBiomeIndexPerTexel[texelZ * resolution + texelX] = biomeIndex;
                if (biomeIndex >= 0) rowCounts[biomeIndex]++;
            }
            texelCountPerRowPerBiome[texelZ] = rowCounts;
        });

        int[] totalCountPerBiome = new int[biomeCount];
        for (int rowIndex = 0; rowIndex < resolution; rowIndex++)
        {
            for (int biomeIndex = 0; biomeIndex < biomeCount; biomeIndex++) totalCountPerBiome[biomeIndex] += texelCountPerRowPerBiome[rowIndex][biomeIndex];
        }

        int firstIndex = -1;
        int secondIndex = -1;
        for (int biomeIndex = 0; biomeIndex < biomeCount; biomeIndex++)
        {
            int count = totalCountPerBiome[biomeIndex];
            if (count <= 0) continue;
            if (firstIndex < 0 || count > totalCountPerBiome[firstIndex])
            {
                secondIndex = firstIndex;
                firstIndex = biomeIndex;
            }
            else if (secondIndex < 0 || count > totalCountPerBiome[secondIndex])
            {
                secondIndex = biomeIndex;
            }
        }
        firstOtherBiome = firstIndex >= 0 ? biomes[firstIndex] : null;
        secondOtherBiome = secondIndex >= 0 ? biomes[secondIndex] : null;

        Color32[] mask = new Color32[resolution * resolution];
        for (int texelIndex = 0; texelIndex < mask.Length; texelIndex++)
        {
            int biomeIndex = otherBiomeIndexPerTexel[texelIndex];
            if (biomeIndex < 0) mask[texelIndex] = new Color32(0, 0, 0, 255);
            else if (biomeIndex == secondIndex) mask[texelIndex] = new Color32(0, 255, 0, 255);
            else mask[texelIndex] = new Color32(255, 0, 0, 255);
        }
        return mask;
    }

    public static Color32[] BuildSecondBiomeMask(IReadOnlyList<TerrainBiome> biomes, int seed, Vector2Int coordinate, int resolution,
        out TerrainBiome tileBiome, out TerrainBiome secondBiome)
    {
        Vector2 tileCentreWorld = new Vector2(coordinate.x * TerrainTile.TileSizeMetres, coordinate.y * TerrainTile.TileSizeMetres);
        tileBiome = TerrainBiomeLookup.BiomeAt(biomes, seed, tileCentreWorld).biome;
        TerrainBiome ignoredSecondOtherBiome;
        return BuildOtherBiomeMasks(biomes, seed, tileCentreWorld - new Vector2(TerrainTile.TileSizeMetres, TerrainTile.TileSizeMetres) * 0.5f,
            TerrainTile.TileSizeMetres, resolution, tileBiome, out secondBiome, out ignoredSecondOtherBiome);
    }

    // Re-bakes the border mask and tints of every open procedural tile without regenerating heights or ground; run it after this code changes.
    public static string RebakeBordersOfOpenTilesReport()
    {
        int tilesSeen = 0;
        int tilesWithBorder = 0;
        int tilesWithThirdBiome = 0;
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
        {
            TerrainRegion region = TerrainGenerateTool.RegionCoveringTile(tile.tileCoordinate);
            if (region == null || region.profile == null) continue;
            tilesSeen++;
            if (!Bake(tile, region.profile)) continue;
            tilesWithBorder++;
            MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
            Material groundMaterial = tileRenderer != null ? tileRenderer.sharedMaterial : null;
            if (groundMaterial != null && groundMaterial.HasProperty("_BiomeSecondOtherPresent") && groundMaterial.GetFloat("_BiomeSecondOtherPresent") > 0.5f) tilesWithThirdBiome++;
        }
        AssetDatabase.SaveAssets();
        return "[Terrain] Biome borders re-baked: " + tilesSeen + " tile(s), " + tilesWithBorder + " with a border, " + tilesWithThirdBiome + " with a third biome.";
    }

    // Returns true when the tile has a second biome in it. Call after the tile's own palette has been applied to its material.
    public static bool Bake(TerrainTile tile, TerrainGenerationProfile profile)
    {
        MeshRenderer tileRenderer = tile != null ? tile.GetComponent<MeshRenderer>() : null;
        Material groundMaterial = tileRenderer != null ? tileRenderer.sharedMaterial : null;
        if (groundMaterial == null) return false;

        TerrainBiome tileBiome = null;
        TerrainBiome firstOtherBiome = null;
        TerrainBiome secondOtherBiome = null;
        Color32[] mask = null;
        if (profile != null && profile.biomes != null && profile.biomes.Count > 0)
        {
            Vector2 tileCentreWorld = new Vector2(tile.tileCoordinate.x * TerrainTile.TileSizeMetres, tile.tileCoordinate.y * TerrainTile.TileSizeMetres);
            tileBiome = TerrainBiomeLookup.BiomeAt(profile.biomes, profile.seed, tileCentreWorld).biome;
            mask = BuildOtherBiomeMasks(profile.biomes, profile.seed, tileCentreWorld - new Vector2(TerrainTile.TileSizeMetres, TerrainTile.TileSizeMetres) * 0.5f,
                TerrainTile.TileSizeMetres, BiomeMaskResolution, tileBiome, out firstOtherBiome, out secondOtherBiome);
        }

        bool hasBorder = firstOtherBiome != null && tileBiome != null && tileBiome.palette != null && firstOtherBiome.palette != null;
        if (!hasBorder)
        {
            ClearBorderOnMaterial(groundMaterial);
            return false;
        }

        string maskPath = BiomeMaskPath(tile.tileCoordinate);
        Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(mask, BiomeMaskResolution, TerrainTile.TileSizeMetres);
        TerrainSplatCodec.WritePng(maskPath, signedDistanceField, BiomeMaskResolution, true);
        ApplyBorderToMaterial(groundMaterial, tileBiome, firstOtherBiome, secondOtherBiome, AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));
        return true;
    }

    public static void ClearBorderOnMaterial(Material material)
    {
        material.DisableKeyword(BiomeBorderShaderKeyword);
        if (material.HasProperty("_GroundBiomeBorder")) material.SetFloat("_GroundBiomeBorder", 0f);
        if (material.HasProperty("_BiomeSecondOtherPresent")) material.SetFloat("_BiomeSecondOtherPresent", 0f);
        EditorUtility.SetDirty(material);
    }

    public static void ApplyBorderToMaterial(Material material, TerrainBiome ownBiome, TerrainBiome firstOtherBiome, TerrainBiome secondOtherBiome, Texture maskTexture)
    {
        if (material.HasProperty("_BiomeMask")) material.SetTexture("_BiomeMask", maskTexture);

        TerrainPalette ownPalette = ownBiome.palette;
        TerrainPalette otherPalette = firstOtherBiome.palette;
        SetVectorIfPresent(material, "_BiomeLayerTintBase", ColourRatio(ownPalette.dirt, otherPalette.dirt));
        SetVectorIfPresent(material, "_BiomeLayerTintR", ColourRatio(ownPalette.grass, otherPalette.grass));
        SetVectorIfPresent(material, "_BiomeLayerTintG", ColourRatio(ownPalette.forest, otherPalette.forest));
        SetVectorIfPresent(material, "_BiomeLayerTintB", ColourRatio(ownPalette.stone, otherPalette.stone));

        // The other biome's own ground (wheat) can reach into this tile: without the slot's art here it would draw as dirt.
        Vector4 special1Ratio = Vector4.one;
        if (ownPalette.special1.layerTexture != null && otherPalette.special1.layerTexture != null)
        {
            special1Ratio = ColourRatio(ownPalette.special1, otherPalette.special1);
        }
        else if (otherPalette.special1.layerTexture != null)
        {
            Texture2DArray arrayWithBorrowedSpecial1;
            string arrayProblem;
            if (TerrainPaletteGroundArray.EnsureBakedWithBorrowedSpecial1(ownPalette, otherPalette, out arrayWithBorrowedSpecial1, out arrayProblem))
            {
                material.SetTexture("_GroundLayers", arrayWithBorrowedSpecial1);
                material.SetVector("_LayerTint4", (Vector4)otherPalette.special1.tint.linear);
            }
            else
            {
                Debug.LogWarning("Biome border tile keeps no borrowed special 1 ground: " + arrayProblem);
            }
            material.SetFloat("_LayerATileMetres", Mathf.Max(otherPalette.special1.tileSizeMetres, 0.1f));
            material.EnableKeyword(Special1ShaderKeyword);
            material.SetFloat("_GroundSpecial1", 1f);
        }
        SetVectorIfPresent(material, "_BiomeLayerTintA", special1Ratio);

        bool hasSecondOther = secondOtherBiome != null && secondOtherBiome.palette != null;
        if (hasSecondOther)
        {
            TerrainPalette secondPalette = secondOtherBiome.palette;
            SetVectorIfPresent(material, "_BiomeSecondLayerTintBase", ColourRatio(ownPalette.dirt, secondPalette.dirt));
            SetVectorIfPresent(material, "_BiomeSecondLayerTintR", ColourRatio(ownPalette.grass, secondPalette.grass));
            SetVectorIfPresent(material, "_BiomeSecondLayerTintG", ColourRatio(ownPalette.forest, secondPalette.forest));
            SetVectorIfPresent(material, "_BiomeSecondLayerTintB", ColourRatio(ownPalette.stone, secondPalette.stone));
            bool bothHaveSpecial1 = ownPalette.special1.layerTexture != null && secondPalette.special1.layerTexture != null;
            SetVectorIfPresent(material, "_BiomeSecondLayerTintA",
                bothHaveSpecial1 ? ColourRatio(ownPalette.special1, secondPalette.special1) : Vector4.one);
        }
        else
        {
            SetVectorIfPresent(material, "_BiomeSecondLayerTintBase", Vector4.one);
            SetVectorIfPresent(material, "_BiomeSecondLayerTintR", Vector4.one);
            SetVectorIfPresent(material, "_BiomeSecondLayerTintG", Vector4.one);
            SetVectorIfPresent(material, "_BiomeSecondLayerTintB", Vector4.one);
            SetVectorIfPresent(material, "_BiomeSecondLayerTintA", Vector4.one);
        }
        if (material.HasProperty("_BiomeSecondOtherPresent")) material.SetFloat("_BiomeSecondOtherPresent", hasSecondOther ? 1f : 0f);

        material.EnableKeyword(BiomeBorderShaderKeyword);
        if (material.HasProperty("_GroundBiomeBorder")) material.SetFloat("_GroundBiomeBorder", 1f);
        EditorUtility.SetDirty(material);
    }

    static void SetVectorIfPresent(Material material, string propertyName, Vector4 value)
    {
        if (material.HasProperty(propertyName)) material.SetVector(propertyName, value);
    }

    // Colour the shader draws a slot with = texture average * the palette's tint (_LayerTint*), so the ratio must include both:
    // leaving the tint out made a tile tinted toward its neighbour differ from the neighbour's own ground by the tint ratio.
    public static Vector4 ColourRatio(TerrainPaletteLayer ownLayer, TerrainPaletteLayer otherLayer)
    {
        if (ownLayer.layerTexture == null || otherLayer.layerTexture == null) return Vector4.one;
        Color ownAverage = AverageLinearColour(ownLayer.layerTexture) * ownLayer.tint.linear;
        Color otherAverage = AverageLinearColour(otherLayer.layerTexture) * otherLayer.tint.linear;
        return ColourRatioOfAverages(ownAverage, otherAverage);
    }

    public static Vector4 ColourRatioOfAverages(Color ownAverage, Color otherAverage)
    {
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
