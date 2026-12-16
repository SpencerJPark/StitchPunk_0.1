using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Main-thread moves between the player's caravan and the stores at its camp (OpenWorldSlice OS-D37), and where the player's own
// gathering goes. Zombies use CampStorage, which follows the same rules inside a job.
public static class PlayerCargo
{
    public const string CARAVAN_FULL_MESSAGE = "The caravan is full";

    // Something bulky can be refused while the caravan still shows free space, so say why.
    public static string NoRoomMessage(ResourceType resourceType)
    {
        int spacePerUnit = CargoSpace.SpacePerUnit(resourceType);
        return spacePerUnit > 1
            ? "No room: a " + ResourceNodeFeedbackRules.ResourceUnitName(resourceType) + " takes " + spacePerUnit + " caravan space"
            : CARAVAN_FULL_MESSAGE;
    }

    // Null when goods can move. Otherwise what to tell the player.
    public static string WhyBlocked(EntityManager entityManager, Entity playerEntity, Entity storeEntity, bool puttingAway)
    {
        Entity caravanLedger = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (caravanLedger == playerEntity) return "You have no caravan";
        if (!IsStoreAtCampOf(entityManager, caravanLedger, storeEntity)) return "The caravan is too far away";

        ResourceType storedType = entityManager.GetComponentData<CampStore>(storeEntity).resourceType;
        if (puttingAway)
        {
            if (AmountToTakeFrom(entityManager, caravanLedger, storedType) <= 0)
                return "No " + ResourceNodeFeedbackRules.ResourceUnitName(storedType) + " in the caravan";
            return RoomFor(entityManager, storeEntity, storedType) <= 0 ? "This store is full" : null;
        }
        if (AmountToTakeFrom(entityManager, storeEntity, storedType) <= 0) return "This store is empty";
        return RoomFor(entityManager, caravanLedger, storedType) <= 0 ? NoRoomMessage(storedType) : null;
    }

    public static int Move(EntityManager entityManager, Entity fromLedger, Entity toLedger, ResourceType resourceType, int wantedAmount)
    {
        int movedAmount = math.min(wantedAmount,
            math.min(AmountToTakeFrom(entityManager, fromLedger, resourceType), RoomFor(entityManager, toLedger, resourceType)));
        if (movedAmount <= 0) return 0;
        DynamicBuffer<ResourceChangeRequest> fromRequests = entityManager.GetBuffer<ResourceChangeRequest>(fromLedger);
        ResourceLedger.QueueTakeFromHolderOnly(ref fromRequests, resourceType, movedAmount);
        DynamicBuffer<ResourceChangeRequest> toRequests = entityManager.GetBuffer<ResourceChangeRequest>(toLedger);
        ResourceLedger.QueueAdd(ref toRequests, resourceType, movedAmount);
        return movedAmount;
    }

    // Into the caravan while it has room, then into the stores at its camp. Returns how much found a place.
    public static int StoreGathered(
        EntityManager entityManager, Entity caravanLedger, EntityQuery campStoreQuery, ResourceType resourceType, int amount)
    {
        int storedAmount = AddUpToRoom(entityManager, caravanLedger, resourceType, amount);
        if (storedAmount >= amount) return storedAmount;

        NativeArray<Entity> storeEntities = campStoreQuery.ToEntityArray(Allocator.Temp);
        for (int storeIndex = 0; storeIndex < storeEntities.Length && storedAmount < amount; storeIndex++)
        {
            if (entityManager.GetComponentData<CampStore>(storeEntities[storeIndex]).resourceType != resourceType) continue;
            if (!IsStoreAtCampOf(entityManager, caravanLedger, storeEntities[storeIndex])) continue;
            storedAmount += AddUpToRoom(entityManager, storeEntities[storeIndex], resourceType, amount - storedAmount);
        }
        storeEntities.Dispose();
        return storedAmount;
    }

    public static bool HasRoomForGathered(EntityManager entityManager, Entity caravanLedger, EntityQuery campStoreQuery, ResourceType resourceType)
    {
        if (RoomFor(entityManager, caravanLedger, resourceType) > 0) return true;
        bool foundRoom = false;
        NativeArray<Entity> storeEntities = campStoreQuery.ToEntityArray(Allocator.Temp);
        for (int storeIndex = 0; storeIndex < storeEntities.Length && !foundRoom; storeIndex++)
        {
            foundRoom = entityManager.GetComponentData<CampStore>(storeEntities[storeIndex]).resourceType == resourceType
                && IsStoreAtCampOf(entityManager, caravanLedger, storeEntities[storeIndex])
                && RoomFor(entityManager, storeEntities[storeIndex], resourceType) > 0;
        }
        storeEntities.Dispose();
        return foundRoom;
    }

    public static int RoomFor(EntityManager entityManager, Entity ledger, ResourceType resourceType)
    {
        if (!entityManager.HasBuffer<ResourceStack>(ledger) || !entityManager.HasBuffer<StorageCapacity>(ledger)
            || !entityManager.HasBuffer<ResourceChangeRequest>(ledger)) return int.MaxValue;
        DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ledger, true);
        DynamicBuffer<StorageCapacity> capacities = entityManager.GetBuffer<StorageCapacity>(ledger, true);
        DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(ledger, true);
        return CargoSpace.RoomFor(in stack, in capacities, in requests, resourceType);
    }

    private static int AmountToTakeFrom(EntityManager entityManager, Entity ledger, ResourceType resourceType)
    {
        DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ledger, true);
        DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(ledger, true);
        return CargoSpace.AmountToTakeFrom(in stack, in requests, resourceType);
    }

    public static int AddUpToRoom(EntityManager entityManager, Entity ledger, ResourceType resourceType, int amount)
    {
        int addedAmount = math.min(amount, RoomFor(entityManager, ledger, resourceType));
        if (addedAmount <= 0) return 0;
        DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(ledger);
        ResourceLedger.QueueAdd(ref requests, resourceType, addedAmount);
        return addedAmount;
    }

    public static bool IsStoreAtCampOf(EntityManager entityManager, Entity caravanLedger, Entity storeEntity)
    {
        return entityManager.HasComponent<LocalTransform>(caravanLedger) && entityManager.HasComponent<LocalTransform>(storeEntity)
            && CampStorage.IsInCamp(
                entityManager.GetComponentData<LocalTransform>(caravanLedger).Position,
                entityManager.GetComponentData<LocalTransform>(storeEntity).Position);
    }
}
