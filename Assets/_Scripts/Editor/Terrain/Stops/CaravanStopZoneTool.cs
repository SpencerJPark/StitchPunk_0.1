#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// The Scene-view half of the Terrain Editor's Stops tab (TravellingCaravans_System.md, owner answer 7): click beside a
// road to place a caravan stop, drag one to slide it along the road. Stops live in the world's entity scene, which is
// what makes them exist whatever tiles are loaded, so every edit saves that scene.
public static class CaravanStopZoneTool
{
    public const int MinimumBayCount = 1;
    public const int MaximumBayCount = 6;

    const string RootName = "TravellingCaravans";
    // From the road centre line to the middle of a bay: clear of the carriageway, well inside the 30 m road snap.
    const float BayOffsetFromRoadCentreMetres = 14f;
    const float BaySpacingAlongRoadMetres = 16f;
    const float SnapsToARoadWithinMetres = 40f;
    const float PicksAStopWithinMetres = 7f;
    const float RoadSampleSpacingMetres = 2f;

    static readonly Color TownColor = new Color(0.35f, 0.75f, 1f);
    static readonly Color CityColor = new Color(0.75f, 0.6f, 1f);
    static readonly Color CampColor = new Color(1f, 0.6f, 0.2f);
    static readonly Color PreviewColor = new Color(1f, 1f, 1f, 0.85f);

    struct RoadSnap
    {
        public Vector3 roadPoint;
        public Vector3 roadDirection;
        // +1 = the bays stand to the left of the road's direction, -1 = to the right.
        public float sideSign;
    }

    public static CaravanStopZoneKind kindToPlace = CaravanStopZoneKind.TownParking;
    public static int bayCountToPlace = 3;

    public static event Action Changed;

    static bool isArmed;
    static bool openedTheEntitySceneItself;
    static bool hasPreview;
    static RoadSnap previewSnap;
    static CaravanStopZoneAuthoring draggedStop;

    public static string EntityScenePath => "Assets/Scenes/SubScenes/" + SceneManager.GetActiveScene().name + "_Sub.unity";

    public static bool EntitySceneExists => AssetDatabase.LoadAssetAtPath<SceneAsset>(EntityScenePath) != null;

    public static bool IsEntitySceneOpen
    {
        get
        {
            Scene entityScene = SceneManager.GetSceneByPath(EntityScenePath);
            return entityScene.IsValid() && entityScene.isLoaded;
        }
    }

    public static void Arm()
    {
        if (isArmed) return;
        isArmed = true;
        SceneView.duringSceneGui += OnSceneGui;
        SceneView.RepaintAll();
    }

    public static void Disarm()
    {
        if (!isArmed) return;
        isArmed = false;
        hasPreview = false;
        draggedStop = null;
        SceneView.duringSceneGui -= OnSceneGui;
        if (IsEntitySceneOpen)
        {
            Scene entityScene = SceneManager.GetSceneByPath(EntityScenePath);
            if (entityScene.isDirty) EditorSceneManager.SaveScene(entityScene);
            if (openedTheEntitySceneItself) EditorSceneManager.CloseScene(entityScene, true);
        }
        openedTheEntitySceneItself = false;
        SceneView.RepaintAll();
    }

    public static void OpenEntityScene()
    {
        if (IsEntitySceneOpen || !EntitySceneExists) return;
        EditorSceneManager.OpenScene(EntityScenePath, OpenSceneMode.Additive);
        openedTheEntitySceneItself = true;
        Changed?.Invoke();
    }

    public static List<CaravanStopZoneAuthoring> StopsInTheEntityScene()
    {
        List<CaravanStopZoneAuthoring> stops = new List<CaravanStopZoneAuthoring>();
        if (!IsEntitySceneOpen) return stops;
        foreach (GameObject rootObject in SceneManager.GetSceneByPath(EntityScenePath).GetRootGameObjects())
        {
            stops.AddRange(rootObject.GetComponentsInChildren<CaravanStopZoneAuthoring>(false));
        }
        return stops;
    }

    public static CaravanStopZoneAuthoring SelectedStop()
    {
        GameObject selected = Selection.activeGameObject;
        return selected != null ? selected.GetComponentInParent<CaravanStopZoneAuthoring>() : null;
    }

    public static string KindLabel(CaravanStopZoneKind kind)
    {
        return kind == CaravanStopZoneKind.TownParking ? "Town parking"
            : kind == CaravanStopZoneKind.CityParking ? "City parking"
            : "Camp";
    }

    public static void DeleteStop(CaravanStopZoneAuthoring stop)
    {
        if (stop == null) return;
        Scene stopScene = stop.gameObject.scene;
        Undo.DestroyObjectImmediate(stop.gameObject);
        SaveAndTell(stopScene);
    }

