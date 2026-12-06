using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

// Second-pass bake: one ribbon mesh per road spline per tile, stored as sub-assets of the tile's TerrainTileData.
public static class TerrainRoadRibbonBaker
{
    public const string RibbonRootName = "Ribbons";
    public const string RibbonMeshPrefix = "Ribbon_";

    private const float SampleSpacingMetres = 0.5f;
    private const float TileHalfSizeMetres = 50f;

    public static int BakeTileRibbons(TerrainTile tile)
    {
        TerrainTileData tileData = tile.tileData;
        if (tileData == null)
        {
            return 0;
        }

        Vector2 tileCenter = TerrainTile.CenterOfTile(tile.tileCoordinate);
        Rect tileRect = new Rect(tileCenter.x - TileHalfSizeMetres, tileCenter.y - TileHalfSizeMetres, TerrainTileData.TileSizeMetres, TerrainTileData.TileSizeMetres);

        TerrainRoad[] allRoads = Object.FindObjectsByType<TerrainRoad>(FindObjectsInactive.Exclude);
        List<TerrainRoad> ribbonRoads = new List<TerrainRoad>();
        foreach (TerrainRoad road in allRoads)
        {
            if (road.profile == null || road.profile.ribbonStyle == null
                || road.profile.surface != TerrainRoadSurface.Ribbon)
            {
                continue;
            }

            Bounds bounds = road.WorldBounds();
            bool overlapsTile = bounds.max.x >= tileRect.xMin && bounds.min.x < tileRect.xMax
                && bounds.max.z >= tileRect.yMin && bounds.min.z < tileRect.yMax;
            if (overlapsTile)
            {
                ribbonRoads.Add(road);
            }
        }

        Dictionary<Vector2Int, TerrainTileData> tileDataCache = new Dictionary<Vector2Int, TerrainTileData>();
        System.Func<float, float, float> groundHeightAt = (float worldX, float worldZ) =>
        {
            Vector2Int owner = new Vector2Int(Mathf.FloorToInt((worldX + TileHalfSizeMetres) / TerrainTileData.TileSizeMetres),
                Mathf.FloorToInt((worldZ + TileHalfSizeMetres) / TerrainTileData.TileSizeMetres));
            TerrainTileData ownerData;
            if (!tileDataCache.TryGetValue(owner, out ownerData))
            {
                TerrainTile openTile = TerrainTileCreator.FindTileAt(owner);
                ownerData = openTile != null && openTile.tileData != null
                    ? openTile.tileData
                    : AssetDatabase.LoadAssetAtPath<TerrainTileData>(TerrainTileAssets.TileDataPath(owner));
                tileDataCache[owner] = ownerData;
            }
            return ownerData == null ? 0f : ownerData.SampleBilinear(worldX, worldZ);
        };

        TerrainCrossing[] crossings = Object.FindObjectsByType<TerrainCrossing>(FindObjectsInactive.Exclude);
        System.Func<float, float, TerrainRibbonCrossingState> crossingAt = (float worldX, float worldZ) =>
        {
            TerrainRibbonCrossingState state = TerrainRibbonCrossingState.None;
            foreach (TerrainCrossing crossing in crossings)
            {
                if (!crossing.ContainsXZ(worldX, worldZ))
                {
                    continue;
                }

                if (crossing.kind == TerrainCrossingKind.Bridge)
                {
                    return TerrainRibbonCrossingState.Bridge;
                }
                state = TerrainRibbonCrossingState.Ford;
            }
            return state;
        };

        Dictionary<TerrainRoad, List<List<Vector2>>> centrelineCache = new Dictionary<TerrainRoad, List<List<Vector2>>>();

        string dataPath = TerrainTileAssets.TileDataPath(tile.tileCoordinate);
        Dictionary<string, Mesh> existingMeshes = new Dictionary<string, Mesh>();
        foreach (Object subAsset in AssetDatabase.LoadAllAssetsAtPath(dataPath))
        {
            Mesh existingMesh = subAsset as Mesh;
            if (existingMesh != null && existingMesh.name.StartsWith(RibbonMeshPrefix))
            {
                existingMeshes[existingMesh.name] = existingMesh;
            }
        }

        Transform ribbonRoot = tile.transform.Find(RibbonRootName);
        bool anythingChanged = false;
        int totalVertexCount = 0;
        HashSet<string> usedNames = new HashSet<string>();

        foreach (TerrainRoad road in ribbonRoads)
        {
            SplineContainer container = road.Container;
            List<List<Vector2>> centrelines = CentrelinesOf(road, centrelineCache);
            for (int splineIndex = 0; splineIndex < centrelines.Count; splineIndex++)
            {
                TerrainRoadRibbonInput input = new TerrainRoadRibbonInput();
                input.centrelineXZ = centrelines[splineIndex];
                input.closedLoop = container.Splines[splineIndex].Closed;
                input.widthMetres = road.EffectiveWidthMetres;
                input.style = road.profile.ribbonStyle;
                input.tileRectXZ = tileRect;
                input.groundHeightAt = groundHeightAt;
                input.crossingAt = crossingAt;
                input.junctionPointsXZ = JunctionPointsOf(road, splineIndex, allRoads, centrelineCache);

                int vertexCount;
                int triangleCount;
                Mesh mesh = TerrainRoadRibbonMeshBuilder.Build(input, tile.transform.position, out vertexCount, out triangleCount);
                if (mesh == null)
                {
                    continue;
                }

                string meshName = RibbonMeshPrefix + road.name + "_" + splineIndex;
                if (usedNames.Contains(meshName))
                {
                    Object.DestroyImmediate(mesh);
                    continue;
                }
                usedNames.Add(meshName);
                totalVertexCount += vertexCount;
                anythingChanged = true;

                Mesh persistedMesh;
                if (existingMeshes.TryGetValue(meshName, out persistedMesh))
                {
                    EditorUtility.CopySerialized(mesh, persistedMesh);
                    persistedMesh.name = meshName;
                    Object.DestroyImmediate(mesh);
                }
                else
                {
                    persistedMesh = mesh;
                    persistedMesh.name = meshName;
                    AssetDatabase.AddObjectToAsset(persistedMesh, tileData);
                }

                if (ribbonRoot == null)
                {
                    GameObject ribbonRootObject = new GameObject(RibbonRootName);
                    ribbonRootObject.transform.SetParent(tile.transform, false);
                    ribbonRoot = ribbonRootObject.transform;
                }

                Transform child = ribbonRoot.Find(meshName);
                if (child == null)
                {
                    GameObject childObject = new GameObject(meshName, typeof(MeshFilter), typeof(MeshRenderer));
                    childObject.transform.SetParent(ribbonRoot, false);
                    child = childObject.transform;
                }

                child.GetComponent<MeshFilter>().sharedMesh = persistedMesh;
                child.GetComponent<MeshRenderer>().sharedMaterial = road.profile.ribbonStyle.material;
            }
        }

        if (BakeRailMeshes(tile, tileData, tileRect, groundHeightAt, dataPath, ref totalVertexCount))
        {
            anythingChanged = true;
        }

        foreach (KeyValuePair<string, Mesh> existing in existingMeshes)
        {
            if (!usedNames.Contains(existing.Key) && existing.Value.vertexCount > 0)
            {
                existing.Value.Clear();
                anythingChanged = true;
            }
        }

        if (ribbonRoot != null)
        {
            List<GameObject> obsoleteChildren = new List<GameObject>();
            foreach (Transform child in ribbonRoot)
            {
                if (!usedNames.Contains(child.name))
                {
                    obsoleteChildren.Add(child.gameObject);
                }
            }
            foreach (GameObject obsoleteChild in obsoleteChildren)
            {
                Object.DestroyImmediate(obsoleteChild);
                anythingChanged = true;
            }

            if (ribbonRoot.childCount == 0)
            {
                Object.DestroyImmediate(ribbonRoot.gameObject);
            }
        }

        if (anythingChanged)
        {
            EditorUtility.SetDirty(tileData);
            EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
            EditorSceneManager.SaveScene(tile.gameObject.scene);
        }

        return totalVertexCount;
    }

