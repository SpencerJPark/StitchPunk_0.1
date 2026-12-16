using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Not Burst: shortfall and refusal messages go out through the managed CommandFeedback toast queue.
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateAfter(typeof(BuildPreviewSystem))]
public partial struct BuildPlacementSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        EntityCommandBuffer commandBuffer = new EntityCommandBuffer(Allocator.Temp);

        bool hasLibrary = SystemAPI.TryGetSingleton<BuildingLibrary>(out BuildingLibrary buildingLibrary);
        Entity libraryEntity = hasLibrary ? SystemAPI.GetSingletonEntity<BuildingLibrary>() : Entity.Null;

        foreach ((EnabledRefRW<OnBuildPlaceInput> onBuildPlaceInputEnabled, EnabledRefRW<PlayerBuildMode> playerBuildModeEnabled, RefRO<BuildPreview> preview, Entity playerEntity)
            in SystemAPI.Query<EnabledRefRW<OnBuildPlaceInput>, EnabledRefRW<PlayerBuildMode>, RefRO<BuildPreview>>()
                .WithAll<Player>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .WithEntityAccess())
        {
            if (!onBuildPlaceInputEnabled.ValueRO) continue;
            bool keepPlacing = SystemAPI.GetComponent<OnBuildPlaceInput>(playerEntity).keepPlacing;
            onBuildPlaceInputEnabled.ValueRW = false;

            if (!playerBuildModeEnabled.ValueRO || !preview.ValueRO.hasPreview || !hasLibrary) continue;

            DynamicBuffer<BuildingPrefabEntry> prefabEntries = SystemAPI.GetBuffer<BuildingPrefabEntry>(libraryEntity);
            bool placed = TryPlace(ref state, playerEntity, preview.ValueRO, ref buildingLibrary.library.Value, prefabEntries, commandBuffer);
            if (placed && !keepPlacing)
            {
                playerBuildModeEnabled.ValueRW = false;
            }
        }

        commandBuffer.Playback(state.EntityManager);
        commandBuffer.Dispose();
    }

    private bool TryPlace(
        ref SystemState state,
        Entity playerEntity,
        in BuildPreview preview,
        ref BuildingLibraryBlob library,
        DynamicBuffer<BuildingPrefabEntry> prefabEntries,
        EntityCommandBuffer commandBuffer)
    {
        int definitionIndex = preview.definitionIndex;
        if (definitionIndex < 0 || definitionIndex >= library.definitions.Length || definitionIndex >= prefabEntries.Length) return false;

        ref BuildingDefinitionBlob definition = ref library.definitions[definitionIndex];
        string displayName = definition.displayName.ToString();

        if (!IsFootprintFree(ref state, playerEntity, preview, ref library, ref definition))
        {
            CommandFeedback.Post(definition.placement == BuildingPlacementRule.BesideRiver ? $"{displayName}: must stand at a river's edge" : "Can't build there");
            return false;
        }

        Entity prefab = prefabEntries[definitionIndex].prefab;
        if (prefab == Entity.Null)
        {
            CommandFeedback.Post($"No prefab for {displayName}");
            return false;
        }

        Entity holder = ResourceLedger.HolderOf(state.EntityManager, playerEntity);
        if (holder == Entity.Null || !TryChargeCost(ref state, holder, ref definition)) return false;

        Entity building = commandBuffer.Instantiate(prefab);
        commandBuffer.SetComponent(building, new LocalTransform
        {
            Position = preview.ghostPosition,
            Rotation = preview.ghostRotation,
            Scale = 1f
        });
        commandBuffer.AddComponent(building, new PlacedBuilding
        {
            definitionIndex = definitionIndex,
            originCell = preview.originCell,
            rotationQuarterTurns = preview.rotationQuarterTurns
        });
        commandBuffer.AddComponent(building, new BuildingNeglect
        {
            lastCheckedWorldSeconds = SystemAPI.TryGetSingleton<WorldClock>(out WorldClock worldClock) ? worldClock.totalWorldSeconds : 0.0
        });
        SoundUtil.Play(ref commandBuffer, SoundType.BuildingPlaced, preview.ghostPosition);
        ClearRuinsUnder(ref state, preview.ghostPosition, math.cmax(definition.footprintCells), commandBuffer);
        return true;
    }

    private void ClearRuinsUnder(ref SystemState state, float3 buildingCentre, int longestSideCells, EntityCommandBuffer commandBuffer)
    {
        float clearRadius = longestSideCells * ConstGameData.Building.CELL_SIZE_METRES;
        foreach ((RefRO<LocalTransform> ruinTransform, Entity ruinEntity)
            in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<BuildingRuin>().WithEntityAccess())
        {
            if (math.distancesq(ruinTransform.ValueRO.Position.xz, buildingCentre.xz) <= clearRadius * clearRadius)
                commandBuffer.DestroyEntity(ruinEntity);
        }
    }

    private bool IsFootprintFree(
        ref SystemState state,
        Entity playerEntity,
        in BuildPreview preview,
        ref BuildingLibraryBlob library,
        ref BuildingDefinitionBlob definition)
    {
        float3 zoneCentre = state.EntityManager.GetComponentData<PlayerBuildMode>(playerEntity).campCentre;

        EntityQuery placedQuery = SystemAPI.QueryBuilder().WithAll<PlacedBuilding>().Build();
        NativeArray<PlacedBuilding> placed = placedQuery.ToComponentDataArray<PlacedBuilding>(Allocator.Temp);
        NativeHashSet<int2> occupied = new NativeHashSet<int2>(math.max(16, placed.Length * 4), Allocator.Temp);
        BuildCellValidation.CollectOccupiedCells(placed, ref library, occupied);

        bool hasPhysicsWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out PhysicsWorldSingleton physicsWorldSingleton);
        CollisionWorld collisionWorld = hasPhysicsWorld ? physicsWorldSingleton.CollisionWorld : default;
        bool hasNavGridSettings = SystemAPI.TryGetSingleton<NavGridSettings>(out NavGridSettings navGridSettings);
        uint groundLayerMask = BuildCellValidation.ResolveGroundLayerMask(hasNavGridSettings, hasNavGridSettings ? navGridSettings.groundLayerMask : 0u);
        CollisionFilter groundFilter = BuildCellValidation.GroundFilter(groundLayerMask);
        CollisionFilter obstructionFilter = BuildCellValidation.ObstructionFilter(groundLayerMask);

        NativeList<int2> footprint = new NativeList<int2>(16, Allocator.Temp);
        BuildGridMath.FootprintCells(preview.originCell, definition.footprintCells, preview.rotationQuarterTurns, footprint);

        NativeList<RiverSegment> riverSegments = new NativeList<RiverSegment>(64, Allocator.Temp);
        foreach (DynamicBuffer<RiverSegment> river in SystemAPI.Query<DynamicBuffer<RiverSegment>>()) riverSegments.AddRange(river.AsNativeArray());
        int2 rotatedSize = BuildGridMath.RotatedFootprintSize(definition.footprintCells, preview.rotationQuarterTurns);

        bool allFree = true;
        for (int cellIndex = 0; cellIndex < footprint.Length; cellIndex++)
        {
            BuildCellState cellState = BuildCellValidation.EvaluateCell(
                footprint[cellIndex], zoneCentre, occupied, hasPhysicsWorld, collisionWorld,
                groundFilter, obstructionFilter, out float groundHeight);
            if (cellState != BuildCellState.Free
                || !RiverRules.CellFits(riverSegments.AsArray(), footprint[cellIndex], preview.originCell, rotatedSize, definition.placement))
            {
                allFree = false;
                break;
            }
        }

        riverSegments.Dispose();
        footprint.Dispose();
        occupied.Dispose();
        placed.Dispose();
        return allFree;
    }

    // Charges nothing unless every cost line is affordable.
    private bool TryChargeCost(ref SystemState state, Entity holder, ref BuildingDefinitionBlob definition)
    {
        DynamicBuffer<ResourceStack> stacks = state.EntityManager.GetBuffer<ResourceStack>(holder, true);
        for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
        {
            BuildingCostBlob costLine = definition.cost[costIndex];
            int available = ResourceLedger.Get(stacks, costLine.resourceType);
            if (costLine.amount > 0 && available < costLine.amount)
            {
                CommandFeedback.Post($"Need {costLine.amount - available} more {costLine.resourceType}");
                return false;
            }
        }

        DynamicBuffer<ResourceChangeRequest> requests = state.EntityManager.GetBuffer<ResourceChangeRequest>(holder);
        for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
        {
            BuildingCostBlob costLine = definition.cost[costIndex];
            if (costLine.amount > 0) ResourceLedger.QueueAdd(ref requests, costLine.resourceType, -costLine.amount);
        }
        return true;
    }
}
