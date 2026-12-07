#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using Unity.Scenes;
using SubSceneEditorUtility = Unity.Scenes.Editor.SubSceneUtility;
using SubSceneEditorInspectorUtility = Unity.Scenes.Editor.SubSceneInspectorUtility;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public enum TerrainTileCellState
{
    Empty,
    Exists,
    Open,
    Unsaved
}

public sealed class TerrainTilesPanel : TerrainToolPanel
{
    readonly TerrainWorldCanvasElement mapElement = new TerrainWorldCanvasElement();
    readonly VisualElement biomePickerRow = new VisualElement();
    readonly Label selectionStatLine;
    TerrainWorldMap currentMap;
    TerrainBiome pickedBiome;
    int strokeUndoGroup;
    int strokePaintedCellCount;
    bool strokeAccepted;
    readonly VisualElement mapGroup = new VisualElement();
    readonly VisualElement emptyState = new VisualElement();
    readonly Label overBudgetLabel;
    readonly VisualElement staleLookRow = new VisualElement();
    readonly Label staleLookBadge = new Label();
    readonly Button staleLookButton = TerrainUi.MakeSecondary("Update look", null, "Open each tile that wears an edited palette, apply the new look and save it.", TerrainLookApplier.UpdateLookOnStaleTiles);
    readonly HashSet<Vector2Int> tilesWithSceneAsset = new HashSet<Vector2Int>();
    readonly Dictionary<Vector2Int, bool> openTilesAndDirtyFlag = new Dictionary<Vector2Int, bool>();
    Vector2Int worldOriginTile = new Vector2Int(-15, -15);
    int worldTilesX = 30;
    int worldTilesZ = 30;
    IVisualElementScheduledItem refreshTimer;
    string statusText = string.Empty;

    public override string DisplayName => "Tiles";
    public override string StatusText => statusText;

    public TerrainTilesPanel()
    {
        style.flexGrow = 1f;

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("World", out actions, out body);
        Add(pane);

        actions.Add(TerrainUi.MakePrimary("Create tile...", ToolkitIcons.Plus, "Open the tile creator to add a new 100 m terrain tile", TerrainTileCreatorWindow.Open));

        body.Add(TerrainUi.MakeHint("Click a tile to edit it, a plus to grow the world, right click for more."));

        staleLookRow.AddToClassList("terrain-tiles-stale-row");
        staleLookBadge.AddToClassList("terrain-badge");
        staleLookBadge.AddToClassList("terrain-badge--warning");
        staleLookBadge.text = "Look out of date";
        staleLookRow.Add(staleLookBadge);
        staleLookRow.Add(staleLookButton);
        body.Add(staleLookRow);
        RefreshStaleLookRow();

        mapGroup.AddToClassList("terrain-tilesw-map-group");
        biomePickerRow.AddToClassList("terrain-world-biome-row");
        mapGroup.Add(biomePickerRow);

        VisualElement modeRow = TerrainUi.MakeSegmented(new string[] { "Open", "Paint", "Select" }, 0, index => mapElement.Mode = (TerrainWorldCanvasMode)index);
        modeRow.AddToClassList("terrain-world-mode-row");
        mapGroup.Add(modeRow);

        mapGroup.Add(mapElement);

        selectionStatLine = TerrainUiLists.MakeStatusLine("0 selected");
        selectionStatLine.AddToClassList("terrain-world-note");
        mapGroup.Add(selectionStatLine);

        VisualElement actionRow = new VisualElement();
        actionRow.AddToClassList("terrain-world-action-row");
        actionRow.Add(TerrainUi.MakeSecondary("Generate", null, "Create and generate tiles for painted cells that have no tile (selection, or the whole world when nothing is selected)", OnGenerateClicked));
        actionRow.Add(TerrainUi.MakeSecondary("Reroll", null, "New seed for the selected tiles, regenerated one at a time; locked and hand-authored tiles are skipped and named", OnRerollClicked));
        actionRow.Add(TerrainUi.MakeSecondary("Lock", null, "Keep the selected cells out of Paint and Reroll", () => OnSetLockedClicked(true)));
        actionRow.Add(TerrainUi.MakeSecondary("Unlock", null, "Allow Paint and Reroll on the selected cells again", () => OnSetLockedClicked(false)));
        mapGroup.Add(actionRow);

        mapGroup.Add(BuildLegend());
        overBudgetLabel = TerrainUiLists.MakeStatusLine(string.Empty);
        overBudgetLabel.style.display = DisplayStyle.None;
        mapGroup.Add(overBudgetLabel);
        body.Add(mapGroup);

        emptyState.Add(TerrainUi.MakeEmpty("No terrain tiles yet", "The world is built from 100 m tiles. Create the first one to start sculpting and painting.", "Create tile...", TerrainTileCreatorWindow.Open));
        body.Add(emptyState);

        mapElement.StateOfCell = StateOfCell;
        mapElement.BiomeColourOfCell = BiomeColourOfCell;
        mapElement.IsCellLocked = IsCellLocked;
        mapElement.CellPrimaryClicked += OnCellPrimaryClicked;
        mapElement.CellSecondaryClicked += OnCellSecondaryClicked;
        mapElement.CellDoubleClicked += OnCellDoubleClicked;
        mapElement.cellsDragSelected += OnCellsDragSelected;
        mapElement.HoverChanged += OnHoverChanged;
        mapElement.SelectionChanged += OnSelectionChanged;
        mapElement.PaintStrokeBegan += OnPaintStrokeBegan;
        mapElement.PaintCellsVisited += OnPaintCellsVisited;
        mapElement.PaintStrokeEnded += OnPaintStrokeEnded;
    }

