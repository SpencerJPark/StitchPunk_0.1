using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace DotsMovementToolkit
{
/// <summary>
/// Calculates flow fields for horde pathfinding.
/// Uses shared NavGridSystem for cost map and utilities.
/// </summary>
[UpdateInGroup(typeof(MovementRoutingSystemGroup))]
public partial struct FlowFieldSystem : ISystem
{
    // Default map count, used when NavGridSettings.flowFieldMapCount is 0; the live count is flowFieldData.targets.Length.
    public const int FLOW_FIELD_MAP_COUNT = 50;
    private const int MAX_ITERATIONS = 10000;
    // One field is a search of the whole grid (3.4 ms on 500 x 500). A crowd asking for many in one frame waits its turn
    // in the queue instead: 300 wandering units measured 29 searches and 170 ms a frame without this.
    private const int MaximumNewFlowFieldsPerFrame = 2;
    
    /// <summary>
    /// Flow field system state.
    /// </summary>
    public struct FlowFieldSystemData : IComponentData
    {
        public int nextFlowFieldIndex;
    }
    
    /// <summary>
    /// Flow field data arrays.
    /// Layout: [flowFieldIndex * cellsPerLayer + localCellIndex]
    /// Each flow field is per-layer, so total = FLOW_FIELD_MAP_COUNT * layerCount flow fields available.
    /// </summary>
    public struct FlowFieldData : IComponentData
    {
        public NativeArray<int> bestCosts;          // Best cost to reach target
        public NativeArray<float2> vectors;         // Direction to flow toward target
        public NativeArray<FlowFieldTarget> targets; // Target info per flow field
    }
    
    public struct FlowFieldTarget
    {
        public int2 gridPosition;
        public int layer;
        public bool isValid;
    }
    
    private NativeQueue<FlowFieldRequest> pendingRequests;
    
    private struct FlowFieldRequest
    {
        public int2 targetGridPosition;
        public int targetLayer;
        public float3 targetWorldPosition;
        public Entity requester;
        // A crowd the switch system gathered shares the field of a neighbour's target; a horde's field is exact.
        public bool mayShareFieldOfNearbyTarget;
        public bool waitedForAnEarlierFrame;
    }
    
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<NavGridConfig>();
        state.RequireForUpdate<NavGridCostMap>();
        state.RequireForUpdate<NavGridSettings>();

        pendingRequests = new NativeQueue<FlowFieldRequest>(Allocator.Persistent);
        
        // Flow field data will be created once we have grid config
    }
    
    [BurstCompile]
    public void OnDestroy(ref SystemState state)
    {
        if (pendingRequests.IsCreated) pendingRequests.Dispose();
        
        if (SystemAPI.HasComponent<FlowFieldData>(state.SystemHandle))
        {
            FlowFieldData data = SystemAPI.GetComponent<FlowFieldData>(state.SystemHandle);
            if (data.bestCosts.IsCreated) data.bestCosts.Dispose();
            if (data.vectors.IsCreated) data.vectors.Dispose();
            if (data.targets.IsCreated) data.targets.Dispose();
        }
    }
    
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NavGridConfig gridConfig = SystemAPI.GetSingleton<NavGridConfig>();
        NavGridCostMap gridCostMap = SystemAPI.GetSingleton<NavGridCostMap>();
        NavGridSettings gridSettings = SystemAPI.GetSingleton<NavGridSettings>();
        byte wallCost = gridSettings.wallCost;

        // Initialize flow field data on first update
        if (!SystemAPI.HasComponent<FlowFieldData>(state.SystemHandle))
        {
            InitializeFlowFieldData(ref state, gridConfig, gridSettings.flowFieldMapCount);
        }
        
        FlowFieldSystemData flowFieldSystemData = SystemAPI.GetComponent<FlowFieldSystemData>(state.SystemHandle);
        FlowFieldData flowFieldData = SystemAPI.GetComponent<FlowFieldData>(state.SystemHandle);
        
        int cellsPerLayer = gridConfig.width * gridConfig.height;
        
        // Collect path requests from entities with FlowFieldFollower
        CollectRequests(ref state, gridConfig);
        
        // Process pending requests
        JobHandle flowFieldHandle = state.Dependency;
        int sharedTargetRadiusCells = gridConfig.cellSize > 0f ? (int)math.floor(gridSettings.crowdTargetRadius / gridConfig.cellSize) : 0;
        int requestsWaiting = pendingRequests.Count;
        int newFlowFieldsThisFrame = 0;

        for (int requestIndex = 0; requestIndex < requestsWaiting; requestIndex++)
        {
            FlowFieldRequest request = pendingRequests.Dequeue();
            // A crowd request that waited a frame may have been replaced by a newer order; following it now would walk the unit back.
            if (request.waitedForAnEarlierFrame && request.mayShareFieldOfNearbyTarget && !RequesterStillWantsThisFlowField(ref state, request))
                continue;

            // Check for existing valid flow field
            int existingIndex = FindExistingFlowField(request.targetGridPosition, request.targetLayer, flowFieldData,
                request.mayShareFieldOfNearbyTarget ? sharedTargetRadiusCells : 0);
            if (existingIndex >= 0)
            {
                AssignFollowerToFlowField(ref state, request.requester, existingIndex, request.targetWorldPosition);
                continue;
            }

            if (newFlowFieldsThisFrame >= MaximumNewFlowFieldsPerFrame)
            {
                request.waitedForAnEarlierFrame = true;
                pendingRequests.Enqueue(request);
                continue;
            }
            newFlowFieldsThisFrame++;

            // Allocate new flow field slot
            int flowFieldIndex = flowFieldSystemData.nextFlowFieldIndex;
            flowFieldSystemData.nextFlowFieldIndex = (flowFieldSystemData.nextFlowFieldIndex + 1) % flowFieldData.targets.Length;
            
            // Initialize flow field
            InitializeFlowFieldJob initJob = new InitializeFlowFieldJob
            {
                flowFieldIndex = flowFieldIndex,
                cellsPerLayer = cellsPerLayer,
                bestCosts = flowFieldData.bestCosts,
                vectors = flowFieldData.vectors
            };
            flowFieldHandle = initJob.Schedule(cellsPerLayer, 64, flowFieldHandle);
            
            // Calculate flow field
            CalculateFlowFieldJob calculateJob = new CalculateFlowFieldJob
            {
                flowFieldIndex = flowFieldIndex,
                width = gridConfig.width,
                height = gridConfig.height,
                cellsPerLayer = cellsPerLayer,
                targetGridPosition = request.targetGridPosition,
                costs = gridCostMap.costs,
                wallCost = wallCost,
                bestCosts = flowFieldData.bestCosts,
                vectors = flowFieldData.vectors
            };
            flowFieldHandle = calculateJob.Schedule(flowFieldHandle);
            
            // Mark as valid
            NativeArray<FlowFieldTarget> targets = flowFieldData.targets;
            targets[flowFieldIndex] = new FlowFieldTarget
            {
                gridPosition = request.targetGridPosition,
                layer = request.targetLayer,
                isValid = true
            };
            
            AssignFollowerToFlowField(ref state, request.requester, flowFieldIndex, request.targetWorldPosition);
        }
        
        SystemAPI.SetComponent(state.SystemHandle, flowFieldSystemData);
        state.Dependency = flowFieldHandle;
    }
    
    private void InitializeFlowFieldData(ref SystemState state, NavGridConfig gridConfig, int configuredMapCount)
    {
        int mapCount = configuredMapCount > 0 ? configuredMapCount : FLOW_FIELD_MAP_COUNT;
        int cellsPerLayer = gridConfig.width * gridConfig.height;
        int totalCells = cellsPerLayer * mapCount;
        
        FlowFieldData flowFieldData = new FlowFieldData
        {
            bestCosts = new NativeArray<int>(totalCells, Allocator.Persistent),
            vectors = new NativeArray<float2>(totalCells, Allocator.Persistent),
            targets = new NativeArray<FlowFieldTarget>(mapCount,Allocator.Persistent)
        };
        
        state.EntityManager.AddComponent<FlowFieldSystemData>(state.SystemHandle);
        state.EntityManager.SetComponentData(state.SystemHandle, new FlowFieldSystemData
        {
            nextFlowFieldIndex = 0
        });
        
        state.EntityManager.AddComponent<FlowFieldData>(state.SystemHandle);
        state.EntityManager.SetComponentData(state.SystemHandle, flowFieldData);
    }
    
    private void CollectRequests(ref SystemState state, NavGridConfig gridConfig)
    {
        foreach ((RefRO<PathRequest> pathRequest, EnabledRefRW<PathRequest> pathRequestEnabled, Entity entity) in
            SystemAPI.Query<
                RefRO<PathRequest>,
                EnabledRefRW<PathRequest>>()
                .WithPresent<FlowFieldFollower>()
                .WithEntityAccess())
        {
            if (pathRequest.ValueRO.requestedMode != PathfindingMode.FlowField)
                continue;

            int2 targetGridPos = NavGridSystem.GetGridPosition(pathRequest.ValueRO.targetPosition, gridConfig);
            int  targetLayer   = NavGridSystem.GetLayer(pathRequest.ValueRO.targetPosition, gridConfig);

            pathRequestEnabled.ValueRW = false;

            bool requesterIsInSwitchedCrowd = SystemAPI.HasComponent<PathfindingAgent>(entity)
                && SystemAPI.GetComponent<PathfindingAgent>(entity).crowdFlowFieldActive;

            pendingRequests.Enqueue(new FlowFieldRequest
            {
                targetGridPosition  = targetGridPos,
                targetLayer         = targetLayer,
                targetWorldPosition = pathRequest.ValueRO.targetPosition,
                requester           = entity,
                mayShareFieldOfNearbyTarget = requesterIsInSwitchedCrowd
            });
        }
    }
    
    // sharedTargetRadiusCells 0 = only a field built for this exact cell; above 0 the nearest field within that many cells.
    private int FindExistingFlowField(int2 targetPos, int layer, FlowFieldData data, int sharedTargetRadiusCells)
    {
        int nearestFlowFieldIndex = -1;
        int nearestDistanceSquared = sharedTargetRadiusCells * sharedTargetRadiusCells + 1;
        for (int flowFieldIndex = 0; flowFieldIndex < data.targets.Length; flowFieldIndex++)
        {
            FlowFieldTarget target = data.targets[flowFieldIndex];
            if (!target.isValid || target.layer != layer)
                continue;
            int2 cellsApart = target.gridPosition - targetPos;
            int distanceSquared = cellsApart.x * cellsApart.x + cellsApart.y * cellsApart.y;
            if (distanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = distanceSquared;
                nearestFlowFieldIndex = flowFieldIndex;
            }
        }
        return nearestFlowFieldIndex;
    }

    private bool RequesterStillWantsThisFlowField(ref SystemState state, FlowFieldRequest request)
    {
        if (!SystemAPI.HasComponent<PathfindingAgent>(request.requester))
            return false;
        PathfindingAgent agent = SystemAPI.GetComponent<PathfindingAgent>(request.requester);
        return agent.isActive
            && agent.currentMode == PathfindingMode.FlowField
            && math.distancesq(agent.targetPosition, request.targetWorldPosition) < 0.0001f;
    }
    
    private void AssignFollowerToFlowField(ref SystemState state, Entity entity, int flowFieldIndex, float3 targetPosition)
    {
        if (!SystemAPI.HasComponent<FlowFieldFollower>(entity)) return;
        
        RefRW<FlowFieldFollower> follower = SystemAPI.GetComponentRW<FlowFieldFollower>(entity);
        follower.ValueRW.flowFieldIndex = flowFieldIndex;
        follower.ValueRW.targetPosition = targetPosition;
        SystemAPI.SetComponentEnabled<FlowFieldFollower>(entity, true);
    }
    
    /// <summary>
    /// Invalidate all flow fields (call when cost map changes significantly).
    /// </summary>
    public static void InvalidateAllFlowFields(ref FlowFieldData data)
    {
        for (int i = 0; i < data.targets.Length; i++)
        {
            FlowFieldTarget target = data.targets[i];
            target.isValid = false;
            data.targets[i] = target;
        }
    }
}

