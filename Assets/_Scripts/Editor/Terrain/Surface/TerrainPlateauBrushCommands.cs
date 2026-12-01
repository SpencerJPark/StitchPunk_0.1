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

    // Returns every plateau the stroke created or reshaped. The height is measured from the sculpted ground, whatever the stroke
    // passes over: a spot only changes where the brush is higher than what stands there (or deeper, for a negative height).
    public static List<TerrainPlateau> ApplyStroke(IReadOnlyList<Vector2> dabCentresWorld, float radiusMetres, TerrainPlateauStrokeMode mode,
        float heightAboveGroundMetres, TerrainCliffStyle cliffStyle)
    {
        List<TerrainPlateau> changed = new List<TerrainPlateau>();
        if (dabCentresWorld == null || dabCentresWorld.Count == 0 || radiusMetres <= 0f) return changed;
        if (mode == TerrainPlateauStrokeMode.Raise && Mathf.Abs(heightAboveGroundMetres) <= SameHeightToleranceMetres) return changed;

        List<float2> dabs = new List<float2>(dabCentresWorld.Count);
        float2 boundsMinimum = new float2(float.MaxValue, float.MaxValue);
        float2 boundsMaximum = new float2(float.MinValue, float.MinValue);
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
            boundsMinimum = math.min(boundsMinimum, dab - radiusMetres);
            boundsMaximum = math.max(boundsMaximum, dab + radiusMetres);
        }

        // Every level of every stack the stroke passes over: the height rule compares the brush with what stands at each spot.
        List<TerrainPlateau> touched = new List<TerrainPlateau>();
        List<List<float2>> touchedOutlines = new List<List<float2>>();
        foreach (TerrainPlateau candidate in TerrainSurfaceTileAssembly.FindLoadedPlateaus())
        {
            if (!IsBrushEditable(candidate)) continue;
            List<float2> outline = candidate.BuildDetailedOutlineWorld();
            if (outline.Count < 3 || !StrokeTouchesOutline(dabs, radiusMetres, outline)) continue;
            touched.Add(candidate);
            touchedOutlines.Add(outline);
            GrowBounds(outline, ref boundsMinimum, ref boundsMaximum);
        }

        TerrainPlateauFootprint strokeMask = new TerrainPlateauFootprint(boundsMinimum - FootprintMarginMetres, boundsMaximum + FootprintMarginMetres);
        strokeMask.StampStroke(dabs, radiusMetres, true);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(mode == TerrainPlateauStrokeMode.Raise ? "Brush plateau" : "Carve plateau");
        if (mode == TerrainPlateauStrokeMode.Carve)
        {
            for (int touchedIndex = 0; touchedIndex < touched.Count; touchedIndex++)
                CarveMaskOutOf(touched[touchedIndex], touchedOutlines[touchedIndex], strokeMask, changed);
        }
        else
        {
            RaiseOrDigOneLevel(strokeMask, null, 0f, heightAboveGroundMetres, cliffStyle, touched, touchedOutlines, changed);
        }
        RaiseChanged(changed);
        ClearScatterUnder(touchedOutlines, changed);
        Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
        changed.RemoveAll((TerrainPlateau plateau) => plateau == null);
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

    // Every plateau is the brush's to edit, a river's channel and a pond's hollow included (owner, 2026-11-30): they are pits like any other.
    // A reshaped channel is locked, so it stops following its river; a reshaped hollow keeps its water (TerrainPondWaterFitter).
    public static bool IsBrushEditable(TerrainPlateau plateau)
    {
        return plateau != null;
    }

    public static bool IsPondHollowOrRiverChannel(TerrainPlateau plateau)
    {
        if (plateau == null) return false;
        if (plateau.GetComponent<TerrainRiverBankChannel>() != null) return true;
        return FindPondWaterOf(plateau).Count > 0;
    }

    private static List<TerrainWaterBody> FindPondWaterOf(TerrainPlateau hollow)
    {
        List<TerrainWaterBody> bodies = new List<TerrainWaterBody>();
        foreach (TerrainWaterBody body in Object.FindObjectsByType<TerrainWaterBody>(FindObjectsInactive.Exclude))
            if (body.fitsHollow == hollow) bodies.Add(body);
        return bodies;
    }

    // A hollow that is gone takes its water with it, in the same Undo step: the water body would be left as a sheet over flat ground.
    private static void DestroyPlateauAndItsPondWater(TerrainPlateau plateau)
    {
        foreach (TerrainWaterBody body in FindPondWaterOf(plateau))
        {
            Scene bodyScene = body.gameObject.scene;
            Undo.DestroyObjectImmediate(body.gameObject);
            if (bodyScene.IsValid()) EditorSceneManager.MarkSceneDirty(bodyScene);
        }
        Undo.DestroyObjectImmediate(plateau.gameObject);
    }

    // The plateau whose top is under the point: the highest level of the stack there.
    public static TerrainPlateau FindTopmostBrushEditablePlateauAt(Vector2 worldPoint)
    {
        TerrainPlateau found = null;
        int foundStackDepth = -1;
        foreach (TerrainPlateau candidate in TerrainSurfaceTileAssembly.FindLoadedPlateaus())
        {
            if (!IsBrushEditable(candidate)) continue;
            int stackDepth = 0;
            for (TerrainPlateau ancestor = candidate.parent; ancestor != null && stackDepth < 16; ancestor = ancestor.parent) stackDepth++;
            if (stackDepth <= foundStackDepth) continue;
            if (!PointInPolygon(new float2(worldPoint.x, worldPoint.y), candidate.BuildDetailedOutlineWorld())) continue;
            found = candidate;
            foundStackDepth = stackDepth;
        }
        return found;
    }

    // Removes a plateau together with everything stacked on it (its ramps are its children and go with it).
    public static void DeletePlateauAndItsStack(TerrainPlateau plateau)
    {
        if (plateau == null) return;
        List<TerrainPlateau> doomed = new List<TerrainPlateau> { plateau };
        TerrainPlateau[] everyPlateau = Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Include);
        for (int doomedIndex = 0; doomedIndex < doomed.Count; doomedIndex++)
            foreach (TerrainPlateau stacked in everyPlateau)
                if (stacked.parent == doomed[doomedIndex] && !doomed.Contains(stacked)) doomed.Add(stacked);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Delete plateau");
        // Top of the stack first, so no plateau is ever left pointing at a destroyed parent.
        for (int doomedIndex = doomed.Count - 1; doomedIndex >= 0; doomedIndex--)
        {
            Scene scene = doomed[doomedIndex].gameObject.scene;
            DestroyPlateauAndItsPondWater(doomed[doomedIndex]);
            if (scene.IsValid()) EditorSceneManager.MarkSceneDirty(scene);
        }
        Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
    }

    public static void ChangeHeight(TerrainPlateau plateau, float deltaMetres)
    {
        if (plateau == null) return;
        float newHeightMetres = plateau.heightMetres + deltaMetres;
        // A plateau never crosses the ground: a raised one stays raised, a pit stays a pit.
        if (Mathf.Abs(newHeightMetres) < SmallestHeightMetres || (newHeightMetres > 0f) != (plateau.heightMetres > 0f)) return;
        Undo.RecordObject(plateau, "Change plateau height");
        plateau.heightMetres = newHeightMetres;
        EditorUtility.SetDirty(plateau);
        RaiseChanged(new List<TerrainPlateau> { plateau });
    }

    public const float SmallestHeightMetres = 0.25f;

    // One level of a stack. region is where the stroke still has to act at this level; parentLevel is the plateau whose top this
    // level stands on (null = the ground) and parentTopAboveGroundMetres how high that top is.
    private static void RaiseOrDigOneLevel(TerrainPlateauFootprint region, TerrainPlateau parentLevel, float parentTopAboveGroundMetres,
        float heightAboveGroundMetres, TerrainCliffStyle cliffStyle, List<TerrainPlateau> touched, List<List<float2>> touchedOutlines, List<TerrainPlateau> changed)
    {
        float heightAboveParentMetres = heightAboveGroundMetres - parentTopAboveGroundMetres;
        if (Mathf.Abs(heightAboveParentMetres) <= SameHeightToleranceMetres) return;
        bool strokeDigs = heightAboveParentMetres < 0f;

        List<TerrainPlateau> merged = new List<TerrainPlateau>();
        List<List<float2>> mergedOutlines = new List<List<float2>>();
        List<TerrainPlateau> standingOnTheNewLevel = new List<TerrainPlateau>();
        List<float> heightsAboveTheNewLevel = new List<float>();
        List<TerrainPlateau> buriedByTheNewLevel = new List<TerrainPlateau>();
        for (int touchedIndex = 0; touchedIndex < touched.Count; touchedIndex++)
        {
            TerrainPlateau sibling = touched[touchedIndex];
            if (sibling == null || sibling.parent != parentLevel) continue;
            List<float2> siblingOutline = touchedOutlines[touchedIndex];
            TerrainPlateauFootprint overlap = region.EmptyWithSameBounds();
            overlap.StampPolygon(siblingOutline, true);
            int siblingCellCount = overlap.FilledCellCount;
            overlap.KeepOnlyWhereAlsoFilledIn(region);
            if (overlap.IsEmpty) continue;
            bool strokeCoversAllOfSibling = overlap.FilledCellCount == siblingCellCount;

            if (Mathf.Abs(sibling.heightMetres - heightAboveParentMetres) <= SameHeightToleranceMetres && sibling.cliffStyle == cliffStyle)
            {
                merged.Add(sibling);
                mergedOutlines.Add(siblingOutline);
                continue;
            }

            bool siblingDigs = sibling.heightMetres < 0f;
            if (strokeCoversAllOfSibling && !siblingDigs && !strokeDigs)
            {
                // A plateau is one outline with no hole, so the new level runs under a plateau the stroke surrounds:
                // what is higher ends up standing on the new level, what is lower is buried by it.
                SortSurroundedStack(sibling, sibling.heightMetres, heightAboveParentMetres, standingOnTheNewLevel, heightsAboveTheNewLevel, buriedByTheNewLevel);
                continue;
            }
            bool strokeGoesFurther = siblingDigs == strokeDigs && Mathf.Abs(sibling.heightMetres) < Mathf.Abs(heightAboveParentMetres);
            if (siblingDigs && (!strokeDigs || strokeGoesFurther))
            {
                // The pit gives way: filled in where a plateau is raised over it, replaced where a deeper pit is dug.
                CarveMaskOutOf(sibling, siblingOutline, region, changed);
                continue;
            }
            // A lower plateau gets the difference stacked on its top; a higher one is left as it is.
            if (!siblingDigs && strokeGoesFurther)
                RaiseOrDigOneLevel(overlap, sibling, parentTopAboveGroundMetres + sibling.heightMetres, heightAboveGroundMetres, cliffStyle, touched, touchedOutlines, changed);
            region.StampPolygon(siblingOutline, false);
        }
        if (region.IsEmpty) return;

        for (int mergedIndex = 0; mergedIndex < mergedOutlines.Count; mergedIndex++) region.StampPolygon(mergedOutlines[mergedIndex], true);
        List<List<float2>> outlines = KeepPiecesWorthKeeping(region.TraceControlOutlines());
        if (outlines.Count == 0) return;

        List<TerrainRamp> rampsToKeep = new List<TerrainRamp>();
        List<float2> rampEdgePoints = new List<float2>();
        for (int mergedIndex = 0; mergedIndex < merged.Count; mergedIndex++) CollectRamps(merged[mergedIndex], rampsToKeep, rampEdgePoints);

        List<TerrainPlateau> pieces = new List<TerrainPlateau>();
        TerrainPlateau survivor = merged.Count > 0 ? merged[0] : null;
        // The pit that carries water must be the one that survives a merge, or the pond loses its hollow and the channel its river.
        for (int mergedIndex = 0; mergedIndex < merged.Count; mergedIndex++)
        {
            if (!IsPondHollowOrRiverChannel(merged[mergedIndex])) continue;
            survivor = merged[mergedIndex];
            break;
        }
        if (survivor == null) survivor = CreatePlateau(outlines[0], heightAboveParentMetres, cliffStyle, parentLevel, null);
        else SetOutline(survivor, outlines[0]);
        pieces.Add(survivor);
        for (int outlineIndex = 1; outlineIndex < outlines.Count; outlineIndex++)
            pieces.Add(CreatePlateau(outlines[outlineIndex], heightAboveParentMetres, cliffStyle, parentLevel, survivor));

        ReanchorRamps(rampsToKeep, rampEdgePoints, pieces);
        for (int mergedIndex = 0; mergedIndex < merged.Count; mergedIndex++)
        {
            if (merged[mergedIndex] == survivor) continue;
            ReparentStackedChildren(merged[mergedIndex], survivor);
            DestroyPlateauAndItsPondWater(merged[mergedIndex]);
        }
        changed.AddRange(pieces);

        for (int standingIndex = 0; standingIndex < standingOnTheNewLevel.Count; standingIndex++)
        {
            TerrainPlateau standing = standingOnTheNewLevel[standingIndex];
            float2 standingCentre = new float2(standing.transform.position.x, standing.transform.position.z);
            TerrainPlateau pieceUnderIt = pieces[0];
            for (int pieceIndex = 1; pieceIndex < pieces.Count; pieceIndex++)
                if (PointInPolygon(standingCentre, outlines[pieceIndex])) pieceUnderIt = pieces[pieceIndex];
            Undo.RecordObject(standing, "Brush plateau");
            standing.parent = pieceUnderIt;
            standing.heightMetres = heightsAboveTheNewLevel[standingIndex];
            EditorUtility.SetDirty(standing);
            changed.Add(standing);
        }
        for (int buriedIndex = buriedByTheNewLevel.Count - 1; buriedIndex >= 0; buriedIndex--)
            Undo.DestroyObjectImmediate(buriedByTheNewLevel[buriedIndex].gameObject);
    }

    private static void SortSurroundedStack(TerrainPlateau plateau, float topAboveThisLevelMetres, float newLevelHeightMetres,
        List<TerrainPlateau> standingOnTheNewLevel, List<float> heightsAboveTheNewLevel, List<TerrainPlateau> buriedByTheNewLevel)
    {
        if (topAboveThisLevelMetres > newLevelHeightMetres + SameHeightToleranceMetres)
        {
            standingOnTheNewLevel.Add(plateau);
            heightsAboveTheNewLevel.Add(topAboveThisLevelMetres - newLevelHeightMetres);
            return;
        }
        buriedByTheNewLevel.Add(plateau);
        foreach (TerrainPlateau stacked in Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Include))
            if (stacked.parent == plateau)
                SortSurroundedStack(stacked, topAboveThisLevelMetres + stacked.heightMetres, newLevelHeightMetres, standingOnTheNewLevel, heightsAboveTheNewLevel, buriedByTheNewLevel);
    }

    private static void CarveMaskOutOf(TerrainPlateau plateau, List<float2> plateauOutline, TerrainPlateauFootprint maskToRemove, List<TerrainPlateau> changed)
    {
        if (plateau == null) return;
        TerrainPlateauFootprint footprint = maskToRemove.EmptyWithSameBounds();
        footprint.StampPolygon(plateauOutline, true);
        footprint.ClearWhereFilledIn(maskToRemove);
        List<List<float2>> outlines = KeepPiecesWorthKeeping(footprint.TraceControlOutlines());

        if (outlines.Count == 0)
        {
            // Carved away entirely. Its tiles are raised by the plateau's own OnDisable.
            DestroyPlateauAndItsPondWater(plateau);
            return;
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
        if (pieces.Count > 1) MoveStackedChildrenOntoThePieceUnderThem(plateau, pieces, outlines);
        changed.AddRange(pieces);
    }

    private static void MoveStackedChildrenOntoThePieceUnderThem(TerrainPlateau cutPlateau, List<TerrainPlateau> pieces, List<List<float2>> pieceOutlines)
    {
        foreach (TerrainPlateau stacked in Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Include))
        {
            if (stacked.parent != cutPlateau) continue;
            float2 stackedCentre = new float2(stacked.transform.position.x, stacked.transform.position.z);
            for (int pieceIndex = 1; pieceIndex < pieces.Count; pieceIndex++)
            {
                if (!PointInPolygon(stackedCentre, pieceOutlines[pieceIndex])) continue;
                Undo.RecordObject(stacked, "Carve plateau");
                stacked.parent = pieces[pieceIndex];
                EditorUtility.SetDirty(stacked);
                break;
            }
        }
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

    internal static void SetOutline(TerrainPlateau plateau, List<float2> outlineWorld)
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

    internal static void CollectRamps(TerrainPlateau plateau, List<TerrainRamp> ramps, List<float2> rampEdgePoints)
    {
        foreach (TerrainRamp ramp in plateau.GetComponentsInChildren<TerrainRamp>())
        {
            if (ramp.OwningPlateau != plateau) continue;
            ramps.Add(ramp);
            rampEdgePoints.Add(ramp.ToSurfaceInput(0).edgePointWorld);
        }
    }

    // A ramp keeps its place on the ground: it moves to the reshaped plateau whose outline now passes nearest to where it stood.
    internal static void ReanchorRamps(List<TerrainRamp> ramps, List<float2> rampEdgePoints, List<TerrainPlateau> candidates)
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

    internal static void RaiseChanged(List<TerrainPlateau> changed)
    {
        for (int changedIndex = 0; changedIndex < changed.Count; changedIndex++)
        {
            TerrainPlateau plateau = changed[changedIndex];
            if (plateau == null) continue;
            // A closed tile is never rebuilt, so the stroke would not show: open the tiles it lands on (pointless while rebakes are suppressed).
            HashSet<Vector2Int> tilesUnderPlateau = new HashSet<Vector2Int>();
            plateau.CollectOverlappedTiles(tilesUnderPlateau);
            foreach (Vector2Int tileCoordinate in tilesUnderPlateau)
                if (!TerrainRebakeGate.SuppressRebakeEvents && TerrainTileCreator.FindTileAt(tileCoordinate) == null) TerrainTilesPanel.OpenTileForEdit(tileCoordinate);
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