    Color? BiomeColourOfCell(Vector2Int cell)
    {
        TerrainWorldMapCell mapCell;
        if (currentMap != null && currentMap.TryGetCell(cell, out mapCell) && mapCell.biome != null) return mapCell.biome.mapColour;
        TerrainBiome seedPickedBiome = TerrainGenerateTool.BiomeAtTileCentre(ProfileForUnpaintedCells(), cell);
        return seedPickedBiome != null ? seedPickedBiome.mapColour : (Color?)null;
    }

    // Looked up at most every two seconds: the canvas asks once per cell per repaint.
    TerrainGenerationProfile ProfileForUnpaintedCells()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now - unpaintedProfileLookupTime > 2.0)
        {
            unpaintedProfileLookupTime = now;
            TerrainRegion[] regions = UnityEngine.Object.FindObjectsByType<TerrainRegion>(FindObjectsInactive.Exclude);
            unpaintedCellsProfile = null;
            foreach (TerrainRegion region in regions)
            {
                if (region.mode != TerrainRegionMode.Hand && region.profile != null) { unpaintedCellsProfile = region.profile; break; }
            }
        }
        return unpaintedCellsProfile;
    }

    TerrainGenerationProfile unpaintedCellsProfile;
    double unpaintedProfileLookupTime = -10.0;

    bool IsCellLocked(Vector2Int cell)
    {
        TerrainWorldMapCell mapCell;
        return currentMap != null && currentMap.TryGetCell(cell, out mapCell) && mapCell.locked;
    }

    void RebuildBiomePicker()
    {
        biomePickerRow.Clear();
        foreach (TerrainBiome biome in TerrainBiomeAssets.LoadAllBiomes())
        {
            TerrainBiome chipBiome = biome;
            VisualElement chip = new VisualElement();
            chip.AddToClassList("terrain-world-biome-chip");
            if (chipBiome == pickedBiome) chip.AddToClassList("terrain-world-biome-chip--selected");
            VisualElement swatch = new VisualElement();
            swatch.AddToClassList("terrain-world-biome-swatch");
            swatch.style.backgroundColor = chipBiome.mapColour;
            chip.Add(swatch);
            Label chipLabel = new Label(chipBiome.displayName);
            chipLabel.AddToClassList("terrain-world-biome-chip-label");
            chip.Add(chipLabel);
            chip.RegisterCallback<ClickEvent>(clickEvent =>
            {
                pickedBiome = chipBiome;
                RebuildBiomePicker();
            });
            biomePickerRow.Add(chip);
        }
    }

    void RefreshMapAndRepaint()
    {
        currentMap = TerrainWorldMapAssets.LoadOfTheOpenWorld();
        TerrainWorldMapAssets.RefreshBiomeOverrides();
        mapElement.MarkDirtyRepaint();
    }

    void OnSelectionChanged()
    {
        selectionStatLine.text = mapElement.SelectedCells.Count + " selected";
    }

    void OnPaintStrokeBegan()
    {
        strokeAccepted = pickedBiome != null;
        if (!strokeAccepted)
        {
            statusText = "Pick a biome first";
            RaiseStatusChanged();
            return;
        }
        currentMap = TerrainWorldMapAssets.LoadOrCreateOfTheOpenWorld();
        strokePaintedCellCount = 0;
        Undo.IncrementCurrentGroup();
        strokeUndoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Paint biome");
    }

    void OnPaintCellsVisited(List<Vector2Int> cells)
    {
        if (!strokeAccepted || currentMap == null) return;
        List<TerrainWorldMapCellChange> changes = TerrainWorldMapLogic.BuildPaintChangeSet(currentMap, cells, pickedBiome);
        if (changes.Count == 0) return;
        Undo.RecordObject(currentMap, "Paint biome");
        TerrainWorldMapLogic.ApplyChangeSet(currentMap, changes);
        EditorUtility.SetDirty(currentMap);
        TerrainWorldMapAssets.RefreshBiomeOverrides();
        strokePaintedCellCount += changes.Count;
        mapElement.MarkDirtyRepaint();
    }

    void OnPaintStrokeEnded()
    {
        if (!strokeAccepted) return;
        strokeAccepted = false;
        Undo.CollapseUndoOperations(strokeUndoGroup);
        AssetDatabase.SaveAssets();
        statusText = "Painted " + strokePaintedCellCount + " cells";
        RaiseStatusChanged();
    }

    List<Vector2Int> SelectedCellsOrNull()
    {
        if (mapElement.SelectedCells.Count == 0) return null;
        return new List<Vector2Int>(mapElement.SelectedCells);
    }

    void FinishWorldAction(string resultText)
    {
        statusText = resultText;
        RaiseStatusChanged();
        RefreshAll();
    }

    void OnGenerateClicked()
    {
        if (currentMap == null)
        {
            statusText = "Paint some biomes first";
            RaiseStatusChanged();
            return;
        }
        FinishWorldAction(TerrainWorldCanvasActions.GenerateMissingTiles(currentMap, SelectedCellsOrNull()).statusText);
    }

    void OnRerollClicked()
    {
        if (currentMap == null) currentMap = TerrainWorldMapAssets.LoadOrCreateOfTheOpenWorld();
        FinishWorldAction(TerrainWorldCanvasActions.RerollTiles(currentMap, SelectedCellsOrNull()).statusText);
    }

    void OnSetLockedClicked(bool locked)
    {
        List<Vector2Int> selected = SelectedCellsOrNull();
        if (selected == null || currentMap == null)
        {
            statusText = "Select cells first";
            RaiseStatusChanged();
            return;
        }
        FinishWorldAction(TerrainWorldCanvasActions.SetLocked(currentMap, selected, locked));
    }

    void OnCellDoubleClicked(Vector2Int cell)
    {
        if (StateOfCell(cell) == TerrainTileCellState.Empty) return;
        for (int offsetX = -1; offsetX <= 1; offsetX++)
        {
            for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
            {
                Vector2Int neighbour = new Vector2Int(cell.x + offsetX, cell.y + offsetZ);
                if (StateOfCell(neighbour) != TerrainTileCellState.Empty) OpenTileForEditFromUserAction(neighbour);
            }
        }
        List<Vector2Int> openOutsideBlock = new List<Vector2Int>();
        foreach (Vector2Int openCoordinate in FindOpenTileCoordinates())
        {
            bool insideBlock = Mathf.Abs(openCoordinate.x - cell.x) <= 1 && Mathf.Abs(openCoordinate.y - cell.y) <= 1;
            if (!insideBlock) openOutsideBlock.Add(openCoordinate);
        }
        foreach (Vector2Int coordinate in openOutsideBlock)
        {
            TerrainOpenTilesSessionRestore.RecordUserClosedTile("Tile_" + coordinate.x + "_" + coordinate.y);
            CloseTile(coordinate);
        }
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.Frame(new Bounds(new Vector3(cell.x * 100f, 0f, cell.y * 100f), new Vector3(300f, 20f, 300f)), false);
        RefreshAll();
    }

    List<Vector2Int> FindOpenTileCoordinates()
    {
        return new List<Vector2Int>(openTilesAndDirtyFlag.Keys);
    }

    static VisualElement BuildLegend()
    {
        VisualElement legend = new VisualElement();
        legend.AddToClassList("terrain-legend");
        legend.Add(BuildLegendItem("Empty", TerrainWorldCanvasElement.EmptyColor));
        legend.Add(BuildLegendItem("Exists", TerrainWorldCanvasElement.ExistsColor));
        legend.Add(BuildLegendItem("Open", TerrainWorldCanvasElement.OpenColor));
        legend.Add(BuildLegendItem("Unsaved", TerrainWorldCanvasElement.UnsavedColor));
        legend.Add(BuildLegendItem("Plus (create)", TerrainWorldCanvasElement.PlusColor));
        return legend;
    }

    static VisualElement BuildLegendItem(string labelText, Color chipColor)
    {
        VisualElement item = new VisualElement();
        item.AddToClassList("terrain-legend-item");
        VisualElement chip = new VisualElement();
        chip.AddToClassList("terrain-legend-chip");
        chip.style.backgroundColor = chipColor;
        item.Add(chip);
        item.Add(new Label(labelText));
        return item;
    }

    public override void OnShown()
    {
        EditorApplication.projectChanged -= RefreshAll;
        EditorApplication.projectChanged += RefreshAll;
        TerrainLookApplier.StaleTilesChanged -= RefreshStaleLookRow;
        TerrainLookApplier.StaleTilesChanged += RefreshStaleLookRow;
        Undo.undoRedoPerformed -= RefreshMapAndRepaint;
        Undo.undoRedoPerformed += RefreshMapAndRepaint;
        if (refreshTimer == null) refreshTimer = schedule.Execute(RefreshOpenTiles).Every(500);
        else refreshTimer.Resume();
        RefreshAll();
    }

    public override void OnHidden()
    {
        EditorApplication.projectChanged -= RefreshAll;
        TerrainLookApplier.StaleTilesChanged -= RefreshStaleLookRow;
        Undo.undoRedoPerformed -= RefreshMapAndRepaint;
        if (refreshTimer != null) refreshTimer.Pause();
    }

    void RefreshAll()
    {
        TerrainWorldProfile profile = TerrainWorldProfile.FindInProject();
        if (profile != null)
        {
            worldOriginTile = profile.worldOriginTile;
            worldTilesX = profile.worldTilesX;
            worldTilesZ = profile.worldTilesZ;
        }
        currentMap = TerrainWorldMapAssets.LoadOfTheOpenWorld();
        RebuildBiomePicker();
        mapElement.Configure(worldOriginTile, worldTilesX, worldTilesZ);

        tilesWithSceneAsset.Clear();
        for (int column = 0; column < worldTilesX; column++)
        {
            for (int row = 0; row < worldTilesZ; row++)
            {
                Vector2Int coordinate = new Vector2Int(worldOriginTile.x + column, worldOriginTile.y + row);
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TerrainTileAssets.TileScenePath(coordinate)) != null)
                    tilesWithSceneAsset.Add(coordinate);
            }
        }
        RefreshOpenTiles();
        RefreshOverBudgetLabel();
    }

    // Counting markers walks every open tile's hierarchy, so this runs on refresh only, not on the 500 ms timer.
    void RefreshOverBudgetLabel()
    {
        List<string> overBudgetTiles = new List<string>();
        foreach (Vector2Int coordinate in openTilesAndDirtyFlag.Keys)
        {
            TerrainTileBudgetResult budget;
            if (TerrainBudgetCheck.TryEvaluateByCoordinate(coordinate, out budget) && budget.isOverBudget)
                overBudgetTiles.Add("(" + coordinate.x + ", " + coordinate.y + ") " + budget.summary);
        }
        string overBudgetText = "Over budget: " + string.Join("; ", overBudgetTiles);
        TerrainUiLists.SetLineText(overBudgetLabel, overBudgetText, ToolkitStatusTone.Error);
        overBudgetLabel.tooltip = overBudgetText;
        overBudgetLabel.style.display = overBudgetTiles.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void RefreshStaleLookRow()
    {
        int staleCount = TerrainLookApplier.StaleTileCount;
        staleLookRow.style.display = staleCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        ToolkitIcons.SetButtonIconAndText(staleLookButton, null, "Update look on " + staleCount + (staleCount == 1 ? " tile" : " tiles"));
    }

    void RefreshOpenTiles()
    {
        RefreshStaleLookRow();
        openTilesAndDirtyFlag.Clear();
        foreach (TerrainTile tile in UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
            openTilesAndDirtyFlag[tile.tileCoordinate] = tile.gameObject.scene.isDirty;

        bool anyTile = tilesWithSceneAsset.Count > 0 || openTilesAndDirtyFlag.Count > 0;
        mapGroup.style.display = anyTile ? DisplayStyle.Flex : DisplayStyle.None;
        emptyState.style.display = anyTile ? DisplayStyle.None : DisplayStyle.Flex;
        mapElement.MarkDirtyRepaint();
    }

    TerrainTileCellState StateOfCell(Vector2Int coordinate)
    {
        bool isDirty;
        if (openTilesAndDirtyFlag.TryGetValue(coordinate, out isDirty))
            return isDirty ? TerrainTileCellState.Unsaved : TerrainTileCellState.Open;
        return tilesWithSceneAsset.Contains(coordinate) ? TerrainTileCellState.Exists : TerrainTileCellState.Empty;
    }

    void OnHoverChanged()
    {
        if (mapElement.IsHovering)
        {
            Vector2Int cell = mapElement.HoveredCell;
            string stateName = StateOfCell(cell) == TerrainTileCellState.Empty ? "empty" : StateOfCell(cell) == TerrainTileCellState.Exists ? "exists" : "open";
            statusText = "(" + cell.x + ", " + cell.y + ") " + stateName;
            TerrainWorldMapCell hoveredMapCell;
            if (currentMap != null && currentMap.TryGetCell(cell, out hoveredMapCell) && hoveredMapCell.biome != null)
                statusText += "  " + hoveredMapCell.biome.displayName;
            TerrainTileBudgetResult budget;
            if (TerrainBudgetCheck.TryEvaluateByCoordinate(cell, out budget)) statusText += "  " + budget.summary;
        }
        else statusText = string.Empty;
        RaiseStatusChanged();
    }

    void OnCellPrimaryClicked(Vector2Int cell)
    {
        if (StateOfCell(cell) != TerrainTileCellState.Empty)
        {
            OpenTileForEditFromUserAction(cell);
            return;
        }
        if (!mapElement.IsCreatableCell(cell)) return;

        SubScene created = TerrainTileCreator.CreateTileScene(cell, TerrainSplatLayer.Grass);
        if (created != null)
        {
            SubSceneEditorUtility.EditScene(created);
            TerrainOpenTilesSessionRestore.RecordUserOpenedTile(created.name);
        }
        RefreshAll();
    }

    void OnCellsDragSelected(List<Vector2Int> cells)
    {
        TerrainTileCreator.CreateTileScenes(cells, TerrainSplatLayer.Grass);
        RefreshAll();
    }

    void OnCellSecondaryClicked(Vector2Int cell)
    {
        if (StateOfCell(cell) == TerrainTileCellState.Empty) return;
        GenericMenu menu = new GenericMenu();
        menu.AddItem(new GUIContent("Close"), false, () =>
        {
            TerrainOpenTilesSessionRestore.RecordUserClosedTile("Tile_" + cell.x + "_" + cell.y);
            CloseTile(cell);
        });
        menu.AddItem(new GUIContent("Select in Hierarchy"), false, () => SelectTileInHierarchy(cell));
        menu.AddItem(new GUIContent("Delete..."), false, () => DeleteTile(cell));
        menu.ShowAsContext();
    }

    public static SubScene FindSubSceneFor(Vector2Int coordinate)
    {
        string subSceneName = "Tile_" + coordinate.x + "_" + coordinate.y;
        foreach (SubScene subScene in UnityEngine.Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include))
            if (subScene.name == subSceneName) return subScene;
        return null;
    }

    public static bool OpenTileForEdit(Vector2Int coordinate)
    {
        SubScene subScene = FindSubSceneFor(coordinate);
        if (subScene == null)
        {
            Debug.LogWarning("[Terrain] No SubScene named Tile_" + coordinate.x + "_" + coordinate.y + " in the loaded scenes; open the scene holding TerrainWorld first.");
            return false;
        }
        if (!subScene.EditingScene.isLoaded) SubSceneEditorUtility.EditScene(subScene);
        return true;
    }

    // Builders and bakers call OpenTileForEdit directly and must never be recorded as the user's choice.
    static void OpenTileForEditFromUserAction(Vector2Int coordinate)
    {
        if (OpenTileForEdit(coordinate)) TerrainOpenTilesSessionRestore.RecordUserOpenedTile("Tile_" + coordinate.x + "_" + coordinate.y);
    }

    public static void SaveAndCloseTile(Vector2Int coordinate)
    {
        CloseTile(coordinate);
    }

    static void CloseTile(Vector2Int coordinate)
    {
        SubScene subScene = FindSubSceneFor(coordinate);
        if (subScene == null || !subScene.EditingScene.isLoaded) return;
        EditorSceneManager.SaveScene(subScene.EditingScene);
        SubSceneEditorInspectorUtility.CloseSceneWithoutSaving(subScene);
    }

    static void SelectTileInHierarchy(Vector2Int coordinate)
    {
        TerrainTile tile = TerrainTileCreator.FindTileAt(coordinate);
        if (tile != null)
        {
            Selection.activeGameObject = tile.gameObject;
            return;
        }
        SubScene subScene = FindSubSceneFor(coordinate);
        if (subScene != null) Selection.activeGameObject = subScene.gameObject;
    }

    void DeleteTile(Vector2Int coordinate)
    {
        string folder = TerrainTileAssets.FolderOf(coordinate);
        if (!EditorUtility.DisplayDialog("Delete tile", "Delete the folder " + folder + " and the tile scene, mask and data inside it? This cannot be undone.", "Delete", "Cancel")) return;

        SubScene subScene = FindSubSceneFor(coordinate);
        if (subScene != null)
        {
            Scene persistentScene = subScene.gameObject.scene;
            if (subScene.EditingScene.isLoaded) SubSceneEditorInspectorUtility.CloseSceneWithoutSaving(subScene);
            UnityEngine.Object.DestroyImmediate(subScene.gameObject);
            EditorSceneManager.MarkSceneDirty(persistentScene);
        }
        AssetDatabase.DeleteAsset(folder);
        RefreshAll();
    }

    public static bool TryGetActiveTile(out TerrainTile tile)
    {
        tile = null;
        if (Selection.activeGameObject != null)
        {
            tile = Selection.activeGameObject.GetComponentInParent<TerrainTile>();
            if (tile != null) return true;
        }
        TerrainTile[] openTiles = UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude);
        if (openTiles.Length == 0) return false;
        tile = openTiles[0];
        return true;
    }

}