/// <summary>
/// Initialize a flow field slot to default values.
/// </summary>
[BurstCompile]
public struct InitializeFlowFieldJob : IJobParallelFor
{
    [ReadOnly] public int flowFieldIndex;
    [ReadOnly] public int cellsPerLayer;
    
    [NativeDisableParallelForRestriction]
    public NativeArray<int> bestCosts;
    
    [NativeDisableParallelForRestriction]
    public NativeArray<float2> vectors;
    
    public void Execute(int localIndex)
    {
        int globalIndex = flowFieldIndex * cellsPerLayer + localIndex;
        bestCosts[globalIndex] = int.MaxValue;
        vectors[globalIndex] = float2.zero;
    }
}

/// <summary>
/// Calculate flow field using Dijkstra's algorithm.
/// </summary>
[BurstCompile]
public struct CalculateFlowFieldJob : IJob
{
    [ReadOnly] public int flowFieldIndex;
    [ReadOnly] public int width;
    [ReadOnly] public int height;
    [ReadOnly] public int cellsPerLayer;
    [ReadOnly] public int2 targetGridPosition;
    
    [ReadOnly] public NativeArray<byte> costs;
    [ReadOnly] public byte wallCost;

    [NativeDisableParallelForRestriction]
    public NativeArray<int> bestCosts;

