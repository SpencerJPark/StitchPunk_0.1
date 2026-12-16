using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Both commands advance CurrentCommandIndex themselves on arrival; the dispatch adds no generic advance.
[BurstCompile]
public static class MovementCommands
{
    // Inside this range a mob member paths on its own to close the last metres; beyond it the horde's flow field carries it.

    private static bool HordeCarriesThisUnit(ref BehaviorCommandContext context, Entity unit, float3 unitPosition, float3 approachPoint)
    {
        if (!context.mobMemberLookup.HasComponent(unit) || !context.mobMemberLookup.IsComponentEnabled(unit))
            return false;
        float2 offsetXZ = approachPoint.xz - unitPosition.xz;
        return math.lengthsq(offsetXZ) > ConstGameData.Minions.MOB_CLOSES_IN_ALONE_WITHIN_METRES * ConstGameData.Minions.MOB_CLOSES_IN_ALONE_WITHIN_METRES;
    }

    public static void RunApproach(
        ref BehaviorCommandContext context,
        Entity                     unit,
        ref StateMachine           stateMachine,
        ref PathRequest            pathRequest,
        EnabledRefRW<PathRequest>  pathRequestEnabled,
        in LocalTransform          transform,
        float                      stoppingDist,
        int                        stanceIntParam)
    {
        float structureRadius = 0f;
        if (stateMachine.targetEntity != Entity.Null
            && context.structureHitRadiusLookup.TryGetComponent(stateMachine.targetEntity, out StructureHitRadius targetStructure))
            structureRadius = targetStructure.metres;
        // A structure's body blocks its centre, so stop at its edge plus the normal stopping distance.
        float effectiveStoppingDistance = stoppingDist + structureRadius;

        // PlayerBodyBlockSystem holds hostile units off the player: one that had to come closer than that never arrived,
        // never struck, and walked the player along in front of it.
        if (stateMachine.targetEntity != Entity.Null
            && context.playerRollSettingsLookup.TryGetComponent(stateMachine.targetEntity, out PlayerRollSettings targetPlayer)
            && targetPlayer.bodyBlockRadius > 0f)
        {
            effectiveStoppingDistance = math.max(effectiveStoppingDistance,
                targetPlayer.bodyBlockRadius + ConstGameData.Player.APPROACH_STOPS_OUTSIDE_BODY_BLOCK_METRES);
        }

        float3 approachPoint = stateMachine.targetPosition;
        if (stateMachine.targetEntity != Entity.Null
            && context.transformLookup.TryGetComponent(stateMachine.targetEntity, out LocalTransform approachTargetTransform))
        {
            approachPoint = approachTargetTransform.Position;
        }
        bool hordeCarriesThisUnit = HordeCarriesThisUnit(ref context, unit, transform.Position, approachPoint);

        // Raw position target (player move orders): path once and wait; the moving-target block below misses safely on Null.
        if (stateMachine.targetEntity == Entity.Null && stateMachine.hasTargetPosition)
        {
            if (!pathRequestEnabled.ValueRO && !hordeCarriesThisUnit)
            {
                stateMachine.currentStance = (StanceType)stanceIntParam;
                MovementAPI.BeginPathRequest(ref pathRequest, pathRequestEnabled,
                    stateMachine.targetPosition, stoppingDist);
            }
        }
        else if (stateMachine.targetEntity == Entity.Null)
        {
            stateMachine.currentPhase = BehaviorPhase.Complete;
            return;
        }
        else if (!pathRequestEnabled.ValueRO)
        {
            // Dead target: give up rather than path to a corpse.
            if (context.deadLookup.TryGetComponent(stateMachine.targetEntity, out Dead dead)
                && context.deadLookup.IsComponentEnabled(stateMachine.targetEntity))
            {
                stateMachine.currentPhase = BehaviorPhase.Complete;
                return;
            }

            if (!context.transformLookup.TryGetComponent(stateMachine.targetEntity, out LocalTransform tgt))
            {
                stateMachine.currentPhase = BehaviorPhase.Complete;
                return;
            }

            // Radius scatter on waypoint targets so wandering looks natural.
            float3 targetPos = tgt.Position;
            if (context.waypointLookup.TryGetComponent(stateMachine.targetEntity, out NavigationWaypoint waypoint)
                && waypoint.radius > 0f)
            {
                // Seeded by unit and waypoint, never by time: this branch runs every frame of the walk, and a point
                // that moved each frame made every wandering unit run a full path search every frame.
                Unity.Mathematics.Random rng = Unity.Mathematics.Random.CreateFromIndex(
                    math.hash(new int2(context.entityIndex, stateMachine.targetEntity.Index)));
                float angle = rng.NextFloat(0f, math.PI * 2f);
                float dist  = rng.NextFloat(0f, waypoint.radius);
                targetPos  += new float3(math.cos(angle) * dist, 0f, math.sin(angle) * dist);
            }

            stateMachine.currentStance = (StanceType)stanceIntParam;
            if (!hordeCarriesThisUnit)
                MovementAPI.BeginPathRequest(ref pathRequest, pathRequestEnabled, targetPos, effectiveStoppingDistance);
        }

        // Arrival is measured against the live target, not the pathed point: the stale point can sit just
        // outside stopping range while both units stand close, and then neither arrival nor re-path fires.
        float3 arrivalPoint = pathRequest.targetPosition;
        if (!context.waypointLookup.HasComponent(stateMachine.targetEntity)
            && context.transformLookup.TryGetComponent(stateMachine.targetEntity, out LocalTransform livePos))
        {
            arrivalPoint = livePos.Position;

            if (pathRequestEnabled.ValueRO && !hordeCarriesThisUnit
                && math.distancesq(livePos.Position, pathRequest.targetPosition) > ConstGameData.Minions.REPATH_THRESHOLD_SQUARED_METRES)
            {
                MovementAPI.BeginPathRequest(ref pathRequest, pathRequestEnabled, livePos.Position, effectiveStoppingDistance);
            }
        }

        float arrivalSq = effectiveStoppingDistance * effectiveStoppingDistance;
        if (math.distancesq(transform.Position, arrivalPoint) <= arrivalSq)
        {
            MovementAPI.HaltPathing(ref pathRequest, pathRequestEnabled);
            stateMachine.CurrentCommandIndex++;
            stateMachine.CommandTimer = 0f;
        }
    }

