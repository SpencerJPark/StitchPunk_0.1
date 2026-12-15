using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// Where NPC caravans may stop and drive in a world with an edge (TravellingCaravans_System.md Phase 7, BigWorldTest_System.md):
// on land, above sea level and out of the horizon ridge. The sea floor is not a nav wall, so the stop zones and the road
// graph are kept inside this rectangle instead.
public struct CaravanSafeLandRect
{
    public float2 minimumMetres;
    public float2 maximumMetres;

    public bool Contains(Vector3 worldPoint)
    {
        return worldPoint.x >= minimumMetres.x && worldPoint.x <= maximumMetres.x
            && worldPoint.z >= minimumMetres.y && worldPoint.z <= maximumMetres.y;
    }
}

public static class CaravanWorldEdgeGuard
{
    // Must match BigWorldBuilder.CoastFalloffWidthMetres and RidgeDepthTiles x 100 m (CaravanWorldEdgeGuardTests checks it):
    // inland of the coast band the builder puts sea level below the lowest ground, so this rectangle is also above the sea.
    public const float BigWorldCoastWidthMetres = 150f;
    public const float BigWorldRidgeDepthMetres = 200f;
    // Room for a zone's bays (14 m off the road) and its houses and benches (up to about 25 m off the road).
    public const float ZoneClearOfEdgeMetres = 30f;

    // seaEdges and horizonEdge are TerrainWorldEdges flags; an edge with neither keeps only the margin.
    public static CaravanSafeLandRect SafeLandRect(float2 landMinMetres, float2 landMaxMetres, byte seaEdges, byte horizonEdge,
        float coastWidthMetres, float ridgeDepthMetres, float marginMetres)
    {
        float southInset = marginMetres + EdgeInset(TerrainWorldEdges.South, seaEdges, horizonEdge, coastWidthMetres, ridgeDepthMetres);
        float northInset = marginMetres + EdgeInset(TerrainWorldEdges.North, seaEdges, horizonEdge, coastWidthMetres, ridgeDepthMetres);
        float westInset = marginMetres + EdgeInset(TerrainWorldEdges.West, seaEdges, horizonEdge, coastWidthMetres, ridgeDepthMetres);
        float eastInset = marginMetres + EdgeInset(TerrainWorldEdges.East, seaEdges, horizonEdge, coastWidthMetres, ridgeDepthMetres);
        return new CaravanSafeLandRect
        {
            minimumMetres = new float2(landMinMetres.x + westInset, landMinMetres.y + southInset),
            maximumMetres = new float2(landMaxMetres.x - eastInset, landMaxMetres.y - northInset)
        };
    }

    // Appends each stretch of the polyline that stays inside the rectangle, as its own polyline of at least two points.
    // A road that dips into the sea or climbs into the ridge becomes two dead ends, so no route can cross the gap.
    public static void AppendRunsInside(Vector3[] polyline, CaravanSafeLandRect safeLand, List<Vector3[]> runsInside)
    {
        List<Vector3> currentRun = new List<Vector3>();
        for (int pointIndex = 0; pointIndex < polyline.Length; pointIndex++)
        {
            if (safeLand.Contains(polyline[pointIndex]))
            {
                currentRun.Add(polyline[pointIndex]);
                continue;
            }
            if (currentRun.Count >= 2) runsInside.Add(currentRun.ToArray());
            currentRun.Clear();
        }
        if (currentRun.Count >= 2) runsInside.Add(currentRun.ToArray());
    }

    private static float EdgeInset(byte edge, byte seaEdges, byte horizonEdge, float coastWidthMetres, float ridgeDepthMetres)
    {
        float inset = 0f;
        if ((seaEdges & edge) != 0) inset = math.max(inset, coastWidthMetres);
        if ((horizonEdge & edge) != 0) inset = math.max(inset, ridgeDepthMetres);
        return inset;
    }
}