    [NativeDisableParallelForRestriction]
    public NativeArray<float2> vectors;

    public void Execute()
    {
        // Validate target
        if (!NavGridSystem.IsValidGridPosition(targetGridPosition, width, height))
            return;

        int targetLocalIndex = NavGridSystem.CalculateIndex(targetGridPosition, width);
        if (costs[targetLocalIndex] == wallCost)
            return;
        
        // BFS queue (ring buffer)
        NativeArray<int> queue = new NativeArray<int>(cellsPerLayer, Allocator.Temp);
        int queueHead = 0;
        int queueTail = 0;
        
        // Initialize target cell
        int targetGlobalIndex = flowFieldIndex * cellsPerLayer + targetLocalIndex;
        bestCosts[targetGlobalIndex] = 0;
        queue[queueTail++] = targetLocalIndex;
        
        // Dijkstra's algorithm
        int iterations = 0;
        const int MAX_ITERATIONS = 50000;
        
        while (queueHead != queueTail && iterations++ < MAX_ITERATIONS)
        {
            int currentLocalIndex = queue[queueHead++];
            if (queueHead >= cellsPerLayer) queueHead = 0;
            
            int2 currentPos = NavGridSystem.GetGridPositionFromIndex(currentLocalIndex, width);
            int currentGlobalIndex = flowFieldIndex * cellsPerLayer + currentLocalIndex;
            int currentBestCost = bestCosts[currentGlobalIndex];
            
            // Check all 8 neighbors
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    
                    int2 neighborPos = currentPos + new int2(dx, dy);
                    
                    if (!NavGridSystem.IsValidGridPosition(neighborPos, width, height))
                        continue;
                    
                    int neighborLocalIndex = NavGridSystem.CalculateIndex(neighborPos, width);
                    byte neighborCost = costs[neighborLocalIndex];
                    
                    if (neighborCost == wallCost)
                        continue;
                    
                    // Diagonal costs more
                    int moveCost = (dx != 0 && dy != 0) ? 14 : 10;
                    moveCost *= neighborCost;
                    
                    int newBestCost = currentBestCost + moveCost;
                    int neighborGlobalIndex = flowFieldIndex * cellsPerLayer + neighborLocalIndex;
                    
                    if (newBestCost >= bestCosts[neighborGlobalIndex])
                        continue;
                    
                    bestCosts[neighborGlobalIndex] = newBestCost;
                    vectors[neighborGlobalIndex] = math.normalizesafe(new float2(-dx, -dy));
                    
                    queue[queueTail++] = neighborLocalIndex;
                    if (queueTail >= cellsPerLayer) queueTail = 0;
                }
            }
        }

        queue.Dispose();
    }
}
}