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
    private ComponentLookup<InteractionSpot> interactionSpotLookup;
    private ComponentLookup<HordeMembership> hordeMembershipLookup;
    private ComponentLookup<Horde> hordeLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<SpatialHashRegistry>();
        transformLookup = state.GetComponentLookup<LocalTransform>(true);
        interactionSpotLookup = state.GetComponentLookup<InteractionSpot>(true);
        hordeMembershipLookup = state.GetComponentLookup<HordeMembership>(true);
        hordeLookup           = state.GetComponentLookup<Horde>(false);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        transformLookup.Update(ref state);
        interactionSpotLookup.Update(ref state);
        hordeMembershipLookup.Update(ref state);
        hordeLookup.Update(ref state);

        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        SpatialHashRegistry    registry = SystemAPI.GetSingleton<SpatialHashRegistry>();

        bool hasRoleLibrary = SystemAPI.TryGetSingleton(out CitizenRoleLibrary roleLibrary) && roleLibrary.library.IsCreated;
        bool hasClock       = SystemAPI.TryGetSingleton(out WorldClock worldClock);
        bool hasSpotRegistry = SystemAPI.TryGetSingleton(out InteractionSpotRegistry spotRegistry) && spotRegistry.spotEntityById.IsCreated;
        bool hasSchedules   = hasRoleLibrary && hasClock;

        // A job may not be scheduled with a container that was never created, even one it will not touch.
        NativeHashMap<int, Entity> spotEntityById = hasSpotRegistry
            ? spotRegistry.spotEntityById
            : new NativeHashMap<int, Entity>(1, state.WorldUpdateAllocator);
        bool hasScheduleSpotCells = registry.scheduleSpotCells.IsCreated;
        NativeParallelMultiHashMap<SpatialScheduleKey, Entity> scheduleSpotCells = hasScheduleSpotCells
            ? registry.scheduleSpotCells
            : new NativeParallelMultiHashMap<SpatialScheduleKey, Entity>(1, state.WorldUpdateAllocator);

        state.Dependency = new CrowdActivityJob
        {
            hasSchedules                = hasSchedules,
            hasSpotRegistry             = hasSpotRegistry,
            hasScheduleSpotCells        = hasScheduleSpotCells,
            roleLibrary                 = hasRoleLibrary ? roleLibrary.library : default,
            timeOfDay01                 = hasClock ? worldClock.timeOfDay01 : 0f,
            spotEntityById              = spotEntityById,
            scheduleSpotCells           = scheduleSpotCells,
            interactionSpotLookup       = interactionSpotLookup,
            deltaTime                   = SystemAPI.Time.DeltaTime,
            perFrameSeed                = (uint)(SystemAPI.Time.ElapsedTime * 1000.0) + 1u,
            crowdDecisionIntervalSeconds = settings.crowdDecisionIntervalSeconds,
            waypointCells               = registry.waypointCells,
            transformLookup             = transformLookup,
            hordeMembershipLookup       = hordeMembershipLookup,
            hordeLookup                 = hordeLookup,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(CrowdAgent))]
[WithPresent(typeof(PathRequest))]
[WithNone(typeof(AbstractSimulation), typeof(Dead))]
public partial struct CrowdActivityJob : IJobEntity
{
    private const uint  EntityIndexSeedMultiplier = 747796405u;

    public float deltaTime;
    public uint  perFrameSeed;
    public float crowdDecisionIntervalSeconds;

    public bool  hasSchedules;
    public bool  hasSpotRegistry;
    public bool  hasScheduleSpotCells;
    public float timeOfDay01;
    public BlobAssetReference<CitizenRoleLibraryBlob> roleLibrary;

    [ReadOnly] public NativeHashMap<int, Entity> spotEntityById;
    [ReadOnly] public NativeParallelMultiHashMap<SpatialScheduleKey, Entity> scheduleSpotCells;
    [ReadOnly] public ComponentLookup<InteractionSpot> interactionSpotLookup;
    [ReadOnly] public NativeParallelMultiHashMap<int2, Entity> waypointCells;
    [ReadOnly] public ComponentLookup<LocalTransform>          transformLookup;
    [ReadOnly] public ComponentLookup<HordeMembership>         hordeMembershipLookup;
    public ComponentLookup<Horde>                              hordeLookup;

