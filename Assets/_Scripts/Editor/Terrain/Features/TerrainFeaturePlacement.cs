using System;
using System.Collections.Generic;
using UnityEngine;

public struct TerrainPlacementResult
{
    public uint placementId;
    public Vector2 localXZ;
    public float yawDegrees;
    public float scale;
    public int placeableIndex;
    public bool isSegment;
    public Vector2 segmentEndLocalXZ;
}

public static class TerrainFeaturePlacement
{
    private const uint PostKind = 1u;
    private const uint SegmentKind = 2u;
    private const uint RowKind = 3u;
    private const float MinimumSpacingMetres = 0.01f;
    private const uint FillCellSalt = 4u;
    private const long MaximumFillCellCount = 4000000L;

    private struct PlannedPost
    {
        public Vector2 position;
        public int edgeIndex;
        public int stepIndex;
    }

    public static List<TerrainPlacementResult> PlanAlongPath(IReadOnlyList<Vector2> polylineLocalXZ, bool closedLoop, IReadOnlyList<int> gapSegmentIndices, TerrainAlongPathPlacer placer, int placeableCount, int seed)
    {
        List<TerrainPlacementResult> results = new List<TerrainPlacementResult>();
        if (polylineLocalXZ == null || polylineLocalXZ.Count < 2 || placer == null || placer.spacingMetres < MinimumSpacingMetres)
        {
            return results;
        }

        System.Random random = new System.Random(seed);
        int edgeCount = closedLoop ? polylineLocalXZ.Count : polylineLocalXZ.Count - 1;
        List<PlannedPost> posts = new List<PlannedPost>();
        float edgeStartDistance = 0f;
        float nextPostDistance = 0f;

        for (int edgeIndex = 0; edgeIndex < edgeCount; edgeIndex++)
        {
            Vector2 edgeStart = polylineLocalXZ[edgeIndex];
            Vector2 edgeEnd = polylineLocalXZ[(edgeIndex + 1) % polylineLocalXZ.Count];
            float edgeLength = (edgeEnd - edgeStart).magnitude;
            if (edgeLength < 1e-6f)
            {
                continue;
            }

            Vector2 tangent = (edgeEnd - edgeStart) / edgeLength;
            Vector2 leftNormal = new Vector2(-tangent.y, tangent.x);
            bool isLastEdge = edgeIndex == edgeCount - 1;
            float edgeEndDistance = edgeStartDistance + edgeLength;
            int stepIndex = 0;
            // An open path keeps a post that lands exactly on its final knot; a closed loop would duplicate the first post.
            float limit = isLastEdge && !closedLoop ? edgeEndDistance + 1e-4f : edgeEndDistance;
            while (nextPostDistance < limit)
            {
                float distanceOnEdge = Mathf.Clamp(nextPostDistance - edgeStartDistance, 0f, edgeLength);
                float jitterAlong = placer.jitterMetres > 0f ? (float)(random.NextDouble() * 2.0 - 1.0) * placer.jitterMetres : 0f;
                Vector2 position = edgeStart + tangent * (distanceOnEdge + jitterAlong) + leftNormal * placer.sideOffsetMetres;
                PlannedPost post = new PlannedPost();
                post.position = position;
                post.edgeIndex = edgeIndex;
                post.stepIndex = stepIndex;
                posts.Add(post);

                float yaw = placer.alignToPath ? YawDegreesOf(tangent) : (float)(random.NextDouble() * 360.0);
                TerrainPlacementResult result = new TerrainPlacementResult();
                result.placementId = HashId(edgeIndex, stepIndex, PostKind);
                result.localXZ = position;
                result.yawDegrees = yaw;
                result.scale = 1f;
                result.placeableIndex = PickPlaceableIndex(random, placeableCount);
                results.Add(result);

                stepIndex++;
                nextPostDistance += placer.spacingMetres;
            }

            edgeStartDistance = edgeEndDistance;
        }

        if (placer.mode != TerrainAlongPathMode.Segments)
        {
            return results;
        }

        int segmentCount = closedLoop ? posts.Count : posts.Count - 1;
        for (int postIndex = 0; postIndex < segmentCount; postIndex++)
        {
            PlannedPost startPost = posts[postIndex];
            PlannedPost endPost = posts[(postIndex + 1) % posts.Count];
            if (ContainsIndex(gapSegmentIndices, startPost.edgeIndex))
            {
                continue;
            }

            Vector2 chord = endPost.position - startPost.position;
            TerrainPlacementResult segment = new TerrainPlacementResult();
            segment.placementId = HashId(startPost.edgeIndex, startPost.stepIndex, SegmentKind);
            segment.localXZ = startPost.position;
            segment.segmentEndLocalXZ = endPost.position;
            segment.yawDegrees = chord.sqrMagnitude > 1e-10f ? YawDegreesOf(chord.normalized) : 0f;
            segment.scale = 1f;
            segment.placeableIndex = -1;
            segment.isSegment = true;
            results.Add(segment);
        }

        return results;
    }

