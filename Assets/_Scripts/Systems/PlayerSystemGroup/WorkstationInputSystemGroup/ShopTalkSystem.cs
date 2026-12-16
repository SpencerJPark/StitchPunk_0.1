using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Walking up to someone from a parked wagon, or a shopkeeper at their counter, and talking to them (InPersonTrade_System.md,
// Shops_System.md). Keeps PlayerTalkTarget on the nearest one in reach, and turns E into a conversation with them before
// CaravanTakeoverSystem reads it as the wagon.
[BurstCompile]
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateBefore(typeof(CaravanTakeoverSystem))]
public partial struct ShopTalkSystem : ISystem
{
    private struct NearestPerson
    {
        public PlayerTalkTarget talkTarget;
        public float metres;
    }

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<PlayerTalkTarget>();
        NativeArray<EntityQuery> peopleToTalkTo = new NativeArray<EntityQuery>(2, Allocator.Temp);
        peopleToTalkTo[0] = SystemAPI.QueryBuilder().WithAll<TravellingCaravan>().Build();
        peopleToTalkTo[1] = SystemAPI.QueryBuilder().WithAll<ShopCounter>().Build();
        state.RequireAnyForUpdate(peopleToTalkTo);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();

        NativeReference<NearestPerson> nearestPerson = new NativeReference<NearestPerson>(state.WorldUpdateAllocator);
        nearestPerson.Value = new NearestPerson { metres = ConstGameData.Caravan.TALK_REACH_METRES };
        JobHandle findHandle = new FindNearestCrewMemberJob
        {
            playerEntity = playerEntity,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            threatLookup = SystemAPI.GetBufferLookup<ThreatEntry>(true),
            nearestPerson = nearestPerson,
        }.Schedule(state.Dependency);
        findHandle = new FindNearerCounterJob
        {
            playerEntity = playerEntity,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            threatLookup = SystemAPI.GetBufferLookup<ThreatEntry>(true),
            nearestPerson = nearestPerson,
        }.Schedule(findHandle);
        state.Dependency = new WriteTalkTargetUnlessSomethingIsNearerJob
        {
            playerEntity = playerEntity,
            nearestPerson = nearestPerson,
            targetLookup = SystemAPI.GetComponentLookup<Target>(true),
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            travellingCaravanLookup = SystemAPI.GetComponentLookup<TravellingCaravan>(true),
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            dialogueProviderLookup = SystemAPI.GetComponentLookup<DialogueProvider>(true),
            talkTargetLookup = SystemAPI.GetComponentLookup<PlayerTalkTarget>(false),
        }.Schedule(findHandle);

