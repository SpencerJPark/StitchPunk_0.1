#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// A tile a biome border runs through wears its centre biome's palette; this bakes where the other biome is (a mask) and hands the
// shader the other palette's real ground array, tile sizes and tints, so the border draws the neighbour's own ground.
public static class TerrainBiomeBorderBaker
{
    public const int BiomeMaskResolution = 128;
    const string BiomeBorderShaderKeyword = "_GROUND_BIOME_BORDER";
    const string Special1ShaderKeyword = "_GROUND_SPECIAL1";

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

    // The one place a tile's first / second other biome is decided: the ground mask (R / G) and the grass cover's biome field both read it, so they never disagree.
    // The mask is BiomeMaskResolution texels over the tile, row 0 at the tile's min Z corner.
    public static Color32[] BuildTileBorderMask(IReadOnlyList<TerrainBiome> biomes, int seed, Vector2 tileCentreWorld,
        out TerrainBiome tileBiome, out TerrainBiome firstOtherBiome, out TerrainBiome secondOtherBiome)
    {
        tileBiome = TerrainBiomeLookup.BiomeAt(biomes, seed, tileCentreWorld).biome;
        return BuildOtherBiomeMasks(biomes, seed, tileCentreWorld - new Vector2(TerrainTile.TileSizeMetres, TerrainTile.TileSizeMetres) * 0.5f,
            TerrainTile.TileSizeMetres, BiomeMaskResolution, tileBiome, out firstOtherBiome, out secondOtherBiome);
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
            mask = BuildTileBorderMask(profile.biomes, profile.seed, tileCentreWorld, out tileBiome, out firstOtherBiome, out secondOtherBiome);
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
        ResetOtherPlantIdsOnMaterial(material, "_Other");
        ResetOtherPlantIdsOnMaterial(material, "_OtherSecond");
        EditorUtility.SetDirty(material);
    }

    // Farmland can be either other biome of a tile; the first palette with special 1 art lends it.
    public static TerrainPalette PaletteLendingSpecial1(TerrainPalette ownPalette, TerrainPalette firstOtherPalette, TerrainPalette secondOtherPalette)
    {
        if (ownPalette == null || ownPalette.special1.layerTexture != null) return null;
        if (firstOtherPalette != null && firstOtherPalette.special1.layerTexture != null) return firstOtherPalette;
        if (secondOtherPalette != null && secondOtherPalette.special1.layerTexture != null) return secondOtherPalette;
        return null;
    }

    public static void ApplyBorderToMaterial(Material material, TerrainBiome ownBiome, TerrainBiome firstOtherBiome, TerrainBiome secondOtherBiome, Texture maskTexture)
    {
        if (material.HasProperty("_BiomeMask")) material.SetTexture("_BiomeMask", maskTexture);

        TerrainPalette ownPalette = ownBiome.palette;
        TerrainPalette otherPalette = firstOtherBiome.palette;
        SetOtherPaletteOnMaterial(material, otherPalette, "_Other");

        // The other biome's own ground (wheat) can reach into this tile: without the slot's art in the own array it would draw as dirt.
        TerrainPalette lender = PaletteLendingSpecial1(ownPalette, otherPalette, secondOtherBiome != null ? secondOtherBiome.palette : null);
        if (lender != null)
        {
            Texture2DArray arrayWithBorrowedSpecial1;
            string arrayProblem;
            if (TerrainPaletteGroundArray.EnsureBakedWithBorrowedSpecial1(ownPalette, lender, out arrayWithBorrowedSpecial1, out arrayProblem))
            {
                material.SetTexture("_GroundLayers", arrayWithBorrowedSpecial1);
                material.SetVector("_LayerTint4", (Vector4)lender.special1.tint.linear);
            }
            else
            {
                Debug.LogWarning("Biome border tile keeps no borrowed special 1 ground: " + arrayProblem);
            }
            material.SetFloat("_LayerATileMetres", Mathf.Max(lender.special1.tileSizeMetres, 0.1f));
            material.EnableKeyword(Special1ShaderKeyword);
            material.SetFloat("_GroundSpecial1", 1f);
        }

        bool hasSecondOther = secondOtherBiome != null && secondOtherBiome.palette != null;
        if (hasSecondOther) SetOtherPaletteOnMaterial(material, secondOtherBiome.palette, "_OtherSecond");
        else if (material.HasProperty("_GroundLayersOtherSecond")) material.SetTexture("_GroundLayersOtherSecond", null);
        if (material.HasProperty("_BiomeSecondOtherPresent")) material.SetFloat("_BiomeSecondOtherPresent", hasSecondOther ? 1f : 0f);

        material.EnableKeyword(BiomeBorderShaderKeyword);
        if (material.HasProperty("_GroundBiomeBorder")) material.SetFloat("_GroundBiomeBorder", 1f);
        EditorUtility.SetDirty(material);
    }

