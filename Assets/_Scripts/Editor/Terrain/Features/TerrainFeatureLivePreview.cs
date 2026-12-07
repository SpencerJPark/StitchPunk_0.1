#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public static class TerrainFeatureLivePreview
{
    private const int MaxInstancesPerCall = 1023;

    private sealed class PlaceableRenderData
    {
        public Mesh mesh;
        public Material material;
        public Matrix4x4 prefabRootToMeshMatrix = Matrix4x4.identity;
    }

    private static readonly HashSet<Component> liveFeatures = new HashSet<Component>();
    private static readonly Dictionary<GameObject, PlaceableRenderData> renderDataByPrefab = new Dictionary<GameObject, PlaceableRenderData>();
    private static readonly List<List<Matrix4x4>> matrixBatchesByPlaceable = new List<List<Matrix4x4>>();
    private static readonly Matrix4x4[] chunkBuffer = new Matrix4x4[MaxInstancesPerCall];

    public static event Action<Component> LiveStateChanged;

    public static bool IsLive(Component feature)
    {
        return feature != null && liveFeatures.Contains(feature);
    }

    public static void MarkLive(Component feature)
    {
        if (feature == null) return;
        liveFeatures.RemoveWhere(entry => entry == null);
        if (liveFeatures.Add(feature)) LiveStateChanged?.Invoke(feature);
    }

    public static void MarkBaked(Component feature)
    {
        if (feature == null) return;
        liveFeatures.RemoveWhere(entry => entry == null);
        if (liveFeatures.Remove(feature)) LiveStateChanged?.Invoke(feature);
    }

    public static void Draw(Component feature, IReadOnlyList<TerrainPlacementResult> finalResults, Func<float, float, float> groundHeightAt, TerrainFeatureRecipe recipe)
    {
        if (feature == null || finalResults == null || recipe == null || groundHeightAt == null) return;

        int placeableCount = recipe.placeables.Count;
        while (matrixBatchesByPlaceable.Count < placeableCount) matrixBatchesByPlaceable.Add(new List<Matrix4x4>());
        for (int batchIndex = 0; batchIndex < placeableCount; batchIndex++) matrixBatchesByPlaceable[batchIndex].Clear();

        Transform featureTransform = feature.transform;
        for (int resultIndex = 0; resultIndex < finalResults.Count; resultIndex++)
        {
            TerrainPlacementResult result = finalResults[resultIndex];
            if (result.placeableIndex < 0 || result.placeableIndex >= placeableCount) continue;
            if (recipe.placeables[result.placeableIndex].prefab == null) continue;

            Vector3 worldPoint = featureTransform.TransformPoint(new Vector3(result.localXZ.x, 0f, result.localXZ.y));
            worldPoint.y = groundHeightAt(worldPoint.x, worldPoint.z);
            Quaternion rotation = featureTransform.rotation * Quaternion.Euler(0f, result.yawDegrees, 0f);
            matrixBatchesByPlaceable[result.placeableIndex].Add(Matrix4x4.TRS(worldPoint, rotation, Vector3.one * result.scale));
        }

        for (int placeableIndex = 0; placeableIndex < placeableCount; placeableIndex++)
        {
            List<Matrix4x4> matrices = matrixBatchesByPlaceable[placeableIndex];
            if (matrices.Count == 0) continue;
            PlaceableRenderData renderData = GetRenderData(recipe.placeables[placeableIndex].prefab);
            if (renderData == null) continue;

            RenderParams renderParams = new RenderParams(renderData.material);
            renderParams.shadowCastingMode = ShadowCastingMode.Off;
            for (int start = 0; start < matrices.Count; start += MaxInstancesPerCall)
            {
                int count = Mathf.Min(MaxInstancesPerCall, matrices.Count - start);
                for (int copyIndex = 0; copyIndex < count; copyIndex++)
                {
                    chunkBuffer[copyIndex] = matrices[start + copyIndex] * renderData.prefabRootToMeshMatrix;
                }
                Graphics.RenderMeshInstanced(in renderParams, renderData.mesh, 0, chunkBuffer, count, 0);
            }
        }
    }

    public static List<TerrainPlacementResult> FinalPlanFor(Component feature)
    {
        List<TerrainPlacementResult> plan = new List<TerrainPlacementResult>();
        TerrainArea area = feature as TerrainArea;
        TerrainPath path = feature as TerrainPath;
        if (area != null)
        {
            TerrainFeatureRecipe areaRecipe = area.recipe as TerrainFeatureRecipe;
            if (areaRecipe == null) return plan;
            List<Vector2> outlineLocalXZ = BuildAreaOutlineLocalXZ(area);
            if (outlineLocalXZ.Count < 3) return plan;

            TerrainFillPlacer fillPlacer = areaRecipe.placer as TerrainFillPlacer;
            TerrainRowsPlacer rowsPlacer = areaRecipe.placer as TerrainRowsPlacer;
            if (fillPlacer != null)
            {
                List<float> weights = new List<float>(areaRecipe.placeables.Count);
                for (int placeableIndex = 0; placeableIndex < areaRecipe.placeables.Count; placeableIndex++)
                {
                    weights.Add(areaRecipe.placeables[placeableIndex].weight);
                }
                plan = TerrainFeaturePlacement.PlanFill(outlineLocalXZ, fillPlacer, weights, area.seed);
            }
            else if (rowsPlacer != null)
            {
                plan = TerrainFeaturePlacement.PlanRows(outlineLocalXZ, rowsPlacer, areaRecipe.placeables.Count, area.seed);
            }
            else
            {
                return plan;
            }
        }
        else if (path != null && path.recipe != null)
        {
            TerrainAlongPathPlacer alongPathPlacer = path.recipe.placer as TerrainAlongPathPlacer;
            if (alongPathPlacer == null) return plan;
            List<int> edgeStartKnotIndices = new List<int>();
            List<Vector2> polylineLocalXZ = BuildPathPolylineLocalXZ(path, edgeStartKnotIndices);
            if (polylineLocalXZ.Count < 2) return plan;

            List<int> gapEdgeIndices = new List<int>();
            for (int edgeIndex = 0; edgeIndex < edgeStartKnotIndices.Count; edgeIndex++)
            {
                if (path.gapKnotIndices.Contains(edgeStartKnotIndices[edgeIndex])) gapEdgeIndices.Add(edgeIndex);
            }
            plan = TerrainFeaturePlacement.PlanAlongPath(polylineLocalXZ, path.closedLoop, gapEdgeIndices, alongPathPlacer, path.recipe.placeables.Count, path.seed);
        }
        else
        {
            return plan;
        }

        return TerrainFeatureEditApplier.Apply(plan, feature.GetComponent<TerrainFeatureEdits>());
    }

    private static List<Vector2> BuildAreaOutlineLocalXZ(TerrainArea area)
    {
        List<Vector2> worldOutline = area.OutlineWorldXZ(2f);
        List<Vector2> localOutline = new List<Vector2>(worldOutline.Count);
        for (int outlineIndex = 0; outlineIndex < worldOutline.Count; outlineIndex++)
        {
            Vector3 localPoint = area.transform.InverseTransformPoint(new Vector3(worldOutline[outlineIndex].x, area.transform.position.y, worldOutline[outlineIndex].y));
            localOutline.Add(new Vector2(localPoint.x, localPoint.z));
        }
        return localOutline;
    }

    // Same chord sampling as TerrainPathBaker.BuildLocalPolyline so live ids match the baked ones.
    private static List<Vector2> BuildPathPolylineLocalXZ(TerrainPath path, List<int> edgeStartKnotIndices)
    {
        List<Vector2> polyline = new List<Vector2>();
        UnityEngine.Splines.SplineContainer container = path.Container;
        if (container == null || container.Splines.Count == 0 || container.Splines[0].Count < 2) return polyline;

        UnityEngine.Splines.Spline spline = new UnityEngine.Splines.Spline(container.Splines[0]);
        spline.Closed = path.closedLoop;
        float worldScale = Mathf.Max(0.0001f, Mathf.Max(Mathf.Abs(path.transform.lossyScale.x), Mathf.Abs(path.transform.lossyScale.z)));
        int curveCount = path.closedLoop ? spline.Count : spline.Count - 1;
        for (int curveIndex = 0; curveIndex < curveCount; curveIndex++)
        {
            UnityEngine.Splines.BezierCurve curve = spline.GetCurve(curveIndex);
            float curveLengthMetres = UnityEngine.Splines.CurveUtility.ApproximateLength(curve) * worldScale;
            int chordCount = Mathf.Max(1, Mathf.CeilToInt(curveLengthMetres / 2f));
            for (int chordIndex = 0; chordIndex < chordCount; chordIndex++)
            {
                Unity.Mathematics.float3 point = UnityEngine.Splines.CurveUtility.EvaluatePosition(curve, chordIndex / (float)chordCount);
                polyline.Add(new Vector2(point.x, point.z));
                edgeStartKnotIndices.Add(curveIndex);
            }
        }

        if (!path.closedLoop)
        {
            Unity.Mathematics.float3 lastPoint = UnityEngine.Splines.CurveUtility.EvaluatePosition(spline.GetCurve(curveCount - 1), 1f);
            polyline.Add(new Vector2(lastPoint.x, lastPoint.z));
        }
        return polyline;
    }

    public static int Unbake(Component feature)
    {
        string featureId = GetFeatureId(feature);
        if (string.IsNullOrEmpty(featureId)) return 0;

        int removedCount = 0;
        foreach (TerrainScatterMarker marker in UnityEngine.Object.FindObjectsByType<TerrainScatterMarker>(FindObjectsInactive.Include))
        {
            if (marker == null || marker.sourceFeatureId != featureId) continue;
            UnityEngine.Object.DestroyImmediate(marker.gameObject);
            removedCount++;
        }
        return removedCount;
    }

    public static void ConvertLockedInstancesToEdits(Component feature, TerrainFeatureEdits edits)
    {
        string featureId = GetFeatureId(feature);
        if (string.IsNullOrEmpty(featureId) || edits == null) return;

        foreach (TerrainScatterMarker marker in UnityEngine.Object.FindObjectsByType<TerrainScatterMarker>(FindObjectsInactive.Include))
        {
            if (marker.sourceFeatureId != featureId || marker.placementId == 0u || !marker.locked) continue;
            Vector3 localPoint = feature.transform.InverseTransformPoint(marker.transform.position);
            edits.SetMoved(marker.placementId, new Vector2(localPoint.x, localPoint.z));
        }
    }

    // A deleted locked instance leaves no marker behind, so it is found by its id missing from the survivors.
    public static void ConvertLockedInstancesToEditsBeforeUnbake(Component feature, TerrainFeatureEdits edits, IReadOnlyCollection<uint> expectedPlacementIds)
    {
        string featureId = GetFeatureId(feature);
        if (string.IsNullOrEmpty(featureId) || edits == null) return;

        ConvertLockedInstancesToEdits(feature, edits);
        if (expectedPlacementIds == null) return;

        HashSet<uint> survivingIds = new HashSet<uint>();
        foreach (TerrainScatterMarker marker in UnityEngine.Object.FindObjectsByType<TerrainScatterMarker>(FindObjectsInactive.Include))
        {
            if (marker.sourceFeatureId == featureId && marker.placementId != 0u) survivingIds.Add(marker.placementId);
        }
        foreach (uint expectedId in expectedPlacementIds)
        {
            if (!survivingIds.Contains(expectedId)) edits.MarkDeleted(expectedId);
        }
    }

    private static string GetFeatureId(Component feature)
    {
        TerrainArea area = feature as TerrainArea;
        if (area != null) return area.featureId;
        TerrainPath path = feature as TerrainPath;
        if (path != null) return path.featureId;
        return null;
    }

    private static PlaceableRenderData GetRenderData(GameObject prefab)
    {
        PlaceableRenderData renderData;
        if (renderDataByPrefab.TryGetValue(prefab, out renderData) && (renderData == null || renderData.mesh != null)) return renderData;

        MeshFilter meshFilter = prefab.GetComponentInChildren<MeshFilter>(true);
        MeshRenderer meshRenderer = prefab.GetComponentInChildren<MeshRenderer>(true);
        if (meshFilter != null && meshFilter.sharedMesh != null && meshRenderer != null && meshRenderer.sharedMaterial != null)
        {
            renderData = new PlaceableRenderData();
            renderData.mesh = meshFilter.sharedMesh;
            renderData.material = meshRenderer.sharedMaterial;
            renderData.prefabRootToMeshMatrix = prefab.transform.worldToLocalMatrix * meshFilter.transform.localToWorldMatrix;
        }
        else
        {
            renderData = null;
        }
        renderDataByPrefab[prefab] = renderData;
        return renderData;
    }
}
#endif
