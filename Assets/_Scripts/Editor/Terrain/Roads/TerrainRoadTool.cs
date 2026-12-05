#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

// Edits roads or rivers (EditsRivers): the same knots, tangents, bends and width handles for both.
[InitializeOnLoad]
public static class TerrainRoadTool
{
    private enum DragKind { None, Knot, Width, TangentIn, TangentOut, Segment }

    private const float KnotPickPixels = 10f;
    private const float LinePickPixels = 8f;
    private const float SampleStepMetres = 1f;
    private const float OtherRoadSampleStepMetres = 4f;
    private const int MaximumSamples = 600;
    private const double RoadListRefreshSeconds = 0.5;
    private const float NewRoadLengthMetres = 24f;

    private static readonly Color OtherRoadColour = new Color(1f, 1f, 1f, 0.35f);
    private static readonly Color OtherRoadHoverColour = new Color(1f, 1f, 1f, 0.8f);
    private static readonly Color SelectedLineColour = new Color(0.95f, 0.95f, 0.9f, 1f);
    private static readonly Color SelectionBlue = new Color(0.24f, 0.55f, 1f, 1f);
    private static readonly Color EdgeLineColour = new Color(0.45f, 0.9f, 0.85f, 0.9f);
    private static readonly Color WidthHandleColour = new Color(1f, 0.75f, 0.15f, 1f);
    private static readonly Color GhostColour = new Color(1f, 1f, 1f, 0.7f);

    private static bool isActive;
    private static TerrainSplineStrip selectedStrip;
    private static bool editsRivers;
    private static bool editsRail;
    private static int selectedKnotIndex = -1;
    private static SceneView lastSceneView;

    private static TerrainSplineStrip[] cachedRoads = new TerrainSplineStrip[0];
    private static double roadListRefreshTime = -1000.0;

    // GetControlID is order-dependent and other Scene-view handlers run in between, so the id seen at mouse-down is what the drag is compared against.
    private static int dragControlId;
    private static DragKind dragKind = DragKind.None;
    private static int hoverKnotIndex = -1;
    private static bool hoverLineValid;
    private static Vector3 hoverLineWorldPoint;
    private static TerrainSplineStrip hoverOtherRoad;

    private static readonly List<Vector3> selectedSamples = new List<Vector3>();
    private static readonly List<Vector3> scratchSamples = new List<Vector3>();
    private static readonly List<Vector2> scratchScreen = new List<Vector2>();
    private static readonly List<Vector3> leftEdge = new List<Vector3>();
    private static readonly List<Vector3> rightEdge = new List<Vector3>();
    private static readonly List<float> selectedHalfWidths = new List<float>();
    private static readonly List<Vector3> knotWorldPositions = new List<Vector3>();
    private static readonly List<Vector2> knotScreenPositions = new List<Vector2>();
    // Index 0 is the in-tangent handle and index 1 the out-tangent handle of the selected knot; empty when no knot is selected.
    private static readonly List<Vector3> tangentWorldPositions = new List<Vector3>();
    private static readonly List<Vector2> tangentScreenPositions = new List<Vector2>();

    // A press on the line is a click (insert a knot) until the mouse moves past the slop, then it is a bend of that curve.
    private static int segmentCurveIndex;
    private static float segmentCurveParameter;
    private static Vector3 segmentGrabWorldPoint;
    private static Vector2 segmentMouseDownPosition;
    private static bool segmentBendStarted;
    private static Vector3 segmentOriginalLeftInControl;
    private static Vector3 segmentOriginalLeftOutControl;
    private static Vector3 segmentOriginalRightInControl;
    private static Vector3 segmentOriginalRightOutControl;

    public static event Action SelectionChanged;

    static TerrainRoadTool()
    {
        SceneView.duringSceneGui += OnSceneGui;
    }

    public static bool IsActive
    {
        get => isActive;
        set
        {
            if (isActive == value)
            {
                return;
            }

            isActive = value;
            if (isActive)
            {
                BrushState.activeTool = TerrainBrushTool.None;
            }
            else
            {
                dragKind = DragKind.None;
                hoverKnotIndex = -1;
                hoverLineValid = false;
                hoverOtherRoad = null;
            }

            SceneView.RepaintAll();
        }
    }

    // Rivers while the Water panel is up, roads otherwise. Switching drops the selection, which belongs to the other kind.
    public static bool EditsRivers
    {
        get => editsRivers;
        set
        {
            if (editsRivers == value)
            {
                return;
            }

            if (value)
            {
                editsRail = false;
            }

            editsRivers = value;
            cachedRoads = FindRoads();
            roadListRefreshTime = EditorApplication.timeSinceStartup;
            SelectedStrip = null;
        }
    }

    public static bool EditsRail
    {
        get => editsRail;
        set
        {
            if (editsRail == value)
            {
                return;
            }

            if (value)
            {
                editsRivers = false;
            }

            editsRail = value;
            cachedRoads = FindRoads();
            roadListRefreshTime = EditorApplication.timeSinceStartup;
            SelectedStrip = null;
        }
    }

    public static TerrainRail SelectedRail => selectedStrip as TerrainRail;

    public static TerrainRoad SelectedRoad
    {
        get => selectedStrip as TerrainRoad;
        set => SelectedStrip = value;
    }

    public static TerrainRiver SelectedRiver => selectedStrip as TerrainRiver;

    public static TerrainSplineStrip SelectedStrip
    {
        get => selectedStrip;
        set
        {
            selectedStrip = value;
            selectedKnotIndex = -1;
            dragKind = DragKind.None;
            SelectionChanged?.Invoke();
            SceneView.RepaintAll();
        }
    }

    public static int SelectedKnotIndex => selectedKnotIndex;

    public static void DeleteSelectedKnot()
    {
        if (selectedStrip == null || selectedKnotIndex < 0)
        {
            return;
        }

        Spline spline = selectedStrip.Container.Spline;
        if (spline == null || selectedKnotIndex >= spline.Count || !TerrainRoadEditing.CanDeleteKnot(spline.Count, spline.Closed))
        {
            return;
        }

        RecordStripForUndo(selectedStrip, UndoName("Delete Road Knot"));
        spline.RemoveAt(selectedKnotIndex);
        selectedKnotIndex = -1;
        EditorUtility.SetDirty(selectedStrip.Container);
        SelectionChanged?.Invoke();
        SceneView.RepaintAll();
    }

