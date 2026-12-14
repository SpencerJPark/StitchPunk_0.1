using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Spawning and retiring whole wagons, shared by CaravanPopulationSystem and the save sync.
public static class CaravanPopulation
{
    public const float AwayFromPlayerMetres = 60f;

    // Template of that kind; falls back to the first template of any kind. False when no templates were taken.
    public static bool TryFindTemplate(EntityManager entityManager, CaravanCrewKind crewKind, out Entity wagonPrefab)
    {
        wagonPrefab = Entity.Null;
        EntityQuery query = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CaravanPopulationState>());
        if (query.IsEmpty)
        {
            query.Dispose();
            return false;
        }

        Entity stateEntity = query.GetSingletonEntity();
        query.Dispose();
        DynamicBuffer<CaravanWagonTemplate> templates = entityManager.GetBuffer<CaravanWagonTemplate>(stateEntity, true);
        if (templates.Length == 0)
            return false;

        wagonPrefab = templates[0].wagonPrefab;
        for (int templateIndex = 0; templateIndex < templates.Length; templateIndex++)
        {
            if (templates[templateIndex].crewKind == crewKind)
            {
                wagonPrefab = templates[templateIndex].wagonPrefab;
                break;
            }
        }
        return true;
    }

    // The drive turns the body back to its current heading, so a wagon with a CaravanDriveState gets that set too.
    public static Entity SpawnWagonFromTemplate(EntityManager entityManager, Entity wagonPrefab, float3 position, float headingDegrees)
    {
        Entity wagon = entityManager.Instantiate(wagonPrefab);
        LocalTransform wagonTransform = entityManager.GetComponentData<LocalTransform>(wagon);
        wagonTransform.Position = position;
        wagonTransform.Rotation = quaternion.LookRotationSafe(CaravanDriveMath.HeadingDirection(headingDegrees), math.up());
        entityManager.SetComponentData(wagon, wagonTransform);

        if (entityManager.HasComponent<CaravanDriveState>(wagon))
        {
            CaravanDriveState driveState = entityManager.GetComponentData<CaravanDriveState>(wagon);
            driveState.headingDegrees = headingDegrees;
            entityManager.SetComponentData(wagon, driveState);
        }
        return wagon;
    }

    public static void RetireWagon(EntityManager entityManager, Entity caravanEntity)
    {
        if (!entityManager.Exists(caravanEntity))
            return;

        if (entityManager.HasComponent<TravellingCaravan>(caravanEntity))
        {
            TravellingCaravan caravan = entityManager.GetComponentData<TravellingCaravan>(caravanEntity);
            ReleaseBay(entityManager, caravan.occupiedZone, caravan.occupiedBayIndex, caravanEntity);
            ReleaseBay(entityManager, caravan.destinationZone, caravan.destinationBayIndex, caravanEntity);
        }

        if (entityManager.HasBuffer<CaravanCrewSlot>(caravanEntity))
        {
            NativeArray<CaravanCrewSlot> slots = entityManager.GetBuffer<CaravanCrewSlot>(caravanEntity, true).ToNativeArray(Allocator.Temp);
            for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
            {
                Entity unit = slots[slotIndex].unit;
                if (unit != Entity.Null && entityManager.Exists(unit))
                    entityManager.DestroyEntity(unit);
            }
            slots.Dispose();
        }

        entityManager.DestroyEntity(caravanEntity);
    }

    static void ReleaseBay(EntityManager entityManager, Entity zoneEntity, int bayIndex, Entity caravanEntity)
    {
        if (zoneEntity == Entity.Null || !entityManager.Exists(zoneEntity) || !entityManager.HasBuffer<CaravanStopBay>(zoneEntity))
            return;

        DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zoneEntity);
        if (bayIndex < 0 || bayIndex >= bays.Length || bays[bayIndex].occupant != caravanEntity)
            return;

        CaravanStopBay bay = bays[bayIndex];
        bay.occupant = Entity.Null;
        bays[bayIndex] = bay;
    }
}
