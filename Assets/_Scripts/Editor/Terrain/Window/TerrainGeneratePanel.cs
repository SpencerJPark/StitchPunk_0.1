#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using DotsAnimationToolkit.Editor;

public sealed class TerrainGeneratePanel : TerrainToolPanel
{
    readonly VisualElement regionListContainer = TerrainUiLists.MakeListSurface();
    readonly VisualElement emptyState = new VisualElement();
    readonly VisualElement regionListCard;
    readonly VisualElement detailGroup;
    readonly ObjectField profileField = new ObjectField();
    readonly Button generateButton;
    readonly Button previewButton;
    readonly Label regeneratedLabel = new Label();
    bool overwriteHandAuthored;
    const string SeedSessionKey = "TerrainGeneratePanel.RandomWorldSeed";
    const string SizeIndexSessionKey = "TerrainGeneratePanel.RandomWorldSizeIndex";
    const int PreviewResolutionPixels = 128;
    const long PreviewDebounceMilliseconds = 200;
    static readonly int[] RandomWorldTilesPerSide = { 7, 11 };
    readonly Image worldPreviewImage = new Image();
    readonly IntegerField seedField = new IntegerField();
    readonly Label buildStatusLabel = new Label();
    Texture2D worldPreviewTexture;
    IVisualElementScheduledItem previewDebounce;
    int randomWorldSeed;
    int randomWorldSizeIndex;
    TerrainRegion selectedRegion;
    IVisualElementScheduledItem refreshTimer;
    string regeneratedText = string.Empty;

    public override string DisplayName => "Generate";
    public override string StatusText => selectedRegion != null ? "Generate: " + selectedRegion.name : "Generate: no region";

    public TerrainGeneratePanel()
    {
        style.flexGrow = 1f;

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Generate", out actions, out body);
        Add(pane);

        actions.Add(TerrainUi.MakePrimary("Build World", null, "Replace the RandomWorld terrain and scene with this seed", BuildRandomWorldAfterConfirm));

        body.Add(TerrainUi.MakeHint("Fill a region's tiles from its profile. Preview One Tile shows heights only; the Height panel's Rebuild Tile Mesh button undoes the preview."));
        body.Add(BuildRandomWorldCard());

        VisualElement regionListCardBody;
        regionListCard = TerrainUi.MakeCard("In this scene", out regionListCardBody);
        regionListCardBody.Add(regionListContainer);
        body.Add(regionListCard);

        emptyState.Add(TerrainUi.MakeEmpty("No terrain regions", "A region marks the area a generation profile fills. Create one around the active tile to start.", "Create Region", CreateRegionAroundActiveTile));
        body.Add(emptyState);

        VisualElement detailBody;
        detailGroup = TerrainUi.MakeCard("Region", out detailBody);

        profileField.objectType = typeof(TerrainGenerationProfile);
        profileField.allowSceneObjects = false;
        profileField.AddToClassList("terrain-ellipsis-field");
        profileField.RegisterValueChangedCallback(OnProfileChanged);
        detailBody.Add(ToolkitChrome.MakePropertyRow("Profile", profileField, "The generation profile this region fills its tiles from"));

        System.Action overwriteRefresh;
        detailBody.Add(TerrainUi.MakeToggleRow("Overwrite hand-authored", () => overwriteHandAuthored, (bool value) => overwriteHandAuthored = value, "Also regenerate tiles marked hand authored", out overwriteRefresh));

        generateButton = TerrainUi.MakeSecondary("Generate Region", null, "Fill every tile in the region from its profile", GenerateSelectedRegion);
        detailBody.Add(generateButton);

        previewButton = TerrainUi.MakeSecondary("Preview One Tile", null, "Show the profile's heights on the active tile only", PreviewActiveTile);
        detailBody.Add(previewButton);

        regeneratedLabel.AddToClassList("toolkit-hint");
        detailBody.Add(regeneratedLabel);
        body.Add(detailGroup);
    }

    public override void OnShown()
    {
        if (refreshTimer == null) refreshTimer = schedule.Execute(RefreshRegionList).Every(1000);
        else refreshTimer.Resume();
        RefreshRegionList();
        RenderWorldPreviewNow();
    }

    public override void OnHidden()
    {
        if (refreshTimer != null) refreshTimer.Pause();
        if (previewDebounce != null) previewDebounce.Pause();
        DestroyWorldPreviewTexture();
    }