    public void Execute(
        Entity                    entity,
        ref CrowdAgent            crowdAgent,
        in LocalTransform         localTransform,
        in Citizen                citizen,
        in Resident               resident,
        ref PathRequest           pathRequest,
        EnabledRefRW<PathRequest> pathRequestEnabled)
    {
        crowdAgent.secondsUntilNextDecision -= deltaTime;

        Entity shepherdHordeEntity = Entity.Null;
        bool   isInHorde           = false;
        if (hordeMembershipLookup.HasComponent(entity) && hordeMembershipLookup.IsComponentEnabled(entity))
        {
            HordeMembership membership = hordeMembershipLookup[entity];
            isInHorde = hordeLookup.HasComponent(membership.hordeEntity);
            if (isInHorde && membership.priority == 1) shepherdHordeEntity = membership.hordeEntity;
            else if (isInHorde)
            {
                crowdAgent.activity = CrowdActivity.FollowShepherd;
                return;
            }
        }

        if (crowdAgent.activity == CrowdActivity.FollowShepherd)
        {
            crowdAgent.activity                 = CrowdActivity.StandStill;
            crowdAgent.secondsUntilNextDecision = 0f;
        }

        Random random = Random.CreateFromIndex((uint)entity.Index * EntityIndexSeedMultiplier ^ perFrameSeed);

        switch (crowdAgent.activity)
        {
            case CrowdActivity.StandStill:
                if (crowdAgent.secondsUntilNextDecision > 0f) break;
                DecideNextLegFromStandStill(ref crowdAgent, localTransform.Position, citizen, resident, ref random);
                break;

            case CrowdActivity.WalkToDestination:
                if (!crowdAgent.hasIssuedPathForThisLeg)
                {
                    SendLegToPathfinderOrHorde(ref pathRequest, pathRequestEnabled, crowdAgent.destination, shepherdHordeEntity);
                    crowdAgent.hasIssuedPathForThisLeg = true;
                    break;
                }

                float2 offsetToDestination = crowdAgent.destination.xz - localTransform.Position.xz;
                bool   hasArrived          = math.length(offsetToDestination) <= ConstGameData.CrowdLife.ACTIVITY_ARRIVAL_DISTANCE_METRES + ConstGameData.CrowdLife.ACTIVITY_ARRIVAL_SLACK_METRES;
                bool   legTimedOut         = crowdAgent.secondsUntilNextDecision <= 0f;
                if (hasArrived && crowdAgent.spotId != 0)
                {
                    BeginStandingAtSpot(ref crowdAgent);
                }
                else if (hasArrived || legTimedOut)
                {
                    crowdAgent.spotEntity               = Entity.Null;
                    crowdAgent.spotId                   = 0;
                    crowdAgent.activity                 = CrowdActivity.StandStill;
                    crowdAgent.secondsUntilNextDecision = crowdDecisionIntervalSeconds * random.NextFloat(ConstGameData.CrowdLife.ACTIVITY_REST_SCALE_MINIMUM, ConstGameData.CrowdLife.ACTIVITY_REST_SCALE_MAXIMUM);
                }
                break;

            case CrowdActivity.StandAtSpot:
                if (crowdAgent.secondsUntilNextDecision > 0f) break;
                StayAtSpotOrLeave(ref crowdAgent, citizen);
                break;
        }
    }

    // A horde walks to one target on a shared flow field, so its shepherd must never path alone.
    private void SendLegToPathfinderOrHorde(ref PathRequest pathRequest, EnabledRefRW<PathRequest> pathRequestEnabled, float3 destination, Entity shepherdHordeEntity)
    {
        if (shepherdHordeEntity == Entity.Null)
        {
            MovementAPI.BeginPathRequest(ref pathRequest, pathRequestEnabled, destination, ConstGameData.CrowdLife.ACTIVITY_ARRIVAL_DISTANCE_METRES);
            return;
        }

        Horde horde = hordeLookup[shepherdHordeEntity];
        horde.targetPosition  = destination;
        horde.needsPathUpdate = true;
        hordeLookup[shepherdHordeEntity] = horde;
    }

