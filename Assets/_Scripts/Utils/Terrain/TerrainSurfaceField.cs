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

public struct TerrainSurfaceRampInput
{
    public int plateauIndex;
    public float2 edgePointWorld;
    public float2 outwardDirection;
    public float widthMetres;
    public float runMetres;
    public bool protrudes;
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
            ComputeRampBounds(ramps[rampIndex], out float2 rampMin, out float2 rampMax);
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

    // Corners of the area TrySampleRamp answers for, CCW-agnostic order: near-left, near-right, far-right, far-left.
    public void GetRampFootprintCorners(int rampIndex, float2[] fourCorners)
    {
        RampFootprint ramp = rampFootprints[rampIndex];
        float sideSign = ramp.protrudes ? 1f : -1f;
        float2 nearPoint = ramp.edgePoint - ramp.direction * (sideSign * RampInnerOverlapMetres);
        float2 farPoint = ramp.edgePoint + ramp.direction * (sideSign * ramp.run);
        float2 halfAcross = ramp.across * ramp.halfWidth;
        fourCorners[0] = nearPoint - halfAcross;
        fourCorners[1] = nearPoint + halfAcross;
        fourCorners[2] = farPoint + halfAcross;
        fourCorners[3] = farPoint - halfAcross;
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

    private static bool TrySampleRamp(RampFootprint ramp, float2 worldXZ, out float offsetMetres)
    {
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
