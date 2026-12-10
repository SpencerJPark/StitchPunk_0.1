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

        new CaravanRoadFollowJob
        {
            settings = SystemAPI.GetSingleton<TravellingCaravanSettings>(),
            vehicleLibrary = vehicleLibrary,
        }.ScheduleParallel();
    }
}

[BurstCompile]
public partial struct CaravanRoadFollowJob : IJobEntity
{
    public TravellingCaravanSettings settings;
    [ReadOnly] public BlobAssetReference<VehicleLibraryBlob> vehicleLibrary;

    private void Execute(
        in LocalTransform caravanTransform,
        in Vehicle vehicle,
        in TravellingCaravan travellingCaravan,
        ref CaravanRouteProgress routeProgress,
        ref CaravanAutoSteer autoSteer,
        in DynamicBuffer<CaravanRouteWaypoint> routeWaypoints)
    {
        autoSteer.steer = float2.zero;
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

        NativeArray<CaravanRouteWaypoint> waypoints = routeWaypoints.AsNativeArray();
        if (waypoints.Length < 2)
        {
            routeProgress.reachedEnd = true;
            return;
        }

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

        float3 aimPoint = CaravanRoadFollowMath.LookaheadPoint(in waypoints, routeProgress.nextWaypointIndex, position,
            settings.lookaheadMetres);
        if (routeProgress.avoidOffsetMetres != 0f)
        {
            // Going round something (CaravanYieldSystem): aim to one side of the line for a while.
            float2 aimDirection = math.normalizesafe(aimPoint.xz - position.xz);
            float2 rightOfAim = new float2(aimDirection.y, -aimDirection.x);
            aimPoint.xz += rightOfAim * routeProgress.avoidOffsetMetres;
        }
        float3 bodyForward = math.rotate(caravanTransform.Rotation, new float3(0f, 0f, 1f));

        float speedFraction = isFleeing ? settings.fleeSpeedFraction : settings.cruiseSpeedFraction;
        speedFraction = math.min(speedFraction, CaravanRoadFollowMath.SpeedFractionForBend(bodyForward, position, aimPoint));
        speedFraction = math.min(speedFraction,
            CaravanRoadFollowMath.SpeedFractionForArrival(remainingMetres, profile.forwardDeceleration, profile.moveSpeed));

        autoSteer.steer = CaravanRoadFollowMath.SteerToward(position, aimPoint, speedFraction);
    }
}
