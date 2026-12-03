#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class GrassCoverGridBaker
{
    private const float EdgeMarginMetres = 0.5f;
    // Must match the ground shader's grass tone overlay, which reaches full strength at splat grass 0.15.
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
                blockedCells[cellZ * cellsPerSide + cellX] =
                    !sampler.TryGetBiome(worldX, worldZ, out dirtProbe, out grassProbe, out forestProbe, out stoneProbe)
                    || sampler.IsOnRoad(worldX, worldZ);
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

        tileData.grassCoverCells = cellBytes;
        EditorUtility.SetDirty(tileData);
        AssetDatabase.SaveAssetIfDirty(tileData);
    }
}
#endif
