using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// A caravan whose terrain tile is not loaded has no ground to drive on (TravellingCaravans_System.md NC-D11). This marks
// it, and while it is travelling slides it along its route at cruising speed, so wagons keep crossing the country out
// of sight. When it rolls onto a loaded tile the mark clears and the real drive takes over where it is.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup))]
[UpdateAfter(typeof(CaravanThreatSystem))]
public partial struct CaravanOffScreenTravelSystem : ISystem
{
    private EntityQuery loadedTileHeightFieldQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        loadedTileHeightFieldQuery = SystemAPI.QueryBuilder().WithAll<TerrainTileHeightField>().Build();
        state.RequireForUpdate<TravellingCaravan>();
        state.RequireForUpdate<TravellingCaravanSettings>();
        state.RequireForUpdate<VehicleLibrary>();
        state.RequireForUpdate<TerrainStreamingSettings>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        BlobAssetReference<VehicleLibraryBlob> vehicleLibrary = SystemAPI.GetSingleton<VehicleLibrary>().library;
        if (!vehicleLibrary.IsCreated) return;

        Entity streamingSettingsEntity = SystemAPI.GetSingletonEntity<TerrainStreamingSettings>();
        // A read-only lookup: SystemAPI.GetBuffer would mark this system as a writer of the tile list.
        NativeArray<TerrainTileEntry> tileEntries = SystemAPI.GetBufferLookup<TerrainTileEntry>(true)[streamingSettingsEntity]
            .ToNativeArray(state.WorldUpdateAllocator);

        float vehicleScale = 1f;
        if (SystemAPI.TryGetSingleton<StrategicSizeScales>(out StrategicSizeScales strategicSizeScales)) vehicleScale = strategicSizeScales.vehicleScale;

        new CaravanOffScreenTravelJob
        {
            vehicleScale = vehicleScale,
            tileEntries = tileEntries,
            loadedTileHeightFields = loadedTileHeightFieldQuery.ToComponentDataArray<TerrainTileHeightField>(state.WorldUpdateAllocator),
            settings = SystemAPI.GetSingleton<TravellingCaravanSettings>(),
            vehicleLibrary = vehicleLibrary,
            deltaTime = SystemAPI.Time.DeltaTime,
        }.ScheduleParallel();

        new CarryDriverOfSlidingWagonJob
        {
            localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(false),
        }.Schedule();
    }
}

// Seats the driver on the sliding wagon so he is not left behind; CaravanDriveSystem re-seats him when the wagon is seen again.
[BurstCompile]
[WithAll(typeof(CaravanSlidingUnseen))]
public partial struct CarryDriverOfSlidingWagonJob : IJobEntity
{
    public ComponentLookup<LocalTransform> localTransformLookup;

    private void Execute(Entity caravanEntity, in CaravanDriving caravanDriving, in TravellingCaravan travellingCaravan)
    {
        // A parked wagon's driver is out, a boarding one's is walking back: only a rolling wagon carries him.
        if (travellingCaravan.phase != TravellingCaravanPhase.Travelling) return;
        if (!localTransformLookup.HasComponent(caravanDriving.driver)) return;
        LocalTransform caravanTransform = localTransformLookup[caravanEntity];
        LocalTransform driverTransform = localTransformLookup[caravanDriving.driver];
        driverTransform.Position = caravanTransform.Position;
        driverTransform.Rotation = caravanTransform.Rotation;
        localTransformLookup[caravanDriving.driver] = driverTransform;
    }
}

[BurstCompile]
[WithPresent(typeof(CameraVisible), typeof(CaravanSlidingUnseen))]
public partial struct CaravanOffScreenTravelJob : IJobEntity
{
    private const float TileSizeMetres = 100f;

    [ReadOnly] public NativeArray<TerrainTileEntry> tileEntries;
    [ReadOnly] public NativeArray<TerrainTileHeightField> loadedTileHeightFields;
    public TravellingCaravanSettings settings;
    [ReadOnly] public BlobAssetReference<VehicleLibraryBlob> vehicleLibrary;
    public float deltaTime;
    public float vehicleScale;

