using Unity.Entities;

// On a merged group entity: the design slot of the garment piece the group replaced. target is kept
// because the design variant (and so its colours) is picked by the unit's shape index for that target.
public struct MergedGroupDesignSlot : IComponentData
{
    public UnitPartId unitPart;
    public AnimationTarget target;
}
