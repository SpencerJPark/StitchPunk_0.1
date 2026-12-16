using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// After PersistentLoadSystem has patched the Player snapshot, rebuilds the live wagons from it (IPersist holds no buffers or
// entities, so wagons come from a fixed list and stop zones are found again by position). A save sets hasData too, so a
// snapshot that already matches the live wagons is skipped.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(PersistentLoadSystem))]
[UpdateAfter(typeof(MomentSnapshotCommitSystem))]
public partial struct TravellingCaravanLoadSyncSystem : ISystem
{
    private const float MatchDistanceSquared = 0.05f * 0.05f;
    private const float ZoneMatchDistanceSquared = 1f;

    // Built here, not where it is used: Entities warns when a lookup is created during OnUpdate.
    private BufferLookup<CaravanStopBay> stopBayLookup;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        stopBayLookup = state.GetBufferLookup<CaravanStopBay>(false);
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        if (!entityManager.HasComponent<TravellingCaravanSnapshot>(playerEntity))
            return;

        TravellingCaravanSnapshot snapshot = entityManager.GetComponentData<TravellingCaravanSnapshot>(playerEntity);
        if (snapshot.hasData == 0)
            return;

        snapshot.hasData = 0;
        entityManager.SetComponentData(playerEntity, snapshot);

