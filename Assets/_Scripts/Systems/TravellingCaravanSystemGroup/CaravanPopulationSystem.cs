using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Keeps the number of living NPC wagons inside the owner's 5 to 10 band (TravellingCaravans_System.md section 0 answer 6):
// refills out of the player's sight from per-kind templates, retires old wrecks and any surplus, always unseen.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup), OrderFirst = true)]
[UpdateBefore(typeof(CaravanCrewSystem))]
public partial struct CaravanPopulationSystem : ISystem
{
    const int CrewKindCount = 3;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravanSettings>();
        state.RequireForUpdate<WorldClock>();

        Entity stateEntity = state.EntityManager.CreateEntity();
        state.EntityManager.AddComponentData(stateEntity, new CaravanPopulationState { random = Random.CreateFromIndex(1) });
        state.EntityManager.AddBuffer<CaravanWagonTemplate>(stateEntity);
    }

    // Not Burst: EntityManager.CreateEntityQuery takes a params array, and this runs once every two seconds.
    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity stateEntity = SystemAPI.GetSingletonEntity<CaravanPopulationState>();
        CaravanPopulationState population = entityManager.GetComponentData<CaravanPopulationState>(stateEntity);

        if (population.templatesTaken == 0)
        {
            if (!TakeTemplates(entityManager, stateEntity))
                return;
            population.templatesTaken = 1;
        }

        population.secondsUntilNextCheck -= SystemAPI.Time.DeltaTime;
        if (population.secondsUntilNextCheck > 0f)
        {
            entityManager.SetComponentData(stateEntity, population);
            return;
        }
        population.secondsUntilNextCheck = ConstGameData.Caravan.POPULATION_CHECK_INTERVAL_SECONDS;

        TravellingCaravanSettings settings = SystemAPI.GetSingleton<TravellingCaravanSettings>();
        WorldClock worldClock = SystemAPI.GetSingleton<WorldClock>();

        bool hasPlayer = SystemAPI.TryGetSingletonEntity<Player>(out Entity playerEntity);
        float3 playerPosition = hasPlayer ? entityManager.GetComponentData<LocalTransform>(playerEntity).Position : float3.zero;

        ClearDanglingBays(entityManager);
        RetireWrecks(entityManager, worldClock, hasPlayer, playerPosition);

        NativeArray<CaravanWagonTemplate> templates = entityManager.GetBuffer<CaravanWagonTemplate>(stateEntity, true).ToNativeArray(Allocator.Temp);
        NativeArray<int> liveByKind = new NativeArray<int>(CrewKindCount, Allocator.Temp);
        int livingCount = CountLiving(entityManager, liveByKind);

        if (livingCount < settings.minimumWagonCount && templates.Length > 0)
            livingCount = Refill(entityManager, ref population, templates, liveByKind, livingCount, settings.minimumWagonCount, hasPlayer, playerPosition);

        if (livingCount > settings.maximumWagonCount)
            RetireOneSurplus(entityManager, hasPlayer, playerPosition);

        templates.Dispose();
        liveByKind.Dispose();
        entityManager.SetComponentData(stateEntity, population);
    }

    // False when there are no wagons yet, so the next frame tries again.
    static bool TakeTemplates(EntityManager entityManager, Entity stateEntity)
    {
        EntityQuery wagonQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TravellingCaravan>());
        NativeArray<Entity> wagons = wagonQuery.ToEntityArray(Allocator.Temp);
        wagonQuery.Dispose();
        if (wagons.Length == 0)
        {
            wagons.Dispose();
            return false;
        }

        NativeArray<int> pristineByKind = new NativeArray<int>(CrewKindCount, Allocator.Temp);
        NativeArray<Entity> firstByKind = new NativeArray<Entity>(CrewKindCount, Allocator.Temp);
        for (int wagonIndex = 0; wagonIndex < wagons.Length; wagonIndex++)
        {
            Entity wagon = wagons[wagonIndex];
            TravellingCaravan caravan = entityManager.GetComponentData<TravellingCaravan>(wagon);
            if (caravan.random.state != 0 || !HasNoCrewBodies(entityManager, wagon))
                continue;

            int kindIndex = (int)caravan.crewKind;
            if (kindIndex < 0 || kindIndex >= CrewKindCount)
                continue;
            if (pristineByKind[kindIndex] == 0)
                firstByKind[kindIndex] = wagon;
            pristineByKind[kindIndex]++;
        }

        NativeList<CaravanWagonTemplate> taken = new NativeList<CaravanWagonTemplate>(CrewKindCount, Allocator.Temp);
        for (int kindIndex = 0; kindIndex < CrewKindCount; kindIndex++)
        {
            if (pristineByKind[kindIndex] == 0)
                continue;

            Entity copy = entityManager.Instantiate(firstByKind[kindIndex]);
            if (entityManager.HasBuffer<LinkedEntityGroup>(copy))
            {
                NativeArray<Entity> group = entityManager.GetBuffer<LinkedEntityGroup>(copy).Reinterpret<Entity>().ToNativeArray(Allocator.Temp);
                entityManager.AddComponent<Prefab>(group);
                group.Dispose();
            }
            else
            {
                entityManager.AddComponent<Prefab>(copy);
            }

            taken.Add(new CaravanWagonTemplate
            {
                wagonPrefab = copy,
                crewKind = (CaravanCrewKind)kindIndex,
                startingCount = pristineByKind[kindIndex],
            });
        }

        DynamicBuffer<CaravanWagonTemplate> templateBuffer = entityManager.GetBuffer<CaravanWagonTemplate>(stateEntity);
        for (int templateIndex = 0; templateIndex < taken.Length; templateIndex++)
            templateBuffer.Add(taken[templateIndex]);

        taken.Dispose();
        pristineByKind.Dispose();
        firstByKind.Dispose();
        wagons.Dispose();
        return true;
    }

    static bool HasNoCrewBodies(EntityManager entityManager, Entity wagon)
    {
        if (!entityManager.HasBuffer<CaravanCrewSlot>(wagon))
            return true;

        DynamicBuffer<CaravanCrewSlot> slots = entityManager.GetBuffer<CaravanCrewSlot>(wagon, true);
        for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
        {
            if (slots[slotIndex].unit != Entity.Null)
                return false;
        }
        return true;
    }

    // A wagon destroyed elsewhere would otherwise block its bay forever.
    static void ClearDanglingBays(EntityManager entityManager)
    {
        EntityQuery zoneQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CaravanStopBay>());
        NativeArray<Entity> zones = zoneQuery.ToEntityArray(Allocator.Temp);
        zoneQuery.Dispose();
        for (int zoneIndex = 0; zoneIndex < zones.Length; zoneIndex++)
        {
            DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zones[zoneIndex]);
            for (int bayIndex = 0; bayIndex < bays.Length; bayIndex++)
            {
                CaravanStopBay bay = bays[bayIndex];
                if (bay.occupant == Entity.Null || entityManager.Exists(bay.occupant))
                    continue;
                bay.occupant = Entity.Null;
                bays[bayIndex] = bay;
            }
        }
        zones.Dispose();
    }

    static bool IsUnseen(EntityManager entityManager, Entity wagon)
    {
        return !entityManager.HasComponent<CameraVisible>(wagon) || !entityManager.IsComponentEnabled<CameraVisible>(wagon);
    }

    static bool IsAwayFromPlayer(EntityManager entityManager, Entity wagon, bool hasPlayer, float3 playerPosition, out float distance)
    {
        distance = float.MaxValue;
        if (!hasPlayer)
            return true;
        distance = math.distance(entityManager.GetComponentData<LocalTransform>(wagon).Position.xz, playerPosition.xz);
        return distance >= ConstGameData.Caravan.POPULATION_AWAY_FROM_PLAYER_METRES;
    }

    static NativeArray<Entity> GatherWagons(EntityManager entityManager)
    {
        EntityQuery wagonQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TravellingCaravan>());
        NativeArray<Entity> wagons = wagonQuery.ToEntityArray(Allocator.Temp);
        wagonQuery.Dispose();
        return wagons;
    }

    static void RetireWrecks(EntityManager entityManager, WorldClock worldClock, bool hasPlayer, float3 playerPosition)
    {
        NativeArray<Entity> wagons = GatherWagons(entityManager);
        NativeList<Entity> doomed = new NativeList<Entity>(Allocator.Temp);
        for (int wagonIndex = 0; wagonIndex < wagons.Length; wagonIndex++)
        {
            Entity wagon = wagons[wagonIndex];
            TravellingCaravan caravan = entityManager.GetComponentData<TravellingCaravan>(wagon);
            if (caravan.phase != TravellingCaravanPhase.Abandoned)
                continue;
            if (caravan.phaseStartedWorldSeconds + ConstGameData.Caravan.POPULATION_WRECK_DAYS * worldClock.secondsPerDay >= worldClock.totalWorldSeconds)
                continue;
            if (!IsUnseen(entityManager, wagon) || !IsAwayFromPlayer(entityManager, wagon, hasPlayer, playerPosition, out float distance))
                continue;
            doomed.Add(wagon);
        }

        for (int doomedIndex = 0; doomedIndex < doomed.Length; doomedIndex++)
            CaravanPopulation.RetireWagon(entityManager, doomed[doomedIndex]);

        doomed.Dispose();
        wagons.Dispose();
    }

    static int CountLiving(EntityManager entityManager, NativeArray<int> liveByKind)
    {
        NativeArray<Entity> wagons = GatherWagons(entityManager);
        int livingCount = 0;
        for (int wagonIndex = 0; wagonIndex < wagons.Length; wagonIndex++)
        {
            TravellingCaravan caravan = entityManager.GetComponentData<TravellingCaravan>(wagons[wagonIndex]);
            if (caravan.phase == TravellingCaravanPhase.Abandoned)
                continue;
            livingCount++;
            int kindIndex = (int)caravan.crewKind;
            if (kindIndex >= 0 && kindIndex < CrewKindCount)
                liveByKind[kindIndex]++;
        }
        wagons.Dispose();
        return livingCount;
    }

    static int Refill(EntityManager entityManager, ref CaravanPopulationState population, NativeArray<CaravanWagonTemplate> templates,
        NativeArray<int> liveByKind, int livingCount, int minimumWagonCount, bool hasPlayer, float3 playerPosition)
    {
        EntityQuery zoneQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CaravanStopBay>());
        NativeArray<Entity> zones = zoneQuery.ToEntityArray(Allocator.Temp);
        zoneQuery.Dispose();

        NativeList<Entity> candidateZones = new NativeList<Entity>(Allocator.Temp);
        NativeList<int> candidateBays = new NativeList<int>(Allocator.Temp);
        for (int zoneIndex = 0; zoneIndex < zones.Length; zoneIndex++)
        {
            DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zones[zoneIndex], true);
            for (int bayIndex = 0; bayIndex < bays.Length; bayIndex++)
            {
                if (bays[bayIndex].occupant != Entity.Null)
                    continue;
                if (hasPlayer && math.distance(bays[bayIndex].position.xz, playerPosition.xz) < ConstGameData.Caravan.POPULATION_AWAY_FROM_PLAYER_METRES)
                    continue;
                candidateZones.Add(zones[zoneIndex]);
                candidateBays.Add(bayIndex);
            }
        }

        while (livingCount < minimumWagonCount && candidateZones.Length > 0)
        {
            int bestTemplateIndex = 0;
            int bestDeficit = int.MinValue;
            for (int templateIndex = 0; templateIndex < templates.Length; templateIndex++)
            {
                int kindIndex = math.clamp((int)templates[templateIndex].crewKind, 0, CrewKindCount - 1);
                int deficit = templates[templateIndex].startingCount - liveByKind[kindIndex];
                if (deficit > bestDeficit)
                {
                    bestDeficit = deficit;
                    bestTemplateIndex = templateIndex;
                }
            }

            int pick = population.random.NextInt(0, candidateZones.Length);
            Entity zone = candidateZones[pick];
            int pickedBayIndex = candidateBays[pick];
            candidateZones.RemoveAtSwapBack(pick);
            candidateBays.RemoveAtSwapBack(pick);

            CaravanStopBay pickedBay = entityManager.GetBuffer<CaravanStopBay>(zone, true)[pickedBayIndex];
            Entity wagon = CaravanPopulation.SpawnWagonFromTemplate(entityManager, templates[bestTemplateIndex].wagonPrefab,
                pickedBay.position, pickedBay.headingDegrees);

            DynamicBuffer<CaravanStopBay> zoneBays = entityManager.GetBuffer<CaravanStopBay>(zone);
            pickedBay.occupant = wagon;
            zoneBays[pickedBayIndex] = pickedBay;

            TravellingCaravan caravan = entityManager.GetComponentData<TravellingCaravan>(wagon);
            caravan.occupiedZone = zone;
            caravan.occupiedBayIndex = pickedBayIndex;
            entityManager.SetComponentData(wagon, caravan);

            liveByKind[math.clamp((int)templates[bestTemplateIndex].crewKind, 0, CrewKindCount - 1)]++;
            livingCount++;
        }

        candidateZones.Dispose();
        candidateBays.Dispose();
        zones.Dispose();
        return livingCount;
    }

    static void RetireOneSurplus(EntityManager entityManager, bool hasPlayer, float3 playerPosition)
    {
        NativeArray<Entity> wagons = GatherWagons(entityManager);
        Entity farthest = Entity.Null;
        float farthestDistance = -1f;
        for (int wagonIndex = 0; wagonIndex < wagons.Length; wagonIndex++)
        {
            Entity wagon = wagons[wagonIndex];
            TravellingCaravan caravan = entityManager.GetComponentData<TravellingCaravan>(wagon);
            if (caravan.phase != TravellingCaravanPhase.Parked || !IsUnseen(entityManager, wagon))
                continue;
            if (!IsAwayFromPlayer(entityManager, wagon, hasPlayer, playerPosition, out float distance))
                continue;
            if (distance > farthestDistance)
            {
                farthestDistance = distance;
                farthest = wagon;
            }
        }
        wagons.Dispose();

        if (farthest != Entity.Null)
            CaravanPopulation.RetireWagon(entityManager, farthest);
    }
}
