using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Steers every NPC caravan along its route by writing CaravanAutoSteer, which CaravanDriveSystem reads in place of a
// player's stick. Touches only the wagon's own components, so it is a job and never makes the main thread wait.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup))]
[UpdateAfter(typeof(CaravanOffScreenTravelSystem))]
public partial struct CaravanRoadFollowSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravan>();
        state.RequireForUpdate<TravellingCaravanSettings>();
        state.RequireForUpdate<VehicleLibrary>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        BlobAssetReference<VehicleLibraryBlob> vehicleLibrary = SystemAPI.GetSingleton<VehicleLibrary>().library;
        if (!vehicleLibrary.IsCreated) return;

        float strategicMix01 = 0f;
        if (SystemAPI.TryGetSingleton(out SimulationViewState simulationViewState)) strategicMix01 = simulationViewState.strategicMix01;
        float vehicleScale = 1f;
        if (SystemAPI.TryGetSingleton(out StrategicSizeScales strategicSizeScales)) vehicleScale = strategicSizeScales.vehicleScale;

        new CaravanRoadFollowJob
        {
            settings = SystemAPI.GetSingleton<TravellingCaravanSettings>(),
            vehicleLibrary = vehicleLibrary,
            strategicMix01 = strategicMix01,
            vehicleScale = vehicleScale,
        }.ScheduleParallel();
    }
}

[BurstCompile]
// An unseen wagon is moved by CaravanOffScreenTravelSystem; steering it too would fight the slide.
[WithNone(typeof(CaravanSlidingUnseen))]
public partial struct CaravanRoadFollowJob : IJobEntity
{
    public TravellingCaravanSettings settings;
    [ReadOnly] public BlobAssetReference<VehicleLibraryBlob> vehicleLibrary;

    public float strategicMix01;
    public float vehicleScale;

    private void Execute(
        Entity caravanEntity,
        in LocalTransform caravanTransform,
        in Vehicle vehicle,
        in TravellingCaravan travellingCaravan,
        ref CaravanRouteProgress routeProgress,
        ref CaravanAutoSteer autoSteer,
        in DynamicBuffer<CaravanRouteWaypoint> routeWaypoints)
    {
        autoSteer.steer = float2.zero;
        autoSteer.laneCorrectionMetresPerSecond = float2.zero;
        bool isFleeing = travellingCaravan.phase == TravellingCaravanPhase.Fleeing;
        bool isHunting = travellingCaravan.phase == TravellingCaravanPhase.Hunting;
        if (travellingCaravan.phase != TravellingCaravanPhase.Travelling && !isFleeing && !isHunting) return;
        // No ground to drive on: CaravanOffScreenTravelSystem moves it.
        if (travellingCaravan.isOnUnloadedTile) return;

        if (isHunting)
        {
            // Bandits leave the road and drive straight at the player; the route stays on the wagon for afterwards.
            float3 wagonForward = math.rotate(caravanTransform.Rotation, new float3(0f, 0f, 1f));
            float huntSpeedFraction = math.min(settings.fleeSpeedFraction,
                CaravanRoadFollowMath.SpeedFractionForBend(wagonForward, caravanTransform.Position, travellingCaravan.huntPosition));
            autoSteer.steer = CaravanRoadFollowMath.SteerToward(caravanTransform.Position, travellingCaravan.huntPosition, huntSpeedFraction);
            return;
        }

        int vehicleIndex = (int)vehicle.vehicleType;
        if (vehicleIndex <= 0 || vehicleIndex >= vehicleLibrary.Value.vehicles.Length) return;
        ref VehicleProfileBlob profile = ref vehicleLibrary.Value.vehicles[vehicleIndex];

        NativeArray<CaravanRouteWaypoint> centreLineWaypoints = routeWaypoints.AsNativeArray();
        if (centreLineWaypoints.Length < 2)
        {
            routeProgress.reachedEnd = true;
            return;
        }

        // Route waypoints are the road centre line; the lane offset is applied per frame so it scales with the wagon.
        NativeList<CaravanRouteWaypoint> laneWaypointList = new NativeList<CaravanRouteWaypoint>(centreLineWaypoints.Length, Allocator.Temp);
        CaravanRoadFollowMath.BuildLaneWaypoints(in centreLineWaypoints, travellingCaravan.laneOffsetMetres * vehicleScale, ref laneWaypointList);
        NativeArray<CaravanRouteWaypoint> waypoints = laneWaypointList.AsArray();

        float3 position = caravanTransform.Position;
        routeProgress.nextWaypointIndex = CaravanRoadFollowMath.AdvancePastReachedWaypoints(in waypoints,
            routeProgress.nextWaypointIndex, position, settings.waypointReachedMetres);

        float remainingMetres = CaravanRoadFollowMath.RemainingMetres(in waypoints, routeProgress.nextWaypointIndex, position);
        if (CaravanRoadFollowMath.HasArrived(in waypoints, routeProgress.nextWaypointIndex, position, remainingMetres,
                settings.arrivalRadiusMetres, settings.arrivalOvershootMetres))
        {
            routeProgress.reachedEnd = true;
            return;
        }

        bool isFollowingLane = travellingCaravan.phase == TravellingCaravanPhase.Travelling && routeProgress.avoidOffsetMetres == 0f;
        float railBlend01 = isFollowingLane
            ? math.smoothstep(settings.railFollowStartsAtStrategicMix01, settings.railFollowFullAtStrategicMix01, strategicMix01)
            : 0f;
        float lookaheadMetres = math.lerp(settings.lookaheadMetres, settings.railLookaheadMetres, railBlend01);

        float3 aimPoint = CaravanRoadFollowMath.LookaheadPoint(in waypoints, routeProgress.nextWaypointIndex, position,
            lookaheadMetres);
        float2 aimDirection = math.normalizesafe(aimPoint.xz - position.xz);
        float2 rightOfAim = new float2(aimDirection.y, -aimDirection.x);
        if (routeProgress.avoidOffsetMetres != 0f)
        {
            // Going round something (CaravanYieldSystem): aim to one side of the line for a while.
            aimPoint.xz += rightOfAim * routeProgress.avoidOffsetMetres;
        }
        else if (isFollowingLane)
        {
            float laneWanderMetres = CaravanRoadFollowMath.LaneWanderMetres(position, (uint)caravanEntity.Index,
                settings.laneWanderMetres, settings.laneWanderWavelengthMetres) * (1f - railBlend01);
            aimPoint.xz += rightOfAim * laneWanderMetres;

            float3 closestPointOnLeg = CaravanRoadFollowMath.ClosestPointOnCurrentLeg(in waypoints, routeProgress.nextWaypointIndex, position);
            float2 towardLane = closestPointOnLeg.xz - position.xz;
            float2 sidewaysTowardLane = towardLane - aimDirection * math.dot(towardLane, aimDirection);
            autoSteer.laneCorrectionMetresPerSecond = sidewaysTowardLane * railBlend01 * settings.laneCorrectionPerSecond;
        }
        float3 bodyForward = math.rotate(caravanTransform.Rotation, new float3(0f, 0f, 1f));

        float speedFraction = isFleeing ? settings.fleeSpeedFraction : settings.cruiseSpeedFraction;
        speedFraction = math.min(speedFraction, CaravanRoadFollowMath.SpeedFractionForBend(bodyForward, position, aimPoint));
        speedFraction = math.min(speedFraction,
            CaravanRoadFollowMath.SpeedFractionForArrival(remainingMetres, profile.forwardDeceleration, profile.moveSpeed));

        autoSteer.steer = CaravanRoadFollowMath.SteerToward(position, aimPoint, speedFraction);
    }
}
