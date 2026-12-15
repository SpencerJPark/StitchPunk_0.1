using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Decides where each NPC caravan goes next and when it leaves (TravellingCaravans_System.md): a parked wagon whose
// stay is over reserves a bay in another stop zone and routes to it over the road graph; a wagon that has reached
// its bay parks. An enabled CaravanItineraryOverride replaces the next-zone pick once. At dusk a wagon on the road turns for the nearest camp.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup))]
[UpdateAfter(typeof(CaravanCrewSystem))]
public partial struct CaravanItinerarySystem : ISystem
{
    private const double RetrySeconds = 30.0;
    private const float ParkedSpeed = 0.3f;
    // The wagon lines up with the bay from this far behind it.
    private const float BayApproachMetres = 10f;
    // Road left out at each end of a leg, so the wagon pulls out of and into a bay at a shallow angle.
    private const float PullOutMetres = 12f;
    private const float PullInMetres = 20f;
    // A wagon placed this close to a bay at the start of the world is standing in it.
    private const float StartsInBayWithinMetres = 4f;
    private const float FirstDepartureStaggerSeconds = 20f;

    internal struct StopZoneRow
    {
        public Entity zone;
        public CaravanStopZone settings;
        public float3 position;
    }

    private struct DrivingChange
    {
        public Entity caravan;
        public bool startDriving;
        public Entity driver;
        public float headingDegrees;
    }

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravan>();
        state.RequireForUpdate<TravellingCaravanSettings>();
        state.RequireForUpdate<WorldClock>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        WorldClock clock = SystemAPI.GetSingleton<WorldClock>();
        TravellingCaravanSettings settings = SystemAPI.GetSingleton<TravellingCaravanSettings>();
        double nowWorldSeconds = clock.totalWorldSeconds;
        bool isNight = clock.timeOfDay01 >= settings.campHourStart01 || clock.timeOfDay01 < settings.campHourEnd01;
        int dayKey = clock.weekNumber * 7 + clock.dayOfWeek;

        bool hasRoadGraph = SystemAPI.TryGetSingleton(out RoadGraphSingleton roadGraphSingleton) && roadGraphSingleton.graph.IsCreated;

        NativeList<StopZoneRow> stopZones = new NativeList<StopZoneRow>(16, Allocator.Temp);
        foreach ((RefRO<CaravanStopZone> stopZone, RefRO<LocalTransform> zoneTransform, Entity zoneEntity)
                 in SystemAPI.Query<RefRO<CaravanStopZone>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            stopZones.Add(new StopZoneRow { zone = zoneEntity, settings = stopZone.ValueRO, position = zoneTransform.ValueRO.Position });
        }

        // Only this system writes bays, so the lookup waits for no job.
        BufferLookup<CaravanStopBay> bayLookup = SystemAPI.GetBufferLookup<CaravanStopBay>(false);
        ComponentLookup<CaravanItineraryOverride> itineraryOverrideLookup = SystemAPI.GetComponentLookup<CaravanItineraryOverride>(false);
        NativeList<DrivingChange> drivingChanges = new NativeList<DrivingChange>(4, Allocator.Temp);
        NativeList<float3> routePoints = new NativeList<float3>(256, Allocator.Temp);

