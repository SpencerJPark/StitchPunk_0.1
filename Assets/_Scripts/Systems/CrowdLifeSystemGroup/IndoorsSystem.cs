using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

// A resident at its own door during its Sleep block goes indoors: not drawn and not thinking until its next schedule entry.
[BurstCompile]
[UpdateInGroup(typeof(CrowdLifeSystemGroup))]
[UpdateAfter(typeof(CrowdActivitySystem))]
public partial struct IndoorsSystem : ISystem
{

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WorldClock>();
        state.RequireForUpdate<CitizenRoleLibrary>();
        state.RequireForUpdate<InteractionSpotRegistry>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        WorldClock worldClock = SystemAPI.GetSingleton<WorldClock>();
        CitizenRoleLibrary citizenRoleLibrary = SystemAPI.GetSingleton<CitizenRoleLibrary>();
        InteractionSpotRegistry interactionSpotRegistry = SystemAPI.GetSingleton<InteractionSpotRegistry>();

        IndoorsJob indoorsJob = new IndoorsJob
        {
            library = citizenRoleLibrary.library,
            timeOfDay01 = worldClock.timeOfDay01,
            secondsPerDay = worldClock.secondsPerDay,
            nowWorldSeconds = worldClock.totalWorldSeconds,
            spotEntityById = interactionSpotRegistry.spotEntityById,
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            playerUnitBrainLookup = SystemAPI.GetComponentLookup<PlayerUnitBrain>(true),
            cutsceneActorLookup = SystemAPI.GetComponentLookup<CutsceneActor>(true),
            doorTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            materialMeshInfoLookup = SystemAPI.GetComponentLookup<MaterialMeshInfo>(false),
        };
        state.Dependency = indoorsJob.Schedule(state.Dependency);
    }

    [BurstCompile]
    [WithPresent(typeof(Indoors), typeof(UtilityBrain), typeof(CrowdAgent), typeof(TierPromotionRequest))]
    private partial struct IndoorsJob : IJobEntity
    {
        public BlobAssetReference<CitizenRoleLibraryBlob> library;
        public float timeOfDay01;
        public float secondsPerDay;
        public double nowWorldSeconds;
        [ReadOnly] public NativeHashMap<int, Entity> spotEntityById;
        [ReadOnly] public ComponentLookup<Dead> deadLookup;
        [ReadOnly] public ComponentLookup<PlayerUnitBrain> playerUnitBrainLookup;
        [ReadOnly] public ComponentLookup<CutsceneActor> cutsceneActorLookup;
        // Reads the door's position while the job also takes the unit's own LocalTransform; single-threaded and read-only.
        [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentLookup<LocalTransform> doorTransformLookup;
        public ComponentLookup<MaterialMeshInfo> materialMeshInfoLookup;

        public void Execute(
            Entity entity,
            in Citizen citizen,
            in Resident resident,
            in LocalTransform localTransform,
            ref UnitSimulationTier unitSimulationTier,
            in DynamicBuffer<LinkedEntityGroup> linkedEntities,
            ref Indoors indoors,
            EnabledRefRW<Indoors> indoorsEnabled,
            EnabledRefRW<UtilityBrain> utilityBrainEnabled,
            ref CrowdAgent crowdAgent,
            EnabledRefRW<CrowdAgent> crowdAgentEnabled,
            EnabledRefRO<TierPromotionRequest> tierPromotionRequestEnabled)
        {
            bool isDead = deadLookup.HasComponent(entity) && deadLookup.IsComponentEnabled(entity);
            bool isMinion = playerUnitBrainLookup.HasComponent(entity) && playerUnitBrainLookup.IsComponentEnabled(entity);
            bool isCutsceneActor = cutsceneActorLookup.HasComponent(entity) && cutsceneActorLookup.IsComponentEnabled(entity);
            bool ownsItsOwnState = isDead || isMinion || isCutsceneActor;

            if (indoorsEnabled.ValueRO)
            {
                bool timeIsUp = nowWorldSeconds >= indoors.untilWorldSeconds;
                if (timeIsUp || tierPromotionRequestEnabled.ValueRO || ownsItsOwnState)
                {
                    StepOut(ref indoorsEnabled, ref utilityBrainEnabled, ref crowdAgent, ref crowdAgentEnabled, ref unitSimulationTier, linkedEntities, ref materialMeshInfoLookup, ownsItsOwnState);
                }
                return;
            }

            if (citizen.kind != PopulationKind.Hero || ownsItsOwnState || tierPromotionRequestEnabled.ValueRO)
                return;
            if (resident.homeSpotId == 0 || !spotEntityById.TryGetValue(resident.homeSpotId, out Entity doorEntity))
                return;
            if (!doorTransformLookup.HasComponent(doorEntity))
                return;

            float3 toDoor = doorTransformLookup[doorEntity].Position - localTransform.Position;
            toDoor.y = 0f;
            if (math.lengthsq(toDoor) > ConstGameData.CrowdLife.INDOORS_DOOR_REACH_METRES * ConstGameData.CrowdLife.INDOORS_DOOR_REACH_METRES)
                return;

            ref CitizenRoleLibraryBlob libraryBlob = ref library.Value;
            if (ScheduleQuery.CurrentBlock(ref libraryBlob, citizen.roleIndex, timeOfDay01) != ScheduleBlock.Sleep)
                return;

            float fractionOfDayUntilNextEntry = ScheduleQuery.FractionOfDayUntilNextEntry(ref libraryBlob, citizen.roleIndex, timeOfDay01);
            GoIndoors(ref indoors, ref indoorsEnabled, ref utilityBrainEnabled, ref crowdAgentEnabled, linkedEntities, ref materialMeshInfoLookup,
                nowWorldSeconds + fractionOfDayUntilNextEntry * secondsPerDay);
        }

        private static void GoIndoors(
            ref Indoors indoors,
            ref EnabledRefRW<Indoors> indoorsEnabled,
            ref EnabledRefRW<UtilityBrain> utilityBrainEnabled,
            ref EnabledRefRW<CrowdAgent> crowdAgentEnabled,
            in DynamicBuffer<LinkedEntityGroup> linkedEntities,
            ref ComponentLookup<MaterialMeshInfo> materialMeshInfoLookup,
            double untilWorldSeconds)
        {
            indoors.untilWorldSeconds = untilWorldSeconds;
            indoorsEnabled.ValueRW = true;
            utilityBrainEnabled.ValueRW = false;
            crowdAgentEnabled.ValueRW = false;
            SetRendering(linkedEntities, ref materialMeshInfoLookup, false);
        }

        private static void StepOut(
            ref EnabledRefRW<Indoors> indoorsEnabled,
            ref EnabledRefRW<UtilityBrain> utilityBrainEnabled,
            ref CrowdAgent crowdAgent,
            ref EnabledRefRW<CrowdAgent> crowdAgentEnabled,
            ref UnitSimulationTier unitSimulationTier,
            in DynamicBuffer<LinkedEntityGroup> linkedEntities,
            ref ComponentLookup<MaterialMeshInfo> materialMeshInfoLookup,
            bool ownsItsOwnState)
        {
            indoorsEnabled.ValueRW = false;
            SetRendering(linkedEntities, ref materialMeshInfoLookup, true);
            if (ownsItsOwnState)
                return;

            unitSimulationTier.current = SimulationTier.Crowd;
            unitSimulationTier.wanted = SimulationTier.Crowd;
            unitSimulationTier.secondsWantedTierHasHeld = 0f;
            crowdAgent = default;
            crowdAgentEnabled.ValueRW = true;
            utilityBrainEnabled.ValueRW = false;
        }

        private static void SetRendering(
            in DynamicBuffer<LinkedEntityGroup> linkedEntities,
            ref ComponentLookup<MaterialMeshInfo> materialMeshInfoLookup,
            bool isDrawn)
        {
            for (int linkedIndex = 0; linkedIndex < linkedEntities.Length; linkedIndex++)
            {
                Entity linkedEntity = linkedEntities[linkedIndex].Value;
                if (materialMeshInfoLookup.HasComponent(linkedEntity))
                    materialMeshInfoLookup.SetComponentEnabled(linkedEntity, isDrawn);
            }
        }
    }
}
