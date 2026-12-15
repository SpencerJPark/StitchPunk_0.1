using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateAfter(typeof(WorkstationPlacementSystem))]
public partial struct BuildModeControlSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        int libraryDefinitionCount = 0;
        if (SystemAPI.TryGetSingleton<BuildingLibrary>(out BuildingLibrary buildingLibrary) && buildingLibrary.library.IsCreated)
        {
            libraryDefinitionCount = buildingLibrary.library.Value.definitions.Length;
        }

        foreach ((
            RefRO<LocalTransform> playerTransform,
            RefRO<PlayerWorkstationLink> workstationLink,
            RefRW<PlayerBuildMode> buildMode,
            EnabledRefRW<PlayerBuildMode> playerBuildModeEnabled,
            EnabledRefRW<OnBuildModeEntryRequest> onBuildModeEntryRequestEnabled,
            EnabledRefRW<OnBuildExitInput> onBuildExitInputEnabled,
            EnabledRefRW<OnBuildRotateInput> onBuildRotateInputEnabled,
            RefRO<OnBuildCycleInput> cycleInput,
            EnabledRefRW<OnBuildCycleInput> onBuildCycleInputEnabled)
            in SystemAPI.Query<
                RefRO<LocalTransform>,
                RefRO<PlayerWorkstationLink>,
                RefRW<PlayerBuildMode>,
                EnabledRefRW<PlayerBuildMode>,
                EnabledRefRW<OnBuildModeEntryRequest>,
                EnabledRefRW<OnBuildExitInput>,
                EnabledRefRW<OnBuildRotateInput>,
                RefRO<OnBuildCycleInput>,
                EnabledRefRW<OnBuildCycleInput>>()
                .WithAll<Player>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            bool entryRequested = onBuildModeEntryRequestEnabled.ValueRO;
            bool exitRequested = onBuildExitInputEnabled.ValueRO;
            bool rotateRequested = onBuildRotateInputEnabled.ValueRO;
            bool cycleRequested = onBuildCycleInputEnabled.ValueRO;
            int cycleDirection = cycleInput.ValueRO.direction;
            onBuildModeEntryRequestEnabled.ValueRW = false;
            onBuildExitInputEnabled.ValueRW = false;
            onBuildRotateInputEnabled.ValueRW = false;
            onBuildCycleInputEnabled.ValueRW = false;

            if (entryRequested && !playerBuildModeEnabled.ValueRO)
            {
                TryOpenBuildMode(ref state, playerTransform.ValueRO.Position, workstationLink.ValueRO.workstation, libraryDefinitionCount, buildMode, playerBuildModeEnabled);
            }

            if (!playerBuildModeEnabled.ValueRO)
            {
                continue;
            }

            if (!IsCaravanParked(ref state, buildMode.ValueRO.campCaravan) || exitRequested)
            {
                playerBuildModeEnabled.ValueRW = false;
                continue;
            }

            if (rotateRequested)
            {
                buildMode.ValueRW.rotationQuarterTurns = BuildGridMath.NormalizeQuarterTurns(buildMode.ValueRO.rotationQuarterTurns + 1);
            }
            if (cycleRequested)
            {
                buildMode.ValueRW.selectedDefinitionIndex = BuildGridMath.WrapDefinitionIndex(
                    buildMode.ValueRO.selectedDefinitionIndex + cycleDirection,
                    libraryDefinitionCount);
            }
        }
    }

    private bool IsCaravanParked(ref SystemState state, Entity caravan)
    {
        return caravan != Entity.Null
            && state.EntityManager.Exists(caravan)
            && SystemAPI.HasComponent<CaravanParked>(caravan)
            && SystemAPI.IsComponentEnabled<CaravanParked>(caravan);
    }

    private void TryOpenBuildMode(
        ref SystemState state,
        float3 playerPosition,
        Entity caravan,
        int libraryDefinitionCount,
        RefRW<PlayerBuildMode> buildMode,
        EnabledRefRW<PlayerBuildMode> playerBuildModeEnabled)
    {
        if (!IsCaravanParked(ref state, caravan))
        {
            CommandFeedback.Post("Park the caravan to make camp");
            return;
        }

        float3 caravanPosition = SystemAPI.GetComponent<LocalTransform>(caravan).Position;
        float distanceToCaravan = math.distance(playerPosition.xz, caravanPosition.xz);
        if (distanceToCaravan > ConstGameData.Building.CAMP_ZONE_RADIUS_METRES)
        {
            CommandFeedback.Post("Walk back into camp to build");
            return;
        }

        buildMode.ValueRW.campCaravan = caravan;
        buildMode.ValueRW.campCentre = caravanPosition;
        buildMode.ValueRW.rotationQuarterTurns = 0;
        buildMode.ValueRW.selectedDefinitionIndex = BuildGridMath.WrapDefinitionIndex(buildMode.ValueRO.selectedDefinitionIndex, libraryDefinitionCount);
        playerBuildModeEnabled.ValueRW = true;
    }
}
