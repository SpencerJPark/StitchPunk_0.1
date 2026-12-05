#if UNITY_EDITOR
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using DotsMovementToolkit;
using DotsMovementToolkit.Authoring;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class TerrainNavPanel : TerrainToolPanel
{
    const string AutoBakeEditorPrefsKey = "TerrainEditor.NavAutoBake";
    const long AutoBakeDebounceMilliseconds = 500;
    const byte WallCost = 255;
    const byte HeavyCostMinimum = 50;

    static readonly List<string> DebugOverlayChoices = new List<string> { "Off", "Obstacles Only", "Full Grid" };

    readonly Label blockedLabel = new Label();
    readonly Label heavyLabel = new Label();
    readonly Label shallowLabel = new Label();
    readonly Label roadLabel = new Label();
    readonly PopupField<string> debugOverlayField;
    readonly VisualElement debugOverlayRow;
    readonly Label noGridHint;
    readonly Label statusLine;
    readonly VisualElement tileCard;
    IVisualElementScheduledItem refreshTimer;
    IVisualElementScheduledItem debouncedBakeItem;
    bool subscribedToBakers;
    int bakedTileCount;

    public override string DisplayName => "Nav";
    public override string StatusText => "Nav: " + bakedTileCount + " tiles baked";

    public TerrainNavPanel()
    {
        style.flexGrow = 1f;

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Nav", out actions, out body);
        Add(pane);

        actions.Add(TerrainUi.MakePrimary("Bake this tile", ToolkitIcons.Plus, "Bake the walkable cost of the active tile: slopes, water, roads, props on the wall layer", BakeActiveTile));

        statusLine = TerrainUiLists.MakeStatusLine(string.Empty);
        body.Add(statusLine);

        VisualElement tileCardBody;
        tileCard = TerrainUi.MakeCard("Active tile", out tileCardBody);
        tileCardBody.Add(MakeCountRow("Blocked", blockedLabel, "Cells the wall layer blocks completely"));
        tileCardBody.Add(MakeCountRow("Heavy", heavyLabel, "Cells that cost a lot to cross"));
        tileCardBody.Add(MakeCountRow("Shallow", shallowLabel, "Shallow water cells"));
        tileCardBody.Add(MakeCountRow("Road", roadLabel, "Road cells"));
        body.Add(tileCard);

        VisualElement actionsCardBody;
        VisualElement actionsCard = TerrainUi.MakeCard("Actions", out actionsCardBody);
        actionsCardBody.Add(TerrainUi.MakeSecondary("Bake all open tiles", null, "Bake every tile in the open scenes", BakeAllAndRefresh));
        body.Add(actionsCard);

        VisualElement optionsCardBody;
        VisualElement optionsCard = TerrainUi.MakeCard("Options", out optionsCardBody);
        System.Action refreshAutoBakeToggle;
        optionsCardBody.Add(TerrainUi.MakeToggleRow("Auto rebake", ReadAutoBake, WriteAutoBake, "Rebake after road and water edits", out refreshAutoBakeToggle));
        debugOverlayField = new PopupField<string>(DebugOverlayChoices, 0);
        debugOverlayField.AddToClassList("terrain-ellipsis-field");
        debugOverlayField.RegisterValueChangedCallback(OnDebugOverlayChanged);
        debugOverlayRow = ToolkitChrome.MakePropertyRow("Debug overlay", debugOverlayField, "How the nav grid draws in the Scene view");
        optionsCardBody.Add(debugOverlayRow);
        noGridHint = TerrainUi.MakeHint("No NavGridAuthoring is loaded in the open scenes, so there is no debug overlay to set.");
        optionsCardBody.Add(noGridHint);
        body.Add(optionsCard);
    }

    VisualElement MakeCountRow(string labelText, Label valueLabel, string tooltip)
    {
        valueLabel.AddToClassList("terrain-ellipsis-label");
        return ToolkitChrome.MakePropertyRow(labelText, valueLabel, tooltip);
    }

    bool ReadAutoBake()
    {
        return EditorPrefs.GetBool(AutoBakeEditorPrefsKey, false);
    }

    void WriteAutoBake(bool isEnabled)
    {
        EditorPrefs.SetBool(AutoBakeEditorPrefsKey, isEnabled);
        UpdateBakerSubscription();
    }

    public override void OnShown()
    {
        UpdateBakerSubscription();
        if (refreshTimer == null) refreshTimer = schedule.Execute(RefreshAll).Every(1000);
        else refreshTimer.Resume();
        RefreshAll();
    }

    public override void OnHidden()
    {
        SetBakerSubscription(false);
        if (refreshTimer != null) refreshTimer.Pause();
        if (debouncedBakeItem != null) debouncedBakeItem.Pause();
    }

    void UpdateBakerSubscription()
    {
        SetBakerSubscription(ReadAutoBake());
    }

    void SetBakerSubscription(bool shouldSubscribe)
    {
        if (shouldSubscribe == subscribedToBakers) return;
        subscribedToBakers = shouldSubscribe;
        if (shouldSubscribe)
        {
            TerrainRoadBaker.BakeFinished += OnRoadOrWaterBakeFinished;
            TerrainWaterBaker.BakeFinished += OnRoadOrWaterBakeFinished;
        }
        else
        {
            TerrainRoadBaker.BakeFinished -= OnRoadOrWaterBakeFinished;
            TerrainWaterBaker.BakeFinished -= OnRoadOrWaterBakeFinished;
            if (debouncedBakeItem != null) debouncedBakeItem.Pause();
        }
    }

    // Road and water bakers fire once per tile; waiting out the burst means one nav bake per edit session.
    void OnRoadOrWaterBakeFinished()
    {
        if (debouncedBakeItem == null) debouncedBakeItem = schedule.Execute(BakeAllAndRefresh);
        debouncedBakeItem.ExecuteLater(AutoBakeDebounceMilliseconds);
    }

    void BakeActiveTile()
    {
        TerrainTile activeTile;
        if (!TerrainTilesPanel.TryGetActiveTile(out activeTile)) return;
        TerrainNavBaker.BakeTile(activeTile);
        RefreshAll();
    }

    void BakeAllAndRefresh()
    {
        TerrainNavBaker.BakeAllOpenTiles();
        RefreshAll();
    }

    void RefreshAll()
    {
        RefreshCounts();
        RefreshDebugOverlayField();
    }

    void RefreshCounts()
    {
        TerrainTile[] openTiles = Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include);
        int previousBakedTileCount = bakedTileCount;
        bakedTileCount = 0;
        for (int tileIndex = 0; tileIndex < openTiles.Length; tileIndex++)
        {
            TerrainTileNavAuthoring tileAuthoring = openTiles[tileIndex].GetComponent<TerrainTileNavAuthoring>();
            if (HasBakedArrays(tileAuthoring)) bakedTileCount++;
        }
        if (bakedTileCount != previousBakedTileCount) RaiseStatusChanged();

        TerrainTile activeTile;
        TerrainTileNavAuthoring activeAuthoring = null;
        if (TerrainTilesPanel.TryGetActiveTile(out activeTile)) activeAuthoring = activeTile.GetComponent<TerrainTileNavAuthoring>();

        if (!HasBakedArrays(activeAuthoring))
        {
            bool hasActiveTile = TerrainTilesPanel.TryGetActiveTile(out activeTile);
            TerrainUiLists.SetLineText(statusLine, hasActiveTile ? "Active tile not baked. " + bakedTileCount + " open tiles baked." : "No tile open. " + bakedTileCount + " open tiles baked.", ToolkitStatusTone.Warning);
            tileCard.style.display = DisplayStyle.None;
            return;
        }

        int blockedCount = 0;
        int heavyCount = 0;
        int shallowCount = 0;
        int roadCount = 0;
        for (int cellIndex = 0; cellIndex < activeAuthoring.costs.Length; cellIndex++)
        {
            byte cost = activeAuthoring.costs[cellIndex];
            if (cost == WallCost) blockedCount++;
            else if (cost >= HeavyCostMinimum) heavyCount++;
        }
        for (int cellIndex = 0; cellIndex < activeAuthoring.surface.Length; cellIndex++)
        {
            byte surfaceValue = activeAuthoring.surface[cellIndex];
            if (surfaceValue == (byte)TerrainSurface.Shallow) shallowCount++;
            else if (surfaceValue == (byte)TerrainSurface.Road) roadCount++;
        }
        TerrainUiLists.SetLineText(statusLine, "Active tile baked. " + bakedTileCount + " open tiles baked.", ToolkitStatusTone.Neutral);
        tileCard.style.display = DisplayStyle.Flex;
        blockedLabel.text = blockedCount.ToString();
        heavyLabel.text = heavyCount.ToString();
        shallowLabel.text = shallowCount.ToString();
        roadLabel.text = roadCount.ToString();
    }

    static bool HasBakedArrays(TerrainTileNavAuthoring tileAuthoring)
    {
        return tileAuthoring != null
            && tileAuthoring.costs != null && tileAuthoring.costs.Length > 0
            && tileAuthoring.surface != null && tileAuthoring.surface.Length > 0;
    }

    void RefreshDebugOverlayField()
    {
        NavGridAuthoring[] grids = Object.FindObjectsByType<NavGridAuthoring>(FindObjectsInactive.Exclude);
        bool hasGrid = grids.Length > 0;
        debugOverlayRow.style.display = hasGrid ? DisplayStyle.Flex : DisplayStyle.None;
        noGridHint.style.display = hasGrid ? DisplayStyle.None : DisplayStyle.Flex;
        if (hasGrid)
        {
            debugOverlayField.SetValueWithoutNotify(DebugOverlayChoices[(int)grids[0].debugDisplayMode]);
        }
    }

    void OnDebugOverlayChanged(ChangeEvent<string> changeEvent)
    {
        int choiceIndex = DebugOverlayChoices.IndexOf(changeEvent.newValue);
        if (choiceIndex < 0) return;
        NavGridAuthoring[] grids = Object.FindObjectsByType<NavGridAuthoring>(FindObjectsInactive.Exclude);
        for (int gridIndex = 0; gridIndex < grids.Length; gridIndex++)
        {
            Undo.RecordObject(grids[gridIndex], "Nav Debug Overlay");
            grids[gridIndex].debugDisplayMode = (NavGridDebugDisplayMode)choiceIndex;
            EditorUtility.SetDirty(grids[gridIndex]);
        }
    }
}
#endif
