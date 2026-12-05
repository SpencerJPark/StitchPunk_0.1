#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

// The Look tab: swap ground, cliff, plant and weather art from inside the editor (Tasks/Plans/TerrainLook_System.md).
public sealed class TerrainLookPanel : TerrainToolPanel
{
    delegate void LayerMutation(ref TerrainPaletteLayer layer);

    const int CliffRowIndex = 5;
    const int EdgeFringeRowIndex = 6;
    const int EdgeTuftsRowIndex = 7;
    const int RowCount = 8;
    const float WideLayoutMinimumWidth = 600f;
    const string HiddenClassName = "terrain-look-hidden";

    static readonly string[] RowNames = { "Dirt", "Grass", "Forest", "Stone", "Special 1", "Cliff", "Edge fringe", "Edge tufts" };

    readonly TerrainLookPalettePicker picker;
    readonly Label tileHintLabel;
    readonly Label generatorLockHintLabel;
    readonly VisualElement noPalettesState;
    readonly VisualElement editorContent;
    readonly VisualElement listColumn;
    readonly VisualElement detailColumn;
    readonly TerrainLookHealthStrip healthStrip;
    readonly VisualElement[] rows = new VisualElement[RowCount];
    readonly VisualElement[] rowThumbs = new VisualElement[RowCount];
    readonly Label[] rowMetaLabels = new Label[RowCount];
    readonly List<Action> detailRefreshers = new List<Action>();
    int selectedRowIndex;
    string shownStatusText = string.Empty;
    IVisualElementScheduledItem tilePollItem;
    TerrainTile lastPolledActiveTile;
    int lastPolledOpenTileCount = -1;
    bool paletteChosenByHandSinceTileChanged;

    public override string DisplayName => "Look";
    public override string StatusText => shownStatusText;

    TerrainPalette Palette { get { return picker.Selected; } }

    public TerrainLookPanel()
    {
        AddToClassList("terrain-look");
        RegisterCallback<GeometryChangedEvent>((GeometryChangedEvent geometryEvent) =>
            EnableInClassList("terrain-look--wide", layout.width >= WideLayoutMinimumWidth));

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Look", out actions, out body);
        Add(pane);

        picker = new TerrainLookPalettePicker();
        picker.PaletteChosen += OnPaletteChosen;
        body.Add(picker);

        healthStrip = new TerrainLookHealthStrip();
        body.Add(healthStrip);

        generatorLockHintLabel = TerrainUi.MakeHint("This tile now keeps its own palette and is skipped when regenerating.");
        generatorLockHintLabel.AddToClassList(HiddenClassName);
        body.Add(generatorLockHintLabel);
        tileHintLabel = TerrainUi.MakeHint("Open a tile in the World tab to see these edits on the ground.");
        body.Add(tileHintLabel);

        noPalettesState = TerrainUi.MakeEmpty("No palettes yet", "A palette holds the ground, cliff and edge art.", "New palette", picker.CreateNewPalette);
        body.Add(noPalettesState);

        editorContent = new VisualElement();
        editorContent.AddToClassList("terrain-look-content");
        listColumn = new VisualElement();
        listColumn.AddToClassList("terrain-look-list");
        detailColumn = new VisualElement();
        detailColumn.AddToClassList("terrain-look-detail");
        editorContent.Add(listColumn);
        editorContent.Add(detailColumn);
        body.Add(editorContent);

        for (int rowIndex = 0; rowIndex < RowCount; rowIndex++)
            listColumn.Add(BuildRow(rowIndex));

        ChooseDefaultPalette();
        RefreshAll();
    }

    public override void OnShown()
    {
        picker.Reload();
        TerrainTile activeTile;
        TerrainTilesPanel.TryGetActiveTile(out activeTile);
        lastPolledActiveTile = activeTile;
        lastPolledOpenTileCount = CountOpenTiles();
        if (!paletteChosenByHandSinceTileChanged) ChooseDefaultPalette();
        TerrainLookApplier.StaleTilesChanged += OnStaleTilesChanged;
        RefreshAll();
        if (tilePollItem == null) tilePollItem = schedule.Execute(PollOpenTiles).Every(500);
        else tilePollItem.Resume();
    }

