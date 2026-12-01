#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

// Scene-view handles on the selected plateau (MC-D11): outline points, a height arrow and three ramp handles. The plateau brush
// asks this class first on every pointer event; a drag that starts on a handle moves the handle, any other drag paints.
// A drag only previews (the outline as a line, the height as a number): the mesh rebuilds once, on mouse up.
public static class TerrainPlateauHandles
{
    private enum HandleKind
    {
        None,
        OutlinePoint,
        EdgeMidpoint,
        Height,
        RampSlide,
        RampWidth,
        RampRun,
    }

    private const float PickRadiusPixels = 11f;
    private const float DotSizeOfHandleSize = 0.07f;
    private const float ArrowSizeOfHandleSize = 0.9f;
    private const float HandleLiftMetres = 0.15f;
    // A river channel's outline has hundreds of points: it is reshaped with the brush, not point by point.
    private const int MostControlPointsWithPointHandles = 64;

    private static readonly Color RestColor = new Color(1f, 1f, 1f, 0.95f);
    private static readonly Color GhostColor = new Color(1f, 1f, 1f, 0.4f);
    private static readonly Color ActiveColor = new Color(0.30f, 0.62f, 0.95f, 1f);
    private static readonly Color RampColor = new Color(0.98f, 0.78f, 0.35f, 1f);
    private static readonly Color OutlineColor = new Color(1f, 1f, 1f, 0.55f);

    private static HandleKind hoveredKind;
    private static int hoveredIndex;
    private static HandleKind draggedKind;
    private static int draggedIndex;
    private static TerrainPlateau draggedPlateau;
    private static TerrainRamp draggedRamp;
    private static Vector2 dragPointWorld;
    private static Vector2 dragStartMouse;
    private static float dragStartHeightMetres;
    private static float dragHeightMetres;
    private static float dragWidthMetres;
    private static float dragRunMetres;

    public static bool IsHoveringOrDragging { get { return hoveredKind != HandleKind.None || draggedKind != HandleKind.None; } }

    public static void Reset()
    {
        hoveredKind = HandleKind.None;
        draggedKind = HandleKind.None;
        draggedPlateau = null;
        draggedRamp = null;
    }

    // Del over an outline point removes that point instead of the whole plateau.
    public static bool TryRemoveHoveredPoint(TerrainPlateau plateau)
    {
        if (plateau == null || hoveredKind != HandleKind.OutlinePoint) return false;
        bool removed = TerrainPlateauHandleCommands.RemoveControlPoint(plateau, hoveredIndex);
        hoveredKind = HandleKind.None;
        return removed;
    }

    // True when the event belonged to a handle, so the brush must not paint with it.
    public static bool HandlePointerEvent(Event currentEvent, int controlId, TerrainPlateau plateau, TerrainRamp ramp)
    {
        if (draggedKind != HandleKind.None && (draggedPlateau == null || draggedPlateau != plateau)) Reset();
        if (plateau == null)
        {
            hoveredKind = HandleKind.None;
            return false;
        }

        if (draggedKind == HandleKind.None)
        {
            UpdateHover(currentEvent.mousePosition, plateau, ramp);
            bool startsDrag = currentEvent.type == EventType.MouseDown && currentEvent.button == 0 && !currentEvent.control && !currentEvent.command
                && hoveredKind != HandleKind.None;
            if (!startsDrag) return false;
            BeginDrag(currentEvent.mousePosition, plateau, ramp);
            GUIUtility.hotControl = controlId;
            currentEvent.Use();
            return true;
        }

        if (currentEvent.type == EventType.MouseDrag)
        {
            UpdateDrag(currentEvent.mousePosition, plateau);
            currentEvent.Use();
        }
        else if (currentEvent.type == EventType.MouseUp)
        {
            if (GUIUtility.hotControl == controlId) GUIUtility.hotControl = 0;
            CommitDrag();
            currentEvent.Use();
        }
        return true;
    }