    public static void SetKind(CaravanStopZoneAuthoring stop, CaravanStopZoneKind kind)
    {
        if (stop == null || stop.kind == kind) return;
        Undo.RecordObject(stop, "Set Stop Kind");
        stop.kind = kind;
        stop.gameObject.name = "Stop_" + kind;
        EditorUtility.SetDirty(stop);
        SaveAndTell(stop.gameObject.scene);
    }

    public static void SetStayHours(CaravanStopZoneAuthoring stop, float minimumStayHours, float maximumStayHours)
    {
        if (stop == null) return;
        Undo.RecordObject(stop, "Set Stop Stay");
        stop.minimumStayHours = minimumStayHours;
        stop.maximumStayHours = Mathf.Max(minimumStayHours, maximumStayHours);
        EditorUtility.SetDirty(stop);
        // A slider writes on every tick of a drag: the scene is saved when the tab is left, not here.
        EditorSceneManager.MarkSceneDirty(stop.gameObject.scene);
    }

    public static void SetBayCount(CaravanStopZoneAuthoring stop, int bayCount)
    {
        if (stop == null || !TrySnapToRoad(stop.transform.position, float.MaxValue, out RoadSnap snap)) return;
        Undo.RegisterFullObjectHierarchyUndo(stop.gameObject, "Set Stop Bays");
        LayOutStop(stop, snap, Mathf.Clamp(bayCount, MinimumBayCount, MaximumBayCount));
        SaveAndTell(stop.gameObject.scene);
    }

    static void OnSceneGui(SceneView sceneView)
    {
        Event currentEvent = Event.current;
        List<CaravanStopZoneAuthoring> stops = StopsInTheEntityScene();
        CaravanStopZoneAuthoring selectedStop = SelectedStop();

        if (currentEvent.type == EventType.Repaint)
        {
            foreach (CaravanStopZoneAuthoring stop in stops) DrawStop(stop, stop == selectedStop);
            if (hasPreview && draggedStop == null) DrawPreview();
        }

        if (!IsEntitySceneOpen || currentEvent.alt) return;

        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        if (currentEvent.type == EventType.Layout) HandleUtility.AddDefaultControl(controlId);

        bool hasGround = TryGroundUnderMouse(currentEvent.mousePosition, out Vector3 groundPoint);
        switch (currentEvent.type)
        {
            case EventType.MouseMove:
                hasPreview = hasGround && TrySnapToRoad(groundPoint, SnapsToARoadWithinMetres, out previewSnap)
                    && StopNear(stops, groundPoint) == null;
                TerrainSceneHud.SetCursorInfo(hasPreview ? "Click to place: " + KindLabel(kindToPlace) : StopNear(stops, groundPoint) != null ? "Drag to move this stop" : "Move beside a road");
                sceneView.Repaint();
                break;

            case EventType.MouseDown when currentEvent.button == 0 && hasGround:
            {
                CaravanStopZoneAuthoring stopUnderMouse = StopNear(stops, groundPoint);
                if (stopUnderMouse != null)
                {
                    draggedStop = stopUnderMouse;
                    Selection.activeGameObject = stopUnderMouse.gameObject;
                    Undo.RegisterFullObjectHierarchyUndo(stopUnderMouse.gameObject, "Move Stop");
                    GUIUtility.hotControl = controlId;
                    currentEvent.Use();
                    Changed?.Invoke();
                }
                else if (TrySnapToRoad(groundPoint, SnapsToARoadWithinMetres, out RoadSnap placeSnap))
                {
                    PlaceStop(placeSnap);
                    currentEvent.Use();
                }
                break;
            }

            case EventType.MouseDrag when draggedStop != null && hasGround:
                if (TrySnapToRoad(groundPoint, float.MaxValue, out RoadSnap dragSnap)) LayOutStop(draggedStop, dragSnap, BayCountOf(draggedStop));
                currentEvent.Use();
                sceneView.Repaint();
                break;

            case EventType.MouseUp when draggedStop != null:
                SaveAndTell(draggedStop.gameObject.scene);
                draggedStop = null;
                GUIUtility.hotControl = 0;
                currentEvent.Use();
                break;
        }
    }

    static void PlaceStop(RoadSnap snap)
    {
        Scene entityScene = SceneManager.GetSceneByPath(EntityScenePath);
        GameObject root = null;
        foreach (GameObject rootObject in entityScene.GetRootGameObjects())
        {
            if (rootObject.name == RootName) root = rootObject;
        }
        if (root == null)
        {
            root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, entityScene);
            Undo.RegisterCreatedObjectUndo(root, "Place Stop");
        }

