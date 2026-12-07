using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Living units by faction and ground cell, rebuilt each frame, so "who is near me" reads a few cells instead of a whole faction.
// Key and cell come from FactionSpatialIndexMath.
public struct FactionSpatialIndex : IComponentData
{
    public NativeParallelMultiHashMap<int, FactionSpatialEntry> entriesByFactionAndCell;
}

// Two keys can collide, so a reader checks faction and cell before trusting an entry.
public struct FactionSpatialEntry
{
    public Entity entity;
    public float3 position;
    public int2 cell;
    public byte faction;
}
