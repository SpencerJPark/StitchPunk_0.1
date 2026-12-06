#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.UIElements;
using DotsAnimationToolkit.Editor;

// The Rail mode of the Roads panel: list, selected-rail card, constraint lines and actions.
public sealed class TerrainRailCard
{
    const string GoodLine = "Grade and curves are within the profile limits";
    const string NoProfileLine = "Pick a rail profile to check grade and curves";

    public VisualElement Root { get; } = new VisualElement();

    readonly VisualElement emptyHost = new VisualElement();
    readonly VisualElement cardsHost = new VisualElement();
    readonly VisualElement listBody;
    readonly VisualElement railCard;
    readonly VisualElement constraintBody;
    readonly Label lengthBadge;
    readonly Label pointCountBadge;
    readonly ObjectField profileField = new ObjectField();
    readonly IntegerField priorityField = new IntegerField();
    readonly Action onChanged;
    int lastListSignature;
    string lastConstraintText;

    public TerrainRailCard(Action onChanged)
    {
        this.onChanged = onChanged;

        emptyHost.Add(TerrainUi.MakeEmpty("No rails yet", "Add a rail, then click its line in the Scene view to add points. Pick a rail profile to check grade and curves.", "New Rail", CreateRail));

        VisualElement listCard = TerrainUi.MakeCard("Rails in this scene", out listBody);
        cardsHost.Add(listCard);

        VisualElement railCardBody;
        railCard = TerrainUi.MakeCard("Rail", out railCardBody);
        profileField.objectType = typeof(TerrainRailProfile);
        profileField.allowSceneObjects = false;
        profileField.RegisterValueChangedCallback(OnProfileChanged);
        railCardBody.Add(ToolkitChrome.MakePropertyRow("Profile", profileField, "The grade and curve limits this rail is checked against"));
        priorityField.RegisterValueChangedCallback(OnPriorityChanged);
        railCardBody.Add(ToolkitChrome.MakePropertyRow("Priority", priorityField, "Where rails overlap, the higher priority wins"));
        VisualElement badgeRow = new VisualElement();
        badgeRow.AddToClassList("terrain-badge-row");
        lengthBadge = ToolkitChrome.MakeBadge(string.Empty, ToolkitStatusTone.Neutral);
        pointCountBadge = ToolkitChrome.MakeBadge(string.Empty, ToolkitStatusTone.Neutral);
        badgeRow.Add(lengthBadge);
        badgeRow.Add(pointCountBadge);
        railCardBody.Add(badgeRow);
        railCardBody.Add(TerrainUiLists.MakeSectionLabel("Constraints"));
        constraintBody = new VisualElement();
        railCardBody.Add(constraintBody);
        cardsHost.Add(railCard);

        VisualElement actionsCardBody;
        VisualElement actionsCard = TerrainUi.MakeCard("Actions", out actionsCardBody);
        actionsCardBody.Add(TerrainUi.MakeSecondary("Rebake all roads", null, "Rebake every tile under a road or rail", () => TerrainRoadBaker.RebakeAllRoads(true)));
        actionsCardBody.Add(TerrainUi.MakeDestructive("Delete rail", ToolkitIcons.Trash, "Delete the selected rail", DeleteSelectedRail));
        cardsHost.Add(actionsCard);

        Root.Add(emptyHost);
        Root.Add(cardsHost);
    }

    public void Refresh()
    {
        TerrainRail[] rails = UnityEngine.Object.FindObjectsByType<TerrainRail>(FindObjectsInactive.Include);
        TerrainRail selectedRail = TerrainRoadTool.SelectedRail;

        emptyHost.style.display = rails.Length == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        cardsHost.style.display = rails.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;

        RebuildListIfChanged(rails, selectedRail);

        railCard.style.display = selectedRail != null ? DisplayStyle.Flex : DisplayStyle.None;
        if (selectedRail == null) return;

        profileField.SetValueWithoutNotify(selectedRail.profile);
        priorityField.SetValueWithoutNotify(selectedRail.priority);
        RefreshBadges(selectedRail);
        RefreshConstraintLines(selectedRail);
    }

    void RefreshBadges(TerrainRail rail)
    {
        int pointCount = rail.Container != null ? rail.Container.Spline.Count : 0;
        lengthBadge.text = LengthMetres(rail).ToString("F0") + " m long";
        pointCountBadge.text = pointCount + " points";
    }

    static float LengthMetres(TerrainRail rail)
    {
        return rail.Container != null ? rail.Container.CalculateLength(0) : 0f;
    }

