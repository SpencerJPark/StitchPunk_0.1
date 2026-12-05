#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

public interface ITerrainLookHealthCheck
{
    bool IsFailing(out string line);
    void Fix();
}

public sealed class TerrainLookHealthCheck : ITerrainLookHealthCheck
{
    private readonly Func<string> detectFailureLineOrNull;
    private readonly Action fixAction;

    public TerrainLookHealthCheck(Func<string> detectFailureLineOrNull, Action fixAction)
    {
        this.detectFailureLineOrNull = detectFailureLineOrNull;
        this.fixAction = fixAction;
    }

    public bool IsFailing(out string line)
    {
        line = detectFailureLineOrNull();
        return line != null;
    }

    public void Fix()
    {
        fixAction();
    }
}

public static class TerrainLookHealthChecks
{
    private const string BakeSetFolder = "Assets/Textures/Terrain/_BakeSets";

    public static ITerrainLookHealthCheck[] CreateAll()
    {
        return new ITerrainLookHealthCheck[]
        {
            new TerrainLookHealthCheck(DetectMissingGrassRenderer, FixMissingGrassRenderer),
            new TerrainLookHealthCheck(DetectMissingWeatherBridge, FixMissingWeatherBridge),
            new TerrainLookHealthCheck(DetectTilesWithoutCoverGrid, FixTilesWithoutCoverGrid),
            new TerrainLookHealthCheck(DetectPaletteLayersWithoutTexture, SelectActivePalette),
            new TerrainLookHealthCheck(DetectPlantsMissingFromWorldSet, FixPlantsMissingFromWorldSet),
            new TerrainLookHealthCheck(DetectStaleBakeSets, FixStaleBakeSets),
            new TerrainLookHealthCheck(DetectStaleTiles, TerrainLookApplier.UpdateLookOnStaleTiles),
        };
    }

    public static List<string> CollectFailingLines(IReadOnlyList<ITerrainLookHealthCheck> checks)
    {
        List<string> failingLines = new List<string>();
        for (int checkIndex = 0; checkIndex < checks.Count; checkIndex++)
        {
            if (checks[checkIndex].IsFailing(out string line)) failingLines.Add(line);
        }
        return failingLines;
    }

    public static List<string> FindLayersWithoutTexture(TerrainPalette palette)
    {
        List<string> layerNames = new List<string>();
        if (palette == null) return layerNames;
        AddIfWithoutTexture(layerNames, palette.dirt, "dirt");
        AddIfWithoutTexture(layerNames, palette.grass, "grass");
        AddIfWithoutTexture(layerNames, palette.forest, "forest");
        AddIfWithoutTexture(layerNames, palette.stone, "stone");
        return layerNames;
    }

    private static void AddIfWithoutTexture(List<string> layerNames, TerrainPaletteLayer layer, string fieldName)
    {
        if (layer.layerTexture != null) return;
        layerNames.Add(string.IsNullOrEmpty(layer.displayName) ? fieldName : layer.displayName);
    }

    private static TerrainTile[] FindTiles()
    {
        return Object.FindObjectsByType<TerrainTile>(FindObjectsSortMode.None);
    }

    private static bool SceneHasTerrainTiles()
    {
        return FindTiles().Length > 0;
    }

    private static string DetectMissingGrassRenderer()
    {
        if (!SceneHasTerrainTiles()) return null;
        if (Object.FindFirstObjectByType<GrassCarpetRenderer>() != null) return null;
        return "No grass renderer in the scene";
    }

    private static void FixMissingGrassRenderer()
    {
        Debug.Log("[TerrainLook] " + GrassWorldSetup.AddGrassAndWeatherToOpenWorldAndReport());
    }

    private static string DetectMissingWeatherBridge()
    {
        if (Object.FindFirstObjectByType<WeatherShaderBridge>() != null) return null;
        return "No weather bridge in the scene";
    }

    private static void FixMissingWeatherBridge()
    {
        Debug.Log("[TerrainLook] " + GrassWorldSetup.EnsureWeatherInOpenWorldAndReport());
    }

    private static List<TerrainTile> FindTilesWithoutCoverGrid()
    {
        List<TerrainTile> tilesWithoutGrid = new List<TerrainTile>();
        foreach (TerrainTile tile in FindTiles())
        {
            if (tile.tileData != null && !tile.tileData.HasGrassCoverGrid) tilesWithoutGrid.Add(tile);
        }
        return tilesWithoutGrid;
    }

    private static string DetectTilesWithoutCoverGrid()
    {
        int count = FindTilesWithoutCoverGrid().Count;
        if (count == 0) return null;
        return count == 1 ? "1 open tile has no grass cover grid" : count + " open tiles have no grass cover grid";
    }

    private static void FixTilesWithoutCoverGrid()
    {
        foreach (TerrainTile tile in FindTilesWithoutCoverGrid()) GrassCoverGridBaker.BakeTile(tile);
    }

    private static TerrainPalette GetActivePalette()
    {
        if (!TerrainTilesPanel.TryGetActiveTile(out TerrainTile tile) || tile == null) return null;
        return tile.palette;
    }

