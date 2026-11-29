#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class TerrainSurfaceTileBuild
{
    public Mesh tileMesh;
    // Every wall; tall ones fenced above the rim.
    public Mesh tallWallColliderMesh;
    public float[] surfaceOffsetMetres;
    public List<TerrainSurfaceWallEdge> wallEdges;
    public int splitCellCount;
    public int wallQuadCount;
    public int groundTriangleCount;
    public int crackCatcherTriangleCount;
}

// Pure mesh generation for one tile of the movable-cliff surface field; no scene or AssetDatabase access.
public static class TerrainSurfaceTileMeshBuilder
{
    public const float TallWallMinimumJumpMetres = 1.5f;
    public const float RimFenceMetres = 1.2f;
    public const float SideNudgeMetres = 0.001f;
    public const float EndAlongNudgeMetres = 0.006f;
    public const float CrackCatcherDropMetres = 0.05f;
    public const float WallOverlapMetres = 0.08f;

    private const int CellsPerSide = 100;
    private const int GridVerticesPerSide = 101;
    // The shift must stay well under SideNudgeMetres: the field is not shifted, so a 2 mm shift put both wall samples on one side of a grid-aligned outline and dropped the wall.
    private const float SeamDetectDistanceMetres = 1e-4f;
    private const float SeamShiftMetres = 2e-4f;
    private const float MinimumPieceLengthMetres = 1e-4f;
    private const float MaxEdgeToleranceMetres = 1e-4f;
    private const float NormalProbeMetres = 0.5f;
    private const float BorderPointToleranceMetres = 1e-5f;

    // uv2 wall distances (foot x, rim y) clamp here; 3.0 metres means no wall is in reach. The shader contact shadow still fades over 1.5 m.
    private const float WallDistanceReachMetres = 3.0f;
    private const float ContactShadowHeightToleranceMetres = 0.25f;

    private struct WallFootSegment
    {
        public float2 start;
        public float2 end;
        public float2 lowerNormal;
        public float footHeightMetres;
        public float rimHeightMetres;
    }

    private sealed class BuildContext
    {
        public TerrainTileData data;
        public TerrainSurfaceField field;
        public float verticalOffsetMetres;
        public float2 tileMin;
        public float2 tileMax;
        public float2 tileRootWorld;
        public List<Vector3> positions = new List<Vector3>(25000);
        public List<Vector3> normals = new List<Vector3>(25000);
        public List<Vector2> uvs = new List<Vector2>(25000);
        public List<Vector2> uvs1 = new List<Vector2>(25000);
        public List<Vector2> uvs2 = new List<Vector2>(25000);
        public List<bool> vertexIsWall = new List<bool>(25000);
        public List<int> wallVertexIndices = new List<int>(2048);
        public List<Vector2> wallLowerDirections = new List<Vector2>(2048);
        public List<float> wallFootOutwardMetres = new List<float>(2048);
        public List<float> wallLeanDegrees = new List<float>(2048);
        public List<WallFootSegment> wallFootSegments = new List<WallFootSegment>(256);
        public List<TerrainSurfaceWallEdge> wallEdges = new List<TerrainSurfaceWallEdge>(256);
        public List<int> groundIndices =new List<int>(60000);
        public List<int> wallIndices = new List<int>(1024);
        public List<Vector3> colliderPositions = new List<Vector3>(256);
        public List<int> colliderIndices = new List<int>(512);
        public int[] gridVertexIndices;
        public int splitCellCount;
        public int wallQuadCount;
        public int groundTriangleCount;
        public int crackCatcherTriangleCount;
        public float lowestOffsetInCellMetres;
    }

    public static TerrainSurfaceTileBuild Build(TerrainTileData data, TerrainSurfaceField field, float verticalOffsetMetres)
    {
        BuildContext context = new BuildContext();
        context.data = data;
        context.field = field;
        context.verticalOffsetMetres = verticalOffsetMetres;
        Vector2 minCorner = data.WorldMinCorner();
        context.tileMin = new float2(minCorner.x, minCorner.y);
        context.tileMax = context.tileMin + new float2(TerrainTileData.TileSizeMetres, TerrainTileData.TileSizeMetres);
        context.tileRootWorld = new float2(data.coordinate.x * TerrainTileData.TileSizeMetres, data.coordinate.y * TerrainTileData.TileSizeMetres);
        context.gridVertexIndices = new int[GridVerticesPerSide * GridVerticesPerSide];
        for (int index = 0; index < context.gridVertexIndices.Length; index++)
            context.gridVertexIndices[index] = -1;

        List<float4>[] buckets = BucketEdges(context);
        Dictionary<int, List<float2>> horizontalEdgePoints = new Dictionary<int, List<float2>>();
        Dictionary<int, List<float2>> verticalEdgePoints = new Dictionary<int, List<float2>>();
        CollectBorderPoints(context, buckets, horizontalEdgePoints, verticalEdgePoints);
        for (int cellZ = 0; cellZ < CellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < CellsPerSide; cellX++)
            {
                List<float4> bucket = buckets[cellZ * CellsPerSide + cellX];
                if (bucket == null || bucket.Count == 0)
                {
                    if (!TryEmitCellWithBorderPoints(context, cellX, cellZ, horizontalEdgePoints, verticalEdgePoints))
                        EmitEmptyCell(context, cellX, cellZ);
                    continue;
                }
                context.splitCellCount++;
                EmitSplitCell(context, cellX, cellZ, bucket);
                EmitWalls(context, bucket);
            }
        }