    void RefreshConstraintLines(TerrainRail rail)
    {
        List<string> lines = rail.profile != null ? TerrainRailConstraintOverlay.DescribeLines(rail) : null;
        List<string> structureLines = DescribeViaductAndCrossingLines(rail);
        string signature = (rail.profile == null ? NoProfileLine : (lines == null || lines.Count == 0 ? GoodLine : string.Join("\n", lines)))
            + "\n#" + string.Join("\n", structureLines);
        if (signature == lastConstraintText && constraintBody.childCount > 0) return;
        lastConstraintText = signature;

        constraintBody.Clear();
        if (rail.profile == null)
        {
            AddLine(NoProfileLine, ToolkitStatusTone.Neutral);
        }
        else if (lines == null || lines.Count == 0)
        {
            AddLine(GoodLine, ToolkitStatusTone.Ok);
        }
        else
        {
            foreach (string line in lines) AddLine(line, ToolkitStatusTone.Error);
        }
        foreach (string structureLine in structureLines) AddLine(structureLine, ToolkitStatusTone.Neutral);
    }

    static List<string> DescribeViaductAndCrossingLines(TerrainRail rail)
    {
        List<string> structureLines = new List<string>();
        List<TerrainViaductSpan> spans = TerrainRoadBaker.PlanRailViaductSpans(rail);
        if (spans != null)
        {
            foreach (TerrainViaductSpan span in spans)
            {
                int lengthMetres = Mathf.RoundToInt(span.endArcMetres - span.startArcMetres);
                int startMetres = Mathf.RoundToInt(span.startArcMetres);
                structureLines.Add("Viaduct for " + lengthMetres + " m from " + startMetres + " m");
            }
        }
        if (rail.levelCrossings != null)
        {
            foreach (Vector3 crossing in rail.levelCrossings)
                structureLines.Add("Level crossing at x " + Mathf.RoundToInt(crossing.x) + " z " + Mathf.RoundToInt(crossing.z));
        }
        return structureLines;
    }

    void AddLine(string text, ToolkitStatusTone tone)
    {
        Label line = TerrainUiLists.MakeWrapLine(text);
        TerrainUiLists.SetLineText(line, text, tone);
        constraintBody.Add(line);
    }

    // Rows are rebuilt only when names or the selection change, so a double-click is not eaten by a rebuild between clicks.
    void RebuildListIfChanged(TerrainRail[] rails, TerrainRail selectedRail)
    {
        int signature = selectedRail != null ? selectedRail.GetEntityId().GetHashCode() : 0;
        foreach (TerrainRail rail in rails)
            signature = signature * 31 + rail.name.GetHashCode() + rail.GetEntityId().GetHashCode() + (int)LengthMetres(rail);
        if (signature == lastListSignature && listBody.childCount == rails.Length) return;
        lastListSignature = signature;

        listBody.Clear();
        foreach (TerrainRail rail in rails)
        {
            TerrainRail capturedRail = rail;
            string meta = LengthMetres(rail).ToString("F0") + " m";
            listBody.Add(TerrainUiLists.MakeFlatRow(rail.name, meta, rail == selectedRail,
                (ClickEvent clickEvent) => SelectRail(capturedRail, clickEvent.clickCount >= 2)));
        }
    }

    void SelectRail(TerrainRail rail, bool frame)
    {
        TerrainRoadTool.SelectedStrip = rail;
        if (frame) TerrainRoadTool.FrameSelected();
        Refresh();
        onChanged();
    }

    void CreateRail()
    {
        TerrainRoadTool.CreateRailInFrontOfSceneView();
        Refresh();
        onChanged();
    }

    void OnPriorityChanged(ChangeEvent<int> changeEvent)
    {
        TerrainRail rail = TerrainRoadTool.SelectedRail;
        if (rail == null) return;
        Undo.RecordObject(rail, "Set Terrain Rail Priority");
        rail.priority = changeEvent.newValue;
        EditorUtility.SetDirty(rail);
    }

    void OnProfileChanged(ChangeEvent<UnityEngine.Object> changeEvent)
    {
        TerrainRail rail = TerrainRoadTool.SelectedRail;
        if (rail == null) return;
        Undo.RecordObject(rail, "Set Terrain Rail Profile");
        rail.profile = changeEvent.newValue as TerrainRailProfile;
        EditorUtility.SetDirty(rail);
        Refresh();
    }

    void DeleteSelectedRail()
    {
        TerrainRail rail = TerrainRoadTool.SelectedRail;
        if (rail == null) return;
        if (!EditorUtility.DisplayDialog("Delete rail", "Delete " + rail.name + "?", "Delete", "Cancel")) return;
        Undo.DestroyObjectImmediate(rail.gameObject);
        TerrainRoadTool.SelectedStrip = null;
        Refresh();
        onChanged();
    }
}
#endif
