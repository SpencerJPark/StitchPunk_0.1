#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using DotsAnimationToolkit.Editor;

public sealed class TerrainDecalPanel : TerrainToolPanel
{
    const string DecalsChildName = "Decals";

    static readonly TerrainBrushTool[] DecalTools = { TerrainBrushTool.Decal, TerrainBrushTool.DecalErase, TerrainBrushTool.DecalRegion };
    static readonly string[] DecalToolLabels = { "Stamp", "Erase", "Region" };

    readonly ObjectField setField = new ObjectField();
    readonly VisualElement emptyHost = new VisualElement();
    readonly VisualElement cardsHost = new VisualElement();
    readonly VisualElement segmentHost = new VisualElement();
    readonly System.Action densityRefresh;
    int shownToolSegmentIndex = -1;
    readonly VisualElement entryListContainer = new VisualElement();
    readonly IntegerField seedField = new IntegerField();
    readonly Button scatterTileButton;
    readonly List<Sprite> thumbnailSprites = new List<Sprite>();
    IVisualElementScheduledItem refreshTimer;
    TerrainDecalSet listedSet;
    int listedEntryCount = -1;
    int listedSelectedIndex = -1;

    public override string DisplayName => "Decals";

    public override string StatusText
    {
        get
        {
            TerrainDecalSet set = BrushState.activeDecalSet;
            bool hasEntry = set != null && BrushState.decalEntryIndex >= 0 && BrushState.decalEntryIndex < set.entries.Count;
            return "Decals: " + (hasEntry ? set.entries[BrushState.decalEntryIndex].label : "none");
        }
    }

    public TerrainDecalPanel()
    {
        style.flexGrow = 1f;

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Decals", out actions, out body);
        Add(pane);

        scatterTileButton = TerrainUi.MakePrimary("Scatter Tile", ToolkitIcons.Plus, "Scatter the decal set across the open tile", ScatterActiveTile);
        actions.Add(scatterTileButton);

        body.Add(TerrainUi.MakeHint("Stamp or erase decals under the brush, or drag a region to scatter the set across it."));

        VisualElement setCardBody;
        body.Add(TerrainUi.MakeCard("Decal set", out setCardBody));
        setField.objectType = typeof(TerrainDecalSet);
        setField.allowSceneObjects = false;
        setField.AddToClassList("terrain-ellipsis-field");
        setField.RegisterValueChangedCallback(OnDecalSetChanged);
        setCardBody.Add(ToolkitChrome.MakePropertyRow("Set", setField, "The decal set the brush stamps from"));
        seedField.SetValueWithoutNotify(TerrainDecalBrush.seed);
        seedField.RegisterValueChangedCallback(changeEvent => TerrainDecalBrush.seed = changeEvent.newValue);
        setCardBody.Add(ToolkitChrome.MakePropertyRow("Seed", seedField, "Random seed used when stamping and scattering"));

        emptyHost.Add(TerrainUi.MakeEmpty("No decal set", "A decal set holds the atlas and the entries the brush stamps.", "Create Default Set", CreateDefaultSet));
        body.Add(emptyHost);

        VisualElement entriesCardBody;
        cardsHost.Add(TerrainUi.MakeCard("Entries", out entriesCardBody));
        VisualElement listSurface = TerrainUiLists.MakeListSurface();
        listSurface.Add(entryListContainer);
        entriesCardBody.Add(listSurface);
        entriesCardBody.Add(TerrainUi.MakeSliderRow("Density", 0f, 10f, ReadDensity, WriteDensity, "Decals per 100 square metres for the selected entry", out densityRefresh));

        VisualElement modeCardBody;
        cardsHost.Add(TerrainUi.MakeCard("Mode", out modeCardBody));
        modeCardBody.Add(segmentHost);

        VisualElement actionsCardBody;
        cardsHost.Add(TerrainUi.MakeCard("Actions", out actionsCardBody));
        actionsCardBody.Add(TerrainUi.MakeGhost("Clear Unlocked", null, "Remove every unlocked decal on the open tile", ClearUnlockedOnActiveTile));
        actionsCardBody.Add(TerrainUi.MakeGhost("Lock All", null, "Lock every decal on the open tile", LockAllOnActiveTile));
        body.Add(cardsHost);
    }