    private static void BeginDrag(Vector2 mousePosition, TerrainPlateau plateau, TerrainRamp ramp)
    {
        draggedKind = hoveredKind;
        draggedIndex = hoveredIndex;
        draggedPlateau = plateau;
        draggedRamp = ramp;
        dragStartMouse = mousePosition;
        dragStartHeightMetres = plateau.heightMetres;
        dragHeightMetres = plateau.heightMetres;
        dragWidthMetres = ramp != null ? ramp.widthMetres : 0f;
        dragRunMetres = ramp != null ? ramp.runMetres : 0f;
        Vector2 pointOnPlane;
        dragPointWorld = TryMouseOnOutlinePlane(mousePosition, plateau, out pointOnPlane) ? pointOnPlane : Vector2.zero;
    }

    private static void UpdateDrag(Vector2 mousePosition, TerrainPlateau plateau)
    {
        if (draggedKind == HandleKind.Height)
        {
            // Metres per pixel along the screen direction a vertical metre takes at the arrow.
            Vector3 arrowBase = HeightHandlePosition(plateau, plateau.heightMetres);
            Vector2 screenBase = HandleUtility.WorldToGUIPoint(arrowBase);
            Vector2 screenOneMetreUp = HandleUtility.WorldToGUIPoint(arrowBase + Vector3.up);
            Vector2 screenAxis = screenOneMetreUp - screenBase;
            float pixelsPerMetreSquared = Mathf.Max(screenAxis.sqrMagnitude, 1e-4f);
            float draggedMetres = Vector2.Dot(mousePosition - dragStartMouse, screenAxis) / pixelsPerMetreSquared;
            dragHeightMetres = TerrainPlateauHandleCommands.HeightKeptOnItsSideOfTheGround(plateau, dragStartHeightMetres + draggedMetres);
            return;
        }

        Vector2 pointOnPlane;
        if (!TryMouseOnOutlinePlane(mousePosition, plateau, out pointOnPlane)) return;
        dragPointWorld = pointOnPlane;
        if (draggedRamp == null) return;

        TerrainSurfaceRampInput rampInput = draggedRamp.ToSurfaceInput(0);
        Vector2 foot = new Vector2(rampInput.edgePointWorld.x, rampInput.edgePointWorld.y);
        Vector2 outward = new Vector2(rampInput.outwardDirection.x, rampInput.outwardDirection.y);
        Vector2 alongEdge = new Vector2(-outward.y, outward.x);
        bool alongWall = draggedRamp.kind == TerrainRampKind.AlongWall;
        if (draggedKind == HandleKind.RampWidth)
        {
            float measured = alongWall ? Vector2.Dot(pointOnPlane - foot, outward) : Mathf.Abs(Vector2.Dot(pointOnPlane - foot, alongEdge)) * 2f;
            dragWidthMetres = Mathf.Clamp(measured, TerrainPlateauHandleCommands.NarrowestRampMetres, TerrainPlateauHandleCommands.WidestRampMetres);
        }
        else if (draggedKind == HandleKind.RampRun)
        {
            float measured = alongWall
                ? MetresRoundOutlineFromRampFoot(plateau, draggedRamp, pointOnPlane)
                : Mathf.Abs(Vector2.Dot(pointOnPlane - foot, outward));
            dragRunMetres = Mathf.Clamp(measured, TerrainPlateauHandleCommands.ShortestRampRunMetres, TerrainPlateauHandleCommands.LongestRampRunMetres);
        }
    }

