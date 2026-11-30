using System;
using UnityEngine;

public static class TerrainTerraceEvents
{
    public static event Action<Vector2Int> TerraceChanged;

    public static void RaiseTerraceChanged(Vector2Int tile)
    {
        if (Application.isPlaying)
        {
            return;
        }

        TerraceChanged?.Invoke(tile);
    }

    // Which plateau moved or changed shape, for things that follow one plateau (a pond's water follows its hollow).
    public static event Action<TerrainPlateau> PlateauChanged;

    public static void RaisePlateauChanged(TerrainPlateau plateau)
    {
        if (Application.isPlaying)
        {
            return;
        }

        PlateauChanged?.Invoke(plateau);
    }
}
