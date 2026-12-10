using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsMovementToolkit
{
/// <summary>
/// Manages horde lifecycle: creation, membership, pathfinding coordination, and dissolution.
/// Hordes are generic groups that any entity can join for shared pathfinding and AI.
/// Runs here instead of the game's GameManagerSystemGroup (movement toolkit extraction —
/// a package system cannot update in a group the game declares).
/// </summary>
[UpdateInGroup(typeof(MovementCoordinatorSystemGroup))]
public partial struct HordeSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        // Create horde registry singleton
        Entity registryEntity = state.EntityManager.CreateEntity();
        state.EntityManager.AddComponent<HordeRegistry>(registryEntity);
        state.EntityManager.SetComponentData(registryEntity, new HordeRegistry { nextHordeId = 1 });
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // Every loop below is driven by Horde entities; IsEmptyIgnoreFilter reads chunk structure only, so it never waits on jobs.
        EntityQuery hordeQuery = SystemAPI.QueryBuilder().WithAll<Horde>().Build();
        if (hordeQuery.IsEmptyIgnoreFilter)
            return;

        // The member loops below touch every unit's path components and so wait for the whole crowd's movement
        // jobs; with no active horde they change nothing (this system only ever deactivates a horde).
        bool anyHordeIsActive = false;
        foreach (RefRO<Horde> horde in SystemAPI.Query<RefRO<Horde>>())
        {
            if (!horde.ValueRO.isActive) continue;
            anyHordeIsActive = true;
            break;
        }
        if (!anyHordeIsActive)
            return;

        RefRW<HordeRegistry> registry = SystemAPI.GetSingletonRW<HordeRegistry>();

        // Update member counts and handle disbanded hordes
        UpdateHordeMemberCounts(ref state);
        
        // Process horde path updates
        UpdateHordePaths(ref state);
        
        // Sync horde members with their horde's flow field
        SyncMembersToHorde(ref state);
    }
    
    private void UpdateHordeMemberCounts(ref SystemState state)
    {
        // Reset all horde member counts
        foreach (RefRW<Horde> horde in SystemAPI.Query<RefRW<Horde>>())
        {
            horde.ValueRW.memberCount = 0;
        }
        
        // Count members per horde
        ComponentLookup<Horde> hordeLookup = SystemAPI.GetComponentLookup<Horde>(false);

        foreach ((RefRO<HordeMembership> membership, Entity entity) in
            SystemAPI.Query<RefRO<HordeMembership>>()
            .WithAll<HordeMembership>()
            .WithEntityAccess())
        {
            if (membership.ValueRO.hordeEntity != Entity.Null && 
                hordeLookup.HasComponent(membership.ValueRO.hordeEntity))
            {
                RefRW<Horde> horde = hordeLookup.GetRefRW(membership.ValueRO.hordeEntity);
                horde.ValueRW.memberCount++;
            }
        }

        // Deactivate empty hordes
        foreach ((RefRW<Horde> horde, Entity entity) in SystemAPI.Query<RefRW<Horde>>().WithEntityAccess())
        {
            if (horde.ValueRO.memberCount == 0 && horde.ValueRO.isActive)
            {
                horde.ValueRW.isActive = false;
                horde.ValueRW.flowFieldIndex = -1;
            }
        }
    }
    
    private void UpdateHordePaths(ref SystemState state)
    {
        if (!SystemAPI.HasSingleton<NavGridConfig>())
            return;
        
        if (!SystemAPI.HasSingleton<FlowFieldSystem.FlowFieldData>())
            return;
            
        NavGridConfig gridConfig = SystemAPI.GetSingleton<NavGridConfig>();
        FlowFieldSystem.FlowFieldData flowFieldData = SystemAPI.GetSingleton<FlowFieldSystem.FlowFieldData>();

        foreach ((RefRW<Horde> horde, Entity entity) in SystemAPI.Query<RefRW<Horde>>().WithEntityAccess())
        {
            if (!horde.ValueRO.isActive || !horde.ValueRO.needsPathUpdate)
                continue;
            
            // Check if we already have a valid flow field for this target
            int2 targetGridPos = NavGridSystem.GetGridPosition(horde.ValueRO.targetPosition, gridConfig);
            int targetLayer = NavGridSystem.GetLayer(horde.ValueRO.targetPosition, gridConfig);
            int existingIndex = FindExistingFlowField(targetGridPos, targetLayer, flowFieldData);
            
            if (existingIndex >= 0)
            {
                horde.ValueRW.flowFieldIndex = existingIndex;
                horde.ValueRW.needsPathUpdate = false;
            }
            else
            {
                // Request a new flow field by enabling PathRequest on one member
                // The FlowFieldSystem will handle creating the flow field
                RequestFlowFieldForHorde(ref state, entity, horde.ValueRO.targetPosition);
                horde.ValueRW.needsPathUpdate = false;
            }
        }
    }
    
    private void RequestFlowFieldForHorde(ref SystemState state, Entity hordeEntity, float3 targetPosition)
    {
        // Find any member of this horde to request the path
        foreach ((RefRO<HordeMembership> membership, RefRW<PathfindingAgent> agent, RefRW<PathRequest> pathRequest, Entity memberEntity) in
            SystemAPI.Query<RefRO<HordeMembership>, RefRW<PathfindingAgent>, RefRW<PathRequest>>()
            .WithAll<HordeMembership>()
            .WithEntityAccess())
        {
            if (membership.ValueRO.hordeEntity == hordeEntity)
            {
                // Use this member to request the flow field
                pathRequest.ValueRW.targetPosition = targetPosition;
                pathRequest.ValueRW.requestedMode = PathfindingMode.FlowField;
                agent.ValueRW.currentMode = PathfindingMode.FlowField;
                SystemAPI.SetComponentEnabled<PathRequest>(memberEntity, true);
                break;
            }
        }
    }
    
    private void SyncMembersToHorde(ref SystemState state)
    {
        ComponentLookup<Horde> hordeLookup = SystemAPI.GetComponentLookup<Horde>(true);

        foreach ((RefRO<HordeMembership> membership, RefRW<FlowFieldFollower> follower, RefRW<PathfindingAgent> agent, Entity entity) in
            SystemAPI.Query<RefRO<HordeMembership>, RefRW<FlowFieldFollower>, RefRW<PathfindingAgent>>()
            .WithAll<HordeMembership>()
            .WithEntityAccess())
        {
            if (membership.ValueRO.hordeEntity == Entity.Null)
                continue;
                
            if (!hordeLookup.HasComponent(membership.ValueRO.hordeEntity))
                continue;
                
            Horde horde = hordeLookup[membership.ValueRO.hordeEntity];
            
            if (!horde.isActive)
                continue;
            
            // Sync member to horde's flow field
            if (horde.flowFieldIndex >= 0)
            {
                follower.ValueRW.flowFieldIndex = horde.flowFieldIndex;
                follower.ValueRW.targetPosition = horde.targetPosition;
                agent.ValueRW.currentMode = PathfindingMode.FlowField;
                SystemAPI.SetComponentEnabled<FlowFieldFollower>(entity, true);
                SystemAPI.SetComponentEnabled<DStarLiteFollower>(entity, false);
                if (SystemAPI.HasComponent<AStarFollower>(entity))
                    SystemAPI.SetComponentEnabled<AStarFollower>(entity, false);
            }
        }
    }
    
    private int FindExistingFlowField(int2 targetGridPosition, int layer, FlowFieldSystem.FlowFieldData flowFieldData)
    {
        for (int i = 0; i < flowFieldData.targets.Length; i++)
        {
            FlowFieldSystem.FlowFieldTarget target = flowFieldData.targets[i];
            if (target.isValid && target.gridPosition.Equals(targetGridPosition) && target.layer == layer)
            {
                return i;
            }
        }
        return -1;
    }
}
}