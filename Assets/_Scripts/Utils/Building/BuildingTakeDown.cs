using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Taking a building down (OpenWorldSlice OS-D38): half its cost comes back, and so does everything inside it. Nothing is thrown away, so
// it is refused while the other stores at camp and the caravan have no room for all of it. Main thread.
public static class BuildingTakeDown
{
    public struct Return
    {
        public ResourceType resourceType;
        public int          amount;
    }

    public static void CollectReturns(
        EntityManager entityManager, Entity building, ref BuildingDefinitionBlob definition, NativeList<Return> returnsOut)
    {
        returnsOut.Clear();
        for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
            Add(returnsOut, definition.cost[costIndex].resourceType, RefundFor(definition.cost[costIndex].amount));

        if (entityManager.HasComponent<CampStore>(building) && entityManager.HasBuffer<ResourceStack>(building))
        {
            DynamicBuffer<ResourceStack> storedRows = entityManager.GetBuffer<ResourceStack>(building, true);
            for (int rowIndex = 0; rowIndex < storedRows.Length; rowIndex++)
                Add(returnsOut, storedRows[rowIndex].resourceType, storedRows[rowIndex].amount);
        }
        if (entityManager.HasComponent<GeneratorFuel>(building))
        {
            GeneratorFuel fuel = entityManager.GetComponentData<GeneratorFuel>(building);
            Add(returnsOut, ResourceType.Wood, fuel.woodInHopper + fuel.woodWithWorker);
        }
        if (entityManager.HasComponent<Smelter>(building))
        {
            Smelter smelter = entityManager.GetComponentData<Smelter>(building);
            Add(returnsOut, ResourceType.Ore, smelter.oreInHopper + smelter.oreWithWorker);
            Add(returnsOut, ResourceType.Wood, smelter.woodInHopper + smelter.woodWithWorker);
            Add(returnsOut, ResourceType.ScrapMetal, smelter.scrapWithWorker);
            if (entityManager.HasComponent<ResourceNode>(building))
                Add(returnsOut, ResourceType.ScrapMetal, entityManager.GetComponentData<ResourceNode>(building).remaining);
        }
    }

    public static int RefundFor(int costAmount)
    {
        return (int)math.floor(math.max(costAmount, 0) * ConstGameData.Building.TAKE_DOWN_REFUND_SHARE01);
    }

    // The other stores at camp take their own kind first, so the caravan's space goes to what has nowhere else.
    public static bool AllFits(
        EntityManager entityManager, Entity caravanLedger, NativeArray<Entity> campStores, Entity building, NativeList<Return> returns)
    {
        int sharedSpaceNeeded = 0;
        int sharedSpaceLeft   = PlayerCargo.RoomFor(entityManager, caravanLedger, ResourceType.Wood);
        for (int returnIndex = 0; returnIndex < returns.Length; returnIndex++)
        {
            Return returned = returns[returnIndex];
            int leftForCaravan = returned.amount;
            for (int storeIndex = 0; storeIndex < campStores.Length && leftForCaravan > 0; storeIndex++)
                if (IsUsableStore(entityManager, caravanLedger, campStores[storeIndex], building, returned.resourceType))
                    leftForCaravan -= math.min(leftForCaravan, PlayerCargo.RoomFor(entityManager, campStores[storeIndex], returned.resourceType));

            if (leftForCaravan > PlayerCargo.RoomFor(entityManager, caravanLedger, returned.resourceType)) return false;
            sharedSpaceNeeded += leftForCaravan * CargoSpace.SpacePerUnit(returned.resourceType);
        }
        return sharedSpaceNeeded <= sharedSpaceLeft;
    }

    // Call only when AllFits.
    public static void PayOut(
        EntityManager entityManager, Entity caravanLedger, NativeArray<Entity> campStores, Entity building, NativeList<Return> returns)
    {
        for (int returnIndex = 0; returnIndex < returns.Length; returnIndex++)
        {
            Return returned = returns[returnIndex];
            int leftForCaravan = returned.amount;
            for (int storeIndex = 0; storeIndex < campStores.Length && leftForCaravan > 0; storeIndex++)
                if (IsUsableStore(entityManager, caravanLedger, campStores[storeIndex], building, returned.resourceType))
                    leftForCaravan -= PlayerCargo.AddUpToRoom(entityManager, campStores[storeIndex], returned.resourceType, leftForCaravan);
            PlayerCargo.AddUpToRoom(entityManager, caravanLedger, returned.resourceType, leftForCaravan);
        }
    }

    private static bool IsUsableStore(
        EntityManager entityManager, Entity caravanLedger, Entity storeEntity, Entity buildingComingDown, ResourceType resourceType)
    {
        return storeEntity != buildingComingDown
            && entityManager.GetComponentData<CampStore>(storeEntity).resourceType == resourceType
            && PlayerCargo.IsStoreAtCampOf(entityManager, caravanLedger, storeEntity);
    }

    private static void Add(NativeList<Return> returns, ResourceType resourceType, int amount)
    {
        if (amount <= 0) return;
        for (int returnIndex = 0; returnIndex < returns.Length; returnIndex++)
        {
            if (returns[returnIndex].resourceType != resourceType) continue;
            Return combined = returns[returnIndex];
            combined.amount += amount;
            returns[returnIndex] = combined;
            return;
        }
        returns.Add(new Return { resourceType = resourceType, amount = amount });
    }
}