[InitializeOnLoad]
public static class TerrainOpenTilesSessionRestore
{
    static TerrainOpenTilesSessionRestore()
    {
        EditorApplication.update += RetryWhileWindowOpen;
        BeginRetryWindow();
        EditorApplication.playModeStateChanged += (PlayModeStateChange change) =>
        {
            if (change == PlayModeStateChange.EnteredEditMode) BeginRetryWindow();
        };
        EditorSceneManager.sceneOpened += (Scene openedScene, OpenSceneMode openMode) =>
        {
            if (openMode == OpenSceneMode.Single) DropRecordedTilesMissingFromLoadedScenes();
            BeginRetryWindow();
        };
    }

    // The subscenes are not always loaded yet when the reload finishes, so keep trying for a few seconds.
    const double RETRY_SECONDS = 10.0;
    static double retryUntilTime;

    // Reopened once per window: a tile the user closes while the window is still running must stay closed.
    static readonly HashSet<string> tileNamesReopenedThisWindow = new HashSet<string>();

    static void BeginRetryWindow()
    {
        retryUntilTime = EditorApplication.timeSinceStartup + RETRY_SECONDS;
        tileNamesReopenedThisWindow.Clear();
    }

    const string OPEN_TILES_SESSION_KEY = "TerrainEditor.OpenTiles";