    void PollOpenTiles()
    {
        TerrainTile activeTile;
        TerrainTilesPanel.TryGetActiveTile(out activeTile);
        int openTileCount = CountOpenTiles();
        bool tileChanged = activeTile != lastPolledActiveTile;
        if (!tileChanged && openTileCount == lastPolledOpenTileCount) return;

        lastPolledActiveTile = activeTile;
        lastPolledOpenTileCount = openTileCount;
        if (tileChanged)
        {
            paletteChosenByHandSinceTileChanged = false;
            ChooseDefaultPalette();
        }
        RefreshAll();
    }

    public override void OnHidden()
    {
        TerrainLookApplier.StaleTilesChanged -= OnStaleTilesChanged;
        if (tilePollItem != null) tilePollItem.Pause();
    }

    void OnStaleTilesChanged()
    {
        healthStrip.Refresh();
    }

    VisualElement BuildRow(int rowIndex)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("terrain-list-row");
        row.AddToClassList("terrain-look-row");

        VisualElement thumb = new VisualElement();
        thumb.AddToClassList("terrain-look-thumb");
        row.Add(thumb);

        Label nameLabel = new Label(RowNames[rowIndex]);
        nameLabel.AddToClassList("terrain-look-row__name");
        nameLabel.tooltip = RowNames[rowIndex];
        row.Add(nameLabel);

        Label metaLabel = new Label();
        metaLabel.AddToClassList("terrain-look-row__meta");
        row.Add(metaLabel);

