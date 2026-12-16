using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Main-thread steps shared by the wagon panel and the E press: emptying a wagon, leaving it to the player, and the
// crew's answer to being robbed (TravellingCaravans_System.md, owner answers 1, 3 and 5).
public static class CaravanTheft
{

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

    // Takes what the player's caravan has room for and leaves the rest in the wagon (OS-D37). Returns how much moved.
    public static int MoveCargoThatFitsToPlayer(EntityManager entityManager, Entity caravanEntity, Entity playerEntity)
    {
        if (!entityManager.HasBuffer<CaravanCargo>(caravanEntity)) return 0;
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (!entityManager.HasBuffer<ResourceChangeRequest>(ledgerHolder)) return 0;

        int movedTotal = 0;
        DynamicBuffer<CaravanCargo> cargo = entityManager.GetBuffer<CaravanCargo>(caravanEntity);
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            CaravanCargo row = cargo[rowIndex];
            int movedAmount = math.min(row.amount, PlayerCargo.RoomFor(entityManager, ledgerHolder, row.resourceType));
            if (movedAmount <= 0) continue;

            DynamicBuffer<ResourceChangeRequest> ledgerRequests = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder);
            ResourceLedger.QueueAdd(ref ledgerRequests, row.resourceType, movedAmount);
            row.amount -= movedAmount;
            cargo[rowIndex] = row;
            movedTotal += movedAmount;
        }
        return movedTotal;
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
                known.staleTimer = ConstGameData.Caravan.ROBBED_THREAT_SECONDS;
                threats[threatIndex] = known;
                alreadyKnowsThePlayer = true;
            }
            if (alreadyKnowsThePlayer) continue;
            threats.Add(new ThreatEntry
            {
                attackerEntity = playerEntity,
                threatScore = ConstGameData.Caravan.ROBBED_THREAT_SCORE,
                reactionDelay = ConstGameData.Caravan.ROBBED_REACTION_DELAY_SECONDS,
                staleTimer = ConstGameData.Caravan.ROBBED_THREAT_SECONDS,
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
