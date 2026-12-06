using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public struct TerrainRailViaductInput
{
    public Vector3[] deckPointsWorld;
    public List<TerrainViaductSpan> spans;
    public float halfBedWidthMetres;
    public float sideFaceDepthMetres;
    public float pierWidthMetres;
    public Rect tileRectXZ;
    public Func<float, float, float> groundHeightAt;
}

// The deck top is drawn by the road ribbon; this builds only the side faces, underside and piers below it.
public static class TerrainRailViaductMeshBuilder
{
    private static readonly Color32 ConcreteColour = new Color32(95, 90, 85, 255);
    private const float MinimumPierHeightMetres = 0.01f;

    private sealed class ViaductMeshAccumulator
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<Color32> colours = new List<Color32>();
        public readonly List<Vector2> uv0 = new List<Vector2>();
        public readonly List<Vector2> uv1 = new List<Vector2>();
        public readonly List<int> indices = new List<int>();

        // Unity front faces wind so that cross(b - a, c - a) points along the normal.
        public void AddQuad(Vector3 cornerA, Vector3 cornerB, Vector3 cornerC, Vector3 cornerD, Vector3 normal, Vector3 origin)
        {
            int baseIndex = vertices.Count;
            AddVertex(cornerA - origin, normal);
            AddVertex(cornerB - origin, normal);
            AddVertex(cornerC - origin, normal);
            AddVertex(cornerD - origin, normal);
            indices.Add(baseIndex);
            indices.Add(baseIndex + 1);
            indices.Add(baseIndex + 2);
            indices.Add(baseIndex);
            indices.Add(baseIndex + 2);
            indices.Add(baseIndex + 3);
        }

