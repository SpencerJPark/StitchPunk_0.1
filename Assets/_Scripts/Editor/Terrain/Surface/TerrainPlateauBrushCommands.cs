#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum TerrainPlateauStrokeMode
{
    Raise,
    Carve,
}

// What a plateau brush stroke does to the scene (MC-D11a). The stroke is never stored: it becomes, grows, carves, merges or
// splits ordinary TerrainPlateau objects, so every later gesture works on the result.
public static class TerrainPlateauBrushCommands
{
    public const string PlateausRootName = "Plateaus";

    private const float SameHeightToleranceMetres = 0.05f;
    private const float FootprintMarginMetres = 2f;
    private const float SmallestPieceAreaSquareMetres = 6f;

    // Returns every plateau the stroke created or reshaped. stackOnto: the plateau whose top the stroke is drawn on, or null for the ground.
    public static List<TerrainPlateau> ApplyStroke(IReadOnlyList<Vector2> dabCentresWorld, float radiusMetres, TerrainPlateauStrokeMode mode,
        float heightMetres, TerrainCliffStyle cliffStyle, TerrainPlateau stackOnto)
    {
        List<TerrainPlateau> changed = new List<TerrainPlateau>();
        if (dabCentresWorld == null || dabCentresWorld.Count == 0 || radiusMetres <= 0f) return changed;

        List<float2> dabs = new List<float2>(dabCentresWorld.Count);
        float2 strokeMinimum = new float2(float.MaxValue, float.MaxValue);
        float2 strokeMaximum = new float2(float.MinValue, float.MinValue);
        for (int dabIndex = 0; dabIndex < dabCentresWorld.Count; dabIndex++)
        {
            float2 dab = new float2(dabCentresWorld[dabIndex].x, dabCentresWorld[dabIndex].y);
            // A fast drag leaves dabs far apart; the stroke is the whole swept path, so which plateaus it touches is tested along it too.
            if (dabIndex > 0)
            {
                float2 previousDab = new float2(dabCentresWorld[dabIndex - 1].x, dabCentresWorld[dabIndex - 1].y);
                int extraDabs = (int)math.floor(math.distance(previousDab, dab) / (radiusMetres * 0.5f));
                for (int extraIndex = 1; extraIndex <= extraDabs; extraIndex++) dabs.Add(math.lerp(previousDab, dab, extraIndex / (float)(extraDabs + 1)));
            }
            dabs.Add(dab);
            strokeMinimum = math.min(strokeMinimum, dab - radiusMetres);
            strokeMaximum = math.max(strokeMaximum, dab + radiusMetres);
        }

        List<TerrainPlateau> touched = new List<TerrainPlateau>();
        List<List<float2>> touchedOutlines = new List<List<float2>>();
        foreach (TerrainPlateau candidate in TerrainSurfaceTileAssembly.FindLoadedPlateaus())
        {
            if (!IsBrushEditable(candidate) || candidate.parent != stackOnto || candidate == stackOnto) continue;
            List<float2> outline = candidate.BuildDetailedOutlineWorld();
            if (outline.Count < 3 || !StrokeTouchesOutline(dabs, radiusMetres, outline)) continue;
            touched.Add(candidate);
            touchedOutlines.Add(outline);
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(mode == TerrainPlateauStrokeMode.Raise ? "Brush plateau" : "Carve plateau");
        if (mode == TerrainPlateauStrokeMode.Carve)
            Carve(dabs, radiusMetres, strokeMinimum, strokeMaximum, touched, touchedOutlines, changed);
        else
            Raise(dabs, radiusMetres, strokeMinimum, strokeMaximum, touched, touchedOutlines, heightMetres, cliffStyle, stackOnto, changed);
        ClearScatterUnder(touchedOutlines, changed);
        Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
        return changed;
    }

    private const float ScatterClearanceMetres = 1.5f;

    // Trees and rocks where the ground just changed height (the old shapes and the new ones) would be buried, floating or in a wall.
    // Locked instances are the owner's and stay.
    private static void ClearScatterUnder(List<List<float2>> outlinesBefore, List<TerrainPlateau> changed)
    {
        List<List<float2>> outlines = new List<List<float2>>(outlinesBefore);
        for (int changedIndex = 0; changedIndex < changed.Count; changedIndex++)
            if (changed[changedIndex] != null) outlines.Add(changed[changedIndex].BuildDetailedOutlineWorld());
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            int erased = 0;
            for (int outlineIndex = 0; outlineIndex < outlines.Count; outlineIndex++)
                erased += TerrainScatterGenerator.EraseInsideOutline(tile, outlines[outlineIndex], ScatterClearanceMetres, false);
            if (erased > 0) EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
        }
    }

