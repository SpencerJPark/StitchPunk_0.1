using Unity.Entities;

// After PersistentLoadSystem has patched the GameData snapshot, writes it back into the counters. Also runs after a save, when
// the snapshot equals the live shops and nothing changes.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(PersistentLoadSystem))]
public partial struct ShopLoadSyncSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameDataTag>();
        state.RequireForUpdate<ShopCounter>();
        state.RequireForUpdate<ShopsSnapshot>();
    }

    public void OnUpdate(ref SystemState state)
    {
        RestoreWhoOwnsEachShop(ref state);

        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        ShopsSnapshot snapshot = SystemAPI.GetComponent<ShopsSnapshot>(gameDataEntity);
        if (snapshot.hasData == 0) return;
        snapshot.hasData = 0;
        SystemAPI.SetComponent(gameDataEntity, snapshot);

        foreach ((RefRW<ShopCounter> counter, DynamicBuffer<TradeGoods> liveGoodsRows) in SystemAPI.Query<RefRW<ShopCounter>, DynamicBuffer<TradeGoods>>())
        {
            for (int shopIndex = 0; shopIndex < snapshot.shops.Length; shopIndex++)
            {
                ShopSnapshotEntry entry = snapshot.shops[shopIndex];
                if (entry.spotId != counter.ValueRO.spotId) continue;
                counter.ValueRW.restockedOnWorldDay = entry.restockedOnWorldDay;
                // A foreach variable cannot be written through; a copy of the handle can.
                DynamicBuffer<TradeGoods> goodsRows = liveGoodsRows;
                for (int rowIndex = 0; rowIndex < goodsRows.Length && rowIndex < entry.amounts.Length; rowIndex++)
                {
                    TradeGoods goodsRow = goodsRows[rowIndex];
                    goodsRow.amount = entry.amounts[rowIndex];
                    goodsRows[rowIndex] = goodsRow;
                }
                break;
            }
        }
    }

    private void RestoreWhoOwnsEachShop(ref SystemState state)
    {
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        if (!SystemAPI.HasComponent<PlayerShopsSnapshot>(gameDataEntity)) return;
        PlayerShopsSnapshot playerShops = SystemAPI.GetComponent<PlayerShopsSnapshot>(gameDataEntity);
        if (playerShops.hasData == 0) return;
        playerShops.hasData = 0;
        SystemAPI.SetComponent(gameDataEntity, playerShops);

        foreach (RefRW<ShopCounter> counter in SystemAPI.Query<RefRW<ShopCounter>>())
        {
            for (int shopIndex = 0; shopIndex < playerShops.shops.Length; shopIndex++)
            {
                PlayerShopSnapshotEntry entry = playerShops.shops[shopIndex];
                if (entry.spotId != counter.ValueRO.spotId || counter.ValueRO.owner == ShopOwner.Keeper) continue;
                counter.ValueRW.owner = entry.owner;
                counter.ValueRW.customersDue = entry.customersDue;
            }
        }
    }
}
