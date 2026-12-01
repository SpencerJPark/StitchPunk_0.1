using System.Collections.Generic;
using Unity.Mathematics;

public struct TerrainSurfacePlateauInput
{
    public float2[] outlineWorld;
    public float heightMetres;
    public int parentIndex;
    public float ledgeMetres;
    public int stableId;
    // Which skin the wall shader paints (TerrainWallSkin: 0 rock, 1 earth bank); shape never depends on it (MC-D14).
    public int wallSkinId;
}

// Outward: a tongue running straight out from the wall. AlongWall: a footpath that hugs the wall and climbs as it goes.
public enum TerrainRampKind
{
    Outward,
    AlongWall,
}

public struct TerrainSurfaceRampInput
{
    public int plateauIndex;
    public float2 edgePointWorld;
    public float2 outwardDirection;
    public float widthMetres;
    public float runMetres;
    public bool protrudes;
    public TerrainRampKind kind;
    // AlongWall only: which way round the outline the path climbs from edgePointWorld.
    public bool runsClockwise;
}

public struct TerrainSurfaceSample
{
    public float offsetMetres;
    public int topPlateauIndex;
    public bool onRamp;
}

public sealed class TerrainSurfaceField
{
    public const float WallThresholdMetres = 0.25f;
    public const float RampInnerOverlapMetres = 3f;
    // An along-wall path is level with the top only at one point, so it runs flat for this long there: that is where a unit steps off it.
    // A raised plateau has it at the path's far end, a pit at its start (level with the ground outside).
    public const float AlongWallLandingMetres = 4f;
    private const float AlongWallMinimumClimbMetres = 2f;
    public const int MaximumStackDepth = 3;

    private const int LedgeClampIterations = 16;
    private const float LedgeClampSlackMetres = 1e-4f;

    private struct RampFootprint
    {
        public int plateauIndex;
        public float2 edgePoint;
        public float2 direction;
        public float2 across;
        public float halfWidth;
        public float run;
        public bool protrudes;
        public float upperOffset;
        public float lowerOffset;
        public TerrainRampKind kind;
        // AlongWall: rung k joins wallPath[k] (on the plateau outline) to outerPath[k]; both ends of a rung share rungOffsets[k].
        public float2[] wallPath;
        public float2[] outerPath;
        public float[] rungOffsets;
        public float2 boundsMin;
        public float2 boundsMax;
    }

    private float2[][] resolvedOutlines;
    private float2[] boundsMin;
    private float2[] boundsMax;
    private int[] effectiveParent;
    private int[] stackDepth;
    private float[] chainOffset;
    private bool[] isActive;
    private int[] wallSkinIds;
    private RampFootprint[] rampFootprints;

    private TerrainSurfaceField()
    {
    }

    public static TerrainSurfaceField Build(IReadOnlyList<TerrainSurfacePlateauInput> plateaus, IReadOnlyList<TerrainSurfaceRampInput> ramps)
    {
        return Construct(plateaus, ramps, null, null);
    }

