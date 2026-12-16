using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Build mode: hold X over one of your buildings to take it down (OS-D38). BuildModeHudPresenter shows what comes back and the progress.
// Not Burst: refusals and results go out through the managed CommandFeedback toast queue.
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateAfter(typeof(BuildPlacementSystem))]
public partial struct BuildTakeDownSystem : ISystem
{
    private EntityQuery _placedBuildingQuery;
    private EntityQuery _campStoreQuery;

    public void OnCreate(ref SystemState state)
    {
        _placedBuildingQuery = SystemAPI.QueryBuilder().WithAll<PlacedBuilding>().Build();
        _campStoreQuery      = CampStorage.BuildStoreQuery(ref state);
        state.RequireForUpdate<BuildingLibrary>();
    }

    public void OnUpdate(ref SystemState state)
    {
        BuildingLibrary buildingLibrary = SystemAPI.GetSingleton<BuildingLibrary>();
        if (!buildingLibrary.library.IsCreated) return;

        Entity buildingToTakeDown = Entity.Null;
        Entity orderingPlayer     = Entity.Null;
        foreach ((RefRO<PlayerBuildMode> buildMode, RefRO<BuildCursorInput> cursorInput, RefRW<BuildPreview> preview, Entity playerEntity)
            in SystemAPI.Query<RefRO<PlayerBuildMode>, RefRO<BuildCursorInput>, RefRW<BuildPreview>>().WithAll<Player>().WithEntityAccess())
        {
            Entity hoveredBuilding = FindHoveredBuilding(
                ref state, in cursorInput.ValueRO, in preview.ValueRO, buildMode.ValueRO.campCentre, ref buildingLibrary.library.Value);
            // The wire tool has no footprint preview to fall back on, but it finds thin poles by distance.
            if (hoveredBuilding == Entity.Null && SystemAPI.HasComponent<PlayerWireTool>(playerEntity))
            {
                PlayerWireTool wireTool = SystemAPI.GetComponent<PlayerWireTool>(playerEntity);
                if (wireTool.isActive && SystemAPI.HasComponent<PlacedBuilding>(wireTool.hoveredNode)) hoveredBuilding = wireTool.hoveredNode;
            }
            bool sameBuilding = hoveredBuilding != Entity.Null && hoveredBuilding == preview.ValueRO.hoveredBuilding;
            float heldSeconds = NextHeldSeconds(preview.ValueRO.takeDownHeldSeconds, cursorInput.ValueRO.takeDownHeld, sameBuilding, SystemAPI.Time.DeltaTime);
            if (heldSeconds >= ConstGameData.Building.TAKE_DOWN_HOLD_SECONDS)
            {
                heldSeconds        = -1f;
                buildingToTakeDown = hoveredBuilding;
                orderingPlayer     = playerEntity;
            }
            preview.ValueRW.hoveredBuilding     = hoveredBuilding;
            preview.ValueRW.takeDownHeldSeconds = heldSeconds;
        }

        if (buildingToTakeDown != Entity.Null) TakeDown(ref state, orderingPlayer, buildingToTakeDown, ref buildingLibrary.library.Value);
    }

    // Stays below 0 after it fires until the key comes up, so one long press never takes two buildings down or repeats a refusal.
    private static float NextHeldSeconds(float heldSeconds, bool keyIsHeld, bool sameBuilding, float deltaTime)
    {
        if (!keyIsHeld) return 0f;
        if (heldSeconds < 0f) return -1f;
        return sameBuilding ? heldSeconds + deltaTime : 0f;
    }