    private static void CommitDrag()
    {
        HandleKind kind = draggedKind;
        TerrainPlateau plateau = draggedPlateau;
        TerrainRamp ramp = draggedRamp;
        int index = draggedIndex;
        Reset();
        if (plateau == null) return;

        if (kind == HandleKind.OutlinePoint) TerrainPlateauHandleCommands.MoveControlPoint(plateau, index, dragPointWorld);
        else if (kind == HandleKind.EdgeMidpoint) TerrainPlateauHandleCommands.InsertControlPoint(plateau, index, dragPointWorld);
        else if (kind == HandleKind.Height) TerrainPlateauHandleCommands.SetHeight(plateau, dragHeightMetres);
        else if (ramp == null) return;
        else if (kind == HandleKind.RampSlide) TerrainPlateauHandleCommands.SlideRampTo(ramp, dragPointWorld);
        else TerrainPlateauHandleCommands.SetRampSize(ramp, dragWidthMetres, dragRunMetres);
    }

    private static void UpdateHover(Vector2 mousePosition, TerrainPlateau plateau, TerrainRamp ramp)
    {
        hoveredKind = HandleKind.None;
        hoveredIndex = -1;
        float nearestPixels = PickRadiusPixels;

        ConsiderHover(mousePosition, HeightHandlePosition(plateau, plateau.heightMetres), HandleKind.Height, 0, ref nearestPixels);
        if (ramp != null)
        {
            Vector3 slidePosition;
            Vector3 widthPosition;
            Vector3 runPosition;
            RampHandlePositions(plateau, ramp, ramp.widthMetres, ramp.runMetres, out slidePosition, out widthPosition, out runPosition);
            ConsiderHover(mousePosition, slidePosition, HandleKind.RampSlide, 0, ref nearestPixels);
            ConsiderHover(mousePosition, widthPosition, HandleKind.RampWidth, 0, ref nearestPixels);
            ConsiderHover(mousePosition, runPosition, HandleKind.RampRun, 0, ref nearestPixels);
        }

        if (plateau.controlPointsLocal.Count > MostControlPointsWithPointHandles) return;
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        float outlineHeight = OutlineHeight(plateau);
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            ConsiderHover(mousePosition, new Vector3(outline[pointIndex].x, outlineHeight, outline[pointIndex].y), HandleKind.OutlinePoint, pointIndex, ref nearestPixels);
        // A point beats the midpoint beside it: midpoints only win when no point is in reach.
        if (hoveredKind != HandleKind.None) return;
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            float2 midpoint = (outline[pointIndex] + outline[(pointIndex + 1) % outline.Count]) * 0.5f;
            ConsiderHover(mousePosition, new Vector3(midpoint.x, outlineHeight, midpoint.y), HandleKind.EdgeMidpoint, pointIndex, ref nearestPixels);
        }
    }

    private static void ConsiderHover(Vector2 mousePosition, Vector3 handleWorld, HandleKind kind, int index, ref float nearestPixels)
    {
        float pixels = Vector2.Distance(HandleUtility.WorldToGUIPoint(handleWorld), mousePosition);
        if (pixels >= nearestPixels) return;
        nearestPixels = pixels;
        hoveredKind = kind;
        hoveredIndex = index;
    }

    public static void Draw(TerrainPlateau plateau, TerrainRamp ramp)
    {
        if (plateau == null) return;
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        if (outline.Count < TerrainPlateauHandleCommands.FewestControlPoints) return;
        float outlineHeight = OutlineHeight(plateau);
        bool draggingThisPlateau = draggedKind != HandleKind.None && draggedPlateau == plateau;

        if (draggingThisPlateau && draggedKind == HandleKind.OutlinePoint) outline[draggedIndex] = new float2(dragPointWorld.x, dragPointWorld.y);
        if (draggingThisPlateau && draggedKind == HandleKind.EdgeMidpoint) outline.Insert(draggedIndex + 1, new float2(dragPointWorld.x, dragPointWorld.y));

        Vector3[] outlineLine = new Vector3[outline.Count + 1];
        for (int pointIndex = 0; pointIndex <= outline.Count; pointIndex++)
        {
            float2 point = outline[pointIndex % outline.Count];
            outlineLine[pointIndex] = new Vector3(point.x, outlineHeight, point.y);
        }
        bool reshaping = draggingThisPlateau && (draggedKind == HandleKind.OutlinePoint || draggedKind == HandleKind.EdgeMidpoint);
        Handles.color = reshaping ? ActiveColor : OutlineColor;
        Handles.DrawAAPolyLine(reshaping ? 3f : 2f, outlineLine);

        if (outline.Count <= MostControlPointsWithPointHandles && !reshaping)
        {
            for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            {
                bool isHovered = hoveredKind == HandleKind.OutlinePoint && hoveredIndex == pointIndex;
                DrawDot(outlineLine[pointIndex], isHovered ? ActiveColor : RestColor, isHovered ? 1.35f : 1f);
            }
            if (hoveredKind == HandleKind.EdgeMidpoint && hoveredIndex < outline.Count)
                DrawDot((outlineLine[hoveredIndex] + outlineLine[hoveredIndex + 1]) * 0.5f, GhostColor, 1f);
        }
        else if (reshaping)
        {
            DrawDot(new Vector3(dragPointWorld.x, outlineHeight, dragPointWorld.y), ActiveColor, 1.35f);
        }

        bool draggingHeight = draggingThisPlateau && draggedKind == HandleKind.Height;
        float shownHeightMetres = draggingHeight ? dragHeightMetres : plateau.heightMetres;
        Vector3 arrowBase = HeightHandlePosition(plateau, shownHeightMetres);
        Handles.color = draggingHeight || hoveredKind == HandleKind.Height ? ActiveColor : RestColor;
        float arrowSize = HandleUtility.GetHandleSize(arrowBase) * ArrowSizeOfHandleSize;
        // A pit's arrow points down: that is the way "more" goes.
        Quaternion arrowRotation = Quaternion.LookRotation(plateau.heightMetres < 0f ? Vector3.down : Vector3.up);
        Handles.ArrowHandleCap(0, arrowBase, arrowRotation, arrowSize, EventType.Repaint);
        DrawDot(arrowBase, Handles.color, 1.2f);
        if (draggingHeight || hoveredKind == HandleKind.Height)
        {
            string heightText = shownHeightMetres < 0f ? (-shownHeightMetres).ToString("0.0") + " m deep" : shownHeightMetres.ToString("0.0") + " m high";
            Handles.Label(arrowBase + Vector3.up * (arrowSize * 0.5f), "  " + heightText, EditorStyles.whiteBoldLabel);
        }

        if (ramp == null) return;
        bool draggingRamp = draggingThisPlateau && draggedRamp == ramp;
        float shownWidth = draggingRamp ? dragWidthMetres : ramp.widthMetres;
        float shownRun = draggingRamp ? dragRunMetres : ramp.runMetres;
        Vector3 slidePosition;
        Vector3 widthPosition;
        Vector3 runPosition;
        RampHandlePositions(plateau, ramp, shownWidth, shownRun, out slidePosition, out widthPosition, out runPosition);
        if (draggingRamp && draggedKind == HandleKind.RampSlide) slidePosition = new Vector3(dragPointWorld.x, outlineHeight, dragPointWorld.y);

        Handles.color = RampColor;
        Handles.DrawAAPolyLine(2f, slidePosition, widthPosition);
        Handles.DrawAAPolyLine(2f, slidePosition, runPosition);
        DrawRampDot(slidePosition, HandleKind.RampSlide, draggingRamp, 1.3f);
        DrawRampDot(widthPosition, HandleKind.RampWidth, draggingRamp, 1f);
        DrawRampDot(runPosition, HandleKind.RampRun, draggingRamp, 1f);
        if (draggingRamp && draggedKind == HandleKind.RampWidth) Handles.Label(widthPosition, "  " + shownWidth.ToString("0.0") + " m wide", EditorStyles.whiteBoldLabel);
        if (draggingRamp && draggedKind == HandleKind.RampRun) Handles.Label(runPosition, "  " + shownRun.ToString("0.0") + " m run", EditorStyles.whiteBoldLabel);
    }

    private static void DrawRampDot(Vector3 position, HandleKind kind, bool draggingRamp, float scale)
    {
        bool isActive = hoveredKind == kind || (draggingRamp && draggedKind == kind);
        DrawDot(position, isActive ? ActiveColor : RampColor, isActive ? scale * 1.35f : scale);
    }

    private static void DrawDot(Vector3 position, Color color, float scale)
    {
        Camera camera = Camera.current;
        Vector3 facing = camera != null ? -camera.transform.forward : Vector3.up;
        Handles.color = color;
        Handles.DrawSolidDisc(position, facing, HandleUtility.GetHandleSize(position) * DotSizeOfHandleSize * scale);
    }

    private static void RampHandlePositions(TerrainPlateau plateau, TerrainRamp ramp, float widthMetres, float runMetres,
        out Vector3 slidePosition, out Vector3 widthPosition, out Vector3 runPosition)
    {
        float handleHeight = OutlineHeight(plateau);
        TerrainSurfaceRampInput rampInput = ramp.ToSurfaceInput(0);
        Vector2 foot = new Vector2(rampInput.edgePointWorld.x, rampInput.edgePointWorld.y);
        Vector2 outward = new Vector2(rampInput.outwardDirection.x, rampInput.outwardDirection.y);
        Vector2 widthPoint;
        Vector2 runPoint;
        if (ramp.kind == TerrainRampKind.AlongWall)
        {
            widthPoint = foot + outward * widthMetres;
            runPoint = PointRoundOutlineFromRampFoot(plateau, ramp, runMetres) + outward * (widthMetres * 0.5f);
        }
        else
        {
            widthPoint = foot + new Vector2(-outward.y, outward.x) * (widthMetres * 0.5f);
            runPoint = foot + outward * (ramp.protrudes ? runMetres : -runMetres);
        }
        slidePosition = new Vector3(foot.x, handleHeight, foot.y);
        widthPosition = new Vector3(widthPoint.x, handleHeight, widthPoint.y);
        runPosition = new Vector3(runPoint.x, handleHeight, runPoint.y);
    }

    // +1 when an along-wall ramp climbs toward higher control point indices.
    private static int RampIndexStep(List<float2> outline, TerrainRamp ramp)
    {
        bool counterClockwise = TerrainOutlineDetail.SignedArea(outline) >= 0f;
        return ramp.runsClockwise == counterClockwise ? -1 : 1;
    }

    private static Vector2 PointRoundOutlineFromRampFoot(TerrainPlateau plateau, TerrainRamp ramp, float metres)
    {
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        int pointCount = outline.Count;
        int indexStep = RampIndexStep(outline, ramp);
        int edgeIndex = ((ramp.controlEdgeIndex % pointCount) + pointCount) % pointCount;
        float2 position = math.lerp(outline[edgeIndex], outline[(edgeIndex + 1) % pointCount], ramp.alongEdge01);
        int targetIndex = indexStep > 0 ? (edgeIndex + 1) % pointCount : edgeIndex;
        float remaining = metres;
        for (int guard = 0; guard < pointCount * 2; guard++)
        {
            float segmentLength = math.distance(position, outline[targetIndex]);
            if (segmentLength >= remaining && segmentLength > 1e-5f)
            {
                position = math.lerp(position, outline[targetIndex], remaining / segmentLength);
                break;
            }
            remaining -= segmentLength;
            position = outline[targetIndex];
            targetIndex = ((targetIndex + indexStep) % pointCount + pointCount) % pointCount;
        }
        return new Vector2(position.x, position.y);
    }

    private static float MetresRoundOutlineFromRampFoot(TerrainPlateau plateau, TerrainRamp ramp, Vector2 pointWorld)
    {
        List<float2> outline = plateau.ControlPointsWorldInAuthoredOrder();
        int pointCount = outline.Count;
        int goalEdgeIndex;
        float goalAlong01;
        TerrainPlateauHandleCommands.NearestPlaceOnOutline(outline, new float2(pointWorld.x, pointWorld.y), out goalEdgeIndex, out goalAlong01);
        float2 goal = math.lerp(outline[goalEdgeIndex], outline[(goalEdgeIndex + 1) % pointCount], goalAlong01);

        int indexStep = RampIndexStep(outline, ramp);
        int edgeIndex = ((ramp.controlEdgeIndex % pointCount) + pointCount) % pointCount;
        float2 position = math.lerp(outline[edgeIndex], outline[(edgeIndex + 1) % pointCount], ramp.alongEdge01);
        if (edgeIndex == goalEdgeIndex)
        {
            bool goalIsAhead = indexStep > 0 ? goalAlong01 >= ramp.alongEdge01 : goalAlong01 <= ramp.alongEdge01;
            if (goalIsAhead) return math.distance(position, goal);
        }
        int targetIndex = indexStep > 0 ? (edgeIndex + 1) % pointCount : edgeIndex;
        float travelled = 0f;
        int currentEdgeIndex = edgeIndex;
        for (int guard = 0; guard < pointCount; guard++)
        {
            travelled += math.distance(position, outline[targetIndex]);
            position = outline[targetIndex];
            currentEdgeIndex = indexStep > 0 ? targetIndex : ((targetIndex - 1) % pointCount + pointCount) % pointCount;
            if (currentEdgeIndex == goalEdgeIndex) return travelled + math.distance(position, goal);
            targetIndex = ((targetIndex + indexStep) % pointCount + pointCount) % pointCount;
        }
        return travelled;
    }

    private static bool TryMouseOnOutlinePlane(Vector2 mousePosition, TerrainPlateau plateau, out Vector2 pointWorld)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
        Plane outlinePlane = new Plane(Vector3.up, new Vector3(0f, OutlineHeight(plateau), 0f));
        float distance;
        if (outlinePlane.Raycast(ray, out distance))
        {
            Vector3 hit = ray.GetPoint(distance);
            pointWorld = new Vector2(hit.x, hit.z);
            return true;
        }
        pointWorld = Vector2.zero;
        return false;
    }

    // Outline handles sit on the rim: the top of a raised plateau, the ground round a pit.
    private static float OutlineHeight(TerrainPlateau plateau)
    {
        float surfaceAtCentre = SurfaceHeightAtCentre(plateau);
        return (plateau.heightMetres < 0f ? surfaceAtCentre - plateau.heightMetres : surfaceAtCentre) + HandleLiftMetres;
    }

    // The arrow stands on the surface the height will have, so it moves with the number while dragging.
    private static Vector3 HeightHandlePosition(TerrainPlateau plateau, float shownHeightMetres)
    {
        Vector3 centre = plateau.transform.position;
        return new Vector3(centre.x, SurfaceHeightAtCentre(plateau) + (shownHeightMetres - plateau.heightMetres) + HandleLiftMetres, centre.z);
    }

    // The brush overlay's ground is the sculpted ground without plateaus, so the plateau's own stack is added on top of it.
    private static float SurfaceHeightAtCentre(TerrainPlateau plateau)
    {
        Vector3 centre = plateau.transform.position;
        float stackHeightMetres = 0f;
        int levelsWalked = 0;
        for (TerrainPlateau level = plateau; level != null && levelsWalked < 16; level = level.parent, levelsWalked++) stackHeightMetres += level.heightMetres;

        Vector3 groundPoint;
        float groundHeight = TerrainBrushOverlay.TryRaycastGround(new Ray(new Vector3(centre.x, GroundProbeStartHeightMetres, centre.z), Vector3.down), out groundPoint)
            ? groundPoint.y
            : centre.y;
        return groundHeight + stackHeightMetres;
    }

    private const float GroundProbeStartHeightMetres = 450f;
}
#endif