        foreach ((RefRW<TravellingCaravan> travellingCaravan, RefRW<CaravanRouteProgress> routeProgress,
                     DynamicBuffer<CaravanRouteWaypoint> routeWaypoints, DynamicBuffer<CaravanCrewSlot> crewSlots,
                     RefRO<LocalTransform> caravanTransform, RefRO<CaravanDriveState> driveState, Entity caravanEntity)
                 in SystemAPI.Query<RefRW<TravellingCaravan>, RefRW<CaravanRouteProgress>, DynamicBuffer<CaravanRouteWaypoint>,
                         DynamicBuffer<CaravanCrewSlot>, RefRO<LocalTransform>, RefRO<CaravanDriveState>>()
                     .WithEntityAccess())
        {
            ref TravellingCaravan wagon = ref travellingCaravan.ValueRW;
            if (wagon.random.state == 0)
            {
                wagon.random = Random.CreateFromIndex((uint)caravanEntity.Index);
                wagon.stayUntilWorldSeconds = nowWorldSeconds + settings.firstDepartureDelaySeconds
                    + wagon.random.NextFloat(0f, FirstDepartureStaggerSeconds);
                ClaimBayUnderWagon(in stopZones, ref bayLookup, ref wagon, caravanEntity, caravanTransform.ValueRO.Position);
            }

            CountCrew(crewSlots, out int livingCrew, out int crewAboard, out Entity driverEntity);
            float3 caravanPosition = caravanTransform.ValueRO.Position;

            switch (wagon.phase)
            {
                case TravellingCaravanPhase.Parked:
                {
                    if (nowWorldSeconds < wagon.stayUntilWorldSeconds) break;
                    if (livingCrew == 0)
                    {
                        wagon.phase = TravellingCaravanPhase.Abandoned;
                        break;
                    }

                    int zoneRowIndex = -1;
                    bool isOverridden = false;
                    if (itineraryOverrideLookup.HasComponent(caravanEntity) && itineraryOverrideLookup.IsComponentEnabled(caravanEntity))
                    {
                        zoneRowIndex = RowIndexOfZone(in stopZones, itineraryOverrideLookup[caravanEntity].destinationZone);
                        if (zoneRowIndex >= 0 && stopZones[zoneRowIndex].zone == wagon.occupiedZone) zoneRowIndex = -1;
                        // A zone it cannot use is dropped; a stop zone that is merely full or unreachable is waited for.
                        if (zoneRowIndex >= 0) isOverridden = true;
                        else itineraryOverrideLookup.SetComponentEnabled(caravanEntity, false);
                    }
                    if (!isOverridden) zoneRowIndex = PickNextZone(in stopZones, ref bayLookup, ref wagon, caravanPosition, isNight);
                    if (zoneRowIndex < 0 || !TryPlanLeg(stopZones[zoneRowIndex], ref bayLookup, ref wagon, caravanEntity,
                            caravanPosition, hasRoadGraph, roadGraphSingleton, ref routePoints, out int roadPointCount))
                    {
                        wagon.stayUntilWorldSeconds = nowWorldSeconds + RetrySeconds;
                        break;
                    }

                    if (isOverridden) itineraryOverrideLookup.SetComponentEnabled(caravanEntity, false);
                    WriteRoute(routeWaypoints, in routePoints, roadPointCount);
                    routeProgress.ValueRW = default;
                    ReleaseBay(ref bayLookup, wagon.occupiedZone, wagon.occupiedBayIndex, caravanEntity);
                    wagon.occupiedZone = Entity.Null;
                    wagon.phase = TravellingCaravanPhase.Boarding;
                    wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                    break;
                }

                case TravellingCaravanPhase.Boarding:
                {
                    if (livingCrew == 0)
                    {
                        ReleaseBay(ref bayLookup, wagon.destinationZone, wagon.destinationBayIndex, caravanEntity);
                        wagon.destinationZone = Entity.Null;
                        wagon.phase = TravellingCaravanPhase.Abandoned;
                        break;
                    }
                    if (crewAboard < livingCrew || driverEntity == Entity.Null) break;

                    drivingChanges.Add(new DrivingChange
                    {
                        caravan = caravanEntity,
                        startDriving = true,
                        driver = driverEntity,
                        headingDegrees = CaravanDriveMath.HeadingDegrees(math.rotate(caravanTransform.ValueRO.Rotation, new float3(0f, 0f, 1f))),
                    });
                    wagon.phase = TravellingCaravanPhase.Travelling;
                    wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                    break;
                }

                case TravellingCaravanPhase.Travelling:
                {
                    if (routeProgress.ValueRO.reachedEnd && math.abs(driveState.ValueRO.forwardSpeed) < ParkedSpeed)
                    {
                        drivingChanges.Add(new DrivingChange { caravan = caravanEntity, startDriving = false });
                        wagon.occupiedZone = wagon.destinationZone;
                        wagon.occupiedBayIndex = wagon.destinationBayIndex;
                        wagon.stayUntilWorldSeconds = nowWorldSeconds
                            + StaySeconds(in stopZones, wagon.destinationZone, ref wagon.random, clock, settings, isNight);
                        wagon.destinationZone = Entity.Null;
                        wagon.phase = TravellingCaravanPhase.Parked;
                        wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                        break;
                    }

                    // Dusk on the road: turn for the nearest camp, once a night.
                    if (!isNight || wagon.lastCampRerouteDay == dayKey) break;
                    wagon.lastCampRerouteDay = dayKey;
                    if (KindOf(in stopZones, wagon.destinationZone) == CaravanStopZoneKind.Camp) break;

                    int campRowIndex = NearestZoneWithFreeBay(in stopZones, ref bayLookup, caravanPosition, true, wagon.destinationZone);
                    if (campRowIndex < 0) break;
                    Entity previousDestination = wagon.destinationZone;
                    int previousBayIndex = wagon.destinationBayIndex;
                    if (!TryPlanLeg(stopZones[campRowIndex], ref bayLookup, ref wagon, caravanEntity, caravanPosition,
                            hasRoadGraph, roadGraphSingleton, ref routePoints, out int campRoadPointCount))
                    {
                        wagon.destinationZone = previousDestination;
                        wagon.destinationBayIndex = previousBayIndex;
                        break;
                    }
                    ReleaseBay(ref bayLookup, previousDestination, previousBayIndex, caravanEntity);
                    WriteRoute(routeWaypoints, in routePoints, campRoadPointCount);
                    routeProgress.ValueRW = default;
                    break;
                }
            }
        }

