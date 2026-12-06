using System;

public struct TerrainEdgeBufferRule
{
    public byte biomeA;
    public byte biomeB;
    public byte bufferBiome;
    // Only width 1 is implemented; larger widths are ignored.
    public int bufferWidthCorners;
}

public static class TerrainEdgeCornerCleanup
{
    public const byte UnsetCornerId = 255;

    // Components below the min size are absorbed by their commonest neighbour id; one fully enclosed by a single other biome (a hole) uses minHoleCorners instead of minIslandCorners.
    // Scratch: one visited array plus one component-cell list per call.
    public static void Clean(byte[] cornerIds, bool[] cornerIsPainted, int cornersPerSide, int minIslandCorners, int minHoleCorners, TerrainEdgeBufferRule[] bufferRules)
    {
        RemoveSmallComponents(cornerIds, cornerIsPainted, cornersPerSide, minIslandCorners, minHoleCorners);
        ApplyBufferRules(cornerIds, cornerIsPainted, cornersPerSide, bufferRules);
    }

    private static void RemoveSmallComponents(byte[] cornerIds, bool[] cornerIsPainted, int cornersPerSide, int minIslandCorners, int minHoleCorners)
    {
        int cornerCount = cornersPerSide * cornersPerSide;
        bool[] visited = new bool[cornerCount];
        int[] componentCells = new int[cornerCount];
        Span<int> neighbourCounts = stackalloc int[256];

        for (int startIndex = 0; startIndex < cornerCount; startIndex++)
        {
            byte componentId = cornerIds[startIndex];
            if (visited[startIndex] || componentId == UnsetCornerId)
            {
                continue;
            }

            neighbourCounts.Clear();
            int componentSize = 0;
            bool containsPainted = false;
            bool touchesGridEdgeOrUnset = false;
            visited[startIndex] = true;
            componentCells[componentSize++] = startIndex;

            for (int readIndex = 0; readIndex < componentSize; readIndex++)
            {
                int cellIndex = componentCells[readIndex];
                if (cornerIsPainted[cellIndex])
                {
                    containsPainted = true;
                }

                int cellX = cellIndex % cornersPerSide;
                int cellY = cellIndex / cornersPerSide;
                for (int direction = 0; direction < 4; direction++)
                {
                    int neighbourX = cellX + (direction == 0 ? 1 : direction == 1 ? -1 : 0);
                    int neighbourY = cellY + (direction == 2 ? 1 : direction == 3 ? -1 : 0);
                    if (neighbourX < 0 || neighbourY < 0 || neighbourX >= cornersPerSide || neighbourY >= cornersPerSide)
                    {
                        touchesGridEdgeOrUnset = true;
                        continue;
                    }

                    int neighbourIndex = neighbourY * cornersPerSide + neighbourX;
                    byte neighbourId = cornerIds[neighbourIndex];
                    if (neighbourId == UnsetCornerId)
                    {
                        touchesGridEdgeOrUnset = true;
                    }
                    else if (neighbourId == componentId)
                    {
                        if (!visited[neighbourIndex])
                        {
                            visited[neighbourIndex] = true;
                            componentCells[componentSize++] = neighbourIndex;
                        }
                    }
                    else
                    {
                        neighbourCounts[neighbourId]++;
                    }
                }
            }

            if (containsPainted)
            {
                continue;
            }

            int distinctNeighbourIds = 0;
            int bestNeighbourId = -1;
            int bestNeighbourCount = 0;
            for (int candidateId = 0; candidateId < 255; candidateId++)
            {
                int candidateCount = neighbourCounts[candidateId];
                if (candidateCount == 0)
                {
                    continue;
                }

                distinctNeighbourIds++;
                if (candidateCount > bestNeighbourCount)
                {
                    bestNeighbourCount = candidateCount;
                    bestNeighbourId = candidateId;
                }
            }

            if (bestNeighbourId < 0)
            {
                continue;
            }

            bool isEnclosedHole = !touchesGridEdgeOrUnset && distinctNeighbourIds == 1;
            int minimumSize = isEnclosedHole ? minHoleCorners : minIslandCorners;
            if (componentSize >= minimumSize)
            {
                continue;
            }

            for (int cellListIndex = 0; cellListIndex < componentSize; cellListIndex++)
            {
                cornerIds[componentCells[cellListIndex]] = (byte)bestNeighbourId;
            }
        }
    }

    private static void ApplyBufferRules(byte[] cornerIds, bool[] cornerIsPainted, int cornersPerSide, TerrainEdgeBufferRule[] bufferRules)
    {
        if (bufferRules == null)
        {
            return;
        }

        for (int ruleIndex = 0; ruleIndex < bufferRules.Length; ruleIndex++)
        {
            TerrainEdgeBufferRule rule = bufferRules[ruleIndex];
            for (int cellIndex = 0; cellIndex < cornerIds.Length; cellIndex++)
            {
                if (cornerIds[cellIndex] != rule.biomeA)
                {
                    continue;
                }

                int cellX = cellIndex % cornersPerSide;
                int cellY = cellIndex / cornersPerSide;
                bool cellWasChanged = false;
                for (int offsetY = -1; offsetY <= 1 && !cellWasChanged; offsetY++)
                {
                    for (int offsetX = -1; offsetX <= 1; offsetX++)
                    {
                        int neighbourX = cellX + offsetX;
                        int neighbourY = cellY + offsetY;
                        if ((offsetX == 0 && offsetY == 0) || neighbourX < 0 || neighbourY < 0 || neighbourX >= cornersPerSide || neighbourY >= cornersPerSide)
                        {
                            continue;
                        }

                        int neighbourIndex = neighbourY * cornersPerSide + neighbourX;
                        if (cornerIds[neighbourIndex] != rule.biomeB)
                        {
                            continue;
                        }

                        if (!cornerIsPainted[neighbourIndex])
                        {
                            cornerIds[neighbourIndex] = rule.bufferBiome;
                        }
                        else if (!cornerIsPainted[cellIndex])
                        {
                            cornerIds[cellIndex] = rule.bufferBiome;
                            cellWasChanged = true;
                            break;
                        }
                    }
                }
            }
        }
    }
}
