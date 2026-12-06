#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.UIElements;
using DotsAnimationToolkit.Editor;

public sealed class TerrainWaterPanel : TerrainToolPanel
{
    const float DefaultRiverLengthMetres = 80f;
    const float RiverEndNearWorldEdgeMetres = 100f;
    const string DefaultProfileFolder = "Assets/Terrain/Profiles";
    const string DefaultProfilePath = DefaultProfileFolder + "/DefaultWaterProfile.asset";
    const string DefaultWaterMaterialPath = "Assets/Materials/Terrain/M_PaintedWater.mat";

    readonly VisualElement listSurface = TerrainUiLists.MakeListSurface();
    readonly VisualElement emptyHost = new VisualElement();
    readonly VisualElement cardsHost = new VisualElement();
    readonly VisualElement detailCard;
    readonly ObjectField profileField = new ObjectField();
    readonly VisualElement profileRow;
    readonly Label warningLabel = new Label();
    readonly Label riverWidthLabel = new Label();
    readonly Button useProfileWidthButton;

    static readonly TerrainKeyHint[] Hints =
    {
        new TerrainKeyHint { keys = "Click river", action = "select" },
        new TerrainKeyHint { keys = "Click line", action = "add point" },
        new TerrainKeyHint { keys = "Drag", action = "move or bend" },
        new TerrainKeyHint { keys = "Drag squares", action = "width here" },
        new TerrainKeyHint { keys = "Shift+squares", action = "width everywhere" },
        new TerrainKeyHint { keys = "Shift+click", action = "extend" },
        new TerrainKeyHint { keys = "Del", action = "remove point" }
    };
    Component selectedItem;
    IVisualElementScheduledItem refreshTimer;
    int lastRiverCount = -1;
    int lastBodyCount = -1;
    int lastCrossingCount = -1;

    public override string DisplayName => "Water";
    public override string StatusText =>
        "Water: " + Mathf.Max(lastRiverCount, 0) + " rivers, " + Mathf.Max(lastBodyCount, 0) + " bodies, " + Mathf.Max(lastCrossingCount, 0) + " crossings";

    public override IReadOnlyList<TerrainKeyHint> KeyHints => Hints;

    public TerrainWaterPanel()
    {
        style.flexGrow = 1f;

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Water", out actions, out body);
        Add(pane);

        actions.Add(TerrainUi.MakePrimary("New river", ToolkitIcons.Plus, "Add a river in front of the Scene view, then drag its dots or click its line to add more", CreateRiver));

        body.Add(TerrainUi.MakeHint("Click a river in the Scene view to shape it. Water bodies are boxes, crossings keep a channel open for roads."));

        warningLabel.AddToClassList("terrain-warning");
        body.Add(warningLabel);

        emptyHost.Add(TerrainUi.MakeEmpty("No water yet", "Create a river, a lake or sea, or a crossing to start.", "New river", CreateRiver));

        VisualElement listCardBody;
        VisualElement listCard = TerrainUi.MakeCard("In this scene", out listCardBody);
        listCardBody.Add(listSurface);
        cardsHost.Add(listCard);

        VisualElement detailCardBody;
        detailCard = TerrainUi.MakeCard("Selected", out detailCardBody);
        VisualElement selectedButtonRow = new VisualElement();
        selectedButtonRow.AddToClassList("terrain-scatter-button-row");
        selectedButtonRow.Add(TerrainUi.MakeSecondary("Select", null, "Select it in the hierarchy and frame it in the Scene view", FrameSelectedItem));
        selectedButtonRow.Add(TerrainUi.MakeDestructive("Delete", ToolkitIcons.Trash, "Delete the selected water item", DeleteSelectedItem));
        detailCardBody.Add(selectedButtonRow);
        profileField.objectType = typeof(TerrainWaterProfile);
        profileField.allowSceneObjects = false;
        profileField.AddToClassList("terrain-ellipsis-field");
        profileField.RegisterValueChangedCallback(OnProfileChanged);
        profileRow = ToolkitChrome.MakePropertyRow("Profile", profileField, "What this water looks like");
        detailCardBody.Add(profileRow);
        riverWidthLabel.AddToClassList("toolkit-hint");
        detailCardBody.Add(riverWidthLabel);
        useProfileWidthButton = TerrainUi.MakeGhost("Use profile width", null, "Drop this river's own widths and follow the profile's width curve again", UseProfileWidthOnSelectedRiver);
        detailCardBody.Add(useProfileWidthButton);
        cardsHost.Add(detailCard);

        VisualElement actionsCardBody;
        VisualElement actionsCard = TerrainUi.MakeCard("Actions", out actionsCardBody);
        actionsCardBody.Add(TerrainUi.MakeSecondary("Rebake all water", null, "Rebake every tile under water", () => TerrainWaterBaker.RebakeAllWater(true)));
        cardsHost.Add(actionsCard);

        VisualElement createCardBody;
        VisualElement createCard = TerrainUi.MakeCard("Create", out createCardBody);
        VisualElement createButtonRow = new VisualElement();
        createButtonRow.AddToClassList("terrain-scatter-button-row");
        createButtonRow.Add(TerrainUi.MakeSecondary("New water body", null, "Add a lake or sea box at the active tile", CreateWaterBody));
        createButtonRow.Add(TerrainUi.MakeSecondary("New ford", null, "Add a ford crossing at the Scene view pivot", () => CreateCrossing(TerrainCrossingKind.Ford)));
        createButtonRow.Add(TerrainUi.MakeSecondary("New bridge", null, "Add a bridge crossing at the Scene view pivot", () => CreateCrossing(TerrainCrossingKind.Bridge)));
        createCardBody.Add(createButtonRow);

        body.Add(emptyHost);
        body.Add(cardsHost);
        body.Add(createCard);
    }