    // River channels and hollows are shaped by their river or pond, not by the plateau brush.
    public static bool IsBrushEditable(TerrainPlateau plateau)
    {
        return plateau != null && plateau.heightMetres > 0f && plateau.GetComponent<TerrainRiverBankChannel>() == null;
    }

    public static TerrainPlateau FindBrushEditablePlateauAt(Vector2 worldPoint, TerrainPlateau parentLevel)
    {
        TerrainPlateau found = null;
        foreach (TerrainPlateau candidate in TerrainSurfaceTileAssembly.FindLoadedPlateaus())
        {
            if (!IsBrushEditable(candidate) || candidate.parent != parentLevel) continue;
            if (PointInPolygon(new float2(worldPoint.x, worldPoint.y), candidate.BuildDetailedOutlineWorld())) found = candidate;
        }
        return found;
    }

    private static void Raise(List<float2> dabs, float radiusMetres, float2 strokeMinimum, float2 strokeMaximum, List<TerrainPlateau> touched,
        List<List<float2>> touchedOutlines, float heightMetres, TerrainCliffStyle cliffStyle, TerrainPlateau stackOnto, List<TerrainPlateau> changed)
    {
        // A stroke that starts inside a plateau grows that plateau, whatever the panel's height says.
        TerrainPlateau survivor = null;
        for (int touchedIndex = 0; touchedIndex < touched.Count; touchedIndex++)
        {
            if (PointInPolygon(dabs[0], touchedOutlines[touchedIndex]))
            {
                survivor = touched[touchedIndex];
                heightMetres = survivor.heightMetres;
                cliffStyle = survivor.cliffStyle;
                break;
            }
        }

        // Plateaus of the same height and style that the stroke touches become one with it.
        List<TerrainPlateau> merged = new List<TerrainPlateau>();
        float2 boundsMinimum = strokeMinimum;
        float2 boundsMaximum = strokeMaximum;
        List<List<float2>> mergedOutlines = new List<List<float2>>();
        for (int touchedIndex = 0; touchedIndex < touched.Count; touchedIndex++)
        {
            TerrainPlateau candidate = touched[touchedIndex];
            bool sameKind = Mathf.Abs(candidate.heightMetres - heightMetres) <= SameHeightToleranceMetres && candidate.cliffStyle == cliffStyle;
            if (candidate != survivor && !sameKind) continue;
            merged.Add(candidate);
            mergedOutlines.Add(touchedOutlines[touchedIndex]);
            GrowBounds(touchedOutlines[touchedIndex], ref boundsMinimum, ref boundsMaximum);
        }
        if (survivor == null && merged.Count > 0) survivor = merged[0];

        TerrainPlateauFootprint footprint = new TerrainPlateauFootprint(boundsMinimum - FootprintMarginMetres, boundsMaximum + FootprintMarginMetres);
        for (int mergedIndex = 0; mergedIndex < mergedOutlines.Count; mergedIndex++) footprint.StampPolygon(mergedOutlines[mergedIndex], true);
        footprint.StampStroke(dabs, radiusMetres, true);
        List<List<float2>> outlines = KeepPiecesWorthKeeping(footprint.TraceControlOutlines());
        if (outlines.Count == 0) return;

        List<TerrainRamp> rampsToKeep = new List<TerrainRamp>();
        List<float2> rampEdgePoints = new List<float2>();
        for (int mergedIndex = 0; mergedIndex < merged.Count; mergedIndex++) CollectRamps(merged[mergedIndex], rampsToKeep, rampEdgePoints);

        if (survivor == null) survivor = CreatePlateau(outlines[0], heightMetres, cliffStyle, stackOnto, null);
        else SetOutline(survivor, outlines[0]);
        changed.Add(survivor);
        for (int outlineIndex = 1; outlineIndex < outlines.Count; outlineIndex++)
            changed.Add(CreatePlateau(outlines[outlineIndex], heightMetres, cliffStyle, stackOnto, survivor));

        ReanchorRamps(rampsToKeep, rampEdgePoints, changed);
        for (int mergedIndex = 0; mergedIndex < merged.Count; mergedIndex++)
        {
            if (merged[mergedIndex] == survivor) continue;
            ReparentStackedChildren(merged[mergedIndex], survivor);
            Undo.DestroyObjectImmediate(merged[mergedIndex].gameObject);
        }
        RaiseChanged(changed);
    }

