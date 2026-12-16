using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Applies what the player presses at an empty shop or their own: taking it over, putting zombies up for sale, taking them back,
// emptying the till, leaving a zombie in charge (Shops_System.md SH-4, SH-5). ShopTradeSystem clears the presses after it.
// Not Burst-compiled: a zombie changes hands through the EntityManager.
[UpdateInGroup(typeof(TradeSystemGroup))]
[UpdateBefore(typeof(ShopTradeSystem))]
public partial struct PlayerShopSystem : ISystem
{
    private PlayerShopStock stock;
    private EntityQuery openCounterQuery;

    public void OnCreate(ref SystemState state)
    {
        stock = PlayerShopStock.Create(state.EntityManager);
        openCounterQuery = SystemAPI.QueryBuilder().WithAll<ShopOpen, ShopRequest, ShopCounter, TradeGoods, ZombiePrice>().Build();
        state.RequireForUpdate(openCounterQuery);
        state.RequireForUpdate<Player>();
    }

    public void OnUpdate(ref SystemState state)
    {
        state.CompleteDependency();
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        NativeArray<Entity> openCounters = openCounterQuery.ToEntityArray(Allocator.Temp);
        for (int counterIndex = 0; counterIndex < openCounters.Length; counterIndex++)
        {
            NativeArray<ShopRequest> requests = entityManager.GetBuffer<ShopRequest>(openCounters[counterIndex], true).ToNativeArray(Allocator.Temp);
            for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
                Apply(entityManager, playerEntity, openCounters[counterIndex], requests[requestIndex]);
            requests.Dispose();
        }
        openCounters.Dispose();
    }

    private void Apply(EntityManager entityManager, Entity playerEntity, Entity counterEntity, ShopRequest request)
    {
        ShopOwner owner = entityManager.GetComponentData<ShopCounter>(counterEntity).owner;
        if (request.kind == ShopRequestKind.TakeOver && owner == ShopOwner.ToLet) TakeOver(entityManager, playerEntity, counterEntity);
        if (owner != ShopOwner.Player) return;
        switch (request.kind)
        {
            case ShopRequestKind.PutZombieUpForSale:
                stock.TryPutUpForSale(entityManager, counterEntity, request.unitType);
                break;
            case ShopRequestKind.TakeZombieBack:
                stock.TryTakeBack(entityManager, counterEntity, request.unitType);
                break;
            case ShopRequestKind.EmptyTill:
                EmptyTill(entityManager, playerEntity, counterEntity);
                break;
            case ShopRequestKind.LeaveZombieInCharge:
                LeaveNearestZombieInCharge(entityManager, counterEntity);
                break;
            case ShopRequestKind.RelieveZombieInCharge:
                Entity minder = stock.MinderOf(entityManager, entityManager.GetComponentData<ShopCounter>(counterEntity).spotId);
                if (minder == Entity.Null) break;
                GatherOrderWriter.EndGather(entityManager, minder);
                entityManager.RemoveComponent<ShopMinder>(minder);
                break;
        }
    }

    private static void TakeOver(EntityManager entityManager, Entity playerEntity, Entity counterEntity)
    {
        ShopCounter counter = entityManager.GetComponentData<ShopCounter>(counterEntity);
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (ResourceLedger.AmountAfterPendingChanges(entityManager, ledgerHolder, ResourceType.Currency) < counter.priceToTakeOver) return;
        DynamicBuffer<ResourceChangeRequest> ledgerRequests = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder);
        ResourceLedger.QueueAdd(ref ledgerRequests, ResourceType.Currency, -counter.priceToTakeOver);
        counter.owner = ShopOwner.Player;
        counter.customersDue = 0f;
        entityManager.SetComponentData(counterEntity, counter);
    }

    private static void EmptyTill(EntityManager entityManager, Entity playerEntity, Entity counterEntity)
    {
        DynamicBuffer<TradeGoods> goodsRows = entityManager.GetBuffer<TradeGoods>(counterEntity);
        int tillRowIndex = ShopRules.TillRowOf(goodsRows);
        if (tillRowIndex < 0) return;
        TradeGoods till = goodsRows[tillRowIndex];
        // What does not fit the caravan stays in the till.
        till.amount -= PlayerCargo.AddUpToRoom(entityManager, ResourceLedger.HolderOf(entityManager, playerEntity), ResourceType.Currency, till.amount);
        goodsRows[tillRowIndex] = till;
    }

    private void LeaveNearestZombieInCharge(EntityManager entityManager, Entity counterEntity)
    {
        int counterSpotId = entityManager.GetComponentData<ShopCounter>(counterEntity).spotId;
        NativeList<Entity> nearbyZombies = stock.NearbyArmy(entityManager, counterEntity);
        if (nearbyZombies.Length == 0 || stock.MinderOf(entityManager, counterSpotId) != Entity.Null) return;
        Entity zombie = nearbyZombies[0];
        if (!entityManager.HasComponent<MinionGatherOrder>(zombie)) return;

        entityManager.SetComponentData(zombie, new MinionGatherOrder
        {
            phase = GatherPhase.MindingShop, node = counterEntity, lastIssuedDestination = new float3(float.MaxValue), lastIssuedTime = -1000,
        });
        if (entityManager.HasComponent<MinionStandingOrder>(zombie))
            entityManager.SetComponentData(zombie, new MinionStandingOrder { type = StandingOrderType.None });
        entityManager.AddComponentData(zombie, new ShopMinder { counterSpotId = counterSpotId });
    }
}
