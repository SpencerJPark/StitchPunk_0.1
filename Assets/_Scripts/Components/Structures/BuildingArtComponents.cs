using Unity.Entities;
using Unity.Mathematics;

// How a building's art follows its state. These sit on the building, not on the art: the art entity's component set decides its draw.

// The shape a store shows when empty, part full and full. CampStoreArtSystem swaps between them.
public struct CampStoreArt : IComponentData
{
    public Entity artEntity;
    public int emptyShapeIndex;
    public int partFullShapeIndex;
    public int fullShapeIndex;
}

// The colour of the smelter's fire while it burns and while it stands cold (linear). SmelterArtSystem swaps between them.
public struct SmelterArt : IComponentData
{
    public Entity artEntity;
    public float4 litFireColour;
    public float4 coldFireColour;
}
