#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class TerrainTerracesPanel : TerrainToolPanel
{
    const string BrushNotice = "Drag to raise ground to the height below, measured from the ground. A stroke only changes spots that are lower. A negative height digs a pit.";
    const string SelectNotice = "Painting is off. Click a plateau to select it, then drag its dots. Nothing you click or drag here paints.";
    static readonly List<string> ModeLabels = new List<string> { "Paint", "Select" };

    static readonly TerrainKeyHint[] Hints =
    {
        new TerrainKeyHint { keys = "Drag", action = "raise" },
        new TerrainKeyHint { keys = "Shift+Drag", action = "carve" },
        new TerrainKeyHint { keys = "Click", action = "select a plateau" },
        new TerrainKeyHint { keys = "Select mode", action = "no painting at all" },
        new TerrainKeyHint { keys = "Drag a dot", action = "move point, height, ramp" },
        new TerrainKeyHint { keys = "Del", action = "delete point or selection" },
        new TerrainKeyHint { keys = "PgUp PgDn", action = "raise / lower" },
        new TerrainKeyHint { keys = "[ ]", action = "size" }
    };

    const long SelectedRefreshMilliseconds = 250;
    const string RampRowClassName = "terrain-ramp-row";
    const float AlongWallShortfallToleranceMetres = 0.25f;
    const float AlongWallFieldMarginMetres = 8f;
    const string RampRowNameClassName = "terrain-ramp-row__name";
    const string ButtonRowClassName = "terrain-button-row";
    static readonly List<string> RampKindLabels = new List<string> { "Along wall", "Outward" };

    readonly Action refreshBrushSize;
    readonly Action refreshPlateauHeight;
    readonly Action refreshCornerRadius;
    readonly VisualElement cornerRadiusRow;
    readonly VisualElement noProfileState;
    readonly Label modeNotice;
    readonly VisualElement brushCard;
    readonly VisualElement nothingSelectedState;
    readonly VisualElement selectedFields;
    readonly Label selectedNameLabel;
    readonly FloatField selectedHeightField;
    readonly Toggle selectedPaintsTopToggle;
    readonly EnumField selectedTopLayerField;
    readonly VisualElement selectedTopLayerRow;
    readonly VisualElement rampsCard;
    readonly VisualElement rampRows;
    readonly Button retraceFromRiverButton;
    string shownRampsSignature;
    IVisualElementScheduledItem selectedRefresh;

    public override string DisplayName => "Plateaus";
    public override string StatusText => TerrainTerraceBrush.StatusText;
    public override IReadOnlyList<TerrainKeyHint> KeyHints => Hints;

    public TerrainTerracesPanel()
    {
        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Plateaus", out actions, out body);
        pane.style.flexGrow = 1f;
        Add(pane);

        actions.Add(TerrainUi.MakeGhost(
            "Rebuild open tiles", ToolkitIcons.Loop,
            "Rebuild every open tile's terrace meshes (use after changing the corner radius).", RebuildOpenTiles));

        // A mode inside the pane (R11): Select turns the brush off so clicking round the plateaus cannot paint by accident.
        body.Add(TerrainUi.MakeSegmented(ModeLabels, TerrainTerraceBrush.PaintEnabled ? 0 : 1, (int modeIndex) => TerrainTerraceBrush.PaintEnabled = modeIndex == 0));
        modeNotice = TerrainUi.MakeHint(BrushNotice);
        body.Add(modeNotice);

        VisualElement brushBody;
        brushCard = TerrainUi.MakeCard("Brush", out brushBody);
        brushBody.Add(TerrainUi.MakeSliderRow(
            "Size", 1f, 40f,
            () => TerrainTerraceBrush.BrushRadiusMetres,
            (float value) => TerrainTerraceBrush.BrushRadiusMetres = value,
            "Brush radius in metres.", out refreshBrushSize));
        brushBody.Add(TerrainUi.MakeSliderRow(
            "Height", TerrainTerraceBrush.MinHeightMetres, TerrainTerraceBrush.MaxHeightMetres,
            () => TerrainTerraceBrush.PlateauHeightMetres,
            (float value) => TerrainTerraceBrush.PlateauHeightMetres = value,
            "Metres above the ground. Negative digs down.", out refreshPlateauHeight));
        body.Add(brushCard);

        VisualElement outlineBody;
        VisualElement outlineCard = TerrainUi.MakeCard("Outline", out outlineBody);
        cornerRadiusRow = TerrainUi.MakeSliderRow(
            "Corner", 0.5f, 8f,
            ReadCornerRadius, WriteCornerRadius,
            "Rounded outline corner radius in metres. Rebuild open tiles to apply.", out refreshCornerRadius);
        outlineBody.Add(cornerRadiusRow);
        noProfileState = TerrainUi.MakeEmpty(
            "No world profile", "Create a Terrain World Profile asset to set the corner radius.", null, null);
        outlineBody.Add(noProfileState);
        body.Add(outlineCard);

        VisualElement selectedBody;
        VisualElement selectedCard = TerrainUi.MakeCard("Selected", out selectedBody);
        nothingSelectedState = TerrainUi.MakeEmpty("No plateau selected", "Click a plateau in the Scene view to move its points, height and ramps.", null, null);
        selectedBody.Add(nothingSelectedState);
        selectedFields = new VisualElement();
        selectedNameLabel = new Label();
        selectedFields.Add(ToolkitChrome.MakePropertyRow("Name", selectedNameLabel, "The selected plateau's object name."));
        selectedHeightField = new FloatField();
        selectedHeightField.formatString = "0.##";
        selectedHeightField.isDelayed = true;
        selectedHeightField.RegisterValueChangedCallback((ChangeEvent<float> changeEvent) =>
            TerrainPlateauHandleCommands.SetHeight(TerrainTerraceBrush.SelectedEditablePlateau(), changeEvent.newValue));
        selectedFields.Add(ToolkitChrome.MakePropertyRow("Height", selectedHeightField, "Metres above what it stands on. Negative is a pit. It never crosses the ground."));
        selectedPaintsTopToggle = new Toggle();
        selectedPaintsTopToggle.RegisterValueChangedCallback((ChangeEvent<bool> changeEvent) => WriteTopPaint());
        selectedFields.Add(ToolkitChrome.MakePropertyRow("Paint top", selectedPaintsTopToggle, "Paint the top with its own ground layer."));
        selectedTopLayerField = new EnumField(TerrainSplatLayer.Grass);
        selectedTopLayerField.RegisterValueChangedCallback((ChangeEvent<Enum> changeEvent) => WriteTopPaint());
        selectedTopLayerRow = ToolkitChrome.MakePropertyRow("Layer", selectedTopLayerField, "The ground layer painted on the top.");
        selectedFields.Add(selectedTopLayerRow);
        VisualElement selectedButtons = new VisualElement();
        selectedButtons.AddToClassList(ButtonRowClassName);
        retraceFromRiverButton = TerrainUi.MakeSecondary("Re-trace from river", ToolkitIcons.Loop,
            "This channel was reshaped by hand, so it no longer follows its river. Give it back to the river.", RetraceSelectedChannel);
        selectedButtons.Add(retraceFromRiverButton);
        selectedButtons.Add(TerrainUi.MakeDestructive("Delete", ToolkitIcons.Trash, "Delete the selected plateau with everything stacked on it.", DeleteSelectedPlateau));
        selectedFields.Add(selectedButtons);
        selectedBody.Add(selectedFields);
        body.Add(selectedCard);

        VisualElement rampsBody;
        VisualElement rampsHeaderActions;
        rampsCard = ToolkitChrome.MakeCard(null, "Ramps", out rampsBody, out rampsHeaderActions);
        rampsHeaderActions.Add(TerrainUi.MakeGhost("Add ramp", ToolkitIcons.Plus,
            "Add a footpath along the wall, starting on the side nearest the Scene view camera.", AddRampToSelectedPlateau));
        rampRows = new VisualElement();
        rampsBody.Add(rampRows);
        body.Add(rampsCard);

        VisualElement keysBody;
        VisualElement keysCard = TerrainUi.MakeCard("Keys", out keysBody);
        // One wrapping line each: a two-column grid clips the action at the docked width (R01).
        foreach (TerrainKeyHint hint in Hints)
            keysBody.Add(TerrainUi.MakeHint(hint.keys + ":  " + hint.action));
        body.Add(keysCard);

        RefreshControls();
        RefreshSelected();
    }

    public override void OnShown()
    {
        TerrainTerraceBrush.Enable();
        TerrainTerraceBrush.StateChanged += OnBrushStateChanged;
        RefreshControls();
        RefreshSelected();
        // A handle drag, a key or an Undo can change the selected plateau without this panel hearing of it.
        if (selectedRefresh == null) selectedRefresh = schedule.Execute(RefreshSelected).Every(SelectedRefreshMilliseconds);
        else selectedRefresh.Resume();
    }

    public override void OnHidden()
    {
        TerrainTerraceBrush.StateChanged -= OnBrushStateChanged;
        TerrainTerraceBrush.Disable();
        if (selectedRefresh != null) selectedRefresh.Pause();
    }

    void RefreshSelected()
    {
        TerrainPlateau plateau = TerrainTerraceBrush.SelectedEditablePlateau();
        bool hasSelection = plateau != null;
        nothingSelectedState.style.display = hasSelection ? DisplayStyle.None : DisplayStyle.Flex;
        selectedFields.style.display = hasSelection ? DisplayStyle.Flex : DisplayStyle.None;
        rampsCard.style.display = hasSelection ? DisplayStyle.Flex : DisplayStyle.None;
        if (!hasSelection)
        {
            shownRampsSignature = null;
            return;
        }

        selectedNameLabel.text = plateau.name;
        // Never overwrite a number the owner is in the middle of typing.
        if (selectedHeightField.focusController == null || selectedHeightField.focusController.focusedElement != selectedHeightField)
            selectedHeightField.SetValueWithoutNotify(plateau.heightMetres);
        selectedPaintsTopToggle.SetValueWithoutNotify(plateau.paintsTop);
        selectedTopLayerField.SetValueWithoutNotify(plateau.topLayer);
        selectedTopLayerRow.style.display = plateau.paintsTop ? DisplayStyle.Flex : DisplayStyle.None;

        TerrainRiverBankChannel channel = plateau.GetComponent<TerrainRiverBankChannel>();
        TerrainGeneratedMarker marker = plateau.GetComponent<TerrainGeneratedMarker>();
        bool isHandEditedChannel = channel != null && marker != null && marker.locked;
        retraceFromRiverButton.style.display = isHandEditedChannel ? DisplayStyle.Flex : DisplayStyle.None;

        List<TerrainRamp> ramps = new List<TerrainRamp>();
        System.Text.StringBuilder signature = new System.Text.StringBuilder(plateau.GetEntityId().ToString());
        // The path-length warning depends on the outline, so an outline edit must rebuild the rows.
        float controlPointSum = 0f;
        foreach (Vector2 controlPoint in plateau.controlPointsLocal) controlPointSum += controlPoint.x * 1.7f + controlPoint.y;
        Vector3 plateauPosition = plateau.transform.position;
        signature.Append('|').Append(plateau.heightMetres.ToString("0.00")).Append(plateau.controlPointsLocal.Count).Append(controlPointSum.ToString("0.000"))
            .Append(plateauPosition.x.ToString("0.00")).Append(plateauPosition.y.ToString("0.00")).Append(plateauPosition.z.ToString("0.00"));
        TerrainRamp selectedRamp = TerrainTerraceBrush.SelectedRampObject();
        foreach (TerrainRamp ramp in plateau.GetComponentsInChildren<TerrainRamp>())
        {
            if (ramp.OwningPlateau != plateau) continue;
            ramps.Add(ramp);
            signature.Append('|').Append(ramp.GetEntityId().ToString()).Append(ramp.kind).Append(ramp.runsClockwise)
                .Append(ramp.widthMetres.ToString("0.0")).Append(ramp.runMetres.ToString("0.0")).Append(ramp == selectedRamp);
        }
        if (signature.ToString() == shownRampsSignature) return;
        shownRampsSignature = signature.ToString();

        rampRows.Clear();
        if (ramps.Count == 0)
        {
            rampRows.Add(TerrainUi.MakeHint("No way up yet. Add ramp puts a footpath on the side facing the camera."));
            return;
        }
        foreach (TerrainRamp ramp in ramps) rampRows.Add(MakeRampRow(ramp, ramp == selectedRamp));
    }

    VisualElement MakeRampRow(TerrainRamp ramp, bool isSelected)
    {
        // Two lines, so nothing is squeezed at the docked width: what it is and its actions, then its kind.
        VisualElement block = new VisualElement();
        VisualElement row = new VisualElement();
        row.AddToClassList(RampRowClassName);
        block.Add(row);
        TerrainRamp capturedRamp = ramp;

        // Width x run; the words are in the tooltip.
        string sizeText = ramp.widthMetres.ToString("0.#") + " x " + ramp.runMetres.ToString("0.#") + " m";
        Button selectButton = TerrainUi.MakeGhost(sizeText, null, "Width x run in metres. Select this ramp: its three handles show in the Scene view.",
            () => { if (capturedRamp != null) Selection.activeGameObject = capturedRamp.gameObject; });
        selectButton.AddToClassList(RampRowNameClassName);
        selectButton.EnableInClassList("terrain-list-row--selected", isSelected);
        row.Add(selectButton);
        row.Add(TerrainUi.MakeIconSquare(ToolkitIcons.Loop, "Turn an along-wall path to climb the other way round the plateau.", () =>
        {
            if (capturedRamp != null) TerrainPlateauHandleCommands.SetRampKind(capturedRamp, capturedRamp.kind, !capturedRamp.runsClockwise);
        }));
        row.Add(TerrainUi.MakeIconSquare(ToolkitIcons.Trash, "Delete this ramp.", () =>
        {
            if (capturedRamp != null) TerrainPlateauHandleCommands.DeleteRamp(capturedRamp);
        }));

        VisualElement kindRow = new VisualElement();
        kindRow.AddToClassList(RampRowClassName);
        kindRow.Add(TerrainUi.MakeSegmented(RampKindLabels, ramp.kind == TerrainRampKind.AlongWall ? 0 : 1, (int kindIndex) =>
        {
            if (capturedRamp == null) return;
            TerrainPlateauHandleCommands.SetRampKind(capturedRamp, kindIndex == 0 ? TerrainRampKind.AlongWall : TerrainRampKind.Outward, capturedRamp.runsClockwise);
        }));
        block.Add(kindRow);

        TerrainPlateau plateau = ramp.OwningPlateau;
        if (ramp.kind == TerrainRampKind.AlongWall && plateau != null)
        {
            float wantedLengthMetres = TerrainSurfaceField.AlongWallWantedPathLengthMetres(ramp.runMetres);
            float builtLengthMetres = BuiltAlongWallPathLengthMetres(plateau, ramp);
            if (builtLengthMetres < wantedLengthMetres - AlongWallShortfallToleranceMetres)
                block.Add(TerrainUi.MakeHint("Path stops at " + builtLengthMetres.ToString("0.#") + " of " + wantedLengthMetres.ToString("0.#") + " m: the outline turns back on it."));
        }
        return block;
    }

    // Builds the surface field once per row rebuild (never per poll) to read how much wall the path really follows.
    static float BuiltAlongWallPathLengthMetres(TerrainPlateau plateau, TerrainRamp ramp)
    {
        float wantedLengthMetres = TerrainSurfaceField.AlongWallWantedPathLengthMetres(ramp.runMetres);
        try
        {
            // Ancestors come first so the field keeps the stacked heights; the plateau itself is last.
            List<TerrainPlateau> plateauChain = new List<TerrainPlateau>();
            for (TerrainPlateau current = plateau; current != null && plateauChain.Count < 32; current = current.parent) plateauChain.Insert(0, current);

            List<TerrainSurfacePlateauInput> plateauInputs = new List<TerrainSurfacePlateauInput>();
            List<TerrainSurfaceRampInput> rampInputs = new List<TerrainSurfaceRampInput>();
            TerrainPlateau.CollectSurfaceInputs(plateauChain, plateauInputs, rampInputs);

            int ownRampCount = 0;
            int ownRampIndex = -1;
            foreach (TerrainRamp candidate in plateau.GetComponentsInChildren<TerrainRamp>())
            {
                if (candidate.OwningPlateau != plateau) continue;
                if (candidate == ramp) ownRampIndex = ownRampCount;
                ownRampCount++;
            }
            if (ownRampIndex < 0) return wantedLengthMetres;
            int rampIndex = rampInputs.Count - ownRampCount + ownRampIndex;
            if (rampIndex < 0 || rampIndex >= rampInputs.Count) return wantedLengthMetres;

            Unity.Mathematics.float2[] outline = plateauInputs[plateauInputs.Count - 1].outlineWorld;
            if (outline == null || outline.Length < 3) return wantedLengthMetres;
            Unity.Mathematics.float2 rectMinimum = outline[0];
            Unity.Mathematics.float2 rectMaximum = outline[0];
            for (int pointIndex = 1; pointIndex < outline.Length; pointIndex++)
            {
                rectMinimum = Unity.Mathematics.math.min(rectMinimum, outline[pointIndex]);
                rectMaximum = Unity.Mathematics.math.max(rectMaximum, outline[pointIndex]);
            }
            float reachMetres = ramp.runMetres + ramp.widthMetres + TerrainSurfaceField.AlongWallLandingMetres;
            TerrainSurfaceField field = TerrainSurfaceField.BuildForRect(plateauInputs, rampInputs, rectMinimum - reachMetres, rectMaximum + reachMetres, AlongWallFieldMarginMetres);
            return field.AlongWallPathLengthMetres(rampIndex);
        }
        catch (Exception)
        {
            return wantedLengthMetres;
        }
    }

    void WriteTopPaint()
    {
        TerrainPlateauHandleCommands.SetTopPaint(TerrainTerraceBrush.SelectedEditablePlateau(), selectedPaintsTopToggle.value, (TerrainSplatLayer)selectedTopLayerField.value);
        RefreshSelected();
    }

    static void AddRampToSelectedPlateau()
    {
        TerrainPlateau plateau = TerrainTerraceBrush.SelectedEditablePlateau();
        if (plateau == null) return;
        SceneView sceneView = SceneView.lastActiveSceneView;
        Vector3 cameraPosition = sceneView != null && sceneView.camera != null ? sceneView.camera.transform.position : plateau.transform.position + Vector3.back * 100f;
        TerrainRamp ramp = TerrainPlateauHandleCommands.AddRamp(plateau, cameraPosition);
        if (ramp != null) Selection.activeGameObject = ramp.gameObject;
    }

    static void RetraceSelectedChannel()
    {
        TerrainPlateau plateau = TerrainTerraceBrush.SelectedEditablePlateau();
        if (plateau != null) TerrainRiverBankChannelBuilder.UnlockAndRetrace(plateau.GetComponent<TerrainRiverBankChannel>());
    }

    static void DeleteSelectedPlateau()
    {
        TerrainPlateau plateau = TerrainTerraceBrush.SelectedEditablePlateau();
        if (plateau == null) return;
        if (!EditorUtility.DisplayDialog("Delete plateau", "Delete " + plateau.name + " and everything stacked on it? Undo brings it back.", "Delete", "Cancel")) return;
        TerrainPlateauBrushCommands.DeletePlateauAndItsStack(plateau);
    }

    static float ReadCornerRadius()
    {
        TerrainWorldProfile profile = TerrainWorldProfile.FindOrCreateInProject();
        return profile != null ? profile.terraceCornerRadiusMetres : 0.5f;
    }

    static void WriteCornerRadius(float value)
    {
        TerrainWorldProfile profile = TerrainWorldProfile.FindOrCreateInProject();
        if (profile == null)
            return;
        Undo.RecordObject(profile, "Change terrace corner radius");
        profile.terraceCornerRadiusMetres = value;
        EditorUtility.SetDirty(profile);
    }

    static void RebuildOpenTiles()
    {
        EditorApplication.ExecuteMenuItem("Stitch Punk/Terrain/Dev/Terraces/Rebuild All Open Tiles");
    }

    void OnBrushStateChanged()
    {
        RefreshControls();
        RaiseStatusChanged();
    }

    void RefreshControls()
    {
        bool paints = TerrainTerraceBrush.PaintEnabled;
        modeNotice.text = paints ? BrushNotice : SelectNotice;
        brushCard.SetEnabled(paints);
        refreshBrushSize();
        refreshPlateauHeight();

        bool hasProfile = TerrainWorldProfile.FindOrCreateInProject() != null;
        cornerRadiusRow.style.display = hasProfile ? DisplayStyle.Flex : DisplayStyle.None;
        noProfileState.style.display = hasProfile ? DisplayStyle.None : DisplayStyle.Flex;
        if (hasProfile)
            refreshCornerRadius();
    }
}
#endif
