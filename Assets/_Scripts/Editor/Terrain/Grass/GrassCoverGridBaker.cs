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
}

public static class GrassCoverGridBaker
{
    public static GrassCoverBakeStats LastTileStats;

    private const float EdgeMarginMetres = 0.5f;
    // Read from the composited mask coverage (not the SDF); the ground shader's tone overlay uses the grass layer's final blend weight on the same ground.
    private const float GrassCardMinimumSplatValue = 0.15f;

    public static void BakeTile(TerrainTile tile)
    {
        TerrainTileSampler sampler = new TerrainTileSampler(tile, true);
        BakeFromSampler(tile.tileData, sampler);
    }

    // Deliberately no revision bump and no SaveAssets: a bump would trigger a re-composite of the tile.
    public static void BakeFromSampler(TerrainTileData tileData, TerrainTileSampler sampler)
    {
        int cellsPerSide = TerrainTileData.GrassCoverCellsPerSide;
        int bytesPerCell = TerrainTileData.GrassCoverBytesPerCell;
        float cellSizeMetres = TerrainTileData.GrassCoverCellSizeMetres;
        byte[] cellBytes = new byte[TerrainTileData.GrassCoverByteCount];

        // Water, ramps, wall/rim clearance (TryGetBiome) and roads are blocked, then grown by a margin so no card hangs over an edge.
        bool[] blockedCells = new bool[cellsPerSide * cellsPerSide];
        int roadBlockedGrassCellCount = 0;
        int paintedLayerBlockedCellCount = 0;
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                float worldX = sampler.WorldRect.xMin + (cellX + 0.5f) * cellSizeMetres;
                float worldZ = sampler.WorldRect.yMin + (cellZ + 0.5f) * cellSizeMetres;
                float dirtProbe;
                float grassProbe;
                float forestProbe;
                float stoneProbe;
                bool biomeAvailable = sampler.TryGetBiome(worldX, worldZ, out dirtProbe, out grassProbe, out forestProbe, out stoneProbe);
                bool onRoad = sampler.IsOnRoad(worldX, worldZ);
                if (biomeAvailable && onRoad && grassProbe >= GrassCardMinimumSplatValue) roadBlockedGrassCellCount++;
                // The painted layer is what the ground shows there; painted dirt never grows anything, whatever the composite probe said.
                TerrainSplatLayer paintedLayer;
                bool paintedDirt = sampler.TryGetPaintedLayer(worldX, worldZ, out paintedLayer) && paintedLayer == TerrainSplatLayer.Dirt;
                if (biomeAvailable && paintedDirt) paintedLayerBlockedCellCount++;
                blockedCells[cellZ * cellsPerSide + cellX] = !biomeAvailable || onRoad || paintedDirt;
            }
        }

        int marginCells = Mathf.CeilToInt(EdgeMarginMetres / cellSizeMetres);
        bool[] blockedWithMargin = new bool[blockedCells.Length];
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
                        blockedWithMargin[growZ * cellsPerSide + growX] = true;
                    }
                }
            }
        }

        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                float worldX = sampler.WorldRect.xMin + (cellX + 0.5f) * cellSizeMetres;
                float worldZ = sampler.WorldRect.yMin + (cellZ + 0.5f) * cellSizeMetres;
                int byteIndex = (cellZ * cellsPerSide + cellX) * bytesPerCell;

                float dirt;
                float grass;
                float forest;
                float stone;
                float special1;
                if (blockedWithMargin[cellZ * cellsPerSide + cellX]
                    || !sampler.TryGetBiome(worldX, worldZ, out dirt, out grass, out forest, out stone, out special1))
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

                cellBytes[byteIndex] = dominantLayerIndex;
                cellBytes[byteIndex + 1] = sampler.AreaIdAt(worldX, worldZ);
            }
        }

        // Second pass over a copy: any grass cell within the margin of a non-grass cell (dirt, stone, forest, no layer) is blocked.
        // Neighbours off the tile border count as grass so the dilation never reaches past the tile.
        byte[] cellBytesBeforeDilation = (byte[])cellBytes.Clone();
        int nonGrassMarginCells = Mathf.Max(1, Mathf.CeilToInt(EdgeMarginMetres / cellSizeMetres));
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                int cellByteIndex = (cellZ * cellsPerSide + cellX) * bytesPerCell;
                if (cellBytesBeforeDilation[cellByteIndex] != 1) continue;
                bool touchesNonGrass = false;
                int neighbourMinZ = Mathf.Max(0, cellZ - nonGrassMarginCells);
                int neighbourMaxZ = Mathf.Min(cellsPerSide - 1, cellZ + nonGrassMarginCells);
                int neighbourMinX = Mathf.Max(0, cellX - nonGrassMarginCells);
                int neighbourMaxX = Mathf.Min(cellsPerSide - 1, cellX + nonGrassMarginCells);
                for (int neighbourZ = neighbourMinZ; neighbourZ <= neighbourMaxZ && !touchesNonGrass; neighbourZ++)
                {
                    for (int neighbourX = neighbourMinX; neighbourX <= neighbourMaxX; neighbourX++)
                    {
                        if (cellBytesBeforeDilation[(neighbourZ * cellsPerSide + neighbourX) * bytesPerCell] != 1)
                        {
                            touchesNonGrass = true;
                            break;
                        }
                    }
                }
                if (touchesNonGrass)
                {
                    cellBytes[cellByteIndex] = TerrainTileData.GrassCoverNoLayer;
                    cellBytes[cellByteIndex + 1] = 0;
                }
            }
        }

        int totalCellCount = cellsPerSide * cellsPerSide;
        int finalGrassCellCount = 0;
        for (int cellIndex = 0; cellIndex < totalCellCount; cellIndex++)
        {
            if (cellBytes[cellIndex * bytesPerCell] == 1) finalGrassCellCount++;
        }
        LastTileStats = new GrassCoverBakeStats
        {
            totalCells = totalCellCount,
            grassCells = finalGrassCellCount,
            cellsBlockedByRoad = roadBlockedGrassCellCount,
            cellsBlockedByPaintedLayer = paintedLayerBlockedCellCount,
            cellsBlockedByOtherCauses = totalCellCount - finalGrassCellCount - roadBlockedGrassCellCount - paintedLayerBlockedCellCount
        };

        tileData.grassCoverCells = cellBytes;
        EditorUtility.SetDirty(tileData);
        AssetDatabase.SaveAssetIfDirty(tileData);
    }
}
#endif