        int capturedIndex = rowIndex;
        row.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => SelectRow(capturedIndex));
        rows[rowIndex] = row;
        rowThumbs[rowIndex] = thumb;
        rowMetaLabels[rowIndex] = metaLabel;
        return row;
    }

    void SelectRow(int rowIndex)
    {
        selectedRowIndex = rowIndex;
        RebuildDetail();
        RefreshRowSelection();
    }

    void RefreshRowSelection()
    {
        for (int rowIndex = 0; rowIndex < RowCount; rowIndex++)
        {
            bool isSelected = rowIndex == selectedRowIndex;
            rows[rowIndex].EnableInClassList("terrain-list-row--selected", isSelected);
            rows[rowIndex].EnableInClassList("terrain-look-row--selected", isSelected);
        }
    }

    // A palette picked by the dropdown while a tile is open becomes that tile's palette, and the tile stops being regenerated.
    void OnPaletteChosen(TerrainPalette chosen)
    {
        paletteChosenByHandSinceTileChanged = true;
        TerrainTile tile;
        if (TerrainTilesPanel.TryGetActiveTile(out tile) && tile != null && chosen != null && tile.palette != chosen)
        {
            Undo.RecordObject(tile, "Set tile palette");
            tile.palette = chosen;
            EditorUtility.SetDirty(tile);

            MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
            if (tileRenderer != null && tileRenderer.sharedMaterial != null)
            {
                Material groundMaterial = tileRenderer.sharedMaterial;
                chosen.ApplyToMaterial(groundMaterial);
                EditorUtility.SetDirty(groundMaterial);
                AssetDatabase.SaveAssetIfDirty(groundMaterial);
            }

            if (tile.tileData != null && !tile.tileData.handAuthored)
            {
                Undo.RecordObject(tile.tileData, "Lock tile against regeneration");
                tile.tileData.handAuthored = true;
                EditorUtility.SetDirty(tile.tileData);
            }
            generatorLockHintLabel.RemoveFromClassList(HiddenClassName);
        }
        RefreshAll();
    }

    void ChooseDefaultPalette()
    {
        TerrainTile activeTile;
        if (TerrainTilesPanel.TryGetActiveTile(out activeTile) && activeTile != null && activeTile.palette != null)
        {
            picker.SetSelected(activeTile.palette);
            return;
        }
        foreach (TerrainTile openTile in UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            if (openTile.palette != null)
            {
                picker.SetSelected(openTile.palette);
                return;
            }
        }
    }

    static int CountOpenTilesWearing(TerrainPalette palette)
    {
        int count = 0;
        foreach (TerrainTile openTile in UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            if (openTile.palette == palette) count++;
        }
        return count;
    }

    static int CountOpenTiles()
    {
        return UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude).Length;
    }

    static TerrainPaletteLayer ReadLayer(TerrainPalette palette, int layerIndex)
    {
        return palette.GetLayer(layerIndex);
    }

    static void WriteLayer(TerrainPalette palette, int layerIndex, TerrainPaletteLayer layer)
    {
        switch (layerIndex)
        {
            case 1: palette.grass = layer; break;
            case 2: palette.forest = layer; break;
            case 3: palette.stone = layer; break;
            case 4: palette.special1 = layer; break;
            default: palette.dirt = layer; break;
        }
    }

    // Every edit in this tab goes through here: undo, dirty, then the applier decides what to rebuild.
    void CommitEdit(string undoName, Action<TerrainPalette> mutate, TerrainLookEditKind kind)
    {
        TerrainPalette palette = Palette;
        if (palette == null) return;
        Undo.RecordObject(palette, undoName);
        mutate(palette);
        EditorUtility.SetDirty(palette);
        TerrainLookApplier.NotifyPaletteEdited(palette, kind);
        RefreshListMeta();
        healthStrip.Refresh();
        RefreshStatus();
    }

    void CommitLayerEdit(string undoName, int layerIndex, LayerMutation mutation, TerrainLookEditKind kind)
    {
        CommitEdit(undoName, (TerrainPalette palette) =>
        {
            TerrainPaletteLayer layer = ReadLayer(palette, layerIndex);
            mutation(ref layer);
            WriteLayer(palette, layerIndex, layer);
        }, kind);
    }

    void RefreshAll()
    {
        bool hasPalette = Palette != null;
        noPalettesState.EnableInClassList(HiddenClassName, hasPalette || picker.PaletteCount > 0);
        editorContent.EnableInClassList(HiddenClassName, !hasPalette);
        tileHintLabel.EnableInClassList(HiddenClassName, !hasPalette || CountOpenTiles() > 0);
        RebuildDetail();
        RefreshRowSelection();
        RefreshListMeta();
        healthStrip.Refresh();
        RefreshStatus();
    }

    void RefreshStatus()
    {
        string statusText = Palette == null
            ? string.Empty
            : Palette.name + " - " + CountOpenTilesWearing(Palette) + " open tiles wear it";
        if (statusText == shownStatusText) return;
        shownStatusText = statusText;
        RaiseStatusChanged();
    }

    static void SetThumb(VisualElement thumb, Texture2D texture)
    {
        // backgroundImage is the one inline style: the thumbnail is data, not look.
        thumb.style.backgroundImage = texture != null ? new StyleBackground(texture) : new StyleBackground(StyleKeyword.None);
    }

    void RefreshListMeta()
    {
        TerrainPalette palette = Palette;
        if (palette == null) return;

        for (int layerIndex = 0; layerIndex < TerrainPalette.LayerCount; layerIndex++)
        {
            TerrainPaletteLayer layer = ReadLayer(palette, layerIndex);
            SetThumb(rowThumbs[layerIndex], layer.layerTexture);
            SetMeta(layerIndex, layer.grassCover != null ? layer.grassCover.name : "no plant");
        }

        SetThumb(rowThumbs[CliffRowIndex], palette.cliffTexture);
        SetMeta(CliffRowIndex, palette.cliffTexture != null ? palette.cliffTexture.name : "no texture");
        SetThumb(rowThumbs[EdgeFringeRowIndex], palette.edgeFringeStrip);
        SetMeta(EdgeFringeRowIndex, palette.edgeFringeStrip != null ? palette.edgeFringeStrip.name : "no texture");

        int tuftLayerCount = 0;
        Texture2D firstTuftAtlas = null;
        for (int layerIndex = 0; layerIndex < TerrainPalette.LayerCount; layerIndex++)
        {
            Texture2D atlas = ReadLayer(palette, layerIndex).edgeTuftAtlas;
            if (atlas == null) continue;
            tuftLayerCount++;
            if (firstTuftAtlas == null) firstTuftAtlas = atlas;
        }
        SetThumb(rowThumbs[EdgeTuftsRowIndex], firstTuftAtlas);
        SetMeta(EdgeTuftsRowIndex, tuftLayerCount == 0 ? "none" : tuftLayerCount + (tuftLayerCount == 1 ? " layer" : " layers"));
    }

    void SetMeta(int rowIndex, string text)
    {
        rowMetaLabels[rowIndex].text = text;
        rowMetaLabels[rowIndex].tooltip = text;
    }

    void RebuildDetail()
    {
        detailColumn.Clear();
        detailRefreshers.Clear();
        if (Palette == null) return;

        if (selectedRowIndex < TerrainPalette.LayerCount) BuildLayerDetail(selectedRowIndex);
        else if (selectedRowIndex == CliffRowIndex) BuildCliffDetail();
        else if (selectedRowIndex == EdgeFringeRowIndex) BuildEdgeFringeDetail();
        else BuildEdgeTuftsDetail();
    }

    VisualElement AddCard(string title)
    {
        VisualElement cardBody;
        VisualElement card = TerrainUi.MakeCard(title, out cardBody);
        detailColumn.Add(card);
        return cardBody;
    }

    void AddSlotField(VisualElement cardBody, TerrainArtSlotId slotId, string label, Func<Texture2D> read, Action<Texture2D> write, string undoName)
    {
        TerrainArtSlotField field = new TerrainArtSlotField(
            TerrainArtSlots.Get(slotId), label, read,
            (Texture2D texture) => CommitEdit(undoName, (TerrainPalette palette) => { write(texture); }, TerrainLookEditKind.Texture));
        cardBody.Add(field);
        detailRefreshers.Add(field.Refresh);
    }

    // The write lambda of a slot field runs inside CommitEdit after Undo.RecordObject, so it targets Palette directly.
    void BuildLayerDetail(int layerIndex)
    {
        string layerName = RowNames[layerIndex];

        VisualElement textureBody = AddCard("Texture");
        AddSlotField(textureBody, TerrainArtSlotId.GroundLayerFill, layerName,
            () => ReadLayer(Palette, layerIndex).layerTexture,
            (Texture2D texture) =>
            {
                TerrainPaletteLayer layer = ReadLayer(Palette, layerIndex);
                layer.layerTexture = texture;
                WriteLayer(Palette, layerIndex, layer);
            }, "Change " + layerName + " texture");

        VisualElement sizeBody = AddCard("Size and colour");
        Action refreshTileSize;
        sizeBody.Add(TerrainUi.MakeSliderRow("Tile size", 1f, 40f,
            () => ReadLayer(Palette, layerIndex).tileSizeMetres,
            (float value) => CommitLayerEdit("Change " + layerName + " tile size", layerIndex, (ref TerrainPaletteLayer layer) => layer.tileSizeMetres = value, TerrainLookEditKind.SizeOrColour),
            "Metres of ground one repeat of the texture covers.", out refreshTileSize));
        detailRefreshers.Add(refreshTileSize);

        ColorField tintField = new ColorField();
        tintField.RegisterValueChangedCallback((ChangeEvent<Color> changeEvent) =>
            CommitLayerEdit("Change " + layerName + " colour", layerIndex, (ref TerrainPaletteLayer layer) => layer.tint = changeEvent.newValue, TerrainLookEditKind.SizeOrColour));
        sizeBody.Add(ToolkitChrome.MakePropertyRow("Colour", tintField, "Authoring colour; also the strategic-view colour later."));
        detailRefreshers.Add(() => tintField.SetValueWithoutNotify(ReadLayer(Palette, layerIndex).tint));

        Action refreshRimDarken;
        sizeBody.Add(TerrainUi.MakeSliderRow("Rim darken", 0f, 1f,
            () => ReadLayer(Palette, layerIndex).rimDarken,
            (float value) => CommitLayerEdit("Change " + layerName + " rim darken", layerIndex, (ref TerrainPaletteLayer layer) => layer.rimDarken = value, TerrainLookEditKind.SizeOrColour),
            "Dark wet band on this ground along a cliff rim.", out refreshRimDarken));
        detailRefreshers.Add(refreshRimDarken);

        Action refreshFootHatch;
        sizeBody.Add(TerrainUi.MakeSliderRow("Foot hatch", 0f, 1f,
            () => ReadLayer(Palette, layerIndex).footHatch,
            (float value) => CommitLayerEdit("Change " + layerName + " foot hatch", layerIndex, (ref TerrainPaletteLayer layer) => layer.footHatch = value, TerrainLookEditKind.SizeOrColour),
            "Ink hatching and a darker dirt strip on this ground beside a wall foot.", out refreshFootHatch));
        detailRefreshers.Add(refreshFootHatch);

        VisualElement plantBody = AddCard("Plant");
        Label plantNameLabel = new Label();
        plantNameLabel.AddToClassList("terrain-look-ellipsis");
        plantBody.Add(ToolkitChrome.MakePropertyRow("Plant", plantNameLabel, "The grass settings grown on this ground."));
        detailRefreshers.Add(() =>
        {
            GrassCoverSettings cover = ReadLayer(Palette, layerIndex).grassCover;
            plantNameLabel.text = cover != null ? cover.name : "none";
            plantNameLabel.tooltip = plantNameLabel.text;
        });
        plantBody.Add(TerrainUi.MakeHint("Pick which plant grows on this ground in the Plants rows of this tab."));

        RefreshDetail();
    }

    void BuildCliffDetail()
    {
        VisualElement textureBody = AddCard("Texture");
        AddSlotField(textureBody, TerrainArtSlotId.GroundLayerFill, "Cliff",
            () => Palette.cliffTexture,
            (Texture2D texture) => Palette.cliffTexture = texture, "Change cliff texture");

        VisualElement sizeBody = AddCard("Size");
        Action refreshCliffSize;
        sizeBody.Add(TerrainUi.MakeSliderRow("Tile size", 1f, 30f,
            () => Palette.cliffTileSizeMetres,
            (float value) => CommitEdit("Change cliff tile size", (TerrainPalette palette) => palette.cliffTileSizeMetres = value, TerrainLookEditKind.SizeOrColour),
            "Metres of cliff one repeat of the texture covers.", out refreshCliffSize));
        detailRefreshers.Add(refreshCliffSize);
        RefreshDetail();
    }

    void BuildEdgeFringeDetail()
    {
        VisualElement textureBody = AddCard("Texture");
        AddSlotField(textureBody, TerrainArtSlotId.EdgeFringeStrip, "Edge fringe",
            () => Palette.edgeFringeStrip,
            (Texture2D texture) => Palette.edgeFringeStrip = texture, "Change edge fringe texture");

        VisualElement sizeBody = AddCard("Size");
        Action refreshFringeSize;
        sizeBody.Add(TerrainUi.MakeSliderRow("Fringe size", 0.5f, 10f,
            () => Palette.fringeSizeMetres,
            (float value) => CommitEdit("Change fringe size", (TerrainPalette palette) => palette.fringeSizeMetres = value, TerrainLookEditKind.SizeOrColour),
            "Metres the fringe reaches from the edge.", out refreshFringeSize));
        detailRefreshers.Add(refreshFringeSize);
        Action refreshFringeStretch;
        sizeBody.Add(TerrainUi.MakeSliderRow("Stretch", 0.25f, 4f,
            () => Palette.fringeStretch,
            (float value) => CommitEdit("Change fringe stretch", (TerrainPalette palette) => palette.fringeStretch = value, TerrainLookEditKind.SizeOrColour),
            "Stretches the fringe strip along the edge.", out refreshFringeStretch));
        detailRefreshers.Add(refreshFringeStretch);
        RefreshDetail();
    }

    void BuildEdgeTuftsDetail()
    {
        VisualElement textureBody = AddCard("Texture");
        for (int layerIndex = 0; layerIndex < TerrainPalette.LayerCount; layerIndex++)
        {
            int capturedIndex = layerIndex;
            string layerName = RowNames[layerIndex];
            AddSlotField(textureBody, TerrainArtSlotId.EdgeTuft, layerName,
                () => ReadLayer(Palette, capturedIndex).edgeTuftAtlas,
                (Texture2D texture) =>
                {
                    TerrainPaletteLayer layer = ReadLayer(Palette, capturedIndex);
                    layer.edgeTuftAtlas = texture;
                    WriteLayer(Palette, capturedIndex, layer);
                }, "Change " + layerName + " edge tufts");
        }
        RefreshDetail();
    }

    void RefreshDetail()
    {
        for (int refresherIndex = 0; refresherIndex < detailRefreshers.Count; refresherIndex++)
            detailRefreshers[refresherIndex]();
    }
}
#endif
