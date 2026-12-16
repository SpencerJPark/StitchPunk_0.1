using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Applies what the player presses in a shop's panel (ShopUI): buying and selling with a trader or a shopkeeper, and
// stealing the cargo or the wagon from any crew. Closes the panel when the player walks off, the wagon moves on or the shop shuts.
[BurstCompile]
[UpdateInGroup(typeof(TradeSystemGroup))]
public partial struct ShopTradeSystem : ISystem
{
    private EntityQuery openShopQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        openShopQuery = SystemAPI.QueryBuilder().WithAll<ShopOpen, ShopRequest, TradeGoods>().Build();
        state.RequireForUpdate(openShopQuery);
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<WorldClock>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // A panel is up: everything below reads and writes other entities (the player, the ledger holder, the crew).
        state.CompleteDependency();
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        double nowWorldSeconds = SystemAPI.GetSingleton<WorldClock>().totalWorldSeconds;

        NativeArray<Entity> openShops = openShopQuery.ToEntityArray(Allocator.Temp);
        for (int shopIndex = 0; shopIndex < openShops.Length; shopIndex++)
        {
            Entity shopEntity = openShops[shopIndex];
            NativeArray<ShopRequest> requests = entityManager.GetBuffer<ShopRequest>(shopEntity, true).ToNativeArray(Allocator.Temp);
            entityManager.GetBuffer<ShopRequest>(shopEntity).Clear();

            Entity speaker = entityManager.GetComponentData<ShopOpen>(shopEntity).speaker;
            bool closePanel = !SomeoneIsStillThere(entityManager, shopEntity, speaker) || (speaker == Entity.Null
                ? IsFurtherThan(entityManager, shopEntity, playerPosition, ConstGameData.Caravan.SHOP_PANEL_CLOSES_BEYOND_METRES)
                : !CanStillTalk(entityManager, speaker, playerPosition));
            bool tradesNow = ShopPeople.TradesNow(entityManager, shopEntity);
            for (int requestIndex = 0; requestIndex < requests.Length && !closePanel; requestIndex++)
            {
                ShopRequest request = requests[requestIndex];
                switch (request.kind)
                {
                    case ShopRequestKind.Buy:
                        if (tradesNow) Buy(entityManager, shopEntity, playerEntity, request.resourceType, request.quantity);
                        break;
                    case ShopRequestKind.Sell:
                        if (tradesNow) Sell(entityManager, shopEntity, playerEntity, request.resourceType, request.quantity);
                        break;
                    case ShopRequestKind.StealCargo:
                        CaravanTheft.MoveCargoThatFitsToPlayer(entityManager, shopEntity, playerEntity);
                        CaravanTheft.TurnCrewOnThePlayer(entityManager, shopEntity, playerEntity);
                        closePanel = true;
                        break;
                    case ShopRequestKind.StealWagon:
                        // The player still has to climb on (E): the crew are after them by then.
                        CaravanTheft.TurnCrewOnThePlayer(entityManager, shopEntity, playerEntity);
                        CaravanTheft.LeaveWagonToThePlayer(entityManager, shopEntity, nowWorldSeconds);
                        closePanel = true;
                        break;
                    case ShopRequestKind.Close:
                        closePanel = true;
                        break;
                }
            }
            requests.Dispose();

            if (!closePanel) continue;
            // Cleared, or the next panel opened from the wagon itself would start as a conversation.
            entityManager.SetComponentData(shopEntity, new ShopOpen());
            entityManager.SetComponentEnabled<ShopOpen>(shopEntity, false);
        }
        openShops.Dispose();
    }

    private static bool SomeoneIsStillThere(EntityManager entityManager, Entity shopEntity, Entity speaker)
    {
        if (entityManager.HasComponent<ShopCounter>(shopEntity))
            return speaker != Entity.Null && entityManager.GetComponentData<ShopCounter>(shopEntity).server == speaker;
        TravellingCaravanPhase phase = entityManager.GetComponentData<TravellingCaravan>(shopEntity).phase;
        return phase == TravellingCaravanPhase.Parked || phase == TravellingCaravanPhase.Defending;
    }

    // Measured from the person, not the wagon: crew wander away from it while it is parked.
    private static bool CanStillTalk(EntityManager entityManager, Entity speaker, float3 playerPosition)
    {
        if (!entityManager.Exists(speaker) || !entityManager.HasComponent<LocalTransform>(speaker)) return false;
        if (entityManager.HasComponent<Dead>(speaker) && entityManager.IsComponentEnabled<Dead>(speaker)) return false;
        return !IsFurtherThan(entityManager, speaker, playerPosition, ConstGameData.Caravan.TALK_ENDS_BEYOND_METRES);
    }

    private static bool IsFurtherThan(EntityManager entityManager, Entity entity, float3 playerPosition, float metres)
    {
        return math.distance(playerPosition.xz, entityManager.GetComponentData<LocalTransform>(entity).Position.xz) > metres;
    }

    private static void Buy(EntityManager entityManager, Entity shopEntity, Entity playerEntity, ResourceType resourceType, int wantedQuantity)
    {
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        DynamicBuffer<TradeGoods> cargo = entityManager.GetBuffer<TradeGoods>(shopEntity);
        int rowIndex = RowOf(cargo, resourceType);
        if (rowIndex < 0 || cargo[rowIndex].priceToBuyOne <= 0 || resourceType == ResourceType.Currency) return;

        int priceForOne = cargo[rowIndex].priceToBuyOne;
        int quantity = math.min(wantedQuantity, cargo[rowIndex].amount);
        quantity = math.min(quantity, PlayerCargo.RoomFor(entityManager, ledgerHolder, resourceType));
        quantity = math.min(quantity, AmountAfterPendingChanges(entityManager, ledgerHolder, ResourceType.Currency) / priceForOne);
        if (quantity <= 0) return;

        DynamicBuffer<ResourceChangeRequest> ledgerRequests = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder);
        ResourceLedger.QueueAdd(ref ledgerRequests, ResourceType.Currency, -quantity * priceForOne);
        ResourceLedger.QueueAdd(ref ledgerRequests, resourceType, quantity);
        ChangeCargo(cargo, resourceType, -quantity);
        ChangeCargo(cargo, ResourceType.Currency, quantity * priceForOne);
    }

    private static void Sell(EntityManager entityManager, Entity shopEntity, Entity playerEntity, ResourceType resourceType, int wantedQuantity)
    {
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        DynamicBuffer<TradeGoods> cargo = entityManager.GetBuffer<TradeGoods>(shopEntity);
        int rowIndex = RowOf(cargo, resourceType);
        if (rowIndex < 0 || cargo[rowIndex].pricePaidForOne <= 0 || resourceType == ResourceType.Currency) return;

        int pricePaidForOne = cargo[rowIndex].pricePaidForOne;
        int purseRowIndex = RowOf(cargo, ResourceType.Currency);
        int purse = purseRowIndex < 0 ? 0 : cargo[purseRowIndex].amount;
        int quantity = math.min(wantedQuantity, AmountAfterPendingChanges(entityManager, ledgerHolder, resourceType));
        quantity = math.min(quantity, purse / pricePaidForOne);
        if (quantity <= 0) return;

        DynamicBuffer<ResourceChangeRequest> ledgerRequests = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder);
        ResourceLedger.QueueAdd(ref ledgerRequests, resourceType, -quantity);
        ResourceLedger.QueueAdd(ref ledgerRequests, ResourceType.Currency, quantity * pricePaidForOne);
        ChangeCargo(cargo, resourceType, quantity);
        ChangeCargo(cargo, ResourceType.Currency, -quantity * pricePaidForOne);
    }

    private static int RowOf(DynamicBuffer<TradeGoods> cargo, ResourceType resourceType)
    {
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            if (cargo[rowIndex].resourceType == resourceType) return rowIndex;
        }
        return -1;
    }

    private static void ChangeCargo(DynamicBuffer<TradeGoods> cargo, ResourceType resourceType, int delta)
    {
        int rowIndex = RowOf(cargo, resourceType);
        if (rowIndex < 0)
        {
            cargo.Add(new TradeGoods { resourceType = resourceType, amount = math.max(0, delta) });
            return;
        }
        TradeGoods row = cargo[rowIndex];
        row.amount = math.max(0, row.amount + delta);
        cargo[rowIndex] = row;
    }

    // The ledger only changes when ResourceChangeSystem runs, so two presses in one frame must count each other.
    private static int AmountAfterPendingChanges(EntityManager entityManager, Entity ledgerHolder, ResourceType resourceType)
    {
        DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ledgerHolder, true);
        int amount = ResourceLedger.Get(in stack, resourceType);
        DynamicBuffer<ResourceChangeRequest> pendingChanges = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder, true);
        for (int changeIndex = 0; changeIndex < pendingChanges.Length; changeIndex++)
        {
            ResourceChangeRequest change = pendingChanges[changeIndex];
            if (change.resourceType != resourceType) continue;
            amount = change.changeType == ResourceChangeType.Set ? change.value : amount + change.value;
        }
        return math.max(0, amount);
    }
}
