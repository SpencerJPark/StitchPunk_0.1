using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;

public static class RailGraphQuery
{
    [BurstCompile]
    public static bool TryFindRoute(ref RoadGraphBlob graph, ref RailStationsBlob stations, int fromStationIndex, int toStationIndex, ref NativeList<float3> outWaypoints)
    {
        int stationCount = stations.stations.Length;
        if (fromStationIndex < 0 || fromStationIndex >= stationCount
            || toStationIndex < 0 || toStationIndex >= stationCount)
        {
            return false;
        }

        if (stations.stations[fromStationIndex].nodeIndex < 0 || stations.stations[toStationIndex].nodeIndex < 0)
        {
            return false;
        }

        float3 fromPosition = stations.stations[fromStationIndex].position;
        float3 toPosition = stations.stations[toStationIndex].position;
        if (fromStationIndex == toStationIndex)
        {
            outWaypoints.Clear();
            outWaypoints.Add(fromPosition);
            return true;
        }

        return RoadGraphQuery.TryFindRoute(ref graph, in fromPosition, in toPosition, ref outWaypoints);
    }
}
