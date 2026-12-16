using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Keeps ShopCounter.server on whoever is behind each counter in opening hours, and fills the shelves again each morning (Shops_System.md SH-D2).
[BurstCompile]
[UpdateInGroup(typeof(TradeSystemGroup))]
[UpdateBefore(typeof(ShopTradeSystem))]
public partial struct ShopServiceSystem : ISystem
{
    private struct PersonAtWork
    {
        public Entity person;
        public float3 position;
    }

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<ShopCounter>();
        state.RequireForUpdate<WorldClock>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeHashMap<int, PersonAtWork> keepersBySpotId = new NativeHashMap<int, PersonAtWork>(16, state.WorldUpdateAllocator);
        JobHandle gatherHandle = new GatherKeepersJob { keepersBySpotId = keepersBySpotId }.Schedule(state.Dependency);
        state.Dependency = new ServeAndRestockJob
        {
            keepersBySpotId = keepersBySpotId,
            worldClock = SystemAPI.GetSingleton<WorldClock>(),
        }.Schedule(gatherHandle);
    }

    [BurstCompile]
    [WithDisabled(typeof(Dead), typeof(PlayerUnitBrain))]
    private partial struct GatherKeepersJob : IJobEntity
    {
        public NativeHashMap<int, PersonAtWork> keepersBySpotId;

        public void Execute(Entity person, in HouseholdMember householdMember, in Resident resident, in LocalTransform transform)
        {
            if (householdMember.isPostHolder && resident.workSpotId != 0)
                keepersBySpotId[resident.workSpotId] = new PersonAtWork { person = person, position = transform.Position };
        }
    }

    [BurstCompile]
    private partial struct ServeAndRestockJob : IJobEntity
    {
        [ReadOnly] public NativeHashMap<int, PersonAtWork> keepersBySpotId;
        public WorldClock worldClock;

        public void Execute(
            ref ShopCounter counter, ref DynamicBuffer<TradeGoods> goodsRows, in DynamicBuffer<TradeGoodsStock> stockRows, in LocalTransform transform)
        {
            bool isOpen = ShopRules.IsOpenAt(worldClock.timeOfDay01, counter.opensAtHour, counter.closesAtHour);
            bool keeperIsHere = keepersBySpotId.TryGetValue(counter.spotId, out PersonAtWork keeper)
                && math.distance(keeper.position.xz, transform.Position.xz) <= ConstGameData.Shops.BEHIND_THE_COUNTER_METRES;
            counter.server = isOpen && keeperIsHere ? keeper.person : Entity.Null;

            int today = ShopRules.WorldDay(worldClock.totalWorldSeconds, worldClock.secondsPerDay);
            if (!isOpen || counter.restockedOnWorldDay == today) return;
            counter.restockedOnWorldDay = today;
            for (int rowIndex = 0; rowIndex < goodsRows.Length && rowIndex < stockRows.Length; rowIndex++)
            {
                TradeGoods goodsRow = goodsRows[rowIndex];
                goodsRow.amount = stockRows[rowIndex].amount;
                goodsRows[rowIndex] = goodsRow;
            }
        }
    }
}