    public override void OnShown()
    {
        TerrainWaterBaker.BakeFinished += RefreshLists;
        TerrainRoadTool.EditsRivers = true;
        TerrainRoadTool.IsActive = true;
        TerrainRoadTool.SelectionChanged += FollowSceneViewSelection;
        if (refreshTimer == null) refreshTimer = schedule.Execute(RefreshLists).Every(1000);
        else refreshTimer.Resume();
        RefreshLists();
    }

    public override void OnHidden()
    {
        TerrainWaterBaker.BakeFinished -= RefreshLists;
        TerrainRoadTool.SelectionChanged -= FollowSceneViewSelection;
        TerrainRoadTool.IsActive = false;
        TerrainRoadTool.EditsRivers = false;
        if (refreshTimer != null) refreshTimer.Pause();
    }

    void FollowSceneViewSelection()
    {
        TerrainRiver sceneRiver = TerrainRoadTool.SelectedRiver;
        if (sceneRiver != null && sceneRiver != selectedItem) selectedItem = sceneRiver;
        RefreshLists();
    }

    void RefreshRiverWidth()
    {
        TerrainRiver river = selectedItem as TerrainRiver;
        riverWidthLabel.style.display = river != null ? DisplayStyle.Flex : DisplayStyle.None;
        useProfileWidthButton.style.display = river != null && river.HasKnotWidths ? DisplayStyle.Flex : DisplayStyle.None;
        if (river == null) return;

        const int WidthSampleCount = 16;
        float narrowestMetres = float.MaxValue;
        float widestMetres = 0f;
        for (int sampleIndex = 0; sampleIndex <= WidthSampleCount; sampleIndex++)
        {
            float widthMetres = river.WidthMetresAtFraction(sampleIndex / (float)WidthSampleCount);
            narrowestMetres = Mathf.Min(narrowestMetres, widthMetres);
            widestMetres = Mathf.Max(widestMetres, widthMetres);
        }

        riverWidthLabel.text = "Width " + narrowestMetres.ToString("F1") + " to " + widestMetres.ToString("F1") + " m, "
            + (river.HasKnotWidths ? "set per point" : "from the profile");
    }

    void UseProfileWidthOnSelectedRiver()
    {
        TerrainRiver river = selectedItem as TerrainRiver;
        if (river == null) return;
        Undo.RecordObject(river, "Use Profile River Width");
        river.ClearKnotWidths();
        EditorUtility.SetDirty(river);
        TerrainWaterEvents.RaiseRiver(river);
        RefreshLists();
    }