    public const string RailRootName = "Rails";
    public const string ViaductRootName = "Viaducts";
    public const string RailMeshPrefix = "Rail_";
    public const string ViaductMeshPrefix = "Viaduct_";
    private const string PierObjectPrefix = "Pier_";
    private const string PierLayerName = "PathfindingWalls";
    private const int PierFallbackLayer = 8;
    private const float ViaductSideFaceDepthMetres = 0.6f;
    private const float ViaductPierWidthMetres = 1.2f;

    private static bool pierLayerWarningLogged;

    // Returns true when any rail or viaduct mesh, child or sub-asset was created, overwritten, cleared or destroyed.
    private static bool BakeRailMeshes(TerrainTile tile, TerrainTileData tileData, Rect tileRect,
        System.Func<float, float, float> groundHeightAt, string dataPath, ref int totalVertexCount)
    {
        Dictionary<string, Mesh> existingRailMeshes = new Dictionary<string, Mesh>();
        foreach (Object subAsset in AssetDatabase.LoadAllAssetsAtPath(dataPath))
        {
            Mesh existingMesh = subAsset as Mesh;
            if (existingMesh != null
                && (existingMesh.name.StartsWith(RailMeshPrefix) || existingMesh.name.StartsWith(ViaductMeshPrefix)))
            {
                existingRailMeshes[existingMesh.name] = existingMesh;
            }
        }

        Transform railRoot = tile.transform.Find(RailRootName);
        Transform viaductRoot = tile.transform.Find(ViaductRootName);
        bool anythingChanged = false;
        HashSet<string> usedNames = new HashSet<string>();

        if (viaductRoot != null)
        {
            List<GameObject> oldPiers = new List<GameObject>();
            foreach (Transform viaductChild in viaductRoot)
            {
                if (viaductChild.name.StartsWith(PierObjectPrefix))
                {
                    oldPiers.Add(viaductChild.gameObject);
                }
            }
            foreach (GameObject oldPier in oldPiers)
            {
                Object.DestroyImmediate(oldPier);
                anythingChanged = true;
            }
        }

        int pierCounter = 0;
        TerrainRail[] allRails = Object.FindObjectsByType<TerrainRail>(FindObjectsInactive.Exclude);
        foreach (TerrainRail rail in allRails)
        {
            if (rail.profile == null || rail.profile.ribbonStyle == null)
            {
                continue;
            }

            Bounds bounds = rail.WorldBounds();
            bool overlapsTile = bounds.max.x >= tileRect.xMin && bounds.min.x < tileRect.xMax
                && bounds.max.z >= tileRect.yMin && bounds.min.z < tileRect.yMax;
            if (!overlapsTile)
            {
                continue;
            }

            Vector3[] deckPoints = TerrainRoadBaker.SampleRailDeckPoints(rail);
            List<TerrainViaductSpan> spans = TerrainRoadBaker.PlanRailViaductSpans(rail);
            if (deckPoints == null || deckPoints.Length < 2)
            {
                continue;
            }

            TerrainRailProfile profile = rail.profile;
            Material railMaterial = profile.ribbonStyle.material;
            Material[] railSubmeshMaterials = new Material[TerrainRailMeshBuilder.SubmeshCount];
            railSubmeshMaterials[TerrainRailMeshBuilder.BedSubmeshIndex] = railMaterial;
            railSubmeshMaterials[TerrainRailMeshBuilder.SleeperSubmeshIndex] = profile.sleeperMaterial != null ? profile.sleeperMaterial : railMaterial;
            railSubmeshMaterials[TerrainRailMeshBuilder.RailStripSubmeshIndex] = profile.railStripMaterial != null ? profile.railStripMaterial : railMaterial;

            TerrainRailMeshInput railInput = new TerrainRailMeshInput();
            railInput.deckPointsWorld = deckPoints;
            railInput.bedWidthMetres = profile.bedWidthMetres;
            railInput.gaugeMetres = profile.gaugeMetres;
            railInput.railStripWidthMetres = profile.railStripWidthMetres;
            railInput.sleeperSpacingMetres = profile.sleeperSpacingMetres;
            railInput.sleeperLengthMetres = profile.sleeperLengthMetres;
            railInput.sleeperWidthMetres = profile.sleeperWidthMetres;
            railInput.style = profile.ribbonStyle;
            railInput.tileRectXZ = tileRect;
            railInput.viaductSpans = spans;
            railInput.groundHeightAt = BuildViaductAwareGroundSampler(deckPoints, spans, groundHeightAt);

            int sleeperCount;
            int railVertexCount;
            Mesh railMesh = TerrainRailMeshBuilder.Build(railInput, tile.transform.position, out sleeperCount, out railVertexCount);
            if (railMesh != null)
            {
                string railMeshName = RailMeshPrefix + rail.name;
                if (usedNames.Add(railMeshName))
                {
                    totalVertexCount += railVertexCount;
                    anythingChanged = true;
                    Mesh persistedRailMesh = PersistRailMesh(railMesh, railMeshName, tileData, existingRailMeshes);
                    if (railRoot == null)
                    {
                        railRoot = CreateRootUnderTile(tile, RailRootName);
                    }
                    AssignMeshChild(railRoot, railMeshName, persistedRailMesh, railSubmeshMaterials);
                }
                else
                {
                    Object.DestroyImmediate(railMesh);
                }
            }

            if (spans == null || spans.Count == 0)
            {
                continue;
            }

            TerrainRailViaductInput viaductInput = new TerrainRailViaductInput();
            viaductInput.deckPointsWorld = deckPoints;
            viaductInput.spans = spans;
            viaductInput.halfBedWidthMetres = rail.EffectiveHalfWidthMetres;
            viaductInput.sideFaceDepthMetres = ViaductSideFaceDepthMetres;
            viaductInput.pierWidthMetres = ViaductPierWidthMetres;
            viaductInput.tileRectXZ = tileRect;
            viaductInput.groundHeightAt = groundHeightAt;

            List<Vector3> pierCentres = new List<Vector3>();
            List<Vector3> pierSizes = new List<Vector3>();
            Mesh viaductMesh = TerrainRailViaductMeshBuilder.Build(viaductInput, tile.transform.position, pierCentres, pierSizes);
            if (viaductMesh == null)
            {
                continue;
            }

            string viaductMeshName = ViaductMeshPrefix + rail.name;
            if (!usedNames.Add(viaductMeshName))
            {
                Object.DestroyImmediate(viaductMesh);
                continue;
            }

            anythingChanged = true;
            totalVertexCount += viaductMesh.vertexCount;
            Mesh persistedViaductMesh = PersistRailMesh(viaductMesh, viaductMeshName, tileData, existingRailMeshes);
            if (viaductRoot == null)
            {
                viaductRoot = CreateRootUnderTile(tile, ViaductRootName);
            }
            AssignMeshChild(viaductRoot, viaductMeshName, persistedViaductMesh, railMaterial);

            int pierLayer = ResolvePierLayer();
            for (int pierIndex = 0; pierIndex < pierCentres.Count && pierIndex < pierSizes.Count; pierIndex++)
            {
                GameObject pierObject = new GameObject(PierObjectPrefix + pierCounter);
                pierCounter++;
                pierObject.transform.SetParent(viaductRoot, false);
                pierObject.transform.position = pierCentres[pierIndex];
                pierObject.layer = pierLayer;
                BoxCollider pierCollider = pierObject.AddComponent<BoxCollider>();
                pierCollider.size = pierSizes[pierIndex];
            }
        }

        foreach (KeyValuePair<string, Mesh> existing in existingRailMeshes)
        {
            if (!usedNames.Contains(existing.Key) && existing.Value.vertexCount > 0)
            {
                existing.Value.Clear();
                anythingChanged = true;
            }
        }

        if (DestroyObsoleteChildrenAndEmptyRoot(railRoot, usedNames))
        {
            anythingChanged = true;
        }
        if (DestroyObsoleteChildrenAndEmptyRoot(viaductRoot, usedNames))
        {
            anythingChanged = true;
        }

        return anythingChanged;
    }