    public static void FrameSelected()
    {
        SceneView view = lastSceneView != null ? lastSceneView : SceneView.lastActiveSceneView;
        if (selectedStrip == null || view == null)
        {
            return;
        }

        view.Frame(selectedStrip.WorldBounds(), false);
    }

    public static TerrainRoad CreateRoadInFrontOfSceneView()
    {
        EditsRivers = false;
        EditsRail = false;
        SceneView view = lastSceneView != null ? lastSceneView : SceneView.lastActiveSceneView;
        Vector3 centre = view != null ? view.pivot : Vector3.zero;
        Vector3 rightFlat = Vector3.right;
        if (view != null && view.camera != null)
        {
            Transform cameraTransform = view.camera.transform;
            Vector3 flattened = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up);
            if (flattened.sqrMagnitude > 0.0001f)
            {
                rightFlat = flattened.normalized;
            }

            Ray centreRay = view.camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 groundPoint;
            if (TerrainBrushOverlay.TryRaycastGround(centreRay, out groundPoint))
            {
                centre = groundPoint;
            }
        }

        Vector3 startPoint = SnapToGroundOrKeep(centre - rightFlat * (NewRoadLengthMetres * 0.5f));
        Vector3 endPoint = SnapToGroundOrKeep(centre + rightFlat * (NewRoadLengthMetres * 0.5f));

        GameObject roadObject = new GameObject("Road", typeof(TerrainRoad));
        SceneManager.MoveGameObjectToScene(roadObject, SceneManager.GetActiveScene());
        roadObject.transform.position = Vector3.zero;
        TerrainRoad road = roadObject.GetComponent<TerrainRoad>();
        Spline spline = road.Container.Spline;
        if (spline != null)
        {
            spline.Clear();
            spline.Add(new float3(startPoint.x, startPoint.y, startPoint.z), TangentMode.AutoSmooth);
            spline.Add(new float3(endPoint.x, endPoint.y, endPoint.z), TangentMode.AutoSmooth);
        }

        string[] profileGuids = AssetDatabase.FindAssets("t:TerrainRoadProfile");
        if (profileGuids.Length > 0)
        {
            road.profile = AssetDatabase.LoadAssetAtPath<TerrainRoadProfile>(AssetDatabase.GUIDToAssetPath(profileGuids[0]));
        }