    VisualElement BuildRandomWorldCard()
    {
        randomWorldSeed = SessionState.GetInt(SeedSessionKey, 12345);
        randomWorldSizeIndex = Mathf.Clamp(SessionState.GetInt(SizeIndexSessionKey, 0), 0, RandomWorldTilesPerSide.Length - 1);

        VisualElement cardBody;
        VisualElement card = TerrainUi.MakeCard("Random world", out cardBody);
        cardBody.Add(TerrainUi.MakeHint("Reroll until the map looks right, then build it. Hills are shaded, mountains are pale, red dots are locations, white is the camp."));

        worldPreviewImage.scaleMode = ScaleMode.ScaleToFit;
        worldPreviewImage.AddToClassList("terrain-generate-preview");
        cardBody.Add(worldPreviewImage);

        VisualElement seedHost = new VisualElement();
        seedHost.AddToClassList("terrain-generate-seed-host");
        seedField.SetValueWithoutNotify(randomWorldSeed);
        seedField.AddToClassList("terrain-ellipsis-field");
        seedField.RegisterValueChangedCallback((ChangeEvent<int> changeEvent) => OnRandomWorldSeedChanged(changeEvent.newValue));
        seedHost.Add(seedField);
        seedHost.Add(TerrainUi.MakeIconSquare("Refresh", "Reroll seed", RerollRandomWorldSeed));
        cardBody.Add(ToolkitChrome.MakePropertyRow("Seed", seedHost, "Same seed and size always make the same world"));

        cardBody.Add(ToolkitChrome.MakePropertyRow("Size", TerrainUi.MakeSegmented(new string[] { "7 x 7", "11 x 11" }, randomWorldSizeIndex, OnRandomWorldSizeChanged), "Tiles per side of the generated world"));

        buildStatusLabel.AddToClassList("toolkit-hint");
        cardBody.Add(buildStatusLabel);
        return card;
    }

    void OnRandomWorldSeedChanged(int newSeed)
    {
        randomWorldSeed = newSeed;
        SessionState.SetInt(SeedSessionKey, newSeed);
        if (previewDebounce == null) previewDebounce = schedule.Execute(RenderWorldPreviewNow);
        previewDebounce.Pause();
        previewDebounce.ExecuteLater(PreviewDebounceMilliseconds);
    }

    void RerollRandomWorldSeed()
    {
        int newSeed = UnityEngine.Random.Range(1, 1000000);
        seedField.SetValueWithoutNotify(newSeed);
        randomWorldSeed = newSeed;
        SessionState.SetInt(SeedSessionKey, newSeed);
        RenderWorldPreviewNow();
    }

    void OnRandomWorldSizeChanged(int sizeIndex)
    {
        randomWorldSizeIndex = sizeIndex;
        SessionState.SetInt(SizeIndexSessionKey, sizeIndex);
        RenderWorldPreviewNow();
    }

    void RenderWorldPreviewNow()
    {
        if (previewDebounce != null) previewDebounce.Pause();
        worldPreviewTexture = TerrainWorldRecipePreview.RenderToTexture(randomWorldSeed, RandomWorldTilesPerSide[randomWorldSizeIndex], PreviewResolutionPixels, worldPreviewTexture);
        worldPreviewImage.image = worldPreviewTexture;
    }

    void DestroyWorldPreviewTexture()
    {
        worldPreviewImage.image = null;
        if (worldPreviewTexture != null) Object.DestroyImmediate(worldPreviewTexture);
        worldPreviewTexture = null;
    }

    void BuildRandomWorldAfterConfirm()
    {
        int tilesPerSide = RandomWorldTilesPerSide[randomWorldSizeIndex];
        if (!EditorUtility.DisplayDialog("Build random world",
                "Seed " + randomWorldSeed + ", " + tilesPerSide + " x " + tilesPerSide + " tiles.\n\nThis replaces Assets/Terrain/RandomWorld and the RandomWorld scene (Assets/Scenes/Sandbox/RandomWorld.unity).",
                "Build World", "Cancel"))
            return;
        buildStatusLabel.text = TerrainRandomWorldBuilder.BuildRandomWorld(tilesPerSide, randomWorldSeed);
        RaiseStatusChanged();
    }

    static int CountTiles(TerrainRegion region)
    {
        int count = 0;
        foreach (Vector2Int ignoredCoordinate in region.TilesInside()) count++;
        return count;
    }

