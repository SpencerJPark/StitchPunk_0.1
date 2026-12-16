using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Build mode with the Wire card chosen (CampPower_System.md CP-D5): click a building, then another, and a wire joins them. The second one starts the
// next wire, so a row of poles is one click each. Joining two joined buildings again takes the wire off. Not Burst: it posts toasts.
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateAfter(typeof(BuildPreviewSystem))]
[UpdateBefore(typeof(BuildPlacementSystem))]
public partial struct BuildWireSystem : ISystem
{
    private EntityQuery _nodeQuery;
    private EntityQuery _wireQuery;

    public void OnCreate(ref SystemState state)
    {
        _nodeQuery = SystemAPI.QueryBuilder().WithAll<PowerNode, LocalTransform>().Build();
        _wireQuery = SystemAPI.QueryBuilder().WithAll<PowerWire>().Build();
        state.RequireForUpdate<BuildingLibrary>();
        state.RequireForUpdate<PlayerWireTool>();
    }

    public void OnUpdate(ref SystemState state)
    {
        BuildingLibrary buildingLibrary = SystemAPI.GetSingleton<BuildingLibrary>();
        if (!buildingLibrary.library.IsCreated) return;

        Entity firstNode = Entity.Null;
        Entity secondNode = Entity.Null;
        foreach ((RefRW<PlayerWireTool> wireTool, RefRO<PlayerBuildMode> buildMode, EnabledRefRO<PlayerBuildMode> playerBuildModeEnabled,
                  RefRO<BuildCursorInput> cursorInput, EnabledRefRW<OnBuildPlaceInput> onBuildPlaceInputEnabled)
            in SystemAPI.Query<RefRW<PlayerWireTool>, RefRO<PlayerBuildMode>, EnabledRefRO<PlayerBuildMode>, RefRO<BuildCursorInput>, EnabledRefRW<OnBuildPlaceInput>>()
                .WithAll<Player>().WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            if (!playerBuildModeEnabled.ValueRO || !IsWire(ref buildingLibrary.library.Value, buildMode.ValueRO.selectedDefinitionIndex))
            {
                if (wireTool.ValueRO.isActive) wireTool.ValueRW = new PlayerWireTool();
                continue;
            }

            PlayerWireTool tool = wireTool.ValueRO;
            tool.isActive = true;
            if (tool.startNode != Entity.Null && !SystemAPI.HasComponent<PowerNode>(tool.startNode)) tool.startNode = Entity.Null;
            if (cursorInput.ValueRO.hasRay) FindHoveredNode(ref state, in cursorInput.ValueRO, in buildMode.ValueRO, ref tool);
            else tool.hoveredNode = Entity.Null;

            tool.problem = WireProblem.None;
            tool.wouldRemoveWire = false;
            if (tool.startNode != Entity.Null)
            {
                float3 hoveredPosition = tool.hoveredNode != Entity.Null ? SystemAPI.GetComponent<LocalTransform>(tool.hoveredNode).Position : tool.pointerPosition;
                tool.problem = PowerRules.FindWireProblem(
                    tool.startNode, SystemAPI.GetComponent<LocalTransform>(tool.startNode).Position, tool.hoveredNode, hoveredPosition);
                tool.wouldRemoveWire = tool.hoveredNode != Entity.Null && FindWire(tool.startNode, tool.hoveredNode) != Entity.Null;
            }

            if (onBuildPlaceInputEnabled.ValueRO)
            {
                onBuildPlaceInputEnabled.ValueRW = false;
                if (tool.hoveredNode == Entity.Null) CommandFeedback.Post("Click a building or a power pole");
                else if (tool.startNode == Entity.Null) tool.startNode = tool.hoveredNode;
                else if (tool.problem == WireProblem.SameBuilding) tool.startNode = Entity.Null;
                else if (tool.problem == WireProblem.TooFar) CommandFeedback.Post($"Too far: a wire reaches {ConstGameData.Power.LONGEST_WIRE_METRES:0} m. Add a power pole");
                else
                {
                    firstNode = tool.startNode;
                    secondNode = tool.hoveredNode;
                    tool.startNode = tool.hoveredNode;
                }
            }
            wireTool.ValueRW = tool;
        }

        if (firstNode != Entity.Null) JoinOrPart(ref state, firstNode, secondNode);
    }

    private void JoinOrPart(ref SystemState state, Entity firstNode, Entity secondNode)
    {
        Entity existingWire = FindWire(firstNode, secondNode);
        if (existingWire != Entity.Null)
        {
            state.EntityManager.DestroyEntity(existingWire);
            CommandFeedback.Post("Wire taken off");
            return;
        }

        Entity wire = state.EntityManager.CreateEntity();
        state.EntityManager.AddComponentData(wire, new PowerWire { firstNode = firstNode, secondNode = secondNode });
    }