        NativeList<Entity> wagons = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<TravellingCaravan> wagon, Entity wagonEntity) in SystemAPI.Query<RefRO<TravellingCaravan>>().WithEntityAccess())
            wagons.Add(wagonEntity);

        if (SnapshotMatchesLive(entityManager, snapshot, wagons))
        {
            RestoreCrewNames(ref state, entityManager, wagons);
            return;
        }
        RemoveCrewWhoLostTheirWagon(ref state, entityManager);

        NativeList<CaravanItinerarySystem.StopZoneRow> zoneRows = new NativeList<CaravanItinerarySystem.StopZoneRow>(Allocator.Temp);
        foreach ((RefRO<CaravanStopZone> zone, RefRO<LocalTransform> zoneTransform, Entity zoneEntity)
            in SystemAPI.Query<RefRO<CaravanStopZone>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            zoneRows.Add(new CaravanItinerarySystem.StopZoneRow { zone = zoneEntity, settings = zone.ValueRO, position = zoneTransform.ValueRO.Position });
        }

        for (int wagonIndex = wagons.Length - 1; wagonIndex >= snapshot.wagons.Length; wagonIndex--)
        {
            CaravanPopulation.RetireWagon(entityManager, wagons[wagonIndex]);
            wagons.RemoveAt(wagonIndex);
        }

        bool warnedNoTemplate = false;
        for (int entryIndex = wagons.Length; entryIndex < snapshot.wagons.Length; entryIndex++)
        {
            TravellingCaravanSnapshotEntry entry = snapshot.wagons[entryIndex];
            if (!CaravanPopulation.TryFindTemplate(entityManager, entry.crewKind, out Entity wagonPrefab))
            {
                if (!warnedNoTemplate)
                    Debug.LogWarning($"[CaravanLoad] No wagon template for crew kind {entry.crewKind}; those saved wagons were skipped.");
                warnedNoTemplate = true;
                continue;
            }

            float headingDegrees = CaravanDriveMath.HeadingDegrees(math.rotate(entry.rotation, new float3(0f, 0f, 1f)));
            wagons.Add(CaravanPopulation.SpawnWagonFromTemplate(entityManager, wagonPrefab, entry.position, headingDegrees));
        }

        double now = 0d;
        if (SystemAPI.TryGetSingleton(out WorldClock clock))
            now = clock.totalWorldSeconds;

        bool hasRoadGraph = SystemAPI.TryGetSingleton(out RoadGraphSingleton roadGraphSingleton) && roadGraphSingleton.graph.IsCreated;
        NativeList<float3> routePoints = new NativeList<float3>(Allocator.Temp);

        // Skipped entries (no template) leave the wagon list shorter than the snapshot, so it bounds the loop.
        for (int wagonIndex = 0; wagonIndex < wagons.Length; wagonIndex++)
            OverwriteWagon(ref state, entityManager, wagons[wagonIndex], snapshot.wagons[wagonIndex], zoneRows, now, hasRoadGraph, roadGraphSingleton, ref routePoints, ref stopBayLookup);
        RestoreCrewNames(ref state, entityManager, wagons);
    }

    // A load puts back every body in the save, but not its link to a scene object such as the wagon. The wagon spawns its own crew again.
    private void RemoveCrewWhoLostTheirWagon(ref SystemState state, EntityManager entityManager)
    {
        NativeList<Entity> strandedCrew = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<CaravanCrewMember> crewMember, Entity crewEntity) in SystemAPI.Query<RefRO<CaravanCrewMember>>()
                     .WithPresent<CaravanCrewMember>().WithDisabled<Dead>().WithEntityAccess())
        {
            if (!entityManager.HasComponent<TravellingCaravan>(crewMember.ValueRO.caravan)) strandedCrew.Add(crewEntity);
        }
        entityManager.DestroyEntity(strandedCrew.AsArray());
    }

    // A save from before people had names has none of these: their crews are named when they next step out.
    private void RestoreCrewNames(ref SystemState state, EntityManager entityManager, NativeList<Entity> wagons)
    {
        if (!SystemAPI.TryGetSingletonEntity<GameDataTag>(out Entity gameDataEntity) || !entityManager.HasComponent<CaravanNamesSnapshot>(gameDataEntity)) return;
        CaravanNamesSnapshot namesSnapshot = entityManager.GetComponentData<CaravanNamesSnapshot>(gameDataEntity);
        for (int wagonIndex = 0; wagonIndex < wagons.Length && wagonIndex < namesSnapshot.nameSeeds.Length; wagonIndex++)
        {
            TravellingCaravan wagon = entityManager.GetComponentData<TravellingCaravan>(wagons[wagonIndex]);
            wagon.nameSeed = namesSnapshot.nameSeeds[wagonIndex];
            entityManager.SetComponentData(wagons[wagonIndex], wagon);
        }
    }

    private static void OverwriteWagon(
        ref SystemState state, EntityManager entityManager, Entity wagonEntity, in TravellingCaravanSnapshotEntry entry,
        NativeList<CaravanItinerarySystem.StopZoneRow> zoneRows, double now, bool hasRoadGraph, RoadGraphSingleton roadGraphSingleton,
        ref NativeList<float3> routePoints, ref BufferLookup<CaravanStopBay> stopBayLookup)
    {
        TravellingCaravan wagon = entityManager.GetComponentData<TravellingCaravan>(wagonEntity);
        FreeBay(entityManager, wagonEntity, wagon.occupiedZone, wagon.occupiedBayIndex);
        FreeBay(entityManager, wagonEntity, wagon.destinationZone, wagon.destinationBayIndex);

        // Crew bodies go first: destroying them is structural, so no buffer is held across it.
        {
            DynamicBuffer<CaravanCrewSlot> oldSlots = entityManager.GetBuffer<CaravanCrewSlot>(wagonEntity);
            NativeArray<Entity> oldBodies = new NativeArray<Entity>(oldSlots.Length, Allocator.Temp);
            for (int slotIndex = 0; slotIndex < oldSlots.Length; slotIndex++)
                oldBodies[slotIndex] = oldSlots[slotIndex].unit;
            for (int bodyIndex = 0; bodyIndex < oldBodies.Length; bodyIndex++)
            {
                if (oldBodies[bodyIndex] != Entity.Null && entityManager.Exists(oldBodies[bodyIndex]))
                    entityManager.DestroyEntity(oldBodies[bodyIndex]);
            }
        }

        DynamicBuffer<CaravanCrewSlot> crewSlots = entityManager.GetBuffer<CaravanCrewSlot>(wagonEntity);
        int livingCount = math.min((int)entry.livingCrewCount, crewSlots.Length);
        for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
        {
            CaravanCrewSlot slot = crewSlots[slotIndex];
            slot.unit = Entity.Null;
            slot.isDead = slotIndex >= livingCount;
            slot.isAboard = false;
            slot.isWalkingToBoard = false;
            crewSlots[slotIndex] = slot;
        }

        LocalTransform wagonTransform = entityManager.GetComponentData<LocalTransform>(wagonEntity);
        wagonTransform.Position = entry.position;
        wagonTransform.Rotation = entry.rotation;
        entityManager.SetComponentData(wagonEntity, wagonTransform);

        if (entityManager.HasComponent<CaravanDriveState>(wagonEntity))
        {
            CaravanDriveState driveState = entityManager.GetComponentData<CaravanDriveState>(wagonEntity);
            driveState.forwardSpeed = 0f;
            driveState.headingDegrees = CaravanDriveMath.HeadingDegrees(math.rotate(entry.rotation, new float3(0f, 0f, 1f)));
            entityManager.SetComponentData(wagonEntity, driveState);
        }
        if (entityManager.HasComponent<CaravanParked>(wagonEntity))
            entityManager.SetComponentEnabled<CaravanParked>(wagonEntity, true);
        if (entityManager.HasComponent<CaravanDriving>(wagonEntity))
            entityManager.SetComponentEnabled<CaravanDriving>(wagonEntity, false);
        if (entityManager.HasComponent<CaravanSlidingUnseen>(wagonEntity))
            entityManager.SetComponentEnabled<CaravanSlidingUnseen>(wagonEntity, false);
        if (entityManager.HasComponent<CaravanRouteProgress>(wagonEntity))
            entityManager.SetComponentData(wagonEntity, default(CaravanRouteProgress));
        if (entityManager.HasComponent<CaravanAutoSteer>(wagonEntity))
            entityManager.SetComponentData(wagonEntity, default(CaravanAutoSteer));
        if (entityManager.HasComponent<Health>(wagonEntity))
        {
            Health health = entityManager.GetComponentData<Health>(wagonEntity);
            health.healthAmount = entry.healthAmount;
            entityManager.SetComponentData(wagonEntity, health);
        }

        DynamicBuffer<TradeGoods> cargoRows = entityManager.GetBuffer<TradeGoods>(wagonEntity);
        cargoRows.Clear();
        for (int cargoIndex = 0; cargoIndex < entry.cargo.Length; cargoIndex++)
            cargoRows.Add(entry.cargo[cargoIndex]);

        wagon.crewKind = entry.crewKind;
        wagon.crewUnitType = entry.crewUnitType;
        wagon.laneOffsetMetres = entry.laneOffsetMetres;
        wagon.lastSeenHealthAmount = entry.healthAmount;
        wagon.random.state = entry.randomState == 0u ? 1u : entry.randomState;
        wagon.needsGrounding = true;
        wagon.isOnUnloadedTile = false;
        wagon.hasArrivalHeading = false;
        wagon.occupiedZone = Entity.Null;
        wagon.destinationZone = Entity.Null;
        wagon.phaseStartedWorldSeconds = now;
        // A wagon loaded at a town stop must not restock for free.
        wagon.cargoRestockedForStopStartedWorldSeconds = now;

        bool hasRoute = entityManager.HasBuffer<CaravanRouteWaypoint>(wagonEntity);
        if (entry.phase == TravellingCaravanPhase.Parked || entry.phase == TravellingCaravanPhase.Abandoned)
        {
            wagon.phase = entry.phase;
            wagon.stayUntilWorldSeconds = now + entry.staySecondsLeft;
            if (entry.phase == TravellingCaravanPhase.Parked && entry.hasOccupiedZone != 0
                && TryResolveZone(zoneRows, entry.occupiedZonePosition, out CaravanItinerarySystem.StopZoneRow occupiedRow)
                && entityManager.HasBuffer<CaravanStopBay>(occupiedRow.zone))
            {
                DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(occupiedRow.zone);
                if (entry.occupiedBayIndex < bays.Length && (bays[entry.occupiedBayIndex].occupant == Entity.Null || bays[entry.occupiedBayIndex].occupant == wagonEntity))
                {
                    CaravanStopBay bay = bays[entry.occupiedBayIndex];
                    bay.occupant = wagonEntity;
                    bays[entry.occupiedBayIndex] = bay;
                    wagon.occupiedZone = occupiedRow.zone;
                    wagon.occupiedBayIndex = entry.occupiedBayIndex;
                }
            }
            if (hasRoute)
                entityManager.GetBuffer<CaravanRouteWaypoint>(wagonEntity).Clear();
        }
        else
        {
            bool planned = false;
            if (entry.hasDestinationZone != 0 && TryResolveZone(zoneRows, entry.destinationZonePosition, out CaravanItinerarySystem.StopZoneRow destinationRow))
            {
                // Updated here, not once per frame: this loop destroys old crew bodies, which invalidates the lookup.
                stopBayLookup.Update(ref state);
                routePoints.Clear();
                planned = CaravanItinerarySystem.TryPlanLeg(destinationRow, ref stopBayLookup, ref wagon, wagonEntity, entry.position, hasRoadGraph,
                    roadGraphSingleton, ref routePoints, out int roadPointCount);
                if (planned && hasRoute)
                    CaravanItinerarySystem.WriteRoute(entityManager.GetBuffer<CaravanRouteWaypoint>(wagonEntity), routePoints, roadPointCount);
            }

            if (planned)
            {
                wagon.phase = TravellingCaravanPhase.Boarding;
            }
            else
            {
                wagon.phase = TravellingCaravanPhase.Parked;
                wagon.stayUntilWorldSeconds = now;
                if (hasRoute)
                    entityManager.GetBuffer<CaravanRouteWaypoint>(wagonEntity).Clear();
            }
        }

        entityManager.SetComponentData(wagonEntity, wagon);
    }

    private static void FreeBay(EntityManager entityManager, Entity wagonEntity, Entity zoneEntity, int bayIndex)
    {
        if (zoneEntity == Entity.Null || !entityManager.Exists(zoneEntity) || !entityManager.HasBuffer<CaravanStopBay>(zoneEntity))
            return;

        DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zoneEntity);
        if (bayIndex < 0 || bayIndex >= bays.Length || bays[bayIndex].occupant != wagonEntity)
            return;

        CaravanStopBay bay = bays[bayIndex];
        bay.occupant = Entity.Null;
        bays[bayIndex] = bay;
    }

    private static bool TryResolveZone(NativeList<CaravanItinerarySystem.StopZoneRow> zoneRows, float3 savedPosition, out CaravanItinerarySystem.StopZoneRow row)
    {
        for (int rowIndex = 0; rowIndex < zoneRows.Length; rowIndex++)
        {
            float2 offset = zoneRows[rowIndex].position.xz - savedPosition.xz;
            if (math.lengthsq(offset) <= ZoneMatchDistanceSquared)
            {
                row = zoneRows[rowIndex];
                return true;
            }
        }

        row = default;
        return false;
    }

    private static bool SnapshotMatchesLive(EntityManager entityManager, in TravellingCaravanSnapshot snapshot, NativeList<Entity> wagons)
    {
        if (snapshot.wagons.Length != wagons.Length)
            return false;

        for (int entryIndex = 0; entryIndex < snapshot.wagons.Length; entryIndex++)
        {
            TravellingCaravanSnapshotEntry entry = snapshot.wagons[entryIndex];
            bool found = false;
            for (int wagonIndex = 0; wagonIndex < wagons.Length && !found; wagonIndex++)
            {
                float3 livePosition = entityManager.GetComponentData<LocalTransform>(wagons[wagonIndex]).Position;
                TravellingCaravanPhase livePhase = entityManager.GetComponentData<TravellingCaravan>(wagons[wagonIndex]).phase;
                found = livePhase == entry.phase && math.distancesq(livePosition, entry.position) <= MatchDistanceSquared
                    && LivingCrewCount(entityManager, wagons[wagonIndex]) == entry.livingCrewCount;
            }
            if (!found)
                return false;
        }

        return true;
    }

    // After a load the bodies are new ones, so even a wagon that has not moved has lost its crew. A destroyed body
    // still exists for a frame with only its cleanup components, so ask for one that is gone with it.
    private static int LivingCrewCount(EntityManager entityManager, Entity wagonEntity)
    {
        DynamicBuffer<CaravanCrewSlot> crewSlots = entityManager.GetBuffer<CaravanCrewSlot>(wagonEntity, true);
        int livingCount = 0;
        for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
        {
            CaravanCrewSlot crewSlot = crewSlots[slotIndex];
            if (!crewSlot.isDead && (crewSlot.unit == Entity.Null || entityManager.HasComponent<LocalTransform>(crewSlot.unit))) livingCount++;
        }
        return livingCount;
    }
}
