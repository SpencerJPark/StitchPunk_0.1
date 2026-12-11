using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Sharing the road (TravellingCaravans_System.md NC-D2): a wagon brakes for the people and vehicles in front of it, and
// after waiting long enough goes round whatever has not moved. A driver whose side attacks the person in the way does
// not brake for them. It only shortens or zeroes the steer CaravanRoadFollowSystem wrote this frame.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup))]
[UpdateAfter(typeof(CaravanRoadFollowSystem))]
public partial struct CaravanYieldSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravan>();
        state.RequireForUpdate<TravellingCaravanSettings>();
        state.RequireForUpdate<VehicleLibrary>();
        state.RequireForUpdate<PhysicsWorldSingleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        BlobAssetReference<VehicleLibraryBlob> vehicleLibrary = SystemAPI.GetSingleton<VehicleLibrary>().library;
        if (!vehicleLibrary.IsCreated) return;

        float vehicleScale = 1f;
        if (SystemAPI.TryGetSingleton<StrategicSizeScales>(out StrategicSizeScales sizeScales)) vehicleScale = sizeScales.vehicleScale;

        new CaravanYieldJob
        {
            vehicleScale = vehicleScale,
            travellingCaravanLookup = SystemAPI.GetComponentLookup<TravellingCaravan>(true),
            localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld,
            settings = SystemAPI.GetSingleton<TravellingCaravanSettings>(),
            vehicleLibrary = vehicleLibrary,
            deltaTime = SystemAPI.Time.DeltaTime,
            crewMemberLookup = SystemAPI.GetComponentLookup<CaravanCrewMember>(true),
            factionLookup = SystemAPI.GetComponentLookup<Faction>(true),
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            itemLookup = SystemAPI.GetComponentLookup<Item>(true),
            attackFactionLookup = SystemAPI.GetBufferLookup<AttackFaction>(true),
        }.ScheduleParallel();
    }
}

[BurstCompile]
[WithAll(typeof(CaravanDriving))]
[WithNone(typeof(CaravanSlidingUnseen))]
public partial struct CaravanYieldJob : IJobEntity
{
    // TagManager layers "Units" and "Structures": people, and vehicles and buildings.
    private const uint UnitsLayerMask = 1u << 6;
    private const uint StructuresLayerMask = 1u << 7;
    // Stops with this much road between its bumper and whatever it stopped for.
    private const float StopGapMetres = 2.5f;
    private const float MinimumLookaheadMetres = 5f;
    private const float StandingSpeed = 0.2f;
    private const float PivotCrawlSpeedFraction = 0.03f;
    // Anything flatter than this is ground under the cast, not something in the way.
    private const float ObstacleNormalMaxY = 0.6f;
    private const float GoRoundProbeDegrees = 35f;
    private const float GoRoundProbeMetres = 12f;
    private const float GoRoundSeconds = 7f;
    private const float GoRoundClearanceMetres = 3f;
    // A cart stopped against something can only pivot, slowly: it keeps to the side it chose this many times longer
    // than it waited before trying the other, or it swings back and forth and never gets clear.
    private const float SwitchSidesAfterWaits = 3f;
    private const float OncomingDotMax = -0.5f;

    [ReadOnly] public CollisionWorld collisionWorld;
    public TravellingCaravanSettings settings;
    [ReadOnly] public BlobAssetReference<VehicleLibraryBlob> vehicleLibrary;
    public float deltaTime;
    public float vehicleScale;
    [ReadOnly] public ComponentLookup<TravellingCaravan> travellingCaravanLookup;
    [ReadOnly] public ComponentLookup<LocalTransform> localTransformLookup;
    [ReadOnly] public ComponentLookup<CaravanCrewMember> crewMemberLookup;
    [ReadOnly] public ComponentLookup<Faction> factionLookup;
    [ReadOnly] public ComponentLookup<Dead> deadLookup;
    [ReadOnly] public ComponentLookup<Item> itemLookup;
    [ReadOnly] public BufferLookup<AttackFaction> attackFactionLookup;