        Undo.RegisterCreatedObjectUndo(roadObject, "Create Road");
        cachedRoads = FindRoads();
        roadListRefreshTime = EditorApplication.timeSinceStartup;
        SelectedRoad = road;
        IsActive = true;
        EditorUtility.SetDirty(road);
        return road;
    }

    public static TerrainRail CreateRailInFrontOfSceneView()
    {
        EditsRail = true;
        SceneView view = lastSceneView != null ? lastSceneView : SceneView.lastActiveSceneView;
        Vector3 centre = view != null ? view.pivot : Vector3.zero;
        Vector3 rightFlat = Vector3.right;
        if (view != null && view.camera != null)
        {
            Transform cameraTransform = view.camera.transform;
            Vector3 flattened = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up);
            if (flattened.sqrMagnitude > 0.0001f)
            {
                rightFlat = flattened.normalized;
            }

            Ray centreRay = view.camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 groundPoint;
            if (TerrainBrushOverlay.TryRaycastGround(centreRay, out groundPoint))
            {
                centre = groundPoint;
            }
        }

        Vector3 startPoint = SnapToGroundOrKeep(centre - rightFlat * (NewRoadLengthMetres * 0.5f));
        Vector3 endPoint = SnapToGroundOrKeep(centre + rightFlat * (NewRoadLengthMetres * 0.5f));

        GameObject railObject = new GameObject("Rail", typeof(TerrainRail));
        SceneManager.MoveGameObjectToScene(railObject, SceneManager.GetActiveScene());
        railObject.transform.position = Vector3.zero;
        TerrainRail rail = railObject.GetComponent<TerrainRail>();
        Spline spline = rail.Container.Spline;
        if (spline != null)
        {
            spline.Clear();
            spline.Add(new float3(startPoint.x, startPoint.y, startPoint.z), TangentMode.AutoSmooth);
            spline.Add(new float3(endPoint.x, endPoint.y, endPoint.z), TangentMode.AutoSmooth);
        }

        string[] profileGuids = AssetDatabase.FindAssets("t:TerrainRailProfile");
        if (profileGuids.Length > 0)
        {
            rail.profile = AssetDatabase.LoadAssetAtPath<TerrainRailProfile>(AssetDatabase.GUIDToAssetPath(profileGuids[0]));
        }

        Undo.RegisterCreatedObjectUndo(railObject, "Create Rail");
        cachedRoads = FindRoads();
        roadListRefreshTime = EditorApplication.timeSinceStartup;
        SelectedStrip = rail;
        IsActive = true;
        EditorUtility.SetDirty(rail);
        return rail;
    }

    private static Vector3 SnapToGroundOrKeep(Vector3 point)
    {
        Ray downRay = new Ray(new Vector3(point.x, point.y + 5000f, point.z), Vector3.down);
        Vector3 groundPoint;
        return TerrainBrushOverlay.TryRaycastGround(downRay, out groundPoint) ? groundPoint : point;
    }

    private static TerrainSplineStrip[] FindRoads()
    {
        if (editsRail)
        {
            return UnityEngine.Object.FindObjectsByType<TerrainRail>(FindObjectsSortMode.None);
        }

        if (editsRivers)
        {
            return UnityEngine.Object.FindObjectsByType<TerrainRiver>(FindObjectsSortMode.None);
        }

        return UnityEngine.Object.FindObjectsByType<TerrainRoad>(FindObjectsSortMode.None);
    }

    private static string UndoName(string roadWording)
    {
        return selectedStrip != null ? roadWording.Replace("Road", selectedStrip.StripNoun) : roadWording;
    }

    // A river keeps one width per knot beside its spline, so a knot edit must be able to undo both.
    private static void RecordStripForUndo(TerrainSplineStrip strip, string undoName)
    {
        Undo.RecordObjects(new UnityEngine.Object[] { strip, strip.Container }, undoName);
    }

    private static void RefreshRoadListIfStale()
    {
        if (EditorApplication.timeSinceStartup - roadListRefreshTime < RoadListRefreshSeconds)
        {
            return;
        }

        roadListRefreshTime = EditorApplication.timeSinceStartup;
        cachedRoads = FindRoads();
    }

    private static void SampleRoad(TerrainSplineStrip road, float stepMetres, List<Vector3> output)
    {
        output.Clear();
        SplineContainer container = road.Container;
        Spline spline = container != null ? container.Spline : null;
        if (spline == null || spline.Count < 2)
        {
            return;
        }

        float chordLength = 0f;
        for (int knotIndex = 1; knotIndex < spline.Count; knotIndex++)
        {
            chordLength += Vector3.Distance(
                container.transform.TransformPoint((Vector3)(float3)spline[knotIndex - 1].Position),
                container.transform.TransformPoint((Vector3)(float3)spline[knotIndex].Position));
        }

        int segmentCount = Mathf.Clamp(Mathf.CeilToInt(chordLength * 1.2f / stepMetres), spline.Count * 2, MaximumSamples);
        for (int step = 0; step <= segmentCount; step++)
        {
            output.Add((Vector3)container.EvaluatePosition(0, step / (float)segmentCount));
        }
    }

    private static void ToScreen(List<Vector3> worldPoints, List<Vector2> output)
    {
        output.Clear();
        for (int index = 0; index < worldPoints.Count; index++)
        {
            output.Add(HandleUtility.WorldToGUIPoint(worldPoints[index]));
        }
    }

    private static void GatherKnots(TerrainSplineStrip road)
    {
        knotWorldPositions.Clear();
        knotScreenPositions.Clear();
        tangentWorldPositions.Clear();
        tangentScreenPositions.Clear();
        Spline spline = road.Container.Spline;
        if (spline == null)
        {
            return;
        }

        for (int knotIndex = 0; knotIndex < spline.Count; knotIndex++)
        {
            Vector3 world = road.Container.transform.TransformPoint((Vector3)(float3)spline[knotIndex].Position);
            knotWorldPositions.Add(world);
            knotScreenPositions.Add(HandleUtility.WorldToGUIPoint(world));
        }

        if (selectedKnotIndex >= 0 && selectedKnotIndex < spline.Count)
        {
            for (int tangentSide = 0; tangentSide < 2; tangentSide++)
            {
                Vector3 controlPointLocal = ComputeTangentHandleLocalPoint(spline, selectedKnotIndex, tangentSide == 0);
                Vector3 controlPointWorld = road.Container.transform.TransformPoint(controlPointLocal);
                tangentWorldPositions.Add(controlPointWorld);
                tangentScreenPositions.Add(HandleUtility.WorldToGUIPoint(controlPointWorld));
            }
        }
    }

    private static Vector3 ComputeTangentHandleLocalPoint(Spline spline, int knotIndex, bool isInTangent)
    {
        BezierKnot knot = spline[knotIndex];
        float3 tangent = isInTangent ? knot.TangentIn : knot.TangentOut;
        Vector3 rotatedOffset = (Vector3)math.mul(knot.Rotation, tangent);
        bool hasNeighbour = spline.Closed || (isInTangent ? knotIndex > 0 : knotIndex < spline.Count - 1);
        int neighbourIndex = isInTangent ? spline.PreviousIndex(knotIndex) : spline.NextIndex(knotIndex);
        return TerrainRoadEditing.TangentControlPointOrDefault(
            (Vector3)(float3)knot.Position, rotatedOffset, (Vector3)(float3)spline[neighbourIndex].Position, hasNeighbour, isInTangent);
    }

    private static Vector3 RawTangentControlPointLocal(BezierKnot knot, bool isInTangent)
    {
        float3 tangent = isInTangent ? knot.TangentIn : knot.TangentOut;
        return (Vector3)(float3)knot.Position + (Vector3)math.mul(knot.Rotation, tangent);
    }

    // Tangents are stored in the knot's rotated frame, so convert the container-local control point back through the rotation.
    private static BezierKnot KnotWithTangentControlPoint(BezierKnot knot, bool isInTangent, Vector3 controlPointLocal)
    {
        float3 offset = (float3)(controlPointLocal - (Vector3)(float3)knot.Position);
        float3 tangent = math.mul(math.inverse(knot.Rotation), offset);
        if (isInTangent)
        {
            knot.TangentIn = tangent;
        }
        else
        {
            knot.TangentOut = tangent;
        }

        return knot;
    }

    public static bool IsDraggingRoad => dragKind != DragKind.None;

    private static bool TryGroundUnderMouse(Vector2 mouse, out Vector3 groundPoint)
    {
        float fallbackPlaneHeight = 0f;
        if (selectedStrip != null && selectedStrip.Container != null && selectedStrip.Container.Spline.Count > 0)
        {
            fallbackPlaneHeight = selectedStrip.Container.transform.TransformPoint((Vector3)(float3)selectedStrip.Container.Spline[0].Position).y;
        }

        return TryDragPointUnderMouse(mouse, fallbackPlaneHeight, out groundPoint);
    }

    private static bool TryDragPointUnderMouse(Vector2 mouse, float fallbackPlaneHeight, out Vector3 point)
    {
        Ray mouseRay = HandleUtility.GUIPointToWorldRay(mouse);
        if (TerrainBrushOverlay.TryRaycastGround(mouseRay, out point))
        {
            return true;
        }

        Plane fallbackPlane = new Plane(Vector3.up, new Vector3(0f, fallbackPlaneHeight, 0f));
        float hitDistance;
        if (fallbackPlane.Raycast(mouseRay, out hitDistance))
        {
            point = mouseRay.GetPoint(hitDistance);
            return true;
        }

        point = Vector3.zero;
        return false;
    }

    private static int WidthHandleSampleIndex()
    {
        int middleIndex = selectedSamples.Count / 2;
        if (selectedKnotIndex < 0 || selectedKnotIndex >= knotWorldPositions.Count || selectedSamples.Count == 0)
        {
            return middleIndex;
        }

        Vector3 knotWorld = knotWorldPositions[selectedKnotIndex];
        int nearestIndex = middleIndex;
        float nearestSquaredDistance = float.MaxValue;
        for (int sampleIndex = 0; sampleIndex < selectedSamples.Count; sampleIndex++)
        {
            float squaredDistance = (selectedSamples[sampleIndex] - knotWorld).sqrMagnitude;
            if (squaredDistance < nearestSquaredDistance)
            {
                nearestSquaredDistance = squaredDistance;
                nearestIndex = sampleIndex;
            }
        }

        return nearestIndex;
    }

    private static void OnSceneGui(SceneView sceneView)
    {
        if (!TerrainEditorVisibility.ToolsLive)
        {
            return;
        }

        if (!isActive)
        {
            return;
        }

        lastSceneView = sceneView;
        Event currentEvent = Event.current;
        int controlId = GUIUtility.GetControlID(FocusType.Passive);

        if (currentEvent.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(controlId);
            return;
        }

        RefreshRoadListIfStale();
        if (selectedStrip != null)
        {
            SampleRoad(selectedStrip, SampleStepMetres, selectedSamples);
            GatherKnots(selectedStrip);
        }

        switch (currentEvent.type)
        {
            case EventType.MouseMove:
                UpdateHover(currentEvent.mousePosition);
                sceneView.Repaint();
                break;
            case EventType.MouseDown:
                if (currentEvent.button == 0 && !currentEvent.alt)
                {
                    HandleLeftMouseDown(currentEvent, controlId);
                }
                else if (currentEvent.button == 1 && !currentEvent.alt)
                {
                    HandleRightMouseDown(currentEvent);
                }
                break;
            case EventType.MouseDrag:
                if (dragKind != DragKind.None && GUIUtility.hotControl == dragControlId)
                {
                    HandleDrag(currentEvent);
                    currentEvent.Use();
                }
                else
                {
                    UpdateHover(currentEvent.mousePosition);
                }
                break;
            case EventType.MouseUp:
                if (dragKind != DragKind.None && GUIUtility.hotControl == dragControlId)
                {
                    if (dragKind == DragKind.Segment && !segmentBendStarted && selectedStrip != null)
                    {
                        int insertedKnotIndex = InsertKnotPreservingShape(selectedStrip, segmentCurveIndex, segmentCurveParameter);
                        if (insertedKnotIndex >= 0)
                        {
                            selectedKnotIndex = insertedKnotIndex;
                            SelectionChanged?.Invoke();
                        }
                    }

                    dragKind = DragKind.None;
                    GUIUtility.hotControl = 0;
                    currentEvent.Use();
                    if (selectedStrip != null)
                    {
                        selectedStrip.RaiseChanged();
                    }

                    SceneView.RepaintAll();
                }
                break;
            case EventType.KeyDown:
                HandleKeyDown(currentEvent);
                break;
            case EventType.Repaint:
                DrawAll();
                break;
        }
    }

    private static void UpdateHover(Vector2 mouse)
    {
        hoverKnotIndex = -1;
        hoverLineValid = false;
        hoverOtherRoad = null;
        if (selectedStrip != null)
        {
            hoverKnotIndex = TerrainRoadEditing.NearestPointIndex(knotScreenPositions, mouse, KnotPickPixels);
            if (hoverKnotIndex < 0)
            {
                hoverLineValid = TryFindOnSelectedLine(mouse, out hoverLineWorldPoint, out float ignoredFraction);
            }
        }

        if (hoverKnotIndex < 0 && !hoverLineValid)
        {
            hoverOtherRoad = FindOtherRoadUnderMouse(mouse);
        }
    }

    private static bool TryFindOnSelectedLine(Vector2 mouse, out Vector3 worldPoint, out float splineFraction)
    {
        worldPoint = Vector3.zero;
        splineFraction = 0f;
        ToScreen(selectedSamples, scratchScreen);
        TerrainRoadEditing.PolylineHit hit;
        if (!TerrainRoadEditing.TryNearestOnPolyline(scratchScreen, mouse, LinePickPixels, out hit))
        {
            return false;
        }

        splineFraction = TerrainRoadEditing.PolylineFraction(scratchScreen.Count, hit.segmentIndex, hit.segmentFraction);
        worldPoint = Vector3.Lerp(selectedSamples[hit.segmentIndex], selectedSamples[hit.segmentIndex + 1], hit.segmentFraction);
        return true;
    }

    private static TerrainSplineStrip FindOtherRoadUnderMouse(Vector2 mouse)
    {
        TerrainSplineStrip best = null;
        float bestDistance = float.MaxValue;
        for (int roadIndex = 0; roadIndex < cachedRoads.Length; roadIndex++)
        {
            TerrainSplineStrip road = cachedRoads[roadIndex];
            if (road == null || road == selectedStrip || road.Container == null)
            {
                continue;
            }

            SampleRoad(road, OtherRoadSampleStepMetres, scratchSamples);
            ToScreen(scratchSamples, scratchScreen);
            TerrainRoadEditing.PolylineHit hit;
            if (TerrainRoadEditing.TryNearestOnPolyline(scratchScreen, mouse, LinePickPixels, out hit) && hit.distancePixels < bestDistance)
            {
                bestDistance = hit.distancePixels;
                best = road;
            }
        }

        return best;
    }

    private static bool TryGetWidthHandles(out Vector3 middlePoint, out Vector2 leftScreen, out Vector2 rightScreen)
    {
        middlePoint = Vector3.zero;
        leftScreen = Vector2.zero;
        rightScreen = Vector2.zero;
        if (selectedStrip == null || selectedSamples.Count < 2)
        {
            return false;
        }

        BuildSelectedEdges();
        int middleIndex = WidthHandleSampleIndex();
        if (middleIndex >= leftEdge.Count || middleIndex >= rightEdge.Count)
        {
            return false;
        }

        middlePoint = selectedSamples[middleIndex];
        leftScreen = HandleUtility.WorldToGUIPoint(leftEdge[middleIndex]);
        rightScreen = HandleUtility.WorldToGUIPoint(rightEdge[middleIndex]);
        return true;
    }

    private static void BuildSelectedEdges()
    {
        leftEdge.Clear();
        rightEdge.Clear();
        selectedHalfWidths.Clear();
        int lastSampleIndex = Mathf.Max(1, selectedSamples.Count - 1);
        for (int sampleIndex = 0; sampleIndex < selectedSamples.Count; sampleIndex++)
        {
            selectedHalfWidths.Add(selectedStrip.WidthMetresAtFraction(sampleIndex / (float)lastSampleIndex) * 0.5f);
        }

        TerrainRoadEditing.BuildEdgeLines(selectedSamples, selectedHalfWidths, leftEdge, rightEdge);
    }

    private static void HandleLeftMouseDown(Event currentEvent, int controlId)
    {
        Vector2 mouse = currentEvent.mousePosition;

        if (selectedStrip != null)
        {
            int tangentIndex = TerrainRoadEditing.NearestPointIndex(tangentScreenPositions, mouse, KnotPickPixels);
            if (tangentIndex >= 0 && selectedKnotIndex >= 0 && selectedKnotIndex < knotScreenPositions.Count
                && Vector2.Distance(mouse, tangentScreenPositions[tangentIndex]) < Vector2.Distance(mouse, knotScreenPositions[selectedKnotIndex]))
            {
                BeginDrag(tangentIndex == 0 ? DragKind.TangentIn : DragKind.TangentOut, controlId, "Drag Road Tangent");
                currentEvent.Use();
                return;
            }

            int knotIndex = TerrainRoadEditing.NearestPointIndex(knotScreenPositions, mouse, KnotPickPixels);
            if (knotIndex >= 0)
            {
                selectedKnotIndex = knotIndex;
                if (currentEvent.clickCount == 2)
                {
                    ToggleKnotCornerAndSmooth(knotIndex);
                    SelectionChanged?.Invoke();
                    currentEvent.Use();
                    return;
                }

                BeginDrag(DragKind.Knot, controlId, "Move Road Knot");
                SelectionChanged?.Invoke();
                currentEvent.Use();
                return;
            }

            Vector3 middlePoint;
            Vector2 leftScreen;
            Vector2 rightScreen;
            if (TryGetWidthHandles(out middlePoint, out leftScreen, out rightScreen)
                && (Vector2.Distance(mouse, leftScreen) <= KnotPickPixels || Vector2.Distance(mouse, rightScreen) <= KnotPickPixels))
            {
                Undo.IncrementCurrentGroup();
                Undo.RecordObject(selectedStrip, UndoName("Change Road Width"));
                dragKind = DragKind.Width;
                GUIUtility.hotControl = controlId;
                dragControlId = controlId;
                currentEvent.Use();
                return;
            }

            Vector3 linePoint;
            float splineFraction;
            if (TryFindOnSelectedLine(mouse, out linePoint, out splineFraction) && TryBeginSegmentGesture(mouse, linePoint, splineFraction, controlId))
            {
                currentEvent.Use();
                return;
            }
        }

        TerrainSplineStrip otherRoad = FindOtherRoadUnderMouse(mouse);
        if (otherRoad != null)
        {
            SelectedStrip = otherRoad;
            currentEvent.Use();
            return;
        }

        Vector3 groundPoint;
        if (selectedStrip != null && currentEvent.shift && !selectedStrip.Container.Spline.Closed && TryGroundUnderMouse(mouse, out groundPoint))
        {
            ExtendSelectedRoad(groundPoint);
            currentEvent.Use();
            return;
        }

        if (selectedStrip != null)
        {
            SelectedStrip = null;
            currentEvent.Use();
        }
    }

    private static void BeginDrag(DragKind kind, int controlId, string undoName)
    {
        Undo.IncrementCurrentGroup();
        RecordStripForUndo(selectedStrip, UndoName(undoName));
        dragKind = kind;
        GUIUtility.hotControl = controlId;
        dragControlId = controlId;
    }

    private static void HandleDrag(Event currentEvent)
    {
        if (selectedStrip == null)
        {
            return;
        }

        Vector3 groundPoint;
        if (dragKind == DragKind.Knot)
        {
            Spline spline = selectedStrip.Container.Spline;
            if (selectedKnotIndex < 0 || selectedKnotIndex >= spline.Count || selectedKnotIndex >= knotWorldPositions.Count)
            {
                return;
            }

            if (!TryDragPointUnderMouse(currentEvent.mousePosition, knotWorldPositions[selectedKnotIndex].y, out groundPoint))
            {
                return;
            }

            BezierKnot knot = spline[selectedKnotIndex];
            knot.Position = (float3)selectedStrip.Container.transform.InverseTransformPoint(groundPoint);
            spline.SetKnot(selectedKnotIndex, knot);
            EditorUtility.SetDirty(selectedStrip.Container);
        }
        else if (dragKind == DragKind.TangentIn || dragKind == DragKind.TangentOut)
        {
            DragSelectedKnotTangent(currentEvent, dragKind == DragKind.TangentIn);
        }
        else if (dragKind == DragKind.Segment)
        {
            DragSegmentBend(currentEvent);
        }
        else if (dragKind == DragKind.Width && selectedSamples.Count >= 2)
        {
            int widthSampleIndex = WidthHandleSampleIndex();
            Vector3 middlePoint = selectedSamples[widthSampleIndex];
            if (!TryDragPointUnderMouse(currentEvent.mousePosition, middlePoint.y, out groundPoint))
            {
                return;
            }

            float draggedWidthMetres = TerrainRoadEditing.WidthFromHandleDrag(
                middlePoint, groundPoint, selectedStrip.MinimumHandleWidthMetres, selectedStrip.MaximumHandleWidthMetres);
            // Shift changes the whole strip by the same proportion; a river otherwise changes only at the selected knot.
            selectedStrip.SetWidthFromHandle(selectedKnotIndex, draggedWidthMetres, currentEvent.shift);
            EditorUtility.SetDirty(selectedStrip);
            selectedStrip.RaiseChanged();
        }

        SceneView.RepaintAll();
    }

    private static void DragSelectedKnotTangent(Event currentEvent, bool isInTangent)
    {
        SplineContainer container = selectedStrip.Container;
        Spline spline = container.Spline;
        if (selectedKnotIndex < 0 || selectedKnotIndex >= spline.Count || selectedKnotIndex >= knotWorldPositions.Count)
        {
            return;
        }

        float knotHeight = knotWorldPositions[selectedKnotIndex].y;
        Vector3 groundPoint;
        if (!TryDragPointUnderMouse(currentEvent.mousePosition, knotHeight, out groundPoint))
        {
            return;
        }

        groundPoint.y = knotHeight;

        // Alt is the Scene-view camera and Shift extends a road, so Ctrl (Cmd on macOS) is the free modifier that breaks the tangent pair.
        bool breakPair = currentEvent.control || currentEvent.command;
        TangentMode desiredMode = breakPair ? TangentMode.Broken : TangentMode.Mirrored;
        BezierTangent mainTangent = isInTangent ? BezierTangent.In : BezierTangent.Out;
        spline.SetTangentMode(selectedKnotIndex, desiredMode, mainTangent);

        Vector3 controlPointLocal = container.transform.InverseTransformPoint(groundPoint);
        BezierKnot knot = KnotWithTangentControlPoint(spline[selectedKnotIndex], isInTangent, controlPointLocal);
        spline.SetKnot(selectedKnotIndex, knot, mainTangent);
        EditorUtility.SetDirty(container);
    }

    private static bool TryBeginSegmentGesture(Vector2 mouse, Vector3 linePoint, float splineFraction, int controlId)
    {
        Spline spline = selectedStrip.Container.Spline;
        int curveCount = spline.Closed ? spline.Count : spline.Count - 1;
        if (curveCount < 1)
        {
            return false;
        }

        float curveParameter;
        int curveIndex = spline.SplineToCurveT(splineFraction, out curveParameter);
        segmentCurveIndex = Mathf.Clamp(curveIndex, 0, curveCount - 1);
        segmentCurveParameter = curveParameter;
        segmentGrabWorldPoint = linePoint;
        segmentMouseDownPosition = mouse;
        segmentBendStarted = false;

        BezierKnot leftKnot = spline[segmentCurveIndex];
        BezierKnot rightKnot = spline[spline.NextIndex(segmentCurveIndex)];
        segmentOriginalLeftInControl = RawTangentControlPointLocal(leftKnot, true);
        segmentOriginalLeftOutControl = RawTangentControlPointLocal(leftKnot, false);
        segmentOriginalRightInControl = RawTangentControlPointLocal(rightKnot, true);
        segmentOriginalRightOutControl = RawTangentControlPointLocal(rightKnot, false);

        BeginDrag(DragKind.Segment, controlId, "Bend Road Segment");
        return true;
    }

    // Bends only this curve: both end knots go Broken so the neighbouring curves keep their shape.
    private static void DragSegmentBend(Event currentEvent)
    {
        if (!segmentBendStarted && !TerrainRoadEditing.ExceedsClickSlop(segmentMouseDownPosition, currentEvent.mousePosition))
        {
            return;
        }

        SplineContainer container = selectedStrip.Container;
        Spline spline = container.Spline;
        if (segmentCurveIndex >= spline.Count)
        {
            return;
        }

        Vector3 groundPoint;
        if (!TryDragPointUnderMouse(currentEvent.mousePosition, segmentGrabWorldPoint.y, out groundPoint))
        {
            return;
        }

        int leftIndex = segmentCurveIndex;
        int rightIndex = spline.NextIndex(leftIndex);
        if (!segmentBendStarted)
        {
            segmentBendStarted = true;
            spline.SetTangentMode(leftIndex, TangentMode.Broken);
            spline.SetTangentMode(rightIndex, TangentMode.Broken);

            // Leaving Linear presets explicit tangents on both sides, so put the sides this gesture does not move back.
            spline.SetKnot(leftIndex, KnotWithTangentControlPoint(spline[leftIndex], true, segmentOriginalLeftInControl));
            spline.SetKnot(rightIndex, KnotWithTangentControlPoint(spline[rightIndex], false, segmentOriginalRightOutControl));
        }

        Vector3 worldDelta = groundPoint - segmentGrabWorldPoint;
        worldDelta.y = 0f;
        Vector3 localDelta = container.transform.InverseTransformVector(worldDelta);
        Vector3 leftOutOffset;
        Vector3 rightInOffset;
        TerrainRoadEditing.BendCurveControlOffsets(segmentCurveParameter, localDelta, out leftOutOffset, out rightInOffset);

        spline.SetKnot(leftIndex, KnotWithTangentControlPoint(spline[leftIndex], false, segmentOriginalLeftOutControl + leftOutOffset));
        spline.SetKnot(rightIndex, KnotWithTangentControlPoint(spline[rightIndex], true, segmentOriginalRightInControl + rightInOffset));
        EditorUtility.SetDirty(container);
    }

    private static int InsertKnotAtFraction(TerrainSplineStrip road, float splineFraction)
    {
        Spline spline = road.Container.Spline;
        int curveCount = spline.Closed ? spline.Count : spline.Count - 1;
        if (curveCount < 1)
        {
            return -1;
        }

        float curveParameter;
        int curveIndex = spline.SplineToCurveT(splineFraction, out curveParameter);
        return InsertKnotPreservingShape(road, Mathf.Clamp(curveIndex, 0, curveCount - 1), curveParameter);
    }

    // De Casteljau split, then the three touched knots go Broken (exact, where AutoSmooth would only approximate) so the curve shape is unchanged.
    private static int InsertKnotPreservingShape(TerrainSplineStrip road, int curveIndex, float curveParameter)
    {
        SplineContainer container = road.Container;
        Spline spline = container.Spline;
        int curveCount = spline.Closed ? spline.Count : spline.Count - 1;
        if (curveIndex < 0 || curveIndex >= curveCount)
        {
            return -1;
        }

        BezierCurve curve = spline.GetCurve(curveIndex);
        BezierKnot leftKnotBefore = spline[curveIndex];
        BezierKnot rightKnotBefore = spline[spline.NextIndex(curveIndex)];
        Vector3 leftInControl = RawTangentControlPointLocal(leftKnotBefore, true);
        Vector3 rightOutControl = RawTangentControlPointLocal(rightKnotBefore, false);

        Vector3 leftOutControl;
        Vector3 newKnotInControl;
        Vector3 newKnotPosition;
        Vector3 newKnotOutControl;
        Vector3 rightInControl;
        TerrainRoadEditing.SplitCubicBezier(
            (Vector3)curve.P0, (Vector3)curve.P1, (Vector3)curve.P2, (Vector3)curve.P3, curveParameter,
            out leftOutControl, out newKnotInControl, out newKnotPosition, out newKnotOutControl, out rightInControl);

        int insertIndex = curveIndex + 1;
        BezierKnot newKnot = new BezierKnot(
            (float3)newKnotPosition,
            (float3)(newKnotInControl - newKnotPosition),
            (float3)(newKnotOutControl - newKnotPosition),
            quaternion.identity);
        spline.Insert(insertIndex, newKnot, TangentMode.Broken);

        // Insert re-runs AutoSmooth on the neighbours, so restore their untouched sides from the control points captured before.
        int rightIndex = spline.NextIndex(insertIndex);
        spline.SetTangentMode(curveIndex, TangentMode.Broken);
        spline.SetTangentMode(rightIndex, TangentMode.Broken);
        BezierKnot leftKnot = KnotWithTangentControlPoint(spline[curveIndex], false, leftOutControl);
        spline.SetKnot(curveIndex, KnotWithTangentControlPoint(leftKnot, true, leftInControl));
        BezierKnot rightKnot = KnotWithTangentControlPoint(spline[rightIndex], true, rightInControl);
        spline.SetKnot(rightIndex, KnotWithTangentControlPoint(rightKnot, false, rightOutControl));
        EditorUtility.SetDirty(container);
        return insertIndex;
    }

    private static void ToggleKnotCornerAndSmooth(int knotIndex)
    {
        Spline spline = selectedStrip.Container.Spline;
        if (knotIndex < 0 || knotIndex >= spline.Count)
        {
            return;
        }

        Undo.IncrementCurrentGroup();
        RecordStripForUndo(selectedStrip, UndoName("Toggle Road Knot Corner"));
        TangentMode nextMode = spline.GetTangentMode(knotIndex) == TangentMode.AutoSmooth ? TangentMode.Linear : TangentMode.AutoSmooth;
        spline.SetTangentMode(knotIndex, nextMode);
        EditorUtility.SetDirty(selectedStrip.Container);
        selectedStrip.RaiseChanged();
        SceneView.RepaintAll();
    }

    private static void ExtendSelectedRoad(Vector3 groundPoint)
    {
        SplineContainer container = selectedStrip.Container;
        Spline spline = container.Spline;
        int nearestEnd = TerrainRoadEditing.NearestEndKnotIndex(knotWorldPositions, groundPoint);
        float3 localPoint = (float3)container.transform.InverseTransformPoint(groundPoint);

        RecordStripForUndo(selectedStrip, UndoName("Extend Road"));
        if (nearestEnd <= 0)
        {
            spline.Insert(0, localPoint, TangentMode.AutoSmooth);
            selectedKnotIndex = 0;
        }
        else
        {
            spline.Add(localPoint, TangentMode.AutoSmooth);
            selectedKnotIndex = spline.Count - 1;
        }

        EditorUtility.SetDirty(container);
        SelectionChanged?.Invoke();
        SceneView.RepaintAll();
    }

    private static void HandleKeyDown(Event currentEvent)
    {
        if (currentEvent.keyCode == KeyCode.Delete || currentEvent.keyCode == KeyCode.Backspace)
        {
            if (selectedStrip != null && selectedKnotIndex >= 0)
            {
                DeleteSelectedKnot();
                currentEvent.Use();
            }
        }
        else if (currentEvent.keyCode == KeyCode.Escape)
        {
            if (selectedKnotIndex >= 0)
            {
                selectedKnotIndex = -1;
                SelectionChanged?.Invoke();
                SceneView.RepaintAll();
                currentEvent.Use();
            }
            else if (selectedStrip != null)
            {
                SelectedStrip = null;
                currentEvent.Use();
            }
        }
    }

    private static void HandleRightMouseDown(Event currentEvent)
    {
        if (selectedStrip == null)
        {
            return;
        }

        Vector2 mouse = currentEvent.mousePosition;
        int knotIndex = TerrainRoadEditing.NearestPointIndex(knotScreenPositions, mouse, KnotPickPixels);
        Vector3 linePoint;
        float splineFraction;
        bool onLine = knotIndex < 0 && TryFindOnSelectedLine(mouse, out linePoint, out splineFraction);
        if (knotIndex < 0 && !onLine)
        {
            return;
        }

        TerrainSplineStrip road = selectedStrip;
        GenericMenu menu = new GenericMenu();
        if (knotIndex >= 0)
        {
            int capturedKnot = knotIndex;
            Spline spline = road.Container.Spline;
            if (TerrainRoadEditing.CanDeleteKnot(spline.Count, spline.Closed))
            {
                menu.AddItem(new GUIContent("Delete Knot"), false, () =>
                {
                    selectedKnotIndex = capturedKnot;
                    DeleteSelectedKnot();
                });
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Delete Knot"));
            }

            menu.AddItem(new GUIContent("Set Tangent/Auto Smooth"), false, () => SetKnotTangentMode(road, capturedKnot, TangentMode.AutoSmooth));
            menu.AddItem(new GUIContent("Set Tangent/Linear"), false, () => SetKnotTangentMode(road, capturedKnot, TangentMode.Linear));
            menu.AddItem(new GUIContent("Set Tangent/Mirrored"), false, () => SetKnotTangentMode(road, capturedKnot, TangentMode.Mirrored));
            menu.AddItem(new GUIContent("Set Tangent/Broken"), false, () => SetKnotTangentMode(road, capturedKnot, TangentMode.Broken));
        }
        else
        {
            TryFindOnSelectedLine(mouse, out linePoint, out splineFraction);
            float capturedFraction = splineFraction;
            menu.AddItem(new GUIContent("Insert Knot Here"), false, () =>
            {
                RecordStripForUndo(road, UndoName("Insert Road Knot"));
                int insertedKnotIndex = InsertKnotAtFraction(road, capturedFraction);
                if (insertedKnotIndex >= 0)
                {
                    selectedKnotIndex = insertedKnotIndex;
                }

                SelectionChanged?.Invoke();
                SceneView.RepaintAll();
            });
        }

        menu.ShowAsContext();
        currentEvent.Use();
    }

    private static void SetKnotTangentMode(TerrainSplineStrip road, int knotIndex, TangentMode mode)
    {
        Spline spline = road.Container.Spline;
        if (knotIndex < 0 || knotIndex >= spline.Count)
        {
            return;
        }

        RecordStripForUndo(road, UndoName("Set Road Tangent"));
        spline.SetTangentMode(knotIndex, mode);
        EditorUtility.SetDirty(road.Container);
        SceneView.RepaintAll();
    }

    private static void DrawAll()
    {
        for (int roadIndex = 0; roadIndex < cachedRoads.Length; roadIndex++)
        {
            TerrainSplineStrip road = cachedRoads[roadIndex];
            if (road == null || road == selectedStrip || road.Container == null)
            {
                continue;
            }

            SampleRoad(road, OtherRoadSampleStepMetres, scratchSamples);
            if (scratchSamples.Count < 2)
            {
                continue;
            }

            Handles.color = road == hoverOtherRoad ? OtherRoadHoverColour : OtherRoadColour;
            Handles.DrawAAPolyLine(road == hoverOtherRoad ? 4f : 2f, scratchSamples.ToArray());
        }

        if (selectedStrip == null || selectedSamples.Count < 2)
        {
            return;
        }

        BuildSelectedEdges();
        Handles.color = EdgeLineColour;
        Handles.DrawAAPolyLine(2f, leftEdge.ToArray());
        Handles.DrawAAPolyLine(2f, rightEdge.ToArray());

        Handles.color = SelectedLineColour;
        Handles.DrawAAPolyLine(4f, selectedSamples.ToArray());

        if (SelectedRail != null)
        {
            TerrainRailConstraintOverlay.DrawInSceneView(SelectedRail);
        }

        for (int knotIndex = 0; knotIndex < knotWorldPositions.Count; knotIndex++)
        {
            Vector3 position = knotWorldPositions[knotIndex];
            bool isSelectedKnot = knotIndex == selectedKnotIndex;
            bool isHoveredKnot = knotIndex == hoverKnotIndex;
            Handles.color = isSelectedKnot ? SelectionBlue : SelectedLineColour;
            float size = HandleUtility.GetHandleSize(position) * (isSelectedKnot ? 0.12f : (isHoveredKnot ? 0.1f : 0.06f));
            Handles.DotHandleCap(0, position, Quaternion.identity, size, EventType.Repaint);
        }

        DrawSelectedKnotTangentHandles();

        int middleIndex = WidthHandleSampleIndex();
        if (middleIndex < leftEdge.Count && middleIndex < rightEdge.Count)
        {
            Handles.color = WidthHandleColour;
            DrawWidthHandle(leftEdge[middleIndex]);
            DrawWidthHandle(rightEdge[middleIndex]);
            if (dragKind == DragKind.Width && middleIndex < selectedHalfWidths.Count)
            {
                Handles.Label(rightEdge[middleIndex] + Vector3.up * (HandleUtility.GetHandleSize(rightEdge[middleIndex]) * 0.3f),
                    (selectedHalfWidths[middleIndex] * 2f).ToString("F1") + " m");
            }
        }

        if (hoverLineValid && hoverKnotIndex < 0 && dragKind == DragKind.None)
        {
            Handles.color = GhostColour;
            float ghostSize = HandleUtility.GetHandleSize(hoverLineWorldPoint) * 0.08f;
            Handles.DotHandleCap(0, hoverLineWorldPoint, Quaternion.identity, ghostSize, EventType.Repaint);
            Handles.Label(hoverLineWorldPoint + Vector3.up * (ghostSize * 3f), "Click to add knot, drag to bend");
        }
    }

    private static void DrawSelectedKnotTangentHandles()
    {
        if (tangentWorldPositions.Count != 2 || selectedKnotIndex < 0 || selectedKnotIndex >= knotWorldPositions.Count)
        {
            return;
        }

        Vector3 knotPosition = knotWorldPositions[selectedKnotIndex];
        Color tangentLineColour = SelectedLineColour;
        tangentLineColour.a = 0.5f;
        Quaternion facingCamera = lastSceneView != null ? lastSceneView.rotation : Quaternion.identity;
        for (int tangentSide = 0; tangentSide < 2; tangentSide++)
        {
            Vector3 handlePosition = tangentWorldPositions[tangentSide];
            Handles.color = tangentLineColour;
            Handles.DrawAAPolyLine(2f, knotPosition, handlePosition);
            Handles.color = SelectionBlue;
            Handles.CircleHandleCap(0, handlePosition, facingCamera, HandleUtility.GetHandleSize(handlePosition) * 0.07f, EventType.Repaint);
        }
    }

    private static void DrawWidthHandle(Vector3 position)
    {
        float size = HandleUtility.GetHandleSize(position) * 0.09f;
        Handles.CubeHandleCap(0, position, Quaternion.identity, size, EventType.Repaint);
    }
}
#endif