    public static TerrainSurfaceField BuildForRect(IReadOnlyList<TerrainSurfacePlateauInput> plateaus, IReadOnlyList<TerrainSurfaceRampInput> ramps,
        float2 rectMinWorld, float2 rectMaxWorld, float marginMetres)
    {
        float2 searchMin = rectMinWorld - marginMetres;
        float2 searchMax = rectMaxWorld + marginMetres;
        bool[] includePlateau = new bool[plateaus.Count];
        bool[] includeRamp = new bool[ramps.Count];

        for (int rampIndex = 0; rampIndex < ramps.Count; rampIndex++)
        {
            float2 rampMin;
            float2 rampMax;
            int rampPlateauIndex = ramps[rampIndex].plateauIndex;
            if (ramps[rampIndex].kind == TerrainRampKind.AlongWall && rampPlateauIndex >= 0 && rampPlateauIndex < plateaus.Count)
            {
                // The path can be anywhere round the wall, at most its width away from it.
                ComputeOutlineBounds(plateaus[rampPlateauIndex].outlineWorld, out rampMin, out rampMax);
                rampMin -= ramps[rampIndex].widthMetres;
                rampMax += ramps[rampIndex].widthMetres;
            }
            else
            {
                ComputeRampBounds(ramps[rampIndex], out rampMin, out rampMax);
            }
            if (!BoundsOverlap(rampMin, rampMax, searchMin, searchMax))
                continue;
            includeRamp[rampIndex] = true;
            int plateauIndex = ramps[rampIndex].plateauIndex;
            if (plateauIndex >= 0 && plateauIndex < plateaus.Count)
                includePlateau[plateauIndex] = true;
        }

        for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
        {
            ComputeOutlineBounds(plateaus[plateauIndex].outlineWorld, out float2 outlineMin, out float2 outlineMax);
            if (BoundsOverlap(outlineMin, outlineMax, searchMin, searchMax))
                includePlateau[plateauIndex] = true;
        }

        // A child's outline is clamped by its parent, so the whole stacking tree must be kept for identical answers.
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
            {
                int parentIndex = plateaus[plateauIndex].parentIndex;
                if (parentIndex < 0 || parentIndex >= plateaus.Count)
                    continue;
                if (includePlateau[plateauIndex] != includePlateau[parentIndex])
                {
                    includePlateau[plateauIndex] = true;
                    includePlateau[parentIndex] = true;
                    changed = true;
                }
            }
        }

