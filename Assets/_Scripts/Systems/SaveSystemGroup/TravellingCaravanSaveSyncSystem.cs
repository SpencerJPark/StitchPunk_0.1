using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// Copies every travelling wagon into a fixed list on the Player just before PersistentSaveSystem serializes it: IPersist holds
// no buffers or entities, so zones are saved by position and found again on load. Only on a save request.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct TravellingCaravanSaveSyncSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<GameDataTag>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();

        // The load side can only restore into components the Player already has, so it must exist from the first frame.
        if (!entityManager.HasComponent<TravellingCaravanSnapshot>(playerEntity))
            entityManager.AddComponent<TravellingCaravanSnapshot>(playerEntity);

        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        if (!entityManager.HasComponent<CaravanNamesSnapshot>(gameDataEntity))
            entityManager.AddComponent<CaravanNamesSnapshot>(gameDataEntity);
        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;

        double now = 0d;
        if (SystemAPI.TryGetSingleton(out WorldClock clock))
            now = clock.totalWorldSeconds;

        TravellingCaravanSnapshot snapshot = default;
        snapshot.hasData = 1;
        CaravanNamesSnapshot namesSnapshot = default;

        foreach ((RefRO<TravellingCaravan> wagon, RefRO<LocalTransform> wagonTransform, DynamicBuffer<CaravanCrewSlot> crewSlots,
            DynamicBuffer<TradeGoods> cargoRows, Entity wagonEntity)
            in SystemAPI.Query<RefRO<TravellingCaravan>, RefRO<LocalTransform>, DynamicBuffer<CaravanCrewSlot>, DynamicBuffer<TradeGoods>>().WithEntityAccess())
        {
            if (snapshot.wagons.Length >= snapshot.wagons.Capacity)
            {
                Debug.LogWarning($"[CaravanSave] The save holds {snapshot.wagons.Capacity} wagons; the rest were left out.");
                break;
            }

            TravellingCaravanSnapshotEntry entry = default;
            entry.position = wagonTransform.ValueRO.Position;
            entry.rotation = wagonTransform.ValueRO.Rotation;
            entry.phase = wagon.ValueRO.phase;
            entry.crewKind = wagon.ValueRO.crewKind;
            entry.crewUnitType = wagon.ValueRO.crewUnitType;
            entry.laneOffsetMetres = wagon.ValueRO.laneOffsetMetres;
            if (entityManager.HasComponent<Health>(wagonEntity))
                entry.healthAmount = entityManager.GetComponentData<Health>(wagonEntity).healthAmount;

            int livingCount = 0;
            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                if (!crewSlots[slotIndex].isDead)
                    livingCount++;
            }
            entry.livingCrewCount = (byte)math.min(livingCount, 255);

            Entity occupiedZone = wagon.ValueRO.occupiedZone;
            if (occupiedZone != Entity.Null && entityManager.Exists(occupiedZone) && entityManager.HasComponent<LocalTransform>(occupiedZone))
            {
                entry.hasOccupiedZone = 1;
                entry.occupiedZonePosition = entityManager.GetComponentData<LocalTransform>(occupiedZone).Position;
                entry.occupiedBayIndex = (byte)math.clamp(wagon.ValueRO.occupiedBayIndex, 0, 255);
            }

            Entity destinationZone = wagon.ValueRO.destinationZone;
            if (destinationZone != Entity.Null && entityManager.Exists(destinationZone) && entityManager.HasComponent<LocalTransform>(destinationZone))
            {
                entry.hasDestinationZone = 1;
                entry.destinationZonePosition = entityManager.GetComponentData<LocalTransform>(destinationZone).Position;
                entry.destinationBayIndex = (byte)math.clamp(wagon.ValueRO.destinationBayIndex, 0, 255);
            }

            entry.staySecondsLeft = (float)math.max(0d, wagon.ValueRO.stayUntilWorldSeconds - now);
            entry.randomState = wagon.ValueRO.random.state;

            for (int cargoIndex = 0; cargoIndex < cargoRows.Length && entry.cargo.Length < entry.cargo.Capacity; cargoIndex++)
                entry.cargo.Add(cargoRows[cargoIndex]);

            snapshot.wagons.Add(entry);
            namesSnapshot.nameSeeds.Add(wagon.ValueRO.nameSeed);
        }

        entityManager.SetComponentData(playerEntity, snapshot);
        entityManager.SetComponentData(gameDataEntity, namesSnapshot);
    }
}
