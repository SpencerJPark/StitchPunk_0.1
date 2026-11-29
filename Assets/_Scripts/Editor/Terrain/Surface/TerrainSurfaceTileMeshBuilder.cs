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
        public float2 rimStart;
        public float2 rimEnd;
        public float2 lowerNormal;
        public float footHeightMetres;
        public float rimHeightMetres;
    }

    // A wall piece emitted as a vertex grid; its wall list entries are contiguous, row-major, column fastest.
    public struct WallReliefGrid
    {
        public int firstListIndex;
        public int vertexColumnCount;
        public int vertexRowCount;
    }

    // Every wall in the game is this one rocky formation; height is the only thing that scales it (calibrated at a 7 m wall).
    public struct RockFormation
    {
        public float reliefMetres;
        public float columnWidthMetres;
        public float blockiness;
        public float shoulderWidthMetres;
        public float skirtWidthMetres;
    }

    public const float FormationReliefPerWallMetre = 0.07f;
    public const float FormationColumnWidthPerWallMetre = 0.065f;
    public const float FormationShoulderPerWallMetre = 0.1f;
    public const float FormationSkirtPerWallMetre = 0.06f;
    public const float FormationBlockiness = 0.12f;
    public const float FormationMinimumColumnWidthMetres = 0.45f;
    public const float FormationLowWallReliefCapMetres = 0.18f;
    public const float FormationLowWallReliefPerWallMetre = 0.35f;
    public const float FormationLowWallBlockiness = 0.8f;
    public const float FormationBlockinessFadeStartWallMetres = 1f;
    public const float FormationBlockinessFadeLengthWallMetres = 3f;
    public const float ShoulderPresenceNoiseCellMetres = 2.2f;
    public const float ShoulderChunkCellMetres = 0.7f;
    public const float ShoulderChipNoiseCellMetres = 0.35f;
    public const float FormationMaximumWallHeightMetres = 12f;
    public const float MinimumColumnSpacingMetres = 0.08f;
    public const float MaximumColumnSpacingMetres = 0.35f;
    public const float ColumnSpacingFractionOfColumnWidth = 0.3f;

    // The top wall row is tucked under the ground edge so the up-facing shoulder emerges from beneath it; otherwise grazing rays slip between ground edge and top row.
    public const float RimTuckInwardMetres = 0.08f;
    public const float RimTuckDropMetres = 0.04f;

    // Tests flip this to build a flat reference; the grid is still emitted so vertices pair up by index.
    public static bool SharedRockFormationEnabled = true;

    public static RockFormation SharedRockFormation(float wallHeightMetres)
    {
        float cappedHeight = math.clamp(wallHeightMetres, 0f, FormationMaximumWallHeightMetres);
        RockFormation formation = new RockFormation();
        // Low walls keep a floor of relief, a minimum column width and extra blockiness so a 0.5 m bank stays chunky rock, not a kerb.
        formation.reliefMetres = math.max(FormationReliefPerWallMetre * cappedHeight, math.min(FormationLowWallReliefCapMetres, FormationLowWallReliefPerWallMetre * cappedHeight));
        formation.columnWidthMetres = math.max(FormationMinimumColumnWidthMetres, FormationColumnWidthPerWallMetre * cappedHeight);
        formation.blockiness = math.lerp(FormationLowWallBlockiness, FormationBlockiness, math.saturate((cappedHeight - FormationBlockinessFadeStartWallMetres) / FormationBlockinessFadeLengthWallMetres));
        formation.shoulderWidthMetres = FormationShoulderPerWallMetre * cappedHeight;
        formation.skirtWidthMetres = FormationSkirtPerWallMetre * cappedHeight;
        return formation;
    }

    public static float SharedFormationOutwardMetres(float wallHeightMetres)
    {
        RockFormation formation = SharedRockFormation(wallHeightMetres);
        return formation.shoulderWidthMetres + formation.reliefMetres;
    }

    // Fixed so neighbouring pieces share identical end vertices (no T-junctions).
    public const int ReliefRowCount = 22;
    // Rows are dense (2 % of height apart) over the foot and rim 5 intervals so a rounded shoulder and skirt have geometry; the middle is linear.
    private const int ReliefEdgeZoneRowCount = 5;
    private const float ReliefEdgeRowSpacingFraction = 0.02f;

    private sealed class BuildContext
    {
        public List<int> wallPieceIndexPerListEntry = new List<int>(2048);
        public List<WallReliefGrid> wallReliefGrids = new List<WallReliefGrid>(16);
        public int wallPieceCount;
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
        public List<Vector2> uvs3 = new List<Vector2>(25000);
        public List<bool> vertexIsWall = new List<bool>(25000);
        public List<int> wallVertexIndices = new List<int>(2048);
        public List<Vector2> wallLowerDirections = new List<Vector2>(2048);
        public List<float> wallFootOutwardMetres = new List<float>(2048);
        public List<float> wallOutlineDistanceToUnpartneredEndMetres = new List<float>(2048);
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

        TaperLeanNearUnpartneredWallEnds(context.positions, context.uvs1, context.wallVertexIndices, context.wallFootOutwardMetres, context.wallReliefGrids, context.tileRootWorld, context.tileMin, context.tileMax, context.wallOutlineDistanceToUnpartneredEndMetres);
        ApplyFaceLean(context.positions, context.normals, context.wallVertexIndices, context.wallLowerDirections, context.wallFootOutwardMetres, context.wallLeanDegrees);
        MakeWallAlongUvContinuousAcrossMinorCreases(context.positions, context.normals, context.uvs, context.wallVertexIndices, context.wallPieceIndexPerListEntry);
        ApplyWallRelief(context.positions, context.normals, context.uvs, context.uvs1, context.wallVertexIndices, context.wallLowerDirections, context.wallOutlineDistanceToUnpartneredEndMetres, context.wallReliefGrids, context.tileRootWorld);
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

    // cornerInteriorPoint lies inside a triangle of the piece, so a probe toward it is provably on the piece's side of any outline.
    private static float OffsetOnPieceSide(TerrainSurfaceField field, float2 corner, float2 cornerInteriorPoint)
    {
        float2 sideProbe = corner + (cornerInteriorPoint - corner) * 0.25f;
        float sideOffset = field.OffsetAt(sideProbe);
        float exactOffset = field.OffsetAt(corner);
        // Continuous ground (a ramp) must match the unsplit neighbour's exact value, or rays fall through the crack.
        if (math.abs(exactOffset - sideOffset) < TerrainSurfaceField.WallThresholdMetres) return exactOffset;

        float nearOffset = field.OffsetAt(NudgeToward(corner, cornerInteriorPoint));
        return math.abs(nearOffset - sideOffset) < TerrainSurfaceField.WallThresholdMetres ? nearOffset : sideOffset;
    }

    private static int AddVertex(BuildContext context, float2 world, float heightMetres, Vector3 normal)
    {
        int vertexIndex = context.positions.Count;
        context.positions.Add(new Vector3(world.x - context.tileRootWorld.x, heightMetres, world.y - context.tileRootWorld.y));
        context.normals.Add(normal);
        context.uvs.Add(new Vector2(world.x / TerrainTileData.TileSizeMetres, world.y / TerrainTileData.TileSizeMetres));
        context.uvs1.Add(Vector2.zero);
        context.uvs2.Add(new Vector2(WallDistanceReachMetres, WallDistanceReachMetres));
        context.uvs3.Add(Vector2.zero);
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
        // Per polygon corner: centroid of its largest incident triangle, a point guaranteed inside the piece.
        float2[] cornerInteriorPoints = new float2[piece.Count];
        float[] cornerLargestAreas = new float[piece.Count];
        for (int cornerIndex = 0; cornerIndex < piece.Count; cornerIndex++) cornerLargestAreas[cornerIndex] = -1f;
        for (int cornerIndex = 0; cornerIndex + 2 < triangleCorners.Count; cornerIndex += 3)
        {
            float2 first = piece[triangleCorners[cornerIndex]];
            float2 second = piece[triangleCorners[cornerIndex + 1]];
            float2 third = piece[triangleCorners[cornerIndex + 2]];
            float absoluteArea = math.abs((second.x - first.x) * (third.y - first.y) - (second.y - first.y) * (third.x - first.x));
            float2 triangleCentroid = (first + second + third) / 3f;
            for (int slot = 0; slot < 3; slot++)
            {
                int polygonIndex = triangleCorners[cornerIndex + slot];
                if (absoluteArea <= cornerLargestAreas[polygonIndex]) continue;
                cornerLargestAreas[polygonIndex] = absoluteArea;
                cornerInteriorPoints[polygonIndex] = triangleCentroid;
            }
        }
        for (int cornerIndex = 0; cornerIndex + 2 < triangleCorners.Count; cornerIndex += 3)
        {
            int firstIndex = triangleCorners[cornerIndex];
            int secondIndex = triangleCorners[cornerIndex + 1];
            int thirdIndex = triangleCorners[cornerIndex + 2];
            AddGroundTriangle(context, piece[firstIndex], piece[secondIndex], piece[thirdIndex],
                cornerInteriorPoints[firstIndex], cornerInteriorPoints[secondIndex], cornerInteriorPoints[thirdIndex]);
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

    private static void AddGroundTriangle(BuildContext context, float2 first, float2 second, float2 third, float2 firstInteriorPoint, float2 secondInteriorPoint, float2 thirdInteriorPoint)
    {
        // Same winding as TerrainMeshBuilder: (x,z) -> (x,z+1) -> (x+1,z) faces up.
        float windingCross = (second.y - first.y) * (third.x - first.x) - (second.x - first.x) * (third.y - first.y);
        if (math.abs(windingCross) < 1e-12f) return;
        if (windingCross < 0f)
        {
            float2 swap = second;
            second = third;
            third = swap;
            float2 swapInterior = secondInteriorPoint;
            secondInteriorPoint = thirdInteriorPoint;
            thirdInteriorPoint = swapInterior;
        }

        float2 centroid = (first + second + third) / 3f;
        bool onRamp = context.field.Sample(centroid).onRamp;
        float2[] corners = { first, second, third };
        float2[] interiorPoints = { firstInteriorPoint, secondInteriorPoint, thirdInteriorPoint };
        float[] heights = new float[3];
        for (int cornerIndex = 0; cornerIndex < 3; cornerIndex++)
        {
            float cornerOffset = OffsetOnPieceSide(context.field, corners[cornerIndex], interiorPoints[cornerIndex]);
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
            float wallSkinId = field.WallSkinId(owningPlateauIndex);
            float startVisibleHeightMetres = math.max(0f, startWallHeight - 2f * WallOverlapMetres);
            float endVisibleHeightMetres = math.max(0f, endWallHeight - 2f * WallOverlapMetres);
            float startFootOutwardMetres = startVisibleHeightMetres * math.tan(math.radians(LeanDegreesClampedForVisibleHeight(startVisibleHeightMetres)));
            float endFootOutwardMetres = endVisibleHeightMetres * math.tan(math.radians(LeanDegreesClampedForVisibleHeight(endVisibleHeightMetres)));
            float pieceColumnWidthMetres = SharedRockFormation((startWallHeight + endWallHeight) * 0.5f).columnWidthMetres;
            float columnSpacingMetres = math.clamp(pieceColumnWidthMetres * ColumnSpacingFractionOfColumnWidth, MinimumColumnSpacingMetres, MaximumColumnSpacingMetres);
            {
                int columnCount = math.max(1, (int)math.ceil(length / columnSpacingMetres));
                WallReliefGrid grid = new WallReliefGrid();
                grid.firstListIndex = context.wallVertexIndices.Count;
                grid.vertexColumnCount = columnCount + 1;
                grid.vertexRowCount = ReliefRowCount + 1;
                context.wallReliefGrids.Add(grid);
                for (int row = 0; row <= ReliefRowCount; row++)
                {
                    float rowFraction = ReliefRowFraction(row);
                    for (int column = 0; column <= columnCount; column++)
                    {
                        float columnFraction = (float)column / columnCount;
                        float bottomHeight = math.lerp(startBottom, endBottom, columnFraction);
                        float topHeight = math.lerp(startTop, endTop, columnFraction);
                        float wallHeight = math.lerp(startWallHeight, endWallHeight, columnFraction);
                        float columnVisibleHeightMetres = math.max(0f, wallHeight - 2f * WallOverlapMetres);
                        float columnLeanDegrees = LeanDegreesClampedForVisibleHeight(columnVisibleHeightMetres);
                        float footOutward = (1f - rowFraction) * columnVisibleHeightMetres * math.tan(math.radians(columnLeanDegrees));
                        AddWallVertex(context, math.lerp(start, end, columnFraction), math.lerp(bottomHeight, topHeight, rowFraction), wallNormal, math.lerp(startAlong, endAlong, columnFraction), rowFraction * wallHeight, wallHeight, lowerDirection, footOutward, columnLeanDegrees, wallSkinId);
                    }
                }
                for (int row = 0; row < ReliefRowCount; row++)
                {
                    for (int column = 0; column < columnCount; column++)
                    {
                        int cornerIndex = firstVertex + row * (columnCount + 1) + column;
                        AddCellIndices(context.wallIndices, cornerIndex, cornerIndex + 1, cornerIndex + columnCount + 2, cornerIndex + columnCount + 1, lowerSideIsLeft);
                    }
                }
            }
            context.wallPieceCount++;
            WallFootSegment footSegment = new WallFootSegment();
            footSegment.start = start + lowerDirection * startFootOutwardMetres;
            footSegment.end = end + lowerDirection * endFootOutwardMetres;
            footSegment.rimStart = start;
            footSegment.rimEnd = end;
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

    private static void AddWallVertex(BuildContext context, float2 world, float heightMetres, Vector3 normal, float alongMetres, float heightAboveFootMetres, float wallHeightMetres, float2 lowerDirection, float footOutwardMetres, float leanDegrees, float wallSkinId)
    {
        context.wallVertexIndices.Add(context.positions.Count);
        context.wallPieceIndexPerListEntry.Add(context.wallPieceCount);
        context.wallLowerDirections.Add(new Vector2(lowerDirection.x, lowerDirection.y));
        context.wallFootOutwardMetres.Add(footOutwardMetres);
        context.wallLeanDegrees.Add(leanDegrees);
        context.positions.Add(LocalPosition(context, world, heightMetres));
        context.normals.Add(normal);
        context.uvs.Add(new Vector2(alongMetres, heightAboveFootMetres));
        context.uvs1.Add(new Vector2(wallHeightMetres, 0f));
        context.uvs2.Add(new Vector2(wallSkinId, WallDistanceReachMetres));
        context.uvs3.Add(Vector2.zero);
        context.vertexIsWall.Add(true);
    }

    public const float MaxFaceLeanDegrees = 70f;
    public const float LowWallMaximumVisibleHeightMetres = 1.0f;
    public const float LowWallLeanDegrees = 63f;
    public const float TallWallMinimumVisibleHeightMetres = 2.5f;
    public const float TallWallLeanDegrees = 8f;

    // Observer rule: a low ledge reads as a slope the eye walks up, a tall wall reads as a near-vertical cliff.
    public static float FaceLeanDegreesForWallHeight(float visibleWallHeightMetres)
    {
        float blend = math.smoothstep(LowWallMaximumVisibleHeightMetres, TallWallMinimumVisibleHeightMetres, visibleWallHeightMetres);
        return math.lerp(LowWallLeanDegrees, TallWallLeanDegrees, blend);
    }

    private static float LeanDegreesClampedForVisibleHeight(float visibleWallHeightMetres)
    {
        return math.clamp(FaceLeanDegreesForWallHeight(visibleWallHeightMetres), 0f, MaxFaceLeanDegrees);
    }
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
                // Keep y: zeroing it (pre-lean code) flattened every leaned wall's normal back to vertical (round 10).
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
        int wholePieceVertexCount = wallVertexIndices.Count / VerticesPerPiece * VerticesPerPiece;
        List<int> pieceIndexPerListEntry = new List<int>(wholePieceVertexCount);
        for (int listIndex = 0; listIndex < wholePieceVertexCount; listIndex++)
            pieceIndexPerListEntry.Add(listIndex / VerticesPerPiece);
        MakeWallAlongUvContinuousAcrossMinorCreases(positions, normals, uvs, wallVertexIndices, pieceIndexPerListEntry);
    }

    public static void MakeWallAlongUvContinuousAcrossMinorCreases(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> wallVertexIndices, List<int> pieceIndexPerListEntry)
    {
        int listEntryCount = math.min(wallVertexIndices.Count, pieceIndexPerListEntry.Count);
        int pieceCount = 0;
        for (int listIndex = 0; listIndex < listEntryCount; listIndex++)
            pieceCount = math.max(pieceCount, pieceIndexPerListEntry[listIndex] + 1);
        if (pieceCount < 2) return;
        float minimumDot = Mathf.Cos(MinorCreaseMaxDegrees * Mathf.Deg2Rad);
        Dictionary<Vector3Int, List<int>> groups = new Dictionary<Vector3Int, List<int>>();
        for (int listIndex = 0; listIndex < listEntryCount; listIndex++)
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
                    int firstPiece = pieceIndexPerListEntry[firstList];
                    int secondPiece = pieceIndexPerListEntry[secondList];
                    if (firstPiece == secondPiece) continue;
                    if (Vector3.Dot(normals[wallVertexIndices[firstList]], normals[wallVertexIndices[secondList]]) < minimumDot) continue;
                    if (links[firstPiece] == null) links[firstPiece] = new List<int4>(4);
                    links[firstPiece].Add(new int4(firstPiece, firstList, secondPiece, secondList));
                }
            }
        }

        float[] originalAlong = new float[listEntryCount];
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
            uv.x = originalAlong[listIndex] + pieceOffsets[pieceIndexPerListEntry[listIndex]];
            uvs[vertexIndex] = uv;
        }
    }

    // Runs on pre-lean positions, where every wall vertex lies on the outline: a wall ending against the middle of another wall (a T) has no partner,
    // so lean and relief both fade toward that end, measured along the outline so coincident feet of adjacent pieces get one shared factor.
    private static void TaperLeanNearUnpartneredWallEnds(List<Vector3> positions, List<Vector2> uvs1, List<int> wallVertexIndices, List<float> footOutwardMetres, List<WallReliefGrid> reliefGrids, float2 tileRootWorld, float2 tileMin, float2 tileMax, List<float> outlineDistanceToUnpartneredEndMetres)
    {
        outlineDistanceToUnpartneredEndMetres.Clear();
        for (int listIndex = 0; listIndex < wallVertexIndices.Count; listIndex++)
            outlineDistanceToUnpartneredEndMetres.Add(float.MaxValue);
        if (reliefGrids.Count == 0) return;

        Dictionary<Vector3Int, int> gridCountByPosition = new Dictionary<Vector3Int, int>();
        foreach (WallReliefGrid grid in reliefGrids)
        {
            int entryCount = grid.vertexColumnCount * grid.vertexRowCount;
            for (int offset = 0; offset < entryCount; offset++)
            {
                Vector3Int key = ReliefCoincidenceKey(positions[wallVertexIndices[grid.firstListIndex + offset]]);
                int gridCount;
                gridCountByPosition.TryGetValue(key, out gridCount);
                gridCountByPosition[key] = gridCount + 1;
            }
        }

        List<float2> unpartneredEndsWorld = new List<float2>();
        const float tileBorderToleranceMetres = 1e-3f;
        foreach (WallReliefGrid grid in reliefGrids)
        {
            int middleRow = grid.vertexRowCount / 2;
            int[] endColumns = { 0, grid.vertexColumnCount - 1 };
            foreach (int endColumn in endColumns)
            {
                Vector3 endPosition = positions[wallVertexIndices[grid.firstListIndex + middleRow * grid.vertexColumnCount + endColumn]];
                if (gridCountByPosition[ReliefCoincidenceKey(endPosition)] > 1) continue;
                float2 endWorld = new float2(endPosition.x + tileRootWorld.x, endPosition.z + tileRootWorld.y);
                bool onTileBorder = math.abs(endWorld.x - tileMin.x) < tileBorderToleranceMetres || math.abs(endWorld.x - tileMax.x) < tileBorderToleranceMetres
                    || math.abs(endWorld.y - tileMin.y) < tileBorderToleranceMetres || math.abs(endWorld.y - tileMax.y) < tileBorderToleranceMetres;
                if (!onTileBorder) unpartneredEndsWorld.Add(endWorld);
            }
        }
        if (unpartneredEndsWorld.Count == 0) return;

        for (int listIndex = 0; listIndex < wallVertexIndices.Count; listIndex++)
        {
            int vertexIndex = wallVertexIndices[listIndex];
            float2 worldXZ = new float2(positions[vertexIndex].x + tileRootWorld.x, positions[vertexIndex].z + tileRootWorld.y);
            float nearestMetres = float.MaxValue;
            foreach (float2 endWorld in unpartneredEndsWorld)
                nearestMetres = math.min(nearestMetres, math.distance(worldXZ, endWorld));
            outlineDistanceToUnpartneredEndMetres[listIndex] = nearestMetres;
            float wallHeightMetres = uvs1[vertexIndex].x;
            float fullFootOutwardMetres = wallHeightMetres * math.tan(math.radians(FaceLeanDegreesForWallHeight(wallHeightMetres)));
            footOutwardMetres[listIndex] *= math.smoothstep(0f, math.max(1f, 1.5f * fullFootOutwardMetres), nearestMetres);
        }
    }

    // Offsets are measured from the vertex positions before relief, in world metres, so the same wall point gets the same push in every tile.
    public static void ApplyWallRelief(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<Vector2> uvs1, List<int> wallVertexIndices, List<Vector2> lowerDirections, List<float> outlineDistanceToUnpartneredEndMetres, List<WallReliefGrid> reliefGrids, float2 tileRootWorld)
    {
        if (reliefGrids.Count == 0) return;
        Dictionary<Vector3Int, Vector2> outwardSumByPosition = new Dictionary<Vector3Int, Vector2>();
        foreach (WallReliefGrid grid in reliefGrids)
        {
            int entryCount = grid.vertexColumnCount * grid.vertexRowCount;
            for (int offset = 0; offset < entryCount; offset++)
            {
                int listIndex = grid.firstListIndex + offset;
                Vector3Int key = ReliefCoincidenceKey(positions[wallVertexIndices[listIndex]]);
                Vector2 sum;
                outwardSumByPosition.TryGetValue(key, out sum);
                outwardSumByPosition[key] = sum + lowerDirections[listIndex];
            }
        }

        foreach (WallReliefGrid grid in reliefGrids)
        {
            int columnCount = grid.vertexColumnCount;
            int rowCount = grid.vertexRowCount;
            Vector3[] displaced = new Vector3[columnCount * rowCount];
            Vector2[] outwardPerVertex = new Vector2[columnCount * rowCount];
            for (int offset = 0; offset < displaced.Length; offset++)
            {
                int listIndex = grid.firstListIndex + offset;
                Vector3 position = positions[wallVertexIndices[listIndex]];
                Vector2 outward = outwardSumByPosition[ReliefCoincidenceKey(position)];
                outward = outward.sqrMagnitude < 1e-8f ? lowerDirections[listIndex] : outward.normalized;
                outwardPerVertex[offset] = outward;
                float heightAboveFoot = uvs[wallVertexIndices[listIndex]].y;
                float heightBelowTop = uvs1[wallVertexIndices[listIndex]].x - heightAboveFoot;
                float2 worldXZ = new float2(position.x + tileRootWorld.x, position.z + tileRootWorld.y);
                RockFormation formation = SharedRockFormation(uvs1[wallVertexIndices[listIndex]].x);
                float shoulderWidth = ShoulderWidthAt(worldXZ, uvs1[wallVertexIndices[listIndex]].x);
                float shoulderOutward = 0f;
                if (shoulderWidth > 1e-4f)
                {
                    float rolledInFraction = math.min(heightBelowTop, shoulderWidth) / shoulderWidth;
                    float chipVariation = 0.85f + 0.15f * SmoothValueNoise(worldXZ / ShoulderChipNoiseCellMetres, 23);
                    float roundedFraction = math.sqrt(math.saturate(1f - (1f - rolledInFraction) * (1f - rolledInFraction)));
                    float shoulderFraction = math.lerp(roundedFraction, ShoulderStairFraction(worldXZ, rolledInFraction), 0.2f);
                    shoulderOutward = shoulderWidth * shoulderFraction * chipVariation;
                }

                float skirtWidth = formation.skirtWidthMetres * (0.5f + 0.5f * SmoothValueNoise(worldXZ / 2.5f + new float2(17f, 17f), 37));
                float skirtOutward = 0f;
                float skirtReach = skirtWidth * 0.6f;
                if (skirtReach > 1e-4f && heightAboveFoot < skirtReach)
                {
                    float skirtRemaining = 1f - heightAboveFoot / skirtReach;
                    skirtOutward = skirtWidth * skirtRemaining * skirtRemaining;
                }

                float reliefOutward = 0f;
                float reliefFootRimCentring = 0f;
                if (formation.reliefMetres > 0f)
                {
                    float profile = ReliefProfile(worldXZ, heightAboveFoot, formation.columnWidthMetres, formation.blockiness);
                    float rimAttach = math.smoothstep(shoulderWidth, shoulderWidth + 0.35f, heightBelowTop);
                    // Round 12: body relief is centred on the outline (columns bulge, grooves cut in); rim and foot stay outward-only so nothing recesses behind the ground edge.
                    float footAttach = math.smoothstep(skirtReach, skirtReach + 0.35f, heightAboveFoot);
                    float centredProfile = math.lerp(profile, profile - 0.5f, footAttach);
                    reliefOutward = formation.reliefMetres * centredProfile * rimAttach;
                    reliefFootRimCentring = 0.5f * footAttach * rimAttach;
                }

                // Lean was already tapered toward unpartnered ends; relief fades over the same outline distance.
                float tJunctionTaper = math.smoothstep(0f, math.max(1f, formation.columnWidthMetres), outlineDistanceToUnpartneredEndMetres[listIndex]);
                shoulderOutward *= tJunctionTaper;
                skirtOutward *= tJunctionTaper;
                reliefOutward *= tJunctionTaper;
                float magnitude = shoulderOutward + skirtOutward + reliefOutward;
                if (!SharedRockFormationEnabled)
                {
                    magnitude = 0f;
                    reliefOutward = 0f;
                }
                float tuckInward = 0f;
                float tuckDrop = 0f;
                if (SharedRockFormationEnabled && heightBelowTop < 1e-3f)
                {
                    tuckInward = RimTuckInwardMetres * tJunctionTaper;
                    tuckDrop = (WallOverlapMetres + RimTuckDropMetres) * tJunctionTaper;
                }
                displaced[offset] = new Vector3(position.x + outward.x * (magnitude - tuckInward), position.y - tuckDrop, position.z + outward.y * (magnitude - tuckInward));
                uvs1[wallVertexIndices[listIndex]] = new Vector2(uvs1[wallVertexIndices[listIndex]].x, 1f + math.saturate(reliefOutward / math.max(formation.reliefMetres, 1e-4f) + reliefFootRimCentring));
            }

            for (int row = 0; row < rowCount; row++)
            {
                for (int column = 0; column < columnCount; column++)
                {
                    int offset = row * columnCount + column;
                    int vertexIndex = wallVertexIndices[grid.firstListIndex + offset];
                    positions[vertexIndex] = displaced[offset];
                    Vector3 alongDelta = displaced[row * columnCount + math.min(column + 1, columnCount - 1)] - displaced[row * columnCount + math.max(column - 1, 0)];
                    Vector3 upDelta = displaced[math.min(row + 1, rowCount - 1) * columnCount + column] - displaced[math.max(row - 1, 0) * columnCount + column];
                    Vector3 normal = Vector3.Cross(alongDelta, upDelta);
                    if (normal.sqrMagnitude < 1e-12f) continue;
                    normal.Normalize();
                    if (normal.x * outwardPerVertex[offset].x + normal.z * outwardPerVertex[offset].y < 0f) normal = -normal;
                    normals[vertexIndex] = normal;
                }
            }
        }
    }

    // A rounded shoulder that is never a knife edge: width wanders 0.6-1.25x along the run, with a 0.85-1.15x chunk jitter per 0.7 m cell.
    public static float ShoulderWidthAt(float2 worldXZ, float wallHeightMetres)
    {
        float wander = math.lerp(0.6f, 1.25f, SmoothValueNoise(worldXZ / ShoulderPresenceNoiseCellMetres, 11));
        int2 chunkCell = (int2)math.floor(worldXZ / ShoulderChunkCellMetres);
        float chunkFactor = math.lerp(0.85f, 1.15f, ReliefHash01(chunkCell.x, chunkCell.y, 43));
        return SharedRockFormation(wallHeightMetres).shoulderWidthMetres * wander * chunkFactor;
    }

    // 2 or 3 treads per 0.7 m chunk with risers softened over 15 % of the shoulder; reaches 1 before the end so the last tread is flat.
    private static float ShoulderStairFraction(float2 worldXZ, float rolledInFraction)
    {
        int2 chunkCell = (int2)math.floor(worldXZ / ShoulderChunkCellMetres);
        int stepCount = ReliefHash01(chunkCell.x, chunkCell.y, 44) > 0.5f ? 3 : 2;
        float riserSoftHalfWidth = 0.075f;
        float stair = 0f;
        for (int step = 0; step < stepCount; step++)
        {
            float jitter = (ReliefHash01(chunkCell.x, chunkCell.y, 50 + step) - 0.5f) * 0.3f;
            // A riser softened across 0 would push the top row off the outline and open the rim (fixture ShoulderRollsTheRim...).
            float riserCentre = math.max((step + 0.5f) / stepCount + jitter, riserSoftHalfWidth);
            stair += math.smoothstep(riserCentre - riserSoftHalfWidth, riserCentre + riserSoftHalfWidth, rolledInFraction) / stepCount;
        }
        return stair;
    }

    private static Vector3Int ReliefCoincidenceKey(Vector3 position)
    {
        return new Vector3Int(Mathf.RoundToInt(position.x * FootCoincidenceKeyScale), Mathf.RoundToInt(position.y * FootCoincidenceKeyScale), Mathf.RoundToInt(position.z * FootCoincidenceKeyScale));
    }

    private static uint ReliefHash(int cellX, int cellZ, int salt)
    {
        uint hash = (uint)cellX * 374761393u + (uint)cellZ * 668265263u + (uint)salt * 2246822519u;
        hash = (hash ^ (hash >> 13)) * 1274126177u;
        return hash ^ (hash >> 16);
    }

    private static float ReliefHash01(int cellX, int cellZ, int salt)
    {
        return (ReliefHash(cellX, cellZ, salt) & 0xFFFFFFu) / 16777216f;
    }

    private static float SmoothValueNoise(float2 point, int salt)
    {
        int2 cell = (int2)math.floor(point);
        float2 fraction = point - new float2(cell.x, cell.y);
        float2 blend = fraction * fraction * (3f - 2f * fraction);
        float lowerRow = math.lerp(ReliefHash01(cell.x, cell.y, salt), ReliefHash01(cell.x + 1, cell.y, salt), blend.x);
        float upperRow = math.lerp(ReliefHash01(cell.x, cell.y + 1, salt), ReliefHash01(cell.x + 1, cell.y + 1, salt), blend.x);
        return math.lerp(lowerRow, upperRow, blend.y);
    }

    // Fixed row count for shared vertices; rows bunch toward the foot and rim so a shoulder or skirt has geometry to bend.
    private static float ReliefRowFraction(int row)
    {
        if (row >= ReliefRowCount) return 1f;
        if (row <= ReliefEdgeZoneRowCount) return row * ReliefEdgeRowSpacingFraction;
        int rowsBelowTop = ReliefRowCount - row;
        if (rowsBelowTop <= ReliefEdgeZoneRowCount) return 1f - rowsBelowTop * ReliefEdgeRowSpacingFraction;
        float zoneStart = ReliefEdgeZoneRowCount * ReliefEdgeRowSpacingFraction;
        float middleRowCount = ReliefRowCount - 2 * ReliefEdgeZoneRowCount;
        return math.lerp(zoneStart, 1f - zoneStart, (row - ReliefEdgeZoneRowCount) / middleRowCount);
    }

    // 0..1 push for one wall point: blockiness 0 gives rounded vertical columns, 1 gives stepped blocks with ledges.
    private static float ReliefProfile(float2 worldXZ, float heightAboveFootMetres, float widthMetres, float blockiness)
    {
        float safeWidth = math.max(widthMetres, 0.05f);
        float2 scaled = worldXZ / safeWidth;
        int2 baseCell = (int2)math.floor(scaled);
        float nearestDistance = float.MaxValue;
        int2 nearestCell = baseCell;
        for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
        {
            for (int offsetX = -1; offsetX <= 1; offsetX++)
            {
                int2 cell = baseCell + new int2(offsetX, offsetZ);
                float2 featurePoint = new float2(cell.x + 0.1f + 0.8f * ReliefHash01(cell.x, cell.y, 1), cell.y + 0.1f + 0.8f * ReliefHash01(cell.x, cell.y, 2));
                float distance = math.length(scaled - featurePoint) * safeWidth;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearestCell = cell;
                }
            }
        }

        float columnProfile = 0f;
        if (blockiness < 1f)
        {
            float column = math.saturate(1f - nearestDistance / (0.55f * safeWidth));
            float cellStrength = 0.5f + 0.5f * ReliefHash01(nearestCell.x, nearestCell.y, 3);
            float heightVariation = 0.75f + 0.25f * math.sin(heightAboveFootMetres / 2.3f + ReliefHash01(nearestCell.x, nearestCell.y, 3) * 6.28f);
            columnProfile = math.sin(column * (math.PI * 0.5f)) * cellStrength * heightVariation;
        }

        float blockProfile = 0f;
        if (blockiness > 0f)
        {
            float bandMetres = 0.8f + 0.8f * ReliefHash01(nearestCell.x, nearestCell.y, 4);
            int band = (int)math.floor(heightAboveFootMetres / bandMetres);
            float metresIntoBand = heightAboveFootMetres - band * bandMetres;
            float lowerLevel = ReliefBlockLevel(nearestCell, band - 1);
            float upperLevel = ReliefBlockLevel(nearestCell, band);
            blockProfile = math.lerp(lowerLevel, upperLevel, math.smoothstep(0f, 0.06f, metresIntoBand));
        }

        return math.lerp(columnProfile, blockProfile, math.saturate(blockiness));
    }

    private static float ReliefBlockLevel(int2 cell, int band)
    {
        uint pick = ReliefHash(cell.x, cell.y, 100 + band) % 3u;
        return pick == 0u ? 0.3f : pick == 1u ? 0.6f : 1f;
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
            float2 lowerBound = math.min(math.min(segment.start, segment.end), math.min(segment.rimStart, segment.rimEnd));
            float2 upperBound = math.max(math.max(segment.start, segment.end), math.max(segment.rimStart, segment.rimEnd));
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
            float nearestFootWallHeight = 0f;
            float nearestRimWallHeight = 0f;
            for (int neighbourZ = vertexCellZ - 1; neighbourZ <= vertexCellZ + 1; neighbourZ++)
            {
                for (int neighbourX = vertexCellX - 1; neighbourX <= vertexCellX + 1; neighbourX++)
                {
                    if (!segmentBuckets.TryGetValue(BucketKey(neighbourX, neighbourZ), out List<int> nearbySegments)) continue;
                    for (int nearbyIndex = 0; nearbyIndex < nearbySegments.Count; nearbyIndex++)
                    {
                        WallFootSegment segment = context.wallFootSegments[nearbySegments[nearbyIndex]];
                        float wallHeightMetres = segment.rimHeightMetres - segment.footHeightMetres;
                        // The low side measures to the leaned foot line; the high side measures to the rim (the outline), not the foot.
                        float footSideDot = math.dot(vertexWorld - segment.start, segment.lowerNormal);
                        bool onLowSide = footSideDot >= -0.01f && position.y <= segment.footHeightMetres + ContactShadowHeightToleranceMetres;
                        if (onLowSide)
                        {
                            float2 footDelta = segment.end - segment.start;
                            float footParameter = math.saturate(math.dot(vertexWorld - segment.start, footDelta) / math.max(math.lengthsq(footDelta), 1e-9f));
                            float footDistance = math.length(vertexWorld - (segment.start + footDelta * footParameter));
                            if (footDistance < nearestDistance)
                            {
                                nearestDistance = footDistance;
                                nearestFootWallHeight = wallHeightMetres;
                            }
                        }
                        float rimSideDot = math.dot(vertexWorld - segment.rimStart, segment.lowerNormal);
                        bool onHighSide = rimSideDot <= 0.01f && math.abs(position.y - segment.rimHeightMetres) <= ContactShadowHeightToleranceMetres;
                        if (onHighSide)
                        {
                            float2 rimDelta = segment.rimEnd - segment.rimStart;
                            float rimParameter = math.saturate(math.dot(vertexWorld - segment.rimStart, rimDelta) / math.max(math.lengthsq(rimDelta), 1e-9f));
                            float rimDistance = math.length(vertexWorld - (segment.rimStart + rimDelta * rimParameter));
                            if (rimDistance < nearestRimDistance)
                            {
                                nearestRimDistance = rimDistance;
                                nearestRimWallHeight = wallHeightMetres;
                            }
                        }
                    }
                }
            }
            context.uvs2[vertexIndex] = new Vector2(nearestDistance, nearestRimDistance);
            context.uvs3[vertexIndex] = new Vector2(nearestFootWallHeight, nearestRimWallHeight);
        }
    }

    // Vertex order is start-bottom, end-bottom, end-top, start-top; (0,1,2) faces the left of start->end.
    private static void AddQuadIndices(List<int> indices, int firstVertex, bool facesLeft)
    {
        AddCellIndices(indices, firstVertex, firstVertex + 1, firstVertex + 2, firstVertex + 3, facesLeft);
    }

    // Corners in the same order as a wall quad: start-bottom, end-bottom, end-top, start-top.
    private static void AddCellIndices(List<int> indices, int startBottom, int endBottom, int endTop, int startTop, bool facesLeft)
    {
        if (facesLeft)
        {
            indices.Add(startBottom);
            indices.Add(endBottom);
            indices.Add(endTop);
            indices.Add(startBottom);
            indices.Add(endTop);
            indices.Add(startTop);
        }
        else
        {
            indices.Add(startBottom);
            indices.Add(endTop);
            indices.Add(endBottom);
            indices.Add(startBottom);
            indices.Add(startTop);
            indices.Add(endTop);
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
        mesh.SetUVs(3, context.uvs3);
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
