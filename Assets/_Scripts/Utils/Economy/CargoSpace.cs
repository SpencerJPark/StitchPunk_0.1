using Unity.Entities;
using Unity.Mathematics;

// How much a ledger holder still has room for (OpenWorldSlice OS-D37). The caravan has one limit shared by everything bulky, so taking
// more ore means leaving wood behind. Whoever moves goods asks here first: ResourceChangeSystem does not enforce the shared limit, so a
// reward paid straight to a full caravan overfills it rather than vanishing. Burst-callable.
public static class CargoSpace
{
    // The StorageCapacity row that holds the shared limit.
    public const ResourceType SHARED_LIMIT_ROW = ResourceType.None;

    public static bool TakesSpace(ResourceType resourceType)
    {
        return resourceType == ResourceType.Wood || resourceType == ResourceType.ScrapMetal
            || resourceType == ResourceType.Corpse || resourceType == ResourceType.Ore;
    }

    public static bool TryGetSharedLimit(in DynamicBuffer<StorageCapacity> capacities, out int limit)
    {
        limit = 0;
        for (int rowIndex = 0; rowIndex < capacities.Length; rowIndex++)
        {
            if (capacities[rowIndex].resourceType != SHARED_LIMIT_ROW) continue;
            limit = capacities[rowIndex].cap;
            return true;
        }
        return false;
    }

    public static int UsedSpace(in DynamicBuffer<ResourceStack> stack)
    {
        int usedSpace = 0;
        for (int rowIndex = 0; rowIndex < stack.Length; rowIndex++)
            if (TakesSpace(stack[rowIndex].resourceType)) usedSpace += stack[rowIndex].amount;
        return usedSpace;
    }

    // int.MaxValue when nothing limits it. Counts what is already queued to arrive, so two deliveries never fill the same last space.
    public static int RoomFor(
        in DynamicBuffer<ResourceStack> stack, in DynamicBuffer<StorageCapacity> capacities, in DynamicBuffer<ResourceChangeRequest> requests,
        ResourceType resourceType)
    {
        int room = int.MaxValue;
        for (int rowIndex = 0; rowIndex < capacities.Length; rowIndex++)
        {
            StorageCapacity capacity = capacities[rowIndex];
            if (capacity.resourceType == SHARED_LIMIT_ROW)
            {
                if (TakesSpace(resourceType)) room = math.min(room, capacity.cap - UsedSpace(in stack) - SpaceQueuedToArrive(in requests));
            }
            else if (capacity.resourceType == resourceType)
            {
                room = math.min(room, capacity.cap - ResourceLedger.GetHeldHere(in stack, resourceType) - AmountQueued(in requests, resourceType, 1));
            }
        }
        return math.max(room, 0);
    }

    // What is physically here and not already queued to leave, so two zombies never take the same ore.
    public static int AmountToTakeFrom(
        in DynamicBuffer<ResourceStack> stack, in DynamicBuffer<ResourceChangeRequest> requests, ResourceType resourceType)
    {
        return math.max(ResourceLedger.GetHeldHere(in stack, resourceType) - AmountQueued(in requests, resourceType, -1), 0);
    }

    private static int SpaceQueuedToArrive(in DynamicBuffer<ResourceChangeRequest> requests)
    {
        int queuedSpace = 0;
        for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
        {
            ResourceChangeRequest request = requests[requestIndex];
            if (TakesSpace(request.resourceType) && request.changeType != ResourceChangeType.Set) queuedSpace += math.max(request.value, 0);
        }
        return queuedSpace;
    }

    private static int AmountQueued(in DynamicBuffer<ResourceChangeRequest> requests, ResourceType resourceType, int direction)
    {
        int queued = 0;
        for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
        {
            ResourceChangeRequest request = requests[requestIndex];
            if (request.resourceType == resourceType && request.changeType != ResourceChangeType.Set)
                queued += math.max(request.value * direction, 0);
        }
        return queued;
    }
}