    private static Mesh PersistRailMesh(Mesh builtMesh, string meshName, TerrainTileData tileData, Dictionary<string, Mesh> existingMeshes)
    {
        Mesh persistedMesh;
        if (existingMeshes.TryGetValue(meshName, out persistedMesh))
        {
            OverwriteMeshThroughApi(builtMesh, persistedMesh);
            persistedMesh.name = meshName;
            Object.DestroyImmediate(builtMesh);
            return persistedMesh;
        }

        builtMesh.name = meshName;
        AssetDatabase.AddObjectToAsset(builtMesh, tileData);
        return builtMesh;
    }

    // CopySerialized onto a persisted mesh leaves the GPU with the old layout, so rewrite through the Mesh API.
    private static void OverwriteMeshThroughApi(Mesh source, Mesh target)
    {
        target.Clear();
        target.indexFormat = source.indexFormat;
        target.SetVertices(source.vertices);
        if (source.normals.Length > 0)
        {
            target.SetNormals(source.normals);
        }

        for (int channelIndex = 0; channelIndex < 4; channelIndex++)
        {
            List<Vector4> channel = new List<Vector4>();
            source.GetUVs(channelIndex, channel);
            if (channel.Count > 0)
            {
                target.SetUVs(channelIndex, channel);
            }
        }

        if (source.colors.Length > 0)
        {
            target.SetColors(source.colors);
        }

        target.subMeshCount = source.subMeshCount;
        for (int subMeshIndex = 0; subMeshIndex < source.subMeshCount; subMeshIndex++)
        {
            target.SetTriangles(source.GetTriangles(subMeshIndex), subMeshIndex);
        }

        target.RecalculateBounds();
    }

