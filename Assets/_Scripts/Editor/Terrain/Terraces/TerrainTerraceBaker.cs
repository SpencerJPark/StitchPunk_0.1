#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Rebuilds the tiles whose terrace data changed, once the edits settle.
[InitializeOnLoad]
public static class TerrainTerraceBaker
{
    private const double DebounceSeconds = 0.25;

    private static readonly HashSet<Vector2Int> pendingTiles = new HashSet<Vector2Int>();
    private static double lastEventTime;
    private static bool updateHooked;

    static TerrainTerraceBaker()
    {
        TerrainTerraceEvents.TerraceChanged -= OnTerraceChanged;
        TerrainTerraceEvents.TerraceChanged += OnTerraceChanged;
    }

    public static void RebuildTiles(IEnumerable<Vector2Int> tiles)
    {
        foreach (Vector2Int tileCoordinate in tiles)
        {
            TerrainTile tile = TerrainTileCreator.FindTileAt(tileCoordinate);
            if (tile != null) RecompositeAndRebuild(tile);
        }
    }

    private static void RecompositeAndRebuild(TerrainTile tile)
    {
        TerrainPlateauTopPaint.RecompositeIfPlateauTopPaintMayHaveChanged(tile);
        TerrainTileBuilder.Rebuild(tile);
    }

    private static void OnTerraceChanged(Vector2Int tileCoordinate)
    {
        if (TerrainRebakeGate.SecondsSinceLastLoadEvent < 30.0) Debug.Log("[TerrainRebake] startup event: terrace tile " + tileCoordinate);
        pendingTiles.Add(tileCoordinate);
        lastEventTime = EditorApplication.timeSinceStartup;
        if (!updateHooked)
        {
            updateHooked = true;
            EditorApplication.update += TickDebounce;
        }
    }

    private static void TickDebounce()
    {
        if (EditorApplication.timeSinceStartup - lastEventTime < DebounceSeconds)
        {
            return;
        }

        if (Application.isPlaying || EditorApplication.isCompiling)
        {
            return;
        }

        EditorApplication.update -= TickDebounce;
        updateHooked = false;

        List<Vector2Int> tilesToRebuild = new List<Vector2Int>(pendingTiles);
        pendingTiles.Clear();
        RebuildTilesWithCancelableProgress(tilesToRebuild);
    }

    // A tile rebuild can take a minute; without a bar Unity only shows "Waiting for user code".
    // Cancel leaves the unbuilt tiles pending for the next terrace event or the menu.
    private static void RebuildTilesWithCancelableProgress(List<Vector2Int> tilesToRebuild)
    {
        int tilesBuiltCount = 0;
        try
        {
            for (int tileIndex = 0; tileIndex < tilesToRebuild.Count; tileIndex++)
            {
                Vector2Int tileCoordinate = tilesToRebuild[tileIndex];
                float progressFraction = (float)tileIndex / tilesToRebuild.Count;
                string progressMessage = "Tile " + tileCoordinate + " (" + (tileIndex + 1) + " of " + tilesToRebuild.Count + ")";
                if (EditorUtility.DisplayCancelableProgressBar("Rebuilding terraced tiles", progressMessage, progressFraction))
                {
                    break;
                }

                TerrainTile tile = TerrainTileCreator.FindTileAt(tileCoordinate);
                if (tile != null) RecompositeAndRebuild(tile);
                tilesBuiltCount++;
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            for (int remainingIndex = tilesBuiltCount; remainingIndex < tilesToRebuild.Count; remainingIndex++)
            {
                pendingTiles.Add(tilesToRebuild[remainingIndex]);
            }

            if (tilesBuiltCount < tilesToRebuild.Count)
            {
                Debug.Log("[TerrainRebake] terrace rebuild cancelled; " + (tilesToRebuild.Count - tilesBuiltCount) + " tiles stay pending.");
            }
        }
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Terraces/Rebuild All Open Tiles")]
    private static void RebuildAllOpenTiles()
    {
        TerrainTile[] openTiles = Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude);
        int terracedCount = 0;
        foreach (TerrainTile tile in openTiles)
        {
            RecompositeAndRebuild(tile);
            if (TerrainTileBuilder.LastBuildWasSurface) terracedCount++;
        }
        Debug.Log("Terraces: rebuilt " + openTiles.Length + " open tiles, " + terracedCount + " took the plateau surface path.");
    }
}
#endif