    private void DecideNextLegFromStandStill(ref CrowdAgent crowdAgent, float3 unitPosition, in Citizen citizen, in Resident resident, ref Random random)
    {
        if (hasSchedules)
        {
            ScheduleBlock block = CurrentBlockFor(citizen);
            if (block != ScheduleBlock.None && TryChooseScheduledSpot(block, unitPosition, citizen, resident, ref random,
                    out Entity spotEntity, out InteractionSpot spot, out float3 spotPosition))
            {
                crowdAgent.spotEntity  = spotEntity;
                crowdAgent.spotId      = spot.spotId;
                crowdAgent.destination = spotPosition;

                float2 offsetToSpot = spotPosition.xz - unitPosition.xz;
                if (math.length(offsetToSpot) <= ConstGameData.CrowdLife.ACTIVITY_ARRIVAL_DISTANCE_METRES + ConstGameData.CrowdLife.ACTIVITY_ARRIVAL_SLACK_METRES)
                {
                    BeginStandingAtSpot(ref crowdAgent);
                    return;
                }

                crowdAgent.activity                 = CrowdActivity.WalkToDestination;
                crowdAgent.hasIssuedPathForThisLeg  = false;
                crowdAgent.secondsUntilNextDecision = ConstGameData.CrowdLife.ACTIVITY_LEG_TIMEOUT_SECONDS;
                return;
            }
        }

        crowdAgent.spotEntity = Entity.Null;
        crowdAgent.spotId     = 0;

        if (TryPickRandomNearbyWaypoint(unitPosition, ref random, out float3 waypointPosition))
        {
            crowdAgent.activity                 = CrowdActivity.WalkToDestination;
            crowdAgent.destination              = waypointPosition;
            crowdAgent.hasIssuedPathForThisLeg  = false;
            crowdAgent.secondsUntilNextDecision = ConstGameData.CrowdLife.ACTIVITY_LEG_TIMEOUT_SECONDS;
        }
        else
        {
            crowdAgent.secondsUntilNextDecision = crowdDecisionIntervalSeconds;
        }
    }

    private ScheduleBlock CurrentBlockFor(in Citizen citizen)
    {
        return ScheduleQuery.CurrentBlock(ref roleLibrary.Value, citizen.roleIndex, timeOfDay01);
    }

    private bool TryChooseScheduledSpot(ScheduleBlock block, float3 unitPosition, in Citizen citizen, in Resident resident, ref Random random,
        out Entity spotEntity, out InteractionSpot spot, out float3 spotPosition)
    {
        if (citizen.kind == PopulationKind.Hero)
        {
            int ownSpotId = block == ScheduleBlock.Work ? resident.workSpotId : block == ScheduleBlock.Sleep ? resident.homeSpotId : 0;
            if (ownSpotId != 0 && TryResolveSpot(ownSpotId, out spotEntity, out spot, out spotPosition))
                return true;
        }

        // Crowd tier does no occupancy check: two crowd units may stand at one stall.
        return TryPickRandomNearbyScheduleSpot(block, unitPosition, ref random, out spotEntity, out spot, out spotPosition);
    }

    private bool TryResolveSpot(int spotId, out Entity spotEntity, out InteractionSpot spot, out float3 spotPosition)
    {
        spot         = default;
        spotPosition = default;
        spotEntity   = Entity.Null;
        if (!hasSpotRegistry || !spotEntityById.TryGetValue(spotId, out spotEntity)) return false;
        if (!interactionSpotLookup.TryGetComponent(spotEntity, out spot)) return false;
        if (!transformLookup.TryGetComponent(spotEntity, out LocalTransform spotTransform)) return false;
        spotPosition = spotTransform.Position;
        return true;
    }

