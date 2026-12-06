using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public struct TerrainRailMeshInput
{
    public Vector3[] deckPointsWorld;
    public float bedWidthMetres;
    public float gaugeMetres;
    public float railStripWidthMetres;
    public float sleeperSpacingMetres;
    public float sleeperLengthMetres;
    public float sleeperWidthMetres;
    public TerrainRoadRibbonStyle style;
    public Rect tileRectXZ;
    public Func<float, float, float> groundHeightAt;
}

public static class TerrainRailMeshBuilder
{
    public const float BallastLiftMetres = 0.06f;
    public const float RailStripHeightMetres = 0.1f;
    public const int BedSubmeshIndex = 0;
    public const int SleeperSubmeshIndex = 1;
    public const int RailStripSubmeshIndex = 2;
    public const int SubmeshCount = 3;

    private const float SleeperExtraLiftMetres = 0.01f;
    private const int MaxUInt16Vertices = 65000;
    private const float MinimumSegmentLengthMetres = 1e-5f;

    private static readonly Color32 SleeperColour = new Color32(60, 40, 25, 255);
    private static readonly Color32 RailStripColour = new Color32(150, 150, 155, 255);

    public static Mesh Build(in TerrainRailMeshInput input, Vector3 meshOriginWorld, out int sleeperCount, out int vertexCount)
    {
        sleeperCount = 0;
        vertexCount = 0;

        if (input.deckPointsWorld == null || input.deckPointsWorld.Length < 2)
        {
            return null;
        }

        List<Vector3> vertices = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<Color32> colours = new List<Color32>();
        List<Vector2> primaryUvs = new List<Vector2>();
        List<Vector2> secondaryUvs = new List<Vector2>();
        List<int> bedTriangles = new List<int>();
        List<int> sleeperTriangles = new List<int>();
        List<int> railStripTriangles = new List<int>();

        AppendBedRibbon(input, meshOriginWorld, vertices, normals, colours, primaryUvs, secondaryUvs, bedTriangles);

        int pointCount = input.deckPointsWorld.Length;
        float[] cumulativeArc = new float[pointCount];
        for (int pointIndex = 1; pointIndex < pointCount; pointIndex++)
        {
            cumulativeArc[pointIndex] = cumulativeArc[pointIndex - 1] + PlanDistance(input.deckPointsWorld[pointIndex - 1], input.deckPointsWorld[pointIndex]);
        }
        float totalLength = cumulativeArc[pointCount - 1];

        float railLift = TerrainTileCreator.GroundTopHeight + BallastLiftMetres + RailStripHeightMetres;
        float halfGauge = input.gaugeMetres * 0.5f;
        for (int segmentIndex = 0; segmentIndex < pointCount - 1; segmentIndex++)
        {
            Vector3 segmentStart = input.deckPointsWorld[segmentIndex];
            Vector3 segmentEnd = input.deckPointsWorld[segmentIndex + 1];
            if (!IsOwnedByTile(input.tileRectXZ, segmentStart.x, segmentStart.z))
            {
                continue;
            }
            if (!TryGetPlanDirection(segmentStart, segmentEnd, out Vector2 direction))
            {
                continue;
            }
            Vector2 right = new Vector2(direction.y, -direction.x);
            Vector3 startPosition = new Vector3(segmentStart.x, segmentStart.y + railLift, segmentStart.z);
            Vector3 endPosition = new Vector3(segmentEnd.x, segmentEnd.y + railLift, segmentEnd.z);
            AppendQuad(startPosition, endPosition, right, halfGauge - input.railStripWidthMetres * 0.5f, halfGauge + input.railStripWidthMetres * 0.5f,
                RailStripColour, meshOriginWorld, vertices, normals, colours, primaryUvs, secondaryUvs, railStripTriangles);
            AppendQuad(startPosition, endPosition, right, -halfGauge - input.railStripWidthMetres * 0.5f, -halfGauge + input.railStripWidthMetres * 0.5f,
                RailStripColour, meshOriginWorld, vertices, normals, colours, primaryUvs, secondaryUvs, railStripTriangles);
        }

        if (input.sleeperSpacingMetres > 0f)
        {
            float sleeperLift = TerrainTileCreator.GroundTopHeight + BallastLiftMetres + SleeperExtraLiftMetres;
            int segmentCursor = 0;
            for (int sleeperIndex = 0; ; sleeperIndex++)
            {
                float arc = sleeperIndex * input.sleeperSpacingMetres;
                if (arc >= totalLength && sleeperIndex > 0)
                {
                    break;
                }
                if (sleeperIndex == 0 && totalLength <= 0f)
                {
                    break;
                }

                while (segmentCursor < pointCount - 2 && cumulativeArc[segmentCursor + 1] <= arc)
                {
                    segmentCursor++;
                }
                Vector3 segmentStart = input.deckPointsWorld[segmentCursor];
                Vector3 segmentEnd = input.deckPointsWorld[segmentCursor + 1];
                if (!TryGetPlanDirection(segmentStart, segmentEnd, out Vector2 direction))
                {
                    continue;
                }
                float segmentLength = cumulativeArc[segmentCursor + 1] - cumulativeArc[segmentCursor];
                float fraction = Mathf.Clamp01((arc - cumulativeArc[segmentCursor]) / segmentLength);
                Vector3 centre = Vector3.Lerp(segmentStart, segmentEnd, fraction);
                if (!IsOwnedByTile(input.tileRectXZ, centre.x, centre.z))
                {
                    continue;
                }

                Vector2 right = new Vector2(direction.y, -direction.x);
                float halfAlong = input.sleeperWidthMetres * 0.5f;
                Vector3 backPosition = new Vector3(centre.x - direction.x * halfAlong, centre.y + sleeperLift, centre.z - direction.y * halfAlong);
                Vector3 forwardPosition = new Vector3(centre.x + direction.x * halfAlong, centre.y + sleeperLift, centre.z + direction.y * halfAlong);
                float halfAcross = input.sleeperLengthMetres * 0.5f;
                AppendQuad(backPosition, forwardPosition, right, -halfAcross, halfAcross,
                    SleeperColour, meshOriginWorld, vertices, normals, colours, primaryUvs, secondaryUvs, sleeperTriangles);
                sleeperCount++;
            }
        }

        if (vertices.Count == 0)
        {
            return null;
        }

        Mesh mesh = new Mesh();
        mesh.indexFormat = vertices.Count > MaxUInt16Vertices ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetColors(colours);
        mesh.SetUVs(0, primaryUvs);
        mesh.SetUVs(1, secondaryUvs);
        mesh.subMeshCount = SubmeshCount;
        mesh.SetTriangles(bedTriangles, BedSubmeshIndex);
        mesh.SetTriangles(sleeperTriangles, SleeperSubmeshIndex);
        mesh.SetTriangles(railStripTriangles, RailStripSubmeshIndex);
        mesh.RecalculateBounds();

        vertexCount = vertices.Count;
        return mesh;
    }

