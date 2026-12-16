using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Keeps ShopCounter.server on whoever is behind each counter in opening hours, and fills the shelves again each morning (Shops_System.md SH-D2).
// A keeper who is elsewhere in opening hours is called in: far from the player their brain is off, so they would never set out, and
// a stroll or a chat already begun would otherwise run to its end.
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
            deltaTime = SystemAPI.Time.DeltaTime,
            stateMachineLookup = SystemAPI.GetComponentLookup<StateMachine>(true),
            tierPromotionRequestLookup = SystemAPI.GetComponentLookup<TierPromotionRequest>(false),
            actionInterruptRequestLookup = SystemAPI.GetComponentLookup<ActionInterruptRequest>(false),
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
        public float deltaTime;
        [ReadOnly] public ComponentLookup<StateMachine> stateMachineLookup;
        public ComponentLookup<TierPromotionRequest> tierPromotionRequestLookup;
        public ComponentLookup<ActionInterruptRequest> actionInterruptRequestLookup;

        public void Execute(
            ref ShopCounter counter, ref DynamicBuffer<TradeGoods> goodsRows, in DynamicBuffer<TradeGoodsStock> stockRows, in LocalTransform transform)
        {
            bool isOpen = ShopRules.IsOpenAt(worldClock.timeOfDay01, counter.opensAtHour, counter.closesAtHour);
            bool keeperIsHere = keepersBySpotId.TryGetValue(counter.spotId, out PersonAtWork keeper)
                && math.distance(keeper.position.xz, transform.Position.xz) <= ConstGameData.Shops.BEHIND_THE_COUNTER_METRES;
            counter.server = isOpen && keeperIsHere ? keeper.person : Entity.Null;

            counter.secondsUntilKeeperIsCalled -= deltaTime;
            if (isOpen && !keeperIsHere && keeper.person != Entity.Null && counter.secondsUntilKeeperIsCalled <= 0f)
            {
                counter.secondsUntilKeeperIsCalled = ConstGameData.Shops.CALL_KEEPER_INTERVAL_SECONDS;
                CallToWork(keeper.person);
            }

            int today = ShopRules.WorldDay(in worldClock);
            if (!isOpen || counter.restockedOnWorldDay == today) return;
            counter.restockedOnWorldDay = today;
            for (int rowIndex = 0; rowIndex < goodsRows.Length && rowIndex < stockRows.Length; rowIndex++)
            {
                TradeGoods goodsRow = goodsRows[rowIndex];
                goodsRow.amount = stockRows[rowIndex].amount;
                goodsRows[rowIndex] = goodsRow;
            }
        }

        private void CallToWork(Entity keeper)
        {
            if (tierPromotionRequestLookup.HasComponent(keeper))
            {
                tierPromotionRequestLookup[keeper] = new TierPromotionRequest { reason = TierPromotionReason.ShopIsOpening };
                tierPromotionRequestLookup.SetComponentEnabled(keeper, true);
            }
            // Fighting and fleeing come first, and someone already on their way is left to walk.
            if (stateMachineLookup.TryGetComponent(keeper, out StateMachine stateMachine) && actionInterruptRequestLookup.HasComponent(keeper)
                && stateMachine.activeBehavior != BehaviorType.None && stateMachine.activePriority <= AIPriorityTier.Ambient
                && stateMachine.action != ActionType.WorkAtPost)
                actionInterruptRequestLookup.SetComponentEnabled(keeper, true);
        }
    }
}
