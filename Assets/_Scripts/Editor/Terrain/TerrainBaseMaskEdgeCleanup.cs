#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

public static class TerrainBaseMaskEdgeCleanup
{
    public const float EdgeCellSizeMetres = 2f;

    public static void RemoveSpeckleAndInsertBuffersOnTwoMetreEdgeCells(TerrainEdgePairTable table, float tileSizeMetres, int resolution, Color32[] mask)
    {
        if (table == null) return;
        int cellsPerSide = Mathf.RoundToInt(tileSizeMetres / EdgeCellSizeMetres);
        int texelsPerCell = resolution / cellsPerSide;
        if (cellsPerSide < 3 || texelsPerCell < 1 || texelsPerCell * cellsPerSide != resolution) return;

        byte[] originalCellLayers = new byte[cellsPerSide * cellsPerSide];
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
                originalCellLayers[cellZ * cellsPerSide + cellX] = MajorityLayerOfCell(mask, resolution, cellX * texelsPerCell, cellZ * texelsPerCell, texelsPerCell);

        TerrainEdgeBufferRule[] bufferRules = new TerrainEdgeBufferRule[table.adjacencyRules.Count];
        for (int ruleIndex = 0; ruleIndex < bufferRules.Length; ruleIndex++)
        {
            TerrainEdgeAdjacencyRule rule = table.adjacencyRules[ruleIndex];
            bufferRules[ruleIndex] = new TerrainEdgeBufferRule { biomeA = (byte)rule.layerA, biomeB = (byte)rule.layerB, bufferBiome = (byte)rule.bufferLayer, bufferWidthCorners = rule.bufferWidthCorners };
        }

        byte[] cleanedCellLayers = (byte[])originalCellLayers.Clone();
        TerrainEdgeCornerCleanup.Clean(cleanedCellLayers, new bool[cleanedCellLayers.Length], cellsPerSide, table.minIslandCorners, table.minHoleCorners, bufferRules);

        for (int cellZ = 1; cellZ < cellsPerSide - 1; cellZ++)
        {
            for (int cellX = 1; cellX < cellsPerSide - 1; cellX++)
            {
                int cellIndex = cellZ * cellsPerSide + cellX;
                if (cleanedCellLayers[cellIndex] == originalCellLayers[cellIndex]) continue;
                Color32 newColour = TerrainSplatCodec.ColourOfLayer((TerrainSplatLayer)cleanedCellLayers[cellIndex]);
                for (int texelZ = 0; texelZ < texelsPerCell; texelZ++)
                    for (int texelX = 0; texelX < texelsPerCell; texelX++)
                        mask[(cellZ * texelsPerCell + texelZ) * resolution + cellX * texelsPerCell + texelX] = newColour;
            }
        }
    }

    private static TerrainSplatLayer LayerOfTexel(Color32 texel)
    {
        if (TerrainSplatCodec.IsSpecial1Texel(texel)) return TerrainSplatLayer.Special1;
        if (texel.r > 127) return TerrainSplatLayer.Grass;
        if (texel.g > 127) return TerrainSplatLayer.Forest;
        if (texel.b > 127) return TerrainSplatLayer.Stone;
        return TerrainSplatLayer.Dirt;
    }

    private static byte MajorityLayerOfCell(Color32[] mask, int resolution, int firstTexelX, int firstTexelZ, int texelsPerCell)
    {
        int[] counts = new int[5];
        for (int texelZ = 0; texelZ < texelsPerCell; texelZ++)
            for (int texelX = 0; texelX < texelsPerCell; texelX++)
                counts[(int)LayerOfTexel(mask[(firstTexelZ + texelZ) * resolution + firstTexelX + texelX])]++;
        int bestLayer = 0;
        for (int layer = 1; layer < counts.Length; layer++)
            if (counts[layer] > counts[bestLayer]) bestLayer = layer;
        return (byte)bestLayer;
    }
}
#endif
