#if UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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
    // 256x256 row-major wall-distance field (R foot, G rim, B foot wall height, A rim wall height); null when the tile has no walls.
    public Color[] wallFieldPixels;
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
    public const int WallFieldResolution = 256;
    public const float WallFieldReachMetres = 4f;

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

    // Shipped formation scales chosen in look round 19 (2026-11-29); still settable from execute_code for A/B captures.
    public static float LookTuningShoulderScale = 1f;
    public static float LookTuningSkirtScale = 1f;
    // Vertical column relief (on). The course / block terms step with height (horizontal bands) and have their own scale (off).
    public static float LookTuningReliefScale = 1f;
    public static float LookTuningCourseReliefScale = 0f;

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

    // reliefMetres is the rock-mass amplitude: how far a mass at massLevel 1 stands proud of the base face.
    public const float FormationReliefPerWallMetre = 0.06f;
    public const float FormationReliefMinimumMetres = 0.06f;
    public const float FormationReliefMaximumMetres = 0.45f;
    public const float FormationColumnWidthPerWallMetre = 0.1f;
    public const float FormationMaximumColumnWidthMetres = 1.4f;
    public const float FormationShoulderPerWallMetre = 0.16f;
    public const float FormationShoulderMinimumMetres = 0.18f;
    public const float FormationShoulderMaximumMetres = 1.3f;
    public const float FormationShoulderCapPerWallMetre = 0.3f;
    public const float FormationSkirtPerWallMetre = 0.12f;
    public const float FormationSkirtMinimumMetres = 0.12f;
    public const float FormationSkirtMaximumMetres = 1f;
    public const float FormationSkirtCapPerWallMetre = 0.2f;
    public const float FormationBlockiness = 0.12f;
    public const float FormationMinimumColumnWidthMetres = 0.5f;
    public const float FormationLowWallReliefCapMetres = 0.18f;
    public const float FormationLowWallReliefPerWallMetre = 0.35f;
    public const float FormationLowWallBlockiness = 0.8f;
    public const float FormationBlockinessFadeStartWallMetres = 1f;
    public const float FormationBlockinessFadeLengthWallMetres = 3f;
    public const float ShoulderPresenceNoiseCellMetres = 2.2f;
    public const float ShoulderChunkCellMetres = 0.7f;
    public const float ShoulderChipNoiseCellMetres = 0.35f;
    public const float FormationMaximumWallHeightMetres = 12f;
    // Adaptive column spacing: dense at crevices and rib grooves so a bulge stays a smooth curve, sparse on broad swells.
    public const float ColumnSpacingDenseMetres = 0.06f;
    public const float ColumnSpacingSparseMetres = 0.22f;
    public const float RibGrooveSpacingMetres = 0.1f;
    public static bool LogBuildTimings = false;
    private const float ShoulderRiserSoftHalfWidthFraction = 0.075f;

    // Round 21: rock masses are an additively weighted Voronoi in world XZ, domain-warped so mass outlines wander. SmoothValueNoise clusters near 0.5,
    // so the effective warp slope is about a third of amplitude x pi / warp cell = 0.35 x 3.14 / 3 / 2.5 = 0.15.
    public const float ColumnWarpAmplitudeMassCells = 0.35f;
    public const float ColumnWarpCellMassCells = 2.5f;
    public const float MassCellPerWallMetre = 0.5f;
    public const float MassCellMinimumMetres = 0.9f;
    public const float MassCellMaximumMetres = 3.6f;
    public const float MassWeightFractionOfCell = 0.35f;
    public const float MassLevelMinimum = 0.5f;
    public const float MassLevelMaximum = 1.6f;
    public const float CreviceWidthPerDepth = 6f;
    public const float CreviceWidthMinimumMetres = 1.2f;
    public const float CreviceDepthMinimum01 = 0.15f;
    public const float ShallowCreviceThreshold01 = 0.5f;
    public const float RibMinimumWallMetres = 1.5f;
    public const float RibFullWallMetres = 3f;
    public const float RibAmplitudeFractionOfMass = 0.3f;
    // A low wall's head, toe and mass can sum to more than the wall can carry; the whole formation is capped at this fraction of wall height.
    public const float FormationMaximumDisplacementPerWallMetre = 0.75f;
    public const float CourseLedgeMinimumWallHeightMetres = 3f;
    public const float CourseLedgeFadeInWallMetres = 1f;
    // Round 16: 0.45 x relief (0.13 m on the 4 m outcrop) was sub-pixel; a joint step is now up to ~1.2 x relief.
    public const float CourseLedgeAmplitudeFraction = 1.1f;
    public const float ShoulderStairWeight = 0f;
    public const float CourseLedgeClearOfFootMetres = 0.5f;
    public const float CourseLedgeClearOfTopMetres = 0.6f;

    // The top wall row is tucked under the ground edge so the up-facing shoulder emerges from beneath it; otherwise grazing rays slip between ground edge and top row.
    public const float RimTuckInwardMetres = 0.08f;
    public const float RimTuckDropMetres = 0.04f;
    public const float RimArcStartDropMetres = WallOverlapMetres + RimTuckDropMetres;

    // Tests flip this to build a flat reference; the grid is still emitted so vertices pair up by index.
    public static bool SharedRockFormationEnabled = true;

    public static RockFormation SharedRockFormation(float wallHeightMetres)
    {
        float cappedHeight = math.clamp(wallHeightMetres, 0f, FormationMaximumWallHeightMetres);
        RockFormation formation = new RockFormation();
        // Round 20: one formation, scaled by height through clamps; low walls cap the radii so rim-to-toe run stays near half the height.
        formation.reliefMetres = math.clamp(FormationReliefPerWallMetre * cappedHeight, FormationReliefMinimumMetres, FormationReliefMaximumMetres);
        formation.columnWidthMetres = math.clamp(FormationColumnWidthPerWallMetre * cappedHeight, FormationMinimumColumnWidthMetres, FormationMaximumColumnWidthMetres);
        formation.blockiness = math.lerp(FormationLowWallBlockiness, FormationBlockiness, math.saturate((cappedHeight - FormationBlockinessFadeStartWallMetres) / FormationBlockinessFadeLengthWallMetres));
        formation.shoulderWidthMetres = math.min(math.clamp(FormationShoulderPerWallMetre * cappedHeight, FormationShoulderMinimumMetres, FormationShoulderMaximumMetres), FormationShoulderCapPerWallMetre * cappedHeight);
        formation.skirtWidthMetres = math.min(math.clamp(FormationSkirtPerWallMetre * cappedHeight, FormationSkirtMinimumMetres, FormationSkirtMaximumMetres), FormationSkirtCapPerWallMetre * cappedHeight);
        return formation;
    }

    public static float SharedFormationOutwardMetres(float wallHeightMetres)
    {
        RockFormation formation = SharedRockFormation(wallHeightMetres);
        return formation.shoulderWidthMetres + formation.reliefMetres;
    }

    // Fixed so neighbouring pieces share identical end vertices (no T-junctions).
    public const int ReliefRowCount = 30;
    public const int ShoulderRowIntervals = 14;
    public const int FootRowIntervals = 12;
    // The rounded zones turn the surface from the top's / ground's tangent to the face's tangent (the face leans TallWallLeanDegrees from vertical).
    private static readonly float RoundingEndAngleRadians = math.radians(90f - TallWallLeanDegrees);
    // Rows sit at depth zone x (k / intervals)^2: dense at the rim and foot where the surface turns fastest. Zone sizes scale with the formation, capped by wall height.
    public const float ShoulderZoneDepthPerShoulderWidth = 1.63f;
    public const float ShoulderZoneDepthMaximumPerWallMetre = 0.42f;
    public const float FootZoneHeightPerSkirtWidth = 1.55f;
    public const float FootZoneHeightMaximumPerWallMetre = 0.3f;
    // A mass's turn radius is width x multiplier; the multiplier is capped so the turn completes inside the zone (0.86 = 1 - cos(end angle)).
    public const float HeadTurnMultiplierMinimum = 0.35f;
    public const float HeadTurnMultiplierCap = 1.9f;
    public const float HeadRatioMinimum = 0.7f;
    public const float HeadRatioMaximum = 1.2f;
    public const float HeadReachMultiplierMinimum = 0.4f;
    public const float HeadReachMultiplierMaximum = 1.5f;
    public const float ToeTurnMultiplierMinimum = 0.5f;
    public const float ToeTurnMultiplierCap = 1.8f;
    public const float ToeRatioMinimum = 0.6f;
    public const float ToeRatioMaximum = 1.2f;
    public const float ToeReachMultiplierMinimum = 0.3f;
    public const float ToeReachMultiplierMaximum = 1.8f;
    public const float RoundingFullnessMinimum = 0.9f;
    public const float RoundingFullnessMaximum = 1.15f;
    private const float RoundingEndSineClearance = 0.86f;
    public const float ReliefLumpAmplitudeFraction = 0.25f;
    public const float ReliefLumpCellMetres = 1.9f;
    public const float ToeColumnPushFraction = 0.5f;

    private static float MeanToeReachMetres(float wallHeightMetres)
    {
        return SharedRockFormation(wallHeightMetres).skirtWidthMetres * LookTuningSkirtScale;
    }
    // Course joint rows are off (LookTuningCourseReliefScale 0); the first course starts this many foot-zone rows above the ground.
    private const int ReliefFootZoneRowCount = 3;
    private const float ReliefEdgeRowSpacingFraction = 0.025f;
    private static readonly float[] CourseJointFractions = { 0.3f, 0.52f, 0.74f };
    private const float CourseJointGapFraction = 0.016f;
    // Stacked-rock blocks: one level per course per block, blocks 1.2-2.6 m along the run, offset per course so joints do not line up.
    public const float CourseBlockMetres = 1.8f;
    public const float CourseFlushFraction = 0.3f;
    public const float CourseTilt = 0.3f;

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
        public List<Vector3> positions = new List<Vector3>(65536);
        public List<Vector3> normals = new List<Vector3>(65536);
        public List<Vector2> uvs = new List<Vector2>(65536);
        public List<Vector2> uvs1 = new List<Vector2>(65536);
        public List<Vector2> uvs2 = new List<Vector2>(65536);
        public List<Vector2> uvs3 = new List<Vector2>(65536);
        public List<bool> vertexIsWall = new List<bool>(65536);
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

    // Per-stage durations of the most recent Build, read by the orchestrator for the G2 budget.
    public static string LastBuildStageTimings = "";

    private static readonly string[] BuildStageNames = { "bucket", "cells", "weld", "taper", "lean", "uvContinuity", "relief", "creaseNormals", "contactShadow", "wallField", "tileMesh", "collider+offsets" };

    public static TerrainSurfaceTileBuild Build(TerrainTileData data, TerrainSurfaceField field, float verticalOffsetMetres)
    {
        System.Diagnostics.Stopwatch stageStopwatch = System.Diagnostics.Stopwatch.StartNew();
        List<double> stageCumulativeMilliseconds = new List<double>(BuildStageNames.Length);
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
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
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
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);

        // Only end columns: every shared point of two pieces is an end of both; an interior column at another plateau's wall end is a T-junction the lean/relief taper owns.
        WeldPieceEndColumns(context.positions, context.uvs, context.uvs1, context.wallVertexIndices, context.wallFootOutwardMetres, context.wallLeanDegrees, context.wallLowerDirections, context.wallReliefGrids);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        TaperLeanNearUnpartneredWallEnds(context.positions, context.uvs1, context.wallVertexIndices, context.wallFootOutwardMetres, context.wallReliefGrids, context.tileRootWorld, context.tileMin, context.tileMax, context.wallOutlineDistanceToUnpartneredEndMetres);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        List<int> pieceEndListIndices = new List<int>(context.wallReliefGrids.Count * 2 * ReliefRowCount);
        foreach (WallReliefGrid grid in context.wallReliefGrids)
        {
            for (int row = 0; row < grid.vertexRowCount; row++)
            {
                pieceEndListIndices.Add(grid.firstListIndex + row * grid.vertexColumnCount);
                pieceEndListIndices.Add(grid.firstListIndex + row * grid.vertexColumnCount + grid.vertexColumnCount - 1);
            }
        }
        ApplyFaceLean(context.positions, context.normals, context.wallVertexIndices, context.wallLowerDirections, context.wallFootOutwardMetres, context.wallLeanDegrees, pieceEndListIndices);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        MakeWallAlongUvContinuousAcrossMinorCreases(context.positions, context.normals, context.uvs, context.wallVertexIndices, context.wallPieceIndexPerListEntry, pieceEndListIndices);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        ApplyWallRelief(context.positions, context.normals, context.uvs, context.uvs1, context.wallVertexIndices, context.wallLowerDirections, context.wallOutlineDistanceToUnpartneredEndMetres, context.wallReliefGrids, context.tileRootWorld);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        List<int> pieceEndVertexIndices = new List<int>(pieceEndListIndices.Count);
        foreach (int pieceEndListIndex in pieceEndListIndices)
            pieceEndVertexIndices.Add(context.wallVertexIndices[pieceEndListIndex]);
        SmoothMinorWallCreaseNormals(context.positions, context.normals, context.wallVertexIndices, pieceEndVertexIndices);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        FillGroundContactShadowDistances(context);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        Color[] wallFieldPixels = BakeWallFieldPixels(context);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        TerrainSurfaceTileBuild result = new TerrainSurfaceTileBuild();
        result.wallFieldPixels = wallFieldPixels;
        result.tileMesh = CreateTileMesh(context);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        result.tallWallColliderMesh = CreateColliderMesh(context);
        result.surfaceOffsetMetres = SampleSurfaceOffsets(context);
        stageCumulativeMilliseconds.Add(stageStopwatch.Elapsed.TotalMilliseconds);
        System.Text.StringBuilder timingText = new System.Text.StringBuilder();
        double previousCumulativeMilliseconds = 0.0;
        for (int stageIndex = 0; stageIndex < stageCumulativeMilliseconds.Count; stageIndex++)
        {
            timingText.Append(BuildStageNames[stageIndex]).Append('=').Append((stageCumulativeMilliseconds[stageIndex] - previousCumulativeMilliseconds).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
            previousCumulativeMilliseconds = stageCumulativeMilliseconds[stageIndex];
        }
        timingText.Append("vertices=").Append(context.positions.Count);
        LastBuildStageTimings = timingText.ToString();
        if (LogBuildTimings)
            Debug.Log("[TerrainSurfaceTileMeshBuilder] tile build " + stageStopwatch.Elapsed.TotalMilliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " ms, " + context.wallVertexIndices.Count + " wall vertices");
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
        // Stable insertion sort: edge runs are tiny, and List.Sort is insertion sort (stable) at this size too.
        int pointCount = edgePoints.Count;
        float2[] sorted = new float2[pointCount];
        for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
        {
            float2 inserted = edgePoints[pointIndex];
            float insertedKey = alongX ? inserted.x : inserted.y;
            int slot = pointIndex;
            while (slot > 0)
            {
                float2 previous = sorted[slot - 1];
                float previousKey = alongX ? previous.x : previous.y;
                bool previousComesFirst = ascending ? previousKey.CompareTo(insertedKey) <= 0 : insertedKey.CompareTo(previousKey) <= 0;
                if (previousComesFirst) break;
                sorted[slot] = previous;
                slot--;
            }
            sorted[slot] = inserted;
        }
        for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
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
        float firstOffset = OffsetOnPieceSide(context.field, first, firstInteriorPoint);
        float secondOffset = OffsetOnPieceSide(context.field, second, secondInteriorPoint);
        float thirdOffset = OffsetOnPieceSide(context.field, third, thirdInteriorPoint);
        float lowestOffset = context.lowestOffsetInCellMetres;
        lowestOffset = math.min(lowestOffset, firstOffset);
        lowestOffset = math.min(lowestOffset, secondOffset);
        lowestOffset = math.min(lowestOffset, thirdOffset);
        context.lowestOffsetInCellMetres = lowestOffset;
        float firstHeight = context.data.SampleBilinear(first.x, first.y) + context.verticalOffsetMetres + firstOffset;
        float secondHeight = context.data.SampleBilinear(second.x, second.y) + context.verticalOffsetMetres + secondOffset;
        float thirdHeight = context.data.SampleBilinear(third.x, third.y) + context.verticalOffsetMetres + thirdOffset;

        Vector3 firstNormal;
        Vector3 secondNormal;
        Vector3 thirdNormal;
        if (onRamp)
        {
            Vector3 firstPoint = new Vector3(first.x, firstHeight, first.y);
            Vector3 secondPoint = new Vector3(second.x, secondHeight, second.y);
            Vector3 thirdPoint = new Vector3(third.x, thirdHeight, third.y);
            Vector3 faceNormal = Vector3.Cross(secondPoint - firstPoint, thirdPoint - firstPoint).normalized;
            if (faceNormal.y < 0f) faceNormal = -faceNormal;
            firstNormal = faceNormal;
            secondNormal = faceNormal;
            thirdNormal = faceNormal;
        }
        else
        {
            firstNormal = BaseTerrainNormal(context.data, first);
            secondNormal = BaseTerrainNormal(context.data, second);
            thirdNormal = BaseTerrainNormal(context.data, third);
        }

        context.groundIndices.Add(AddVertex(context, first, firstHeight, firstNormal));
        context.groundIndices.Add(AddVertex(context, second, secondHeight, secondNormal));
        context.groundIndices.Add(AddVertex(context, third, thirdHeight, thirdNormal));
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
            {
                // March by world-position-only spacing so neighbouring pieces and tiles agree; the last interval is snapped so the end column stays welded.
                List<float> columnFractions = new List<float>();
                columnFractions.Add(0f);
                float marchedMetres = 0f;
                while (true)
                {
                    float marchFraction = marchedMetres / length;
                    float marchSpacingMetres = WallColumnSpacingMetresAt(math.lerp(start, end, marchFraction), math.lerp(startWallHeight, endWallHeight, marchFraction));
                    // A NaN or non-positive spacing would stall the march forever.
                    if (!(marchSpacingMetres > 0f)) marchSpacingMetres = ColumnSpacingSparseMetres;
                    marchedMetres += marchSpacingMetres;
                    if (length - marchedMetres < 0.5f * marchSpacingMetres) break;
                    columnFractions.Add(marchedMetres / length);
                }
                columnFractions.Add(1f);
                int columnCount = columnFractions.Count - 1;
                WallReliefGrid grid = new WallReliefGrid();
                grid.firstListIndex = context.wallVertexIndices.Count;
                grid.vertexColumnCount = columnCount + 1;
                grid.vertexRowCount = ReliefRowCount + 1;
                context.wallReliefGrids.Add(grid);
                int columnVertexCount = columnCount + 1;
                float2[] columnWorlds = new float2[columnVertexCount];
                float[] columnBottomHeights = new float[columnVertexCount];
                float[] columnTopHeights = new float[columnVertexCount];
                float[] columnWallHeights = new float[columnVertexCount];
                float[] columnAlongs = new float[columnVertexCount];
                float[] columnLeanDegreesValues = new float[columnVertexCount];
                float[] columnFullFootOutwards = new float[columnVertexCount];
                for (int column = 0; column < columnVertexCount; column++)
                {
                    float columnFraction = columnFractions[column];
                    float wallHeight = math.lerp(startWallHeight, endWallHeight, columnFraction);
                    float columnVisibleHeightMetres = math.max(0f, wallHeight - 2f * WallOverlapMetres);
                    float columnLeanDegrees = LeanDegreesClampedForVisibleHeight(columnVisibleHeightMetres);
                    columnWorlds[column] = column == columnVertexCount - 1 ? end : math.lerp(start, end, columnFraction);
                    columnBottomHeights[column] = math.lerp(startBottom, endBottom, columnFraction);
                    columnTopHeights[column] = math.lerp(startTop, endTop, columnFraction);
                    columnWallHeights[column] = wallHeight;
                    columnAlongs[column] = math.lerp(startAlong, endAlong, columnFraction);
                    columnLeanDegreesValues[column] = columnLeanDegrees;
                    columnFullFootOutwards[column] = columnVisibleHeightMetres * math.tan(math.radians(columnLeanDegrees));
                }
                for (int row = 0; row <= ReliefRowCount; row++)
                {
                    for (int column = 0; column < columnVertexCount; column++)
                    {
                        float wallHeight = columnWallHeights[column];
                        float rowFraction = ReliefRowFraction(row, wallHeight);
                        float rowFootScale = 1f - rowFraction;
                        AddWallVertex(context, columnWorlds[column], math.lerp(columnBottomHeights[column], columnTopHeights[column], rowFraction), wallNormal, columnAlongs[column], rowFraction * wallHeight, wallHeight, lowerDirection, rowFootScale * columnFullFootOutwards[column], columnLeanDegreesValues[column], wallSkinId);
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
            // The visible toe is the lean foot plus the toe flare's mean reach; the wall field's foot line follows it.
            footSegment.start = start + lowerDirection * (startFootOutwardMetres + MeanToeReachMetres(startWallHeight));
            footSegment.end = end + lowerDirection * (endFootOutwardMetres + MeanToeReachMetres(endWallHeight));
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
    public const float TallWallLeanDegrees = 8f;

    // Round 12 (D-23): one angle for every wall, so the foot sits 0.14 x height out from the rim; a 0.6 m step has a 0.08 m riser, not an apron (was 63 deg, 1.2 m out).
    public static float FaceLeanDegreesForWallHeight(float visibleWallHeightMetres)
    {
        return TallWallLeanDegrees;
    }

    private static float LeanDegreesClampedForVisibleHeight(float visibleWallHeightMetres)
    {
        return math.clamp(FaceLeanDegreesForWallHeight(visibleWallHeightMetres), 0f, MaxFaceLeanDegrees);
    }
    private const float FootCoincidenceKeyScale = 1000f;

    // Feet of adjacent pieces share one mitre offset so they stay coincident and a convex corner does not open a wedge of ground.
    public static void ApplyFaceLean(List<Vector3> positions, List<Vector3> normals, List<int> wallVertexIndices, List<Vector2> lowerDirections, List<float> footOutwardMetres, List<float> leanDegrees)
    {
        ApplyFaceLean(positions, normals, wallVertexIndices, lowerDirections, footOutwardMetres, leanDegrees, null);
    }

    // Only relief-grid end columns can coincide with another piece's vertex, so only the candidates are grouped; every other foot vertex is a group of one. Null groups everything.
    public static void ApplyFaceLean(List<Vector3> positions, List<Vector3> normals, List<int> wallVertexIndices, List<Vector2> lowerDirections, List<float> footOutwardMetres, List<float> leanDegrees, List<int> coincidentCandidateListIndices)
    {
        bool[] isCoincidentCandidate = null;
        if (coincidentCandidateListIndices != null)
        {
            isCoincidentCandidate = new bool[wallVertexIndices.Count];
            foreach (int candidateListIndex in coincidentCandidateListIndices)
                isCoincidentCandidate[candidateListIndex] = true;
        }

        Dictionary<Vector3Int, List<int>> footGroups = new Dictionary<Vector3Int, List<int>>();
        for (int listIndex = 0; listIndex < wallVertexIndices.Count; listIndex++)
        {
            if (footOutwardMetres[listIndex] <= 0f) continue;
            if (isCoincidentCandidate != null && !isCoincidentCandidate[listIndex])
            {
                Vector2 ownDirection = lowerDirections[listIndex];
                if (ownDirection.sqrMagnitude < 1e-8f) continue;
                Vector2 ownMitre = ownDirection.normalized;
                float ownMitreScale = 1f / Mathf.Max(Vector2.Dot(ownMitre, ownDirection), 0.5f);
                Vector2 ownOffset = ownMitre * (footOutwardMetres[listIndex] * ownMitreScale);
                int ownVertexIndex = wallVertexIndices[listIndex];
                Vector3 ownPosition = positions[ownVertexIndex];
                ownPosition.x += ownOffset.x;
                ownPosition.z += ownOffset.y;
                positions[ownVertexIndex] = ownPosition;
                continue;
            }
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
        SmoothMinorWallCreaseNormals(positions, normals, wallVertexIndices, wallVertexIndices);
    }

    // Only piece-end column vertices can coincide with another piece, so the caller may pass just those vertex indices.
    public static void SmoothMinorWallCreaseNormals(List<Vector3> positions, List<Vector3> normals, List<int> wallVertexIndices, List<int> groupedVertexIndices)
    {
        float minimumDot = Mathf.Cos(MinorCreaseMaxDegrees * Mathf.Deg2Rad);
        Dictionary<Vector3Int, List<int>> groups = new Dictionary<Vector3Int, List<int>>();
        for (int groupedIndex = 0; groupedIndex < groupedVertexIndices.Count; groupedIndex++)
        {
            int vertexIndex = groupedVertexIndices[groupedIndex];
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
        MakeWallAlongUvContinuousAcrossMinorCreases(positions, normals, uvs, wallVertexIndices, pieceIndexPerListEntry, null);
    }

    // groupedListIndices (null = every entry) limits the coincidence search to piece-end columns; the offset still shifts every entry.
    public static void MakeWallAlongUvContinuousAcrossMinorCreases(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> wallVertexIndices, List<int> pieceIndexPerListEntry, List<int> groupedListIndices)
    {
        int listEntryCount = math.min(wallVertexIndices.Count, pieceIndexPerListEntry.Count);
        int pieceCount = 0;
        for (int listIndex = 0; listIndex < listEntryCount; listIndex++)
            pieceCount = math.max(pieceCount, pieceIndexPerListEntry[listIndex] + 1);
        if (pieceCount < 2) return;
        float minimumDot = Mathf.Cos(MinorCreaseMaxDegrees * Mathf.Deg2Rad);
        Dictionary<Vector3Int, List<int>> groups = new Dictionary<Vector3Int, List<int>>();
        int groupedEntryCount = groupedListIndices == null ? listEntryCount : groupedListIndices.Count;
        for (int groupedIndex = 0; groupedIndex < groupedEntryCount; groupedIndex++)
        {
            int listIndex = groupedListIndices == null ? groupedIndex : groupedListIndices[groupedIndex];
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
                if (!IsPieceEndColumn(grid, offset)) continue;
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

        const float endBucketCellMetres = 4f;
        Dictionary<Vector2Int, List<float2>> endsByCell = new Dictionary<Vector2Int, List<float2>>();
        int endsMinCellX = int.MaxValue;
        int endsMinCellZ = int.MaxValue;
        int endsMaxCellX = int.MinValue;
        int endsMaxCellZ = int.MinValue;
        foreach (float2 endWorld in unpartneredEndsWorld)
        {
            Vector2Int endCell = new Vector2Int((int)math.floor(endWorld.x / endBucketCellMetres), (int)math.floor(endWorld.y / endBucketCellMetres));
            List<float2> bucket;
            if (!endsByCell.TryGetValue(endCell, out bucket))
            {
                bucket = new List<float2>(2);
                endsByCell[endCell] = bucket;
            }
            bucket.Add(endWorld);
            endsMinCellX = math.min(endsMinCellX, endCell.x);
            endsMinCellZ = math.min(endsMinCellZ, endCell.y);
            endsMaxCellX = math.max(endsMaxCellX, endCell.x);
            endsMaxCellZ = math.max(endsMaxCellZ, endCell.y);
        }

        foreach (WallReliefGrid grid in reliefGrids)
        {
            for (int column = 0; column < grid.vertexColumnCount; column++)
            {
                Vector3 columnPosition = positions[wallVertexIndices[grid.firstListIndex + column]];
                float2 worldXZ = new float2(columnPosition.x + tileRootWorld.x, columnPosition.z + tileRootWorld.y);
                int queryCellX = (int)math.floor(worldXZ.x / endBucketCellMetres);
                int queryCellZ = (int)math.floor(worldXZ.y / endBucketCellMetres);
                int maxRing = math.max(math.max(math.abs(queryCellX - endsMinCellX), math.abs(queryCellX - endsMaxCellX)), math.max(math.abs(queryCellZ - endsMinCellZ), math.abs(queryCellZ - endsMaxCellZ)));
                float nearestMetres = float.MaxValue;
                for (int ring = 0; ring <= maxRing; ring++)
                {
                    if (ring > 1 && (ring - 1) * endBucketCellMetres > nearestMetres) break;
                    for (int cellZ = queryCellZ - ring; cellZ <= queryCellZ + ring; cellZ++)
                    {
                        bool edgeRow = cellZ == queryCellZ - ring || cellZ == queryCellZ + ring;
                        int step = edgeRow || ring == 0 ? 1 : 2 * ring;
                        for (int cellX = queryCellX - ring; cellX <= queryCellX + ring; cellX += step)
                        {
                            List<float2> bucket;
                            if (!endsByCell.TryGetValue(new Vector2Int(cellX, cellZ), out bucket)) continue;
                            foreach (float2 endWorld in bucket)
                                nearestMetres = math.min(nearestMetres, math.distance(worldXZ, endWorld));
                        }
                    }
                }

                for (int row = 0; row < grid.vertexRowCount; row++)
                {
                    int listIndex = grid.firstListIndex + row * grid.vertexColumnCount + column;
                    int vertexIndex = wallVertexIndices[listIndex];
                    outlineDistanceToUnpartneredEndMetres[listIndex] = nearestMetres;
                    float wallHeightMetres = uvs1[vertexIndex].x;
                    float fullFootOutwardMetres = wallHeightMetres * math.tan(math.radians(FaceLeanDegreesForWallHeight(wallHeightMetres)));
                    footOutwardMetres[listIndex] *= math.smoothstep(0f, math.max(1f, 1.5f * fullFootOutwardMetres), nearestMetres);
                }
            }
        }
    }

    // Offsets are measured from the vertex positions before relief, in world metres, so the same wall point gets the same push in every tile.
    public static void ApplyWallRelief(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<Vector2> uvs1, List<int> wallVertexIndices, List<Vector2> lowerDirections, List<float> outlineDistanceToUnpartneredEndMetres, List<WallReliefGrid> reliefGrids, float2 tileRootWorld)
    {
        if (reliefGrids.Count == 0) return;
        Dictionary<long, Vector2> outwardSumByPosition = new Dictionary<long, Vector2>();
        int largestEntryCount = 0;
        int largestColumnCount = 0;
        foreach (WallReliefGrid grid in reliefGrids)
        {
            int gridColumnCount = grid.vertexColumnCount;
            int entryCount = gridColumnCount * grid.vertexRowCount;
            if (entryCount > largestEntryCount) largestEntryCount = entryCount;
            if (gridColumnCount > largestColumnCount) largestColumnCount = gridColumnCount;
            for (int offset = 0; offset < entryCount; offset++)
            {
                int offsetColumn = offset % gridColumnCount;
                if (offsetColumn != 0 && offsetColumn != gridColumnCount - 1) continue;
                int listIndex = grid.firstListIndex + offset;
                long key = PackReliefCoincidenceKey(positions[wallVertexIndices[listIndex]]);
                Vector2 sum;
                outwardSumByPosition.TryGetValue(key, out sum);
                outwardSumByPosition[key] = sum + lowerDirections[listIndex];
            }
        }

        // Scratch arrays are shared across grids; every entry used is overwritten before it is read.
        Vector3[] displaced = new Vector3[largestEntryCount];
        Vector2[] outwardPerVertex = new Vector2[largestEntryCount];
        WallReliefColumn[] reliefColumns = new WallReliefColumn[largestColumnCount];
        foreach (WallReliefGrid grid in reliefGrids)
        {
            int columnCount = grid.vertexColumnCount;
            int rowCount = grid.vertexRowCount;
            int gridEntryCount = columnCount * rowCount;
            // Column terms use the top-row (outline) position: at the leaned XZ a relief column changed Voronoi cell partway down a leaned face; per column it follows the face and costs a fraction.
            for (int column = 0; column < columnCount; column++)
            {
                int topVertexIndex = wallVertexIndices[grid.firstListIndex + (rowCount - 1) * columnCount + column];
                Vector3 topPosition = positions[topVertexIndex];
                reliefColumns[column] = ComputeWallReliefColumn(new float2(topPosition.x + tileRootWorld.x, topPosition.z + tileRootWorld.y), uvs1[topVertexIndex].x);
            }
            int columnOfOffset = 0;
            for (int offset = 0; offset < gridEntryCount; offset++)
            {
                int listIndex = grid.firstListIndex + offset;
                int wallVertexIndex = wallVertexIndices[listIndex];
                Vector3 position = positions[wallVertexIndex];
                Vector2 lowerDirection = lowerDirections[listIndex];
                Vector2 outward = (columnOfOffset == 0 || columnOfOffset == columnCount - 1) ? outwardSumByPosition[PackReliefCoincidenceKey(position)] : lowerDirection;
                outward = outward.sqrMagnitude < 1e-8f ? lowerDirection : outward.normalized;
                outwardPerVertex[offset] = outward;
                float heightAboveFoot = uvs[wallVertexIndex].y;
                float wallHeightMetres = uvs1[wallVertexIndex].x;
                WallReliefColumn reliefColumn = reliefColumns[columnOfOffset];
                columnOfOffset = columnOfOffset + 1 == columnCount ? 0 : columnOfOffset + 1;
                int rowFromFoot = offset / columnCount;
                int rowsBelowTop = rowCount - 1 - rowFromFoot;
                RockFormation formation = reliefColumn.formation;
                float zoneWeight = 1f;
                float shoulderOutward;
                if (rowsBelowTop <= ShoulderRowIntervals)
                {
                    float turnFraction = (float)rowsBelowTop / ShoulderRowIntervals;
                    float rowDepth = ShoulderRowDepthMetres(formation, reliefColumn.wallHeightMetres, rowsBelowTop);
                    shoulderOutward = RoundedHeadOutwardMetres(reliefColumn.shoulderWidth, reliefColumn.headDepthMetres, reliefColumn.headFullness, rowDepth);
                    // Column relief grows from nothing at the rim row (which stays welded to the outline) to full at the shoulder's lower end.
                    zoneWeight = ScalarSmoothstep(0f, 1f, turnFraction);
                }
                else
                {
                    shoulderOutward = RoundedHeadOutwardMetres(reliefColumn.shoulderWidth, reliefColumn.headDepthMetres, reliefColumn.headFullness, 1e6f);
                }

                float skirtOutward = 0f;
                if (rowFromFoot <= FootRowIntervals)
                {
                    float turnFraction = (float)rowFromFoot / FootRowIntervals;
                    float nominalHeight = FootRowHeightMetres(formation, reliefColumn.wallHeightMetres, rowFromFoot);
                    skirtOutward = RoundedToeOutwardMetres(reliefColumn.skirtWidth, reliefColumn.toeDepthMetres, reliefColumn.toeFullness, nominalHeight);
                    // Buttress toes push out by up to half the column amplitude and merge into the face over the flare.
                    zoneWeight = math.lerp(ToeColumnPushFraction, 1f, ScalarSmoothstep(0f, 1f, turnFraction));
                }

                float reliefOutward = 0f;
                if (formation.reliefMetres > 0f)
                {
                    float profile = MassReliefProfileForRow(reliefColumn, heightAboveFoot);
                    float lump = (SmoothValueNoise(reliefColumn.worldXZ / ReliefLumpCellMetres + new float2(heightAboveFoot * 0.35f, heightAboveFoot * 0.6f), 91) - 0.5f) * 2.2f;
                    reliefOutward = formation.reliefMetres * (profile + ReliefLumpAmplitudeFraction * lump) * zoneWeight;
                }

                // Lean was already tapered toward unpartnered ends; relief fades over the same outline distance.
                float tJunctionTaper = ScalarSmoothstep(0f, formation.columnWidthMetres > 1f ? formation.columnWidthMetres : 1f, outlineDistanceToUnpartneredEndMetres[listIndex]);
                shoulderOutward *= tJunctionTaper * LookTuningShoulderScale;
                skirtOutward *= tJunctionTaper * LookTuningSkirtScale;
                reliefOutward *= tJunctionTaper * LookTuningReliefScale;
                float magnitude = math.min(shoulderOutward + skirtOutward + reliefOutward, FormationMaximumDisplacementPerWallMetre * reliefColumn.wallHeightMetres);
                if (!SharedRockFormationEnabled)
                {
                    magnitude = 0f;
                    reliefOutward = 0f;
                }
                float tuckInward = 0f;
                float tuckDrop = 0f;
                if (SharedRockFormationEnabled && rowsBelowTop == 0)
                {
                    tuckInward = RimTuckInwardMetres * tJunctionTaper;
                    tuckDrop = (WallOverlapMetres + RimTuckDropMetres) * tJunctionTaper;
                }
                displaced[offset] = new Vector3(position.x + outward.x * (magnitude - tuckInward), position.y - tuckDrop, position.z + outward.y * (magnitude - tuckInward));
                uvs1[wallVertexIndex] = new Vector2(wallHeightMetres, 1f + ScalarSaturate(reliefOutward / (formation.reliefMetres > 1e-4f ? formation.reliefMetres : 1e-4f)));
            }

            for (int row = 0; row < rowCount; row++)
            {
                for (int column = 0; column < columnCount; column++)
                {
                    int offset = row * columnCount + column;
                    int vertexIndex = wallVertexIndices[grid.firstListIndex + offset];
                    positions[vertexIndex] = displaced[offset];
                    Vector3 alongNext = displaced[row * columnCount + (column + 1 < columnCount ? column + 1 : columnCount - 1)];
                    Vector3 alongPrevious = displaced[row * columnCount + (column > 0 ? column - 1 : 0)];
                    // Rows 0 and 1 straddle the ground line (row 0 is the buried overlap), so both take the row 1-2 tangent and the toe lights like the flare, not like a vertical step.
                    int rowBelow = row > 1 ? row - 1 : 1;
                    int rowAbove = row > 1 ? (row + 1 < rowCount ? row + 1 : rowCount - 1) : 2;
                    Vector3 upNext = displaced[rowAbove * columnCount + column];
                    Vector3 upPrevious = displaced[rowBelow * columnCount + column];

                    float alongX = alongNext.x - alongPrevious.x;
                    float alongY = alongNext.y - alongPrevious.y;
                    float alongZ = alongNext.z - alongPrevious.z;
                    float upX = upNext.x - upPrevious.x;
                    float upY = upNext.y - upPrevious.y;
                    float upZ = upNext.z - upPrevious.z;
                    float normalX = alongY * upZ - alongZ * upY;
                    float normalY = alongZ * upX - alongX * upZ;
                    float normalZ = alongX * upY - alongY * upX;
                    float squaredLength = normalX * normalX + normalY * normalY + normalZ * normalZ;
                    if (squaredLength < 1e-12f) continue;
                    // Matches Vector3.Normalize, which returns zero below 1e-5 length.
                    float length = (float)System.Math.Sqrt(squaredLength);
                    if (length > 1e-5f)
                    {
                        normalX /= length;
                        normalY /= length;
                        normalZ /= length;
                    }
                    else
                    {
                        normalX = 0f;
                        normalY = 0f;
                        normalZ = 0f;
                    }
                    Vector2 outwardHere = outwardPerVertex[offset];
                    if (normalX * outwardHere.x + normalZ * outwardHere.y < 0f)
                    {
                        normalX = -normalX;
                        normalY = -normalY;
                        normalZ = -normalZ;
                    }
                    normals[vertexIndex] = new Vector3(normalX, normalY, normalZ);
                }
            }

            RemapUvsToDisplacedArcLength(grid, displaced, wallVertexIndices, uvs);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ScalarDistance(Vector3 first, Vector3 second)
    {
        float deltaX = first.x - second.x;
        float deltaY = first.y - second.y;
        float deltaZ = first.z - second.z;
        return (float)System.Math.Sqrt(deltaX * deltaX + deltaY * deltaY + deltaZ * deltaZ);
    }

    private static long PackReliefCoincidenceKey(Vector3 position)
    {
        const int Bias = 1 << 20;
        long keyX = Mathf.RoundToInt(position.x * FootCoincidenceKeyScale) + Bias;
        long keyY = Mathf.RoundToInt(position.y * FootCoincidenceKeyScale) + Bias;
        long keyZ = Mathf.RoundToInt(position.z * FootCoincidenceKeyScale) + Bias;
        return (keyX << 42) | (keyY << 21) | keyZ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ScalarSaturate(float value)
    {
        return value < 0f ? 0f : (value > 1f ? 1f : value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ScalarLerp(float from, float to, float fraction)
    {
        return from + (to - from) * fraction;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ScalarSmoothstep(float edgeLow, float edgeHigh, float value)
    {
        float fraction = ScalarSaturate((value - edgeLow) / (edgeHigh - edgeLow));
        return fraction * fraction * (3f - 2f * fraction);
    }

    // Uv laid before displacement streaks along relief columns; re-spacing by displaced arc length keeps both end values, so pieces stay continuous.
    private static void RemapUvsToDisplacedArcLength(WallReliefGrid grid, Vector3[] displaced, List<int> wallVertexIndices, List<Vector2> uvs)
    {
        int columnCount = grid.vertexColumnCount;
        int rowCount = grid.vertexRowCount;
        float[] cumulativeLength = new float[math.max(columnCount, rowCount)];
        for (int row = 0; row < rowCount; row++)
        {
            int firstVertexIndex = wallVertexIndices[grid.firstListIndex + row * columnCount];
            int lastVertexIndex = wallVertexIndices[grid.firstListIndex + row * columnCount + columnCount - 1];
            float startValue = uvs[firstVertexIndex].x;
            float endValue = uvs[lastVertexIndex].x;
            float totalLength = 0f;
            for (int column = 1; column < columnCount; column++)
            {
                totalLength += ScalarDistance(displaced[row * columnCount + column], displaced[row * columnCount + column - 1]);
                cumulativeLength[column] = totalLength;
            }
            if (totalLength < 1e-5f) continue;
            for (int column = 1; column < columnCount - 1; column++)
            {
                int vertexIndex = wallVertexIndices[grid.firstListIndex + row * columnCount + column];
                Vector2 uv = uvs[vertexIndex];
                uv.x = math.lerp(startValue, endValue, cumulativeLength[column] / totalLength);
                uvs[vertexIndex] = uv;
            }
        }

        for (int column = 0; column < columnCount; column++)
        {
            int firstVertexIndex = wallVertexIndices[grid.firstListIndex + column];
            int lastVertexIndex = wallVertexIndices[grid.firstListIndex + (rowCount - 1) * columnCount + column];
            float startValue = uvs[firstVertexIndex].y;
            float endValue = uvs[lastVertexIndex].y;
            float totalLength = 0f;
            for (int row = 1; row < rowCount; row++)
            {
                totalLength += ScalarDistance(displaced[row * columnCount + column], displaced[(row - 1) * columnCount + column]);
                cumulativeLength[row] = totalLength;
            }
            if (totalLength < 1e-5f) continue;
            for (int row = 1; row < rowCount - 1; row++)
            {
                int vertexIndex = wallVertexIndices[grid.firstListIndex + row * columnCount + column];
                Vector2 uv = uvs[vertexIndex];
                uv.y = math.lerp(startValue, endValue, cumulativeLength[row] / totalLength);
                uvs[vertexIndex] = uv;
            }
        }
    }

    private struct WallReliefColumn
    {
        public RockFormation formation;
        public float shoulderWidth;
        public float headDepthMetres;
        public float headFullness;
        public int stairStepCount;
        public float3 stairRiserCentres;
        public float skirtWidth;
        public float toeDepthMetres;
        public float toeFullness;
        public int2 nearestCell;
        public float columnShape;
        public float phaseRadians;
        public float bandMetres;
        public float wallHeightMetres;
        public float4 courseLevels;
        public float2 worldXZ;
        public float massLevel;
        public float creviceSwell01;
        public float pairCreviceDepth01;
    }

    // Per-cell 0..1 draws that become one rock mass's head, toe and height; blended between the two nearest cells before use.
    private struct WallMassCell
    {
        public float level;
        public float headTurn01;
        public float headRatio01;
        public float headFullness01;
        public float toeTurn01;
        public float toeRatio01;
        public float toeFullness01;
    }

    private static WallMassCell DrawWallMassCell(int2 cell)
    {
        WallMassCell massCell = new WallMassCell();
        massCell.level = math.lerp(MassLevelMinimum, MassLevelMaximum, ReliefHash01(cell.x, cell.y, 11));
        massCell.headTurn01 = ReliefHash01(cell.x, cell.y, 12);
        massCell.headRatio01 = ReliefHash01(cell.x, cell.y, 13);
        massCell.headFullness01 = ReliefHash01(cell.x, cell.y, 14);
        massCell.toeTurn01 = ReliefHash01(cell.x, cell.y, 15);
        massCell.toeRatio01 = ReliefHash01(cell.x, cell.y, 16);
        massCell.toeFullness01 = ReliefHash01(cell.x, cell.y, 17);
        return massCell;
    }

    // SmoothValueNoise clusters near 0.5; the gain spreads it so shapes use their whole range.
    private static float GainedNoise(float2 worldXZ, float cellMetres, int salt)
    {
        return math.saturate(0.5f + (SmoothValueNoise(worldXZ / cellMetres, salt) - 0.5f) * 2.4f);
    }

    private struct WallMassNeighbourhood
    {
        public float massCellMetres;
        public int2 nearestCell;
        public int2 secondNearestCell;
        public float nearestDistance;
        public float secondNearestDistance;
    }

    // Shared by the relief column and the column-placement march so dense zones land exactly on the crevices.
    private static WallMassNeighbourhood ResolveWallMassNeighbourhood(float2 worldXZ, float wallHeightMetres)
    {
        float massCellMetres = math.clamp(MassCellPerWallMetre * wallHeightMetres, MassCellMinimumMetres, MassCellMaximumMetres);
        float warpCellMetres = ColumnWarpCellMassCells * massCellMetres;
        float2 warpOffset = new float2(SmoothValueNoise(worldXZ / warpCellMetres, 61), SmoothValueNoise(worldXZ / warpCellMetres, 62));
        warpOffset = (warpOffset - 0.5f) * (2f * ColumnWarpAmplitudeMassCells * massCellMetres);
        float2 scaled = (worldXZ + warpOffset) / massCellMetres;
        int2 baseCell = (int2)math.floor(scaled);
        float nearestDistance = float.MaxValue;
        float secondNearestDistance = float.MaxValue;
        int2 nearestCell = baseCell;
        int2 secondNearestCell = baseCell;
        for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
        {
            for (int offsetX = -1; offsetX <= 1; offsetX++)
            {
                int2 cell = baseCell + new int2(offsetX, offsetZ);
                float2 featurePoint = new float2(cell.x + 0.1f + 0.8f * ReliefHash01(cell.x, cell.y, 1), cell.y + 0.1f + 0.8f * ReliefHash01(cell.x, cell.y, 2));
                // Additive weight: a heavier cell claims more ground, so neighbouring masses have clearly unequal widths.
                float weightMetres = MassWeightFractionOfCell * massCellMetres * ReliefHash01(cell.x, cell.y, 5);
                float distance = math.length(scaled - featurePoint) * massCellMetres - weightMetres;
                if (distance < nearestDistance)
                {
                    secondNearestDistance = nearestDistance;
                    secondNearestCell = nearestCell;
                    nearestDistance = distance;
                    nearestCell = cell;
                }
                else if (distance < secondNearestDistance)
                {
                    secondNearestDistance = distance;
                    secondNearestCell = cell;
                }
            }
        }

        WallMassNeighbourhood neighbourhood = new WallMassNeighbourhood();
        neighbourhood.massCellMetres = massCellMetres;
        neighbourhood.nearestCell = nearestCell;
        neighbourhood.secondNearestCell = secondNearestCell;
        neighbourhood.nearestDistance = nearestDistance;
        neighbourhood.secondNearestDistance = secondNearestDistance;
        return neighbourhood;
    }

    // Spacing rule: a crevice valley of width W bends the profile over about W, so spacing is fully dense for gap under 0.6 W and blends to sparse by 1.2 W;
    // rib grooves (walls over RibMinimumWallMetres) pull spacing down to RibGrooveSpacingMetres where the rib noise is steepest.
    public static float WallColumnSpacingMetresAt(float2 worldXZ, float wallHeightMetres)
    {
        WallMassNeighbourhood neighbourhood = ResolveWallMassNeighbourhood(worldXZ, wallHeightMetres);
        float massAmplitude = SharedRockFormation(wallHeightMetres).reliefMetres;
        float pairHash = ReliefHash01(neighbourhood.nearestCell.x + neighbourhood.secondNearestCell.x, neighbourhood.nearestCell.y + neighbourhood.secondNearestCell.y, 6);
        float pairCreviceDepth01 = CreviceDepthMinimum01 + (1f - CreviceDepthMinimum01) * pairHash * pairHash * pairHash;
        float widthLevel = 0.5f * (DrawWallMassCell(neighbourhood.nearestCell).level + DrawWallMassCell(neighbourhood.secondNearestCell).level);
        float creviceWidthMetres = math.max(CreviceWidthPerDepth * massAmplitude * widthLevel * pairCreviceDepth01, CreviceWidthMinimumMetres);
        float gapMetres = neighbourhood.secondNearestDistance - neighbourhood.nearestDistance;
        float creviceCloseness01 = 1f - math.smoothstep(0.6f * creviceWidthMetres, 1.2f * creviceWidthMetres, gapMetres);
        float spacingMetres = math.lerp(ColumnSpacingSparseMetres, ColumnSpacingDenseMetres, creviceCloseness01);
        float ribPresence01 = math.smoothstep(RibMinimumWallMetres, RibFullWallMetres, wallHeightMetres);
        if (ribPresence01 > 0f)
        {
            float ribShape01 = math.smoothstep(0.35f, 0.8f, SmoothValueNoise(worldXZ / 0.7f, 71));
            float ribSteepness01 = 1f - math.abs(2f * ribShape01 - 1f);
            spacingMetres = math.min(spacingMetres, math.lerp(ColumnSpacingSparseMetres, RibGrooveSpacingMetres, ribPresence01 * ribSteepness01));
        }
        return math.clamp(spacingMetres, ColumnSpacingDenseMetres, ColumnSpacingSparseMetres);
    }

    // Debug measurement only: columns per metre along a straight world line using the same spacing function.
    public static void WallColumnsPerMetreStatistics(float wallHeightMetres, float runMetres, out float averagePerMetre, out float maximumPerMetre)
    {
        float2 startPoint = new float2(37.3f, -12.9f);
        float2 direction = new float2(0.8f, 0.6f);
        float position = 0f;
        int columnCount = 0;
        float maximum = 0f;
        while (position < runMetres)
        {
            float spacingMetres = WallColumnSpacingMetresAt(startPoint + direction * position, wallHeightMetres);
            maximum = math.max(maximum, 1f / spacingMetres);
            position += spacingMetres;
            columnCount++;
        }
        averagePerMetre = columnCount / math.max(runMetres, 1e-3f);
        maximumPerMetre = maximum;
    }

    private static WallReliefColumn ComputeWallReliefColumn(float2 worldXZ, float wallHeightMetres)
    {
        WallReliefColumn column = new WallReliefColumn();
        column.formation = SharedRockFormation(wallHeightMetres);
        column.wallHeightMetres = wallHeightMetres;
        column.worldXZ = worldXZ;
        WallMassNeighbourhood neighbourhood = ResolveWallMassNeighbourhood(worldXZ, wallHeightMetres);
        int2 nearestCell = neighbourhood.nearestCell;
        int2 secondNearestCell = neighbourhood.secondNearestCell;
        float nearestDistance = neighbourhood.nearestDistance;
        float secondNearestDistance = neighbourhood.secondNearestDistance;

        WallMassCell nearestMass = DrawWallMassCell(nearestCell);
        WallMassCell secondMass = DrawWallMassCell(secondNearestCell);
        float massAmplitude = column.formation.reliefMetres;
        // Order-independent pair hash: a few deep crevices, many shallow ones.
        float pairHash = ReliefHash01(nearestCell.x + secondNearestCell.x, nearestCell.y + secondNearestCell.y, 6);
        float pairCreviceDepth01 = CreviceDepthMinimum01 + (1f - CreviceDepthMinimum01) * pairHash * pairHash * pairHash;
        float widthLevel = 0.5f * (nearestMass.level + secondMass.level);
        float creviceWidthMetres = math.max(CreviceWidthPerDepth * massAmplitude * widthLevel * pairCreviceDepth01, CreviceWidthMinimumMetres);
        float gapMetres = secondNearestDistance - nearestDistance;
        float creviceT = math.smoothstep(0f, creviceWidthMetres, gapMetres);
        // Toward the nearest mass the parameters win, so the taller shoulder wraps round its flank into the crevice instead of tearing at the cell edge.
        float nearestWeight = 0.5f + 0.5f * creviceT;
        float massLevel = math.lerp(secondMass.level, nearestMass.level, nearestWeight);
        float headTurn01 = math.lerp(secondMass.headTurn01, nearestMass.headTurn01, nearestWeight);
        float headRatio01 = math.lerp(secondMass.headRatio01, nearestMass.headRatio01, nearestWeight);
        float headFullness01 = math.lerp(secondMass.headFullness01, nearestMass.headFullness01, nearestWeight);
        float toeTurn01 = math.lerp(secondMass.toeTurn01, nearestMass.toeTurn01, nearestWeight);
        float toeRatio01 = math.lerp(secondMass.toeRatio01, nearestMass.toeRatio01, nearestWeight);
        float toeFullness01 = math.lerp(secondMass.toeFullness01, nearestMass.toeFullness01, nearestWeight);

        float shoulderWidth = column.formation.shoulderWidthMetres;
        float headTurnMultiplierMaximum = math.min(HeadTurnMultiplierCap, ShoulderZoneDepthMetres(column.formation, wallHeightMetres) / math.max(RoundingEndSineClearance * shoulderWidth, 1e-4f));
        float headTurnMultiplier = math.lerp(HeadTurnMultiplierMinimum, headTurnMultiplierMaximum, headTurn01);
        column.headDepthMetres = shoulderWidth * headTurnMultiplier;
        column.shoulderWidth = shoulderWidth * math.clamp(headTurnMultiplier * math.lerp(HeadRatioMinimum, HeadRatioMaximum, headRatio01), HeadReachMultiplierMinimum, HeadReachMultiplierMaximum);
        column.headFullness = math.lerp(RoundingFullnessMinimum, RoundingFullnessMaximum, headFullness01);

        float skirtWidth = column.formation.skirtWidthMetres;
        float toeTurnMultiplierMaximum = math.min(ToeTurnMultiplierCap, FootZoneHeightMetres(column.formation, wallHeightMetres) / math.max(RoundingEndSineClearance * skirtWidth, 1e-4f));
        float toeTurnMultiplier = math.lerp(ToeTurnMultiplierMinimum, toeTurnMultiplierMaximum, toeTurn01);
        column.toeDepthMetres = skirtWidth * toeTurnMultiplier;
        column.skirtWidth = skirtWidth * math.clamp(toeTurnMultiplier * math.lerp(ToeRatioMinimum, ToeRatioMaximum, toeRatio01), ToeReachMultiplierMinimum, ToeReachMultiplierMaximum);
        column.toeFullness = math.lerp(RoundingFullnessMinimum, RoundingFullnessMaximum, toeFullness01);

        float cellHash = ReliefHash01(nearestCell.x, nearestCell.y, 3);
        column.nearestCell = nearestCell;
        column.massLevel = massLevel;
        column.creviceSwell01 = math.smoothstep(0f, 1f, creviceT);
        column.pairCreviceDepth01 = pairCreviceDepth01;
        column.columnShape = massLevel * column.creviceSwell01;
        column.phaseRadians = cellHash * 6.28f;
        column.bandMetres = 0.8f + 0.8f * ReliefHash01(nearestCell.x, nearestCell.y, 4);
        if (wallHeightMetres > CourseLedgeMinimumWallHeightMetres && LookTuningCourseReliefScale > 0f)
            column.courseLevels = new float4(CourseBlockLevel(worldXZ, 0), CourseBlockLevel(worldXZ, 1), CourseBlockLevel(worldXZ, 2), CourseBlockLevel(worldXZ, 3));
        return column;
    }

    // Mass relief in units of massAmp (formation.reliefMetres): the mass stands proud by massLevel, a crevice cuts it down at the cell seam, ribs ride on the mass.
    private static float MassReliefProfileForRow(WallReliefColumn column, float heightAboveFootMetres)
    {
        float wallHeight = column.wallHeightMetres;
        float2 worldXZ = column.worldXZ;
        float creviceDepth = column.pairCreviceDepth01;
        if (creviceDepth < 1f)
        {
            // Shallow crevices fade out with height (stop short of the foot or shoulder); deep ones run the full face.
            float fade = math.smoothstep(0.35f, 0.65f, SmoothValueNoise(worldXZ / 1.1f + new float2(heightAboveFootMetres * 0.5f, heightAboveFootMetres * 0.3f), 74));
            creviceDepth *= math.lerp(fade, 1f, math.saturate((creviceDepth - ShallowCreviceThreshold01) / (1f - ShallowCreviceThreshold01)));
        }
        float creviceFactor = 1f - creviceDepth * (1f - column.creviceSwell01);
        float heightVariation = 0.75f + 0.25f * math.sin(heightAboveFootMetres / 2.3f + column.phaseRadians);
        float massProfile = column.massLevel * creviceFactor * heightVariation;

        float ribProfile = 0f;
        float ribAmplitude = RibAmplitudeFractionOfMass * math.smoothstep(RibMinimumWallMetres, RibFullWallMetres, wallHeight);
        if (ribAmplitude > 0f)
        {
            float ribShape = math.smoothstep(0.35f, 0.8f, SmoothValueNoise(worldXZ / 0.7f + new float2(heightAboveFootMetres * 0.4f, heightAboveFootMetres * 0.25f), 71));
            ribProfile = ribAmplitude * ribShape * (0.3f + 0.7f * column.creviceSwell01);
        }

        float ledgeProfile = LookTuningCourseReliefScale > 0f ? CourseLedgeProfile(column, heightAboveFootMetres) * LookTuningCourseReliefScale : 0f;
        return massProfile + ribProfile + ledgeProfile;
    }

    // 2 or 3 treads per 0.7 m chunk with risers softened over 15 % of the shoulder; reaches 1 before the end so the last tread is flat.
    private static float ShoulderStairFractionForColumn(WallReliefColumn column, float rolledInFraction)
    {
        float stair = 0f;
        for (int step = 0; step < column.stairStepCount; step++)
        {
            float riserCentre = column.stairRiserCentres[step];
            stair += math.smoothstep(riserCentre - ShoulderRiserSoftHalfWidthFraction, riserCentre + ShoulderRiserSoftHalfWidthFraction, rolledInFraction) / column.stairStepCount;
        }
        return stair;
    }

    // 0..1 push for one wall point: vertical columns only; the block / course terms step with height and run only when LookTuningCourseReliefScale is above 0.
    private static float ReliefProfileForRow(WallReliefColumn column, float heightAboveFootMetres, float blockiness)
    {
        float courseScale = LookTuningCourseReliefScale;
        float effectiveBlockiness = math.saturate(blockiness * courseScale);
        float columnProfile = 0f;
        if (effectiveBlockiness < 1f)
        {
            float heightVariation = 0.75f + 0.25f * math.sin(heightAboveFootMetres / 2.3f + column.phaseRadians);
            columnProfile = column.columnShape * heightVariation;
        }

        float blockProfile = 0f;
        if (effectiveBlockiness > 0f)
        {
            int band = (int)math.floor(heightAboveFootMetres / column.bandMetres);
            float metresIntoBand = heightAboveFootMetres - band * column.bandMetres;
            float lowerLevel = ReliefBlockLevel(column.nearestCell, band - 1);
            float upperLevel = ReliefBlockLevel(column.nearestCell, band);
            blockProfile = math.lerp(lowerLevel, upperLevel, math.smoothstep(0f, 0.06f, metresIntoBand));
        }

        float ledgeProfile = courseScale > 0f ? CourseLedgeProfile(column, heightAboveFootMetres) * courseScale : 0f;
        return math.lerp(columnProfile, blockProfile, effectiveBlockiness) + ledgeProfile;
    }

    // Stacked courses between the joint rows: one level per course per block, steps only at the joints; one rule for every wall, fading in with wall height.
    private static float CourseLedgeProfile(WallReliefColumn column, float heightAboveFootMetres)
    {
        float heightFade = math.saturate((column.wallHeightMetres - CourseLedgeMinimumWallHeightMetres) / CourseLedgeFadeInWallMetres);
        if (heightFade <= 0f) return 0f;
        float clearance = math.smoothstep(CourseLedgeClearOfFootMetres, CourseLedgeClearOfFootMetres + 0.3f, heightAboveFootMetres)
            * (1f - math.smoothstep(column.wallHeightMetres - CourseLedgeClearOfTopMetres - 0.3f, column.wallHeightMetres - CourseLedgeClearOfTopMetres, heightAboveFootMetres));
        if (clearance <= 0f) return 0f;

        float heightFraction = heightAboveFootMetres / math.max(column.wallHeightMetres, 0.01f);
        int course = 0;
        float courseBottom = ReliefFootZoneRowCount * ReliefEdgeRowSpacingFraction;
        for (int joint = 0; joint < CourseJointFractions.Length; joint++)
        {
            if (heightFraction < CourseJointFractions[joint]) break;
            course = joint + 1;
            courseBottom = CourseJointFractions[joint];
        }
        float courseTop = course < CourseJointFractions.Length ? CourseJointFractions[course] : 1f;
        float withinCourse = math.saturate((heightFraction - courseBottom) / math.max(courseTop - courseBottom, 1e-4f));
        // Each block leans out toward its top, so the next course starting further back leaves a lit tread and a jutting one an overhang.
        float level = column.courseLevels[course] + CourseTilt * withinCourse;
        return CourseLedgeAmplitudeFraction * (level - 0.5f - 0.5f * CourseTilt) * heightFade * clearance;
    }

    private static float CourseBlockLevel(float2 worldXZ, int course)
    {
        float2 courseOffset = new float2(ReliefHash01(course, 7, 71), ReliefHash01(course, 7, 72)) * CourseBlockMetres;
        float2 warpedXZ = worldXZ + courseOffset + (SmoothValueNoise(worldXZ / 3.1f + course * 5.3f, 73) - 0.5f) * 1.6f;
        int2 blockCell = (int2)math.floor(warpedXZ / CourseBlockMetres);
        float pick = ReliefHash01(blockCell.x, blockCell.y, 74 + course);
        if (pick < CourseFlushFraction) return 0.5f + 0.5f * CourseTilt;
        return math.lerp(0.05f, 1.15f, (pick - CourseFlushFraction) / (1f - CourseFlushFraction));
    }

    // The head reach (how far the mass's face stands out from the outline) of the rock mass at this point; it changes from mass to mass.
    public static float ShoulderWidthAt(float2 worldXZ, float wallHeightMetres)
    {
        return ComputeWallReliefColumn(worldXZ, wallHeightMetres).shoulderWidth;
    }

    private const float PieceEndWeldMaxWallHeightDifferenceMetres = 0.25f;

    public static void WeldPieceEndColumns(List<Vector3> positions, List<Vector2> uvs, List<Vector2> uvs1, List<int> wallVertexIndices, List<float> footOutwardMetres, List<float> leanDegrees, List<Vector2> lowerDirections, List<WallReliefGrid> reliefGrids)
    {
        int entryCapacity = 0;
        foreach (WallReliefGrid countedGrid in reliefGrids)
            entryCapacity += countedGrid.vertexRowCount * 2;
        // Per-end-point groups as intrusive linked lists (head/tail per group, next per entry) so no List is allocated per key; append order is preserved because greedy clustering seeds from the first member.
        Dictionary<long, int> groupIdByEndPointKey = new Dictionary<long, int>(entryCapacity);
        int[] entryListIndices = new int[entryCapacity];
        int[] nextEntryInGroup = new int[entryCapacity];
        int[] groupHeadEntries = new int[entryCapacity];
        int[] groupTailEntries = new int[entryCapacity];
        int[] groupSizes = new int[entryCapacity];
        int entryCount = 0;
        int groupCount = 0;
        foreach (WallReliefGrid grid in reliefGrids)
        {
            for (int row = 0; row < grid.vertexRowCount; row++)
            {
                for (int endSide = 0; endSide < 2; endSide++)
                {
                    int listIndex = grid.firstListIndex + row * grid.vertexColumnCount + (endSide == 0 ? 0 : grid.vertexColumnCount - 1);
                    Vector3 position = positions[wallVertexIndices[listIndex]];
                    long key = (((long)(Mathf.RoundToInt(position.x * 1000f) & 0xFFFFFFF)) << 36) | (((long)(row & 0xFF)) << 28) | (long)(Mathf.RoundToInt(position.z * 1000f) & 0xFFFFFFF);
                    entryListIndices[entryCount] = listIndex;
                    nextEntryInGroup[entryCount] = -1;
                    int groupId;
                    if (!groupIdByEndPointKey.TryGetValue(key, out groupId))
                    {
                        groupId = groupCount++;
                        groupIdByEndPointKey.Add(key, groupId);
                        groupHeadEntries[groupId] = entryCount;
                    }
                    else
                    {
                        nextEntryInGroup[groupTailEntries[groupId]] = entryCount;
                    }
                    groupTailEntries[groupId] = entryCount;
                    groupSizes[groupId]++;
                    entryCount++;
                }
            }
        }

        for (int groupId = 0; groupId < groupCount; groupId++)
        {
            if (groupSizes[groupId] < 2) continue;
            // A T-junction's ends coincide but belong to different walls; the unpartnered taper owns them, so only true partners weld.
            List<List<int>> partnerClusters = new List<List<int>>(2);
            for (int entry = groupHeadEntries[groupId]; entry >= 0; entry = nextEntryInGroup[entry])
            {
                int candidateListIndex = entryListIndices[entry];
                List<int> joinedCluster = null;
                foreach (List<int> cluster in partnerClusters)
                {
                    int seedListIndex = cluster[0];
                    float wallHeightDifference = Mathf.Abs(uvs1[wallVertexIndices[candidateListIndex]].x - uvs1[wallVertexIndices[seedListIndex]].x);
                    if (wallHeightDifference <= PieceEndWeldMaxWallHeightDifferenceMetres && Vector2.Dot(lowerDirections[candidateListIndex], lowerDirections[seedListIndex]) > 0f)
                    {
                        joinedCluster = cluster;
                        break;
                    }
                }
                if (joinedCluster == null)
                {
                    joinedCluster = new List<int>(2);
                    partnerClusters.Add(joinedCluster);
                }
                joinedCluster.Add(candidateListIndex);
            }
            foreach (List<int> members in partnerClusters)
            {
                if (members.Count < 2) continue;
                float heightSum = 0f;
                float heightAboveFootSum = 0f;
                float wallHeightSum = 0f;
                float footOutwardSum = 0f;
                float leanSum = 0f;
                foreach (int listIndex in members)
                {
                    int vertex = wallVertexIndices[listIndex];
                    heightSum += positions[vertex].y;
                    heightAboveFootSum += uvs[vertex].y;
                    wallHeightSum += uvs1[vertex].x;
                    footOutwardSum += footOutwardMetres[listIndex];
                    leanSum += leanDegrees[listIndex];
                }
                float inverseCount = 1f / members.Count;
                foreach (int listIndex in members)
                {
                    int vertex = wallVertexIndices[listIndex];
                    Vector3 position = positions[vertex];
                    position.y = heightSum * inverseCount;
                    positions[vertex] = position;
                    Vector2 uv = uvs[vertex];
                    uv.y = heightAboveFootSum * inverseCount;
                    uvs[vertex] = uv;
                    Vector2 uv1 = uvs1[vertex];
                    uv1.x = wallHeightSum * inverseCount;
                    uvs1[vertex] = uv1;
                    footOutwardMetres[listIndex] = footOutwardSum * inverseCount;
                    leanDegrees[listIndex] = leanSum * inverseCount;
                }
            }
        }
    }

    private static bool IsPieceEndColumn(WallReliefGrid grid, int offsetInGrid)
    {
        int column = offsetInGrid % grid.vertexColumnCount;
        return column == 0 || column == grid.vertexColumnCount - 1;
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

    // Low walls: foot and shoulder zones plus their fixed offsets must leave a face band, or face rows run backwards; both zones shrink by one common factor.
    private const float ReliefZonesMaximumWallFraction = 0.85f;

    private static float ZoneFitScale(RockFormation formation, float wallHeightMetres)
    {
        float shoulderRawMetres = math.min(ShoulderZoneDepthPerShoulderWidth * formation.shoulderWidthMetres, ShoulderZoneDepthMaximumPerWallMetre * wallHeightMetres);
        float footRawMetres = math.min(FootZoneHeightPerSkirtWidth * formation.skirtWidthMetres, FootZoneHeightMaximumPerWallMetre * wallHeightMetres);
        float zoneBudgetMetres = ReliefZonesMaximumWallFraction * wallHeightMetres - WallOverlapMetres - RimArcStartDropMetres;
        float zoneRawTotalMetres = shoulderRawMetres + footRawMetres;
        if (zoneRawTotalMetres <= zoneBudgetMetres) return 1f;
        return math.max(zoneBudgetMetres, 0f) / math.max(zoneRawTotalMetres, 1e-6f);
    }

    private static float ShoulderZoneDepthMetres(RockFormation formation, float wallHeightMetres)
    {
        float rawMetres = math.min(ShoulderZoneDepthPerShoulderWidth * formation.shoulderWidthMetres, ShoulderZoneDepthMaximumPerWallMetre * wallHeightMetres);
        return rawMetres * ZoneFitScale(formation, wallHeightMetres);
    }

    private static float FootZoneHeightMetres(RockFormation formation, float wallHeightMetres)
    {
        float rawMetres = math.min(FootZoneHeightPerSkirtWidth * formation.skirtWidthMetres, FootZoneHeightMaximumPerWallMetre * wallHeightMetres);
        return rawMetres * ZoneFitScale(formation, wallHeightMetres);
    }

    // Depth below the arc start of shoulder row rowsBelowTop (0 = rim row); shared by the row positions and the per-mass head solve so they always agree.
    private static float ShoulderRowDepthMetres(RockFormation formation, float wallHeightMetres, int rowsBelowTop)
    {
        float depthFraction = (float)rowsBelowTop / ShoulderRowIntervals;
        return ShoulderZoneDepthMetres(formation, wallHeightMetres) * depthFraction * depthFraction;
    }

    private static float FootRowHeightMetres(RockFormation formation, float wallHeightMetres, int rowFromFoot)
    {
        float heightFraction = (float)rowFromFoot / FootRowIntervals;
        return FootZoneHeightMetres(formation, wallHeightMetres) * heightFraction * heightFraction;
    }

    // Fixed row count for shared vertices: 12 foot rows, 4 face intervals, 14 shoulder rows; rows are squared-spaced so they are dense at the foot line and the rim.
    // Each mass's own head/toe shape is solved per row in ApplyWallRelief from the same row depths.
    private static float ReliefRowFraction(int row, float wallHeightMetres)
    {
        if (row >= ReliefRowCount) return 1f;
        if (row <= 0) return 0f;
        float safeHeight = math.max(wallHeightMetres, 0.01f);
        RockFormation formation = SharedRockFormation(wallHeightMetres);
        // The foot arc starts at the ground surface (WallOverlap above the wall's bottom row) and the shoulder arc at the tucked rim row, so each is tangent to the surface it meets.
        float footTopFraction = (WallOverlapMetres + FootZoneHeightMetres(formation, wallHeightMetres)) / safeHeight;
        float shoulderBottomFraction = 1f - (RimArcStartDropMetres + ShoulderZoneDepthMetres(formation, wallHeightMetres)) / safeHeight;
        if (row <= FootRowIntervals) return (WallOverlapMetres + FootRowHeightMetres(formation, wallHeightMetres, row)) / safeHeight;
        int rowsBelowTop = ReliefRowCount - row;
        if (rowsBelowTop <= ShoulderRowIntervals) return 1f - (RimArcStartDropMetres + ShoulderRowDepthMetres(formation, wallHeightMetres, rowsBelowTop)) / safeHeight;
        int faceIntervals = ReliefRowCount - ShoulderRowIntervals - FootRowIntervals;
        return footTopFraction + (shoulderBottomFraction - footTopFraction) * (row - FootRowIntervals) / faceIntervals;
    }

    // Each rock mass has its own rounded head and toe; these solve one row of that profile from the row's depth / height below the arc start.
    private static float RoundedHeadOutwardMetres(float reachMetres, float depthMetres, float fullness, float nominalDepthMetres)
    {
        float turnCosine = math.clamp(1f - nominalDepthMetres / math.max(depthMetres, 1e-4f), -1f, 1f);
        float turnAngle = math.min(math.acos(turnCosine), RoundingEndAngleRadians);
        return reachMetres * math.pow(math.sin(turnAngle), fullness);
    }

    private static float RoundedToeOutwardMetres(float reachMetres, float depthMetres, float fullness, float nominalHeightMetres)
    {
        float turnCosine = math.clamp(1f - nominalHeightMetres / math.max(depthMetres, 1e-4f), -1f, 1f);
        float turnAngle = math.min(math.acos(turnCosine), RoundingEndAngleRadians);
        return reachMetres * (math.pow(math.sin(RoundingEndAngleRadians), fullness) - math.pow(math.sin(turnAngle), fullness));
    }

    private static float ReliefBlockLevel(int2 cell, int band)
    {
        uint pick = ReliefHash(cell.x, cell.y, 100 + band) % 3u;
        return pick == 0u ? 0.3f : pick == 1u ? 0.6f : 1f;
    }

    private static void FillGroundContactShadowDistances(BuildContext context)
    {
        if (context.wallFootSegments.Count == 0) return;
        // Segments are bucketed by their reach-expanded bounds so each vertex reads exactly one cell.
        const float contactShadowCellSizeMetres = 1.5f;
        int segmentCount = context.wallFootSegments.Count;
        float[] segmentWallHeights = new float[segmentCount];
        float[] segmentBoundsMinX = new float[segmentCount];
        float[] segmentBoundsMinZ = new float[segmentCount];
        float[] segmentBoundsMaxX = new float[segmentCount];
        float[] segmentBoundsMaxZ = new float[segmentCount];
        int gridMinCellX = int.MaxValue;
        int gridMinCellZ = int.MaxValue;
        int gridMaxCellX = int.MinValue;
        int gridMaxCellZ = int.MinValue;
        for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
        {
            WallFootSegment segment = context.wallFootSegments[segmentIndex];
            segmentWallHeights[segmentIndex] = segment.rimHeightMetres - segment.footHeightMetres;
            float2 lowerBound = math.min(math.min(segment.start, segment.end), math.min(segment.rimStart, segment.rimEnd));
            float2 upperBound = math.max(math.max(segment.start, segment.end), math.max(segment.rimStart, segment.rimEnd));
            segmentBoundsMinX[segmentIndex] = lowerBound.x;
            segmentBoundsMinZ[segmentIndex] = lowerBound.y;
            segmentBoundsMaxX[segmentIndex] = upperBound.x;
            segmentBoundsMaxZ[segmentIndex] = upperBound.y;
            gridMinCellX = math.min(gridMinCellX, (int)math.floor((lowerBound.x - WallDistanceReachMetres) / contactShadowCellSizeMetres));
            gridMinCellZ = math.min(gridMinCellZ, (int)math.floor((lowerBound.y - WallDistanceReachMetres) / contactShadowCellSizeMetres));
            gridMaxCellX = math.max(gridMaxCellX, (int)math.floor((upperBound.x + WallDistanceReachMetres) / contactShadowCellSizeMetres));
            gridMaxCellZ = math.max(gridMaxCellZ, (int)math.floor((upperBound.y + WallDistanceReachMetres) / contactShadowCellSizeMetres));
        }
        int gridWidth = gridMaxCellX - gridMinCellX + 1;
        int gridHeight = gridMaxCellZ - gridMinCellZ + 1;
        List<int>[] segmentBuckets = new List<int>[gridWidth * gridHeight];
        for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
        {
            WallFootSegment segment = context.wallFootSegments[segmentIndex];
            float2 lowerBound = math.min(math.min(segment.start, segment.end), math.min(segment.rimStart, segment.rimEnd));
            float2 upperBound = math.max(math.max(segment.start, segment.end), math.max(segment.rimStart, segment.rimEnd));
            int minCellX = (int)math.floor((lowerBound.x - WallDistanceReachMetres) / contactShadowCellSizeMetres);
            int maxCellX = (int)math.floor((upperBound.x + WallDistanceReachMetres) / contactShadowCellSizeMetres);
            int minCellZ = (int)math.floor((lowerBound.y - WallDistanceReachMetres) / contactShadowCellSizeMetres);
            int maxCellZ = (int)math.floor((upperBound.y + WallDistanceReachMetres) / contactShadowCellSizeMetres);
            for (int cellZ = minCellZ; cellZ <= maxCellZ; cellZ++)
            {
                for (int cellX = minCellX; cellX <= maxCellX; cellX++)
                {
                    int bucketIndex = (cellZ - gridMinCellZ) * gridWidth + (cellX - gridMinCellX);
                    if (segmentBuckets[bucketIndex] == null) segmentBuckets[bucketIndex] = new List<int>(4);
                    segmentBuckets[bucketIndex].Add(segmentIndex);
                }
            }
        }

        float[] segmentNormalX = new float[segmentCount];
        float[] segmentNormalZ = new float[segmentCount];
        float[] segmentFootStartX = new float[segmentCount];
        float[] segmentFootStartZ = new float[segmentCount];
        float[] segmentFootDeltaX = new float[segmentCount];
        float[] segmentFootDeltaZ = new float[segmentCount];
        float[] segmentFootInverseLengthSquared = new float[segmentCount];
        float[] segmentRimStartX = new float[segmentCount];
        float[] segmentRimStartZ = new float[segmentCount];
        float[] segmentRimDeltaX = new float[segmentCount];
        float[] segmentRimDeltaZ = new float[segmentCount];
        float[] segmentRimInverseLengthSquared = new float[segmentCount];
        float[] segmentFootHeights = new float[segmentCount];
        float[] segmentRimHeights = new float[segmentCount];
        for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
        {
            WallFootSegment segment = context.wallFootSegments[segmentIndex];
            float2 footDelta = segment.end - segment.start;
            float2 rimDelta = segment.rimEnd - segment.rimStart;
            segmentNormalX[segmentIndex] = segment.lowerNormal.x;
            segmentNormalZ[segmentIndex] = segment.lowerNormal.y;
            segmentFootStartX[segmentIndex] = segment.start.x;
            segmentFootStartZ[segmentIndex] = segment.start.y;
            segmentFootDeltaX[segmentIndex] = footDelta.x;
            segmentFootDeltaZ[segmentIndex] = footDelta.y;
            segmentFootInverseLengthSquared[segmentIndex] = 1f / math.max(math.lengthsq(footDelta), 1e-9f);
            segmentRimStartX[segmentIndex] = segment.rimStart.x;
            segmentRimStartZ[segmentIndex] = segment.rimStart.y;
            segmentRimDeltaX[segmentIndex] = rimDelta.x;
            segmentRimDeltaZ[segmentIndex] = rimDelta.y;
            segmentRimInverseLengthSquared[segmentIndex] = 1f / math.max(math.lengthsq(rimDelta), 1e-9f);
            segmentFootHeights[segmentIndex] = segment.footHeightMetres;
            segmentRimHeights[segmentIndex] = segment.rimHeightMetres;
        }

        List<Vector3> positionList = context.positions;
        List<bool> vertexIsWallList = context.vertexIsWall;
        List<Vector2> contactShadowFootRimDistances = context.uvs2;
        List<Vector2> contactShadowWallHeights = context.uvs3;
        float tileRootX = context.tileRootWorld.x;
        float tileRootZ = context.tileRootWorld.y;
        int totalVertexCount = positionList.Count;
        for (int vertexIndex = 0; vertexIndex < totalVertexCount; vertexIndex++)
        {
            if (vertexIsWallList[vertexIndex]) continue;
            Vector3 position = positionList[vertexIndex];
            float vertexX = position.x + tileRootX;
            float vertexZ = position.z + tileRootZ;
            int vertexCellX = Mathf.FloorToInt(vertexX / contactShadowCellSizeMetres);
            int vertexCellZ = Mathf.FloorToInt(vertexZ / contactShadowCellSizeMetres);
            float nearestDistance = WallDistanceReachMetres;
            float nearestRimDistance = WallDistanceReachMetres;
            float nearestDistanceSquared = WallDistanceReachMetres * WallDistanceReachMetres;
            float nearestRimDistanceSquared = nearestDistanceSquared;
            float nearestFootWallHeight = 0f;
            float nearestRimWallHeight = 0f;
            bool vertexInsideGrid = vertexCellX >= gridMinCellX && vertexCellX <= gridMaxCellX && vertexCellZ >= gridMinCellZ && vertexCellZ <= gridMaxCellZ;
            List<int> nearbySegments = vertexInsideGrid ? segmentBuckets[(vertexCellZ - gridMinCellZ) * gridWidth + (vertexCellX - gridMinCellX)] : null;
            int nearbyCount = nearbySegments == null ? 0 : nearbySegments.Count;
        for (int nearbyIndex = 0; nearbyIndex < nearbyCount; nearbyIndex++)
        {
            int nearbySegmentIndex = nearbySegments[nearbyIndex];
            float boundsGapLowX = segmentBoundsMinX[nearbySegmentIndex] - vertexX;
            float boundsGapHighX = vertexX - segmentBoundsMaxX[nearbySegmentIndex];
            float boundsGapX = boundsGapLowX > boundsGapHighX ? boundsGapLowX : boundsGapHighX;
            if (boundsGapX < 0f) boundsGapX = 0f;
            float boundsGapLowZ = segmentBoundsMinZ[nearbySegmentIndex] - vertexZ;
            float boundsGapHighZ = vertexZ - segmentBoundsMaxZ[nearbySegmentIndex];
            float boundsGapZ = boundsGapLowZ > boundsGapHighZ ? boundsGapLowZ : boundsGapHighZ;
            if (boundsGapZ < 0f) boundsGapZ = 0f;
            float boundsDistanceSquared = boundsGapX * boundsGapX + boundsGapZ * boundsGapZ;
            if (boundsDistanceSquared >= nearestDistanceSquared && boundsDistanceSquared >= nearestRimDistanceSquared) continue;
            float wallHeightMetres = segmentWallHeights[nearbySegmentIndex];
            float normalX = segmentNormalX[nearbySegmentIndex];
            float normalZ = segmentNormalZ[nearbySegmentIndex];
            // The low side measures to the leaned foot line; the high side measures to the rim (the outline), not the foot.
            float footStartX = segmentFootStartX[nearbySegmentIndex];
            float footStartZ = segmentFootStartZ[nearbySegmentIndex];
            float footOffsetX = vertexX - footStartX;
            float footOffsetZ = vertexZ - footStartZ;
            float footSideDot = footOffsetX * normalX + footOffsetZ * normalZ;
            if (footSideDot >= -0.01f && position.y <= segmentFootHeights[nearbySegmentIndex] + ContactShadowHeightToleranceMetres)
            {
                float footDeltaX = segmentFootDeltaX[nearbySegmentIndex];
                float footDeltaZ = segmentFootDeltaZ[nearbySegmentIndex];
                float footParameter = (footOffsetX * footDeltaX + footOffsetZ * footDeltaZ) * segmentFootInverseLengthSquared[nearbySegmentIndex];
                footParameter = footParameter < 0f ? 0f : (footParameter > 1f ? 1f : footParameter);
                float footGapX = footOffsetX - footDeltaX * footParameter;
                float footGapZ = footOffsetZ - footDeltaZ * footParameter;
                float footDistanceSquared = footGapX * footGapX + footGapZ * footGapZ;
                if (footDistanceSquared < nearestDistanceSquared)
                {
                    nearestDistanceSquared = footDistanceSquared;
                    nearestDistance = Mathf.Sqrt(footDistanceSquared);
                    nearestFootWallHeight = wallHeightMetres;
                }
            }
            float rimOffsetX = vertexX - segmentRimStartX[nearbySegmentIndex];
            float rimOffsetZ = vertexZ - segmentRimStartZ[nearbySegmentIndex];
            float rimSideDot = rimOffsetX * normalX + rimOffsetZ * normalZ;
            float rimHeightGap = position.y - segmentRimHeights[nearbySegmentIndex];
            if (rimSideDot <= 0.01f && (rimHeightGap < 0f ? -rimHeightGap : rimHeightGap) <= ContactShadowHeightToleranceMetres)
            {
                float rimDeltaX = segmentRimDeltaX[nearbySegmentIndex];
                float rimDeltaZ = segmentRimDeltaZ[nearbySegmentIndex];
                float rimParameter = (rimOffsetX * rimDeltaX + rimOffsetZ * rimDeltaZ) * segmentRimInverseLengthSquared[nearbySegmentIndex];
                rimParameter = rimParameter < 0f ? 0f : (rimParameter > 1f ? 1f : rimParameter);
                float rimGapX = rimOffsetX - rimDeltaX * rimParameter;
                float rimGapZ = rimOffsetZ - rimDeltaZ * rimParameter;
                float rimDistanceSquared = rimGapX * rimGapX + rimGapZ * rimGapZ;
                if (rimDistanceSquared < nearestRimDistanceSquared)
                {
                    nearestRimDistanceSquared = rimDistanceSquared;
                    nearestRimDistance = Mathf.Sqrt(rimDistanceSquared);
                    nearestRimWallHeight = wallHeightMetres;
                }
            }
        }
            contactShadowFootRimDistances[vertexIndex] = new Vector2(nearestDistance, nearestRimDistance);
            contactShadowWallHeights[vertexIndex] = new Vector2(nearestFootWallHeight, nearestRimWallHeight);
        }
    }

    private static float DistanceToSegmentClamped(float2 point, float2 segmentStart, float2 segmentEnd)
    {
        float2 delta = segmentEnd - segmentStart;
        float lengthSquared = math.dot(delta, delta);
        float2 offset = point - segmentStart;
        float parameter = lengthSquared > 1e-12f ? math.saturate(math.dot(offset, delta) / lengthSquared) : 0f;
        return math.length(offset - delta * parameter);
    }

    private static Color[] BakeWallFieldPixels(BuildContext context)
    {
        if (context.wallFootSegments.Count == 0) return null;

        int resolution = WallFieldResolution;
        int pixelCount = resolution * resolution;
        float texelSizeMetres = TerrainTileData.TileSizeMetres / resolution;
        float reachSquared = WallFieldReachMetres * WallFieldReachMetres;
        float[] footDistancesSquared = new float[pixelCount];
        float[] rimDistancesSquared = new float[pixelCount];
        float[] nearestWallDistancesSquared = new float[pixelCount];
        float[] footHeights = new float[pixelCount];
        float[] rimHeights = new float[pixelCount];
        for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
        {
            footDistancesSquared[pixelIndex] = reachSquared;
            rimDistancesSquared[pixelIndex] = reachSquared;
            nearestWallDistancesSquared[pixelIndex] = float.MaxValue;
        }

        int segmentCount = context.wallFootSegments.Count;
        for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
        {
            WallFootSegment segment = context.wallFootSegments[segmentIndex];
            float footStartX = segment.start.x;
            float footStartZ = segment.start.y;
            float footDeltaX = segment.end.x - footStartX;
            float footDeltaZ = segment.end.y - footStartZ;
            float footDeltaLengthSquared = footDeltaX * footDeltaX + footDeltaZ * footDeltaZ;
            float footInverseLengthSquared = footDeltaLengthSquared > 1e-12f ? 1f / footDeltaLengthSquared : 0f;
            float rimStartX = segment.rimStart.x;
            float rimStartZ = segment.rimStart.y;
            float rimDeltaX = segment.rimEnd.x - rimStartX;
            float rimDeltaZ = segment.rimEnd.y - rimStartZ;
            float rimDeltaLengthSquared = rimDeltaX * rimDeltaX + rimDeltaZ * rimDeltaZ;
            float rimInverseLengthSquared = rimDeltaLengthSquared > 1e-12f ? 1f / rimDeltaLengthSquared : 0f;
            float segmentFootHeight = segment.footHeightMetres;
            float segmentRimHeight = segment.rimHeightMetres;

            float segmentMinX = Mathf.Min(Mathf.Min(footStartX, segment.end.x), Mathf.Min(rimStartX, segment.rimEnd.x));
            float segmentMaxX = Mathf.Max(Mathf.Max(footStartX, segment.end.x), Mathf.Max(rimStartX, segment.rimEnd.x));
            float segmentMinZ = Mathf.Min(Mathf.Min(footStartZ, segment.end.y), Mathf.Min(rimStartZ, segment.rimEnd.y));
            float segmentMaxZ = Mathf.Max(Mathf.Max(footStartZ, segment.end.y), Mathf.Max(rimStartZ, segment.rimEnd.y));
            float tileMinX = context.tileMin.x;
            float tileMinZ = context.tileMin.y;
            int firstPixelX = Mathf.Max(0, (int)Mathf.Floor((segmentMinX - WallFieldReachMetres - tileMinX) / texelSizeMetres - 0.5f));
            int lastPixelX = Mathf.Min(resolution - 1, (int)Mathf.Ceil((segmentMaxX + WallFieldReachMetres - tileMinX) / texelSizeMetres - 0.5f));
            int firstPixelZ = Mathf.Max(0, (int)Mathf.Floor((segmentMinZ - WallFieldReachMetres - tileMinZ) / texelSizeMetres - 0.5f));
            int lastPixelZ = Mathf.Min(resolution - 1, (int)Mathf.Ceil((segmentMaxZ + WallFieldReachMetres - tileMinZ) / texelSizeMetres - 0.5f));

            for (int pixelZ = firstPixelZ; pixelZ <= lastPixelZ; pixelZ++)
            {
                float texelZ = tileMinZ + (pixelZ + 0.5f) * texelSizeMetres;
                float boundsGapZ = segmentMinZ - texelZ;
                if (texelZ - segmentMaxZ > boundsGapZ) boundsGapZ = texelZ - segmentMaxZ;
                if (boundsGapZ < 0f) boundsGapZ = 0f;
                float boundsGapZSquared = boundsGapZ * boundsGapZ;
                if (boundsGapZSquared >= reachSquared) continue;
                int rowStartIndex = pixelZ * resolution;

                for (int pixelX = firstPixelX; pixelX <= lastPixelX; pixelX++)
                {
                    int pixelIndex = rowStartIndex + pixelX;
                    float texelX = tileMinX + (pixelX + 0.5f) * texelSizeMetres;
                    float boundsGapX = segmentMinX - texelX;
                    if (texelX - segmentMaxX > boundsGapX) boundsGapX = texelX - segmentMaxX;
                    if (boundsGapX < 0f) boundsGapX = 0f;
                    float boundsDistanceSquared = boundsGapX * boundsGapX + boundsGapZSquared;
                    float nearestWallSquared = nearestWallDistancesSquared[pixelIndex];
                    if (boundsDistanceSquared >= reachSquared || boundsDistanceSquared >= nearestWallSquared) continue;

                    float footOffsetX = texelX - footStartX;
                    float footOffsetZ = texelZ - footStartZ;
                    float footParameter = (footOffsetX * footDeltaX + footOffsetZ * footDeltaZ) * footInverseLengthSquared;
                    if (footParameter < 0f) footParameter = 0f; else if (footParameter > 1f) footParameter = 1f;
                    float footGapX = footOffsetX - footDeltaX * footParameter;
                    float footGapZ = footOffsetZ - footDeltaZ * footParameter;
                    float footDistanceSquared = footGapX * footGapX + footGapZ * footGapZ;

                    float rimOffsetX = texelX - rimStartX;
                    float rimOffsetZ = texelZ - rimStartZ;
                    float rimParameter = (rimOffsetX * rimDeltaX + rimOffsetZ * rimDeltaZ) * rimInverseLengthSquared;
                    if (rimParameter < 0f) rimParameter = 0f; else if (rimParameter > 1f) rimParameter = 1f;
                    float rimGapX = rimOffsetX - rimDeltaX * rimParameter;
                    float rimGapZ = rimOffsetZ - rimDeltaZ * rimParameter;
                    float rimDistanceSquared = rimGapX * rimGapX + rimGapZ * rimGapZ;

                    if (footDistanceSquared < footDistancesSquared[pixelIndex]) footDistancesSquared[pixelIndex] = footDistanceSquared;
                    if (rimDistanceSquared < rimDistancesSquared[pixelIndex]) rimDistancesSquared[pixelIndex] = rimDistanceSquared;

                    float wallDistanceSquared = footDistanceSquared < rimDistanceSquared ? footDistanceSquared : rimDistanceSquared;
                    if (wallDistanceSquared < nearestWallSquared)
                    {
                        nearestWallDistancesSquared[pixelIndex] = wallDistanceSquared;
                        footHeights[pixelIndex] = segmentFootHeight;
                        rimHeights[pixelIndex] = segmentRimHeight;
                    }
                }
            }
        }

        Color[] pixels = new Color[pixelCount];
        for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
        {
            pixels[pixelIndex] = new Color(Mathf.Sqrt(footDistancesSquared[pixelIndex]), Mathf.Sqrt(rimDistancesSquared[pixelIndex]), footHeights[pixelIndex], rimHeights[pixelIndex]);
        }
        return pixels;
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