    private void Execute(
        ref LocalTransform caravanTransform,
        ref TravellingCaravan travellingCaravan,
        ref CaravanRouteProgress routeProgress,
        ref CaravanDriveState driveState,
        in Vehicle vehicle,
        in DynamicBuffer<CaravanRouteWaypoint> routeWaypoints,
        EnabledRefRO<CameraVisible> cameraVisibleEnabled,
        EnabledRefRW<CaravanSlidingUnseen> caravanSlidingUnseenEnabled)
    {
        bool wasOnUnloadedTile = travellingCaravan.isOnUnloadedTile;
        travellingCaravan.isOnUnloadedTile = IsOnUnloadedTile(caravanTransform.Position);

        // Out of view and either standing or rolling freely: the real drive skips it, and with every wagon like this it need not run at all.
        bool isStandingStill = travellingCaravan.phase == TravellingCaravanPhase.Parked || travellingCaravan.phase == TravellingCaravanPhase.Boarding;
        bool isRollingFreely = travellingCaravan.phase == TravellingCaravanPhase.Travelling && routeProgress.avoidOffsetMetres == 0f;
        bool isLeftToThisSystem = !cameraVisibleEnabled.ValueRO && (isStandingStill || isRollingFreely);
        caravanSlidingUnseenEnabled.ValueRW = isLeftToThisSystem;
        bool isSlidingUnseen = isLeftToThisSystem && isRollingFreely && !travellingCaravan.isOnUnloadedTile;
        if (!travellingCaravan.isOnUnloadedTile && !isSlidingUnseen) return;

        if (travellingCaravan.isOnUnloadedTile)
        {
            // The height it stops at here is a guess: settle it again once the ground loads.
            travellingCaravan.needsGrounding = true;
            if (!wasOnUnloadedTile) driveState.forwardSpeed = 0f;
        }

        bool isRolling = travellingCaravan.phase == TravellingCaravanPhase.Travelling || travellingCaravan.phase == TravellingCaravanPhase.Fleeing;
        if (!isRolling || routeProgress.reachedEnd) return;

        NativeArray<CaravanRouteWaypoint> centreLineWaypoints = routeWaypoints.AsNativeArray();
        if (centreLineWaypoints.Length < 2)
        {
            routeProgress.reachedEnd = true;
            return;
        }

        NativeList<CaravanRouteWaypoint> laneWaypointList = new NativeList<CaravanRouteWaypoint>(centreLineWaypoints.Length, Allocator.Temp);
        CaravanRoadFollowMath.BuildLaneWaypoints(in centreLineWaypoints, travellingCaravan.laneOffsetMetres * vehicleScale, ref laneWaypointList);
        NativeArray<CaravanRouteWaypoint> waypoints = laneWaypointList.AsArray();

        int vehicleIndex = (int)vehicle.vehicleType;
        if (vehicleIndex <= 0 || vehicleIndex >= vehicleLibrary.Value.vehicles.Length) return;
        float metresToTravel = vehicleLibrary.Value.vehicles[vehicleIndex].moveSpeed * settings.cruiseSpeedFraction * deltaTime;

        float3 position = caravanTransform.Position;
        int waypointIndex = math.clamp(routeProgress.nextWaypointIndex, 0, waypoints.Length - 1);
        float3 travelDirection = math.rotate(caravanTransform.Rotation, new float3(0f, 0f, 1f));
        while (metresToTravel > 0f)
        {
            float3 waypoint = waypoints[waypointIndex].position;
            float2 toWaypoint = waypoint.xz - position.xz;
            float distanceToWaypoint = math.length(toWaypoint);
            if (distanceToWaypoint > 0.001f) travelDirection = new float3(toWaypoint.x, 0f, toWaypoint.y) / distanceToWaypoint;

            if (distanceToWaypoint > metresToTravel)
            {
                position.xz += travelDirection.xz * metresToTravel;
                break;
            }

            position.xz = waypoint.xz;
            metresToTravel -= distanceToWaypoint;
            if (waypointIndex >= waypoints.Length - 1)
            {
                routeProgress.reachedEnd = true;
                break;
            }
            waypointIndex++;
        }

        routeProgress.nextWaypointIndex = waypointIndex;
        if (isSlidingUnseen)
        {
            // Keep the cruising speed so the real drive does not restart from a standstill when it is seen again.
            driveState.forwardSpeed = vehicleLibrary.Value.vehicles[vehicleIndex].moveSpeed * settings.cruiseSpeedFraction;
            if (TerrainHeightSampler.TrySampleGroundHeight(in loadedTileHeightFields, position, out float groundHeight)) position.y = groundHeight;
        }
        caravanTransform.Position = position;
        float headingDegrees = CaravanDriveMath.HeadingDegrees(travelDirection);
        caravanTransform.Rotation = quaternion.RotateY(math.radians(headingDegrees));
        // The real drive resumes from this heading, not the one it had when it left the loaded world.
        driveState.headingDegrees = headingDegrees;
        driveState.headingTurnVelocity = 0f;
    }

    // A tile with no entry is not a streamed tile at all (a scene without terrain tiles): the wagon drives normally there.
    private bool IsOnUnloadedTile(float3 position)
    {
        int2 tileCoordinate = TerrainNavWindowMath.TileCoordinateOf(position, TileSizeMetres);
        for (int tileIndex = 0; tileIndex < tileEntries.Length; tileIndex++)
        {
            if (!tileEntries[tileIndex].coordinate.Equals(tileCoordinate)) continue;
            return tileEntries[tileIndex].state != TerrainTileState.Loaded;
        }
        return false;
    }
}