    private bool TryPickRandomNearbyScheduleSpot(ScheduleBlock block, float3 unitPosition, ref Random random,
        out Entity spotEntity, out InteractionSpot spot, out float3 spotPosition)
    {
        spotEntity   = Entity.Null;
        spot         = default;
        spotPosition = default;
        if (!hasScheduleSpotCells) return false;

        FixedList128Bytes<Entity> candidates = default;
        int2 centerCell = InteractionSpatialHashSystem.GetCell(unitPosition);

        for (int cellOffsetX = -ConstGameData.CrowdLife.ACTIVITY_SCHEDULE_SPOT_CELL_RANGE; cellOffsetX <= ConstGameData.CrowdLife.ACTIVITY_SCHEDULE_SPOT_CELL_RANGE; cellOffsetX++)
        {
            for (int cellOffsetZ = -ConstGameData.CrowdLife.ACTIVITY_SCHEDULE_SPOT_CELL_RANGE; cellOffsetZ <= ConstGameData.CrowdLife.ACTIVITY_SCHEDULE_SPOT_CELL_RANGE; cellOffsetZ++)
            {
                SpatialScheduleKey key = new SpatialScheduleKey(centerCell + new int2(cellOffsetX, cellOffsetZ), block);
                if (!scheduleSpotCells.TryGetFirstValue(key, out Entity candidate, out NativeParallelMultiHashMapIterator<SpatialScheduleKey> iterator))
                    continue;

                do
                {
                    if (candidates.Length >= ConstGameData.CrowdLife.ACTIVITY_MAXIMUM_SPOT_CANDIDATES) break;
                    candidates.Add(candidate);
                }
                while (scheduleSpotCells.TryGetNextValue(out candidate, ref iterator));
            }
        }

        while (candidates.Length > 0)
        {
            int pickedIndex = random.NextInt(0, candidates.Length);
            spotEntity = candidates[pickedIndex];
            if (interactionSpotLookup.TryGetComponent(spotEntity, out spot) && transformLookup.TryGetComponent(spotEntity, out LocalTransform spotTransform))
            {
                spotPosition = spotTransform.Position;
                return true;
            }
            candidates.RemoveAtSwapBack(pickedIndex);
        }

        spotEntity = Entity.Null;
        return false;
    }

    private void BeginStandingAtSpot(ref CrowdAgent crowdAgent)
    {
        bool isLongStay = interactionSpotLookup.TryGetComponent(crowdAgent.spotEntity, out InteractionSpot spot) && spot.isLongStay;
        crowdAgent.activity                 = CrowdActivity.StandAtSpot;
        crowdAgent.secondsUntilNextDecision = isLongStay ? crowdDecisionIntervalSeconds : ConstGameData.CrowdLife.ACTIVITY_SPOT_STAY_SECONDS;
    }

    private void StayAtSpotOrLeave(ref CrowdAgent crowdAgent, in Citizen citizen)
    {
        if (interactionSpotLookup.TryGetComponent(crowdAgent.spotEntity, out InteractionSpot spot)
            && spot.isLongStay && hasSchedules && CurrentBlockFor(citizen) == spot.scheduleBlock)
        {
            crowdAgent.secondsUntilNextDecision = crowdDecisionIntervalSeconds;
            return;
        }

        crowdAgent.activity                 = CrowdActivity.StandStill;
        crowdAgent.spotEntity               = Entity.Null;
        crowdAgent.spotId                   = 0;
        crowdAgent.secondsUntilNextDecision = crowdDecisionIntervalSeconds;
    }

    private bool TryPickRandomNearbyWaypoint(float3 unitPosition, ref Random random, out float3 waypointPosition)
    {
        FixedList512Bytes<float3> candidates = default;
        int2 centerCell = InteractionSpatialHashSystem.GetCell(unitPosition);

        for (int cellOffsetX = -ConstGameData.CrowdLife.ACTIVITY_WAYPOINT_CELL_RANGE; cellOffsetX <= ConstGameData.CrowdLife.ACTIVITY_WAYPOINT_CELL_RANGE; cellOffsetX++)
        {
            for (int cellOffsetZ = -ConstGameData.CrowdLife.ACTIVITY_WAYPOINT_CELL_RANGE; cellOffsetZ <= ConstGameData.CrowdLife.ACTIVITY_WAYPOINT_CELL_RANGE; cellOffsetZ++)
            {
                int2 targetCell = centerCell + new int2(cellOffsetX, cellOffsetZ);
                if (!waypointCells.TryGetFirstValue(targetCell, out Entity waypoint, out NativeParallelMultiHashMapIterator<int2> iterator))
                    continue;

                do
                {
                    if (candidates.Length >= 16) break;
                    if (!transformLookup.TryGetComponent(waypoint, out LocalTransform waypointTransform)) continue;
                    if (math.distance(unitPosition, waypointTransform.Position) <= ConstGameData.CrowdLife.ACTIVITY_MINIMUM_LEG_METRES) continue;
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