    void RefreshLists()
    {
        TerrainRiver[] rivers = Object.FindObjectsByType<TerrainRiver>(FindObjectsInactive.Include);
        TerrainWaterBody[] bodies = Object.FindObjectsByType<TerrainWaterBody>(FindObjectsInactive.Include);
        TerrainCrossing[] crossings = Object.FindObjectsByType<TerrainCrossing>(FindObjectsInactive.Include);

        if (selectedItem == null)
        {
            if (rivers.Length > 0) selectedItem = rivers[0];
            else if (bodies.Length > 0) selectedItem = bodies[0];
            else if (crossings.Length > 0) selectedItem = crossings[0];
        }

        listSurface.Clear();
        listSurface.Add(TerrainUiLists.MakeSectionLabel("Rivers"));
        if (rivers.Length == 0) listSurface.Add(TerrainUiLists.MakeWrapLine("No rivers yet."));
        foreach (TerrainRiver river in rivers)
            listSurface.Add(MakeRow(river, river.profile != null ? river.profile.name : "no profile"));

        listSurface.Add(TerrainUiLists.MakeSectionLabel("Water bodies"));
        if (bodies.Length == 0) listSurface.Add(TerrainUiLists.MakeWrapLine("No water bodies yet."));
        foreach (TerrainWaterBody body in bodies)
            listSurface.Add(MakeRow(body, "level " + body.waterLevelMetres.ToString("0.##") + " m"));

        listSurface.Add(TerrainUiLists.MakeSectionLabel("Crossings"));
        if (crossings.Length == 0) listSurface.Add(TerrainUiLists.MakeWrapLine("No crossings yet."));
        foreach (TerrainCrossing crossing in crossings)
            listSurface.Add(MakeRow(crossing, crossing.kind.ToString()));

        int totalCount = rivers.Length + bodies.Length + crossings.Length;
        emptyHost.style.display = totalCount == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        cardsHost.style.display = totalCount == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        detailCard.style.display = selectedItem != null ? DisplayStyle.Flex : DisplayStyle.None;
        profileRow.style.display = SelectedItemHasProfile() ? DisplayStyle.Flex : DisplayStyle.None;
        profileField.SetValueWithoutNotify(GetSelectedProfile());
        RefreshRiverWidth();

        RefreshWarning(rivers, bodies);

        if (rivers.Length != lastRiverCount || bodies.Length != lastBodyCount || crossings.Length != lastCrossingCount)
        {
            lastRiverCount = rivers.Length;
            lastBodyCount = bodies.Length;
            lastCrossingCount = crossings.Length;
            RaiseStatusChanged();
        }
    }

    VisualElement MakeRow(Component item, string metaText)
    {
        return TerrainUiLists.MakeFlatRow(item.name, metaText, item == selectedItem, (ClickEvent clickEvent) => SelectItem(item));
    }

    bool SelectedItemHasProfile()
    {
        return selectedItem is TerrainRiver || selectedItem is TerrainWaterBody;
    }

    TerrainWaterProfile GetSelectedProfile()
    {
        TerrainRiver river = selectedItem as TerrainRiver;
        if (river != null) return river.profile;
        TerrainWaterBody body = selectedItem as TerrainWaterBody;
        return body != null ? body.profile : null;
    }

