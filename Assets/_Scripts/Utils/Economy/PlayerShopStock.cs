using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// The zombies at the player's shop: which ones stand for sale, which nearby ones could, and moving one between the two. Main thread.
// Shared by PlayerShopSystem, ShopSalesSystem and the panel, so what the panel shows is what a press does.
public struct PlayerShopStock
{
    private EntityQuery forSaleQuery;
    private EntityQuery armyQuery;
    private EntityQuery minderQuery;

    public static PlayerShopStock Create(EntityManager entityManager)
    {
        using EntityQueryBuilder forSaleBuilder = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<ZombieForSale, UnitData, Health>().WithDisabled<Dead>();
        using EntityQueryBuilder armyBuilder = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Minion, UnitData, Health, LocalTransform>().WithDisabled<Dead>().WithNone<ShopMinder>();
        using EntityQueryBuilder minderBuilder = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<ShopMinder>().WithDisabled<Dead>();
        return new PlayerShopStock
        {
            forSaleQuery = entityManager.CreateEntityQuery(forSaleBuilder),
            armyQuery = entityManager.CreateEntityQuery(armyBuilder),
            minderQuery = entityManager.CreateEntityQuery(minderBuilder),
        };
    }

    // In the order of their places.
    public NativeList<Entity> ForSaleAt(EntityManager entityManager, int counterSpotId)
    {
        NativeList<Entity> forSale = new NativeList<Entity>(Allocator.Temp);
        NativeArray<Entity> candidates = forSaleQuery.ToEntityArray(Allocator.Temp);
        for (int placeIndex = 0; placeIndex < ConstGameData.Shops.MAXIMUM_ZOMBIES_FOR_SALE; placeIndex++)
        {
            for (int candidateIndex = 0; candidateIndex < candidates.Length; candidateIndex++)
            {
                ZombieForSale zombie = entityManager.GetComponentData<ZombieForSale>(candidates[candidateIndex]);
                if (zombie.counterSpotId == counterSpotId && zombie.placeIndex == placeIndex) forSale.Add(candidates[candidateIndex]);
            }
        }
        candidates.Dispose();
        return forSale;
    }

    // The player's own zombies close enough to put up for sale or leave in charge, nearest first.
    public NativeList<Entity> NearbyArmy(EntityManager entityManager, Entity counter)
    {
        float3 counterPosition = entityManager.GetComponentData<LocalTransform>(counter).Position;
        NativeList<Entity> nearby = new NativeList<Entity>(Allocator.Temp);
        NativeList<float> distances = new NativeList<float>(Allocator.Temp);
        NativeArray<Entity> candidates = armyQuery.ToEntityArray(Allocator.Temp);
        for (int candidateIndex = 0; candidateIndex < candidates.Length; candidateIndex++)
        {
            float metres = math.distance(entityManager.GetComponentData<LocalTransform>(candidates[candidateIndex]).Position.xz, counterPosition.xz);
            if (metres > ConstGameData.Shops.OFFER_ZOMBIES_WITHIN_METRES) continue;
            int insertAt = 0;
            while (insertAt < distances.Length && distances[insertAt] <= metres) insertAt++;
            nearby.InsertRange(insertAt, 1);
            distances.InsertRange(insertAt, 1);
            nearby[insertAt] = candidates[candidateIndex];
            distances[insertAt] = metres;
        }
        candidates.Dispose();
        distances.Dispose();
        return nearby;
    }

    public Entity MinderOf(EntityManager entityManager, int counterSpotId)
    {
        NativeArray<Entity> minders = minderQuery.ToEntityArray(Allocator.Temp);
        Entity found = Entity.Null;
        for (int minderIndex = 0; minderIndex < minders.Length && found == Entity.Null; minderIndex++)
            if (entityManager.GetComponentData<ShopMinder>(minders[minderIndex]).counterSpotId == counterSpotId) found = minders[minderIndex];
        minders.Dispose();
        return found;
    }

    public static int PriceOf(EntityManager entityManager, Entity counter, Entity zombie)
    {
        Health health = entityManager.GetComponentData<Health>(zombie);
        DynamicBuffer<ZombiePrice> prices = entityManager.GetBuffer<ZombiePrice>(counter, true);
        return ShopRules.ZombiePriceFor(
            in prices, entityManager.GetComponentData<UnitData>(zombie).unitType, health.healthAmount / (float)math.max(1, health.healthAmountMax));
    }

    public bool TryPutUpForSale(EntityManager entityManager, Entity counter, UnitType unitType)
    {
        LocalTransform counterTransform = entityManager.GetComponentData<LocalTransform>(counter);
        Entity zombie = FirstOfKind(entityManager, NearbyArmy(entityManager, counter), unitType);
        int counterSpotId = entityManager.GetComponentData<ShopCounter>(counter).spotId;
        int placeIndex = FirstFreePlace(entityManager, ForSaleAt(entityManager, counterSpotId));
        if (zombie == Entity.Null || placeIndex >= ConstGameData.Shops.MAXIMUM_ZOMBIES_FOR_SALE) return false;

        ArmyMembership.Leave(entityManager, zombie);
        entityManager.AddComponentData(zombie, new ZombieForSale
        {
            counterSpotId = counterSpotId, placeIndex = placeIndex, standPoint = ShopRules.SalePlacePosition(in counterTransform, placeIndex),
        });
        // Or the simulation tiers would switch its brain on when the player walks away and comes back.
        if (!entityManager.HasComponent<PinnedActive>(zombie)) entityManager.AddComponent<PinnedActive>(zombie);
        return true;
    }

    public bool TryTakeBack(EntityManager entityManager, Entity counter, UnitType unitType)
    {
        Entity zombie = FirstOfKind(
            entityManager, ForSaleAt(entityManager, entityManager.GetComponentData<ShopCounter>(counter).spotId), unitType);
        if (zombie == Entity.Null) return false;
        entityManager.RemoveComponent<ZombieForSale>(zombie);
        entityManager.RemoveComponent<PinnedActive>(zombie);
        ArmyMembership.Rejoin(entityManager, zombie);
        return true;
    }

    private static Entity FirstOfKind(EntityManager entityManager, NativeList<Entity> zombies, UnitType unitType)
    {
        for (int zombieIndex = 0; zombieIndex < zombies.Length; zombieIndex++)
            if (entityManager.GetComponentData<UnitData>(zombies[zombieIndex]).unitType == unitType) return zombies[zombieIndex];
        return Entity.Null;
    }

    private static int FirstFreePlace(EntityManager entityManager, NativeList<Entity> forSale)
    {
        // They come in place order, so the first gap is the first that does not match.
        int placeIndex = 0;
        while (placeIndex < forSale.Length && entityManager.GetComponentData<ZombieForSale>(forSale[placeIndex]).placeIndex == placeIndex) placeIndex++;
        return placeIndex;
    }
}