    private static void Carve(List<float2> dabs, float radiusMetres, float2 strokeMinimum, float2 strokeMaximum, List<TerrainPlateau> touched,
        List<List<float2>> touchedOutlines, List<TerrainPlateau> changed)
    {
        for (int touchedIndex = 0; touchedIndex < touched.Count; touchedIndex++)
        {
            TerrainPlateau plateau = touched[touchedIndex];
            float2 boundsMinimum = strokeMinimum;
            float2 boundsMaximum = strokeMaximum;
            GrowBounds(touchedOutlines[touchedIndex], ref boundsMinimum, ref boundsMaximum);
            TerrainPlateauFootprint footprint = new TerrainPlateauFootprint(boundsMinimum - FootprintMarginMetres, boundsMaximum + FootprintMarginMetres);
            footprint.StampPolygon(touchedOutlines[touchedIndex], true);
            footprint.StampStroke(dabs, radiusMetres, false);
            List<List<float2>> outlines = KeepPiecesWorthKeeping(footprint.TraceControlOutlines());

            if (outlines.Count == 0)
            {
                // Carved away entirely. Its tiles are raised by the plateau's own OnDisable.
                Undo.DestroyObjectImmediate(plateau.gameObject);
                continue;
            }

            List<TerrainRamp> ramps = new List<TerrainRamp>();
            List<float2> rampEdgePoints = new List<float2>();
            CollectRamps(plateau, ramps, rampEdgePoints);
            List<TerrainPlateau> pieces = new List<TerrainPlateau>();
            SetOutline(plateau, outlines[0]);
            pieces.Add(plateau);
            // A carve that cuts a plateau in two makes two objects.
            for (int outlineIndex = 1; outlineIndex < outlines.Count; outlineIndex++)
                pieces.Add(CreatePlateau(outlines[outlineIndex], plateau.heightMetres, plateau.cliffStyle, plateau.parent, plateau));
            ReanchorRamps(ramps, rampEdgePoints, pieces);
            changed.AddRange(pieces);
        }
        RaiseChanged(changed);
    }

    private static List<List<float2>> KeepPiecesWorthKeeping(List<List<float2>> outlines)
    {
        List<List<float2>> kept = new List<List<float2>>();
        for (int outlineIndex = 0; outlineIndex < outlines.Count; outlineIndex++)
            if (TerrainPlateauFootprint.SignedArea(outlines[outlineIndex]) >= SmallestPieceAreaSquareMetres) kept.Add(outlines[outlineIndex]);
        return kept;
    }