    private static Transform CreateRootUnderTile(TerrainTile tile, string rootName)
    {
        GameObject rootObject = new GameObject(rootName);
        rootObject.transform.SetParent(tile.transform, false);
        return rootObject.transform;
    }

    private static void AssignMeshChild(Transform root, string meshName, Mesh mesh, Material material)
    {
        AssignMeshChild(root, meshName, mesh, new Material[] { material });
    }

    private static void AssignMeshChild(Transform root, string meshName, Mesh mesh, Material[] materials)
    {
        Transform child = root.Find(meshName);
        if (child == null)
        {
            GameObject childObject = new GameObject(meshName, typeof(MeshFilter), typeof(MeshRenderer));
            childObject.transform.SetParent(root, false);
            child = childObject.transform;
        }

        child.GetComponent<MeshFilter>().sharedMesh = mesh;
        child.GetComponent<MeshRenderer>().sharedMaterials = materials;
    }

    private static bool DestroyObsoleteChildrenAndEmptyRoot(Transform root, HashSet<string> usedNames)
    {
        if (root == null)
        {
            return false;
        }

        bool destroyedAnything = false;
        List<GameObject> obsoleteChildren = new List<GameObject>();
        foreach (Transform child in root)
        {
            bool isPier = child.name.StartsWith(PierObjectPrefix);
            if (!isPier && !usedNames.Contains(child.name))
            {
                obsoleteChildren.Add(child.gameObject);
            }
        }
        foreach (GameObject obsoleteChild in obsoleteChildren)
        {
            Object.DestroyImmediate(obsoleteChild);
            destroyedAnything = true;
        }

        if (root.childCount == 0)
        {
            Object.DestroyImmediate(root.gameObject);
            destroyedAnything = true;
        }
        return destroyedAnything;
    }

