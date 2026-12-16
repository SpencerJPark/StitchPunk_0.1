using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Customers at the player's shops (Shops_System.md SH-D5): while someone serves, the hours of the world clock bring one at a time,
// wherever the player is. Each takes the zombie that has stood there longest and pays into the till. With the player near enough to see
// it, the customer is a townsperson who walks up first (SH-D6).
[UpdateInGroup(typeof(TradeSystemGroup))]
[UpdateAfter(typeof(ShopServiceSystem))]
public partial struct ShopSalesSystem : ISystem
{
    private PlayerShopStock stock;
    private EntityQuery townspeopleQuery;

    public void OnCreate(ref SystemState state)
    {
        stock = PlayerShopStock.Create(state.EntityManager);
        // An enabled UtilityBrain leaves out the player's zombies and anyone the simulation tiers have put to rest.
        townspeopleQuery = SystemAPI.QueryBuilder()
            .WithAll<Citizen, UtilityBrain, StateMachine, LocalTransform>().WithDisabled<Dead>().WithNone<PinnedActive>().Build();
        state.RequireForUpdate<ZombieForSale>();
        state.RequireForUpdate<ShopCounter>();
        state.RequireForUpdate<WorldClock>();
        state.RequireForUpdate<Player>();
    }

    public void OnUpdate(ref SystemState state)
    {
        WorldClock worldClock = SystemAPI.GetSingleton<WorldClock>();
        if (worldClock.isPaused || worldClock.secondsPerDay <= 0f) return;
        float deltaTime = SystemAPI.Time.DeltaTime;
        float hoursPassed = deltaTime / worldClock.secondsPerDay * 24f;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();

        NativeList<Entity> countersWithACustomer = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRW<ShopCounter> counter, Entity counterEntity) in SystemAPI.Query<RefRW<ShopCounter>>().WithAll<ZombiePrice>().WithEntityAccess())
        {
            if (counter.ValueRO.owner != ShopOwner.Player || counter.ValueRO.server == Entity.Null)
            {
                counter.ValueRW.customerOnTheWay = Entity.Null;
                continue;
            }
            counter.ValueRW.customersDue += ShopRules.CustomersIn(hoursPassed, counter.ValueRO.server == playerEntity);
            if (counter.ValueRO.customersDue >= 1f) countersWithACustomer.Add(counterEntity);
        }

        if (countersWithACustomer.Length > 0) state.CompleteDependency();
        for (int counterIndex = 0; counterIndex < countersWithACustomer.Length; counterIndex++)
        {
            if (IsStillWaitingForACustomer(state.EntityManager, playerEntity, countersWithACustomer[counterIndex], deltaTime)) continue;
            Serve(state.EntityManager, countersWithACustomer[counterIndex]);
        }
        countersWithACustomer.Dispose();
    }

    private bool IsStillWaitingForACustomer(EntityManager entityManager, Entity playerEntity, Entity counterEntity, float deltaTime)
    {
        ShopCounter counter = entityManager.GetComponentData<ShopCounter>(counterEntity);
        LocalTransform counterTransform = entityManager.GetComponentData<LocalTransform>(counterEntity);
        float3 customerPosition = ShopRules.CustomerPosition(in counterTransform);
        if (counter.customerOnTheWay == Entity.Null)
        {
            float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
            if (math.distance(playerPosition.xz, counterTransform.Position.xz) > ConstGameData.Shops.CUSTOMERS_ARE_SEEN_WITHIN_METRES) return false;
            if (stock.ForSaleAt(entityManager, counter.spotId).Length == 0) return false;
            Entity townsperson = NearestWithNothingBetterToDo(entityManager, customerPosition);
            if (townsperson == Entity.Null) return false;

            StateMachine stateMachine = entityManager.GetComponentData<StateMachine>(townsperson);
            // Engage, so that a chat or a stroll does not call them away halfway; a fight still does.
            StateMachineTransitions.SetPending(
                ref stateMachine, ActionType.Wander, BehaviorType.Wander, Entity.Null, customerPosition, true, AIPriorityTier.Engage);
            entityManager.SetComponentData(townsperson, stateMachine);
            counter.customerOnTheWay = townsperson;
            counter.secondsCustomerHasWalked = 0f;
            entityManager.SetComponentData(counterEntity, counter);
            return true;
        }

        counter.secondsCustomerHasWalked += deltaTime;
        // LocalTransform, because a body a load has destroyed still exists for a frame.
        bool isStillComing = entityManager.HasComponent<LocalTransform>(counter.customerOnTheWay)
            && !entityManager.IsComponentEnabled<Dead>(counter.customerOnTheWay)
            && counter.secondsCustomerHasWalked < ConstGameData.Shops.SALE_WAITS_AT_MOST_SECONDS;
        bool hasArrived = isStillComing && math.distance(
            entityManager.GetComponentData<LocalTransform>(counter.customerOnTheWay).Position.xz, customerPosition.xz) <= ConstGameData.Shops.CUSTOMER_HAS_ARRIVED_WITHIN_METRES;
        if (hasArrived && entityManager.HasComponent<EmoteState>(counter.customerOnTheWay))
        {
            EmoteState emoteState = entityManager.GetComponentData<EmoteState>(counter.customerOnTheWay);
            if (EmoteRules.TryShow(ref emoteState, EmoteIcon.Happy, ConstGameData.Shops.CUSTOMER_SMILE_SECONDS, EmoteRules.AmbientPriority))
                entityManager.SetComponentData(counter.customerOnTheWay, emoteState);
        }
        bool isStillWaiting = isStillComing && !hasArrived;
        if (!isStillWaiting) counter.customerOnTheWay = Entity.Null;
        entityManager.SetComponentData(counterEntity, counter);
        return isStillWaiting;
    }

    private Entity NearestWithNothingBetterToDo(EntityManager entityManager, float3 customerPosition)
    {
        NativeArray<Entity> townspeople = townspeopleQuery.ToEntityArray(Allocator.Temp);
        Entity nearest = Entity.Null;
        float nearestMetres = ConstGameData.Shops.CUSTOMER_COMES_FROM_WITHIN_METRES;
        for (int personIndex = 0; personIndex < townspeople.Length; personIndex++)
        {
            Entity person = townspeople[personIndex];
            // Residents have homes and posts to be at; strangers passing through do the shopping.
            // Bandits and others placed by hand are fillers of no district.
            Citizen citizen = entityManager.GetComponentData<Citizen>(person);
            if (citizen.kind != PopulationKind.Filler || citizen.districtId == 0) continue;
            if (entityManager.HasComponent<Indoors>(person) && entityManager.IsComponentEnabled<Indoors>(person)) continue;
            StateMachine stateMachine = entityManager.GetComponentData<StateMachine>(person);
            if (stateMachine.pendingBehavior != BehaviorType.None || stateMachine.activePriority > AIPriorityTier.Ambient) continue;
            float metres = math.distance(entityManager.GetComponentData<LocalTransform>(person).Position.xz, customerPosition.xz);
            if (metres >= nearestMetres) continue;
            nearest = person;
            nearestMetres = metres;
        }
        townspeople.Dispose();
        return nearest;
    }

    private void Serve(EntityManager entityManager, Entity counterEntity)
    {
        ShopCounter counter = entityManager.GetComponentData<ShopCounter>(counterEntity);
        NativeList<Entity> forSale = stock.ForSaleAt(entityManager, counter.spotId);
        // A customer who finds nothing leaves; they do not queue up for the next zombie put out.
        counter.customersDue = forSale.Length == 0 ? 0f : counter.customersDue - 1f;
        entityManager.SetComponentData(counterEntity, counter);
        DynamicBuffer<TradeGoods> goodsRows = entityManager.GetBuffer<TradeGoods>(counterEntity);
        int tillRowIndex = ShopRules.TillRowOf(goodsRows);
        if (forSale.Length == 0 || tillRowIndex < 0) return;

        Entity soldZombie = forSale[0];
        for (int zombieIndex = 1; zombieIndex < forSale.Length; zombieIndex++)
        {
            if (entityManager.GetComponentData<ZombieForSale>(forSale[zombieIndex]).secondsSincePutUp
                > entityManager.GetComponentData<ZombieForSale>(soldZombie).secondsSincePutUp) soldZombie = forSale[zombieIndex];
        }

        TradeGoods till = goodsRows[tillRowIndex];
        till.amount += PlayerShopStock.PriceOf(entityManager, counterEntity, soldZombie);
        goodsRows[tillRowIndex] = till;

        LocalTransform counterTransform = entityManager.GetComponentData<LocalTransform>(counterEntity);
        bool leavesToTheRight = entityManager.GetComponentData<ZombieForSale>(soldZombie).placeIndex % 2 == 0;
        float3 walksOffTo = new float3(leavesToTheRight ? 1f : -1f, 0f, 0.3f) * ConstGameData.Shops.SOLD_ZOMBIE_WALKS_OFF_METRES;
        entityManager.RemoveComponent<ZombieForSale>(soldZombie);
        // From here it is like one handed over for a letter: it walks off and is cleared away once the player is far off.
        entityManager.AddComponentData(soldZombie, new DeliveredToClient
        {
            standPoint = counterTransform.Position + math.rotate(counterTransform.Rotation, walksOffTo),
        });
    }
}