    private static TerrainPlateau CreatePlateau(List<float2> outlineWorld, float heightMetres, TerrainCliffStyle cliffStyle, TerrainPlateau parent, TerrainPlateau copyPaintFrom)
    {
        GameObject plateauObject = new GameObject("Plateau");
        Transform root = FindOrCreatePlateausRoot();
        plateauObject.transform.SetParent(root, false);
        TerrainPlateau plateau = plateauObject.AddComponent<TerrainPlateau>();
        plateau.heightMetres = heightMetres;
        plateau.cliffStyle = cliffStyle;
        plateau.parent = parent;
        plateau.detailSeed = (uint)UnityEngine.Random.Range(1, int.MaxValue);
        if (copyPaintFrom != null)
        {
            plateau.paintsTop = copyPaintFrom.paintsTop;
            plateau.topLayer = copyPaintFrom.topLayer;
            plateau.ledgeMetres = copyPaintFrom.ledgeMetres;
        }
        ApplyOutline(plateau, outlineWorld);
        plateauObject.name = GameObjectUtility.GetUniqueNameForSibling(root, parent != null ? "StackedPlateau" : "Plateau");
        Undo.RegisterCreatedObjectUndo(plateauObject, "Brush plateau");
        return plateau;
    }

    private static void SetOutline(TerrainPlateau plateau, List<float2> outlineWorld)
    {
        Undo.RecordObject(plateau.transform, "Reshape plateau");
        Undo.RecordObject(plateau, "Reshape plateau");
        ApplyOutline(plateau, outlineWorld);
        // A generator must not undo a hand edit on its next run.
        TerrainGeneratedMarker marker = plateau.GetComponent<TerrainGeneratedMarker>();
        if (marker != null && !marker.locked)
        {
            Undo.RecordObject(marker, "Reshape plateau");
            marker.locked = true;
            EditorUtility.SetDirty(marker);
        }
        EditorUtility.SetDirty(plateau);
    }

    private static void ApplyOutline(TerrainPlateau plateau, List<float2> outlineWorld)
    {
        float2 centroid = float2.zero;
        for (int pointIndex = 0; pointIndex < outlineWorld.Count; pointIndex++) centroid += outlineWorld[pointIndex];
        centroid /= outlineWorld.Count;

        // Stacked plateaus and ramps that are children in the hierarchy keep their place in the world.
        List<Transform> children = new List<Transform>();
        List<Vector3> childPositions = new List<Vector3>();
        foreach (Transform child in plateau.transform)
        {
            children.Add(child);
            childPositions.Add(child.position);
        }
        plateau.transform.SetPositionAndRotation(new Vector3(centroid.x, plateau.transform.position.y, centroid.y), Quaternion.identity);
        for (int childIndex = 0; childIndex < children.Count; childIndex++) children[childIndex].position = childPositions[childIndex];

        plateau.controlPointsLocal = new List<Vector2>(outlineWorld.Count);
        for (int pointIndex = 0; pointIndex < outlineWorld.Count; pointIndex++)
            plateau.controlPointsLocal.Add(new Vector2(outlineWorld[pointIndex].x - centroid.x, outlineWorld[pointIndex].y - centroid.y));
    }

    private static void CollectRamps(TerrainPlateau plateau, List<TerrainRamp> ramps, List<float2> rampEdgePoints)
    {
        foreach (TerrainRamp ramp in plateau.GetComponentsInChildren<TerrainRamp>())
        {
            if (ramp.OwningPlateau != plateau) continue;
            ramps.Add(ramp);
            rampEdgePoints.Add(ramp.ToSurfaceInput(0).edgePointWorld);
        }
    }

    // A ramp keeps its place on the ground: it moves to the reshaped plateau whose outline now passes nearest to where it stood.
    private static void ReanchorRamps(List<TerrainRamp> ramps, List<float2> rampEdgePoints, List<TerrainPlateau> candidates)
    {
        for (int rampIndex = 0; rampIndex < ramps.Count; rampIndex++)
        {
            TerrainRamp ramp = ramps[rampIndex];
            TerrainPlateau bestPlateau = null;
            int bestEdgeIndex = 0;
            float bestAlong = 0.5f;
            float bestDistance = float.MaxValue;
            for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
            {
                List<float2> points = candidates[candidateIndex].ControlPointsWorldInAuthoredOrder();
                for (int edgeIndex = 0; edgeIndex < points.Count; edgeIndex++)
                {
                    float2 edgeStart = points[edgeIndex];
                    float2 edge = points[(edgeIndex + 1) % points.Count] - edgeStart;
                    float along = math.saturate(math.dot(rampEdgePoints[rampIndex] - edgeStart, edge) / math.max(math.lengthsq(edge), 1e-6f));
                    float distance = math.distance(rampEdgePoints[rampIndex], edgeStart + edge * along);
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    bestPlateau = candidates[candidateIndex];
                    bestEdgeIndex = edgeIndex;
                    bestAlong = along;
                }
            }
            if (bestPlateau == null) continue;

            Undo.RecordObject(ramp, "Reshape plateau");
            if (ramp.transform.parent != bestPlateau.transform) Undo.SetTransformParent(ramp.transform, bestPlateau.transform, "Reshape plateau");
            ramp.controlEdgeIndex = bestEdgeIndex;
            ramp.alongEdge01 = bestAlong;
            EditorUtility.SetDirty(ramp);
        }
    }