        // Applied after the loop: the query above iterates the wagons these bits belong to.
        for (int changeIndex = 0; changeIndex < drivingChanges.Length; changeIndex++)
        {
            DrivingChange change = drivingChanges[changeIndex];
            SystemAPI.SetComponent(change.caravan, new CaravanDriving { driver = change.startDriving ? change.driver : Entity.Null });
            SystemAPI.SetComponentEnabled<CaravanDriving>(change.caravan, change.startDriving);
            SystemAPI.SetComponentEnabled<CaravanParked>(change.caravan, !change.startDriving);

            CaravanDriveState driveState = SystemAPI.GetComponent<CaravanDriveState>(change.caravan);
            driveState.forwardSpeed = 0f;
            driveState.headingTurnVelocity = 0f;
            driveState.yawRateDegrees = 0f;
            driveState.steerInput = 0f;
            // Start heading the way the body already faces, or the first frame would swing it toward world +Z.
            if (change.startDriving) driveState.headingDegrees = change.headingDegrees;
            SystemAPI.SetComponent(change.caravan, driveState);
        }

        stopZones.Dispose();
        drivingChanges.Dispose();
        routePoints.Dispose();
    }

    private static void CountCrew(DynamicBuffer<CaravanCrewSlot> crewSlots, out int livingCrew, out int crewAboard, out Entity driverEntity)
    {
        livingCrew = 0;
        crewAboard = 0;
        driverEntity = Entity.Null;
        for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
        {
            CaravanCrewSlot crewSlot = crewSlots[slotIndex];
            if (crewSlot.isDead) continue;
            livingCrew++;
            if (crewSlot.isAboard) crewAboard++;
            if (crewSlot.isDriver && crewSlot.isAboard) driverEntity = crewSlot.unit;
        }
    }

    // By day a random town or city; at night the nearest camp. Falls back to any zone with a free bay.
    private static int PickNextZone(in NativeList<StopZoneRow> stopZones, ref BufferLookup<CaravanStopBay> bayLookup,
        ref TravellingCaravan wagon, float3 caravanPosition, bool isNight)
    {
        if (isNight)
        {
            int campRowIndex = NearestZoneWithFreeBay(in stopZones, ref bayLookup, caravanPosition, true, wagon.occupiedZone);
            if (campRowIndex >= 0) return campRowIndex;
            return NearestZoneWithFreeBay(in stopZones, ref bayLookup, caravanPosition, false, wagon.occupiedZone);
        }

        int chosenRowIndex = -1;
        int candidatesSeen = 0;
        for (int pass = 0; pass < 2 && chosenRowIndex < 0; pass++)
        {
            bool townsAndCitiesOnly = pass == 0;
            for (int rowIndex = 0; rowIndex < stopZones.Length; rowIndex++)
            {
                StopZoneRow row = stopZones[rowIndex];
                if (row.zone == wagon.occupiedZone) continue;
                if (townsAndCitiesOnly && row.settings.kind == CaravanStopZoneKind.Camp) continue;
                if (FindFreeBay(ref bayLookup, row.zone) < 0) continue;
                candidatesSeen++;
                // Reservoir pick: every candidate ends up equally likely without a second list.
                if (wagon.random.NextInt(candidatesSeen) == 0) chosenRowIndex = rowIndex;
            }
        }
        return chosenRowIndex;
    }

    private static int NearestZoneWithFreeBay(in NativeList<StopZoneRow> stopZones, ref BufferLookup<CaravanStopBay> bayLookup,
        float3 fromPosition, bool campsOnly, Entity excludedZone)
    {
        int nearestRowIndex = -1;
        float nearestDistanceSquared = float.MaxValue;
        for (int rowIndex = 0; rowIndex < stopZones.Length; rowIndex++)
        {
            StopZoneRow row = stopZones[rowIndex];
            if (row.zone == excludedZone) continue;
            if (campsOnly && row.settings.kind != CaravanStopZoneKind.Camp) continue;
            if (FindFreeBay(ref bayLookup, row.zone) < 0) continue;
            float distanceSquared = math.distancesq(row.position.xz, fromPosition.xz);
            if (distanceSquared >= nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            nearestRowIndex = rowIndex;
        }
        return nearestRowIndex;
    }

    private static int FindFreeBay(ref BufferLookup<CaravanStopBay> bayLookup, Entity zone)
    {
        if (!bayLookup.HasBuffer(zone)) return -1;
        DynamicBuffer<CaravanStopBay> bays = bayLookup[zone];
        for (int bayIndex = 0; bayIndex < bays.Length; bayIndex++)
        {
            if (bays[bayIndex].occupant == Entity.Null) return bayIndex;
        }
        return -1;
    }

    private static void ClaimBayUnderWagon(in NativeList<StopZoneRow> stopZones, ref BufferLookup<CaravanStopBay> bayLookup,
        ref TravellingCaravan wagon, Entity caravanEntity, float3 caravanPosition)
    {
        for (int rowIndex = 0; rowIndex < stopZones.Length; rowIndex++)
        {
            DynamicBuffer<CaravanStopBay> bays = bayLookup[stopZones[rowIndex].zone];
            for (int bayIndex = 0; bayIndex < bays.Length; bayIndex++)
            {
                CaravanStopBay bay = bays[bayIndex];
                if (bay.occupant != Entity.Null || math.distance(bay.position.xz, caravanPosition.xz) > StartsInBayWithinMetres) continue;
                bay.occupant = caravanEntity;
                bays[bayIndex] = bay;
                wagon.occupiedZone = stopZones[rowIndex].zone;
                wagon.occupiedBayIndex = bayIndex;
                return;
            }
        }
    }

    private static void ReleaseBay(ref BufferLookup<CaravanStopBay> bayLookup, Entity zone, int bayIndex, Entity caravanEntity)
    {
        if (zone == Entity.Null || !bayLookup.HasBuffer(zone)) return;
        DynamicBuffer<CaravanStopBay> bays = bayLookup[zone];
        if (bayIndex < 0 || bayIndex >= bays.Length || bays[bayIndex].occupant != caravanEntity) return;
        CaravanStopBay bay = bays[bayIndex];
        bay.occupant = Entity.Null;
        bays[bayIndex] = bay;
    }

    // Reserves a bay in the zone and fills routePoints with the way there. On failure nothing is reserved.
    internal static bool TryPlanLeg(StopZoneRow destination, ref BufferLookup<CaravanStopBay> bayLookup, ref TravellingCaravan wagon,
        Entity caravanEntity, float3 caravanPosition, bool hasRoadGraph, RoadGraphSingleton roadGraphSingleton,
        ref NativeList<float3> routePoints, out int roadPointCount)
    {
        roadPointCount = 0;
        int bayIndex = FindFreeBay(ref bayLookup, destination.zone);
        if (bayIndex < 0) return false;
        DynamicBuffer<CaravanStopBay> bays = bayLookup[destination.zone];
        CaravanStopBay bay = bays[bayIndex];

        routePoints.Clear();
        if (hasRoadGraph)
        {
            if (!RoadGraphQuery.TryFindRoute(ref roadGraphSingleton.graph.Value, in caravanPosition, in bay.position, ref routePoints))
                return false;
            CaravanRoadFollowMath.TrimRouteStart(ref routePoints, PullOutMetres);
            CaravanRoadFollowMath.TrimRouteEnd(ref routePoints, PullInMetres);
            roadPointCount = routePoints.Length;
        }
        else
        {
            // A scene with no roads baked: drive straight there.
            routePoints.Add(caravanPosition);
        }

        // A bay is entered from whichever end the road brings the wagon to: it parks facing the way it was travelling.
        float3 bayForward = CaravanDriveMath.HeadingDirection(bay.headingDegrees);
        float3 arrivalDirection = routePoints.Length >= 2
            ? routePoints[routePoints.Length - 1] - routePoints[routePoints.Length - 2]
            : bay.position - routePoints[routePoints.Length - 1];
        if (math.dot(arrivalDirection.xz, bayForward.xz) < 0f) bayForward = -bayForward;
        routePoints.Add(bay.position - bayForward * BayApproachMetres);
        routePoints.Add(bay.position);

        bay.occupant = caravanEntity;
        bays[bayIndex] = bay;
        wagon.destinationZone = destination.zone;
        wagon.destinationBayIndex = bayIndex;
        return true;
    }

    internal static void WriteRoute(DynamicBuffer<CaravanRouteWaypoint> routeWaypoints, in NativeList<float3> routePoints, int roadPointCount)
    {
        routeWaypoints.Clear();
        for (int pointIndex = 0; pointIndex < routePoints.Length; pointIndex++)
        {
            routeWaypoints.Add(new CaravanRouteWaypoint { position = routePoints[pointIndex], isOnRoad = pointIndex < roadPointCount });
        }
    }

    private static int RowIndexOfZone(in NativeList<StopZoneRow> stopZones, Entity zone)
    {
        for (int rowIndex = 0; rowIndex < stopZones.Length; rowIndex++)
        {
            if (stopZones[rowIndex].zone == zone) return rowIndex;
        }
        return -1;
    }

    private static CaravanStopZoneKind KindOf(in NativeList<StopZoneRow> stopZones, Entity zone)
    {
        for (int rowIndex = 0; rowIndex < stopZones.Length; rowIndex++)
        {
            if (stopZones[rowIndex].zone == zone) return stopZones[rowIndex].settings.kind;
        }
        return CaravanStopZoneKind.TownParking;
    }

    // A camp reached at night is kept until morning; any other stop lasts the zone's own stay range.
    private static double StaySeconds(in NativeList<StopZoneRow> stopZones, Entity zone, ref Random random, WorldClock clock,
        TravellingCaravanSettings settings, bool isNight)
    {
        float secondsPerHour = clock.secondsPerDay / 24f;
        for (int rowIndex = 0; rowIndex < stopZones.Length; rowIndex++)
        {
            if (stopZones[rowIndex].zone != zone) continue;
            CaravanStopZone zoneSettings = stopZones[rowIndex].settings;
            if (isNight && zoneSettings.kind == CaravanStopZoneKind.Camp)
            {
                float dayFractionUntilMorning = math.frac(settings.campHourEnd01 - clock.timeOfDay01 + 1f);
                return dayFractionUntilMorning * clock.secondsPerDay;
            }
            float stayHours = random.NextFloat(zoneSettings.minimumStayHours, math.max(zoneSettings.minimumStayHours, zoneSettings.maximumStayHours));
            return stayHours * secondsPerHour;
        }
        return secondsPerHour;
    }
}
