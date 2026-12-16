using Unity.Entities;

// Opt-in marker for the generic save system. Only unmanaged blittable components round-trip;
// structs holding an Entity or BlobAssetReference are excluded by PersistRegistry. Buffers are not saved.
public interface IPersist { }

// Normally a struct whose size changed since the save is dropped whole. This one keeps its saved values and starts the new fields at zero,
// so only ever add fields at the end.
public interface IPersistMayGrow : IPersist { }

// Stable cross-session identity, stored as a top-level field on the save record. Generated at save time if absent.
public struct PersistId : IComponentData
{
    public Hash128 value;
}

// Opt-in: this entity and its LinkedEntityGroup go into the exact-moment snapshot (SaveAndTitle SM-D1).
public struct MomentPersist : IComponentData { }

// Placed on a minion during load; MinionRestoreApplySystem patches the saved components by recordId, then removes it.
public struct RestorePending : IComponentData
{
    public int recordId;
}
