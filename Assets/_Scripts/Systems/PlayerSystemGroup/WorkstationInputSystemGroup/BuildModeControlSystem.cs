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
            RefRW<PlayerBuildMode> buildMode,
            EnabledRefRW<PlayerBuildMode> playerBuildModeEnabled,
            EnabledRefRW<OnBuildModeEntryRequest> onBuildModeEntryRequestEnabled,
            EnabledRefRW<OnBuildExitInput> onBuildExitInputEnabled,
            EnabledRefRW<OnBuildRotateInput> onBuildRotateInputEnabled,
            RefRO<OnBuildCycleInput> cycleInput,
            EnabledRefRW<OnBuildCycleInput> onBuildCycleInputEnabled,
            Entity playerEntity)
            in SystemAPI.Query<
                RefRW<PlayerBuildMode>,
                EnabledRefRW<PlayerBuildMode>,
                EnabledRefRW<OnBuildModeEntryRequest>,
                EnabledRefRW<OnBuildExitInput>,
                EnabledRefRW<OnBuildRotateInput>,
                RefRO<OnBuildCycleInput>,
                EnabledRefRW<OnBuildCycleInput>>()
                .WithAll<Player, LocalTransform, PlayerWorkstationLink>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .WithEntityAccess())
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
                TryOpenBuildMode(ref state, SystemAPI.GetComponent<LocalTransform>(playerEntity).Position, SystemAPI.GetComponent<PlayerWorkstationLink>(playerEntity).workstation, libraryDefinitionCount, buildMode, playerBuildModeEnabled, playerEntity);
            }

            if (!playerBuildModeEnabled.ValueRO)
            {
                continue;
            }

            // The first press lets go of a wire that is being strung; the next one leaves.
            if (exitRequested && SystemAPI.HasComponent<PlayerWireTool>(playerEntity) && SystemAPI.GetComponent<PlayerWireTool>(playerEntity).startNode != Entity.Null)
            {
                SystemAPI.SetComponent(playerEntity, new PlayerWireTool());
                exitRequested = false;
            }

            Entity enteredFromSeat = buildMode.ValueRO.enteredFromSeat;
            bool thrownFromSeat = enteredFromSeat != Entity.Null && GetMountedWorkstation(ref state, playerEntity) == Entity.Null;
            if (!IsCaravanParked(ref state, buildMode.ValueRO.campCaravan) || exitRequested || thrownFromSeat)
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

    private Entity GetMountedWorkstation(ref SystemState state, Entity playerEntity)
    {
        if (!SystemAPI.HasComponent<WorkstationMounted>(playerEntity) || !SystemAPI.IsComponentEnabled<WorkstationMounted>(playerEntity))
        {
            return Entity.Null;
        }
        return SystemAPI.GetComponent<WorkstationMounted>(playerEntity).workstation;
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
        EnabledRefRW<PlayerBuildMode> playerBuildModeEnabled,
        Entity playerEntity)
    {
        if (!IsCaravanParked(ref state, caravan))
        {
            CommandFeedback.Post("Park the caravan to make camp");
            return;
        }

        float3 caravanPosition = SystemAPI.GetComponent<LocalTransform>(caravan).Position;
        float cellSize = ConstGameData.Building.CELL_SIZE_METRES;
        bool playerInsideCampZone = BuildGridMath.IsCellInsideZone(
            BuildGridMath.WorldToCell(playerPosition, cellSize),
            BuildGridMath.WorldToCell(caravanPosition, cellSize),
            ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS);
        if (!playerInsideCampZone)
        {
            CommandFeedback.Post("Walk back into camp to build");
            return;
        }

        buildMode.ValueRW.campCaravan = caravan;
        buildMode.ValueRW.campCentre = caravanPosition;
        buildMode.ValueRW.rotationQuarterTurns = 0;
        buildMode.ValueRW.selectedDefinitionIndex = BuildGridMath.WrapDefinitionIndex(buildMode.ValueRO.selectedDefinitionIndex, libraryDefinitionCount);
        buildMode.ValueRW.enteredFromSeat = GetMountedWorkstation(ref state, playerEntity);
        playerBuildModeEnabled.ValueRW = true;

        // The ground can change (or stream in) while build mode is closed, so every opening measures it again.
        if (SystemAPI.HasComponent<BuildPreview>(playerEntity))
        {
            SystemAPI.GetComponentRW<BuildPreview>(playerEntity).ValueRW.hasCornerHeights = false;
        }
    }
}