    private void Execute(
        Entity caravanEntity,
        in LocalTransform caravanTransform,
        in Vehicle vehicle,
        in CaravanDriveState driveState,
        in CaravanDriving caravanDriving,
        in TravellingCaravan travellingCaravan,
        ref CaravanRouteProgress routeProgress,
        ref CaravanAutoSteer autoSteer)
    {
        float wantedSpeedFraction = math.length(autoSteer.steer);
        if (wantedSpeedFraction < 0.01f || travellingCaravan.isOnUnloadedTile)
        {
            routeProgress.blockedSeconds = 0f;
            return;
        }

        int vehicleIndex = (int)vehicle.vehicleType;
        if (vehicleIndex <= 0 || vehicleIndex >= vehicleLibrary.Value.vehicles.Length) return;
        ref VehicleProfileBlob profile = ref vehicleLibrary.Value.vehicles[vehicleIndex];

        float2 steerDirection = autoSteer.steer / wantedSpeedFraction;
        float lookaheadMetres = math.max(MinimumLookaheadMetres,
            CaravanRoadFollowMath.StoppingDistanceMetres(driveState.forwardSpeed, profile.forwardDeceleration) + StopGapMetres
            + driveState.forwardSpeed * settings.brakeLookaheadSeconds * 0.5f);

        NativeList<ColliderCastHit> castHits = new NativeList<ColliderCastHit>(16, Allocator.Temp);
        float clearMetres = ClearMetresAhead(ref castHits, caravanEntity, caravanDriving.driver, in caravanTransform, ref profile,
            steerDirection, lookaheadMetres);

        float allowedSpeed = math.sqrt(2f * math.max(profile.forwardDeceleration, 0.01f) * math.max(0f, clearMetres - StopGapMetres));
        float allowedSpeedFraction = profile.moveSpeed > 0f ? allowedSpeed / profile.moveSpeed : 0f;
        bool stoppedForSomething = clearMetres < lookaheadMetres && allowedSpeedFraction < 0.05f;
        if (clearMetres < lookaheadMetres && allowedSpeedFraction < wantedSpeedFraction)
        {
            // Going round: a stopped cart still needs the stick held to pivot, so it keeps the direction at a crawl.
            float slowestFraction = routeProgress.avoidOffsetMetres != 0f ? PivotCrawlSpeedFraction : 0f;
            autoSteer.steer = steerDirection * math.max(slowestFraction, stoppedForSomething ? 0f : allowedSpeedFraction);
        }

        // Stopped by the yield above, or stopped dead by a wall in CaravanDriveSystem while still wanting to go.
        bool isBlocked = stoppedForSomething || math.abs(driveState.forwardSpeed) < StandingSpeed;
        routeProgress.blockedSeconds = isBlocked ? routeProgress.blockedSeconds + deltaTime : math.max(0f, routeProgress.blockedSeconds - deltaTime * 2f);

        if (routeProgress.avoidOffsetMetres != 0f && !isBlocked)
        {
            routeProgress.avoidSecondsLeft -= deltaTime;
            if (routeProgress.avoidSecondsLeft <= 0f) routeProgress.avoidOffsetMetres = 0f;
        }

        bool isAlreadyGoingRound = routeProgress.avoidOffsetMetres != 0f;
        float waitSeconds = settings.blockedSecondsBeforeGoingRound * (isAlreadyGoingRound ? SwitchSidesAfterWaits : 1f);
        if (routeProgress.blockedSeconds >= waitSeconds)
        {
            // Out to the right first: it drives on the left, so the right is the middle of the road. Blocked again
            // while already going round means that side was no good either: try the other.
            // Capped at the other lane: going round never means the verge.
            float goRoundMetres = math.min(profile.halfWidth * 2f + GoRoundClearanceMetres,
                2f * travellingCaravan.laneOffsetMetres * vehicleScale);
            float sideSign = 1f;
            if (isAlreadyGoingRound)
            {
                sideSign = -math.sign(routeProgress.avoidOffsetMetres);
            }
            else
            {
                float clearToTheRight = ClearMetresAhead(ref castHits, caravanEntity, caravanDriving.driver, in caravanTransform, ref profile,
                    Rotated(steerDirection, -GoRoundProbeDegrees), GoRoundProbeMetres);
                float clearToTheLeft = ClearMetresAhead(ref castHits, caravanEntity, caravanDriving.driver, in caravanTransform, ref profile,
                    Rotated(steerDirection, GoRoundProbeDegrees), GoRoundProbeMetres);
                if (clearToTheLeft > clearToTheRight) sideSign = -1f;
            }
            routeProgress.avoidOffsetMetres = sideSign * goRoundMetres;
            routeProgress.avoidSecondsLeft = GoRoundSeconds;
            routeProgress.blockedSeconds = 0f;
        }
        castHits.Dispose();
    }