    void RefreshRegionList()
    {
        TerrainRegion[] regions = Object.FindObjectsByType<TerrainRegion>(FindObjectsInactive.Include);
        if (selectedRegion != null && System.Array.IndexOf(regions, selectedRegion) < 0) selectedRegion = null;
        if (selectedRegion == null && regions.Length > 0) selectedRegion = regions[0];

        regionListContainer.Clear();
        foreach (TerrainRegion region in regions)
        {
            TerrainRegion capturedRegion = region;
            regionListContainer.Add(TerrainUiLists.MakeFlatRow(region.name, region.mode + ", " + CountTiles(region) + " tiles", region == selectedRegion,
                (ClickEvent clickEvent) => SelectRegion(capturedRegion)));
        }

        regionListCard.style.display = regions.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        emptyState.style.display = regions.Length == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        detailGroup.style.display = selectedRegion != null ? DisplayStyle.Flex : DisplayStyle.None;
        profileField.SetValueWithoutNotify(selectedRegion != null ? selectedRegion.profile : null);
        regeneratedLabel.text = regeneratedText;

        bool hasProfile = selectedRegion != null && selectedRegion.profile != null;
        generateButton.SetEnabled(hasProfile && selectedRegion.mode != TerrainRegionMode.Hand);
        TerrainTile activeTile;
        previewButton.SetEnabled(hasProfile && TerrainTilesPanel.TryGetActiveTile(out activeTile));
        RaiseStatusChanged();
    }

    void SelectRegion(TerrainRegion region)
    {
        selectedRegion = region;
        regeneratedText = string.Empty;
        RefreshRegionList();
    }

    void OnProfileChanged(ChangeEvent<Object> changeEvent)
    {
        if (selectedRegion == null) return;
        Undo.RecordObject(selectedRegion, "Set Terrain Region Profile");
        selectedRegion.profile = changeEvent.newValue as TerrainGenerationProfile;
        EditorUtility.SetDirty(selectedRegion);
        RefreshRegionList();
    }

    void CreateRegionAroundActiveTile()
    {
        GameObject regionObject = new GameObject("TerrainRegion");
        TerrainRegion createdRegion = regionObject.AddComponent<TerrainRegion>();
        TerrainTile activeTile;
        if (TerrainTilesPanel.TryGetActiveTile(out activeTile))
        {
            Vector2 center = TerrainTile.CenterOfTile(activeTile.tileCoordinate);
            regionObject.transform.position = new Vector3(center.x, 0f, center.y);
            // bounds are world coordinates, so the default box must be moved onto the tile by hand
            createdRegion.boundsMin = new Vector3(center.x - 150f, createdRegion.boundsMin.y, center.y - 150f);
            createdRegion.boundsMax = new Vector3(center.x + 150f, createdRegion.boundsMax.y, center.y + 150f);
        }
        Undo.RegisterCreatedObjectUndo(regionObject, "Create Terrain Region");
        Selection.activeGameObject = regionObject;
        selectedRegion = createdRegion;
        RefreshRegionList();
    }

    void GenerateSelectedRegion()
    {
        if (selectedRegion == null) return;
        bool allowHandAuthored = overwriteHandAuthored;
        List<Vector2Int> tiles = TerrainGenerateTool.ExistingTilesInside(selectedRegion);

        if (!allowHandAuthored && AnyTileHandAuthored(tiles) &&
            !EditorUtility.DisplayDialog("Hand-authored tiles", "Some tiles in this region are hand authored and will be skipped. Generate the rest?", "Generate", "Cancel"))
            return;

        try
        {
            TerrainGenerateTool.Generate(selectedRegion, allowHandAuthored,
                (float progress, string tileName) => EditorUtility.DisplayProgressBar("Generating terrain", tileName, progress));
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        StringBuilder builder = new StringBuilder("Regenerated:");
        foreach (Vector2Int coordinate in tiles)
        {
            if (!allowHandAuthored && IsHandAuthored(coordinate)) continue;
            builder.Append(" (").Append(coordinate.x).Append(", ").Append(coordinate.y).Append(')');
        }
        regeneratedText = builder.ToString();
        RefreshRegionList();
    }

    static bool IsHandAuthored(Vector2Int coordinate)
    {
        TerrainTileData tileData = AssetDatabase.LoadAssetAtPath<TerrainTileData>(TerrainTileAssets.TileDataPath(coordinate));
        return tileData != null && tileData.handAuthored;
    }

    static bool AnyTileHandAuthored(List<Vector2Int> tiles)
    {
        foreach (Vector2Int coordinate in tiles)
            if (IsHandAuthored(coordinate)) return true;
        return false;
    }

    void PreviewActiveTile()
    {
        TerrainTile activeTile;
        if (selectedRegion == null || selectedRegion.profile == null) return;
        if (!TerrainTilesPanel.TryGetActiveTile(out activeTile)) return;
        TerrainGenerateTool.PreviewOneTile(activeTile, selectedRegion.profile);
    }
}
#endif