    // propertyPrefix is "_Other" or "_OtherSecond": the array, five tints, four tile sizes and the special 1 tile size of that biome's palette.
    static void SetOtherPaletteOnMaterial(Material material, TerrainPalette palette, string propertyPrefix)
    {
        string bakeProblem;
        if (palette.groundLayerArray == null && !TerrainPaletteGroundArray.EnsureBaked(palette, out bakeProblem))
        {
            Debug.LogWarning("Biome border cannot draw the ground of palette " + palette.name + ": " + bakeProblem);
        }
        string arrayProperty = "_GroundLayers" + propertyPrefix.Substring(1);
        if (material.HasProperty(arrayProperty)) material.SetTexture(arrayProperty, palette.groundLayerArray);
        for (int layerIndex = 0; layerIndex < TerrainPalette.LayerCount; layerIndex++)
        {
            string tintProperty = propertyPrefix + "LayerTint" + layerIndex;
            if (material.HasProperty(tintProperty)) material.SetVector(tintProperty, (Vector4)palette.GetLayer(layerIndex).tint.linear);
        }
        string tileSizesProperty = propertyPrefix + "TileSizes";
        if (material.HasProperty(tileSizesProperty))
        {
            material.SetVector(tileSizesProperty, new Vector4(palette.dirt.tileSizeMetres, palette.grass.tileSizeMetres, palette.forest.tileSizeMetres, palette.stone.tileSizeMetres));
        }
        string special1TileProperty = propertyPrefix + "LayerATileMetres";
        if (material.HasProperty(special1TileProperty)) material.SetFloat(special1TileProperty, Mathf.Max(palette.special1.tileSizeMetres, 0.1f));
        // The plant ground tone must follow the biome under the pixel, or it repaints the other biome's ground with this tile's own plants.
        string plantIdsProperty = propertyPrefix + "GroundLayerPlantIds";
        if (material.HasProperty(plantIdsProperty)) material.SetVector(plantIdsProperty, palette.ResolveGroundPlantIdsDirtToStone(null));
        string plantIdSpecialProperty = propertyPrefix + "GroundLayerPlantIdSpecial";
        if (material.HasProperty(plantIdSpecialProperty)) material.SetVector(plantIdSpecialProperty, new Vector4(palette.ResolveLayerPlantId(4, null, false), 0f, 0f, 0f));
    }

    static void ResetOtherPlantIdsOnMaterial(Material material, string propertyPrefix)
    {
        string plantIdsProperty = propertyPrefix + "GroundLayerPlantIds";
        if (material.HasProperty(plantIdsProperty)) material.SetVector(plantIdsProperty, new Vector4(-1f, -1f, -1f, -1f));
        string plantIdSpecialProperty = propertyPrefix + "GroundLayerPlantIdSpecial";
        if (material.HasProperty(plantIdSpecialProperty)) material.SetVector(plantIdSpecialProperty, new Vector4(-1f, 0f, 0f, 0f));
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