        return Construct(plateaus, ramps, includePlateau, includeRamp);
    }

    public TerrainSurfaceSample Sample(float2 worldXZ)
    {
        TerrainSurfaceSample sample = new TerrainSurfaceSample { offsetMetres = 0f, topPlateauIndex = -1, onRamp = false };

        for (int rampIndex = 0; rampIndex < rampFootprints.Length; rampIndex++)
        {
            if (TrySampleRamp(rampFootprints[rampIndex], worldXZ, out float rampOffset))
            {
                sample.offsetMetres = rampOffset;
                sample.topPlateauIndex = rampFootprints[rampIndex].plateauIndex;
                sample.onRamp = true;
                return sample;
            }
        }

        int deepestDepth = 0;
        for (int plateauIndex = 0; plateauIndex < resolvedOutlines.Length; plateauIndex++)
        {
            if (!isActive[plateauIndex] || stackDepth[plateauIndex] < deepestDepth)
                continue;
            float2 minimum = boundsMin[plateauIndex];
            float2 maximum = boundsMax[plateauIndex];
            if (worldXZ.x < minimum.x || worldXZ.x > maximum.x || worldXZ.y < minimum.y || worldXZ.y > maximum.y)
                continue;
            if (!PointInPolygon(worldXZ, resolvedOutlines[plateauIndex]))
                continue;
            deepestDepth = stackDepth[plateauIndex];
            sample.topPlateauIndex = plateauIndex;
            sample.offsetMetres = chainOffset[plateauIndex];
        }
        return sample;
    }

    public float OffsetAt(float2 worldXZ)
    {
        return Sample(worldXZ).offsetMetres;
    }

    public int PlateauCount => resolvedOutlines.Length;

    public int RampCount => rampFootprints.Length;

    // False for plateaus BuildForRect left out; their ResolvedOutline is empty.
    public bool IsPlateauActive(int plateauIndex)
    {
        return isActive[plateauIndex] && resolvedOutlines[plateauIndex] != null;
    }

    // Closed outline of the area the ramp answers for. Outward: near-left, near-right, far-right, far-left.
    public float2[] GetRampFootprintOutline(int rampIndex)
    {
        RampFootprint ramp = rampFootprints[rampIndex];
        if (ramp.kind == TerrainRampKind.AlongWall)
        {
            int rungCount = ramp.wallPath.Length;
            float2[] outline = new float2[rungCount * 2];
            for (int rungIndex = 0; rungIndex < rungCount; rungIndex++)
            {
                outline[rungIndex] = ramp.wallPath[rungIndex];
                outline[rungCount * 2 - 1 - rungIndex] = ramp.outerPath[rungIndex];
            }
            return outline;
        }

        float sideSign = ramp.protrudes ? 1f : -1f;
        float2 nearPoint = ramp.edgePoint - ramp.direction * (sideSign * RampInnerOverlapMetres);
        float2 farPoint = ramp.edgePoint + ramp.direction * (sideSign * ramp.run);
        float2 halfAcross = ramp.across * ramp.halfWidth;
        return new float2[] { nearPoint - halfAcross, nearPoint + halfAcross, farPoint + halfAcross, farPoint - halfAcross };
    }

    // Every edge a mesher must cut along so the ramp's height is exact (xy = start, zw = end). An along-wall path's wall side is left out:
    // those edges are the plateau outline's own, and a second copy would raise the wall twice.
    public void AppendRampSplitEdges(int rampIndex, List<float4> edges)
    {
        RampFootprint ramp = rampFootprints[rampIndex];
        if (ramp.kind != TerrainRampKind.AlongWall)
        {
            float2[] corners = GetRampFootprintOutline(rampIndex);
            for (int cornerIndex = 0; cornerIndex < corners.Length; cornerIndex++)
                edges.Add(new float4(corners[cornerIndex], corners[(cornerIndex + 1) % corners.Length]));
            return;
        }

        for (int rungIndex = 0; rungIndex < ramp.wallPath.Length; rungIndex++)
        {
            edges.Add(new float4(ramp.wallPath[rungIndex], ramp.outerPath[rungIndex]));
            if (rungIndex + 1 >= ramp.wallPath.Length) continue;
            edges.Add(new float4(ramp.outerPath[rungIndex], ramp.outerPath[rungIndex + 1]));
            edges.Add(new float4(ramp.wallPath[rungIndex], ramp.outerPath[rungIndex + 1]));
        }
    }

    public TerrainRampKind RampKind(int rampIndex)
    {
        return rampFootprints[rampIndex].kind;
    }

    public static float AlongWallWantedPathLengthMetres(float runMetres)
    {
        return math.max(runMetres, AlongWallMinimumClimbMetres) + AlongWallLandingMetres;
    }

    // Metres of wall an along-wall path really follows (climb + landing); shorter than asked when the outline folds back on the path.
    public float AlongWallPathLengthMetres(int rampIndex)
    {
        RampFootprint ramp = rampFootprints[rampIndex];
        if (ramp.kind != TerrainRampKind.AlongWall) return 0f;
        float length = 0f;
        for (int rungIndex = 1; rungIndex < ramp.wallPath.Length; rungIndex++)
            length += math.distance(ramp.wallPath[rungIndex - 1], ramp.wallPath[rungIndex]);
        return length;
    }

    public int WallSkinId(int plateauIndex)
    {
        if (plateauIndex < 0 || plateauIndex >= wallSkinIds.Length) return 0;
        return wallSkinIds[plateauIndex];
    }

    // 1 for a plateau standing on the ground, parent's depth + 1 for a stacked one.
    public int StackDepth(int plateauIndex)
    {
        return stackDepth[plateauIndex];
    }

    public float ChainOffsetMetres(int plateauIndex)
    {
        return chainOffset[plateauIndex];
    }

    public IReadOnlyList<float2> ResolvedOutline(int plateauIndex)
    {
        float2[] outline = resolvedOutlines[plateauIndex];
        return outline != null ? outline : new float2[0];
    }

    private static TerrainSurfaceField Construct(IReadOnlyList<TerrainSurfacePlateauInput> plateaus, IReadOnlyList<TerrainSurfaceRampInput> ramps,
        bool[] includePlateau, bool[] includeRamp)
    {
        int count = plateaus.Count;
        TerrainSurfaceField field = new TerrainSurfaceField();
        field.resolvedOutlines = new float2[count][];
        field.boundsMin = new float2[count];
        field.boundsMax = new float2[count];
        field.effectiveParent = new int[count];
        field.stackDepth = new int[count];
        field.chainOffset = new float[count];
        field.isActive = new bool[count];
        field.wallSkinIds = new int[count];
        for (int plateauIndex = 0; plateauIndex < count; plateauIndex++)
            field.wallSkinIds[plateauIndex] = plateaus[plateauIndex].wallSkinId;
        for (int plateauIndex = 0; plateauIndex < count; plateauIndex++)
            field.isActive[plateauIndex] = includePlateau == null || includePlateau[plateauIndex];

        int[] visitState = new int[count];
        for (int plateauIndex = 0; plateauIndex < count; plateauIndex++)
            field.ResolvePlateau(plateaus, plateauIndex, visitState);

        List<RampFootprint> footprints = new List<RampFootprint>();
        for (int rampIndex = 0; rampIndex < ramps.Count; rampIndex++)
        {
            if (includeRamp != null && !includeRamp[rampIndex])
                continue;
            TerrainSurfaceRampInput ramp = ramps[rampIndex];
            if (ramp.plateauIndex < 0 || ramp.plateauIndex >= count || !field.isActive[ramp.plateauIndex])
                continue;
            int parentIndex = field.effectiveParent[ramp.plateauIndex];
            if (ramp.kind == TerrainRampKind.AlongWall)
            {
                RampFootprint alongWall;
                if (TryBuildAlongWallFootprint(ramp, field.resolvedOutlines[ramp.plateauIndex], field.chainOffset[ramp.plateauIndex],
                        parentIndex >= 0 ? field.chainOffset[parentIndex] : 0f, plateaus[ramp.plateauIndex].heightMetres < 0f, out alongWall))
                    footprints.Add(alongWall);
                continue;
            }
            float2 direction = ramp.outwardDirection;
            footprints.Add(new RampFootprint
            {
                plateauIndex = ramp.plateauIndex,
                edgePoint = ramp.edgePointWorld,
                direction = direction,
                across = new float2(-direction.y, direction.x),
                halfWidth = ramp.widthMetres * 0.5f,
                run = math.max(ramp.runMetres, 1e-4f),
                protrudes = ramp.protrudes,
                upperOffset = field.chainOffset[ramp.plateauIndex],
                lowerOffset = parentIndex >= 0 ? field.chainOffset[parentIndex] : 0f
            });
        }
        field.rampFootprints = footprints.ToArray();
        return field;
    }

    private void ResolvePlateau(IReadOnlyList<TerrainSurfacePlateauInput> plateaus, int index, int[] visitState)
    {
        if (visitState[index] == 2 || !isActive[index])
            return;
        visitState[index] = 1;
        TerrainSurfacePlateauInput input = plateaus[index];

        int parent = input.parentIndex;
        if (parent < 0 || parent >= plateaus.Count || parent == index || !isActive[parent] || visitState[parent] == 1)
            parent = -1;
        if (parent >= 0)
        {
            ResolvePlateau(plateaus, parent, visitState);
            if (stackDepth[parent] + 1 > MaximumStackDepth)
                parent = -1;
        }

        effectiveParent[index] = parent;
        stackDepth[index] = parent >= 0 ? stackDepth[parent] + 1 : 1;
        chainOffset[index] = input.heightMetres + (parent >= 0 ? chainOffset[parent] : 0f);

        float2[] outline = (float2[])input.outlineWorld.Clone();
        if (parent >= 0)
        {
            float2[] parentOutline = resolvedOutlines[parent];
            float orientationSign = SignedArea(parentOutline) >= 0f ? 1f : -1f;
            for (int pointIndex = 0; pointIndex < outline.Length; pointIndex++)
                outline[pointIndex] = ClampInsideLedge(outline[pointIndex], parentOutline, orientationSign, input.ledgeMetres);
        }
        resolvedOutlines[index] = outline;
        ComputeOutlineBounds(outline, out boundsMin[index], out boundsMax[index]);
        visitState[index] = 2;
    }

    private static float2 ClampInsideLedge(float2 point, float2[] parentOutline, float orientationSign, float ledgeMetres)
    {
        float2 current = point;
        for (int iteration = 0; iteration < LedgeClampIterations; iteration++)
        {
            float2 nearestPoint = float2.zero;
            float2 inwardNormal = float2.zero;
            float nearestDistanceSquared = float.MaxValue;
            for (int pointIndex = 0; pointIndex < parentOutline.Length; pointIndex++)
            {
                float2 segmentStart = parentOutline[pointIndex];
                float2 segmentEnd = parentOutline[(pointIndex + 1) % parentOutline.Length];
                float2 segment = segmentEnd - segmentStart;
                float segmentLengthSquared = math.max(math.lengthsq(segment), 1e-12f);
                float along = math.saturate(math.dot(current - segmentStart, segment) / segmentLengthSquared);
                float2 candidate = segmentStart + segment * along;
                float distanceSquared = math.lengthsq(current - candidate);
                if (distanceSquared < nearestDistanceSquared)
                {
                    nearestDistanceSquared = distanceSquared;
                    nearestPoint = candidate;
                    float2 direction = segment * math.rsqrt(segmentLengthSquared);
                    inwardNormal = new float2(-direction.y, direction.x) * orientationSign;
                }
            }

            bool inside = PointInPolygon(current, parentOutline);
            if (inside && math.sqrt(nearestDistanceSquared) >= ledgeMetres - LedgeClampSlackMetres)
                break;
            current = nearestPoint + inwardNormal * ledgeMetres;
        }
        return current;
    }

    // The path walks the outline's own points from the one nearest edgePointWorld, so its wall side IS the wall. Each rung reaches
    // widthMetres away from the plateau (into it for a pit) along a normal averaged over that same distance, so small lobes do not fold it.
    private static bool TryBuildAlongWallFootprint(TerrainSurfaceRampInput ramp, float2[] outline, float upperOffset, float lowerOffset, bool isPit, out RampFootprint footprint)
    {
        footprint = default;
        int pointCount = outline.Length;
        if (pointCount < 3) return false;

        int startIndex = 0;
        float nearestSquared = float.MaxValue;
        for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
        {
            float distanceSquared = math.distancesq(outline[pointIndex], ramp.edgePointWorld);
            if (distanceSquared >= nearestSquared) continue;
            nearestSquared = distanceSquared;
            startIndex = pointIndex;
        }

        bool counterClockwise = SignedArea(outline) >= 0f;
        int indexStep = ramp.runsClockwise == counterClockwise ? -1 : 1;
        // Right of increasing-index travel is outside a counter-clockwise outline.
        float awaySign = (counterClockwise ? 1f : -1f) * (isPit ? -1f : 1f);
        float width = math.max(ramp.widthMetres, 0.5f);
        float wantedLength = AlongWallWantedPathLengthMetres(ramp.runMetres);

        List<float2> wallPath = new List<float2>();
        List<float2> outerPath = new List<float2>();
        List<float> metresAlong = new List<float>();
        float travelled = 0f;
        int currentIndex = startIndex;
        for (int stepCount = 0; stepCount < pointCount; stepCount++)
        {
            float2 wallPoint = outline[currentIndex];
            float2 outerPoint = wallPoint + AveragedAwayNormal(outline, currentIndex, width, awaySign) * width;
            if (wallPath.Count > 0)
            {
                float2 wallStep = wallPoint - wallPath[wallPath.Count - 1];
                float2 outerStep = outerPoint - outerPath[outerPath.Count - 1];
                // The outline turns back on the path here (a corner tighter than the path is wide): the path stops short.
                if (math.dot(wallStep, outerStep) <= 0f) break;
                travelled += math.length(wallStep);
            }
            wallPath.Add(wallPoint);
            outerPath.Add(outerPoint);
            metresAlong.Add(travelled);
            if (travelled >= wantedLength) break;
            currentIndex = ((currentIndex + indexStep) % pointCount + pointCount) % pointCount;
        }
        if (wallPath.Count < 2 || travelled < AlongWallMinimumClimbMetres) return false;

        float landingMetres = math.min(AlongWallLandingMetres, travelled * 0.4f);
        float climbMetres = travelled - landingMetres;
        float[] rungOffsets = new float[wallPath.Count];
        float2 boundsMinimum = new float2(float.MaxValue, float.MaxValue);
        float2 boundsMaximum = new float2(float.MinValue, float.MinValue);
        for (int rungIndex = 0; rungIndex < wallPath.Count; rungIndex++)
        {
            // The level stretch goes where the path is level with what lies across the wall: the top of a raised plateau is at the
            // path's far end, but the ground round a pit is at its start (the path runs inside the pit and goes down).
            float metresClimbed = isPit ? metresAlong[rungIndex] - landingMetres : metresAlong[rungIndex];
            rungOffsets[rungIndex] = math.lerp(lowerOffset, upperOffset, math.saturate(metresClimbed / climbMetres));
            boundsMinimum = math.min(boundsMinimum, math.min(wallPath[rungIndex], outerPath[rungIndex]));
            boundsMaximum = math.max(boundsMaximum, math.max(wallPath[rungIndex], outerPath[rungIndex]));
        }

        footprint = new RampFootprint
        {
            plateauIndex = ramp.plateauIndex,
            edgePoint = wallPath[0],
            halfWidth = width * 0.5f,
            run = climbMetres,
            upperOffset = upperOffset,
            lowerOffset = lowerOffset,
            kind = TerrainRampKind.AlongWall,
            wallPath = wallPath.ToArray(),
            outerPath = outerPath.ToArray(),
            rungOffsets = rungOffsets,
            boundsMin = boundsMinimum,
            boundsMax = boundsMaximum,
        };
        return true;
    }

    private static float2 AveragedAwayNormal(float2[] outline, int pointIndex, float windowMetres, float awaySign)
    {
        int pointCount = outline.Length;
        float2 summed = float2.zero;
        for (int side = -1; side <= 1; side += 2)
        {
            float covered = 0f;
            int fromIndex = pointIndex;
            for (int stepCount = 0; stepCount < pointCount && covered < windowMetres; stepCount++)
            {
                int toIndex = ((fromIndex + side) % pointCount + pointCount) % pointCount;
                float2 segment = (outline[toIndex] - outline[fromIndex]) * side;
                float segmentLength = math.length(segment);
                float counted = math.min(segmentLength, windowMetres - covered);
                if (segmentLength > 1e-6f) summed += new float2(segment.y, -segment.x) / segmentLength * counted;
                covered += segmentLength;
                fromIndex = toIndex;
            }
        }
        return math.normalizesafe(summed, new float2(1f, 0f)) * awaySign;
    }

    private static bool TrySampleAlongWallRamp(RampFootprint ramp, float2 worldXZ, out float offsetMetres)
    {
        offsetMetres = 0f;
        if (worldXZ.x < ramp.boundsMin.x || worldXZ.x > ramp.boundsMax.x || worldXZ.y < ramp.boundsMin.y || worldXZ.y > ramp.boundsMax.y)
            return false;
        for (int rungIndex = 0; rungIndex + 1 < ramp.wallPath.Length; rungIndex++)
        {
            float nearOffset = ramp.rungOffsets[rungIndex];
            float farOffset = ramp.rungOffsets[rungIndex + 1];
            // Two triangles per quad, split along wallPath[k] -> outerPath[k + 1]; AppendRampSplitEdges hands a mesher the same diagonal.
            if (TryInterpolateInTriangle(worldXZ, ramp.wallPath[rungIndex], ramp.wallPath[rungIndex + 1], ramp.outerPath[rungIndex + 1], nearOffset, farOffset, farOffset, out offsetMetres))
                return true;
            if (TryInterpolateInTriangle(worldXZ, ramp.wallPath[rungIndex], ramp.outerPath[rungIndex + 1], ramp.outerPath[rungIndex], nearOffset, farOffset, nearOffset, out offsetMetres))
                return true;
        }
        return false;
    }

    private static bool TryInterpolateInTriangle(float2 point, float2 first, float2 second, float2 third, float firstValue, float secondValue, float thirdValue, out float value)
    {
        value = 0f;
        float2 firstToSecond = second - first;
        float2 firstToThird = third - first;
        float determinant = firstToSecond.x * firstToThird.y - firstToSecond.y * firstToThird.x;
        if (math.abs(determinant) < 1e-9f) return false;
        float2 relative = point - first;
        float secondWeight = (relative.x * firstToThird.y - relative.y * firstToThird.x) / determinant;
        float thirdWeight = (firstToSecond.x * relative.y - firstToSecond.y * relative.x) / determinant;
        const float edgeSlack = 1e-5f;
        if (secondWeight < -edgeSlack || thirdWeight < -edgeSlack || secondWeight + thirdWeight > 1f + edgeSlack) return false;
        value = firstValue + (secondValue - firstValue) * secondWeight + (thirdValue - firstValue) * thirdWeight;
        return true;
    }

    private static bool TrySampleRamp(RampFootprint ramp, float2 worldXZ, out float offsetMetres)
    {
        if (ramp.kind == TerrainRampKind.AlongWall) return TrySampleAlongWallRamp(ramp, worldXZ, out offsetMetres);
        offsetMetres = 0f;
        float2 relative = worldXZ - ramp.edgePoint;
        float outwardDistance = math.dot(relative, ramp.direction);
        float acrossDistance = math.dot(relative, ramp.across);
        if (math.abs(acrossDistance) > ramp.halfWidth)
            return false;

        if (ramp.protrudes)
        {
            if (outwardDistance < -RampInnerOverlapMetres || outwardDistance > ramp.run)
                return false;
            offsetMetres = outwardDistance <= 0f
                ? ramp.upperOffset
                : math.lerp(ramp.upperOffset, ramp.lowerOffset, outwardDistance / ramp.run);
            return true;
        }

        float inwardDistance = -outwardDistance;
        if (inwardDistance < -RampInnerOverlapMetres || inwardDistance > ramp.run)
            return false;
        offsetMetres = inwardDistance <= 0f
            ? ramp.lowerOffset
            : math.lerp(ramp.lowerOffset, ramp.upperOffset, inwardDistance / ramp.run);
        return true;
    }

    private static void ComputeRampBounds(TerrainSurfaceRampInput ramp, out float2 boundsMinimum, out float2 boundsMaximum)
    {
        float2 across = new float2(-ramp.outwardDirection.y, ramp.outwardDirection.x);
        float halfWidth = ramp.widthMetres * 0.5f;
        float nearT = ramp.protrudes ? -RampInnerOverlapMetres : -ramp.runMetres;
        float farT = ramp.protrudes ? ramp.runMetres : RampInnerOverlapMetres;
        float2 cornerA = ramp.edgePointWorld + ramp.outwardDirection * nearT + across * halfWidth;
        float2 cornerB = ramp.edgePointWorld + ramp.outwardDirection * nearT - across * halfWidth;
        float2 cornerC = ramp.edgePointWorld + ramp.outwardDirection * farT + across * halfWidth;
        float2 cornerD = ramp.edgePointWorld + ramp.outwardDirection * farT - across * halfWidth;
        boundsMinimum = math.min(math.min(cornerA, cornerB), math.min(cornerC, cornerD));
        boundsMaximum = math.max(math.max(cornerA, cornerB), math.max(cornerC, cornerD));
    }

    private static void ComputeOutlineBounds(float2[] outline, out float2 boundsMinimum, out float2 boundsMaximum)
    {
        boundsMinimum = new float2(float.MaxValue, float.MaxValue);
        boundsMaximum = new float2(float.MinValue, float.MinValue);
        for (int pointIndex = 0; pointIndex < outline.Length; pointIndex++)
        {
            boundsMinimum = math.min(boundsMinimum, outline[pointIndex]);
            boundsMaximum = math.max(boundsMaximum, outline[pointIndex]);
        }
    }

    private static bool BoundsOverlap(float2 minimumA, float2 maximumA, float2 minimumB, float2 maximumB)
    {
        return minimumA.x <= maximumB.x && maximumA.x >= minimumB.x && minimumA.y <= maximumB.y && maximumA.y >= minimumB.y;
    }

    private static float SignedArea(float2[] outline)
    {
        float area = 0f;
        for (int pointIndex = 0; pointIndex < outline.Length; pointIndex++)
        {
            float2 current = outline[pointIndex];
            float2 next = outline[(pointIndex + 1) % outline.Length];
            area += current.x * next.y - next.x * current.y;
        }
        return area * 0.5f;
    }

    private static bool PointInPolygon(float2 point, float2[] outline)
    {
        bool inside = false;
        for (int pointIndex = 0, previousIndex = outline.Length - 1; pointIndex < outline.Length; previousIndex = pointIndex++)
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
