using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Copies every shop counter into the GameData snapshot just before PersistentSaveSystem serializes it (the PopulationSaveSyncSystem pattern).
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct ShopSaveSyncSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameDataTag>();
        state.RequireForUpdate<ShopCounter>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();

        // The load side can only restore into a component the entity already has, so it must exist from the first frame.
        if (!entityManager.HasComponent<ShopsSnapshot>(gameDataEntity))
            entityManager.AddComponent<ShopsSnapshot>(gameDataEntity);
        if (!entityManager.HasComponent<PlayerShopsSnapshot>(gameDataEntity))
            entityManager.AddComponent<PlayerShopsSnapshot>(gameDataEntity);
        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;

        ShopsSnapshot snapshot = default;
        snapshot.hasData = 1;
        PlayerShopsSnapshot playerShops = default;
        playerShops.hasData = 1;
        foreach ((RefRO<ShopCounter> counter, DynamicBuffer<TradeGoods> goodsRows) in SystemAPI.Query<RefRO<ShopCounter>, DynamicBuffer<TradeGoods>>())
        {
            if (snapshot.shops.Length >= snapshot.shops.Capacity)
            {
                Debug.LogWarning($"[ShopSave] The save holds {snapshot.shops.Capacity} shops; the rest were left out.");
                break;
            }
            ShopSnapshotEntry entry = new ShopSnapshotEntry { spotId = counter.ValueRO.spotId, restockedOnWorldDay = counter.ValueRO.restockedOnWorldDay };
            for (int rowIndex = 0; rowIndex < goodsRows.Length && entry.amounts.Length < entry.amounts.Capacity; rowIndex++)
                entry.amounts.Add((ushort)math.clamp(goodsRows[rowIndex].amount, 0, ushort.MaxValue));
            snapshot.shops.Add(entry);
            if (counter.ValueRO.owner != ShopOwner.Keeper && playerShops.shops.Length < playerShops.shops.Capacity)
            {
                playerShops.shops.Add(new PlayerShopSnapshotEntry
                {
                    spotId = counter.ValueRO.spotId, owner = counter.ValueRO.owner, customersDue = counter.ValueRO.customersDue,
                });
            }
        }
        entityManager.SetComponentData(gameDataEntity, snapshot);
        entityManager.SetComponentData(gameDataEntity, playerShops);
    }
}