    private static void ReparentStackedChildren(TerrainPlateau from, TerrainPlateau to)
    {
        foreach (TerrainPlateau stacked in Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Include))
        {
            if (stacked.parent != from) continue;
            Undo.RecordObject(stacked, "Merge plateaus");
            stacked.parent = to;
            if (stacked.transform.IsChildOf(from.transform)) Undo.SetTransformParent(stacked.transform, to.transform.parent, "Merge plateaus");
            EditorUtility.SetDirty(stacked);
        }
    }

    private static void RaiseChanged(List<TerrainPlateau> changed)
    {
        for (int changedIndex = 0; changedIndex < changed.Count; changedIndex++)
        {
            TerrainPlateau plateau = changed[changedIndex];
            if (plateau == null) continue;
            // A closed tile is never rebuilt, so the stroke would not show: open the tiles it lands on.
            HashSet<Vector2Int> tilesUnderPlateau = new HashSet<Vector2Int>();
            plateau.CollectOverlappedTiles(tilesUnderPlateau);
            foreach (Vector2Int tileCoordinate in tilesUnderPlateau)
                if (TerrainTileCreator.FindTileAt(tileCoordinate) == null) TerrainTilesPanel.OpenTileForEdit(tileCoordinate);
            plateau.RaiseChangedForOldAndNewTiles();
            if (plateau.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(plateau.gameObject.scene);
        }
    }

    private static Transform FindOrCreatePlateausRoot()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        foreach (GameObject rootObject in activeScene.GetRootGameObjects())
            if (rootObject.name == PlateausRootName) return rootObject.transform;
        GameObject created = new GameObject(PlateausRootName);
        Undo.RegisterCreatedObjectUndo(created, "Brush plateau");
        return created.transform;
    }

    private static void GrowBounds(List<float2> outline, ref float2 boundsMinimum, ref float2 boundsMaximum)
    {
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            boundsMinimum = math.min(boundsMinimum, outline[pointIndex]);
            boundsMaximum = math.max(boundsMaximum, outline[pointIndex]);
        }
    }

    private static bool StrokeTouchesOutline(List<float2> dabs, float radiusMetres, List<float2> outline)
    {
        for (int dabIndex = 0; dabIndex < dabs.Count; dabIndex++)
        {
            if (PointInPolygon(dabs[dabIndex], outline)) return true;
            for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            {
                float2 segmentStart = outline[pointIndex];
                float2 segment = outline[(pointIndex + 1) % outline.Count] - segmentStart;
                float along = math.saturate(math.dot(dabs[dabIndex] - segmentStart, segment) / math.max(math.lengthsq(segment), 1e-6f));
                if (math.distance(dabs[dabIndex], segmentStart + segment * along) <= radiusMetres) return true;
            }
        }
        return false;
    }

    private static bool PointInPolygon(float2 point, List<float2> outline)
    {
        bool inside = false;
        for (int pointIndex = 0, previousIndex = outline.Count - 1; pointIndex < outline.Count; previousIndex = pointIndex++)
        {
            float2 current = outline[pointIndex];
            float2 previous = outline[previousIndex];
            if ((current.y > point.y) != (previous.y > point.y)
                && point.x < (previous.x - current.x) * (point.y - current.y) / (previous.y - current.y) + current.x)
                inside = !inside;
        }
        return inside;
    }
}
#endif
