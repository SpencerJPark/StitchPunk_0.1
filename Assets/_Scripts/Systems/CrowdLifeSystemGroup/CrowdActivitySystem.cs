using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(CrowdLifeSystemGroup))]
public partial struct CrowdActivitySystem : ISystem
{
    private ComponentLookup<LocalTransform> transformLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<SpatialHashRegistry>();
        transformLookup = state.GetComponentLookup<LocalTransform>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        transformLookup.Update(ref state);

        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        SpatialHashRegistry    registry = SystemAPI.GetSingleton<SpatialHashRegistry>();

        state.Dependency = new CrowdActivityJob
        {
            deltaTime                   = SystemAPI.Time.DeltaTime,
            perFrameSeed                = (uint)(SystemAPI.Time.ElapsedTime * 1000.0) + 1u,
            crowdDecisionIntervalSeconds = settings.crowdDecisionIntervalSeconds,
            waypointCells               = registry.waypointCells,
            transformLookup             = transformLookup,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(CrowdAgent))]
[WithPresent(typeof(PathRequest))]
[WithNone(typeof(AbstractSimulation), typeof(Dead))]
public partial struct CrowdActivityJob : IJobEntity
{
    private const float MinimumLegMetres         = 3f;
    private const float LegTimeoutSeconds        = 60f;
    private const float ArrivalDistanceMetres    = 1f;
    private const float ArrivalSlackMetres       = 0.5f;
    private const float RestScaleMinimum         = 0.5f;
    private const float RestScaleMaximum         = 1.5f;
    private const int   WaypointCellRange        = 2;
    private const uint  EntityIndexSeedMultiplier = 747796405u;

    public float deltaTime;
    public uint  perFrameSeed;
    public float crowdDecisionIntervalSeconds;

    [ReadOnly] public NativeParallelMultiHashMap<int2, Entity> waypointCells;
    [ReadOnly] public ComponentLookup<LocalTransform>          transformLookup;

    public void Execute(
        Entity                    entity,
        ref CrowdAgent            crowdAgent,
        in LocalTransform         localTransform,
        ref PathRequest           pathRequest,
        EnabledRefRW<PathRequest> pathRequestEnabled)
    {
        crowdAgent.secondsUntilNextDecision -= deltaTime;

        Random random = Random.CreateFromIndex((uint)entity.Index * EntityIndexSeedMultiplier ^ perFrameSeed);

        switch (crowdAgent.activity)
        {
            case CrowdActivity.StandStill:
                if (crowdAgent.secondsUntilNextDecision > 0f) break;

                if (TryPickRandomNearbyWaypoint(localTransform.Position, ref random, out float3 waypointPosition))
                {
                    crowdAgent.activity                 = CrowdActivity.WalkToDestination;
                    crowdAgent.destination              = waypointPosition;
                    crowdAgent.hasIssuedPathForThisLeg  = false;
                    crowdAgent.secondsUntilNextDecision = LegTimeoutSeconds;
                }
                else
                {
                    crowdAgent.secondsUntilNextDecision = crowdDecisionIntervalSeconds;
                }
                break;

            case CrowdActivity.WalkToDestination:
                if (!crowdAgent.hasIssuedPathForThisLeg)
                {
                    MovementAPI.BeginPathRequest(ref pathRequest, pathRequestEnabled, crowdAgent.destination, ArrivalDistanceMetres);
                    crowdAgent.hasIssuedPathForThisLeg = true;
                    break;
                }

                float2 offsetToDestination = crowdAgent.destination.xz - localTransform.Position.xz;
                bool   hasArrived          = math.length(offsetToDestination) <= ArrivalDistanceMetres + ArrivalSlackMetres;
                bool   legTimedOut         = crowdAgent.secondsUntilNextDecision <= 0f;
                if (hasArrived || legTimedOut)
                {
                    crowdAgent.activity                 = CrowdActivity.StandStill;
                    crowdAgent.secondsUntilNextDecision = crowdDecisionIntervalSeconds * random.NextFloat(RestScaleMinimum, RestScaleMaximum);
                }
                break;
        }
    }

    private bool TryPickRandomNearbyWaypoint(float3 unitPosition, ref Random random, out float3 waypointPosition)
    {
        FixedList512Bytes<float3> candidates = default;
        int2 centerCell = InteractionSpatialHashSystem.GetCell(unitPosition);

        for (int cellOffsetX = -WaypointCellRange; cellOffsetX <= WaypointCellRange; cellOffsetX++)
        {
            for (int cellOffsetZ = -WaypointCellRange; cellOffsetZ <= WaypointCellRange; cellOffsetZ++)
            {
                int2 targetCell = centerCell + new int2(cellOffsetX, cellOffsetZ);
                if (!waypointCells.TryGetFirstValue(targetCell, out Entity waypoint, out NativeParallelMultiHashMapIterator<int2> iterator))
                    continue;

                do
                {
                    if (candidates.Length >= 16) break;
                    if (!transformLookup.TryGetComponent(waypoint, out LocalTransform waypointTransform)) continue;
                    if (math.distance(unitPosition, waypointTransform.Position) <= MinimumLegMetres) continue;
                    candidates.Add(waypointTransform.Position);
                }
                while (waypointCells.TryGetNextValue(out waypoint, ref iterator));
            }
        }

        if (candidates.Length == 0)
        {
            waypointPosition = default;
            return false;
        }

        waypointPosition = candidates[random.NextInt(0, candidates.Length)];
        return true;
    }
}
