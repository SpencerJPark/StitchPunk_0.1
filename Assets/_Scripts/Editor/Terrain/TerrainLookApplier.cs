#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Scenes;
using UnityEditor;
using UnityEngine;

public enum TerrainLookEditKind { Texture, SizeOrColour, PlantAssignment }

public struct TerrainLookWork
{
    public bool reapplyGroundMaterial;
    public bool rebakeGrassCover;
    public bool rebakeGroundArray;
}

// Public rather than internal: there is no InternalsVisibleTo, so the tests assembly could not see it.
public struct TerrainLookTileProbe
{
    public Vector2Int coordinate;
    public bool isOpen;
    public TerrainPalette palette;
    public bool closedTileWearsPalette;
}

// Pushes an edited TerrainPalette to every tile wearing it: open tiles now, closed tiles via a persisted stale list.
public static class TerrainLookApplier
{
    private const double DebounceSeconds = 0.25;
    private const string StaleTilesRelativePath = "UserSettings/TerrainLookStaleTiles.json";

    [Serializable]
    private class StaleTileEntry
    {
        public int x;
        public int z;
        public bool needsGrassRebake;
    }

    [Serializable]
    private class StaleTileFile
    {
        public List<StaleTileEntry> entries = new List<StaleTileEntry>();
    }

    private static readonly Dictionary<TerrainPalette, TerrainLookWork> pendingWorkByPalette = new Dictionary<TerrainPalette, TerrainLookWork>();
    private static StaleTileFile staleTileFile;
    private static List<Vector2Int> staleTileCoordinates = new List<Vector2Int>();
    private static double flushDueTime;
    private static bool updateHookRegistered;

    private const double PlantAssignmentDebounceSeconds = 1.0;
    private const double AtlasRebuildDebounceSeconds = 0.5;

    private static readonly HashSet<TerrainPalette> palettesWithPlantRebakePending = new HashSet<TerrainPalette>();
    private static GroundPlantSet atlasRebuildPlantSet;
    private static bool atlasRebuildPending;
    private static double atlasRebuildDueTime;
    private static bool atlasHookRegistered;
    private static bool lastReportedBusy;

    public static event Action StaleTilesChanged;
    public static event Action BusyChanged;
    public static event Action AtlasRebuilt;

    public static bool IsBusy
    {
        get { return palettesWithPlantRebakePending.Count > 0 || atlasRebuildPending; }
    }