    // Positive degrees turn to the left (counter-clockwise seen from above, x east and z north).
    private static float2 Rotated(float2 direction, float degrees)
    {
        math.sincos(math.radians(degrees), out float sine, out float cosine);
        return new float2(direction.x * cosine - direction.y * sine, direction.x * sine + direction.y * cosine);
    }

    // How far the front bumper can travel along the direction before it meets a person or a vehicle it should stop for.
    private float ClearMetresAhead(ref NativeList<ColliderCastHit> castHits, Entity caravanEntity, Entity driverEntity,
        in LocalTransform caravanTransform, ref VehicleProfileBlob profile, float2 direction, float lookaheadMetres)
    {
        float3 ownForward = math.forward(caravanTransform.Rotation);
        float bumperRadius = profile.halfWidth * 0.9f;
        float3 bumperCentre = caravanTransform.Position + math.rotate(caravanTransform.Rotation,
            new float3(0f, profile.bumperGroundClearance + profile.halfWidth, profile.frontBumperLocalZ - profile.halfWidth));
        CollisionFilter obstacleFilter = new CollisionFilter
        {
            BelongsTo = ~0u,
            CollidesWith = UnitsLayerMask | StructuresLayerMask,
        };

        castHits.Clear();
        collisionWorld.SphereCastAll(bumperCentre, bumperRadius, new float3(direction.x, 0f, direction.y), lookaheadMetres,
            ref castHits, obstacleFilter, QueryInteraction.IgnoreTriggers);

        float clearMetres = lookaheadMetres;
        for (int hitIndex = 0; hitIndex < castHits.Length; hitIndex++)
        {
            ColliderCastHit castHit = castHits[hitIndex];
            Entity hitEntity = castHit.Entity;
            if (hitEntity == caravanEntity || hitEntity == driverEntity) continue;
            if (castHit.SurfaceNormal.y > ObstacleNormalMaxY) continue;
            if (itemLookup.HasComponent(hitEntity)) continue;
            if (crewMemberLookup.HasComponent(hitEntity) && crewMemberLookup[hitEntity].caravan == caravanEntity) continue;
            if (deadLookup.HasComponent(hitEntity) && deadLookup.IsComponentEnabled(hitEntity)) continue;
            if (DriverIsHostileTo(driverEntity, hitEntity)) continue;
            // On a bend the straight cast clips the oncoming lane; that wagon passes cleanly, so do not brake for it.
            if (travellingCaravanLookup.HasComponent(hitEntity) && localTransformLookup.HasComponent(hitEntity)
                && math.dot(math.forward(localTransformLookup[hitEntity].Rotation), ownForward) < OncomingDotMax) continue;
            clearMetres = math.min(clearMetres, castHit.Fraction * lookaheadMetres);
        }
        return clearMetres;
    }

    private bool DriverIsHostileTo(Entity driverEntity, Entity otherEntity)
    {
        if (!factionLookup.HasComponent(otherEntity) || !attackFactionLookup.HasBuffer(driverEntity)) return false;
        FactionType otherFaction = factionLookup[otherEntity].factionType;
        DynamicBuffer<AttackFaction> attackFactions = attackFactionLookup[driverEntity];
        for (int attackIndex = 0; attackIndex < attackFactions.Length; attackIndex++)
        {
            if (attackFactions[attackIndex].faction == otherFaction) return true;
        }
        return false;
    }
}
