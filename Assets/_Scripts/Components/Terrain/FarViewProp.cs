using Unity.Entities;
using Unity.Mathematics;

// A copy of something tall enough to read from far away (a tree, a pond, a road), kept in the far-view layer so the land beyond
// the loaded tiles is not bare. It draws only while its own tile is not loaded; the real object takes over when it is.
public struct FarViewProp : IComponentData
{
    public int2 tileCoordinate;
}
