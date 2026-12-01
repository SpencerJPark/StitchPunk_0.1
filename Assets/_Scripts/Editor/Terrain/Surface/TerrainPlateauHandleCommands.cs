#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// What the plateau handles (MC-D11) and the Plateaus panel's "Selected" section do to the scene. Every call is one Undo step,
// locks the plateau's generated marker and rebuilds its tiles; the Scene-view code only decides which call a gesture means.
public static class TerrainPlateauHandleCommands
{
    public const int FewestControlPoints = 3;
    public const float NarrowestRampMetres = 1.5f;
    public const float WidestRampMetres = 14f;
    public const float ShortestRampRunMetres = 2f;
    public const float LongestRampRunMetres = 80f;

    public static bool MoveControlPoint(TerrainPlateau plateau, int pointIndex, Vector2 newPointWorld)
    {
        if (plateau == null || pointIndex < 0 || pointIndex >= plateau.controlPointsLocal.Count) return false;
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        outline[pointIndex] = new float2(newPointWorld.x, newPointWorld.y);
        ReshapeOutline(plateau, outline, "Move plateau point");
        return true;
    }

    // The new point goes between edgeIndex and the point after it.
    public static bool InsertControlPoint(TerrainPlateau plateau, int edgeIndex, Vector2 newPointWorld)
    {
        if (plateau == null || edgeIndex < 0 || edgeIndex >= plateau.controlPointsLocal.Count) return false;
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        outline.Insert(edgeIndex + 1, new float2(newPointWorld.x, newPointWorld.y));
        ReshapeOutline(plateau, outline, "Add plateau point");
        return true;
    }

    public static bool RemoveControlPoint(TerrainPlateau plateau, int pointIndex)
    {
        if (plateau == null || pointIndex < 0 || pointIndex >= plateau.controlPointsLocal.Count) return false;
        if (plateau.controlPointsLocal.Count <= FewestControlPoints) return false;
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        outline.RemoveAt(pointIndex);
        ReshapeOutline(plateau, outline, "Remove plateau point");
        return true;
    }

    // Free height, no snapping (owner). A plateau never crosses the ground: the value is held on its own side of it.
    public static float HeightKeptOnItsSideOfTheGround(TerrainPlateau plateau, float wantedHeightMetres)
    {
        float smallest = TerrainPlateauBrushCommands.SmallestHeightMetres;
        return plateau.heightMetres < 0f ? Mathf.Min(wantedHeightMetres, -smallest) : Mathf.Max(wantedHeightMetres, smallest);
    }

    public static void SetHeight(TerrainPlateau plateau, float wantedHeightMetres)
    {
        if (plateau == null) return;
        float newHeightMetres = HeightKeptOnItsSideOfTheGround(plateau, wantedHeightMetres);
        if (Mathf.Approximately(newHeightMetres, plateau.heightMetres)) return;
        BeginEdit(plateau, "Change plateau height");
        plateau.heightMetres = newHeightMetres;
        EndEdit(plateau);
    }

    public static void SetTopPaint(TerrainPlateau plateau, bool paintsTop, TerrainSplatLayer topLayer)
    {
        if (plateau == null || (plateau.paintsTop == paintsTop && plateau.topLayer == topLayer)) return;
        BeginEdit(plateau, "Change plateau top paint");
        plateau.paintsTop = paintsTop;
        plateau.topLayer = topLayer;
        EndEdit(plateau);
    }

    // A footpath along the wall, starting on the control edge nearest the Scene view camera.
    public static TerrainRamp AddRamp(TerrainPlateau plateau, Vector3 cameraPositionWorld)
    {
        if (plateau == null || plateau.controlPointsLocal.Count < FewestControlPoints) return null;
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        int edgeIndex;
        float along01;
        NearestPlaceOnOutline(outline, new float2(cameraPositionWorld.x, cameraPositionWorld.z), out edgeIndex, out along01);

        BeginEdit(plateau, "Add ramp");
        GameObject rampObject = new GameObject("Ramp");
        rampObject.transform.SetParent(plateau.transform, false);
        TerrainRamp ramp = rampObject.AddComponent<TerrainRamp>();
        ramp.kind = TerrainRampKind.AlongWall;
        ramp.controlEdgeIndex = edgeIndex;
        ramp.alongEdge01 = 0.5f;
        ramp.widthMetres = TerrainWorldLandformPlanner.AlongWallRampWidthMetres;
        ramp.runMetres = Mathf.Clamp(Mathf.Abs(plateau.heightMetres) * TerrainWorldLandformPlanner.RampRunPerMetreOfRise, ShortestRampRunMetres, LongestRampRunMetres);
        Undo.RegisterCreatedObjectUndo(rampObject, "Add ramp");
        EndEdit(plateau);
        return ramp;
    }