        ApplyFaceLean(context.positions, context.normals, context.wallVertexIndices, context.wallLowerDirections, context.wallFootOutwardMetres, context.wallLeanDegrees);
        MakeWallAlongUvContinuousAcrossMinorCreases(context.positions, context.normals, context.uvs, context.wallVertexIndices);
        SmoothMinorWallCreaseNormals(context.positions, context.normals, context.wallVertexIndices);
        FillGroundContactShadowDistances(context);
        TerrainSurfaceTileBuild result = new TerrainSurfaceTileBuild();
        result.tileMesh = CreateTileMesh(context);
        result.tallWallColliderMesh = CreateColliderMesh(context);
        result.surfaceOffsetMetres = SampleSurfaceOffsets(context);
        result.wallEdges = context.wallEdges;
        result.splitCellCount = context.splitCellCount;
        result.wallQuadCount = context.wallQuadCount;
        result.groundTriangleCount = context.groundTriangleCount;
        result.crackCatcherTriangleCount = context.crackCatcherTriangleCount;
        return result;
    }

    private static List<float4>[] BucketEdges(BuildContext context)
    {
        List<float4>[] buckets = new List<float4>[CellsPerSide * CellsPerSide];
        TerrainSurfaceField field = context.field;
        for (int plateauIndex = 0; plateauIndex < field.PlateauCount; plateauIndex++)
        {
            if (!field.IsPlateauActive(plateauIndex)) continue;
            IReadOnlyList<float2> outline = field.ResolvedOutline(plateauIndex);
            int pointCount = outline.Count;
            for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
                AddEdge(context, buckets, outline[pointIndex], outline[(pointIndex + 1) % pointCount]);
        }

        float2[] corners = new float2[4];
        for (int rampIndex = 0; rampIndex < field.RampCount; rampIndex++)
        {
            field.GetRampFootprintCorners(rampIndex, corners);
            for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
                AddEdge(context, buckets, corners[cornerIndex], corners[(cornerIndex + 1) % 4]);
        }
        return buckets;
    }

    // Decided from world coordinates so both tiles sharing a seam move a vertex the same way.
    private static float ShiftOffIntegerLine(float worldCoordinate)
    {
        float nearestLine = math.round(worldCoordinate);
        return math.abs(worldCoordinate - nearestLine) < SeamDetectDistanceMetres ? worldCoordinate + SeamShiftMetres : worldCoordinate;
    }

    private static void AddEdge(BuildContext context, List<float4>[] buckets, float2 rawStart, float2 rawEnd)
    {
        float2 start = new float2(ShiftOffIntegerLine(rawStart.x), ShiftOffIntegerLine(rawStart.y));
        float2 end = new float2(ShiftOffIntegerLine(rawEnd.x), ShiftOffIntegerLine(rawEnd.y));
        float2 boundsMin = math.min(start, end);
        float2 boundsMax = math.max(start, end);
        if (boundsMax.x < context.tileMin.x || boundsMax.y < context.tileMin.y) return;
        if (boundsMin.x > context.tileMax.x || boundsMin.y > context.tileMax.y) return;

        int firstCellX = math.clamp((int)math.floor(boundsMin.x - context.tileMin.x), 0, CellsPerSide - 1);
        int lastCellX = math.clamp((int)math.floor(boundsMax.x - context.tileMin.x), 0, CellsPerSide - 1);
        int firstCellZ = math.clamp((int)math.floor(boundsMin.y - context.tileMin.y), 0, CellsPerSide - 1);
        int lastCellZ = math.clamp((int)math.floor(boundsMax.y - context.tileMin.y), 0, CellsPerSide - 1);
        for (int cellZ = firstCellZ; cellZ <= lastCellZ; cellZ++)
        {
            for (int cellX = firstCellX; cellX <= lastCellX; cellX++)
            {
                float2 cellMin = context.tileMin + new float2(cellX, cellZ);
                float2 cellMax = cellMin + new float2(1f, 1f);
                if (!TerrainCellArrangement.ClipSegmentToRect(start, end, cellMin, cellMax, out float2 clippedStart, out float2 clippedEnd)) continue;
                if (math.length(clippedEnd - clippedStart) < MinimumPieceLengthMetres) continue;
                int bucketIndex = cellZ * CellsPerSide + cellX;
                if (buckets[bucketIndex] == null) buckets[bucketIndex] = new List<float4>(4);
                buckets[bucketIndex].Add(new float4(clippedStart, clippedEnd));
            }
        }
    }

    private static Vector3 BaseTerrainNormal(TerrainTileData data, float2 world)
    {
        float slopeX = (data.SampleBilinear(world.x + NormalProbeMetres, world.y) - data.SampleBilinear(world.x - NormalProbeMetres, world.y)) / (2f * NormalProbeMetres);
        float slopeZ = (data.SampleBilinear(world.x, world.y + NormalProbeMetres) - data.SampleBilinear(world.x, world.y - NormalProbeMetres)) / (2f * NormalProbeMetres);
        return new Vector3(-slopeX, 1f, -slopeZ).normalized;
    }

    private static float2 NudgeToward(float2 point, float2 target)
    {
        float2 toward = target - point;
        float distance = math.length(toward);
        return distance > 1e-9f ? point + toward / distance * SideNudgeMetres : point;
    }

    // The nudge only picks a side at a wall; on continuous (ramp) ground the exact value keeps shared vertices identical.
    private static float OffsetOnSide(TerrainSurfaceField field, float2 exactPoint, float2 nudgedPoint)
    {
        float nudgedOffset = field.OffsetAt(nudgedPoint);
        float exactOffset = field.OffsetAt(exactPoint);
        return math.abs(nudgedOffset - exactOffset) < TerrainSurfaceField.WallThresholdMetres ? exactOffset : nudgedOffset;
    }

    private static int AddVertex(BuildContext context, float2 world, float heightMetres, Vector3 normal)
    {
        int vertexIndex = context.positions.Count;
        context.positions.Add(new Vector3(world.x - context.tileRootWorld.x, heightMetres, world.y - context.tileRootWorld.y));
        context.normals.Add(normal);
        context.uvs.Add(new Vector2(world.x / TerrainTileData.TileSizeMetres, world.y / TerrainTileData.TileSizeMetres));
        context.uvs1.Add(Vector2.zero);
        context.uvs2.Add(new Vector2(WallDistanceReachMetres, WallDistanceReachMetres));
        context.vertexIsWall.Add(false);
        return vertexIndex;
    }

    private static int GetGridVertex(BuildContext context, int gridX, int gridZ, float2 cellCentreWorld)
    {
        int gridKey = gridZ * GridVerticesPerSide + gridX;
        int existing = context.gridVertexIndices[gridKey];
        if (existing >= 0) return existing;

        float2 world = context.tileMin + new float2(gridX, gridZ);
        float2 probe = NudgeToward(world, cellCentreWorld);
        float heightMetres = context.data.HeightAt(gridX, gridZ) + context.verticalOffsetMetres + OffsetOnSide(context.field, world, probe);
        int vertexIndex = AddVertex(context, world, heightMetres, BaseTerrainNormal(context.data, world));
        context.gridVertexIndices[gridKey] = vertexIndex;
        return vertexIndex;
    }

    private static void EmitEmptyCell(BuildContext context, int cellX, int cellZ)
    {
        float2 centre = context.tileMin + new float2(cellX + 0.5f, cellZ + 0.5f);
        int corner = GetGridVertex(context, cellX, cellZ, centre);
        int above = GetGridVertex(context, cellX, cellZ + 1, centre);
        int right = GetGridVertex(context, cellX + 1, cellZ, centre);
        int aboveRight = GetGridVertex(context, cellX + 1, cellZ + 1, centre);
        context.groundIndices.Add(corner);
        context.groundIndices.Add(above);
        context.groundIndices.Add(right);
        context.groundIndices.Add(right);
        context.groundIndices.Add(above);
        context.groundIndices.Add(aboveRight);
        context.groundTriangleCount += 2;
    }

    private static void EmitSplitCell(BuildContext context, int cellX, int cellZ, List<float4> bucket)
    {
        float2 cellMin = context.tileMin + new float2(cellX, cellZ);
        float2 cellMax = cellMin + new float2(1f, 1f);
        List<List<float2>> pieces = TerrainCellArrangement.SplitCell(cellMin, cellMax, bucket);
        context.lowestOffsetInCellMetres = float.MaxValue;
        for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
        {
            EmitPolygon(context, pieces[pieceIndex]);
        }
        EmitCrackCatcher(context, cellMin);
    }

    // It sits under every piece in the cell, so a sub-pixel crack shows ground instead of the empty plateau interior.
    private static void EmitCrackCatcher(BuildContext context, float2 cellMin)
    {
        if (context.lowestOffsetInCellMetres == float.MaxValue) return;
        float2 lowerLeft = cellMin;
        float2 upperLeft = cellMin + new float2(0f, 1f);
        float2 lowerRight = cellMin + new float2(1f, 0f);
        float2 upperRight = cellMin + new float2(1f, 1f);
        int lowerLeftIndex = AddCrackCatcherVertex(context, lowerLeft);
        int upperLeftIndex = AddCrackCatcherVertex(context, upperLeft);
        int lowerRightIndex = AddCrackCatcherVertex(context, lowerRight);
        int upperRightIndex = AddCrackCatcherVertex(context, upperRight);
        context.groundIndices.Add(lowerLeftIndex);
        context.groundIndices.Add(upperLeftIndex);
        context.groundIndices.Add(lowerRightIndex);
        context.groundIndices.Add(lowerRightIndex);
        context.groundIndices.Add(upperLeftIndex);
        context.groundIndices.Add(upperRightIndex);
        context.crackCatcherTriangleCount += 2;
    }

    private static int AddCrackCatcherVertex(BuildContext context, float2 world)
    {
        float heightMetres = context.data.SampleBilinear(world.x, world.y) + context.verticalOffsetMetres
            + context.lowestOffsetInCellMetres - CrackCatcherDropMetres;
        return AddVertex(context, world, heightMetres, BaseTerrainNormal(context.data, world));
    }

    private static void EmitPolygon(BuildContext context, List<float2> piece)
    {
        List<int> triangleCorners = TerrainCellArrangement.TriangulateSimplePolygon(piece);
        for (int cornerIndex = 0; cornerIndex + 2 < triangleCorners.Count; cornerIndex += 3)
        {
            AddGroundTriangle(context, piece[triangleCorners[cornerIndex]], piece[triangleCorners[cornerIndex + 1]], piece[triangleCorners[cornerIndex + 2]]);
        }
    }

    // Split cells put vertices on their borders; an unsplit neighbour must carry the same vertices or rasterisation cracks open (T-junction).
    private static void CollectBorderPoints(BuildContext context, List<float4>[] buckets, Dictionary<int, List<float2>> horizontalEdgePoints, Dictionary<int, List<float2>> verticalEdgePoints)
    {
        for (int cellZ = 0; cellZ < CellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < CellsPerSide; cellX++)
            {
                List<float4> bucket = buckets[cellZ * CellsPerSide + cellX];
                if (bucket == null) continue;
                float2 cellMin = context.tileMin + new float2(cellX, cellZ);
                float2 cellMax = cellMin + new float2(1f, 1f);
                for (int segmentIndex = 0; segmentIndex < bucket.Count; segmentIndex++)
                {
                    RegisterBorderPoint(bucket[segmentIndex].xy, cellX, cellZ, cellMin, cellMax, horizontalEdgePoints, verticalEdgePoints);
                    RegisterBorderPoint(bucket[segmentIndex].zw, cellX, cellZ, cellMin, cellMax, horizontalEdgePoints, verticalEdgePoints);
                }
            }
        }
    }

    private static void RegisterBorderPoint(float2 point, int cellX, int cellZ, float2 cellMin, float2 cellMax, Dictionary<int, List<float2>> horizontalEdgePoints, Dictionary<int, List<float2>> verticalEdgePoints)
    {
        if (math.abs(point.y - cellMin.y) < BorderPointToleranceMetres) AddEdgePoint(horizontalEdgePoints, cellZ * CellsPerSide + cellX, point);
        if (math.abs(point.y - cellMax.y) < BorderPointToleranceMetres) AddEdgePoint(horizontalEdgePoints, (cellZ + 1) * CellsPerSide + cellX, point);
        if (math.abs(point.x - cellMin.x) < BorderPointToleranceMetres) AddEdgePoint(verticalEdgePoints, cellZ * GridVerticesPerSide + cellX, point);
        if (math.abs(point.x - cellMax.x) < BorderPointToleranceMetres) AddEdgePoint(verticalEdgePoints, cellZ * GridVerticesPerSide + cellX + 1, point);
    }

    private static void AddEdgePoint(Dictionary<int, List<float2>> edgePoints, int edgeKey, float2 point)
    {
        if (!edgePoints.TryGetValue(edgeKey, out List<float2> points))
        {
            points = new List<float2>(2);
            edgePoints.Add(edgeKey, points);
        }
        points.Add(point);
    }

    private static bool TryEmitCellWithBorderPoints(BuildContext context, int cellX, int cellZ, Dictionary<int, List<float2>> horizontalEdgePoints, Dictionary<int, List<float2>> verticalEdgePoints)
    {
        bool hasBottom = horizontalEdgePoints.TryGetValue(cellZ * CellsPerSide + cellX, out List<float2> bottomPoints);
        bool hasTop = horizontalEdgePoints.TryGetValue((cellZ + 1) * CellsPerSide + cellX, out List<float2> topPoints);
        bool hasLeft = verticalEdgePoints.TryGetValue(cellZ * GridVerticesPerSide + cellX, out List<float2> leftPoints);
        bool hasRight = verticalEdgePoints.TryGetValue(cellZ * GridVerticesPerSide + cellX + 1, out List<float2> rightPoints);
        if (!hasBottom && !hasTop && !hasLeft && !hasRight) return false;

        float2 cellMin = context.tileMin + new float2(cellX, cellZ);
        float2 cellMax = cellMin + new float2(1f, 1f);
        List<float2> polygon = new List<float2>(8);
        // Counter-clockwise: bottom left to right, right bottom to top, top right to left, left top to bottom.
        AppendEdgeRun(polygon, new float2(cellMin.x, cellMin.y), bottomPoints, true, true);
        AppendEdgeRun(polygon, new float2(cellMax.x, cellMin.y), rightPoints, false, true);
        AppendEdgeRun(polygon, new float2(cellMax.x, cellMax.y), topPoints, true, false);
        AppendEdgeRun(polygon, new float2(cellMin.x, cellMax.y), leftPoints, false, false);
        context.lowestOffsetInCellMetres = float.MaxValue;
        EmitPolygon(context, polygon);
        EmitCrackCatcher(context, cellMin);
        return true;
    }

    private static void AppendEdgeRun(List<float2> polygon, float2 startCorner, List<float2> edgePoints, bool alongX, bool ascending)
    {
        polygon.Add(startCorner);
        if (edgePoints == null) return;
        List<float2> sorted = new List<float2>(edgePoints);
        sorted.Sort((float2 first, float2 second) =>
        {
            float firstKey = alongX ? first.x : first.y;
            float secondKey = alongX ? second.x : second.y;
            return ascending ? firstKey.CompareTo(secondKey) : secondKey.CompareTo(firstKey);
        });
        for (int pointIndex = 0; pointIndex < sorted.Count; pointIndex++)
        {
            float2 point = sorted[pointIndex];
            if (math.length(point - polygon[polygon.Count - 1]) < BorderPointToleranceMetres) continue;
            if (math.length(point - polygon[0]) < BorderPointToleranceMetres) continue;
            polygon.Add(point);
        }
    }

    private static void AddGroundTriangle(BuildContext context, float2 first, float2 second, float2 third)
    {
        // Same winding as TerrainMeshBuilder: (x,z) -> (x,z+1) -> (x+1,z) faces up.
        float windingCross = (second.y - first.y) * (third.x - first.x) - (second.x - first.x) * (third.y - first.y);
        if (math.abs(windingCross) < 1e-12f) return;
        if (windingCross < 0f)
        {
            float2 swap = second;
            second = third;
            third = swap;
        }

        float2 centroid = (first + second + third) / 3f;
        bool onRamp = context.field.Sample(centroid).onRamp;
        float2[] corners = { first, second, third };
        float[] heights = new float[3];
        for (int cornerIndex = 0; cornerIndex < 3; cornerIndex++)
        {
            float2 probe = NudgeToward(corners[cornerIndex], centroid);
            float cornerOffset = OffsetOnSide(context.field, corners[cornerIndex], probe);
            context.lowestOffsetInCellMetres = math.min(context.lowestOffsetInCellMetres, cornerOffset);
            heights[cornerIndex] = context.data.SampleBilinear(corners[cornerIndex].x, corners[cornerIndex].y)
                + context.verticalOffsetMetres + cornerOffset;
        }

        Vector3[] normals = new Vector3[3];
        for (int cornerIndex = 0; cornerIndex < 3; cornerIndex++)
            normals[cornerIndex] = BaseTerrainNormal(context.data, corners[cornerIndex]);
        if (onRamp)
        {
            Vector3 firstPoint = new Vector3(first.x, heights[0], first.y);
            Vector3 secondPoint = new Vector3(second.x, heights[1], second.y);
            Vector3 thirdPoint = new Vector3(third.x, heights[2], third.y);
            Vector3 faceNormal = Vector3.Cross(secondPoint - firstPoint, thirdPoint - firstPoint).normalized;
            if (faceNormal.y < 0f) faceNormal = -faceNormal;
            normals[0] = faceNormal;
            normals[1] = faceNormal;
            normals[2] = faceNormal;
        }

        for (int cornerIndex = 0; cornerIndex < 3; cornerIndex++)
            context.groundIndices.Add(AddVertex(context, corners[cornerIndex], heights[cornerIndex], normals[cornerIndex]));
        context.groundTriangleCount++;
    }

    private static bool LiesOnTileMaxEdge(BuildContext context, float2 start, float2 end)
    {
        bool onMaxX = math.abs(start.x - context.tileMax.x) < MaxEdgeToleranceMetres && math.abs(end.x - context.tileMax.x) < MaxEdgeToleranceMetres;
        bool onMaxZ = math.abs(start.y - context.tileMax.y) < MaxEdgeToleranceMetres && math.abs(end.y - context.tileMax.y) < MaxEdgeToleranceMetres;
        return onMaxX || onMaxZ;
    }

    private static void EmitWalls(BuildContext context, List<float4> bucket)
    {
        List<float> splitParameters = new List<float>();
        for (int pieceIndex = 0; pieceIndex < bucket.Count; pieceIndex++)
        {
            float2 start = bucket[pieceIndex].xy;
            float2 end = bucket[pieceIndex].zw;
            float length = math.length(end - start);
            if (length < MinimumPieceLengthMetres) continue;

            // A ramp footprint can cover only part of a piece; the midpoint test below would then skip or keep all of it.
            splitParameters.Clear();
            for (int otherIndex = 0; otherIndex < bucket.Count; otherIndex++)
            {
                if (otherIndex == pieceIndex) continue;
                if (TrySegmentIntersectionParameter(start, end, bucket[otherIndex].xy, bucket[otherIndex].zw, out float parameterOnPiece))
                    splitParameters.Add(parameterOnPiece);
            }
            splitParameters.Sort();

            float minimumParameterGap = MinimumPieceLengthMetres / length;
            float previousParameter = 0f;
            for (int splitIndex = 0; splitIndex < splitParameters.Count; splitIndex++)
            {
                float splitParameter = splitParameters[splitIndex];
                if (splitParameter - previousParameter < minimumParameterGap || 1f - splitParameter < minimumParameterGap) continue;
                EmitWallPiece(context, math.lerp(start, end, previousParameter), math.lerp(start, end, splitParameter));
                previousParameter = splitParameter;
            }
            EmitWallPiece(context, math.lerp(start, end, previousParameter), end);
        }
    }

    private static bool TrySegmentIntersectionParameter(float2 aStart, float2 aEnd, float2 bStart, float2 bEnd, out float tOnA)
    {
        tOnA = 0f;
        float2 aDelta = aEnd - aStart;
        float2 bDelta = bEnd - bStart;
        float denominator = aDelta.x * bDelta.y - aDelta.y * bDelta.x;
        if (math.abs(denominator) < 1e-9f) return false;
        float2 offset = bStart - aStart;
        float parameterOnA = (offset.x * bDelta.y - offset.y * bDelta.x) / denominator;
        float parameterOnB = (offset.x * aDelta.y - offset.y * aDelta.x) / denominator;
        const float endpointEpsilon = 1e-5f;
        if (parameterOnA <= endpointEpsilon || parameterOnA >= 1f - endpointEpsilon) return false;
        if (parameterOnB <= endpointEpsilon || parameterOnB >= 1f - endpointEpsilon) return false;
        tOnA = parameterOnA;
        return true;
    }

    private static void EmitWallPiece(BuildContext context, float2 start, float2 end)
    {
        TerrainSurfaceField field = context.field;
        {
            float2 delta = end - start;
            float length = math.length(delta);
            if (length < MinimumPieceLengthMetres) return;
            if (LiesOnTileMaxEdge(context, start, end)) return;

            float2 direction = delta / length;
            float2 left = new float2(-direction.y, direction.x);
            float2 midpoint = (start + end) * 0.5f;
            float midpointLeftOffset = field.OffsetAt(midpoint + left * SideNudgeMetres);
            float midpointRightOffset = field.OffsetAt(midpoint - left * SideNudgeMetres);
            float jumpMetres = math.abs(midpointLeftOffset - midpointRightOffset);
            if (jumpMetres <= TerrainSurfaceField.WallThresholdMetres) return;

            bool lowerSideIsLeft = midpointLeftOffset < midpointRightOffset;
            float2 lowerDirection = lowerSideIsLeft ? left : -left;
            Vector3 wallNormal = new Vector3(lowerDirection.x, 0f, lowerDirection.y);

            float startBaseHeight = context.data.SampleBilinear(start.x, start.y) + context.verticalOffsetMetres;
            float endBaseHeight = context.data.SampleBilinear(end.x, end.y) + context.verticalOffsetMetres;
            // At an acute outline corner a sideways nudge from the vertex leaves the polygon on both sides, the jump reads 0
            // and the wall pinches to a triangle (a slit hole). Stepping along the piece first keeps the sample in the wedge.
            float alongNudgeMetres = math.min(EndAlongNudgeMetres, length * 0.25f);
            float2 startSample = start + direction * alongNudgeMetres;
            float2 endSample = end - direction * alongNudgeMetres;
            float startLowerOffset = OffsetOnSide(field, start, startSample + lowerDirection * SideNudgeMetres);
            float startUpperOffset = OffsetOnSide(field, start, startSample - lowerDirection * SideNudgeMetres);
            float endLowerOffset = OffsetOnSide(field, end, endSample + lowerDirection * SideNudgeMetres);
            float endUpperOffset = OffsetOnSide(field, end, endSample - lowerDirection * SideNudgeMetres);
            // The wall edge is straight but the ground edge follows bilinear base terrain inside the cell; the overlap hides the sliver between them.
            float startBottom = startBaseHeight + startLowerOffset - WallOverlapMetres;
            float startTop = startBaseHeight + math.max(startUpperOffset, startLowerOffset) + WallOverlapMetres;
            float endBottom = endBaseHeight + endLowerOffset - WallOverlapMetres;
            float endTop = endBaseHeight + math.max(endUpperOffset, endLowerOffset) + WallOverlapMetres;

            float startAlong = math.dot(start, direction);
            float endAlong = math.dot(end, direction);
            int firstVertex = context.positions.Count;
            float startWallHeight = startTop - startBottom;
            float endWallHeight = endTop - endBottom;
            // A pit's wall belongs to the pit, which is the lower side; otherwise the upper plateau owns it.
            int upperPlateauIndex = field.Sample(midpoint - lowerDirection * SideNudgeMetres).topPlateauIndex;
            int lowerPlateauIndex = field.Sample(midpoint + lowerDirection * SideNudgeMetres).topPlateauIndex;
            int owningPlateauIndex = upperPlateauIndex >= 0 && upperPlateauIndex != lowerPlateauIndex ? upperPlateauIndex : lowerPlateauIndex;
            float leanDegrees = math.clamp(field.FaceLeanDegrees(owningPlateauIndex), 0f, MaxFaceLeanDegrees);
            float leanTangent = math.tan(math.radians(leanDegrees));
            float startFootOutwardMetres = math.max(0f, startWallHeight - 2f * WallOverlapMetres) * leanTangent;
            float endFootOutwardMetres = math.max(0f, endWallHeight - 2f * WallOverlapMetres) * leanTangent;
            AddWallVertex(context, start, startBottom, wallNormal, startAlong, 0f, startWallHeight, lowerDirection, startFootOutwardMetres, leanDegrees);
            AddWallVertex(context, end, endBottom, wallNormal, endAlong, 0f, endWallHeight, lowerDirection, endFootOutwardMetres, leanDegrees);
            AddWallVertex(context, end, endTop, wallNormal, endAlong, endWallHeight, endWallHeight, lowerDirection, 0f, leanDegrees);
            AddWallVertex(context, start, startTop, wallNormal, startAlong, startWallHeight, startWallHeight, lowerDirection, 0f, leanDegrees);
            WallFootSegment footSegment = new WallFootSegment();
            footSegment.start = start + lowerDirection * startFootOutwardMetres;
            footSegment.end = end + lowerDirection * endFootOutwardMetres;
            footSegment.lowerNormal = lowerDirection;
            footSegment.footHeightMetres = math.max(startBottom, endBottom);
            footSegment.rimHeightMetres = math.max(startTop, endTop) - WallOverlapMetres;
            context.wallFootSegments.Add(footSegment);
            TerrainSurfaceWallEdge wallEdge = new TerrainSurfaceWallEdge();
            wallEdge.start = start;
            wallEdge.end = end;
            wallEdge.lowerNormal = lowerDirection;
            wallEdge.footOutwardMetres = (startFootOutwardMetres + endFootOutwardMetres) * 0.5f;
            wallEdge.footHeightMetres = (startBottom + endBottom) * 0.5f + WallOverlapMetres;
            wallEdge.rimHeightMetres = (startTop + endTop) * 0.5f - WallOverlapMetres;
            context.wallEdges.Add(wallEdge);
            AddQuadIndices(context.wallIndices, firstVertex, lowerSideIsLeft);
            context.wallQuadCount++;

            float rimFenceHeight = jumpMetres >= TallWallMinimumJumpMetres ? RimFenceMetres : 0f;
            int colliderFirstVertex = context.colliderPositions.Count;
            context.colliderPositions.Add(LocalPosition(context, start, startBottom));
            context.colliderPositions.Add(LocalPosition(context, end, endBottom));
            context.colliderPositions.Add(LocalPosition(context, end, endTop + rimFenceHeight));
            context.colliderPositions.Add(LocalPosition(context, start, startTop + rimFenceHeight));
            AddQuadIndices(context.colliderIndices, colliderFirstVertex, true);
            AddQuadIndices(context.colliderIndices, colliderFirstVertex, false);
        }
    }

    private static Vector3 LocalPosition(BuildContext context, float2 world, float heightMetres)
    {
        return new Vector3(world.x - context.tileRootWorld.x, heightMetres, world.y - context.tileRootWorld.y);
    }

    private static void AddWallVertex(BuildContext context, float2 world, float heightMetres, Vector3 normal, float alongMetres, float heightAboveFootMetres, float wallHeightMetres, float2 lowerDirection, float footOutwardMetres, float leanDegrees)
    {
        context.wallVertexIndices.Add(context.positions.Count);
        context.wallLowerDirections.Add(new Vector2(lowerDirection.x, lowerDirection.y));
        context.wallFootOutwardMetres.Add(footOutwardMetres);
        context.wallLeanDegrees.Add(leanDegrees);
        context.positions.Add(LocalPosition(context, world, heightMetres));
        context.normals.Add(normal);
        context.uvs.Add(new Vector2(alongMetres, heightAboveFootMetres));
        context.uvs1.Add(new Vector2(wallHeightMetres, 0f));
        context.uvs2.Add(new Vector2(WallDistanceReachMetres, WallDistanceReachMetres));
        context.vertexIsWall.Add(true);
    }

    public const float MaxFaceLeanDegrees = 70f;
    private const float FootCoincidenceKeyScale = 1000f;

    // Feet of adjacent pieces share one mitre offset so they stay coincident and a convex corner does not open a wedge of ground.
    public static void ApplyFaceLean(List<Vector3> positions, List<Vector3> normals, List<int> wallVertexIndices, List<Vector2> lowerDirections, List<float> footOutwardMetres, List<float> leanDegrees)
    {
        Dictionary<Vector3Int, List<int>> footGroups = new Dictionary<Vector3Int, List<int>>();
        for (int listIndex = 0; listIndex < wallVertexIndices.Count; listIndex++)
        {
            if (footOutwardMetres[listIndex] <= 0f) continue;
            Vector3 position = positions[wallVertexIndices[listIndex]];
            Vector3Int key = new Vector3Int(Mathf.RoundToInt(position.x * FootCoincidenceKeyScale), Mathf.RoundToInt(position.y * FootCoincidenceKeyScale), Mathf.RoundToInt(position.z * FootCoincidenceKeyScale));
            List<int> group;
            if (!footGroups.TryGetValue(key, out group))
            {
                group = new List<int>(4);
                footGroups.Add(key, group);
            }
            group.Add(listIndex);
        }

        foreach (List<int> group in footGroups.Values)
        {
            Vector2 directionSum = Vector2.zero;
            float outwardSum = 0f;
            foreach (int listIndex in group)
            {
                directionSum += lowerDirections[listIndex];
                outwardSum += footOutwardMetres[listIndex];
            }
            if (directionSum.sqrMagnitude < 1e-8f) continue;
            Vector2 mitre = directionSum.normalized;
            float dotSum = 0f;
            foreach (int listIndex in group)
                dotSum += Vector2.Dot(mitre, lowerDirections[listIndex]);
            float mitreScale = 1f / Mathf.Max(dotSum / group.Count, 0.5f);
            Vector2 offset = mitre * (outwardSum / group.Count * mitreScale);
            foreach (int listIndex in group)
            {
                int vertexIndex = wallVertexIndices[listIndex];
                Vector3 position = positions[vertexIndex];
                position.x += offset.x;
                position.z += offset.y;
                positions[vertexIndex] = position;
            }
        }

        for (int listIndex = 0; listIndex < wallVertexIndices.Count; listIndex++)
        {
            float leanRadians = leanDegrees[listIndex] * Mathf.Deg2Rad;
            if (leanRadians <= 0f) continue;
            float horizontalScale = Mathf.Cos(leanRadians);
            Vector2 lowerDirection = lowerDirections[listIndex];
            normals[wallVertexIndices[listIndex]] = new Vector3(lowerDirection.x * horizontalScale, Mathf.Sin(leanRadians), lowerDirection.y * horizontalScale).normalized;
        }
    }

    // 30 left the traced Edges1 rim corners (about 35 degrees) as panel seams the reference paints as one curving face (round 8).
    public const float MinorCreaseMaxDegrees = 45f;

    // The screen-space outline pass inks every normal change, so minor creases between wall pieces would show as
    // vertical seams; corners over 30 degrees keep their flat normals and their ink crease.
    public static void SmoothMinorWallCreaseNormals(List<Vector3> positions, List<Vector3> normals, List<int> wallVertexIndices)
    {
        float minimumDot = Mathf.Cos(MinorCreaseMaxDegrees * Mathf.Deg2Rad);
        Dictionary<Vector3Int, List<int>> groups = new Dictionary<Vector3Int, List<int>>();
        for (int listIndex = 0; listIndex < wallVertexIndices.Count; listIndex++)
        {
            int vertexIndex = wallVertexIndices[listIndex];
            Vector3 position = positions[vertexIndex];
            Vector3Int key = new Vector3Int(Mathf.RoundToInt(position.x * 100f), Mathf.RoundToInt(position.y * 100f), Mathf.RoundToInt(position.z * 100f));
            List<int> group;
            if (!groups.TryGetValue(key, out group))
            {
                group = new List<int>(4);
                groups.Add(key, group);
            }
            group.Add(vertexIndex);
        }

        foreach (List<int> group in groups.Values)
        {
            if (group.Count < 2) continue;
            Vector3[] originalNormals = new Vector3[group.Count];
            for (int groupIndex = 0; groupIndex < group.Count; groupIndex++)
                originalNormals[groupIndex] = normals[group[groupIndex]];
            for (int groupIndex = 0; groupIndex < group.Count; groupIndex++)
            {
                Vector3 sum = Vector3.zero;
                for (int otherIndex = 0; otherIndex < group.Count; otherIndex++)
                    if (Vector3.Dot(originalNormals[groupIndex], originalNormals[otherIndex]) >= minimumDot)
                        sum += originalNormals[otherIndex];
                sum.y = 0f;
                if (sum.sqrMagnitude < 1e-8f) continue;
                normals[group[groupIndex]] = sum.normalized;
            }
        }
    }

    // Each piece projects its own along-distance, so u restarts at every corner and the strip atlas jumps there. Shifting each
    // piece so u matches its smooth-crease neighbour hides that panel seam. Must run on the original flat normals.
    public static void MakeWallAlongUvContinuousAcrossMinorCreases(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> wallVertexIndices)
    {
        const int VerticesPerPiece = 4;
        int pieceCount = wallVertexIndices.Count / VerticesPerPiece;
        if (pieceCount < 2) return;
        float minimumDot = Mathf.Cos(MinorCreaseMaxDegrees * Mathf.Deg2Rad);
        Dictionary<Vector3Int, List<int>> groups = new Dictionary<Vector3Int, List<int>>();
        for (int listIndex = 0; listIndex < pieceCount * VerticesPerPiece; listIndex++)
        {
            Vector3 position = positions[wallVertexIndices[listIndex]];
            Vector3Int key = new Vector3Int(Mathf.RoundToInt(position.x * 100f), Mathf.RoundToInt(position.y * 100f), Mathf.RoundToInt(position.z * 100f));
            List<int> group;
            if (!groups.TryGetValue(key, out group))
            {
                group = new List<int>(4);
                groups.Add(key, group);
            }
            group.Add(listIndex);
        }

        // Each link: (piece, vertex list index, neighbour piece, neighbour vertex list index).
        List<int4>[] links = new List<int4>[pieceCount];
        foreach (List<int> group in groups.Values)
        {
            for (int firstIndex = 0; firstIndex < group.Count; firstIndex++)
            {
                for (int secondIndex = 0; secondIndex < group.Count; secondIndex++)
                {
                    int firstList = group[firstIndex];
                    int secondList = group[secondIndex];
                    int firstPiece = firstList / VerticesPerPiece;
                    int secondPiece = secondList / VerticesPerPiece;
                    if (firstPiece == secondPiece) continue;
                    if (Vector3.Dot(normals[wallVertexIndices[firstList]], normals[wallVertexIndices[secondList]]) < minimumDot) continue;
                    if (links[firstPiece] == null) links[firstPiece] = new List<int4>(4);
                    links[firstPiece].Add(new int4(firstPiece, firstList, secondPiece, secondList));
                }
            }
        }

        float[] originalAlong = new float[pieceCount * VerticesPerPiece];
        for (int listIndex = 0; listIndex < originalAlong.Length; listIndex++)
            originalAlong[listIndex] = uvs[wallVertexIndices[listIndex]].x;
        float[] pieceOffsets = new float[pieceCount];
        bool[] placed = new bool[pieceCount];
        Queue<int> pending = new Queue<int>();
        for (int startPiece = 0; startPiece < pieceCount; startPiece++)
        {
            if (placed[startPiece]) continue;
            placed[startPiece] = true;
            pending.Enqueue(startPiece);
            while (pending.Count > 0)
            {
                int piece = pending.Dequeue();
                if (links[piece] == null) continue;
                foreach (int4 link in links[piece])
                {
                    if (placed[link.z]) continue;
                    placed[link.z] = true;
                    pieceOffsets[link.z] = originalAlong[link.y] + pieceOffsets[piece] - originalAlong[link.w];
                    pending.Enqueue(link.z);
                }
            }
        }

        for (int listIndex = 0; listIndex < originalAlong.Length; listIndex++)
        {
            int vertexIndex = wallVertexIndices[listIndex];
            Vector2 uv = uvs[vertexIndex];
            uv.x = originalAlong[listIndex] + pieceOffsets[listIndex / VerticesPerPiece];
            uvs[vertexIndex] = uv;
        }
    }

    private static long BucketKey(int cellX, int cellZ)
    {
        return ((long)cellX << 32) ^ (uint)cellZ;
    }

    private static void FillGroundContactShadowDistances(BuildContext context)
    {
        if (context.wallFootSegments.Count == 0) return;
        float cellSize = WallDistanceReachMetres;
        Dictionary<long, List<int>> segmentBuckets = new Dictionary<long, List<int>>();
        for (int segmentIndex = 0; segmentIndex < context.wallFootSegments.Count; segmentIndex++)
        {
            WallFootSegment segment = context.wallFootSegments[segmentIndex];
            float2 lowerBound = math.min(segment.start, segment.end);
            float2 upperBound = math.max(segment.start, segment.end);
            int minCellX = (int)math.floor(lowerBound.x / cellSize);
            int maxCellX = (int)math.floor(upperBound.x / cellSize);
            int minCellZ = (int)math.floor(lowerBound.y / cellSize);
            int maxCellZ = (int)math.floor(upperBound.y / cellSize);
            for (int cellZ = minCellZ; cellZ <= maxCellZ; cellZ++)
            {
                for (int cellX = minCellX; cellX <= maxCellX; cellX++)
                {
                    long key = BucketKey(cellX, cellZ);
                    if (!segmentBuckets.TryGetValue(key, out List<int> bucketSegments))
                    {
                        bucketSegments = new List<int>(4);
                        segmentBuckets.Add(key, bucketSegments);
                    }
                    bucketSegments.Add(segmentIndex);
                }
            }
        }

        for (int vertexIndex = 0; vertexIndex < context.positions.Count; vertexIndex++)
        {
            if (context.vertexIsWall[vertexIndex]) continue;
            Vector3 position = context.positions[vertexIndex];
            float2 vertexWorld = new float2(position.x + context.tileRootWorld.x, position.z + context.tileRootWorld.y);
            int vertexCellX = (int)math.floor(vertexWorld.x / cellSize);
            int vertexCellZ = (int)math.floor(vertexWorld.y / cellSize);
            float nearestDistance = WallDistanceReachMetres;
            float nearestRimDistance = WallDistanceReachMetres;
            for (int neighbourZ = vertexCellZ - 1; neighbourZ <= vertexCellZ + 1; neighbourZ++)
            {
                for (int neighbourX = vertexCellX - 1; neighbourX <= vertexCellX + 1; neighbourX++)
                {
                    if (!segmentBuckets.TryGetValue(BucketKey(neighbourX, neighbourZ), out List<int> nearbySegments)) continue;
                    for (int nearbyIndex = 0; nearbyIndex < nearbySegments.Count; nearbyIndex++)
                    {
                        WallFootSegment segment = context.wallFootSegments[nearbySegments[nearbyIndex]];
                        float sideDot = math.dot(vertexWorld - segment.start, segment.lowerNormal);
                        bool onLowSide = sideDot >= -0.01f && position.y <= segment.footHeightMetres + ContactShadowHeightToleranceMetres;
                        bool onHighSide = sideDot <= 0.01f && math.abs(position.y - segment.rimHeightMetres) <= ContactShadowHeightToleranceMetres;
                        if (!onLowSide && !onHighSide) continue;
                        float2 segmentDelta = segment.end - segment.start;
                        float parameter = math.saturate(math.dot(vertexWorld - segment.start, segmentDelta) / math.max(math.lengthsq(segmentDelta), 1e-9f));
                        float distance = math.length(vertexWorld - (segment.start + segmentDelta * parameter));
                        if (onLowSide && distance < nearestDistance) nearestDistance = distance;
                        if (onHighSide && distance < nearestRimDistance) nearestRimDistance = distance;
                    }
                }
            }
            context.uvs2[vertexIndex] = new Vector2(nearestDistance, nearestRimDistance);
        }
    }

    // Vertex order is start-bottom, end-bottom, end-top, start-top; (0,1,2) faces the left of start->end.
    private static void AddQuadIndices(List<int> indices, int firstVertex, bool facesLeft)
    {
        if (facesLeft)
        {
            indices.Add(firstVertex);
            indices.Add(firstVertex + 1);
            indices.Add(firstVertex + 2);
            indices.Add(firstVertex);
            indices.Add(firstVertex + 2);
            indices.Add(firstVertex + 3);
        }
        else
        {
            indices.Add(firstVertex);
            indices.Add(firstVertex + 2);
            indices.Add(firstVertex + 1);
            indices.Add(firstVertex);
            indices.Add(firstVertex + 3);
            indices.Add(firstVertex + 2);
        }
    }

    private static Mesh CreateTileMesh(BuildContext context)
    {
        Mesh mesh = new Mesh();
        mesh.name = "TerrainTile_" + context.data.coordinate.x + "_" + context.data.coordinate.y;
        mesh.indexFormat = context.positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(context.positions);
        mesh.SetNormals(context.normals);
        mesh.SetUVs(0, context.uvs);
        mesh.SetUVs(1, context.uvs1);
        mesh.SetUVs(2, context.uvs2);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(context.groundIndices, 0);
        mesh.SetTriangles(context.wallIndices, 1);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateColliderMesh(BuildContext context)
    {
        if (context.colliderIndices.Count == 0) return null;
        Mesh mesh = new Mesh();
        mesh.name = "CliffWallCollider_" + context.data.coordinate.x + "_" + context.data.coordinate.y;
        mesh.indexFormat = context.colliderPositions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(context.colliderPositions);
        mesh.SetTriangles(context.colliderIndices, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static float[] SampleSurfaceOffsets(BuildContext context)
    {
        int samplesPerSide = TerrainTileData.SurfaceSamplesPerSide;
        float[] offsets = new float[samplesPerSide * samplesPerSide];
        bool anyNonZero = false;
        for (int sampleZ = 0; sampleZ < samplesPerSide; sampleZ++)
        {
            for (int sampleX = 0; sampleX < samplesPerSide; sampleX++)
            {
                float2 world = context.tileMin + new float2(sampleX, sampleZ) * 0.5f;
                float offsetMetres = context.field.OffsetAt(world);
                offsets[sampleZ * samplesPerSide + sampleX] = offsetMetres;
                if (offsetMetres != 0f) anyNonZero = true;
            }
        }
        return anyNonZero ? offsets : null;
    }
}
#endif
