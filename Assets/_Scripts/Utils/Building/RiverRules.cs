using Unity.Collections;
using Unity.Mathematics;

// Where the water is, for placing buildings. Burst-callable.
public static class RiverRules
{
    // Metres from the water's edge, below 0 in the water. float.MaxValue when there is no river.
    public static float MetresFromWater(in NativeArray<RiverSegment> segments, float2 pointXZ, out float2 towardWater)
    {
        float nearestMetres = float.MaxValue;
        towardWater = float2.zero;
        for (int segmentIndex = 0; segmentIndex < segments.Length; segmentIndex++)
        {
            RiverSegment segment = segments[segmentIndex];
            float2 along = segment.endXZ - segment.startXZ;
            float share01 = math.saturate(math.dot(pointXZ - segment.startXZ, along) / math.max(math.lengthsq(along), 1e-6f));
            float2 toMiddle = segment.startXZ + along * share01 - pointXZ;
            float metres = math.length(toMiddle) - math.lerp(segment.startHalfWidth, segment.endHalfWidth, share01);
            if (metres >= nearestMetres) continue;
            nearestMetres = metres;
            towardWater = math.normalizesafe(toMiddle);
        }
        return nearestMetres;
    }

    public static bool IsInWater(in NativeArray<RiverSegment> segments, float2 pointXZ) => MetresFromWater(in segments, pointXZ, out float2 _) < 0f;

    public static bool IsAtTheWatersEdge(in NativeArray<RiverSegment> segments, float2 buildingCentreXZ)
    {
        float metres = MetresFromWater(in segments, buildingCentreXZ, out float2 _);
        return metres >= ConstGameData.Power.RIVERSIDE_NEAREST_METRES && metres <= ConstGameData.Power.RIVERSIDE_FARTHEST_METRES;
    }

    // Nothing is built in the water, and a BesideRiver building must also stand at its edge.
    public static bool CellFits(in NativeArray<RiverSegment> segments, int2 cell, int2 originCell, int2 rotatedSize, BuildingPlacementRule placementRule)
    {
        float cellSize = ConstGameData.Building.CELL_SIZE_METRES;
        if (IsInWater(in segments, BuildGridMath.CellCentre(cell, cellSize, 0f).xz)) return false;
        return placementRule != BuildingPlacementRule.BesideRiver
            || IsAtTheWatersEdge(in segments, BuildGridMath.FootprintCentre(originCell, rotatedSize, cellSize, 0f).xz);
    }

    // A building's front is -z, so this turns that side to the river.
    public static int QuarterTurnsFacingWater(in NativeArray<RiverSegment> segments, float2 buildingCentreXZ)
    {
        MetresFromWater(in segments, buildingCentreXZ, out float2 towardWater);
        int bestQuarterTurns = 0;
        float bestAlignment = float.MinValue;
        for (int quarterTurns = 0; quarterTurns < 4; quarterTurns++)
        {
            float3 front = math.rotate(BuildGridMath.RotationForQuarterTurns(quarterTurns), new float3(0f, 0f, -1f));
            float alignment = math.dot(front.xz, towardWater);
            if (alignment <= bestAlignment + 1e-4f) continue;
            bestAlignment = alignment;
            bestQuarterTurns = quarterTurns;
        }
        return bestQuarterTurns;
    }
}
