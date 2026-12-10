using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsMovementToolkit
{
/// <summary>
/// Handles entity transitions between grid layers via stairs/ramps/elevators.
/// When an entity enters a stair cell, smoothly transitions them to the connected layer.
/// </summary>
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
[UpdateBefore(typeof(UnitMoverSystem))]
public partial struct StairTransitionSystem : ISystem
{
    private EntityQuery stairConnectionQuery;
    
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<NavGridConfig>();
        stairConnectionQuery = state.GetEntityQuery(ComponentType.ReadOnly<NavGridStairConnection>());
    }
    
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NavGridConfig gridConfig = SystemAPI.GetSingleton<NavGridConfig>();
        
        // Get stair connections
        if (stairConnectionQuery.IsEmpty) return;
        
        Entity stairEntity = stairConnectionQuery.GetSingletonEntity();
        DynamicBuffer<NavGridStairConnection> stairConnections = state.EntityManager.GetBuffer<NavGridStairConnection>(stairEntity, true); // read-only: write access waits for AStarPathJob, which reads this buffer
        
        if (stairConnections.Length == 0) return;
        
        // Copy to native array for job
        NativeArray<NavGridStairConnection> stairs = new NativeArray<NavGridStairConnection>(stairConnections.Length, Allocator.TempJob);
        for (int i = 0; i < stairConnections.Length; i++)
        {
            stairs[i] = stairConnections[i];
        }
        
        // Process flow field followers
        StairTransitionFlowFieldJob flowFieldJob = new StairTransitionFlowFieldJob
        {
            cellSize = gridConfig.cellSize,
            layerHeight = gridConfig.layerHeight,
            gridOrigin = gridConfig.gridOrigin,
            stairs = stairs,
            transitionDistance = gridConfig.cellSize * 0.5f
        };
        state.Dependency = flowFieldJob.ScheduleParallel(state.Dependency);
        
        // Process D* Lite followers
        StairTransitionDStarJob dstarJob = new StairTransitionDStarJob
        {
            cellSize = gridConfig.cellSize,
            layerHeight = gridConfig.layerHeight,
            gridOrigin = gridConfig.gridOrigin,
            stairs = stairs,
            transitionDistance = gridConfig.cellSize * 0.5f
        };
        state.Dependency = dstarJob.ScheduleParallel(state.Dependency);

        state.Dependency = new StairTransitionAStarJob
        {
            stairs = stairs,
            cellSize = gridConfig.cellSize,
            gridOrigin = gridConfig.gridOrigin,
            transitionDistance = gridConfig.cellSize * 0.5f
        }.ScheduleParallel(state.Dependency);

        // Dispose stairs array after jobs complete
        state.Dependency = stairs.Dispose(state.Dependency);
    }
}

/// <summary>
/// Handles stair transitions for flow field followers.
/// </summary>
[BurstCompile]
[WithAll(typeof(FlowFieldFollower))]
public partial struct StairTransitionFlowFieldJob : IJobEntity
{
    [ReadOnly] public float cellSize;
    [ReadOnly] public float layerHeight;
    [ReadOnly] public float3 gridOrigin;
    [ReadOnly] public NativeArray<NavGridStairConnection> stairs;
    [ReadOnly] public float transitionDistance;
    
    public void Execute(
        ref LocalTransform localTransform,
        ref FlowFieldFollower follower,
        ref Movement movement)
    {
        float3 position = localTransform.Position;
        int2 gridPos = NavGridSystem.GetGridPosition(position, cellSize, gridOrigin);
        int currentLayer = follower.currentLayer;
        
        // Check if on a stair cell
        for (int i = 0; i < stairs.Length; i++)
        {
            NavGridStairConnection stair = stairs[i];

            // Check if we're at this stair's entry point
            bool atEntry = gridPos.Equals(stair.gridPosition) && currentLayer == stair.fromLayer;
            bool atExit = stair.bidirectional && gridPos.Equals(stair.gridPosition) && currentLayer == stair.toLayer;
            
            if (!atEntry && !atExit) continue;
            
            // Check distance to stair center
            float3 stairCenter = atEntry ? stair.entryWorldPosition : stair.exitWorldPosition;
            float distToStair = math.distance(new float2(position.x, position.z), 
                                               new float2(stairCenter.x, stairCenter.z));
            
            if (distToStair > transitionDistance) continue;
            
            // Transition to new layer
            if (atEntry)
            {
                follower.currentLayer = stair.toLayer;
                localTransform.Position = stair.exitWorldPosition;
                movement.targetPosition = stair.exitWorldPosition;
            }
            else // atExit (bidirectional going back)
            {
                follower.currentLayer = stair.fromLayer;
                localTransform.Position = stair.entryWorldPosition;
                movement.targetPosition = stair.entryWorldPosition;
            }
            
            break;
        }
    }
}

/// <summary>
/// Handles stair transitions for D* Lite followers.
/// </summary>
[BurstCompile]
[WithAll(typeof(DStarLiteFollower))]
public partial struct StairTransitionDStarJob : IJobEntity
{
    [ReadOnly] public float cellSize;
    [ReadOnly] public float layerHeight;
    [ReadOnly] public float3 gridOrigin;
    [ReadOnly] public NativeArray<NavGridStairConnection> stairs;
    [ReadOnly] public float transitionDistance;
    
