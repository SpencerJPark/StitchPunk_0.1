using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Town fillers are sent back to their pool when they walk through a door or have been unseen for a while; the spawner
// brings them back at a door as a new person.
[BurstCompile]
[UpdateInGroup(typeof(DespawnSystemGroup))]
public partial struct FillerRecycleSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();

        bool hasCameraView = SystemAPI.TryGetSingleton<CameraView>(out CameraView cameraView);

        bool hasPlayerPosition = false;
        float3 playerPosition = float3.zero;
        Entity playerEntity;
        if (SystemAPI.TryGetSingletonEntity<TerrainNavFocus>(out playerEntity) && SystemAPI.HasComponent<LocalTransform>(playerEntity))
        {
            hasPlayerPosition = true;
            playerPosition = SystemAPI.GetComponent<LocalTransform>(playerEntity).Position;
        }
        else if (SystemAPI.TryGetSingletonEntity<Player>(out playerEntity) && SystemAPI.HasComponent<LocalTransform>(playerEntity))
        {
            hasPlayerPosition = true;
            playerPosition = SystemAPI.GetComponent<LocalTransform>(playerEntity).Position;
        }

        FillerRecycleJob job = new FillerRecycleJob
        {
            interactionSpotLookup = SystemAPI.GetComponentLookup<InteractionSpot>(true),
            stateMachineLookup = SystemAPI.GetComponentLookup<StateMachine>(true),
            spotLocalToWorldLookup = SystemAPI.GetComponentLookup<LocalToWorld>(true),
            hasCameraView = hasCameraView,
            cameraView = cameraView,
            hasPlayerPosition = hasPlayerPosition,
            playerPosition = playerPosition,
            puppetRadiusMetres = settings.puppetRadiusMetres,
            recycleDelaySeconds = settings.fillerRecycleDelaySeconds,
            deltaTime = SystemAPI.Time.DeltaTime,
        };
        state.Dependency = job.Schedule(state.Dependency);
    }

    [BurstCompile]
    [WithPresent(typeof(Despawn), typeof(CrowdAgent))]
    [WithNone(typeof(Dead), typeof(PlayerUnitBrain), typeof(AbstractSimulation))]
    private partial struct FillerRecycleJob : IJobEntity
    {
        // A thinking filler counts as "through the door" this close to the door its behaviour is aimed at (UseSpot stops at 1.35 m).
        private const float DoorReachMetres = 1.75f;

        [ReadOnly] public ComponentLookup<InteractionSpot> interactionSpotLookup;
        [ReadOnly] public ComponentLookup<StateMachine> stateMachineLookup;
        [ReadOnly] public ComponentLookup<LocalToWorld> spotLocalToWorldLookup;
        public bool hasCameraView;
        public CameraView cameraView;
        public bool hasPlayerPosition;
        public float3 playerPosition;
        public float puppetRadiusMetres;
        public float recycleDelaySeconds;
        public float deltaTime;

        private void Execute(
            Entity entity,
            ref Citizen citizen,
            in LocalTransform localTransform,
            in CrowdAgent crowdAgent,
            EnabledRefRO<CrowdAgent> crowdAgentEnabled,
            ref Despawn despawn,
            EnabledRefRW<Despawn> despawnEnabled)
        {
            if (citizen.kind != PopulationKind.Filler || citizen.districtId == 0)
                return;
            if (despawnEnabled.ValueRO)
                return;

            bool walkedIntoDoor = crowdAgentEnabled.ValueRO
                && crowdAgent.activity == CrowdActivity.StandAtSpot
                && crowdAgent.spotEntity != Entity.Null
                && interactionSpotLookup.HasComponent(crowdAgent.spotEntity)
                && interactionSpotLookup[crowdAgent.spotEntity].hidesOccupant;

            // Full and Puppet fillers reach a door through a behaviour, not through CrowdAgent: without this the street never empties at night near the player.
            if (!walkedIntoDoor && !crowdAgentEnabled.ValueRO && stateMachineLookup.HasComponent(entity))
            {
                Entity targetSpot = stateMachineLookup[entity].targetEntity;
                if (targetSpot != Entity.Null
                    && interactionSpotLookup.HasComponent(targetSpot)
                    && interactionSpotLookup[targetSpot].hidesOccupant
                    && spotLocalToWorldLookup.HasComponent(targetSpot))
                {
                    float metresFromDoor = math.distance(localTransform.Position.xz, spotLocalToWorldLookup[targetSpot].Position.xz);
                    walkedIntoDoor = metresFromDoor <= DoorReachMetres;
                }
            }

            bool unseenLongEnough = false;
            if (!walkedIntoDoor)
            {
                if (hasCameraView && hasPlayerPosition)
                {
                    float2 position = localTransform.Position.xz;
                    bool outOfView = math.distance(position, cameraView.center.xz) > cameraView.viewRadius;
                    bool farFromPlayer = math.distance(position, playerPosition.xz) > puppetRadiusMetres;
                    if (outOfView && farFromPlayer)
                    {
                        citizen.secondsOutOfSight += deltaTime;
                        unseenLongEnough = citizen.secondsOutOfSight >= recycleDelaySeconds;
                    }
                    else
                    {
                        citizen.secondsOutOfSight = 0f;
                    }
                }
                else
                {
                    citizen.secondsOutOfSight = 0f;
                }
            }

            if (!walkedIntoDoor && !unseenLongEnough)
                return;

            despawn.mode = DespawnMode.ReturnToPool;
            despawnEnabled.ValueRW = true;
            citizen.secondsOutOfSight = 0f;
        }
    }
}