    public static List<TerrainPlacementResult> PlanRows(IReadOnlyList<Vector2> closedOutlineLocalXZ, TerrainRowsPlacer placer, int placeableCount, int seed)
    {
        List<TerrainPlacementResult> results = new List<TerrainPlacementResult>();
        if (closedOutlineLocalXZ == null || closedOutlineLocalXZ.Count < 3 || placer == null
            || placer.rowSpacingMetres < MinimumSpacingMetres || placer.alongRowSpacingMetres < MinimumSpacingMetres)
        {
            return results;
        }

        System.Random random = new System.Random(seed);
        float directionDegrees = float.IsNaN(placer.rowDirectionDegrees) ? LongestEdgeDirectionDegrees(closedOutlineLocalXZ) : placer.rowDirectionDegrees;
        float directionRadians = directionDegrees * Mathf.Deg2Rad;
        Vector2 rowDirection = new Vector2(Mathf.Cos(directionRadians), Mathf.Sin(directionRadians));
        Vector2 rowPerpendicular = new Vector2(-rowDirection.y, rowDirection.x);

        float minAlong = float.MaxValue;
        float maxAlong = float.MinValue;
        float minAcross = float.MaxValue;
        float maxAcross = float.MinValue;
        for (int vertexIndex = 0; vertexIndex < closedOutlineLocalXZ.Count; vertexIndex++)
        {
            float along = Vector2.Dot(closedOutlineLocalXZ[vertexIndex], rowDirection);
            float across = Vector2.Dot(closedOutlineLocalXZ[vertexIndex], rowPerpendicular);
            minAlong = Mathf.Min(minAlong, along);
            maxAlong = Mathf.Max(maxAlong, along);
            minAcross = Mathf.Min(minAcross, across);
            maxAcross = Mathf.Max(maxAcross, across);
        }

        int firstRow = Mathf.FloorToInt(minAcross / placer.rowSpacingMetres);
        int lastRow = Mathf.CeilToInt(maxAcross / placer.rowSpacingMetres);
        int firstColumn = Mathf.FloorToInt(minAlong / placer.alongRowSpacingMetres);
        int lastColumn = Mathf.CeilToInt(maxAlong / placer.alongRowSpacingMetres);
        for (int rowIndex = firstRow; rowIndex <= lastRow; rowIndex++)
        {
            for (int columnIndex = firstColumn; columnIndex <= lastColumn; columnIndex++)
            {
                Vector2 gridPoint = rowDirection * (columnIndex * placer.alongRowSpacingMetres) + rowPerpendicular * (rowIndex * placer.rowSpacingMetres);
                if (!IsInsidePolygon(closedOutlineLocalXZ, gridPoint))
                {
                    continue;
                }

                Vector2 jitter = Vector2.zero;
                if (placer.jitterMetres > 0f)
                {
                    jitter = new Vector2((float)(random.NextDouble() * 2.0 - 1.0), (float)(random.NextDouble() * 2.0 - 1.0)) * placer.jitterMetres;
                }

                TerrainPlacementResult result = new TerrainPlacementResult();
                result.placementId = HashId(rowIndex, columnIndex, RowKind);
                result.localXZ = gridPoint + jitter;
                result.yawDegrees = directionDegrees;
                result.scale = 1f;
                result.placeableIndex = PickPlaceableIndex(random, placeableCount);
                results.Add(result);
            }
        }

        return results;
    }

