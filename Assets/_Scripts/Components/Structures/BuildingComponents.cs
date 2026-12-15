using Unity.Entities;
using Unity.Mathematics;

// On every placed building: its occupancy. Footprint = library footprint rotated by rotationQuarterTurns, starting at originCell.
public struct PlacedBuilding : IComponentData
{
    public int definitionIndex;
    public int2 originCell;
    public int rotationQuarterTurns;
}