    // stateMachine.targetEntity must be the aggressor; it is swapped for the chosen waypoint.
    // centerCell is computed by the caller from InteractionSpatialHashSystem.GetCell; Utils cannot reference Systems.
    public static void RunFlee(
        ref BehaviorCommandContext        context,
        ref StateMachine                  stateMachine,
        ref PathRequest                   pathRequest,
        EnabledRefRW<PathRequest>         pathRequestEnabled,
        in LocalTransform                 transform,
        int2                               centerCell,
        ref DynamicBuffer<RecentWaypoint> recentWaypoints)
    {
        if (!pathRequestEnabled.ValueRO)
        {
            float3 unitPos     = transform.Position;
            float3 aggressorPos = unitPos; // fallback if aggressor has no transform
            if (stateMachine.targetEntity != Entity.Null)
                context.transformLookup.TryGetComponent(stateMachine.targetEntity, out LocalTransform aggressorXf);

            // Re-read into a fresh local to avoid the ref issue.
            if (stateMachine.targetEntity != Entity.Null
                && context.transformLookup.TryGetComponent(stateMachine.targetEntity, out LocalTransform agXf))
                aggressorPos = agXf.Position;

            int    cellRange  = 2; // 2 × 20m cells = 40m search radius

            Entity bestWaypoint  = Entity.Null;
            float  bestDistSq    = float.MinValue;

            for (int x = -cellRange; x <= cellRange; x++)
            {
                for (int z = -cellRange; z <= cellRange; z++)
                {
                    int2 cell = centerCell + new int2(x, z);
                    if (!context.waypointCells.TryGetFirstValue(cell, out Entity waypoint,
                            out NativeParallelMultiHashMapIterator<int2> it))
                        continue;
                    do
                    {
                        if (IsRecent(waypoint, recentWaypoints)) continue;
                        if (!context.transformLookup.TryGetComponent(waypoint, out LocalTransform wpXf)) continue;

                        float distSq = math.distancesq(aggressorPos, wpXf.Position);
                        if (distSq <= bestDistSq) continue;
                        bestDistSq  = distSq;
                        bestWaypoint = waypoint;
                    }
                    while (context.waypointCells.TryGetNextValue(out waypoint, ref it));
                }
            }

            if (bestWaypoint == Entity.Null
                || !context.transformLookup.TryGetComponent(bestWaypoint, out LocalTransform dest))
            {
                // No valid waypoint: give up and let scoring re-evaluate.
                stateMachine.currentPhase = BehaviorPhase.Complete;
                return;
            }

            stateMachine.currentStance = StanceType.Running;
            // Swap so the job's PushRecent logs the destination, not the aggressor.
            stateMachine.targetEntity  = bestWaypoint;
            MovementAPI.BeginPathRequest(ref pathRequest, pathRequestEnabled, dest.Position, 0.5f);
        }

        if (math.distancesq(transform.Position, pathRequest.targetPosition) <= ConstGameData.Minions.ARRIVE_SQUARED_METRES)
        {
            MovementAPI.HaltPathing(ref pathRequest, pathRequestEnabled);
            stateMachine.CurrentCommandIndex++;
            stateMachine.CommandTimer = 0f;
        }
    }

    private static bool IsRecent(Entity entity, in DynamicBuffer<RecentWaypoint> recent)
    {
        for (int i = 0; i < recent.Length; i++)
            if (recent[i].entity == entity) return true;
        return false;
    }
}