    private static void AppendBedRibbon(in TerrainRailMeshInput input, Vector3 meshOriginWorld, List<Vector3> vertices, List<Vector3> normals,
        List<Color32> colours, List<Vector2> primaryUvs, List<Vector2> secondaryUvs, List<int> triangles)
    {
        Vector2[] centreline = new Vector2[input.deckPointsWorld.Length];
        for (int pointIndex = 0; pointIndex < centreline.Length; pointIndex++)
        {
            centreline[pointIndex] = new Vector2(input.deckPointsWorld[pointIndex].x, input.deckPointsWorld[pointIndex].z);
        }

        TerrainRoadRibbonInput ribbonInput = new TerrainRoadRibbonInput
        {
            centrelineXZ = centreline,
            closedLoop = false,
            widthMetres = input.bedWidthMetres,
            style = input.style,
            tileRectXZ = input.tileRectXZ,
            groundHeightAt = input.groundHeightAt,
            crossingAt = null,
            junctionPointsXZ = null
        };

        Mesh bedMesh = TerrainRoadRibbonMeshBuilder.Build(ribbonInput, meshOriginWorld, out int bedVertexCount, out int bedTriangleCount);
        if (bedMesh == null)
        {
            return;
        }

        vertices.AddRange(bedMesh.vertices);
        normals.AddRange(bedMesh.normals);
        colours.AddRange(bedMesh.colors32);
        List<Vector2> bedPrimaryUvs = new List<Vector2>();
        List<Vector2> bedSecondaryUvs = new List<Vector2>();
        bedMesh.GetUVs(0, bedPrimaryUvs);
        bedMesh.GetUVs(1, bedSecondaryUvs);
        primaryUvs.AddRange(bedPrimaryUvs);
        secondaryUvs.AddRange(bedSecondaryUvs);
        triangles.AddRange(bedMesh.GetTriangles(0));
        UnityEngine.Object.DestroyImmediate(bedMesh);
    }

    private static void AppendQuad(Vector3 startPosition, Vector3 endPosition, Vector2 right, float lowerLateralOffset, float upperLateralOffset,
        Color32 colour, Vector3 meshOriginWorld, List<Vector3> vertices, List<Vector3> normals, List<Color32> colours,
        List<Vector2> primaryUvs, List<Vector2> secondaryUvs, List<int> triangles)
    {
        int firstIndex = vertices.Count;
        Vector3 lateralLower = new Vector3(right.x * lowerLateralOffset, 0f, right.y * lowerLateralOffset);
        Vector3 lateralUpper = new Vector3(right.x * upperLateralOffset, 0f, right.y * upperLateralOffset);
        vertices.Add(startPosition + lateralLower - meshOriginWorld);
        vertices.Add(startPosition + lateralUpper - meshOriginWorld);
        vertices.Add(endPosition + lateralLower - meshOriginWorld);
        vertices.Add(endPosition + lateralUpper - meshOriginWorld);
        for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
        {
            normals.Add(Vector3.up);
            colours.Add(colour);
            primaryUvs.Add(Vector2.zero);
            secondaryUvs.Add(new Vector2(0f, 1f));
        }

        // Same corner order as the road ribbon (A, C, B / B, C, D) so the quad faces up.
        triangles.Add(firstIndex);
        triangles.Add(firstIndex + 2);
        triangles.Add(firstIndex + 1);
        triangles.Add(firstIndex + 1);
        triangles.Add(firstIndex + 2);
        triangles.Add(firstIndex + 3);
    }

    private static bool IsOwnedByTile(Rect tileRectXZ, float worldX, float worldZ)
    {
        return tileRectXZ.xMin <= worldX && worldX < tileRectXZ.xMax && tileRectXZ.yMin <= worldZ && worldZ < tileRectXZ.yMax;
    }

    private static float PlanDistance(Vector3 from, Vector3 to)
    {
        return Mathf.Sqrt((to.x - from.x) * (to.x - from.x) + (to.z - from.z) * (to.z - from.z));
    }

    private static bool TryGetPlanDirection(Vector3 from, Vector3 to, out Vector2 direction)
    {
        float length = PlanDistance(from, to);
        if (length < MinimumSegmentLengthMetres)
        {
            direction = Vector2.zero;
            return false;
        }
        direction = new Vector2((to.x - from.x) / length, (to.z - from.z) / length);
        return true;
    }
}
