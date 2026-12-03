#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class GrassCoverGridBaker
{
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
                if (!sampler.TryGetBiome(worldX, worldZ, out dirt, out grass, out forest, out stone, out special1))
                {
                    cellBytes[byteIndex] = TerrainTileData.GrassCoverNoLayer;
                    cellBytes[byteIndex + 1] = 0;
                    continue;
                }

                byte dominantLayerIndex = 0;
                if (grass > 0f) dominantLayerIndex = 1;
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
