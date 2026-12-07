#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public struct GrassCoverBakeStats
{
    public int totalCells;
    public int grassCells;
    public int cellsBlockedByRoad;
    public int cellsBlockedByPaintedLayer;
    public int cellsBlockedByOtherCauses;
    public int cellsBlockedByCliffRock;
    public int cellsOnPlateauTops;
    public int cellsOnRamps;
    public float minCardHeightMetres;
    public float maxCardHeightMetres;
}

public static class GrassCoverGridBaker
{
    public static GrassCoverBakeStats LastTileStats;

    // Road and painted-dirt edges are exact to the 5-point probe; water keeps a margin; cliffs get their clearance inside the sampler (TerrainTileSampler.GrassCliffClearanceMetres), measured from the wall line.
    private const float RoadEdgeMarginMetres = 0f;
    public const float CliffEdgeMarginMetres = TerrainTileSampler.GrassCliffClearanceMetres;
    private const float WaterEdgeMarginMetres = 0.5f;
    private const float RoadProbeOffsetMetres = 0.25f;
    private const float RampMinimumOffsetMetres = 0.05f;
    private const float PlateauTopFractionOfMaximumOffset = 0.9f;
    // Read from the composited mask coverage (not the SDF); the ground shader's tone overlay uses the grass layer's final blend weight on the same ground.
    private const float GrassCardMinimumSplatValue = 0.15f;

    public struct TileRebakeReport
    {
        public Vector2Int tileCoordinate;
        public int totalCells;
        public int grassCellsBefore;
        public int grassCellsAfter;
        public int cellsBlockedByCliffRock;
        public int cellsOnPlateauTops;
        public int cellsOnRamps;
        public float minCardHeightMetres;
        public float maxCardHeightMetres;
    }

    public static void BakeTile(TerrainTile tile)
    {
        TerrainTileSampler sampler = new TerrainTileSampler(tile, true);
        BakeFromSampler(tile.tileData, sampler, TerrainGenerateTool.ProfileCoveringTile(tile.tileCoordinate));
        if (tile.palette != null) tile.tileData.palette = tile.palette;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Rebake Grass Cover On Open Tiles")]
    private static void RebakeOpenTilesFromMenu()
    {
        Debug.Log(RebakeOpenTilesAndReport());
    }

    public static string RebakeOpenTilesAndReport()
    {
        System.Text.StringBuilder report = new System.Text.StringBuilder();
        TerrainTile[] openTiles = Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include);
        int rebakedTileCount = 0;
        for (int tileIndex = 0; tileIndex < openTiles.Length; tileIndex++)
        {
            TerrainTile tile = openTiles[tileIndex];
            if (tile.tileData == null || tile.tileData.grassCoverCells == null || tile.tileData.grassCoverCells.Length != TerrainTileData.GrassCoverByteCount) continue;
            TileRebakeReport tileReport = new TileRebakeReport();
            tileReport.tileCoordinate = tile.tileCoordinate;
            tileReport.grassCellsBefore = CountGrassCells(tile.tileData.grassCoverCells);
            BakeTile(tile);
            tileReport.totalCells = LastTileStats.totalCells;
            tileReport.grassCellsAfter = LastTileStats.grassCells;
            tileReport.cellsBlockedByCliffRock = LastTileStats.cellsBlockedByCliffRock;
            tileReport.cellsOnPlateauTops = LastTileStats.cellsOnPlateauTops;
            tileReport.cellsOnRamps = LastTileStats.cellsOnRamps;
            tileReport.minCardHeightMetres = LastTileStats.minCardHeightMetres;
            tileReport.maxCardHeightMetres = LastTileStats.maxCardHeightMetres;
            report.AppendLine("Grass cover rebake tile " + tileReport.tileCoordinate + ": grass cells " + tileReport.grassCellsBefore + " -> " + tileReport.grassCellsAfter + " of " + tileReport.totalCells
                + "; blocked by cliff rock " + tileReport.cellsBlockedByCliffRock
                + "; on plateau tops " + tileReport.cellsOnPlateauTops
                + "; on ramps " + tileReport.cellsOnRamps
                + "; card height min " + tileReport.minCardHeightMetres.ToString("F2") + " max " + tileReport.maxCardHeightMetres.ToString("F2"));
            rebakedTileCount++;
        }
        report.Insert(0, "Grass cover rebake: " + rebakedTileCount + " open tile(s) with an existing grid, " + openTiles.Length + " open tile(s) total\n");
        return report.ToString();
    }