    public void Execute(
        ref LocalTransform localTransform,
        ref DStarLiteFollower follower,
        ref Movement movement)
    {
        float3 position = localTransform.Position;
        int2 gridPos = NavGridSystem.GetGridPosition(position, cellSize, gridOrigin);
        int currentLayer = follower.currentLayer;
        
        // Check if on a stair cell
        for (int i = 0; i < stairs.Length; i++)
        {
            NavGridStairConnection stair = stairs[i];

            bool atEntry = gridPos.Equals(stair.gridPosition) && currentLayer == stair.fromLayer;
            bool atExit = stair.bidirectional && gridPos.Equals(stair.gridPosition) && currentLayer == stair.toLayer;
            
            if (!atEntry && !atExit) continue;
            
            float3 stairCenter = atEntry ? stair.entryWorldPosition : stair.exitWorldPosition;
            float distToStair = math.distance(new float2(position.x, position.z), 
                                               new float2(stairCenter.x, stairCenter.z));
            
            if (distToStair > transitionDistance) continue;
            
            if (atEntry)
            {
                follower.currentLayer = stair.toLayer;
                localTransform.Position = stair.exitWorldPosition;
                movement.targetPosition = stair.exitWorldPosition;
            }
            else
            {
                follower.currentLayer = stair.fromLayer;
                localTransform.Position = stair.entryWorldPosition;
                movement.targetPosition = stair.entryWorldPosition;
            }
            
            break;
        }
    }
}

// Only takes a stair the agent's own path crosses: an A* path puts the stair's two ends on consecutive
// waypoints, so a follower merely walking past a stair cell stays on its floor.
[BurstCompile]
[WithAll(typeof(AStarFollower))]
public partial struct StairTransitionAStarJob : IJobEntity
{
    [ReadOnly] public NativeArray<NavGridStairConnection> stairs;
    [ReadOnly] public float cellSize;
    [ReadOnly] public float3 gridOrigin;
    [ReadOnly] public float transitionDistance;

    public void Execute(
        ref LocalTransform localTransform,
        ref AStarFollower follower,
        ref Movement movement,
        in DynamicBuffer<AStarPathWaypoint> waypoints)
    {
        int waypointIndex = follower.currentWaypointIndex;
        if (waypointIndex + 1 >= waypoints.Length)
            return;
        int nextLayer = waypoints[waypointIndex + 1].layer;
        if (nextLayer == follower.currentLayer)
            return;

        float3 position = localTransform.Position;
        int2 gridPosition = NavGridSystem.GetGridPosition(position, cellSize, gridOrigin);
        for (int stairIndex = 0; stairIndex < stairs.Length; stairIndex++)
        {
            NavGridStairConnection stair = stairs[stairIndex];
            if (!gridPosition.Equals(stair.gridPosition))
                continue;
            bool goingUp = follower.currentLayer == stair.fromLayer && nextLayer == stair.toLayer;
            bool goingDown = stair.bidirectional && follower.currentLayer == stair.toLayer && nextLayer == stair.fromLayer;
            if (!goingUp && !goingDown)
                continue;

            float3 stairStart = goingUp ? stair.entryWorldPosition : stair.exitWorldPosition;
            if (math.distance(position.xz, stairStart.xz) > transitionDistance)
                continue;

            float3 stairEnd = goingUp ? stair.exitWorldPosition : stair.entryWorldPosition;
            follower.currentLayer = nextLayer;
            follower.currentWaypointIndex = waypointIndex + 1;
            localTransform.Position = stairEnd;
            movement.targetPosition = stairEnd;
            break;
        }
    }
}

/// <summary>
/// Utility methods for working with stairs.
/// </summary>
public static class StairUtils
{
    /// <summary>
    /// Add a stair connection between two layers.
    /// </summary>
    public static void AddStairConnection(
        EntityManager em,
        int2 gridPosition,
        int fromLayer,
        int toLayer,
        float3 entryWorldPosition,
        float3 exitWorldPosition,
        bool bidirectional = true)
    {
        EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<NavGridStairConnection>());
        if (query.IsEmpty) return;

        Entity stairEntity = query.GetSingletonEntity();
        DynamicBuffer<NavGridStairConnection> buffer = em.GetBuffer<NavGridStairConnection>(stairEntity);
        
        buffer.Add(new NavGridStairConnection
        {
            gridPosition = gridPosition,
            fromLayer = fromLayer,
            toLayer = toLayer,
            entryWorldPosition = entryWorldPosition,
            exitWorldPosition = exitWorldPosition,
            bidirectional = bidirectional
        });
    }
    
    /// <summary>
    /// Create stair connections for a standard staircase.
    /// </summary>
    public static void CreateStaircase(
        EntityManager em,
        float3 bottomPosition,
        float3 topPosition,
        in NavGridConfig gridConfig,
        bool bidirectional = true)
    {
        int2 bottomGridPos = NavGridSystem.GetGridPosition(bottomPosition, gridConfig);
        int2 topGridPos = NavGridSystem.GetGridPosition(topPosition, gridConfig);
        int bottomLayer = NavGridSystem.GetLayer(bottomPosition, gridConfig);
        int topLayer = NavGridSystem.GetLayer(topPosition, gridConfig);
        
        AddStairConnection(em, bottomGridPos, bottomLayer, topLayer, bottomPosition, topPosition, bidirectional);
    }
}
}