        GameObject stopObject = new GameObject("Stop_" + kindToPlace);
        stopObject.transform.SetParent(root.transform, false);
        CaravanStopZoneAuthoring stop = stopObject.AddComponent<CaravanStopZoneAuthoring>();
        stop.kind = kindToPlace;
        stop.minimumStayHours = kindToPlace == CaravanStopZoneKind.Camp ? 0.5f : 1f;
        stop.maximumStayHours = kindToPlace == CaravanStopZoneKind.Camp ? 1.5f : 4f;
        LayOutStop(stop, snap, bayCountToPlace);
        Undo.RegisterCreatedObjectUndo(stopObject, "Place Stop");
        Selection.activeGameObject = stopObject;
        hasPreview = false;
        TerrainSceneHud.ShowToast(KindLabel(kindToPlace) + " placed");
        SaveAndTell(entityScene);
    }

    // Bays stand in a row beside the road, facing along it, so a wagon pulls off, stops, and pulls back on.
    static void LayOutStop(CaravanStopZoneAuthoring stop, RoadSnap snap, int bayCount)
    {
        Vector3 sideways = SidewaysOf(snap);
        Vector3 stopCentre = snap.roadPoint + sideways * BayOffsetFromRoadCentreMetres;
        stop.transform.SetPositionAndRotation(GroundPointUnder(stopCentre), Quaternion.LookRotation(snap.roadDirection, Vector3.up));

        stop.bays.RemoveAll(bay => bay == null);
        while (stop.bays.Count > bayCount)
        {
            Transform extraBay = stop.bays[stop.bays.Count - 1];
            stop.bays.RemoveAt(stop.bays.Count - 1);
            Undo.DestroyObjectImmediate(extraBay.gameObject);
        }
        while (stop.bays.Count < bayCount)
        {
            GameObject bayObject = new GameObject("Bay_" + stop.bays.Count);
            bayObject.transform.SetParent(stop.transform, false);
            Undo.RegisterCreatedObjectUndo(bayObject, "Add Bay");
            stop.bays.Add(bayObject.transform);
        }
        for (int bayIndex = 0; bayIndex < stop.bays.Count; bayIndex++)
        {
            float alongRoadMetres = (bayIndex - (stop.bays.Count - 1) * 0.5f) * BaySpacingAlongRoadMetres;
            stop.bays[bayIndex].SetPositionAndRotation(GroundPointUnder(stopCentre + snap.roadDirection * alongRoadMetres), stop.transform.rotation);
        }
        EditorUtility.SetDirty(stop);
    }

    static int BayCountOf(CaravanStopZoneAuthoring stop)
    {
        return Mathf.Clamp(stop.bays.Count, MinimumBayCount, MaximumBayCount);
    }

    static Vector3 SidewaysOf(RoadSnap snap)
    {
        return new Vector3(-snap.roadDirection.z, 0f, snap.roadDirection.x) * snap.sideSign;
    }

    static CaravanStopZoneAuthoring StopNear(List<CaravanStopZoneAuthoring> stops, Vector3 groundPoint)
    {
        CaravanStopZoneAuthoring nearestStop = null;
        float nearestMetres = PicksAStopWithinMetres;
        foreach (CaravanStopZoneAuthoring stop in stops)
        {
            foreach (Transform bay in stop.bays)
            {
                if (bay == null) continue;
                Vector3 offset = bay.position - groundPoint;
                offset.y = 0f;
                if (offset.magnitude >= nearestMetres) continue;
                nearestMetres = offset.magnitude;
                nearestStop = stop;
            }
        }
        return nearestStop;
    }

    // The nearest point on any road, and which side of it the given point is on.
    static bool TrySnapToRoad(Vector3 worldPoint, float withinMetres, out RoadSnap snap)
    {
        snap = default;
        float nearestMetres = withinMetres;
        bool found = false;
        foreach (TerrainRoad road in UnityEngine.Object.FindObjectsByType<TerrainRoad>(FindObjectsInactive.Exclude))
        {
            if (road.Container == null || road.Container.Splines.Count == 0) continue;
            int sampleCount = Mathf.Max(2, Mathf.CeilToInt(road.Container.CalculateLength() / RoadSampleSpacingMetres));
            for (int sampleIndex = 0; sampleIndex <= sampleCount; sampleIndex++)
            {
                float fraction = sampleIndex / (float)sampleCount;
                // SplineContainer.EvaluatePosition is already world space (Terrain.md).
                Vector3 roadPoint = (Vector3)road.Container.EvaluatePosition(0, fraction);
                Vector3 offset = worldPoint - roadPoint;
                offset.y = 0f;
                if (offset.magnitude >= nearestMetres) continue;

                Vector3 roadTangent = (Vector3)road.Container.EvaluateTangent(0, fraction);
                roadTangent.y = 0f;
                if (roadTangent.sqrMagnitude < 0.0001f) continue;
                Vector3 roadDirection = roadTangent.normalized;
                Vector3 leftOfRoad = new Vector3(-roadDirection.z, 0f, roadDirection.x);
                nearestMetres = offset.magnitude;
                snap = new RoadSnap { roadPoint = roadPoint, roadDirection = roadDirection, sideSign = Vector3.Dot(offset, leftOfRoad) >= 0f ? 1f : -1f };
                found = true;
            }
        }
        return found;
    }

    static bool TryGroundUnderMouse(Vector2 mousePosition, out Vector3 groundPoint)
    {
        Ray mouseRay = HandleUtility.GUIPointToWorldRay(mousePosition);
        if (TerrainBrushOverlay.TryRaycastGround(mouseRay, out groundPoint)) return true;
        Plane seaLevel = new Plane(Vector3.up, Vector3.zero);
        if (seaLevel.Raycast(mouseRay, out float hitDistance))
        {
            groundPoint = mouseRay.GetPoint(hitDistance);
            return true;
        }
        groundPoint = Vector3.zero;
        return false;
    }

    static Vector3 GroundPointUnder(Vector3 worldPoint)
    {
        Ray downRay = new Ray(new Vector3(worldPoint.x, worldPoint.y + 300f, worldPoint.z), Vector3.down);
        return TerrainBrushOverlay.TryRaycastGround(downRay, out Vector3 groundPoint) ? groundPoint : worldPoint;
    }

    static void SaveAndTell(Scene editedScene)
    {
        if (editedScene.IsValid())
        {
            EditorSceneManager.MarkSceneDirty(editedScene);
            EditorSceneManager.SaveScene(editedScene);
        }
        Changed?.Invoke();
        SceneView.RepaintAll();
    }

    static Color ColorOf(CaravanStopZoneKind kind)
    {
        return kind == CaravanStopZoneKind.TownParking ? TownColor : kind == CaravanStopZoneKind.CityParking ? CityColor : CampColor;
    }

    static void DrawStop(CaravanStopZoneAuthoring stop, bool isSelected)
    {
        Handles.color = ColorOf(stop.kind);
        foreach (Transform bay in stop.bays)
        {
            if (bay != null) DrawBayOutline(bay.position, bay.rotation, isSelected ? 5f : 2.5f);
        }
        GUIStyle labelStyle = new GUIStyle(EditorStyles.boldLabel);
        labelStyle.normal.textColor = Handles.color;
        Handles.Label(stop.transform.position + Vector3.up * 4f, KindLabel(stop.kind), labelStyle);
    }

    static void DrawPreview()
    {
        Handles.color = PreviewColor;
        Vector3 stopCentre = previewSnap.roadPoint + SidewaysOf(previewSnap) * BayOffsetFromRoadCentreMetres;
        Quaternion bayRotation = Quaternion.LookRotation(previewSnap.roadDirection, Vector3.up);
        for (int bayIndex = 0; bayIndex < bayCountToPlace; bayIndex++)
        {
            float alongRoadMetres = (bayIndex - (bayCountToPlace - 1) * 0.5f) * BaySpacingAlongRoadMetres;
            DrawBayOutline(GroundPointUnder(stopCentre + previewSnap.roadDirection * alongRoadMetres), bayRotation, 2.5f);
        }
    }

    // A caravan's footprint with a tick out of the front, the same shape as the authoring gizmo.
    static void DrawBayOutline(Vector3 bayPosition, Quaternion bayRotation, float lineWidth)
    {
        Matrix4x4 bayMatrix = Matrix4x4.TRS(bayPosition + Vector3.up * 0.3f, bayRotation, Vector3.one);
        Vector3 backLeft = bayMatrix.MultiplyPoint3x4(new Vector3(-1.5f, 0f, -3f));
        Vector3 backRight = bayMatrix.MultiplyPoint3x4(new Vector3(1.5f, 0f, -3f));
        Vector3 frontRight = bayMatrix.MultiplyPoint3x4(new Vector3(1.5f, 0f, 5f));
        Vector3 frontLeft = bayMatrix.MultiplyPoint3x4(new Vector3(-1.5f, 0f, 5f));
        Handles.DrawAAPolyLine(lineWidth, backLeft, backRight, frontRight, frontLeft, backLeft);
        Handles.DrawAAPolyLine(lineWidth, bayMatrix.MultiplyPoint3x4(new Vector3(0f, 0f, 5f)), bayMatrix.MultiplyPoint3x4(new Vector3(0f, 0f, 8f)));
    }
}
#endif