    public static int BusyTileCount
    {
        get
        {
            int count = 0;
            foreach (TerrainTile tile in UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
            {
                if (tile.palette != null && palettesWithPlantRebakePending.Contains(tile.palette)) count++;
            }
            return count;
        }
    }

    public static void RequestAtlasRebuild(GroundPlantSet plantSet)
    {
        if (plantSet == null) return;
        atlasRebuildPlantSet = plantSet;
        atlasRebuildPending = true;
        atlasRebuildDueTime = EditorApplication.timeSinceStartup + AtlasRebuildDebounceSeconds;
        if (!atlasHookRegistered)
        {
            atlasHookRegistered = true;
            EditorApplication.update += RebuildAtlasWhenDue;
        }
        RaiseBusyChangedIfFlipped();
    }

    private static void RebuildAtlasWhenDue()
    {
        if (EditorApplication.timeSinceStartup < atlasRebuildDueTime) return;
        EditorApplication.update -= RebuildAtlasWhenDue;
        atlasHookRegistered = false;
        GroundPlantSet plantSet = atlasRebuildPlantSet;
        atlasRebuildPlantSet = null;
        try
        {
            if (plantSet != null) GrassCardShapeSetBuilder.RebuildAtlas(plantSet);
        }
        finally
        {
            atlasRebuildPending = false;
        }
        Action rebuilt = AtlasRebuilt;
        if (rebuilt != null) rebuilt();
        RaiseBusyChangedIfFlipped();
    }

    private static void RaiseBusyChangedIfFlipped()
    {
        bool busyNow = IsBusy;
        if (busyNow == lastReportedBusy) return;
        lastReportedBusy = busyNow;
        Action changed = BusyChanged;
        if (changed != null) changed();
    }

    public static int StaleTileCount
    {
        get { return StaleTiles.Count; }
    }

    public static IReadOnlyList<Vector2Int> StaleTiles
    {
        get
        {
            EnsureStaleFileLoaded();
            return staleTileCoordinates;
        }
    }

    public static TerrainLookWork DecideWork(TerrainLookEditKind kind)
    {
        TerrainLookWork work = new TerrainLookWork();
        work.reapplyGroundMaterial = true;
        work.rebakeGrassCover = kind == TerrainLookEditKind.PlantAssignment;
        work.rebakeGroundArray = kind == TerrainLookEditKind.Texture;
        return work;
    }

    public static TerrainLookWork MergeWork(TerrainLookWork first, TerrainLookWork second)
    {
        TerrainLookWork merged = new TerrainLookWork();
        merged.reapplyGroundMaterial = first.reapplyGroundMaterial || second.reapplyGroundMaterial;
        merged.rebakeGrassCover = first.rebakeGrassCover || second.rebakeGrassCover;
        merged.rebakeGroundArray = first.rebakeGroundArray || second.rebakeGroundArray;
        return merged;
    }

    public static void NotifyPaletteEdited(TerrainPalette palette, TerrainLookEditKind kind)
    {
        if (palette == null) return;
        TerrainLookWork incoming = DecideWork(kind);
        TerrainLookWork existing;
        pendingWorkByPalette[palette] = pendingWorkByPalette.TryGetValue(palette, out existing) ? MergeWork(existing, incoming) : incoming;
        flushDueTime = EditorApplication.timeSinceStartup + (incoming.rebakeGrassCover ? PlantAssignmentDebounceSeconds : DebounceSeconds);
        if (incoming.rebakeGrassCover)
        {
            palettesWithPlantRebakePending.Add(palette);
            RaiseBusyChangedIfFlipped();
        }
        if (updateHookRegistered) return;
        updateHookRegistered = true;
        EditorApplication.update += FlushWhenDebounceElapsed;
    }

    public static void FlushForTests()
    {
        FlushPendingWork();
    }

    public static void RouteTiles(
        IReadOnlyList<TerrainLookTileProbe> tiles,
        TerrainPalette palette,
        List<TerrainLookTileProbe> toApplyNow,
        List<TerrainLookTileProbe> toMarkStale)
    {
        for (int tileIndex = 0; tileIndex < tiles.Count; tileIndex++)
        {
            TerrainLookTileProbe probe = tiles[tileIndex];
            if (probe.isOpen)
            {
                if (probe.palette == palette) toApplyNow.Add(probe);
            }
            else if (probe.closedTileWearsPalette)
            {
                toMarkStale.Add(probe);
            }
        }
    }

    public static void UpdateLookOnStaleTiles()
    {
        EnsureStaleFileLoaded();
        List<StaleTileEntry> entriesToProcess = new List<StaleTileEntry>(staleTileFile.entries);
        try
        {
            for (int entryIndex = 0; entryIndex < entriesToProcess.Count; entryIndex++)
            {
                StaleTileEntry entry = entriesToProcess[entryIndex];
                Vector2Int coordinate = new Vector2Int(entry.x, entry.z);
                EditorUtility.DisplayProgressBar("Terrain look", "Tile " + coordinate.x + ", " + coordinate.y, entryIndex / (float)entriesToProcess.Count);
                bool wasOpen = TerrainTileCreator.FindTileAt(coordinate) != null;
                if (!wasOpen && !TerrainTilesPanel.OpenTileForEdit(coordinate))
                {
                    Debug.LogWarning("[TerrainLook] Could not open tile " + coordinate + "; it stays stale.");
                    continue;
                }

                TerrainTile tile = TerrainTileCreator.FindTileAt(coordinate);
                if (tile != null)
                {
                    ApplyPaletteToTileMaterial(tile);
                    if (entry.needsGrassRebake) GrassCoverGridBaker.BakeTile(tile);
                }

                if (!wasOpen) TerrainTilesPanel.SaveAndCloseTile(coordinate);
                staleTileFile.entries.Remove(entry);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            RebuildCoordinateListAndSave();
        }
    }

    private static void FlushWhenDebounceElapsed()
    {
        if (EditorApplication.timeSinceStartup < flushDueTime) return;
        FlushPendingWork();
    }

    private static void FlushPendingWork()
    {
        if (updateHookRegistered)
        {
            EditorApplication.update -= FlushWhenDebounceElapsed;
            updateHookRegistered = false;
        }

        List<KeyValuePair<TerrainPalette, TerrainLookWork>> workItems = new List<KeyValuePair<TerrainPalette, TerrainLookWork>>(pendingWorkByPalette);
        pendingWorkByPalette.Clear();
        try
        {
            foreach (KeyValuePair<TerrainPalette, TerrainLookWork> workItem in workItems)
            {
                if (workItem.Key != null) ApplyWorkToAllTiles(workItem.Key, workItem.Value);
            }
        }
        finally
        {
            palettesWithPlantRebakePending.Clear();
            RaiseBusyChangedIfFlipped();
        }
    }

    private static void ApplyWorkToAllTiles(TerrainPalette palette, TerrainLookWork work)
    {
        if (work.rebakeGroundArray)
        {
            string arrayProblem;
            if (!TerrainPaletteGroundArray.EnsureBaked(palette, out arrayProblem))
                Debug.LogWarning("Terrain Look: could not rebake the ground texture array for palette " + palette.name + ": " + arrayProblem);
        }

        Dictionary<Vector2Int, TerrainTile> openTilesByCoordinate = new Dictionary<Vector2Int, TerrainTile>();
        List<TerrainLookTileProbe> probes = new List<TerrainLookTileProbe>();
        foreach (TerrainTile tile in UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
        {
            openTilesByCoordinate[tile.tileCoordinate] = tile;
            TerrainLookTileProbe openProbe = new TerrainLookTileProbe();
            openProbe.coordinate = tile.tileCoordinate;
            openProbe.isOpen = true;
            openProbe.palette = tile.palette;
            probes.Add(openProbe);
        }

        string palettePath = AssetDatabase.GetAssetPath(palette);
        foreach (SubScene subScene in UnityEngine.Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include))
        {
            Vector2Int coordinate;
            if (!TryParseTileCoordinate(subScene.name, out coordinate)) continue;
            if (openTilesByCoordinate.ContainsKey(coordinate)) continue;
            TerrainLookTileProbe closedProbe = new TerrainLookTileProbe();
            closedProbe.coordinate = coordinate;
            closedProbe.isOpen = false;
            closedProbe.closedTileWearsPalette = ClosedTileSceneDependsOn(coordinate, palettePath);
            probes.Add(closedProbe);
        }

        List<TerrainLookTileProbe> toApplyNow = new List<TerrainLookTileProbe>();
        List<TerrainLookTileProbe> toMarkStale = new List<TerrainLookTileProbe>();
        RouteTiles(probes, palette, toApplyNow, toMarkStale);

        if (work.reapplyGroundMaterial)
        {
            try
            {
                for (int probeIndex = 0; probeIndex < toApplyNow.Count; probeIndex++)
                {
                    TerrainLookTileProbe probe = toApplyNow[probeIndex];
                    TerrainTile tile = openTilesByCoordinate[probe.coordinate];
                    ApplyPaletteToTileMaterial(tile);
                    if (!work.rebakeGrassCover) continue;
                    EditorUtility.DisplayProgressBar("Terrain look", "Rebaking plants on tile " + probe.coordinate.x + ", " + probe.coordinate.y, probeIndex / (float)toApplyNow.Count);
                    GrassCoverGridBaker.BakeTile(tile);
                }
            }
            finally
            {
                if (work.rebakeGrassCover) EditorUtility.ClearProgressBar();
            }
        }

        // Closed tiles reference the baked array asset by guid, so they pick up the rebake by themselves; the edit kind cannot tell ground layers from cliff/fringe textures, so they stay marked stale (safe).
        if (toMarkStale.Count > 0) MarkTilesStale(toMarkStale, work.rebakeGrassCover);
    }

    private static void ApplyPaletteToTileMaterial(TerrainTile tile)
    {
        if (tile.palette == null) return;
        MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
        if (tileRenderer == null || tileRenderer.sharedMaterial == null) return;
        Material material = tileRenderer.sharedMaterial;
        tile.palette.ApplyToMaterial(material);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
    }

    private static bool ClosedTileSceneDependsOn(Vector2Int coordinate, string palettePath)
    {
        if (string.IsNullOrEmpty(palettePath)) return false;
        string[] dependencies = AssetDatabase.GetDependencies(TerrainTileAssets.TileScenePath(coordinate), false);
        return Array.IndexOf(dependencies, palettePath) >= 0;
    }

    private static bool TryParseTileCoordinate(string subSceneName, out Vector2Int coordinate)
    {
        coordinate = Vector2Int.zero;
        string[] parts = subSceneName.Split('_');
        int cellX;
        int cellZ;
        if (parts.Length != 3 || parts[0] != "Tile") return false;
        if (!int.TryParse(parts[1], out cellX) || !int.TryParse(parts[2], out cellZ)) return false;
        coordinate = new Vector2Int(cellX, cellZ);
        return true;
    }

    private static void MarkTilesStale(List<TerrainLookTileProbe> tilesToMark, bool needsGrassRebake)
    {
        EnsureStaleFileLoaded();
        foreach (TerrainLookTileProbe probe in tilesToMark)
        {
            StaleTileEntry existing = staleTileFile.entries.Find(entry => entry.x == probe.coordinate.x && entry.z == probe.coordinate.y);
            if (existing != null) existing.needsGrassRebake |= needsGrassRebake;
            else staleTileFile.entries.Add(new StaleTileEntry { x = probe.coordinate.x, z = probe.coordinate.y, needsGrassRebake = needsGrassRebake });
        }
        RebuildCoordinateListAndSave();
    }

    private static void EnsureStaleFileLoaded()
    {
        if (staleTileFile != null) return;
        staleTileFile = new StaleTileFile();
        try
        {
            if (File.Exists(StaleTilesRelativePath))
            {
                StaleTileFile loaded = JsonUtility.FromJson<StaleTileFile>(File.ReadAllText(StaleTilesRelativePath));
                if (loaded != null && loaded.entries != null) staleTileFile = loaded;
            }
        }
        catch (Exception)
        {
            staleTileFile = new StaleTileFile();
        }
        staleTileCoordinates = BuildCoordinateList();
    }

    private static List<Vector2Int> BuildCoordinateList()
    {
        List<Vector2Int> coordinates = new List<Vector2Int>();
        foreach (StaleTileEntry entry in staleTileFile.entries) coordinates.Add(new Vector2Int(entry.x, entry.z));
        return coordinates;
    }

    private static void RebuildCoordinateListAndSave()
    {
        staleTileCoordinates = BuildCoordinateList();
        try
        {
            File.WriteAllText(StaleTilesRelativePath, JsonUtility.ToJson(staleTileFile));
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[TerrainLook] Could not save the stale tile list: " + exception.Message);
        }
        Action changed = StaleTilesChanged;
        if (changed != null) changed();
    }
}
#endif
