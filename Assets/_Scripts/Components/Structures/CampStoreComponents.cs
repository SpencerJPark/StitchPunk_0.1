using Unity.Entities;

// A placed building that stores one kind of resource (OpenWorldSlice OS-D35). Its stock is its own ResourceStack row, its limit its own
// StorageCapacity row, and ResourceChangeSystem applies its ResourceChangeRequests like any other ledger's.
public struct CampStore : IComponentData
{
    public ResourceType resourceType;
}