    void RefreshWarning(TerrainRiver[] rivers, TerrainWaterBody[] bodies)
    {
        List<string> lines = new List<string>();
        int missingTileCount = TerrainWaterBaker.MissingTilesUnderWater().Count;
        int staleTileCount = TerrainWaterBaker.StaleTiles.Count;
        if (missingTileCount > 0)
            lines.Add(missingTileCount + " tiles under water do not exist yet; create them in the Tiles tab");
        if (staleTileCount > 0)
            lines.Add(staleTileCount + " tiles need a rebake; open them or press Rebake All Water");

        TerrainWorldProfile worldProfile = TerrainWorldProfile.FindInProject();
        if (worldProfile != null)
        {
            float tileSize = worldProfile.tileSizeMetres;
            float worldMinX = worldProfile.worldOriginTile.x * tileSize - tileSize * 0.5f;
            float worldMaxX = (worldProfile.worldOriginTile.x + worldProfile.worldTilesX) * tileSize - tileSize * 0.5f;
            float worldMinZ = worldProfile.worldOriginTile.y * tileSize - tileSize * 0.5f;
            float worldMaxZ = (worldProfile.worldOriginTile.y + worldProfile.worldTilesZ) * tileSize - tileSize * 0.5f;
            foreach (TerrainRiver river in rivers)
            {
                SplineContainer container = river.Container;
                if (container == null || container.Splines.Count == 0) continue;
                Vector3 endPoint = container.EvaluatePosition(container.Splines.Count - 1, 1f);
                bool insideBody = false;
                foreach (TerrainWaterBody body in bodies)
                {
                    if (body.ContainsXZ(endPoint.x, endPoint.z))
                    {
                        insideBody = true;
                        break;
                    }
                }
                if (insideBody) continue;

                float nearestEdgeMetres = Mathf.Min(
                    Mathf.Min(endPoint.x - worldMinX, worldMaxX - endPoint.x),
                    Mathf.Min(endPoint.z - worldMinZ, worldMaxZ - endPoint.z));
                if (nearestEdgeMetres > RiverEndNearWorldEdgeMetres)
                    lines.Add("River " + river.name + " ends in the middle of the land with no lake or sea.");
            }
        }

        warningLabel.text = string.Join("\n", lines);
        warningLabel.style.display = lines.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void SelectItem(Component item)
    {
        selectedItem = item;
        // Only a river has Scene-view handles; picking a body or crossing puts the river handles away.
        TerrainRiver river = item as TerrainRiver;
        if (TerrainRoadTool.SelectedStrip != river) TerrainRoadTool.SelectedStrip = river;
        RefreshLists();
    }

    void FrameSelectedItem()
    {
        if (selectedItem == null) return;
        Selection.activeGameObject = selectedItem.gameObject;
        if (SceneView.lastActiveSceneView == null) return;

        TerrainRiver river = selectedItem as TerrainRiver;
        TerrainWaterBody body = selectedItem as TerrainWaterBody;
        TerrainCrossing crossing = selectedItem as TerrainCrossing;
        if (river != null) SceneView.lastActiveSceneView.Frame(river.WorldBounds());
        else if (body != null) SceneView.lastActiveSceneView.Frame(body.WorldBounds());
        else if (crossing != null) SceneView.lastActiveSceneView.Frame(crossing.WorldBounds());
    }

    void DeleteSelectedItem()
    {
        if (selectedItem == null) return;
        if (!EditorUtility.DisplayDialog("Delete water", "Delete " + selectedItem.name + "?", "Delete", "Cancel")) return;
        Undo.DestroyObjectImmediate(selectedItem.gameObject);
        selectedItem = null;
        TerrainRoadTool.SelectedStrip = null;
        RefreshLists();
    }

    void OnProfileChanged(ChangeEvent<Object> changeEvent)
    {
        TerrainWaterProfile newProfile = changeEvent.newValue as TerrainWaterProfile;
        TerrainRiver river = selectedItem as TerrainRiver;
        TerrainWaterBody body = selectedItem as TerrainWaterBody;
        if (river != null)
        {
            Undo.RecordObject(river, "Set Terrain Water Profile");
            river.profile = newProfile;
            EditorUtility.SetDirty(river);
        }
        else if (body != null)
        {
            Undo.RecordObject(body, "Set Terrain Water Profile");
            body.profile = newProfile;
            EditorUtility.SetDirty(body);
        }
        RefreshLists();
    }

    static Vector3 ActiveTileCenterOrNull(out bool hasActiveTile)
    {
        TerrainTile activeTile;
        hasActiveTile = TerrainTilesPanel.TryGetActiveTile(out activeTile);
        if (!hasActiveTile) return Vector3.zero;
        Vector2 tileCenter = TerrainTile.CenterOfTile(activeTile.tileCoordinate);
        return new Vector3(tileCenter.x, 0f, tileCenter.y);
    }

    static Vector3 SceneViewPivotOnGround()
    {
        Vector3 pivot = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        return new Vector3(pivot.x, 0f, pivot.z);
    }

    void CreateRiver()
    {
        bool hasActiveTile;
        Vector3 center = ActiveTileCenterOrNull(out hasActiveTile);
        if (!hasActiveTile) center = SceneViewPivotOnGround();

        GameObject riverObject = new GameObject("TerrainRiver");
        riverObject.transform.position = center;
        SplineContainer container = riverObject.AddComponent<SplineContainer>();
        TerrainRiver createdRiver = riverObject.AddComponent<TerrainRiver>();

        Spline spline = container.Spline;
        spline.Clear();
        float halfLength = DefaultRiverLengthMetres * 0.5f;
        spline.Add(new BezierKnot(new float3(-halfLength, 0f, 0f)), TangentMode.AutoSmooth);
        spline.Add(new BezierKnot(new float3(halfLength, 0f, 0f)), TangentMode.AutoSmooth);

        createdRiver.profile = FindOrCreateDefaultProfile();
        EditorUtility.SetDirty(createdRiver);

        Undo.RegisterCreatedObjectUndo(riverObject, "Create Terrain River");
        Selection.activeGameObject = riverObject;
        selectedItem = createdRiver;
        TerrainRoadTool.SelectedStrip = createdRiver;
        RefreshLists();
    }

    void CreateWaterBody()
    {
        bool hasActiveTile;
        Vector3 center = ActiveTileCenterOrNull(out hasActiveTile);
        if (!hasActiveTile) center = SceneViewPivotOnGround();
        float halfSize = TerrainTile.TileSizeMetres * 0.5f;

        GameObject bodyObject = new GameObject("TerrainWaterBody");
        bodyObject.transform.position = center;
        TerrainWaterBody createdBody = bodyObject.AddComponent<TerrainWaterBody>();
        createdBody.boundsMin = new Vector3(center.x - halfSize, createdBody.boundsMin.y, center.z - halfSize);
        createdBody.boundsMax = new Vector3(center.x + halfSize, createdBody.boundsMax.y, center.z + halfSize);
        createdBody.waterLevelMetres = 0f;
        createdBody.profile = FindOrCreateDefaultProfile();
        EditorUtility.SetDirty(createdBody);
        TerrainWaterEvents.RaiseBody(createdBody);

        Undo.RegisterCreatedObjectUndo(bodyObject, "Create Terrain Water Body");
        Selection.activeGameObject = bodyObject;
        selectedItem = createdBody;
        RefreshLists();
    }

    void CreateCrossing(TerrainCrossingKind kind)
    {
        GameObject crossingObject = new GameObject("Terrain" + kind);
        crossingObject.transform.position = SceneViewPivotOnGround();
        TerrainCrossing createdCrossing = crossingObject.AddComponent<TerrainCrossing>();
        createdCrossing.kind = kind;
        EditorUtility.SetDirty(createdCrossing);
        TerrainWaterEvents.RaiseCrossing(createdCrossing);

        Undo.RegisterCreatedObjectUndo(crossingObject, "Create Terrain Crossing");
        Selection.activeGameObject = crossingObject;
        selectedItem = createdCrossing;
        RefreshLists();
    }

    static TerrainWaterProfile FindOrCreateDefaultProfile()
    {
        string[] guids = AssetDatabase.FindAssets("t:TerrainWaterProfile");
        if (guids.Length > 0)
            return AssetDatabase.LoadAssetAtPath<TerrainWaterProfile>(AssetDatabase.GUIDToAssetPath(guids[0]));

        if (!AssetDatabase.IsValidFolder("Assets/Terrain")) AssetDatabase.CreateFolder("Assets", "Terrain");
        if (!AssetDatabase.IsValidFolder(DefaultProfileFolder)) AssetDatabase.CreateFolder("Assets/Terrain", "Profiles");
        TerrainWaterProfile createdProfile = ScriptableObject.CreateInstance<TerrainWaterProfile>();
        createdProfile.waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(DefaultWaterMaterialPath);
        AssetDatabase.CreateAsset(createdProfile, DefaultProfilePath);
        AssetDatabase.SaveAssets();
        return createdProfile;
    }
}
#endif
