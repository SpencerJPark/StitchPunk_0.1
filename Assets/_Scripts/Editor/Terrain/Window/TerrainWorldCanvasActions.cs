#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

public struct TerrainWorldActionResult
{
    public int doneCount;
    public string statusText;
    public float secondsPerTile;
}

public static class TerrainWorldCanvasActions
{
    const string ProgressTitle = "Terrain world";

    public static TerrainWorldActionResult GenerateMissingTiles(TerrainWorldMap map, IReadOnlyList<Vector2Int> scopeCells)
    {
        TerrainWorldActionResult result = new TerrainWorldActionResult();
        List<Vector2Int> missingCoordinates = new List<Vector2Int>();
        List<Vector2Int> candidates = ResolveScope(map, scopeCells);
        for (int index = 0; index < candidates.Count; index++)
        {
            Vector2Int coordinate = candidates[index];
            if (!map.TryGetCell(coordinate, out TerrainWorldMapCell cell) || cell.biome == null) continue;
            if (TileSceneExists(coordinate)) continue;
            missingCoordinates.Add(coordinate);
        }

        if (missingCoordinates.Count == 0)
        {
            result.statusText = "Nothing to generate: paint a biome on empty cells first";
            return result;
        }

        int generatedCount = 0;
        int skippedNoRegionCount = 0;
        Stopwatch totalWatch = Stopwatch.StartNew();
        try
        {
            TerrainTileCreator.CreateTileScenes(missingCoordinates, TerrainSplatLayer.Grass);
            for (int index = 0; index < missingCoordinates.Count; index++)
            {
                Vector2Int coordinate = missingCoordinates[index];
                EditorUtility.DisplayProgressBar(ProgressTitle, "Generating tile (" + coordinate.x + ", " + coordinate.y + ")", (float)index / missingCoordinates.Count);
                try
                {
                    TerrainRegion region = TerrainGenerateTool.RegionCoveringTile(coordinate);
                    if (region == null)
                    {
                        skippedNoRegionCount++;
                    }
                    else if (TerrainGenerateTool.GenerateOneTile(region, coordinate, false))
                    {
                        generatedCount++;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
                // Tile scenes the create step opened are closed again so a big batch does not pile up open scenes.
                if (TerrainTileCreator.FindTileAt(coordinate) != null)
                {
                    TerrainTilesPanel.SaveAndCloseTile(coordinate);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        totalWatch.Stop();

        TerrainWorldMapAssets.RefreshBiomeOverrides();
        result.doneCount = generatedCount;
        result.secondsPerTile = generatedCount > 0 ? (float)totalWatch.Elapsed.TotalSeconds / generatedCount : 0f;
        result.statusText = "Generated " + generatedCount + " tiles, " + skippedNoRegionCount + " skipped (no procedural region)";
        if (generatedCount > 0)
        {
            string grassReport = TerrainTestWorldBuilder.AddGrassToOpenWorldAndReport();
            Debug.Log("[Terrain] " + grassReport);
            if (grassReport.Contains("REFUSED") || grassReport.Contains("FAILED")) result.statusText += ". Grass set-up did not complete, see the console";
        }
        return result;
    }

    public static TerrainWorldActionResult RerollTiles(TerrainWorldMap map, IReadOnlyList<Vector2Int> scopeCells)
    {
        TerrainWorldActionResult result = new TerrainWorldActionResult();
        List<Vector2Int> candidates = ResolveScope(map, scopeCells);
        List<Vector2Int> withTile = new List<Vector2Int>();
        int noTileCount = 0;
        for (int index = 0; index < candidates.Count; index++)
        {
            if (TileSceneExists(candidates[index])) withTile.Add(candidates[index]);
            else noTileCount++;
        }

        List<Vector2Int> skippedLocked = new List<Vector2Int>();
        List<Vector2Int> skippedHandAuthored = new List<Vector2Int>();
        List<Vector2Int> targets = TerrainWorldMapLogic.PickRerollTargets(map, withTile, IsTileHandAuthored, skippedLocked, skippedHandAuthored);

        int rerolledCount = 0;
        int noRegionCount = 0;
        Stopwatch totalWatch = Stopwatch.StartNew();
        try
        {
            for (int index = 0; index < targets.Count; index++)
            {
                Vector2Int coordinate = targets[index];
                EditorUtility.DisplayProgressBar(ProgressTitle, "Rerolling tile (" + coordinate.x + ", " + coordinate.y + ")", (float)index / targets.Count);
                try
                {
                    Undo.RecordObject(map, "Reroll tiles");
                    TerrainWorldMapCell cell;
                    if (!map.TryGetCell(coordinate, out cell))
                    {
                        cell = new TerrainWorldMapCell();
                        cell.coordinate = coordinate;
                        cell.biome = null;
                        cell.locked = false;
                    }
                    cell.seedOffset = TerrainWorldMapLogic.NextSeedOffset(cell.seedOffset, coordinate);
                    map.SetCell(cell);
                    EditorUtility.SetDirty(map);

                    TerrainRegion region = TerrainGenerateTool.RegionCoveringTile(coordinate);
                    if (region == null)
                    {
                        noRegionCount++;
                        continue;
                    }

                    bool wasOpen = TerrainTileCreator.FindTileAt(coordinate) != null;
                    Stopwatch tileWatch = Stopwatch.StartNew();
                    string stepReport;
                    bool succeeded = TerrainGenerateTool.RerollOneTileFully(region, coordinate, cell.seedOffset, out stepReport);
                    if (!wasOpen) TerrainTilesPanel.SaveAndCloseTile(coordinate);
                    tileWatch.Stop();
                    Debug.Log("[Terrain] Reroll tile (" + coordinate.x + ", " + coordinate.y + "): " + tileWatch.Elapsed.TotalSeconds.ToString("F1") + " s\n" + stepReport);
                    if (succeeded) rerolledCount++;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        totalWatch.Stop();
        AssetDatabase.SaveAssets();
        TerrainWorldMapAssets.RefreshBiomeOverrides();

        double totalSeconds = totalWatch.Elapsed.TotalSeconds;
        result.doneCount = rerolledCount;
        result.secondsPerTile = rerolledCount > 0 ? (float)(totalSeconds / rerolledCount) : 0f;

        StringBuilder status = new StringBuilder();
        status.Append("Rerolled ").Append(rerolledCount).Append(" tiles in ").Append(totalSeconds.ToString("F1")).Append(" s");
        if (rerolledCount > 0) status.Append(" (").Append(result.secondsPerTile.ToString("F1")).Append(" s per tile)");
        status.Append('.');
        if (skippedLocked.Count > 0) status.Append(" Skipped locked: ").Append(FormatCoordinates(skippedLocked)).Append('.');
        if (skippedHandAuthored.Count > 0) status.Append(" Skipped hand-authored: ").Append(FormatCoordinates(skippedHandAuthored)).Append('.');
        if (noRegionCount > 0) status.Append(" No procedural region: ").Append(noRegionCount).Append('.');
        if (noTileCount > 0) status.Append(" No tile: ").Append(noTileCount).Append('.');
        result.statusText = status.ToString();
        return result;
    }

    public static string SetLocked(TerrainWorldMap map, IReadOnlyList<Vector2Int> cells, bool locked)
    {
        int count = cells == null ? 0 : cells.Count;
        if (count == 0) return locked ? "Locked 0 cells" : "Unlocked 0 cells";

        Undo.RecordObject(map, locked ? "Lock cells" : "Unlock cells");
        for (int index = 0; index < count; index++)
        {
            TerrainWorldMapCell cell;
            if (!map.TryGetCell(cells[index], out cell))
            {
                if (!locked) continue;
                cell = new TerrainWorldMapCell();
                cell.coordinate = cells[index];
                cell.biome = null;
            }
            cell.locked = locked;
            map.SetCell(cell);
        }
        EditorUtility.SetDirty(map);
        TerrainWorldMapAssets.RefreshBiomeOverrides();
        return (locked ? "Locked " : "Unlocked ") + count + " cells";
    }

    static List<Vector2Int> ResolveScope(TerrainWorldMap map, IReadOnlyList<Vector2Int> scopeCells)
    {
        List<Vector2Int> resolved = new List<Vector2Int>();
        if (scopeCells == null || scopeCells.Count == 0)
        {
            for (int index = 0; index < map.cells.Count; index++) resolved.Add(map.cells[index].coordinate);
        }
        else
        {
            for (int index = 0; index < scopeCells.Count; index++) resolved.Add(scopeCells[index]);
        }
        return resolved;
    }

    static bool TileSceneExists(Vector2Int coordinate)
    {
        return AssetDatabase.LoadAssetAtPath<SceneAsset>(TerrainTileAssets.TileScenePath(coordinate)) != null;
    }

    static bool IsTileHandAuthored(Vector2Int coordinate)
    {
        TerrainTileData tileData = AssetDatabase.LoadAssetAtPath<TerrainTileData>(TerrainTileAssets.TileDataPath(coordinate));
        return tileData != null && tileData.handAuthored;
    }

    static string FormatCoordinates(List<Vector2Int> coordinates)
    {
        StringBuilder text = new StringBuilder();
        for (int index = 0; index < coordinates.Count; index++)
        {
            if (index > 0) text.Append(", ");
            text.Append('(').Append(coordinates[index].x).Append(", ").Append(coordinates[index].y).Append(')');
        }
        return text.ToString();
    }
}
#endif
