using System.Collections.Generic;
using UnityEngine;

public static class TerrainFeatureEditApplier
{
    private const uint AddedIdBit = 0x80000000u;

    public static List<TerrainPlacementResult> Apply(IReadOnlyList<TerrainPlacementResult> plan, TerrainFeatureEdits edits)
    {
        List<TerrainPlacementResult> result = new List<TerrainPlacementResult>(plan.Count);
        if (edits == null)
        {
            for (int index = 0; index < plan.Count; index++)
            {
                result.Add(plan[index]);
            }
            return result;
        }

        HashSet<uint> deletedIds = new HashSet<uint>(edits.deleted);
        Dictionary<uint, Vector2> movedPositions = new Dictionary<uint, Vector2>();
        for (int index = 0; index < edits.moved.Count; index++)
        {
            movedPositions[edits.moved[index].placementId] = edits.moved[index].localXZ;
        }

        for (int index = 0; index < plan.Count; index++)
        {
            TerrainPlacementResult placement = plan[index];
            if (deletedIds.Contains(placement.placementId))
            {
                continue;
            }
            if (movedPositions.TryGetValue(placement.placementId, out Vector2 movedPosition))
            {
                Vector2 delta = movedPosition - placement.localXZ;
                placement.localXZ = movedPosition;
                if (placement.isSegment)
                {
                    placement.segmentEndLocalXZ += delta;
                }
            }
            result.Add(placement);
        }

        for (int index = 0; index < edits.added.Count; index++)
        {
            TerrainFeatureEdits.AddedPoint addedPoint = edits.added[index];
            result.Add(new TerrainPlacementResult
            {
                placementId = BuildAddedPlacementId(index, addedPoint.localXZ),
                localXZ = addedPoint.localXZ,
                yawDegrees = 0f,
                scale = 1f,
                placeableIndex = addedPoint.placeableIndex,
                isSegment = false,
            });
        }
        return result;
    }

    private static uint BuildAddedPlacementId(int addedIndex, Vector2 localXZ)
    {
        unchecked
        {
            uint hash = 2166136261u;
            hash = (hash ^ (uint)addedIndex) * 16777619u;
            hash = (hash ^ (uint)Mathf.RoundToInt(localXZ.x * 100f)) * 16777619u;
            hash = (hash ^ (uint)Mathf.RoundToInt(localXZ.y * 100f)) * 16777619u;
            return AddedIdBit | hash;
        }
    }
}