    // Names are the SubScene names ("Tile_x_z"), the same key the old scan recorded.
    static HashSet<string> ReadRecordedTileNames()
    {
        string recordedNames = SessionState.GetString(OPEN_TILES_SESSION_KEY, "");
        HashSet<string> recordedNameSet = new HashSet<string>();
        foreach (string recordedName in recordedNames.Split('\n'))
            if (recordedName.Length > 0) recordedNameSet.Add(recordedName);
        return recordedNameSet;
    }

    static void WriteRecordedTileNames(HashSet<string> recordedNameSet)
    {
        List<string> sortedNames = new List<string>(recordedNameSet);
        sortedNames.Sort();
        SessionState.SetString(OPEN_TILES_SESSION_KEY, string.Join("\n", sortedNames));
    }

    public static void RecordUserOpenedTile(string tileName)
    {
        HashSet<string> recordedNameSet = ReadRecordedTileNames();
        if (recordedNameSet.Add(tileName)) WriteRecordedTileNames(recordedNameSet);
    }

    public static void RecordUserClosedTile(string tileName)
    {
        HashSet<string> recordedNameSet = ReadRecordedTileNames();
        if (recordedNameSet.Remove(tileName)) WriteRecordedTileNames(recordedNameSet);
    }

    // A scene without tile subscenes leaves the record alone, so a detour through another scene keeps the terrain scene's list.
    static void DropRecordedTilesMissingFromLoadedScenes()
    {
        HashSet<string> tileNamesInLoadedScenes = new HashSet<string>();
        foreach (SubScene subScene in UnityEngine.Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include))
            if (subScene.name.StartsWith("Tile_")) tileNamesInLoadedScenes.Add(subScene.name);
        if (tileNamesInLoadedScenes.Count == 0) return;
        HashSet<string> recordedNameSet = ReadRecordedTileNames();
        if (recordedNameSet.RemoveWhere((string recordedName) => !tileNamesInLoadedScenes.Contains(recordedName)) > 0)
            WriteRecordedTileNames(recordedNameSet);
    }

    static void RetryWhileWindowOpen()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.timeSinceStartup > retryUntilTime) return;
        ReopenOneRecordedTileInLoadedScenes();
    }

    // Tiles stay closed by default (a closed tile is drawn by TerrainClosedTilePreview); only tiles the user had open are reopened, one per update.
    static void ReopenOneRecordedTileInLoadedScenes()
    {
        HashSet<string> recordedNameSet = ReadRecordedTileNames();
        if (recordedNameSet.Count == 0) return;
        foreach (SubScene subScene in UnityEngine.Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include))
        {
            if (!recordedNameSet.Contains(subScene.name) || subScene.EditingScene.isLoaded) continue;
            if (subScene.SceneAsset == null || !tileNamesReopenedThisWindow.Add(subScene.name)) continue;
            System.Diagnostics.Stopwatch reopenStopwatch = TerrainLoadTimer.Start();
            SubSceneEditorUtility.EditScene(subScene);
            TerrainLoadTimer.Record("reopen tile " + subScene.name, reopenStopwatch.Elapsed.TotalMilliseconds);
            return;
        }
    }
}
#endif
