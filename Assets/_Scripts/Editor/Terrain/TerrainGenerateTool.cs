#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TerrainGenerateTool
{
    public static List<Vector2Int> ExistingTilesInside(TerrainRegion region)
    {
        List<Vector2Int> existingTiles = new List<Vector2Int>();
        foreach (Vector2Int coordinate in region.TilesInside())
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TerrainTileAssets.TileScenePath(coordinate)) != null)
                existingTiles.Add(coordinate);
        return existingTiles;
    }

    public static int Generate(TerrainRegion region, bool allowHandAuthored, Action<float, string> reportProgress)
    {
        TerrainWorldMapAssets.RefreshBiomeOverrides();
        if (region.mode == TerrainRegionMode.Hand || region.profile == null)
        {
            Debug.LogWarning("[Terrain] Region " + region.name + " is Hand mode or has no profile; nothing generated.");
            return 0;
        }

        List<Vector2Int> tileCoordinates = ExistingTilesInside(region);
        int generatedCount = 0;
        for (int index = 0; index < tileCoordinates.Count; index++)
        {
            Vector2Int coordinate = tileCoordinates[index];
            reportProgress?.Invoke(index / (float)Mathf.Max(1, tileCoordinates.Count), "Tile (" + coordinate.x + ", " + coordinate.y + ")");
            if (GenerateOneTile(region, coordinate, allowHandAuthored)) generatedCount++;
        }
        reportProgress?.Invoke(1f, "Done");
        return generatedCount;
    }

    // Freshly created tiles take the terrain of the procedural region they landed in, so a grown grid is never a flat grass slab
    // next to generated hills. Tiles outside every region are left as created.
    public static int GenerateNewTilesInsideRegions(IReadOnlyList<Vector2Int> newTileCoordinates)
    {
        TerrainRegion[] regions = UnityEngine.Object.FindObjectsByType<TerrainRegion>(FindObjectsInactive.Exclude);
        int generatedCount = 0;
        try
        {
            for (int tileIndex = 0; tileIndex < newTileCoordinates.Count; tileIndex++)
            {
                Vector2Int coordinate = newTileCoordinates[tileIndex];
                TerrainRegion coveringRegion = ProceduralRegionCovering(regions, coordinate);
                if (coveringRegion == null) continue;

                EditorUtility.DisplayProgressBar("Generate New Tiles", "Tile " + coordinate.x + ", " + coordinate.y,
                    tileIndex / (float)newTileCoordinates.Count);
                bool wasOpen = TerrainTileCreator.FindTileAt(coordinate) != null;
                if (GenerateOneTile(coveringRegion, coordinate, false)) generatedCount++;
                // An open tile is live-baked on every reload, so only tiles the owner opened stay open.
                if (!wasOpen) TerrainTilesPanel.SaveAndCloseTile(coordinate);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        return generatedCount;
    }

    // Null when no procedural region in the open scenes covers the tile.
    public static TerrainGenerationProfile ProfileCoveringTile(Vector2Int coordinate)
    {
        TerrainRegion[] regions = UnityEngine.Object.FindObjectsByType<TerrainRegion>(FindObjectsInactive.Exclude);
        TerrainRegion coveringRegion = ProceduralRegionCovering(regions, coordinate);
        return coveringRegion != null ? coveringRegion.profile : null;
    }

    static TerrainRegion ProceduralRegionCovering(TerrainRegion[] regions, Vector2Int coordinate)
    {
        foreach (TerrainRegion region in regions)
        {
            if (region.mode == TerrainRegionMode.Hand || region.profile == null) continue;
            foreach (Vector2Int insideCoordinate in region.TilesInside())
                if (insideCoordinate == coordinate) return region;
        }
        return null;
    }

    // A tile wears the palette of the biome at its centre; a biome without one, or a profile without biomes, keeps the region's.
    internal static TerrainPalette PaletteForTile(TerrainRegion region, Vector2Int coordinate)
    {
        TerrainBiome biomeAtTileCentre = BiomeAtTileCentre(region.profile, coordinate);
        if (biomeAtTileCentre != null && biomeAtTileCentre.palette != null) return biomeAtTileCentre.palette;
        return region.paletteOverride;
    }

    internal static TerrainBiome BiomeAtTileCentre(TerrainGenerationProfile profile, Vector2Int coordinate)
    {
        if (profile == null || profile.biomes == null || profile.biomes.Count == 0) return null;
        Vector2 tileCentreWorld = new Vector2(coordinate.x * TerrainTile.TileSizeMetres, coordinate.y * TerrainTile.TileSizeMetres);
        return TerrainBiomeLookup.BiomeAt(profile.biomes, profile.seed, tileCentreWorld).biome;
    }

    internal static bool GenerateOneTile(TerrainRegion region, Vector2Int coordinate, bool allowHandAuthored)
    {
        return GenerateOneTileWithSeedOffset(region, coordinate, allowHandAuthored, 0);
    }

    internal static TerrainRegion RegionCoveringTile(Vector2Int coordinate)
    {
        TerrainRegion[] regions = UnityEngine.Object.FindObjectsByType<TerrainRegion>(FindObjectsInactive.Exclude);
        return ProceduralRegionCovering(regions, coordinate);
    }

    internal static bool RerollOneTile(TerrainRegion region, Vector2Int coordinate, int seedOffset)
    {
        return GenerateOneTileWithSeedOffset(region, coordinate, false, seedOffset);
    }

    // Whole-tile reroll. Roads and rivers keep their strokes (so their seam points stay fixed) and are re-baked over the new heights.
    // Report lines read "step: N ms", one per step, then "total: N ms".
    internal static bool RerollOneTileFully(TerrainRegion region, Vector2Int coordinate, int seedOffset, out string report)
    {
        System.Text.StringBuilder reportBuilder = new System.Text.StringBuilder();
        System.Diagnostics.Stopwatch totalWatch = System.Diagnostics.Stopwatch.StartNew();
        System.Diagnostics.Stopwatch stepWatch = System.Diagnostics.Stopwatch.StartNew();

        bool generated = GenerateOneTileWithSeedOffset(region, coordinate, false, seedOffset);
        AppendStepMilliseconds(reportBuilder, "heights, mask, palette, border, mesh", stepWatch);
        TerrainTile tile = generated ? TerrainTileCreator.FindTileAt(coordinate) : null;
        if (tile == null)
        {
            report = "reroll refused or tile missing";
            return false;
        }

        TerrainWaterBaker.RebakeOneOpenTile(coordinate);
        AppendStepMilliseconds(reportBuilder, "water", stepWatch);

        // Road bake also re-bakes the grass cover grid when the tile has one.
        TerrainRoadBaker.RebakeOneOpenTile(coordinate);
        AppendStepMilliseconds(reportBuilder, "roads and grass cover", stepWatch);

        int propCount = TerrainBiomeScatter.Generate(tile, region.profile, region.profile.seed * 31 + 7 + seedOffset);
        AppendStepMilliseconds(reportBuilder, "props (" + propCount + ")", stepWatch);

        TerrainDecalSet decalSet = TerrainDecalSetAssets.LoadOrCreateDefault();
        int decalCount = 0;
        if (decalSet != null) decalCount = TerrainDecalScatterer.Regenerate(tile, decalSet, region.profile.seed * 31 + 11 + seedOffset);
        AppendStepMilliseconds(reportBuilder, "decals (" + decalCount + ")", stepWatch);

        EditorSceneManager.SaveScene(tile.gameObject.scene);
        AppendStepMilliseconds(reportBuilder, "save scene", stepWatch);

        totalWatch.Stop();
        reportBuilder.Append("total: ").Append(totalWatch.ElapsedMilliseconds).Append(" ms");
        report = reportBuilder.ToString();
        return true;
    }

    static void AppendStepMilliseconds(System.Text.StringBuilder reportBuilder, string stepName, System.Diagnostics.Stopwatch stepWatch)
    {
        reportBuilder.Append(stepName).Append(": ").Append(stepWatch.ElapsedMilliseconds).Append(" ms\n");
        stepWatch.Restart();
    }

    static TerrainDecalSet FirstDecalSetInProject()
    {
        string[] guids = AssetDatabase.FindAssets("t:TerrainDecalSet");
        return guids.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<TerrainDecalSet>(AssetDatabase.GUIDToAssetPath(guids[0]));
    }

    internal static bool GenerateOneTileWithSeedOffset(TerrainRegion region, Vector2Int coordinate, bool allowHandAuthored, int seedOffset)
    {
        TerrainWorldMapAssets.RefreshBiomeOverrides();
        TerrainTile tile = TerrainTileCreator.FindTileAt(coordinate);
        if (tile == null)
        {
            if (!TerrainTilesPanel.OpenTileForEdit(coordinate)) return false;
            tile = TerrainTileCreator.FindTileAt(coordinate);
            if (tile == null) return false;
        }

        TerrainTileData tileData = tile.tileData != null ? tile.tileData : TerrainTileAssets.EnsureTileData(tile);
        if (tileData == null) return false;
        if (tileData.handAuthored && !allowHandAuthored) return false;

        tileData.EnsureHeightArrays();
        TerrainProceduralGenerator.GenerateHeights(region.profile, coordinate, 0, tileData.baseHeights);
        if (seedOffset != 0)
        {
            TerrainWorldMapLogic.AddSeededRelief(tileData.baseHeights, coordinate, seedOffset, TerrainTileData.HeightSamplesPerSide, 12, 4f);
        }
        // Read, never rewrite, the neighbour: copying its edge keeps the seam samples equal.
        Vector2Int[] seamDirections = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
        foreach (Vector2Int seamDirection in seamDirections)
        {
            TerrainTile neighbourTile = TerrainTileCreator.FindTileAt(coordinate + seamDirection);
            if (neighbourTile != null && neighbourTile.tileData != null && neighbourTile.tileData.baseHeights != null)
            {
                TerrainWorldMapLogic.CopyNeighbourSeam(tileData.baseHeights, neighbourTile.tileData.baseHeights, TerrainTileData.HeightSamplesPerSide, seamDirection);
            }
        }

        int resolution = tileData.maskResolution > 0 ? tileData.maskResolution : TerrainSplatCodec.FallbackMaskResolution;
        Color32[] maskPixels = new Color32[resolution * resolution];
        TerrainProceduralGenerator.GenerateBaseMask(region.profile, coordinate, 0, resolution, maskPixels);
        string maskPath = TerrainTileAssets.MaskPath(coordinate);
        TerrainSplatCodec.WritePng(maskPath, maskPixels, resolution, false);
        Texture2D maskTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
        tile.splatMask = maskTexture;
        tileData.baseMask = maskTexture;

        TerrainPalette tilePalette = PaletteForTile(region, coordinate);
        if (tilePalette != null)
        {
            tile.palette = tilePalette;
            MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
            if (tileRenderer != null && tileRenderer.sharedMaterial != null)
                tilePalette.ApplyToMaterial(tileRenderer.sharedMaterial);
        }
        // After the palette: a border tile may borrow the other biome's own ground slot, which the palette would switch off again.
        TerrainBiomeBorderBaker.Bake(tile, region.profile);

        tileData.BumpRevision();
        TerrainCompositor.Composite(tile);
        TerrainTileBuilder.Rebuild(tile);
        EditorUtility.SetDirty(tileData);
        EditorUtility.SetDirty(tile);
        EditorSceneManager.SaveScene(tile.gameObject.scene);
        return true;
    }

    // Heights only and in memory; TerrainTileBuilder.Rebuild restores the real mesh.
    public static bool PreviewOneTile(TerrainTile tile, TerrainGenerationProfile profile)
    {
        TerrainTileData realData = tile.tileData;
        if (realData == null || profile == null) return false;

        TerrainTileData temporaryData = ScriptableObject.CreateInstance<TerrainTileData>();
        try
        {
            temporaryData.coordinate = realData.coordinate;
            temporaryData.EnsureHeightArrays();
            CopyIfPresent(realData.handHeightDelta, temporaryData.handHeightDelta);
            CopyIfPresent(realData.riverHeightDelta, temporaryData.riverHeightDelta);
            CopyIfPresent(realData.roadHeightDelta, temporaryData.roadHeightDelta);
            TerrainProceduralGenerator.GenerateHeights(profile, tile.tileCoordinate, 0, temporaryData.baseHeights);

            MeshFilter meshFilter = tile.GetComponent<MeshFilter>();
            if (meshFilter == null) return false;
            Mesh previewMesh = TerrainMeshBuilder.BuildTileMesh(temporaryData, 1, null, TerrainTileCreator.GroundTopHeight);
            previewMesh.name = "TerrainPreviewMesh";
            meshFilter.sharedMesh = previewMesh;
            return true;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temporaryData);
        }
    }

    static void CopyIfPresent(float[] source, float[] destination)
    {
        if (source == null || destination == null) return;
        Array.Copy(source, destination, Mathf.Min(source.Length, destination.Length));
    }
}
#endif
