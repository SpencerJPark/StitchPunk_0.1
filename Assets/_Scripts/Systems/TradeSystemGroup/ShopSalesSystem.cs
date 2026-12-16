using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Customers at the player's shops (Shops_System.md SH-D5): while someone serves, the hours of the world clock bring one at a time,
// wherever the player is. Each takes the zombie that has stood there longest and pays into the till.
[UpdateInGroup(typeof(TradeSystemGroup))]
[UpdateAfter(typeof(ShopServiceSystem))]
public partial struct ShopSalesSystem : ISystem
{
    private PlayerShopStock stock;

    public void OnCreate(ref SystemState state)
    {
        stock = PlayerShopStock.Create(state.EntityManager);
        state.RequireForUpdate<ZombieForSale>();
        state.RequireForUpdate<ShopCounter>();
        state.RequireForUpdate<WorldClock>();
        state.RequireForUpdate<Player>();
    }

    public void OnUpdate(ref SystemState state)
    {
        WorldClock worldClock = SystemAPI.GetSingleton<WorldClock>();
        if (worldClock.isPaused || worldClock.secondsPerDay <= 0f) return;
        float hoursPassed = SystemAPI.Time.DeltaTime / worldClock.secondsPerDay * 24f;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();

        NativeList<Entity> countersWithACustomer = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRW<ShopCounter> counter, Entity counterEntity) in SystemAPI.Query<RefRW<ShopCounter>>().WithAll<ZombiePrice>().WithEntityAccess())
        {
            if (counter.ValueRO.owner != ShopOwner.Player || counter.ValueRO.server == Entity.Null) continue;
            counter.ValueRW.customersDue += ShopRules.CustomersIn(hoursPassed, counter.ValueRO.server == playerEntity);
            if (counter.ValueRO.customersDue >= 1f) countersWithACustomer.Add(counterEntity);
        }

        for (int counterIndex = 0; counterIndex < countersWithACustomer.Length; counterIndex++)
            Serve(state.EntityManager, countersWithACustomer[counterIndex]);
        countersWithACustomer.Dispose();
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