    private static string DetectPaletteLayersWithoutTexture()
    {
        List<string> layerNames = FindLayersWithoutTexture(GetActivePalette());
        if (layerNames.Count == 0) return null;
        return "No texture on " + string.Join(", ", layerNames) + ". Pick a texture in the list above";
    }

    private static void SelectActivePalette()
    {
        TerrainPalette palette = GetActivePalette();
        if (palette == null) return;
        Selection.activeObject = palette;
        EditorGUIUtility.PingObject(palette);
    }

    private static List<TerrainBakeSet> FindStaleBakeSets()
    {
        List<TerrainBakeSet> staleSets = new List<TerrainBakeSet>();
        if (!AssetDatabase.IsValidFolder(BakeSetFolder)) return staleSets;
        string[] guids = AssetDatabase.FindAssets("t:TerrainBakeSet", new[] { BakeSetFolder });
        foreach (string guid in guids)
        {
            TerrainBakeSet set = AssetDatabase.LoadAssetAtPath<TerrainBakeSet>(AssetDatabase.GUIDToAssetPath(guid));
            if (set != null && TerrainBakeSetBaker.IsStale(set)) staleSets.Add(set);
        }
        return staleSets;
    }

    private static string DetectStaleBakeSets()
    {
        int count = FindStaleBakeSets().Count;
        if (count == 0) return null;
        return count == 1 ? "1 bake set is out of date" : count + " bake sets are out of date";
    }

    private static void FixStaleBakeSets()
    {
        foreach (TerrainBakeSet set in FindStaleBakeSets())
        {
            if (!TerrainBakeSetBaker.Bake(set, out string problem))
                Debug.LogWarning("[TerrainLook] Bake set " + set.name + " failed: " + problem);
        }
    }

    private static List<GrassCoverSettings> FindActivePaletteCoversMissingFromWorldSet(out GroundPlantSet worldSet)
    {
        worldSet = TerrainLookPlantFactory.FindWorldPlantSet();
        TerrainPalette palette = GetActivePalette();
        if (worldSet == null || palette == null) return new List<GrassCoverSettings>();
        List<GrassCoverSettings> coverPerLayer = new List<GrassCoverSettings>();
        for (int layerIndex = 0; layerIndex < TerrainPalette.LayerCount; layerIndex++)
            coverPerLayer.Add(palette.GetLayer(layerIndex).grassCover);
        GrassCoverSettings[] setCovers = worldSet.covers ?? new GrassCoverSettings[0];
        return TerrainLookPlantLogic.FindCoversMissingFromSet(coverPerLayer, setCovers);
    }

    private static string DetectPlantsMissingFromWorldSet()
    {
        GroundPlantSet worldSet;
        int count = FindActivePaletteCoversMissingFromWorldSet(out worldSet).Count;
        if (count == 0) return null;
        return count == 1 ? "A plant on this palette is not in the world's plant set" : count + " plants on this palette are not in the world's plant set";
    }

    private static void FixPlantsMissingFromWorldSet()
    {
        GroundPlantSet worldSet;
        List<GrassCoverSettings> missing = FindActivePaletteCoversMissingFromWorldSet(out worldSet);
        if (worldSet == null || missing.Count == 0) return;
        TerrainLookPlantFactory.AddCoversToSetAndRebuild(worldSet, missing);
    }

    private static string DetectStaleTiles()
    {
        int count = TerrainLookApplier.StaleTileCount;
        if (count == 0) return null;
        return count == 1 ? "1 tile does not have the current look" : count + " tiles do not have the current look";
    }
}

public sealed class TerrainLookHealthStrip : VisualElement
{
    private readonly ITerrainLookHealthCheck[] checks;
    private int failingCount;

    public int FailingCount => failingCount;

    public TerrainLookHealthStrip()
    {
        checks = TerrainLookHealthChecks.CreateAll();
        AddToClassList("terrain-look-health");
        Refresh();
    }

    public void Refresh()
    {
        Clear();
        failingCount = 0;
        foreach (ITerrainLookHealthCheck check in checks)
        {
            if (!check.IsFailing(out string line)) continue;
            failingCount++;
            ITerrainLookHealthCheck failingCheck = check;
            Add(BuildRow(true, line, failingCheck));
        }
        if (failingCount == 0) Add(BuildRow(false, "Look is up to date", null));
    }

    private VisualElement BuildRow(bool failing, string line, ITerrainLookHealthCheck check)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("terrain-look-health__row");

        VisualElement dot = new VisualElement();
        dot.AddToClassList("terrain-look-health__dot");
        dot.AddToClassList(failing ? "terrain-look-health__dot--failing" : "terrain-look-health__dot--clean");
        row.Add(dot);

        Label label = new Label(line);
        label.AddToClassList("terrain-look-health__line");
        label.tooltip = line;
        row.Add(label);

        if (check != null)
        {
            row.Add(TerrainUi.MakeSecondary("Fix", ToolkitIcons.Loop, "Fix this: " + line, () =>
            {
                check.Fix();
                Refresh();
            }));
        }
        return row;
    }
}
#endif