    private static int CountGrassCells(byte[] cellBytes)
    {
        int grassCellCount = 0;
        for (int byteIndex = 0; byteIndex < cellBytes.Length; byteIndex += TerrainTileData.GrassCoverBytesPerCell)
        {
            if (GrassCoverGrid.LayerOf(cellBytes[byteIndex]) == 1) grassCellCount++;
        }
        return grassCellCount;
    }

    private static bool[] GrowBlockedCells(bool[] blockedCells, int cellsPerSide, int marginCells)
    {
        bool[] grownCells = (bool[])blockedCells.Clone();
        if (marginCells <= 0) return grownCells;
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                if (!blockedCells[cellZ * cellsPerSide + cellX]) continue;
                int minZ = Mathf.Max(0, cellZ - marginCells);
                int maxZ = Mathf.Min(cellsPerSide - 1, cellZ + marginCells);
                int minX = Mathf.Max(0, cellX - marginCells);
                int maxX = Mathf.Min(cellsPerSide - 1, cellX + marginCells);
                for (int growZ = minZ; growZ <= maxZ; growZ++)
                {
                    for (int growX = minX; growX <= maxX; growX++)
                    {
                        grownCells[growZ * cellsPerSide + growX] = true;
                    }
                }
            }
        }
        return grownCells;
    }

    // Deliberately no revision bump and no SaveAssets: a bump would trigger a re-composite of the tile.
    // Wheat cells inside a farmland biome get the parcel's row direction and tone (GrassParcelCode); no profile means no parcels.
    private static byte FarmParcelCodeAt(TerrainGenerationProfile profile, float worldX, float worldZ)
    {
        if (profile == null || profile.biomes == null) return 0;
        TerrainBiome biome = TerrainBiomeLookup.BiomeAt(profile.biomes, profile.seed, new Vector2(worldX, worldZ)).biome;
        if (biome == null || biome.exactGroundRules.Count > 0 || biome.groundMix.special1FieldWidthMetres <= 0f) return 0;
        FieldParcelSample parcel = TerrainFieldPattern.Sample(new Unity.Mathematics.float2(worldX, worldZ), biome.groundMix.special1FieldWidthMetres, TerrainProceduralGenerator.CreateSeedOffset(profile.seed));
        return GrassParcelCode.Encode(parcel.directionIndex, parcel.toneIndex);
    }

    private struct BiomeBorderForCover
    {
        public Color32[] mask;
        public TerrainPalette firstOtherPalette;
        public TerrainPalette secondOtherPalette;
    }

    // Same conditions as TerrainBiomeBorderBaker.Bake: no border drawn on the ground means every cell keeps the tile's own plants.
    private static BiomeBorderForCover ResolveBiomeBorderForCover(TerrainGenerationProfile profile, TerrainTileSampler sampler)
    {
        BiomeBorderForCover border = new BiomeBorderForCover();
        if (profile == null || profile.biomes == null || profile.biomes.Count == 0) return border;
        TerrainBiome tileBiome;
        TerrainBiome firstOtherBiome;
        TerrainBiome secondOtherBiome;
        Color32[] mask = TerrainBiomeBorderBaker.BuildTileBorderMask(profile.biomes, profile.seed, sampler.WorldRect.center, out tileBiome, out firstOtherBiome, out secondOtherBiome);
        bool hasBorder = firstOtherBiome != null && tileBiome != null && tileBiome.palette != null && firstOtherBiome.palette != null;
        if (!hasBorder) return border;
        border.mask = mask;
        border.firstOtherPalette = firstOtherBiome.palette;
        border.secondOtherPalette = secondOtherBiome != null ? secondOtherBiome.palette : null;
        return border;
    }

    // Mask texel red = first other biome, green = second (only when it has a palette); anything else is the tile's own.
    private static int BiomeSlotOfCell(BiomeBorderForCover border, TerrainTileSampler sampler, float worldX, float worldZ)
    {
        if (border.mask == null) return 0;
        int resolution = TerrainBiomeBorderBaker.BiomeMaskResolution;
        float texelSizeMetres = TerrainTileData.TileSizeMetres / resolution;
        int texelX = Mathf.Clamp(Mathf.FloorToInt((worldX - sampler.WorldRect.xMin) / texelSizeMetres), 0, resolution - 1);
        int texelZ = Mathf.Clamp(Mathf.FloorToInt((worldZ - sampler.WorldRect.yMin) / texelSizeMetres), 0, resolution - 1);
        Color32 texel = border.mask[texelZ * resolution + texelX];
        if (texel.g > 127 && border.secondOtherPalette != null) return 2;
        if (texel.r > 127) return 1;
        return 0;
    }

    public static void BakeFromSampler(TerrainTileData tileData, TerrainTileSampler sampler, TerrainGenerationProfile profile = null)
    {
        int cellsPerSide = TerrainTileData.GrassCoverCellsPerSide;
        int bytesPerCell = TerrainTileData.GrassCoverBytesPerCell;
        float cellSizeMetres = TerrainTileData.GrassCoverCellSizeMetres;
        byte[] cellBytes = new byte[TerrainTileData.GrassCoverByteCount];
        int totalCellCount = cellsPerSide * cellsPerSide;

        // Three causes, each with its own margin: water (grown), road/painted dirt (5-point probe, grown by RoadEdgeMarginMetres), and everything else the cover biome rejects (cliff clearance, areas, off tile; not grown).
        bool[] waterCells = new bool[totalCellCount];
        bool[] roadOrPaintCells = new bool[totalCellCount];
        bool[] otherHardCells = new bool[totalCellCount];
        int roadBlockedGrassCellCount = 0;
        int paintedLayerBlockedCellCount = 0;
        int cliffRockBlockedCellCount = 0;
        float[] probeOffsetsX = { 0f, RoadProbeOffsetMetres, -RoadProbeOffsetMetres, 0f, 0f };
        float[] probeOffsetsZ = { 0f, 0f, 0f, RoadProbeOffsetMetres, -RoadProbeOffsetMetres };
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                int cellIndex = cellZ * cellsPerSide + cellX;
                float worldX = sampler.WorldRect.xMin + (cellX + 0.5f) * cellSizeMetres;
                float worldZ = sampler.WorldRect.yMin + (cellZ + 0.5f) * cellSizeMetres;
                if (sampler.IsOnWaterSurfaceOverlay(worldX, worldZ))
                {
                    waterCells[cellIndex] = true;
                    continue;
                }

                if (sampler.IsOnCliffRock(worldX, worldZ)) cliffRockBlockedCellCount++;

                float dirtProbe;
                float grassProbe;
                float forestProbe;
                float stoneProbe;
                float special1Probe;
                bool biomeAvailable = sampler.TryGetGrassCoverBiome(worldX, worldZ, out dirtProbe, out grassProbe, out forestProbe, out stoneProbe, out special1Probe);
                if (!biomeAvailable)
                {
                    otherHardCells[cellIndex] = true;
                    continue;
                }

                bool onRoad = false;
                bool paintedDirt = false;
                for (int probeIndex = 0; probeIndex < probeOffsetsX.Length; probeIndex++)
                {
                    float probeX = worldX + probeOffsetsX[probeIndex];
                    float probeZ = worldZ + probeOffsetsZ[probeIndex];
                    onRoad |= sampler.IsOnRoad(probeX, probeZ);
                    // The painted layer is what the ground shows there; painted dirt never grows anything, whatever the composite probe said.
                    TerrainSplatLayer paintedLayer;
                    paintedDirt |= sampler.TryGetPaintedLayer(probeX, probeZ, out paintedLayer) && paintedLayer == TerrainSplatLayer.Dirt;
                }
                if (onRoad && grassProbe >= GrassCardMinimumSplatValue) roadBlockedGrassCellCount++;
                if (paintedDirt) paintedLayerBlockedCellCount++;
                roadOrPaintCells[cellIndex] = onRoad || paintedDirt;
            }
        }

        BiomeBorderForCover biomeBorder = ResolveBiomeBorderForCover(profile, sampler);
        tileData.paletteFirstOtherBiome = biomeBorder.firstOtherPalette;
        tileData.paletteSecondOtherBiome = biomeBorder.secondOtherPalette;

        bool[] grownWaterCells = GrowBlockedCells(waterCells, cellsPerSide, Mathf.CeilToInt(WaterEdgeMarginMetres / cellSizeMetres));
        bool[] grownRoadOrPaintCells = GrowBlockedCells(roadOrPaintCells, cellsPerSide, Mathf.CeilToInt(RoadEdgeMarginMetres / cellSizeMetres));

        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                int cellIndex = cellZ * cellsPerSide + cellX;
                float worldX = sampler.WorldRect.xMin + (cellX + 0.5f) * cellSizeMetres;
                float worldZ = sampler.WorldRect.yMin + (cellZ + 0.5f) * cellSizeMetres;
                int byteIndex = cellIndex * bytesPerCell;

                float dirt;
                float grass;
                float forest;
                float stone;
                float special1;
                if (grownWaterCells[cellIndex] || grownRoadOrPaintCells[cellIndex] || otherHardCells[cellIndex]
                    || !sampler.TryGetGrassCoverBiome(worldX, worldZ, out dirt, out grass, out forest, out stone, out special1))
                {
                    cellBytes[byteIndex] = TerrainTileData.GrassCoverNoLayer;
                    cellBytes[byteIndex + 1] = 0;
                    continue;
                }

                byte dominantLayerIndex = 0;
                if (grass >= GrassCardMinimumSplatValue) dominantLayerIndex = 1;
                else if (forest > 0f) dominantLayerIndex = 2;
                else if (stone > 0f) dominantLayerIndex = 3;
                else if (special1 > 0f) dominantLayerIndex = 4;

                cellBytes[byteIndex] = GrassCoverGrid.WithBiomeSlot(dominantLayerIndex, BiomeSlotOfCell(biomeBorder, sampler, worldX, worldZ));
                byte areaId = sampler.AreaIdAt(worldX, worldZ);
                if (areaId == 0 && dominantLayerIndex == 4) areaId = FarmParcelCodeAt(profile, worldX, worldZ);
                cellBytes[byteIndex + 1] = areaId;
            }
        }

        int finalGrassCellCount = CountGrassCells(cellBytes);

        // Ramp cell = surface offset between RampMinimumOffsetMetres and PlateauTopFractionOfMaximumOffset x the tile's maximum offset; plateau top = at or above that fraction.
        float[] grassCellSurfaceOffsets = new float[totalCellCount];
        float tileMaximumSurfaceOffset = 0f;
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                int cellIndex = cellZ * cellsPerSide + cellX;
                if (GrassCoverGrid.LayerOf(cellBytes[cellIndex * bytesPerCell]) != 1) continue;
                float worldX = sampler.WorldRect.xMin + (cellX + 0.5f) * cellSizeMetres;
                float worldZ = sampler.WorldRect.yMin + (cellZ + 0.5f) * cellSizeMetres;
                float surfaceOffset = sampler.SurfaceOffsetAt(worldX, worldZ);
                grassCellSurfaceOffsets[cellIndex] = surfaceOffset;
                tileMaximumSurfaceOffset = Mathf.Max(tileMaximumSurfaceOffset, surfaceOffset);
            }
        }
        int cellsOnPlateauTops = 0;
        int cellsOnRamps = 0;
        float minimumCardHeightMetres = float.MaxValue;
        float maximumCardHeightMetres = float.MinValue;
        float plateauTopThreshold = PlateauTopFractionOfMaximumOffset * tileMaximumSurfaceOffset;
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                int cellIndex = cellZ * cellsPerSide + cellX;
                if (GrassCoverGrid.LayerOf(cellBytes[cellIndex * bytesPerCell]) != 1) continue;
                float worldX = sampler.WorldRect.xMin + (cellX + 0.5f) * cellSizeMetres;
                float worldZ = sampler.WorldRect.yMin + (cellZ + 0.5f) * cellSizeMetres;
                float surfaceOffset = grassCellSurfaceOffsets[cellIndex];
                if (tileMaximumSurfaceOffset > RampMinimumOffsetMetres && surfaceOffset >= plateauTopThreshold) cellsOnPlateauTops++;
                else if (surfaceOffset > RampMinimumOffsetMetres) cellsOnRamps++;
                float cardHeightMetres = tileData.SampleBilinear(worldX, worldZ) + TerrainTileData.GroundTopHeightMetres + surfaceOffset;
                minimumCardHeightMetres = Mathf.Min(minimumCardHeightMetres, cardHeightMetres);
                maximumCardHeightMetres = Mathf.Max(maximumCardHeightMetres, cardHeightMetres);
            }
        }
        if (finalGrassCellCount == 0)
        {
            minimumCardHeightMetres = 0f;
            maximumCardHeightMetres = 0f;
        }

        LastTileStats = new GrassCoverBakeStats
        {
            totalCells = totalCellCount,
            grassCells = finalGrassCellCount,
            cellsBlockedByRoad = roadBlockedGrassCellCount,
            cellsBlockedByPaintedLayer = paintedLayerBlockedCellCount,
            cellsBlockedByCliffRock = cliffRockBlockedCellCount,
            cellsBlockedByOtherCauses = Mathf.Max(0, totalCellCount - finalGrassCellCount - roadBlockedGrassCellCount - paintedLayerBlockedCellCount - cliffRockBlockedCellCount),
            cellsOnPlateauTops = cellsOnPlateauTops,
            cellsOnRamps = cellsOnRamps,
            minCardHeightMetres = minimumCardHeightMetres,
            maxCardHeightMetres = maximumCardHeightMetres
        };

        tileData.grassCoverCells = cellBytes;
        EditorUtility.SetDirty(tileData);
        AssetDatabase.SaveAssetIfDirty(tileData);
    }
}
#endif
