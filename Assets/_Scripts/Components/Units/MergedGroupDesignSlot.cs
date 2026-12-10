using Unity.Entities;

// On a merged group entity: the design slot of the garment piece the group replaced. target is kept
// because the design variant (and so its colours) is picked by the unit's shape index for that target.
public struct MergedGroupDesignSlot : IComponentData
{
    public UnitPartId unitPart;
    public AnimationTarget target;
}

// On a merged group entity with colour regions, one per region in region order: the design slot whose colour
// that region takes. unitPart None = the region has no design slot and takes the clothing colour.
[InternalBufferCapacity(4)]
public struct MergedGroupRegionDesignSlot : IBufferElementData
{
    public UnitPartId unitPart;
    public AnimationTarget target;
}