    public static void DeleteRamp(TerrainRamp ramp)
    {
        if (ramp == null) return;
        TerrainPlateau plateau = ramp.OwningPlateau;
        if (plateau == null)
        {
            Undo.DestroyObjectImmediate(ramp.gameObject);
            return;
        }
        BeginEdit(plateau, "Delete ramp");
        Undo.DestroyObjectImmediate(ramp.gameObject);
        EndEdit(plateau);
    }

    // Slides the ramp to the place on the plateau's control outline nearest pointWorld.
    public static void SlideRampTo(TerrainRamp ramp, Vector2 pointWorld)
    {
        TerrainPlateau plateau = ramp != null ? ramp.OwningPlateau : null;
        if (plateau == null) return;
        int edgeIndex;
        float along01;
        NearestPlaceOnOutline(plateau.ControlPointsWorldInAuthoredOrder(), new float2(pointWorld.x, pointWorld.y), out edgeIndex, out along01);
        if (ramp.controlEdgeIndex == edgeIndex && Mathf.Approximately(ramp.alongEdge01, along01)) return;
        BeginEdit(plateau, "Slide ramp");
        Undo.RecordObject(ramp, "Slide ramp");
        ramp.controlEdgeIndex = edgeIndex;
        ramp.alongEdge01 = along01;
        EditorUtility.SetDirty(ramp);
        EndEdit(plateau);
    }

    public static void SetRampSize(TerrainRamp ramp, float widthMetres, float runMetres)
    {
        TerrainPlateau plateau = ramp != null ? ramp.OwningPlateau : null;
        if (plateau == null) return;
        float clampedWidth = Mathf.Clamp(widthMetres, NarrowestRampMetres, WidestRampMetres);
        float clampedRun = Mathf.Clamp(runMetres, ShortestRampRunMetres, LongestRampRunMetres);
        if (Mathf.Approximately(ramp.widthMetres, clampedWidth) && Mathf.Approximately(ramp.runMetres, clampedRun)) return;
        BeginEdit(plateau, "Resize ramp");
        Undo.RecordObject(ramp, "Resize ramp");
        ramp.widthMetres = clampedWidth;
        ramp.runMetres = clampedRun;
        EditorUtility.SetDirty(ramp);
        EndEdit(plateau);
    }

    public static void SetRampKind(TerrainRamp ramp, TerrainRampKind kind, bool runsClockwise)
    {
        TerrainPlateau plateau = ramp != null ? ramp.OwningPlateau : null;
        if (plateau == null || (ramp.kind == kind && ramp.runsClockwise == runsClockwise)) return;
        BeginEdit(plateau, "Change ramp kind");
        Undo.RecordObject(ramp, "Change ramp kind");
        ramp.kind = kind;
        ramp.runsClockwise = runsClockwise;
        EditorUtility.SetDirty(ramp);
        EndEdit(plateau);
    }

    public static void NearestPlaceOnOutline(List<float2> outline, float2 point, out int edgeIndex, out float along01)
    {
        edgeIndex = 0;
        along01 = 0.5f;
        float nearestSquared = float.MaxValue;
        for (int candidateIndex = 0; candidateIndex < outline.Count; candidateIndex++)
        {
            float2 edgeStart = outline[candidateIndex];
            float2 edge = outline[(candidateIndex + 1) % outline.Count] - edgeStart;
            float along = math.saturate(math.dot(point - edgeStart, edge) / math.max(math.lengthsq(edge), 1e-6f));
            float distanceSquared = math.distancesq(point, edgeStart + edge * along);
            if (distanceSquared >= nearestSquared) continue;
            nearestSquared = distanceSquared;
            edgeIndex = candidateIndex;
            along01 = along;
        }
    }

    private static void ReshapeOutline(TerrainPlateau plateau, List<float2> outlineWorld, string undoName)
    {
        BeginEdit(plateau, undoName);
        // Ramps keep their place on the ground: point indices shift when a point is added or removed.
        List<TerrainRamp> ramps = new List<TerrainRamp>();
        List<float2> rampEdgePoints = new List<float2>();
        TerrainPlateauBrushCommands.CollectRamps(plateau, ramps, rampEdgePoints);
        TerrainPlateauBrushCommands.SetOutline(plateau, outlineWorld);
        TerrainPlateauBrushCommands.ReanchorRamps(ramps, rampEdgePoints, new List<TerrainPlateau> { plateau });
        EndEdit(plateau);
    }

    private static void BeginEdit(TerrainPlateau plateau, string undoName)
    {
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(undoName);
        Undo.RecordObject(plateau, undoName);
        // A generator must not undo a hand edit on its next run.
        TerrainGeneratedMarker marker = plateau.GetComponent<TerrainGeneratedMarker>();
        if (marker != null && !marker.locked)
        {
            Undo.RecordObject(marker, undoName);
            marker.locked = true;
            EditorUtility.SetDirty(marker);
        }
    }

    private static void EndEdit(TerrainPlateau plateau)
    {
        EditorUtility.SetDirty(plateau);
        TerrainPlateauBrushCommands.RaiseChanged(new List<TerrainPlateau> { plateau });
        Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
    }
}
#endif
