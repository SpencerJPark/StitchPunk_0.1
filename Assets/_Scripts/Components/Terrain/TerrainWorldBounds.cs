using Unity.Entities;
using Unity.Mathematics;

// The land of a world that ends in sea and a horizon ridge (BigWorldTest BW-D3 to BW-D6). Baked by TerrainWorldAuthoring only when
// the world opts in, so worlds without an edge keep an unlimited camera. The camera focus limit and the sea and backdrop read it.
public struct TerrainWorldBounds : IComponentData
{
    // World XZ of the tile grid's outer corners (tile c spans c * 100 - 50 to c * 100 + 50).
    public float2 landMinMetres;
    public float2 landMaxMetres;
    public float seaLevelMetres;
    // TerrainWorldEdges flags.
    public byte seaEdges;
    // One TerrainWorldEdges flag, or 0 when no edge carries the ridge and backdrop.
    public byte horizonEdge;
    // Above sea level, at the ridge's crest.
    public float horizonRidgeHeightMetres;
    // How far beyond the land edge the backdrop cards stand.
    public float horizonBackdropDistanceMetres;
}

public static class TerrainWorldEdges
{
    public const byte South = 1;
    public const byte East = 2;
    public const byte West = 4;
    public const byte North = 8;
}
