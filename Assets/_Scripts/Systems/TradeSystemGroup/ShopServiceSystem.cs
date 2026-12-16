using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Keeps ShopCounter.server on whoever is behind each counter in opening hours, and fills the shelves again each morning (Shops_System.md SH-D2).
// A keeper who is elsewhere in opening hours is sent to their post: far from the player their brain is off, so they would never set out,
// and left to choose for themselves they prefer a stroll nearby to a post across town.
// The player serves at their own shop by standing at it; otherwise the zombie they left in charge does.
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
        gatherHandle = new GatherMindersJob { keepersBySpotId = keepersBySpotId }.Schedule(gatherHandle);
        SystemAPI.TryGetSingletonEntity<Player>(out Entity playerEntity);
        bool hasBrainLibrary = SystemAPI.TryGetSingleton(out BrainLibrary brainLibrary) && brainLibrary.blob.IsCreated;
        state.Dependency = new ServeAndRestockJob
        {
            keepersBySpotId = keepersBySpotId,
            worldClock = SystemAPI.GetSingleton<WorldClock>(),
            deltaTime = SystemAPI.Time.DeltaTime,
            playerEntity = playerEntity,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            hasBrainLibrary = hasBrainLibrary,
            brainLibraryBlob = hasBrainLibrary ? brainLibrary.blob : default,
            utilityBrainLookup = SystemAPI.GetComponentLookup<UtilityBrain>(true),
            indoorsLookup = SystemAPI.GetComponentLookup<Indoors>(true),
            stateMachineLookup = SystemAPI.GetComponentLookup<StateMachine>(false),
            tierPromotionRequestLookup = SystemAPI.GetComponentLookup<TierPromotionRequest>(false),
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
    [WithDisabled(typeof(Dead))]
    private partial struct GatherMindersJob : IJobEntity
    {
        public NativeHashMap<int, PersonAtWork> keepersBySpotId;

        public void Execute(Entity minder, in ShopMinder shopMinder, in LocalTransform transform)
        {
            keepersBySpotId[shopMinder.counterSpotId] = new PersonAtWork { person = minder, position = transform.Position };
        }
    }

    [BurstCompile]
    private partial struct ServeAndRestockJob : IJobEntity
    {
        [ReadOnly] public NativeHashMap<int, PersonAtWork> keepersBySpotId;
        public WorldClock worldClock;
        public float deltaTime;
        public Entity playerEntity;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        public bool hasBrainLibrary;
        public BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
        [ReadOnly] public ComponentLookup<UtilityBrain> utilityBrainLookup;
        [ReadOnly] public ComponentLookup<Indoors> indoorsLookup;
        public ComponentLookup<StateMachine> stateMachineLookup;
        public ComponentLookup<TierPromotionRequest> tierPromotionRequestLookup;

        public void Execute(
            Entity counterEntity, ref ShopCounter counter, ref DynamicBuffer<TradeGoods> goodsRows, in DynamicBuffer<TradeGoodsStock> stockRows, in LocalTransform transform)
        {
            bool isOpen = ShopRules.IsOpenAt(worldClock.timeOfDay01, counter.opensAtHour, counter.closesAtHour);
            bool keeperIsHere = keepersBySpotId.TryGetValue(counter.spotId, out PersonAtWork keeper)
                && math.distance(keeper.position.xz, transform.Position.xz) <= ConstGameData.Shops.BEHIND_THE_COUNTER_METRES;
            counter.server = isOpen && keeperIsHere ? keeper.person : Entity.Null;
            if (counter.owner != ShopOwner.Keeper)
            {
                bool playerIsHere = transformLookup.TryGetComponent(playerEntity, out LocalTransform playerTransform)
                    && math.distance(playerTransform.Position.xz, transform.Position.xz) <= ConstGameData.Shops.BEHIND_THE_COUNTER_METRES;
                if (counter.owner == ShopOwner.ToLet) counter.server = Entity.Null;
                else if (isOpen && playerIsHere) counter.server = playerEntity;
                return;
            }

            counter.secondsUntilKeeperIsCalled -= deltaTime;
            if (isOpen && !keeperIsHere && keeper.person != Entity.Null && counter.secondsUntilKeeperIsCalled <= 0f)
            {
                counter.secondsUntilKeeperIsCalled = ConstGameData.Shops.CALL_KEEPER_INTERVAL_SECONDS;
                SendToTheirPost(keeper.person, counterEntity);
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

        private void SendToTheirPost(Entity keeper, Entity post)
        {
            // Still behind their own door: IndoorsSystem lets them out.
            if (indoorsLookup.HasComponent(keeper) && indoorsLookup.IsComponentEnabled(keeper)) return;

            if (tierPromotionRequestLookup.HasComponent(keeper))
            {
                tierPromotionRequestLookup[keeper] = new TierPromotionRequest { reason = TierPromotionReason.ShopIsOpening };
                tierPromotionRequestLookup.SetComponentEnabled(keeper, true);
            }

            // Fighting and fleeing come first, and someone already on their way is left to walk.
            if (!hasBrainLibrary || !utilityBrainLookup.TryGetComponent(keeper, out UtilityBrain utilityBrain)
                || !stateMachineLookup.TryGetComponent(keeper, out StateMachine stateMachine)
                || stateMachine.pendingBehavior != BehaviorType.None || stateMachine.activePriority > AIPriorityTier.Ambient
                || (stateMachine.action == ActionType.WorkAtPost && stateMachine.activeBehavior != BehaviorType.None))
                return;

            int actionDefIndex = BrainBlobUtils.GetActionDefIndex(ref brainLibraryBlob.Value, utilityBrain.unitType, ActionType.WorkAtPost);
            if (actionDefIndex < 0) return;
            StateMachineTransitions.SetPending(ref stateMachine, ActionType.WorkAtPost, brainLibraryBlob.Value.actionDefs[actionDefIndex].behavior,
                post, default, false, AIPriorityTier.Ambient);
            stateMachineLookup[keeper] = stateMachine;
        }
    }
}
