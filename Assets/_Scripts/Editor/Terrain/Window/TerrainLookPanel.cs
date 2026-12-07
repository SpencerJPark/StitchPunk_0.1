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
    const int EdgePairsRowIndex = 8;
    const int WindRowIndex = 9;
    const int RowCount = 10;
    const int FirstPlantRowIndex = 10;
    const int NewPlantSelectionIndex = 1000;
    const int NewBiomeSelectionIndex = 1999;
    const int BiomeSelectionBase = 2000;
    const float WideLayoutMinimumWidth = 600f;
    const string HiddenClassName = "terrain-look-hidden";

    static readonly string[] RowNames = { "Dirt", "Grass", "Forest", "Stone", "Special 1", "Cliff", "Edge fringe", "Edge tufts", "Edge pairs", "Wind and weather" };

    // Layer indices follow TerrainSplatLayer: 0 Dirt, 1 Grass, 2 Forest, 3 Stone. The upper layer is drawn over the lower one.
    static readonly string[] EdgePairLayerNames = { "Dirt", "Grass", "Forest", "Stone" };
    static readonly int[,] ValidEdgePairs = { { 1, 0 }, { 2, 0 }, { 2, 1 }, { 3, 0 }, { 3, 1 }, { 3, 2 } };
    const string EdgePairOffChoice = "Off";
    const string EdgePairFolderPath = "Assets/Terrain/EdgePairs";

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
    readonly VisualElement plantRowsHost;
    readonly VisualElement newPlantHost;
    readonly VisualElement biomeRowsHost;
    readonly VisualElement newBiomeHost;
    readonly VisualElement busyRow;
    readonly Label rebakeStatusLine;
    GroundPlantSet plantSet;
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

        busyRow = new VisualElement();
        busyRow.AddToClassList("terrain-look-busy");
        rebakeStatusLine = TerrainUiLists.MakeStatusLine(string.Empty);
        busyRow.Add(rebakeStatusLine);
        busyRow.AddToClassList(HiddenClassName);
        body.Add(busyRow);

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

        for (int rowIndex = 0; rowIndex < WindRowIndex; rowIndex++)
            listColumn.Add(BuildRow(rowIndex));

        listColumn.Add(TerrainUiLists.MakeSectionLabel("Plants"));
        plantRowsHost = new VisualElement();
        plantRowsHost.AddToClassList("terrain-look-plants");
        listColumn.Add(plantRowsHost);
        newPlantHost = new VisualElement();
        newPlantHost.AddToClassList("terrain-look-newplant");
        listColumn.Add(newPlantHost);
        listColumn.Add(BuildRow(WindRowIndex));

        listColumn.Add(TerrainUiLists.MakeSectionLabel("Biomes"));
        biomeRowsHost = new VisualElement();
        biomeRowsHost.AddToClassList("terrain-look-plants");
        listColumn.Add(biomeRowsHost);
        newBiomeHost = new VisualElement();
        newBiomeHost.AddToClassList("terrain-look-newplant");
        listColumn.Add(newBiomeHost);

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
        TerrainLookApplier.BusyChanged += RefreshBusyRow;
        TerrainLookApplier.AtlasRebuilt += OnAtlasRebuilt;
        TerrainLookWindPreview.Changed += RefreshWindMeta;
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
        TerrainLookApplier.BusyChanged -= RefreshBusyRow;
        TerrainLookApplier.AtlasRebuilt -= OnAtlasRebuilt;
        TerrainLookWindPreview.Changed -= RefreshWindMeta;
        TerrainLookWindPreview.StopPreview();
        if (tilePollItem != null) tilePollItem.Pause();
    }

    void OnStaleTilesChanged()
    {
        healthStrip.Refresh();
    }

    void OnAtlasRebuilt()
    {
        healthStrip.Refresh();
        RefreshBusyRow();
    }

    void RefreshBusyRow()
    {
        bool isBusy = TerrainLookApplier.IsBusy;
        busyRow.EnableInClassList(HiddenClassName, !isBusy);
        if (!isBusy) return;
        int tileCount = TerrainLookApplier.BusyTileCount;
        TerrainUiLists.SetLineText(rebakeStatusLine, "Rebaking plants on " + tileCount + (tileCount == 1 ? " tile..." : " tiles..."), ToolkitStatusTone.Warning);
    }

    void RefreshWindMeta()
    {
        string metaText = "no presets";
        WeatherPresetSO previewed = TerrainLookWindPreview.PreviewedPreset;
        SetThumb(rowThumbs[WindRowIndex], ToolkitIcons.Resolve(ToolkitIcons.Loop));
        if (previewed != null) metaText = TerrainLookPlantLogic.FriendlyWeatherName(previewed.name);
        else
        {
            WeatherLibrarySO library = TerrainLookWeatherWorld.LoadLibrary();
            if (library != null && library.presets != null && library.presets.Length > 0 && library.presets[0] != null)
                metaText = TerrainLookPlantLogic.FriendlyWeatherName(library.presets[0].name);
        }
        SetMeta(WindRowIndex, metaText);
    }

    Dictionary<GrassCoverSettings, string> BuildFriendlyPlantNameLookup()
    {
        Dictionary<GrassCoverSettings, string> lookup = new Dictionary<GrassCoverSettings, string>();
        if (plantSet == null || plantSet.covers == null) return lookup;
        List<GrassCoverSettings> plants = new List<GrassCoverSettings>();
        List<string> assetNames = new List<string>();
        List<string> assetPaths = new List<string>();
        foreach (GrassCoverSettings plant in plantSet.covers)
        {
            if (plant == null) continue;
            plants.Add(plant);
            assetNames.Add(plant.name);
            assetPaths.Add(AssetDatabase.GetAssetPath(plant));
        }
        string[] friendlyNames = TerrainLookPlantLogic.BuildFriendlyPlantNames(assetNames.ToArray(), assetPaths.ToArray());
        for (int plantIndex = 0; plantIndex < plants.Count; plantIndex++)
            lookup[plants[plantIndex]] = friendlyNames[plantIndex];
        return lookup;
    }

    static string FriendlyPlantName(Dictionary<GrassCoverSettings, string> lookup, GrassCoverSettings plant)
    {
        string friendlyName;
        return lookup.TryGetValue(plant, out friendlyName) ? friendlyName : plant.name;
    }

    void RebuildPlantRows()
    {
        plantRowsHost.Clear();
        newPlantHost.Clear();
        TerrainPalette palette = Palette;
        if (palette == null) return;

        if (plantSet == null || plantSet.covers == null)
        {
            plantRowsHost.Add(TerrainUi.MakeHint("No plant set found"));
            return;
        }

        List<string> layerNames = new List<string>();
        List<GrassCoverSettings> coverPerLayer = new List<GrassCoverSettings>();
        for (int layerIndex = 0; layerIndex < TerrainPalette.LayerCount; layerIndex++)
        {
            layerNames.Add(RowNames[layerIndex]);
            coverPerLayer.Add(ReadLayer(palette, layerIndex).grassCover);
        }

        Dictionary<GrassCoverSettings, string> friendlyNames = BuildFriendlyPlantNameLookup();
        for (int plantIndex = 0; plantIndex < plantSet.covers.Length; plantIndex++)
        {
            GrassCoverSettings cover = plantSet.covers[plantIndex];
            if (cover == null) continue;
            plantRowsHost.Add(BuildPlantRow(plantIndex, cover, FriendlyPlantName(friendlyNames, cover), layerNames, coverPerLayer));
        }

        int plantCount = plantSet.covers.Length;
        string disabledReason = TerrainLookPlantLogic.AddPlantDisabledReason(plantCount);
        Button newPlantButton = TerrainUi.MakeGhost("New plant", ToolkitIcons.Plus,
            disabledReason ?? "Create a new plant from sprites.", () =>
            {
                selectedRowIndex = NewPlantSelectionIndex;
                RebuildDetail();
                RefreshRowSelection();
            });
        newPlantButton.SetEnabled(disabledReason == null);
        newPlantHost.Add(newPlantButton);
    }

    void RebuildBiomeRows()
    {
        biomeRowsHost.Clear();
        newBiomeHost.Clear();
        List<TerrainBiome> biomes = TerrainBiomeAssets.LoadAllBiomes();
        for (int biomeIndex = 0; biomeIndex < biomes.Count; biomeIndex++)
            biomeRowsHost.Add(BuildBiomeRow(biomeIndex, biomes[biomeIndex]));

        newBiomeHost.Add(TerrainUi.MakeGhost("New biome", ToolkitIcons.Plus, "Create a new biome from a palette.", () =>
        {
            selectedRowIndex = NewBiomeSelectionIndex;
            RebuildDetail();
            RefreshRowSelection();
        }));
    }

    VisualElement BuildBiomeRow(int biomeIndex, TerrainBiome biome)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("terrain-list-row");
        row.AddToClassList("terrain-look-row");
        int capturedIndex = BiomeSelectionBase + biomeIndex;
        row.userData = capturedIndex;
        bool isSelected = selectedRowIndex == capturedIndex;
        row.EnableInClassList("terrain-list-row--selected", isSelected);
        row.EnableInClassList("terrain-look-row--selected", isSelected);

        VisualElement thumb = new VisualElement();
        thumb.AddToClassList("terrain-look-thumb");
        row.Add(thumb);

        Label nameLabel = new Label(biome.displayName);
        nameLabel.AddToClassList("terrain-look-row__name");
        nameLabel.tooltip = biome.displayName;
        row.Add(nameLabel);

        Label metaLabel = new Label(DescribeBiomePalette(biome));
        metaLabel.AddToClassList("terrain-look-row__meta");
        metaLabel.tooltip = metaLabel.text;
        row.Add(metaLabel);

        row.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => SelectRow(capturedIndex));
        return row;
    }

    static string DescribeBiomePalette(TerrainBiome biome)
    {
        return biome.palette != null ? biome.palette.name : "No palette";
    }

    void RefreshBiomeMeta()
    {
        List<TerrainBiome> biomes = TerrainBiomeAssets.LoadAllBiomes();
        for (int rowIndex = 0; rowIndex < biomeRowsHost.childCount && rowIndex < biomes.Count; rowIndex++)
        {
            VisualElement biomeRow = biomeRowsHost[rowIndex];
            Label nameLabel = biomeRow.Q<Label>(className: "terrain-look-row__name");
            Label metaLabel = biomeRow.Q<Label>(className: "terrain-look-row__meta");
            if (nameLabel != null) nameLabel.text = biomes[rowIndex].displayName;
            if (metaLabel == null) continue;
            metaLabel.text = DescribeBiomePalette(biomes[rowIndex]);
            metaLabel.tooltip = metaLabel.text;
        }
    }

    VisualElement BuildPlantRow(int plantIndex, GrassCoverSettings cover, string friendlyName, List<string> layerNames, List<GrassCoverSettings> coverPerLayer)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("terrain-list-row");
        row.AddToClassList("terrain-look-row");
        row.userData = FirstPlantRowIndex + plantIndex;
        bool isSelected = selectedRowIndex == FirstPlantRowIndex + plantIndex;
        row.EnableInClassList("terrain-list-row--selected", isSelected);
        row.EnableInClassList("terrain-look-row--selected", isSelected);

        VisualElement thumb = new VisualElement();
        thumb.AddToClassList("terrain-look-thumb");
        Sprite firstShapeSprite = null;
        if (cover.shapeSet != null && cover.shapeSet.shapeSprites != null && cover.shapeSet.shapeSprites.Length > 0)
            firstShapeSprite = cover.shapeSet.shapeSprites[0];
        SetThumbSprite(thumb, firstShapeSprite);
        row.Add(thumb);

        Label nameLabel = new Label(friendlyName);
        nameLabel.AddToClassList("terrain-look-row__name");
        nameLabel.tooltip = friendlyName;
        row.Add(nameLabel);

        string metaText = TerrainLookPlantLogic.DescribeLayersGrowingPlant(layerNames, coverPerLayer, cover);
        Label metaLabel = new Label(metaText);
        metaLabel.AddToClassList("terrain-look-row__meta");
        metaLabel.tooltip = metaText;
        row.Add(metaLabel);

        int capturedIndex = FirstPlantRowIndex + plantIndex;
        row.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => SelectRow(capturedIndex));
        return row;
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

        for (int plantRowIndex = 0; plantRowIndex < plantRowsHost.childCount; plantRowIndex++)
        {
            VisualElement plantRow = plantRowsHost[plantRowIndex];
            bool isSelected = plantRow.userData is int && (int)plantRow.userData == selectedRowIndex;
            plantRow.EnableInClassList("terrain-list-row--selected", isSelected);
            plantRow.EnableInClassList("terrain-look-row--selected", isSelected);
        }

        for (int biomeRowIndex = 0; biomeRowIndex < biomeRowsHost.childCount; biomeRowIndex++)
        {
            VisualElement biomeRow = biomeRowsHost[biomeRowIndex];
            bool isSelected = biomeRow.userData is int && (int)biomeRow.userData == selectedRowIndex;
            biomeRow.EnableInClassList("terrain-list-row--selected", isSelected);
            biomeRow.EnableInClassList("terrain-look-row--selected", isSelected);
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
        plantSet = TerrainLookPlantFactory.FindWorldPlantSet();
        RefreshBusyRow();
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

    static void SetThumbSprite(VisualElement thumb, Sprite sprite)
    {
        thumb.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);
    }

    void RefreshListMeta()
    {
        RebuildBiomeRows();
        TerrainPalette palette = Palette;
        if (palette == null) return;

        RebuildPlantRows();
        RefreshWindMeta();
        Dictionary<GrassCoverSettings, string> friendlyPlantNames = BuildFriendlyPlantNameLookup();

        for (int layerIndex = 0; layerIndex < TerrainPalette.LayerCount; layerIndex++)
        {
            TerrainPaletteLayer layer = ReadLayer(palette, layerIndex);
            SetThumb(rowThumbs[layerIndex], layer.layerTexture);
            SetMeta(layerIndex, layer.grassCover != null ? FriendlyPlantName(friendlyPlantNames, layer.grassCover) : "no plant");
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

        TerrainEdgePairTable pairTable = FindEdgePairTable();
        int pairCount = pairTable != null ? pairTable.pairOverrides.Count : 0;
        Texture2D firstPairAtlas = null;
        for (int pairIndex = 0; pairIndex < pairCount && firstPairAtlas == null; pairIndex++)
            firstPairAtlas = pairTable.pairOverrides[pairIndex].atlas;
        SetThumb(rowThumbs[EdgePairsRowIndex], firstPairAtlas);
        SetMeta(EdgePairsRowIndex, pairCount == 0 ? "none" : pairCount + (pairCount == 1 ? " pair" : " pairs"));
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
        if (selectedRowIndex != WindRowIndex) TerrainLookWindPreview.StopPreview();

        if (selectedRowIndex == NewBiomeSelectionIndex)
        {
            detailColumn.Add(new TerrainLookNewBiomeDetail(
                (TerrainBiome created) =>
                {
                    int createdIndex = TerrainBiomeAssets.LoadAllBiomes().IndexOf(created);
                    selectedRowIndex = createdIndex >= 0 ? BiomeSelectionBase + createdIndex : 0;
                    RefreshAll();
                },
                () =>
                {
                    selectedRowIndex = 0;
                    RefreshAll();
                }));
            return;
        }

        if (selectedRowIndex >= BiomeSelectionBase)
        {
            List<TerrainBiome> biomes = TerrainBiomeAssets.LoadAllBiomes();
            int biomeIndex = selectedRowIndex - BiomeSelectionBase;
            if (biomeIndex < biomes.Count)
            {
                detailColumn.Add(new TerrainLookBiomeDetail(biomes[biomeIndex], RefreshBiomeMeta));
                return;
            }
            selectedRowIndex = 0;
        }

        if (Palette == null) return;

        if (selectedRowIndex == WindRowIndex)
        {
            detailColumn.Add(new TerrainLookWindDetail());
            return;
        }

        if (selectedRowIndex == NewPlantSelectionIndex && plantSet != null)
        {
            detailColumn.Add(new TerrainLookNewPlantDetail(plantSet,
                (GrassCoverSettings created) =>
                {
                    int createdIndex = plantSet.covers != null ? Array.IndexOf(plantSet.covers, created) : -1;
                    selectedRowIndex = createdIndex >= 0 ? FirstPlantRowIndex + createdIndex : 0;
                    RefreshAll();
                },
                () =>
                {
                    selectedRowIndex = 0;
                    RefreshAll();
                }));
            return;
        }

        if (selectedRowIndex >= FirstPlantRowIndex)
        {
            int plantIndex = selectedRowIndex - FirstPlantRowIndex;
            GrassCoverSettings selectedCover = plantSet != null && plantSet.covers != null && plantIndex < plantSet.covers.Length
                ? plantSet.covers[plantIndex]
                : null;
            if (selectedCover != null && selectedRowIndex < NewPlantSelectionIndex)
            {
                detailColumn.Add(new TerrainLookPlantDetail(plantSet, selectedCover, RefreshListMeta));
                return;
            }
            selectedRowIndex = 0;
        }

        if (selectedRowIndex < TerrainPalette.LayerCount) BuildLayerDetail(selectedRowIndex);
        else if (selectedRowIndex == CliffRowIndex) BuildCliffDetail();
        else if (selectedRowIndex == EdgeFringeRowIndex) BuildEdgeFringeDetail();
        else if (selectedRowIndex == EdgePairsRowIndex) BuildEdgePairsDetail();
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
        if (plantSet == null || plantSet.covers == null)
        {
            plantBody.Add(TerrainUi.MakeHint("No plant set found"));
        }
        else
        {
            List<GrassCoverSettings> plantOptions = new List<GrassCoverSettings>();
            List<string> plantChoices = new List<string>();
            plantOptions.Add(null);
            plantChoices.Add("No plant");
            Dictionary<GrassCoverSettings, string> friendlyNames = BuildFriendlyPlantNameLookup();
            foreach (GrassCoverSettings setCover in plantSet.covers)
            {
                if (setCover == null) continue;
                plantOptions.Add(setCover);
                plantChoices.Add(FriendlyPlantName(friendlyNames, setCover));
            }
            GrassCoverSettings currentCover = ReadLayer(Palette, layerIndex).grassCover;
            if (currentCover != null && !plantOptions.Contains(currentCover))
            {
                plantOptions.Add(currentCover);
                plantChoices.Add(FriendlyPlantName(friendlyNames, currentCover) + " (not in plant set)");
            }

            PopupField<string> plantPopup = new PopupField<string>(plantChoices, 0);
            plantPopup.RegisterValueChangedCallback((ChangeEvent<string> changeEvent) =>
            {
                int chosenIndex = plantPopup.index;
                if (chosenIndex < 0 || chosenIndex >= plantOptions.Count) return;
                GrassCoverSettings chosenCover = plantOptions[chosenIndex];
                if (chosenCover == ReadLayer(Palette, layerIndex).grassCover) return;
                CommitLayerEdit("Change " + layerName + " plant", layerIndex, (ref TerrainPaletteLayer layer) => layer.grassCover = chosenCover, TerrainLookEditKind.PlantAssignment);
            });
            plantBody.Add(ToolkitChrome.MakePropertyRow("Plant", plantPopup, "The plant grown on this ground."));
            detailRefreshers.Add(() =>
            {
                int currentIndex = plantOptions.IndexOf(ReadLayer(Palette, layerIndex).grassCover);
                plantPopup.SetValueWithoutNotify(plantChoices[currentIndex >= 0 ? currentIndex : 0]);
            });
        }
        plantBody.Add(TerrainUi.MakeHint("Changing the plant re-grows the grass on open tiles; it takes a few seconds per tile."));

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

    static TerrainLightingBridge FindLightingBridge()
    {
        return UnityEngine.Object.FindFirstObjectByType<TerrainLightingBridge>();
    }

    static TerrainEdgePairTable FindEdgePairTable()
    {
        TerrainLightingBridge bridge = FindLightingBridge();
        return bridge != null ? bridge.edgePairTable : null;
    }

    static string EdgePairChoiceName(int validPairIndex)
    {
        return EdgePairLayerNames[ValidEdgePairs[validPairIndex, 0]] + " over " + EdgePairLayerNames[ValidEdgePairs[validPairIndex, 1]];
    }

    static int FindValidEdgePairIndex(TerrainEdgePairOverride pairOverride)
    {
        for (int validPairIndex = 0; validPairIndex < ValidEdgePairs.GetLength(0); validPairIndex++)
        {
            if (ValidEdgePairs[validPairIndex, 0] == pairOverride.upperLayer && ValidEdgePairs[validPairIndex, 1] == pairOverride.lowerLayer)
                return validPairIndex;
        }
        return -1;
    }

    void BuildEdgePairsDetail()
    {
        TerrainLightingBridge bridge = FindLightingBridge();
        if (bridge == null)
        {
            detailColumn.Add(TerrainUi.MakeEmpty("No lighting bridge",
                "Edge pairs live on the Terrain Lighting Bridge, which this scene does not have.", null, null));
            return;
        }

        if (bridge.edgePairTable == null)
        {
            detailColumn.Add(TerrainUi.MakeEmpty("No pair table",
                "A pair table lets one ground edge use its own drawn atlas.", "Create pair table",
                () => CreateEdgePairTable(bridge)));
            return;
        }

        TerrainEdgePairTable table = bridge.edgePairTable;
        for (int slotIndex = 0; slotIndex < TerrainEdgePairTable.MaxPairOverrides; slotIndex++)
            BuildEdgePairSlot(table, slotIndex);
    }

    void CreateEdgePairTable(TerrainLightingBridge bridge)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Terrain")) AssetDatabase.CreateFolder("Assets", "Terrain");
        if (!AssetDatabase.IsValidFolder(EdgePairFolderPath)) AssetDatabase.CreateFolder("Assets/Terrain", "EdgePairs");

        string assetPath = AssetDatabase.GenerateUniqueAssetPath(EdgePairFolderPath + "/EdgePairTable_" + bridge.gameObject.scene.name + ".asset");
        TerrainEdgePairTable table = ScriptableObject.CreateInstance<TerrainEdgePairTable>();
        AssetDatabase.CreateAsset(table, assetPath);

        Undo.RecordObject(bridge, "Create edge pair table");
        bridge.edgePairTable = table;
        EditorUtility.SetDirty(bridge);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(bridge.gameObject.scene);
        RefreshListMeta();
        RebuildDetail();
    }

    void CommitEdgePairEdit(TerrainEdgePairTable table, string undoName, Action<List<TerrainEdgePairOverride>> mutate)
    {
        Undo.RecordObject(table, undoName);
        mutate(table.pairOverrides);
        EditorUtility.SetDirty(table);
        // The bridge pushes the table to the shader from its own Update, so no explicit re-push is needed.
        RefreshListMeta();
    }

    void BuildEdgePairSlot(TerrainEdgePairTable table, int slotIndex)
    {
        VisualElement slotBody = AddCard("Pair " + (slotIndex + 1));
        bool slotInUse = slotIndex < table.pairOverrides.Count;
        int validPairIndex = slotInUse ? FindValidEdgePairIndex(table.pairOverrides[slotIndex]) : -1;

        List<string> choices = new List<string> { EdgePairOffChoice };
        for (int choiceIndex = 0; choiceIndex < ValidEdgePairs.GetLength(0); choiceIndex++)
            choices.Add(EdgePairChoiceName(choiceIndex));

        PopupField<string> pairPopup = new PopupField<string>(choices, validPairIndex + 1);
        pairPopup.RegisterValueChangedCallback((ChangeEvent<string> changeEvent) =>
        {
            int chosenPairIndex = choices.IndexOf(changeEvent.newValue) - 1;
            CommitEdgePairEdit(table, "Change edge pair", (List<TerrainEdgePairOverride> overrides) =>
            {
                if (chosenPairIndex < 0)
                {
                    if (slotIndex < overrides.Count) overrides.RemoveAt(slotIndex);
                    return;
                }
                TerrainEdgePairOverride pairOverride = slotIndex < overrides.Count ? overrides[slotIndex] : new TerrainEdgePairOverride();
                pairOverride.upperLayer = ValidEdgePairs[chosenPairIndex, 0];
                pairOverride.lowerLayer = ValidEdgePairs[chosenPairIndex, 1];
                if (slotIndex < overrides.Count) overrides[slotIndex] = pairOverride;
                else overrides.Add(pairOverride);
            });
            RebuildDetail();
        });
        slotBody.Add(ToolkitChrome.MakePropertyRow("Over", pairPopup, "Which ground draws over which; only pairs that can occur are listed."));

        Label bakeProblemHint = TerrainUi.MakeHint(string.Empty);
        bakeProblemHint.AddToClassList(HiddenClassName);

        ObjectField atlasField = new ObjectField { objectType = typeof(Texture2D), allowSceneObjects = false };
        atlasField.SetValueWithoutNotify(slotInUse ? table.pairOverrides[slotIndex].atlas : null);
        atlasField.SetEnabled(validPairIndex >= 0);
        atlasField.RegisterValueChangedCallback((ChangeEvent<UnityEngine.Object> changeEvent) =>
        {
            Texture2D chosenTexture = changeEvent.newValue as Texture2D;
            Texture2D drawnSheetToRemember = null;
            if (chosenTexture != null && !TerrainEdgePairAtlasBaker.IsAtlasSized(chosenTexture))
            {
                Texture2D bakedAtlas = BakeEdgePairDrawnSheet(chosenTexture, bakeProblemHint);
                if (bakedAtlas == null)
                {
                    atlasField.SetValueWithoutNotify(changeEvent.previousValue);
                    return;
                }
                drawnSheetToRemember = chosenTexture;
                chosenTexture = bakedAtlas;
                atlasField.SetValueWithoutNotify(bakedAtlas);
            }
            else
            {
                bakeProblemHint.AddToClassList(HiddenClassName);
            }
            CommitEdgePairEdit(table, "Change edge pair atlas", (List<TerrainEdgePairOverride> overrides) =>
            {
                if (slotIndex >= overrides.Count) return;
                TerrainEdgePairOverride pairOverride = overrides[slotIndex];
                pairOverride.atlas = chosenTexture;
                pairOverride.drawnSheet = drawnSheetToRemember;
                overrides[slotIndex] = pairOverride;
            });
        });
        slotBody.Add(ToolkitChrome.MakePropertyRow("Atlas", atlasField, "Drop the finished 8x4 atlas here, or a drawn 16-case sheet: a sheet is baked into an atlas for you."));
        slotBody.Add(bakeProblemHint);

        Button bakeAgainButton = TerrainUi.MakeSecondary("Bake again", null,
            "Bake the remembered drawn sheet into the atlas again after you repainted it", () =>
            {
                Texture2D rememberedSheet = table.pairOverrides[slotIndex].drawnSheet;
                Texture2D bakedAtlas = BakeEdgePairDrawnSheet(rememberedSheet, bakeProblemHint);
                if (bakedAtlas == null) return;
                CommitEdgePairEdit(table, "Bake edge pair atlas", (List<TerrainEdgePairOverride> overrides) =>
                {
                    TerrainEdgePairOverride pairOverride = overrides[slotIndex];
                    pairOverride.atlas = bakedAtlas;
                    overrides[slotIndex] = pairOverride;
                });
                atlasField.SetValueWithoutNotify(bakedAtlas);
            });
        bakeAgainButton.SetEnabled(validPairIndex >= 0 && table.pairOverrides[slotIndex].drawnSheet != null);
        slotBody.Add(bakeAgainButton);

        Button saveTemplateButton = TerrainUi.MakeSecondary("Save template", null,
            "Copy the 16-case template into Assets/Textures/Terrain/EdgeTiles and select it, ready to paint over", () =>
            {
                TerrainEdgePairOverride pairOverride = table.pairOverrides[slotIndex];
                TerrainEdgePairSetTemplateWriter.WritePairSetTemplate(EdgePairLayerNames[pairOverride.upperLayer], EdgePairLayerNames[pairOverride.lowerLayer]);
            });
        saveTemplateButton.SetEnabled(validPairIndex >= 0);
        slotBody.Add(saveTemplateButton);
    }

    // Returns the baked atlas, or null after showing the reason in plain words on the hint label.
    static Texture2D BakeEdgePairDrawnSheet(Texture2D drawnSheet, Label problemHint)
    {
        string bakedAssetPath = TerrainEdgePairAtlasBaker.BakeDrawnSheetIntoAtlas(AssetDatabase.GetAssetPath(drawnSheet), out string problemInPlainWords);
        if (bakedAssetPath == null)
        {
            problemHint.text = problemInPlainWords;
            problemHint.RemoveFromClassList(HiddenClassName);
            return null;
        }
        problemHint.AddToClassList(HiddenClassName);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(bakedAssetPath);
    }

    void RefreshDetail()
    {
        for (int refresherIndex = 0; refresherIndex < detailRefreshers.Count; refresherIndex++)
            detailRefreshers[refresherIndex]();
    }
}
#endif