    private static int ResolvePierLayer()
    {
        int layer = LayerMask.NameToLayer(PierLayerName);
        if (layer >= 0)
        {
            return layer;
        }

        if (!pierLayerWarningLogged)
        {
            pierLayerWarningLogged = true;
            Debug.LogWarning("Layer '" + PierLayerName + "' not found; viaduct piers use layer " + PierFallbackLayer + ".");
        }
        return PierFallbackLayer;
    }

    // Inside a viaduct span the bed ribbon lifts to deck grade; elsewhere it follows the ground.
    private static System.Func<float, float, float> BuildViaductAwareGroundSampler(Vector3[] deckPoints,
        List<TerrainViaductSpan> spans, System.Func<float, float, float> groundHeightAt)
    {
        if (spans == null || spans.Count == 0)
        {
            return groundHeightAt;
        }

        float[] arcAtDeckPoint = new float[deckPoints.Length];
        for (int pointIndex = 1; pointIndex < deckPoints.Length; pointIndex++)
        {
            float deltaX = deckPoints[pointIndex].x - deckPoints[pointIndex - 1].x;
            float deltaZ = deckPoints[pointIndex].z - deckPoints[pointIndex - 1].z;
            arcAtDeckPoint[pointIndex] = arcAtDeckPoint[pointIndex - 1] + Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
        }

        return (float worldX, float worldZ) =>
        {
            int nearestIndex = 0;
            float nearestDistanceSquared = float.MaxValue;
            for (int pointIndex = 0; pointIndex < deckPoints.Length; pointIndex++)
            {
                float deltaX = deckPoints[pointIndex].x - worldX;
                float deltaZ = deckPoints[pointIndex].z - worldZ;
                float distanceSquared = deltaX * deltaX + deltaZ * deltaZ;
                if (distanceSquared < nearestDistanceSquared)
                {
                    nearestDistanceSquared = distanceSquared;
                    nearestIndex = pointIndex;
                }
            }

            float nearestArc = arcAtDeckPoint[nearestIndex];
            foreach (TerrainViaductSpan span in spans)
            {
                if (nearestArc >= span.startArcMetres && nearestArc <= span.endArcMetres)
                {
                    return deckPoints[nearestIndex].y;
                }
            }
            return groundHeightAt(worldX, worldZ);
        };
    }