    private void TakeDown(ref SystemState state, Entity playerEntity, Entity building, ref BuildingLibraryBlob library)
    {
        EntityManager entityManager = state.EntityManager;
        state.CompleteDependency();

        Entity caravanLedger = ResourceLedger.HolderOf(entityManager, playerEntity);
        ref BuildingDefinitionBlob definition = ref library.definitions[entityManager.GetComponentData<PlacedBuilding>(building).definitionIndex];
        string displayName = definition.displayName.ToString();

        NativeArray<Entity> campStores = _campStoreQuery.ToEntityArray(Allocator.Temp);
        NativeList<BuildingTakeDown.Return> returns = new NativeList<BuildingTakeDown.Return>(8, Allocator.Temp);
        BuildingTakeDown.CollectReturns(entityManager, building, ref definition, returns);
        if (BuildingTakeDown.AllFits(entityManager, caravanLedger, campStores, building, returns))
        {
            BuildingTakeDown.PayOut(entityManager, caravanLedger, campStores, building, returns);
            entityManager.DestroyEntity(building);
            CommandFeedback.Post($"{displayName} taken down");
        }
        else
        {
            CommandFeedback.Post($"No room for what comes out of the {displayName}");
        }
        returns.Dispose();
        campStores.Dispose();
    }

    // The building the pointer touches, or the one standing on the cell under it when something else is in the way.
    private Entity FindHoveredBuilding(
        ref SystemState state, in BuildCursorInput cursorInput, in BuildPreview preview, float3 campCentre, ref BuildingLibraryBlob library)
    {
        if (!cursorInput.hasRay) return Entity.Null;

        if (SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out PhysicsWorldSingleton physicsWorldSingleton))
        {
            RaycastInput pointerRay = new RaycastInput
            {
                Start  = cursorInput.rayOrigin,
                End    = cursorInput.rayOrigin + math.normalizesafe(cursorInput.rayDirection) * ConstGameData.Building.CURSOR_RAY_LENGTH_METRES,
                Filter = CollisionFilter.Default
            };
            if (physicsWorldSingleton.CollisionWorld.CastRay(pointerRay, out Unity.Physics.RaycastHit pointerHit) && IsOursHere(ref state, pointerHit.Entity, campCentre, ref library))
                return pointerHit.Entity;
        }

        if (!preview.hasPreview) return Entity.Null;
        Entity found = Entity.Null;
        float metresAlongRay = (preview.ghostPosition.y - cursorInput.rayOrigin.y) / math.min(cursorInput.rayDirection.y, -1e-4f);
        int2 pointerCell = BuildGridMath.WorldToCell(cursorInput.rayOrigin + cursorInput.rayDirection * metresAlongRay, ConstGameData.Building.CELL_SIZE_METRES);
        NativeArray<Entity> placedEntities = _placedBuildingQuery.ToEntityArray(Allocator.Temp);
        NativeList<int2> footprintCells = new NativeList<int2>(16, Allocator.Temp);
        for (int placedIndex = 0; placedIndex < placedEntities.Length && found == Entity.Null; placedIndex++)
        {
            if (!IsOursHere(ref state, placedEntities[placedIndex], campCentre, ref library)) continue;
            PlacedBuilding placed = SystemAPI.GetComponent<PlacedBuilding>(placedEntities[placedIndex]);
            BuildGridMath.FootprintCells(placed.originCell, library.definitions[placed.definitionIndex].footprintCells, placed.rotationQuarterTurns, footprintCells);
            if (footprintCells.Contains(pointerCell)) found = placedEntities[placedIndex];
        }
        footprintCells.Dispose();
        placedEntities.Dispose();
        return found;
    }

    private bool IsOursHere(ref SystemState state, Entity candidate, float3 campCentre, ref BuildingLibraryBlob library)
    {
        if (!SystemAPI.HasComponent<PlacedBuilding>(candidate) || !SystemAPI.HasComponent<LocalTransform>(candidate)) return false;
        int definitionIndex = SystemAPI.GetComponent<PlacedBuilding>(candidate).definitionIndex;
        return definitionIndex >= 0 && definitionIndex < library.definitions.Length
            && CampStorage.IsInCamp(campCentre, SystemAPI.GetComponent<LocalTransform>(candidate).Position);
    }
}