        foreach ((EnabledRefRW<OnInteractPlayerInput> onInteractPlayerInputEnabled, EnabledRefRO<DrivingCaravan> drivingCaravanEnabled,
                     EnabledRefRO<WorkstationMounted> workstationMountedEnabled)
                 in SystemAPI.Query<EnabledRefRW<OnInteractPlayerInput>, EnabledRefRO<DrivingCaravan>, EnabledRefRO<WorkstationMounted>>()
                     .WithAll<Player>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            if (!onInteractPlayerInputEnabled.ValueRO || drivingCaravanEnabled.ValueRO || workstationMountedEnabled.ValueRO) continue;
            // Only on the frame E is pressed: waits for the two jobs above.
            state.CompleteDependency();
            PlayerTalkTarget talkTarget = nearestPerson.Value.talkTarget;
            bool opensWithoutAPerson = SystemAPI.HasComponent<ShopCounter>(talkTarget.shop)
                && SystemAPI.GetComponent<ShopCounter>(talkTarget.shop).owner != ShopOwner.Keeper;
            if (talkTarget.person == Entity.Null && !opensWithoutAPerson) continue;

            onInteractPlayerInputEnabled.ValueRW = false;
            SystemAPI.SetComponent(talkTarget.shop, new ShopOpen { speaker = talkTarget.person });
            SystemAPI.SetComponentEnabled<ShopOpen>(talkTarget.shop, true);
        }
    }

    [BurstCompile]
    private partial struct FindNearestCrewMemberJob : IJobEntity
    {
        public Entity playerEntity;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        [ReadOnly] public ComponentLookup<Dead> deadLookup;
        [ReadOnly] public BufferLookup<ThreatEntry> threatLookup;
        public NativeReference<NearestPerson> nearestPerson;

        public void Execute(Entity caravanEntity, in TravellingCaravan travellingCaravan, in DynamicBuffer<CaravanCrewSlot> crewSlots)
        {
            // Bandits do not chat, and a crew that is boarding, fighting or fleeing has other things on its mind.
            if (travellingCaravan.phase != TravellingCaravanPhase.Parked || travellingCaravan.crewKind == CaravanCrewKind.Bandit) return;

            float3 playerPosition = transformLookup[playerEntity].Position;
            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                CaravanCrewSlot crewSlot = crewSlots[slotIndex];
                if (crewSlot.isDead || crewSlot.isAboard || !transformLookup.TryGetComponent(crewSlot.unit, out LocalTransform crewTransform)) continue;
                // The slot is only marked dead on CaravanCrewSystem's next check.
                if (deadLookup.HasComponent(crewSlot.unit) && deadLookup.IsComponentEnabled(crewSlot.unit)) continue;

                float metres = math.distance(playerPosition.xz, crewTransform.Position.xz);
                if (metres >= nearestPerson.Value.metres || SeesThePlayerAsAThreat(in threatLookup, crewSlot.unit, playerEntity)) continue;
                nearestPerson.Value = new NearestPerson
                {
                    talkTarget = new PlayerTalkTarget { person = crewSlot.unit, shop = caravanEntity },
                    metres = metres,
                };
            }
        }
    }

    // With nobody serving, the counter itself is the target, so the prompt can say why; E does nothing there. At an empty shop or the
    // player's own there is never anyone to talk to: the counter is the target and E opens its panel.
    [BurstCompile]
    private partial struct FindNearerCounterJob : IJobEntity
    {
        public Entity playerEntity;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        [ReadOnly] public BufferLookup<ThreatEntry> threatLookup;
        public NativeReference<NearestPerson> nearestPerson;

        public void Execute(Entity counterEntity, in ShopCounter counter, in LocalTransform counterTransform)
        {
            bool isServed = counter.owner == ShopOwner.Keeper && counter.server != Entity.Null;
            // To the counter or the keeper, whichever is nearer: they stand behind it, the customer before it.
            float2 playerPosition = transformLookup[playerEntity].Position.xz;
            float metres = math.distance(playerPosition, counterTransform.Position.xz);
            if (isServed && transformLookup.TryGetComponent(counter.server, out LocalTransform serverTransform))
                metres = math.min(metres, math.distance(playerPosition, serverTransform.Position.xz));
            bool someoneWasFound = nearestPerson.Value.talkTarget.shop != Entity.Null;
            if (metres >= (someoneWasFound ? nearestPerson.Value.metres : ConstGameData.Shops.COUNTER_TALK_REACH_METRES)) return;
            if (isServed && SeesThePlayerAsAThreat(in threatLookup, counter.server, playerEntity)) return;
            nearestPerson.Value = new NearestPerson
            {
                talkTarget = new PlayerTalkTarget { person = isServed ? counter.server : Entity.Null, shop = counterEntity },
                metres = metres,
            };
        }
    }

    // Robbed or hit by the player. The wagon can stay Parked through it, so the phase alone does not tell.
    private static bool SeesThePlayerAsAThreat(in BufferLookup<ThreatEntry> threatLookup, Entity person, Entity playerEntity)
    {
        if (!threatLookup.TryGetBuffer(person, out DynamicBuffer<ThreatEntry> threats)) return false;
        for (int threatIndex = 0; threatIndex < threats.Length; threatIndex++)
        {
            if (threats[threatIndex].attackerEntity == playerEntity) return true;
        }
        return false;
    }

    // A node to work or a body to raise that lies nearer than the person keeps the press. The wagon itself never does: it is
    // reached from anywhere along its side, so it would always be the nearer of the two.
    [BurstCompile]
    private struct WriteTalkTargetUnlessSomethingIsNearerJob : IJob
    {
        public Entity playerEntity;
        public NativeReference<NearestPerson> nearestPerson;
        [ReadOnly] public ComponentLookup<Target> targetLookup;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        [ReadOnly] public ComponentLookup<TravellingCaravan> travellingCaravanLookup;
        [ReadOnly] public ComponentLookup<Dead> deadLookup;
        [ReadOnly] public ComponentLookup<DialogueProvider> dialogueProviderLookup;
        public ComponentLookup<PlayerTalkTarget> talkTargetLookup;

        public void Execute()
        {
            if (SomethingElseIsNearer()) nearestPerson.Value = default;
            talkTargetLookup[playerEntity] = nearestPerson.Value.talkTarget;
        }

        private bool SomethingElseIsNearer()
        {
            if (!targetLookup.HasComponent(playerEntity) || !targetLookup.IsComponentEnabled(playerEntity)) return false;
            Entity targetEntity = targetLookup[playerEntity].entity;
            if (travellingCaravanLookup.HasComponent(targetEntity) || IsBystander(targetEntity)) return false;
            if (!transformLookup.TryGetComponent(targetEntity, out LocalTransform targetTransform)) return false;
            return math.distance(transformLookup[playerEntity].Position.xz, targetTransform.Position.xz) < nearestPerson.Value.metres;
        }

        // Every living citizen is PlayerInteractable, but E does nothing with one who has no dialogue.
        private bool IsBystander(Entity targetEntity)
        {
            bool isAlive = deadLookup.HasComponent(targetEntity) && !deadLookup.IsComponentEnabled(targetEntity);
            bool hasDialogue = dialogueProviderLookup.HasComponent(targetEntity) && dialogueProviderLookup.IsComponentEnabled(targetEntity);
            return isAlive && !hasDialogue;
        }
    }
}