    private static List<List<Vector2>> CentrelinesOf(TerrainRoad road, Dictionary<TerrainRoad, List<List<Vector2>>> cache)
    {
        List<List<Vector2>> centrelines;
        if (cache.TryGetValue(road, out centrelines))
        {
            return centrelines;
        }

        centrelines = new List<List<Vector2>>();
        SplineContainer container = road.Container;
        for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
        {
            float length = container.CalculateLength(splineIndex);
            int steps = Mathf.Max(2, Mathf.CeilToInt(length / SampleSpacingMetres));
            List<Vector2> points = new List<Vector2>(steps + 1);
            for (int step = 0; step <= steps; step++)
            {
                Unity.Mathematics.float3 position = container.EvaluatePosition(splineIndex, step / (float)steps);
                points.Add(new Vector2(position.x, position.z));
            }
            centrelines.Add(points);
        }

        cache[road] = centrelines;
        return centrelines;
    }

    private static List<Vector2> JunctionPointsOf(TerrainRoad road, int splineIndex,
        TerrainRoad[] allRoads, Dictionary<TerrainRoad, List<List<Vector2>>> centrelineCache)
    {
        List<Vector2> junctionPoints = null;
        Spline spline = road.Container.Splines[splineIndex];
        foreach (TerrainRoad other in allRoads)
        {
            if (other == road || other.profile == null || other.priority <= road.priority)
            {
                continue;
            }

            float halfWidth = other.EffectiveHalfWidthMetres;
            float halfWidthSquared = halfWidth * halfWidth;
            List<List<Vector2>> otherCentrelines = CentrelinesOf(other, centrelineCache);
            for (int knotIndex = 0; knotIndex < spline.Count; knotIndex++)
            {
                Vector3 worldKnot = road.Container.transform.TransformPoint((Vector3)(Unity.Mathematics.float3)spline[knotIndex].Position);
                Vector2 knotXZ = new Vector2(worldKnot.x, worldKnot.z);
                if (IsWithinDistanceOfAnyCentreline(knotXZ, otherCentrelines, halfWidthSquared))
                {
                    if (junctionPoints == null)
                    {
                        junctionPoints = new List<Vector2>();
                    }
                    junctionPoints.Add(knotXZ);
                }
            }
        }
        return junctionPoints;
    }

    private static bool IsWithinDistanceOfAnyCentreline(Vector2 point, List<List<Vector2>> centrelines, float distanceSquared)
    {
        foreach (List<Vector2> centreline in centrelines)
        {
            foreach (Vector2 sample in centreline)
            {
                if ((sample - point).sqrMagnitude <= distanceSquared)
                {
                    return true;
                }
            }
        }
        return false;
    }
}
