using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct TerrainWorldMapCell
{
    public Vector2Int coordinate;
    public TerrainBiome biome;
    public int seedOffset;
    public bool locked;
}

[CreateAssetMenu(menuName = "Terrain/World Map")]
public sealed class TerrainWorldMap : ScriptableObject
{
    public List<TerrainWorldMapCell> cells = new List<TerrainWorldMapCell>();

    public bool TryGetCell(Vector2Int coordinate, out TerrainWorldMapCell cell)
    {
        for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
        {
            if (cells[cellIndex].coordinate == coordinate)
            {
                cell = cells[cellIndex];
                return true;
            }
        }
        cell = default(TerrainWorldMapCell);
        return false;
    }

    public void SetCell(TerrainWorldMapCell cell)
    {
        for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
        {
            if (cells[cellIndex].coordinate == cell.coordinate)
            {
                cells[cellIndex] = cell;
                return;
            }
        }
        cells.Add(cell);
    }

    public bool RemoveCell(Vector2Int coordinate)
    {
        for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
        {
            if (cells[cellIndex].coordinate == coordinate)
            {
                cells.RemoveAt(cellIndex);
                return true;
            }
        }
        return false;
    }
}
