#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// The Stops tab: where travelling caravans park and camp (TravellingCaravans_System.md). The work is done in the
// Scene view by CaravanStopZoneTool; this panel picks what the next click places and edits the selected stop.
public sealed class TerrainStopsPanel : TerrainToolPanel
{
    static readonly CaravanStopZoneKind[] Kinds = { CaravanStopZoneKind.TownParking, CaravanStopZoneKind.CityParking, CaravanStopZoneKind.Camp };
    static readonly string[] KindLabels = { "Town", "City", "Camp" };
    static readonly string[] BayCountLabels = { "1", "2", "3", "4", "5", "6" };
    static readonly TerrainKeyHint[] Hints =
    {
        new TerrainKeyHint { keys = "Click", action = "Place a stop beside a road" },
        new TerrainKeyHint { keys = "Drag", action = "Slide a stop along the road" },
    };

    readonly VisualElement emptyHost = new VisualElement();
    readonly List<VisualElement> cards = new List<VisualElement>();
    readonly VisualElement newKindHost = new VisualElement();
    readonly VisualElement newBaysHost = new VisualElement();
    readonly VisualElement stopListContainer = new VisualElement();
    readonly Label noStopsLine;
    readonly VisualElement selectedCard;
    readonly Label nothingSelectedLine;
    readonly VisualElement selectedKindHost = new VisualElement();
    readonly VisualElement selectedBaysHost = new VisualElement();
    readonly System.Action minimumStayRefresh;
    readonly System.Action maximumStayRefresh;
    IVisualElementScheduledItem refreshTimer;
    int shownSignature = int.MinValue;
    int stopCount;
    int campCount;

    public override string DisplayName => "Stops";

    public override string StatusText => !CaravanStopZoneTool.IsEntitySceneOpen
        ? "entity scene closed"
        : (stopCount == 1 ? "1 stop, " : stopCount + " stops, ") + (campCount == 1 ? "1 camp" : campCount + " camps");

    public override IReadOnlyList<TerrainKeyHint> KeyHints => Hints;

    public TerrainStopsPanel()
    {
        style.flexGrow = 1f;

        VisualElement pane = TerrainUi.MakePane("Stops", out VisualElement actions, out VisualElement body);
        Add(pane);

        body.Add(TerrainUi.MakeHint("Click beside a road in the Scene view to place a stop. Drag a stop to slide it along the road."));

        emptyHost.Add(TerrainUi.MakeEmpty("Entity scene is closed",
            "Stops are saved in the world's entity scene, so caravans find them whatever tiles are loaded.",
            "Open Entity Scene", CaravanStopZoneTool.OpenEntityScene));
        body.Add(emptyHost);

        // The segmented controls are rebuilt on every change: their hosts fill the field column like a slider's does.
        foreach (VisualElement segmentedHost in new[] { newKindHost, newBaysHost, selectedKindHost, selectedBaysHost })
            segmentedHost.AddToClassList("terrain-ui-slider-field");

        VisualElement nextStopCard = TerrainUi.MakeCard("Next stop", out VisualElement newStopBody);
        cards.Add(nextStopCard);
        body.Add(nextStopCard);
        newStopBody.Add(DotsAnimationToolkit.Editor.ToolkitChrome.MakePropertyRow("Kind", newKindHost, "Towns and cities are visited by day. Wagons on the road at dusk head for the nearest camp."));
        newStopBody.Add(DotsAnimationToolkit.Editor.ToolkitChrome.MakePropertyRow("Bays", newBaysHost, "How many wagons the stop holds"));

        VisualElement listCard = TerrainUi.MakeCard("Stops in this world", out VisualElement listBody);
        cards.Add(listCard);
        body.Add(listCard);
        VisualElement listSurface = TerrainUiLists.MakeListSurface();
        listSurface.Add(stopListContainer);
        listBody.Add(listSurface);
        noStopsLine = TerrainUiLists.MakeWrapLine("No stops yet. Caravans have nowhere to go until the world has two.");
        listBody.Add(noStopsLine);

        selectedCard = TerrainUi.MakeCard("Selected stop", out VisualElement selectedBody);
        nothingSelectedLine = TerrainUiLists.MakeWrapLine("Click a stop in the Scene view or in the list to edit it.");
        selectedBody.Add(nothingSelectedLine);
        selectedBody.Add(DotsAnimationToolkit.Editor.ToolkitChrome.MakePropertyRow("Kind", selectedKindHost, "What the stop is"));
        selectedBody.Add(DotsAnimationToolkit.Editor.ToolkitChrome.MakePropertyRow("Bays", selectedBaysHost, "How many wagons the stop holds"));
        selectedBody.Add(TerrainUi.MakeSliderRow("Shortest stay", 0.25f, 12f, () => SelectedStayHours(false), hours => WriteStayHours(hours, false),
            "Game hours a wagon stays at least", out minimumStayRefresh));
        selectedBody.Add(TerrainUi.MakeSliderRow("Longest stay", 0.25f, 12f, () => SelectedStayHours(true), hours => WriteStayHours(hours, true),
            "Game hours a wagon stays at most. A camp reached at night is kept until morning whatever this says.", out maximumStayRefresh));
        selectedBody.Add(TerrainUi.MakeDestructive("Delete stop", DotsAnimationToolkit.Editor.ToolkitIcons.Trash, "Remove the selected stop", () => CaravanStopZoneTool.DeleteStop(CaravanStopZoneTool.SelectedStop())));
        cards.Add(selectedCard);
        body.Add(selectedCard);
    }

