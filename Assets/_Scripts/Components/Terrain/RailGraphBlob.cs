using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// nodeIndex indexes RoadGraphBlob.nodes; -1 means the station is not on any line.
public struct RailStationEntry
{
    public float3 position;
    public int nodeIndex;
    public FixedString64Bytes displayName;
    public float platformLengthMetres;
}

public struct RailStationsBlob
{
    public BlobArray<RailStationEntry> stations;
}

public struct RailGraphSingleton : IComponentData
{
    public BlobAssetReference<RoadGraphBlob> graph;
    public BlobAssetReference<RailStationsBlob> stations;
}
