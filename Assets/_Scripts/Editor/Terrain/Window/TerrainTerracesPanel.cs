#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine.UIElements;

public sealed class TerrainTerracesPanel : TerrainToolPanel
{
    const string BrushNotice = "Drag to raise ground to the height below, measured from the ground. A stroke only changes spots that are lower. A negative height digs a pit.";

    static readonly TerrainKeyHint[] Hints =
    {
        new TerrainKeyHint { keys = "Drag", action = "raise" },
        new TerrainKeyHint { keys = "Shift+Drag", action = "carve" },
        new TerrainKeyHint { keys = "Ctrl+Click", action = "select" },
        new TerrainKeyHint { keys = "Del", action = "delete selected" },
        new TerrainKeyHint { keys = "PgUp PgDn", action = "raise / lower selected" },
        new TerrainKeyHint { keys = "[ ]", action = "size" }
    };

    readonly Action refreshBrushSize;
    readonly Action refreshPlateauHeight;
    readonly Action refreshCornerRadius;
    readonly VisualElement cornerRadiusRow;
    readonly VisualElement noProfileState;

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

        body.Add(TerrainUi.MakeHint(BrushNotice));

        VisualElement brushBody;
        VisualElement brushCard = TerrainUi.MakeCard("Brush", out brushBody);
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

        RefreshControls();
    }

    public override void OnShown()
    {
        TerrainTerraceBrush.Enable();
        TerrainTerraceBrush.StateChanged += OnBrushStateChanged;
        RefreshControls();
    }

    public override void OnHidden()
    {
        TerrainTerraceBrush.StateChanged -= OnBrushStateChanged;
        TerrainTerraceBrush.Disable();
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
        EditorApplication.ExecuteMenuItem("Stitch Punk/Terrain/Terraces/Rebuild All Open Tiles");
    }

    void OnBrushStateChanged()
    {
        RefreshControls();
        RaiseStatusChanged();
    }

    void RefreshControls()
    {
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
