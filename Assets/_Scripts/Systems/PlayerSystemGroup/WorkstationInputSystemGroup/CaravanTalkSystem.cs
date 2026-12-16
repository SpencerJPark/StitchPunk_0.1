using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Walking up to someone from a parked wagon and talking to them (InPersonTrade_System.md). Keeps PlayerTalkTarget on the
// nearest crew member in reach, and turns E into a conversation with them before CaravanTakeoverSystem reads it as the wagon.
[BurstCompile]
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateBefore(typeof(CaravanTakeoverSystem))]
public partial struct CaravanTalkSystem : ISystem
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
        state.RequireForUpdate<TravellingCaravan>();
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
            if (talkTarget.person == Entity.Null) continue;

            onInteractPlayerInputEnabled.ValueRW = false;
            SystemAPI.SetComponent(talkTarget.caravan, new CaravanShopOpen { speaker = talkTarget.person });
            SystemAPI.SetComponentEnabled<CaravanShopOpen>(talkTarget.caravan, true);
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
                if (metres >= nearestPerson.Value.metres || SeesThePlayerAsAThreat(crewSlot.unit)) continue;
                nearestPerson.Value = new NearestPerson
                {
                    talkTarget = new PlayerTalkTarget { person = crewSlot.unit, caravan = caravanEntity },
                    metres = metres,
                };
            }
        }

        // Robbed or hit by the player. The wagon can stay Parked through it, so the phase alone does not tell.
        private bool SeesThePlayerAsAThreat(Entity crewMember)
        {
            if (!threatLookup.TryGetBuffer(crewMember, out DynamicBuffer<ThreatEntry> threats)) return false;
            for (int threatIndex = 0; threatIndex < threats.Length; threatIndex++)
            {
                if (threats[threatIndex].attackerEntity == playerEntity) return true;
            }
            return false;
        }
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
