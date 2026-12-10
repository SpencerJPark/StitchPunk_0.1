using Unity.Collections;
using Unity.Entities;

// Main-thread steps shared by the wagon panel and the E press: emptying a wagon, leaving it to the player, and the
// crew's answer to being robbed (TravellingCaravans_System.md, owner answers 1, 3 and 5).
public static class CaravanTheft
{
    private const float RobbedThreatScore = 40f;
    private const float RobbedReactionDelaySeconds = 0.3f;
    // Far longer than a hit's 4 s: a robbed crew does not forget while the thief is still in sight.
    private const float RobbedThreatSeconds = 25f;

    public static bool HasCargo(EntityManager entityManager, Entity caravanEntity)
    {
        if (!entityManager.HasBuffer<CaravanCargo>(caravanEntity)) return false;
        DynamicBuffer<CaravanCargo> cargo = entityManager.GetBuffer<CaravanCargo>(caravanEntity, true);
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            if (cargo[rowIndex].amount > 0) return true;
        }
        return false;
    }

    // Whatever does not fit the player's stores is lost: ResourceChangeSystem clamps to StorageCapacity.
    public static void MoveAllCargoToPlayer(EntityManager entityManager, Entity caravanEntity, Entity playerEntity)
    {
        if (!entityManager.HasBuffer<CaravanCargo>(caravanEntity)) return;
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (!entityManager.HasBuffer<ResourceChangeRequest>(ledgerHolder)) return;

        NativeArray<CaravanCargo> cargoRows = entityManager.GetBuffer<CaravanCargo>(caravanEntity, true).ToNativeArray(Allocator.Temp);
        DynamicBuffer<ResourceChangeRequest> ledgerRequests = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder);
        for (int rowIndex = 0; rowIndex < cargoRows.Length; rowIndex++)
        {
            ResourceLedger.QueueAdd(ref ledgerRequests, cargoRows[rowIndex].resourceType, cargoRows[rowIndex].amount);
        }
        cargoRows.Dispose();

        DynamicBuffer<CaravanCargo> cargo = entityManager.GetBuffer<CaravanCargo>(caravanEntity);
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            CaravanCargo row = cargo[rowIndex];
            row.amount = 0;
            cargo[rowIndex] = row;
        }
    }

    // The crew treat the player as someone who just hit them: each fights or runs by its own bravery.
    public static void TurnCrewOnThePlayer(EntityManager entityManager, Entity caravanEntity, Entity playerEntity)
    {
        NativeArray<CaravanCrewSlot> crewSlots = entityManager.GetBuffer<CaravanCrewSlot>(caravanEntity, true).ToNativeArray(Allocator.Temp);
        for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
        {
            Entity crewBody = crewSlots[slotIndex].unit;
            if (crewSlots[slotIndex].isDead || !entityManager.Exists(crewBody) || !entityManager.HasBuffer<ThreatEntry>(crewBody)) continue;

            DynamicBuffer<ThreatEntry> threats = entityManager.GetBuffer<ThreatEntry>(crewBody);
            bool alreadyKnowsThePlayer = false;
            for (int threatIndex = 0; threatIndex < threats.Length; threatIndex++)
            {
                if (threats[threatIndex].attackerEntity != playerEntity) continue;
                ThreatEntry known = threats[threatIndex];
                known.staleTimer = RobbedThreatSeconds;
                threats[threatIndex] = known;
                alreadyKnowsThePlayer = true;
            }
            if (alreadyKnowsThePlayer) continue;
            threats.Add(new ThreatEntry
            {
                attackerEntity = playerEntity,
                threatScore = RobbedThreatScore,
                reactionDelay = RobbedReactionDelaySeconds,
                staleTimer = RobbedThreatSeconds,
            });
        }
        crewSlots.Dispose();
    }

    // The wagon is the player's to climb onto: its bays are freed and no NPC system touches it again.
    public static void LeaveWagonToThePlayer(EntityManager entityManager, Entity caravanEntity, double nowWorldSeconds)
    {
        TravellingCaravan wagon = entityManager.GetComponentData<TravellingCaravan>(caravanEntity);
        ReleaseBay(entityManager, wagon.destinationZone, wagon.destinationBayIndex, caravanEntity);
        ReleaseBay(entityManager, wagon.occupiedZone, wagon.occupiedBayIndex, caravanEntity);
        wagon.destinationZone = Entity.Null;
        wagon.occupiedZone = Entity.Null;
        wagon.phase = TravellingCaravanPhase.Abandoned;
        wagon.phaseStartedWorldSeconds = nowWorldSeconds;
        entityManager.SetComponentData(caravanEntity, wagon);
    }

    private static void ReleaseBay(EntityManager entityManager, Entity zoneEntity, int bayIndex, Entity caravanEntity)
    {
        if (zoneEntity == Entity.Null || !entityManager.HasBuffer<CaravanStopBay>(zoneEntity)) return;
        DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zoneEntity);
        if (bayIndex < 0 || bayIndex >= bays.Length || bays[bayIndex].occupant != caravanEntity) return;
        CaravanStopBay bay = bays[bayIndex];
        bay.occupant = Entity.Null;
        bays[bayIndex] = bay;
    }
}