    public override void OnShown()
    {
        CaravanStopZoneTool.Changed += ForceRefresh;
        Selection.selectionChanged += ForceRefresh;
        CaravanStopZoneTool.Arm();
        if (refreshTimer == null) refreshTimer = schedule.Execute(Refresh).Every(250);
        else refreshTimer.Resume();
        ForceRefresh();
    }

    public override void OnHidden()
    {
        CaravanStopZoneTool.Changed -= ForceRefresh;
        Selection.selectionChanged -= ForceRefresh;
        CaravanStopZoneTool.Disarm();
        if (refreshTimer != null) refreshTimer.Pause();
    }

    void ForceRefresh()
    {
        shownSignature = int.MinValue;
        Refresh();
    }

    void Refresh()
    {
        bool sceneIsOpen = CaravanStopZoneTool.IsEntitySceneOpen;
        emptyHost.style.display = sceneIsOpen ? DisplayStyle.None : DisplayStyle.Flex;
        foreach (VisualElement card in cards) card.style.display = sceneIsOpen ? DisplayStyle.Flex : DisplayStyle.None;
        emptyHost.SetEnabled(CaravanStopZoneTool.EntitySceneExists);

        List<CaravanStopZoneAuthoring> stops = CaravanStopZoneTool.StopsInTheEntityScene();
        CaravanStopZoneAuthoring selectedStop = CaravanStopZoneTool.SelectedStop();

        int signature = 17 + (sceneIsOpen ? 1 : 0) + (int)CaravanStopZoneTool.kindToPlace * 3 + CaravanStopZoneTool.bayCountToPlace * 11;
        foreach (CaravanStopZoneAuthoring stop in stops)
            signature = signature * 31 + stop.GetEntityId().GetHashCode() + (int)stop.kind * 7 + stop.bays.Count * 13 + (stop == selectedStop ? 101 : 0);
        if (signature == shownSignature) return;
        shownSignature = signature;

        stopCount = stops.Count;
        campCount = 0;
        stopListContainer.Clear();
        foreach (CaravanStopZoneAuthoring stop in stops)
        {
            if (stop.kind == CaravanStopZoneKind.Camp) campCount++;
            CaravanStopZoneAuthoring listedStop = stop;
            string bayText = stop.bays.Count == 1 ? "1 bay" : stop.bays.Count + " bays";
            stopListContainer.Add(TerrainUiLists.MakeFlatRow(CaravanStopZoneTool.KindLabel(stop.kind), bayText, stop == selectedStop,
                clickEvent => SelectAndFrame(listedStop)));
        }
        noStopsLine.style.display = stops.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

        newKindHost.Clear();
        newKindHost.Add(TerrainUi.MakeSegmented(KindLabels, System.Array.IndexOf(Kinds, CaravanStopZoneTool.kindToPlace), SetKindToPlace));
        newBaysHost.Clear();
        newBaysHost.Add(TerrainUi.MakeSegmented(BayCountLabels, CaravanStopZoneTool.bayCountToPlace - 1, SetBayCountToPlace));

        bool hasSelection = selectedStop != null;
        nothingSelectedLine.style.display = hasSelection ? DisplayStyle.None : DisplayStyle.Flex;
        for (int childIndex = 1; childIndex < nothingSelectedLine.parent.childCount; childIndex++)
            nothingSelectedLine.parent[childIndex].style.display = hasSelection ? DisplayStyle.Flex : DisplayStyle.None;
        selectedKindHost.Clear();
        selectedBaysHost.Clear();
        if (hasSelection)
        {
            selectedKindHost.Add(TerrainUi.MakeSegmented(KindLabels, System.Array.IndexOf(Kinds, selectedStop.kind),
                kindIndex => CaravanStopZoneTool.SetKind(CaravanStopZoneTool.SelectedStop(), Kinds[kindIndex])));
            selectedBaysHost.Add(TerrainUi.MakeSegmented(BayCountLabels, Mathf.Clamp(selectedStop.bays.Count, 1, BayCountLabels.Length) - 1,
                bayIndex => CaravanStopZoneTool.SetBayCount(CaravanStopZoneTool.SelectedStop(), bayIndex + 1)));
            minimumStayRefresh();
            maximumStayRefresh();
        }

        RaiseStatusChanged();
    }

    void SetKindToPlace(int kindIndex)
    {
        CaravanStopZoneTool.kindToPlace = Kinds[kindIndex];
        ForceRefresh();
    }

    void SetBayCountToPlace(int bayIndex)
    {
        CaravanStopZoneTool.bayCountToPlace = bayIndex + 1;
        ForceRefresh();
    }

    static void SelectAndFrame(CaravanStopZoneAuthoring stop)
    {
        Selection.activeGameObject = stop.gameObject;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
    }

    static float SelectedStayHours(bool longest)
    {
        CaravanStopZoneAuthoring selectedStop = CaravanStopZoneTool.SelectedStop();
        if (selectedStop == null) return 1f;
        return longest ? selectedStop.maximumStayHours : selectedStop.minimumStayHours;
    }

    void WriteStayHours(float hours, bool longest)
    {
        CaravanStopZoneAuthoring selectedStop = CaravanStopZoneTool.SelectedStop();
        if (selectedStop == null) return;
        float minimumStayHours = longest ? Mathf.Min(selectedStop.minimumStayHours, hours) : hours;
        float maximumStayHours = longest ? hours : Mathf.Max(selectedStop.maximumStayHours, hours);
        CaravanStopZoneTool.SetStayHours(selectedStop, minimumStayHours, maximumStayHours);
        minimumStayRefresh();
        maximumStayRefresh();
    }
}
#endif