    public override void OnShown()
    {
        BrushState.activeTool = TerrainBrushTool.Decal;
        if (refreshTimer == null) refreshTimer = schedule.Execute(Refresh).Every(250);
        else refreshTimer.Resume();
        listedSet = null;
        Refresh();
    }

    public override void OnHidden()
    {
        if (IsDecalTool(BrushState.activeTool)) BrushState.activeTool = TerrainBrushTool.None;
        if (refreshTimer != null) refreshTimer.Pause();
        entryListContainer.Clear();
        DestroyThumbnails();
        listedSet = null;
    }

    static bool IsDecalTool(TerrainBrushTool tool)
    {
        return System.Array.IndexOf(DecalTools, tool) >= 0;
    }

    void Refresh()
    {
        if (BrushState.activeDecalSet == null)
        {
            string[] guids = AssetDatabase.FindAssets("t:TerrainDecalSet");
            if (guids.Length > 0)
                BrushState.activeDecalSet = AssetDatabase.LoadAssetAtPath<TerrainDecalSet>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        TerrainDecalSet set = BrushState.activeDecalSet;
        setField.SetValueWithoutNotify(set);
        emptyHost.style.display = set == null ? DisplayStyle.Flex : DisplayStyle.None;
        cardsHost.style.display = set != null ? DisplayStyle.Flex : DisplayStyle.None;

        int entryCount = set != null ? set.entries.Count : 0;
        if (set != null) BrushState.decalEntryIndex = Mathf.Clamp(BrushState.decalEntryIndex, 0, Mathf.Max(0, entryCount - 1));
        bool listChanged = set != listedSet || entryCount != listedEntryCount || BrushState.decalEntryIndex != listedSelectedIndex;
        if (listChanged) RebuildEntryList(set);

        densityRefresh();
        segmentHost.SetEnabled(set != null);

        int toolSegmentIndex = Mathf.Max(0, System.Array.IndexOf(DecalTools, BrushState.activeTool));
        if (toolSegmentIndex != shownToolSegmentIndex)
        {
            shownToolSegmentIndex = toolSegmentIndex;
            segmentHost.Clear();
            segmentHost.Add(TerrainUi.MakeSegmented(DecalToolLabels, toolSegmentIndex, SelectToolByIndex));
        }

        TerrainTile activeTile;
        bool hasTile = TerrainTilesPanel.TryGetActiveTile(out activeTile);
        scatterTileButton.SetEnabled(hasTile && set != null);
        scatterTileButton.tooltip = !hasTile ? "Open a tile in the Tiles tab first" : set == null ? "Pick or create a decal set first" : string.Empty;

        if (listChanged) RaiseStatusChanged();
    }

    void RebuildEntryList(TerrainDecalSet set)
    {
        entryListContainer.Clear();
        DestroyThumbnails();
        listedSet = set;
        listedEntryCount = set != null ? set.entries.Count : 0;
        listedSelectedIndex = BrushState.decalEntryIndex;
        if (set == null) return;

        for (int entryIndex = 0; entryIndex < set.entries.Count; entryIndex++)
        {
            int capturedIndex = entryIndex;
            TerrainDecalEntry entry = set.entries[entryIndex];
            VisualElement row = TerrainUiLists.MakeFlatRow(entry.label, entry.densityPer100SquareMetres.ToString("0.#") + "/100 m\u00B2", entryIndex == BrushState.decalEntryIndex, clickEvent => SelectEntry(capturedIndex));
            VisualElement thumbnail = new VisualElement();
            thumbnail.AddToClassList("terrain-decal-thumbnail");
            Sprite sprite = CreateCellSprite(set, entry.atlasTile);
            if (sprite != null)
            {
                thumbnailSprites.Add(sprite);
                thumbnail.style.backgroundImage = new StyleBackground(sprite);
            }
            row.Insert(0, thumbnail);
            entryListContainer.Add(row);
        }
    }

    // Shader picks cells row-major from the top-left; texture v = 0 is the bottom, so flip the row.
    static Sprite CreateCellSprite(TerrainDecalSet set, int atlasTile)
    {
        if (set.atlas == null) return null;
        int columns = Mathf.Max(1, set.atlasGrid.x);
        int rows = Mathf.Max(1, set.atlasGrid.y);
        float cellWidth = set.atlas.width / (float)columns;
        float cellHeight = set.atlas.height / (float)rows;
        int column = atlasTile % columns;
        int rowFromTop = atlasTile / columns;
        if (rowFromTop >= rows) return null;
        Rect cellRect = new Rect(column * cellWidth, (rows - 1 - rowFromTop) * cellHeight, cellWidth, cellHeight);
        return Sprite.Create(set.atlas, cellRect, new Vector2(0.5f, 0.5f));
    }

    void DestroyThumbnails()
    {
        foreach (Sprite sprite in thumbnailSprites)
        {
            if (sprite != null) Object.DestroyImmediate(sprite);
        }
        thumbnailSprites.Clear();
    }

    void OnDecalSetChanged(ChangeEvent<Object> changeEvent)
    {
        BrushState.activeDecalSet = changeEvent.newValue as TerrainDecalSet;
        BrushState.decalEntryIndex = 0;
        Refresh();
    }

    void CreateDefaultSet()
    {
        BrushState.activeDecalSet = TerrainDecalScatterer.CreateDefaultDecalSetAsset();
        BrushState.decalEntryIndex = 0;
        Refresh();
    }

    void SelectEntry(int entryIndex)
    {
        BrushState.decalEntryIndex = entryIndex;
        Refresh();
    }

    void SelectTool(TerrainBrushTool tool)
    {
        BrushState.activeTool = tool;
        Refresh();
    }

    void SelectToolByIndex(int toolSegmentIndex)
    {
        SelectTool(DecalTools[toolSegmentIndex]);
    }

    float ReadDensity()
    {
        TerrainDecalSet set = BrushState.activeDecalSet;
        int entryIndex = BrushState.decalEntryIndex;
        if (set == null || entryIndex < 0 || entryIndex >= set.entries.Count) return 0f;
        return set.entries[entryIndex].densityPer100SquareMetres;
    }

    void WriteDensity(float newDensity)
    {
        TerrainDecalSet set = BrushState.activeDecalSet;
        int entryIndex = BrushState.decalEntryIndex;
        if (set == null || entryIndex < 0 || entryIndex >= set.entries.Count) return;
        Undo.RecordObject(set, "Set Decal Density");
        TerrainDecalEntry entry = set.entries[entryIndex];
        entry.densityPer100SquareMetres = newDensity;
        set.entries[entryIndex] = entry;
        EditorUtility.SetDirty(set);
        listedEntryCount = -1;
    }

    void ScatterActiveTile()
    {
        TerrainTile tile;
        if (!TerrainTilesPanel.TryGetActiveTile(out tile) || BrushState.activeDecalSet == null) return;
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Scatter Decals Tile");
        TerrainDecalScatterer.Scatter(tile, BrushState.activeDecalSet, TerrainDecalBrush.seed, null);
    }

    void ClearUnlockedOnActiveTile()
    {
        Transform decalParent = ActiveTileDecalParent();
        if (decalParent != null) TerrainDecalScatterer.ClearUnlocked(decalParent);
    }

    void LockAllOnActiveTile()
    {
        Transform decalParent = ActiveTileDecalParent();
        if (decalParent != null) TerrainDecalScatterer.LockAll(decalParent);
    }

    static Transform ActiveTileDecalParent()
    {
        TerrainTile tile;
        if (!TerrainTilesPanel.TryGetActiveTile(out tile)) return null;
        return tile.transform.Find(DecalsChildName);
    }
}
#endif