    public static List<TerrainPlacementResult> PlanFill(IReadOnlyList<Vector2> closedOutlineLocalXZ, TerrainFillPlacer placer, IReadOnlyList<float> placeableWeights, int seed)
    {
        List<TerrainPlacementResult> results = new List<TerrainPlacementResult>();
        if (closedOutlineLocalXZ == null || closedOutlineLocalXZ.Count < 3 || placer == null || placeableWeights == null)
        {
            return results;
        }

        float totalWeight = 0f;
        for (int weightIndex = 0; weightIndex < placeableWeights.Count; weightIndex++)
        {
            totalWeight += Mathf.Max(0f, placeableWeights[weightIndex]);
        }

        if (totalWeight <= 0f)
        {
            return results;
        }

        Vector2 boundsMin = closedOutlineLocalXZ[0];
        Vector2 boundsMax = closedOutlineLocalXZ[0];
        for (int vertexIndex = 1; vertexIndex < closedOutlineLocalXZ.Count; vertexIndex++)
        {
            boundsMin = Vector2.Min(boundsMin, closedOutlineLocalXZ[vertexIndex]);
            boundsMax = Vector2.Max(boundsMax, closedOutlineLocalXZ[vertexIndex]);
        }

        float cellSize = Mathf.Max(0.5f, placer.minSpacingMetres / 0.6f);
        int firstCellX = Mathf.FloorToInt(boundsMin.x / cellSize);
        int lastCellX = Mathf.FloorToInt(boundsMax.x / cellSize);
        int firstCellZ = Mathf.FloorToInt(boundsMin.y / cellSize);
        int lastCellZ = Mathf.FloorToInt(boundsMax.y / cellSize);
        long cellCount = (long)(lastCellX - firstCellX + 1) * (lastCellZ - firstCellZ + 1);
        if (cellCount > MaximumFillCellCount)
        {
            return results;
        }

        float acceptChance = Mathf.Min(1f, placer.densityPer100SquareMetres * cellSize * cellSize / 100f);
        bool usesClearings = placer.clearingThreshold01 > 0f && placer.clearingNoiseScaleMetres > 0f;
        // Same seed-derived offset as TerrainAreaRestrictedSampler, so clearings differ per seed.
        uint noiseHash = Unity.Mathematics.math.hash(new Unity.Mathematics.int2(seed, 0x5bd1e995));
        Unity.Mathematics.float2 noiseOffset = new Unity.Mathematics.float2((noiseHash & 0xFFFFu) * 0.01f, ((noiseHash >> 16) & 0xFFFFu) * 0.01f);

        for (int cellX = firstCellX; cellX <= lastCellX; cellX++)
        {
            for (int cellZ = firstCellZ; cellZ <= lastCellZ; cellZ++)
            {
                uint cellHash = MixHash((uint)cellX, (uint)cellZ, (uint)seed, FillCellSalt);
                if (HashToUnit(cellHash) >= acceptChance)
                {
                    continue;
                }

                float jitterX = HashToUnit(MixHash(cellHash, 1u, 0u, FillCellSalt));
                float jitterZ = HashToUnit(MixHash(cellHash, 2u, 0u, FillCellSalt));
                Vector2 point = new Vector2(cellX + 0.2f + 0.6f * jitterX, cellZ + 0.2f + 0.6f * jitterZ) * cellSize;
                if (!IsInsidePolygon(closedOutlineLocalXZ, point))
                {
                    continue;
                }

                if (usesClearings)
                {
                    Unity.Mathematics.float2 noiseCoordinate = new Unity.Mathematics.float2(point.x, point.y) / placer.clearingNoiseScaleMetres + noiseOffset;
                    if (Unity.Mathematics.noise.snoise(noiseCoordinate) * 0.5f + 0.5f < placer.clearingThreshold01)
                    {
                        continue;
                    }
                }

                float pickTarget = HashToUnit(MixHash(cellHash, 3u, 0u, FillCellSalt)) * totalWeight;
                int pickedIndex = -1;
                float accumulated = 0f;
                for (int weightIndex = 0; weightIndex < placeableWeights.Count; weightIndex++)
                {
                    float weight = Mathf.Max(0f, placeableWeights[weightIndex]);
                    if (weight <= 0f)
                    {
                        continue;
                    }

                    pickedIndex = weightIndex;
                    accumulated += weight;
                    if (pickTarget < accumulated)
                    {
                        break;
                    }
                }

                uint placementId = MixHash((uint)cellX, (uint)cellZ, (uint)seed, (uint)pickedIndex + FillCellSalt + 1u) & 0x7FFFFFFFu;
                TerrainPlacementResult result = new TerrainPlacementResult();
                result.placementId = placementId == 0u ? 1u : placementId;
                result.localXZ = point;
                result.yawDegrees = HashToUnit(MixHash(cellHash, 4u, 0u, FillCellSalt)) * 360f;
                result.scale = Mathf.Lerp(placer.scaleRange.x, placer.scaleRange.y, HashToUnit(MixHash(cellHash, 5u, 0u, FillCellSalt)));
                result.placeableIndex = pickedIndex;
                results.Add(result);
            }
        }

        results.Sort((TerrainPlacementResult left, TerrainPlacementResult right) => left.placementId.CompareTo(right.placementId));
        return results;
    }

