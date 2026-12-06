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