        private void AddVertex(Vector3 position, Vector3 normal)
        {
            vertices.Add(position);
            normals.Add(normal);
            colours.Add(ConcreteColour);
            uv0.Add(new Vector2(0f, 0f));
            uv1.Add(new Vector2(0f, 1f));
        }
    }

    public static Mesh Build(
        in TerrainRailViaductInput input,
        Vector3 meshOriginWorld,
        List<Vector3> pierColliderCentresWorld,
        List<Vector3> pierColliderSizes)
    {
        if (input.deckPointsWorld == null || input.deckPointsWorld.Length < 2 || input.spans == null)
        {
            return null;
        }

        Vector3[] deckPoints = input.deckPointsWorld;
        float[] cumulativeArcMetres = BuildCumulativeArcs(deckPoints);
        ViaductMeshAccumulator accumulator = new ViaductMeshAccumulator();
        float deckLift = TerrainTileCreator.GroundTopHeight;

        for (int spanIndex = 0; spanIndex < input.spans.Count; spanIndex++)
        {
            TerrainViaductSpan span = input.spans[spanIndex];

            for (int pointIndex = 0; pointIndex < deckPoints.Length - 1; pointIndex++)
            {
                float segmentStartArc = cumulativeArcMetres[pointIndex];
                if (segmentStartArc < span.startArcMetres || segmentStartArc >= span.endArcMetres)
                {
                    continue;
                }

                Vector3 startPoint = deckPoints[pointIndex];
                if (!IsInsideHalfOpenRect(input.tileRectXZ, startPoint.x, startPoint.z))
                {
                    continue;
                }

                AddDeckSegment(accumulator, startPoint, deckPoints[pointIndex + 1], input, deckLift, meshOriginWorld);
            }

            if (span.pierBasePositions == null)
            {
                continue;
            }

            for (int pierIndex = 0; pierIndex < span.pierBasePositions.Count; pierIndex++)
            {
                Vector3 pierBase = span.pierBasePositions[pierIndex];
                if (!IsInsideHalfOpenRect(input.tileRectXZ, pierBase.x, pierBase.z))
                {
                    continue;
                }

                AddPier(accumulator, pierBase, deckPoints, cumulativeArcMetres, input, deckLift, meshOriginWorld,
                    pierColliderCentresWorld, pierColliderSizes);
            }
        }

        if (accumulator.vertices.Count == 0)
        {
            return null;
        }

        Mesh mesh = new Mesh();
        mesh.name = "TerrainRailViaduct";
        mesh.indexFormat = accumulator.vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(accumulator.vertices);
        mesh.SetNormals(accumulator.normals);
        mesh.SetColors(accumulator.colours);
        mesh.SetUVs(0, accumulator.uv0);
        mesh.SetUVs(1, accumulator.uv1);
        mesh.SetTriangles(accumulator.indices, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    public static float DeckHeightAtArc(Vector3[] deckPointsWorld, float arcMetres)
    {
        if (deckPointsWorld == null || deckPointsWorld.Length == 0)
        {
            return 0f;
        }

        if (deckPointsWorld.Length == 1)
        {
            return deckPointsWorld[0].y;
        }

        float[] cumulativeArcMetres = BuildCumulativeArcs(deckPointsWorld);
        if (arcMetres <= 0f)
        {
            return deckPointsWorld[0].y;
        }

        int lastIndex = deckPointsWorld.Length - 1;
        if (arcMetres >= cumulativeArcMetres[lastIndex])
        {
            return deckPointsWorld[lastIndex].y;
        }

        for (int pointIndex = 0; pointIndex < lastIndex; pointIndex++)
        {
            if (arcMetres > cumulativeArcMetres[pointIndex + 1])
            {
                continue;
            }

            float segmentLengthMetres = cumulativeArcMetres[pointIndex + 1] - cumulativeArcMetres[pointIndex];
            float blend = segmentLengthMetres > 0f
                ? (arcMetres - cumulativeArcMetres[pointIndex]) / segmentLengthMetres
                : 0f;
            return Mathf.Lerp(deckPointsWorld[pointIndex].y, deckPointsWorld[pointIndex + 1].y, blend);
        }

        return deckPointsWorld[lastIndex].y;
    }

    private static float[] BuildCumulativeArcs(Vector3[] deckPoints)
    {
        float[] cumulativeArcMetres = new float[deckPoints.Length];
        for (int pointIndex = 1; pointIndex < deckPoints.Length; pointIndex++)
        {
            float deltaX = deckPoints[pointIndex].x - deckPoints[pointIndex - 1].x;
            float deltaZ = deckPoints[pointIndex].z - deckPoints[pointIndex - 1].z;
            cumulativeArcMetres[pointIndex] = cumulativeArcMetres[pointIndex - 1]
                + Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
        }
        return cumulativeArcMetres;
    }

    private static bool IsInsideHalfOpenRect(Rect rect, float worldX, float worldZ)
    {
        return rect.xMin <= worldX && worldX < rect.xMax && rect.yMin <= worldZ && worldZ < rect.yMax;
    }

    private static void AddDeckSegment(
        ViaductMeshAccumulator accumulator,
        Vector3 startPoint,
        Vector3 endPoint,
        in TerrainRailViaductInput input,
        float deckLift,
        Vector3 meshOriginWorld)
    {
        float directionX = endPoint.x - startPoint.x;
        float directionZ = endPoint.z - startPoint.z;
        float lengthMetres = Mathf.Sqrt(directionX * directionX + directionZ * directionZ);
        if (lengthMetres < 1e-5f)
        {
            return;
        }

        directionX /= lengthMetres;
        directionZ /= lengthMetres;
        Vector3 leftDirection = new Vector3(-directionZ, 0f, directionX);
        Vector3 leftOffset = leftDirection * input.halfBedWidthMetres;

        float startDeckY = startPoint.y + deckLift;
        float endDeckY = endPoint.y + deckLift;
        float depth = input.sideFaceDepthMetres;

        Vector3 leftTopStart = new Vector3(startPoint.x, startDeckY, startPoint.z) + leftOffset;
        Vector3 leftTopEnd = new Vector3(endPoint.x, endDeckY, endPoint.z) + leftOffset;
        Vector3 rightTopStart = new Vector3(startPoint.x, startDeckY, startPoint.z) - leftOffset;
        Vector3 rightTopEnd = new Vector3(endPoint.x, endDeckY, endPoint.z) - leftOffset;
        Vector3 drop = new Vector3(0f, depth, 0f);

        accumulator.AddQuad(leftTopEnd, leftTopStart, leftTopStart - drop, leftTopEnd - drop, leftDirection, meshOriginWorld);
        accumulator.AddQuad(rightTopStart, rightTopEnd, rightTopEnd - drop, rightTopStart - drop, -leftDirection, meshOriginWorld);
        accumulator.AddQuad(leftTopStart - drop, rightTopStart - drop, rightTopEnd - drop, leftTopEnd - drop, Vector3.down, meshOriginWorld);
    }

    private static void AddPier(
        ViaductMeshAccumulator accumulator,
        Vector3 pierBase,
        Vector3[] deckPoints,
        float[] cumulativeArcMetres,
        in TerrainRailViaductInput input,
        float deckLift,
        Vector3 meshOriginWorld,
        List<Vector3> pierColliderCentresWorld,
        List<Vector3> pierColliderSizes)
    {
        int nearestPointIndex = 0;
        float nearestSquaredDistance = float.MaxValue;
        for (int pointIndex = 0; pointIndex < deckPoints.Length; pointIndex++)
        {
            float deltaX = deckPoints[pointIndex].x - pierBase.x;
            float deltaZ = deckPoints[pointIndex].z - pierBase.z;
            float squaredDistance = deltaX * deltaX + deltaZ * deltaZ;
            if (squaredDistance < nearestSquaredDistance)
            {
                nearestSquaredDistance = squaredDistance;
                nearestPointIndex = pointIndex;
            }
        }

        float deckHeight = DeckHeightAtArc(deckPoints, cumulativeArcMetres[nearestPointIndex]);
        float topY = deckHeight + deckLift - input.sideFaceDepthMetres;
        float bottomY = input.groundHeightAt(pierBase.x, pierBase.z) + deckLift;
        float heightMetres = topY - bottomY;
        if (heightMetres < MinimumPierHeightMetres)
        {
            return;
        }

        float halfWidth = input.pierWidthMetres * 0.5f;
        Vector3[] topCorners = new Vector3[4];
        Vector3[] bottomCorners = new Vector3[4];
        // Counter-clockwise seen from above, so each edge's outward side is its right.
        float[] cornerSignX = { -1f, 1f, 1f, -1f };
        float[] cornerSignZ = { -1f, -1f, 1f, 1f };
        for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
        {
            float cornerX = pierBase.x + cornerSignX[cornerIndex] * halfWidth;
            float cornerZ = pierBase.z + cornerSignZ[cornerIndex] * halfWidth;
            topCorners[cornerIndex] = new Vector3(cornerX, topY, cornerZ);
            bottomCorners[cornerIndex] = new Vector3(cornerX, bottomY, cornerZ);
        }

        for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
        {
            int nextIndex = (cornerIndex + 1) % 4;
            Vector3 edge = topCorners[nextIndex] - topCorners[cornerIndex];
            Vector3 outward = new Vector3(edge.z, 0f, -edge.x).normalized;
            accumulator.AddQuad(
                topCorners[cornerIndex], topCorners[nextIndex],
                bottomCorners[nextIndex], bottomCorners[cornerIndex],
                outward, meshOriginWorld);
        }

        if (pierColliderCentresWorld != null)
        {
            pierColliderCentresWorld.Add(new Vector3(pierBase.x, (topY + bottomY) * 0.5f, pierBase.z));
        }

        if (pierColliderSizes != null)
        {
            pierColliderSizes.Add(new Vector3(input.pierWidthMetres, heightMetres, input.pierWidthMetres));
        }
    }
}