    public static bool IsOwnedByTile(Vector2 worldXZ, Rect tileRectXZ)
    {
        return worldXZ.x >= tileRectXZ.xMin && worldXZ.x < tileRectXZ.xMax
            && worldXZ.y >= tileRectXZ.yMin && worldXZ.y < tileRectXZ.yMax;
    }

    // Unity yaw: rotation about +Y with 0 facing +Z, so a tangent (x, z) becomes atan2(x, z).
    private static float YawDegreesOf(Vector2 directionXZ)
    {
        return Mathf.Atan2(directionXZ.x, directionXZ.y) * Mathf.Rad2Deg;
    }

    private static int PickPlaceableIndex(System.Random random, int placeableCount)
    {
        return placeableCount <= 1 ? 0 : random.Next(placeableCount);
    }

    private static bool ContainsIndex(IReadOnlyList<int> indices, int wanted)
    {
        if (indices == null)
        {
            return false;
        }

        for (int listIndex = 0; listIndex < indices.Count; listIndex++)
        {
            if (indices[listIndex] == wanted)
            {
                return true;
            }
        }

        return false;
    }

    private static float LongestEdgeDirectionDegrees(IReadOnlyList<Vector2> outline)
    {
        float longestSquared = -1f;
        float directionDegrees = 0f;
        for (int vertexIndex = 0; vertexIndex < outline.Count; vertexIndex++)
        {
            Vector2 edge = outline[(vertexIndex + 1) % outline.Count] - outline[vertexIndex];
            if (edge.sqrMagnitude > longestSquared)
            {
                longestSquared = edge.sqrMagnitude;
                directionDegrees = Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg;
            }
        }

        return directionDegrees;
    }

    private static bool IsInsidePolygon(IReadOnlyList<Vector2> outline, Vector2 point)
    {
        bool inside = false;
        int previousIndex = outline.Count - 1;
        for (int vertexIndex = 0; vertexIndex < outline.Count; vertexIndex++)
        {
            Vector2 current = outline[vertexIndex];
            Vector2 previous = outline[previousIndex];
            bool straddles = (current.y > point.y) != (previous.y > point.y);
            if (straddles && point.x < (previous.x - current.x) * (point.y - current.y) / (previous.y - current.y) + current.x)
            {
                inside = !inside;
            }

            previousIndex = vertexIndex;
        }

        return inside;
    }

    private static uint MixHash(uint first, uint second, uint third, uint fourth)
    {
        unchecked
        {
            uint hash = 2166136261u;
            hash = (hash ^ first) * 16777619u;
            hash = (hash ^ second) * 16777619u;
            hash = (hash ^ third) * 16777619u;
            hash = (hash ^ fourth) * 16777619u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            hash *= 3266489917u;
            hash ^= hash >> 16;
            return hash;
        }
    }

    private static float HashToUnit(uint hash)
    {
        return (hash >> 8) / 16777216f;
    }

    private static uint HashId(int first, int second, uint kind)
    {
        unchecked
        {
            uint hash = 2166136261u;
            hash = (hash ^ (uint)first) * 16777619u;
            hash = (hash ^ (uint)second) * 16777619u;
            hash = (hash ^ kind) * 16777619u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            return hash;
        }
    }
}