    private Entity FindWire(Entity firstNode, Entity secondNode)
    {
        NativeArray<PowerWire> wires = _wireQuery.ToComponentDataArray<PowerWire>(Allocator.Temp);
        NativeArray<Entity> wireEntities = _wireQuery.ToEntityArray(Allocator.Temp);
        Entity found = Entity.Null;
        for (int wireIndex = 0; wireIndex < wires.Length && found == Entity.Null; wireIndex++)
        {
            bool joinsThem = (wires[wireIndex].firstNode == firstNode && wires[wireIndex].secondNode == secondNode)
                || (wires[wireIndex].firstNode == secondNode && wires[wireIndex].secondNode == firstNode);
            if (joinsThem) found = wireEntities[wireIndex];
        }
        wires.Dispose();
        wireEntities.Dispose();
        return found;
    }

    // The building the pointer touches, or the nearest one it is close to: a pole is thin, and the caravan has many colliders.
    private void FindHoveredNode(ref SystemState state, in BuildCursorInput cursorInput, in PlayerBuildMode buildMode, ref PlayerWireTool tool)
    {
        tool.hoveredNode = Entity.Null;
        float3 direction = math.normalizesafe(cursorInput.rayDirection);
        float metresToCampHeight = (buildMode.campCentre.y - cursorInput.rayOrigin.y) / math.min(direction.y, -1e-4f);
        tool.pointerPosition = cursorInput.rayOrigin + direction * metresToCampHeight;

        if (SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out PhysicsWorldSingleton physicsWorldSingleton))
        {
            bool hasNavGridSettings = SystemAPI.TryGetSingleton<NavGridSettings>(out NavGridSettings navGridSettings);
            uint groundLayerMask = BuildCellValidation.ResolveGroundLayerMask(hasNavGridSettings, hasNavGridSettings ? navGridSettings.groundLayerMask : 0u);
            RaycastInput pointerRay = new RaycastInput
            {
                Start = cursorInput.rayOrigin,
                End = cursorInput.rayOrigin + direction * ConstGameData.Building.CURSOR_RAY_LENGTH_METRES,
                Filter = CollisionFilter.Default,
            };
            if (physicsWorldSingleton.CollisionWorld.CastRay(pointerRay, out RaycastHit pointerHit) && IsOursHere(ref state, pointerHit.Entity, in buildMode))
            {
                tool.hoveredNode = pointerHit.Entity;
                return;
            }
            pointerRay.Filter = BuildCellValidation.GroundFilter(groundLayerMask);
            if (physicsWorldSingleton.CollisionWorld.CastRay(pointerRay, out RaycastHit groundHit)) tool.pointerPosition = groundHit.Position;
        }

        float nearestMetres = float.MaxValue;
        NativeArray<Entity> nodeEntities = _nodeQuery.ToEntityArray(Allocator.Temp);
        for (int nodeIndex = 0; nodeIndex < nodeEntities.Length; nodeIndex++)
        {
            if (!IsOursHere(ref state, nodeEntities[nodeIndex], in buildMode)) continue;
            float metres = math.distance(SystemAPI.GetComponent<LocalTransform>(nodeEntities[nodeIndex]).Position.xz, tool.pointerPosition.xz);
            if (metres >= nearestMetres || metres > SystemAPI.GetComponent<PowerNode>(nodeEntities[nodeIndex]).pickRadiusMetres) continue;
            nearestMetres = metres;
            tool.hoveredNode = nodeEntities[nodeIndex];
        }
        nodeEntities.Dispose();
    }

    private bool IsOursHere(ref SystemState state, Entity candidate, in PlayerBuildMode buildMode)
    {
        if (!SystemAPI.HasComponent<PowerNode>(candidate) || !SystemAPI.HasComponent<LocalTransform>(candidate)) return false;
        if (SystemAPI.HasComponent<Caravan>(candidate)) return candidate == buildMode.campCaravan;
        return CampStorage.IsInCamp(buildMode.campCentre, SystemAPI.GetComponent<LocalTransform>(candidate).Position);
    }

    private static bool IsWire(ref BuildingLibraryBlob library, int definitionIndex)
    {
        return library.definitions.Length > 0
            && library.definitions[BuildGridMath.WrapDefinitionIndex(definitionIndex, library.definitions.Length)].placement == BuildingPlacementRule.Wire;
    }
}
