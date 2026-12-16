using Unity.Entities;
using Unity.Mathematics;

// The one place that decides where a zombie's load goes (OpenWorldSlice OS-D31): ore and wood to the nearest camp smelter
// with hopper room, everything else and every overflow to the caravan. Phase 3 storage (OS-Q6) plugs in here.
// Burst-callable: no managed state.
public static class GatherDeliveryRules
{
    // The best destination found so far. Start at the caravan, then offer each smelter to ConsiderSmelter.
    public struct DestinationChoice
    {
        public Entity destination;
        public float nearestSmelterDistanceSquared;
    }

    public static DestinationChoice StartWithCaravan(Entity station)
    {
        return new DestinationChoice { destination = station, nearestSmelterDistanceSquared = float.MaxValue };
    }

    public static void ConsiderSmelter(
        ref DestinationChoice choice, Entity smelterEntity, in Smelter smelter, float3 smelterPosition,
        ResourceType loadType, float3 gathererPosition, float3 stationPosition)
    {
        if (HopperRoomFor(in smelter, loadType) <= 0 || !IsInStationCamp(stationPosition, smelterPosition))
            return;
        float distanceSquared = math.distancesq(gathererPosition.xz, smelterPosition.xz);
        if (distanceSquared >= choice.nearestSmelterDistanceSquared)
            return;
        choice.nearestSmelterDistanceSquared = distanceSquared;
        choice.destination = smelterEntity;
    }

    // Phase 3 hook (OS-Q6): return the storage building's entity when the camp has one.
    public static Entity ScrapHaulDestination(Entity station)
    {
        return station;
    }

    // Smelters carry no owner, so the caravan's camp stands in for one: only the player builds, and only inside the camp.
    public static bool IsInStationCamp(float3 stationPosition, float3 buildingPosition)
    {
        return math.distancesq(stationPosition.xz, buildingPosition.xz)
            <= ConstGameData.Gathering.SMELTER_CAMP_RANGE_METRES * ConstGameData.Gathering.SMELTER_CAMP_RANGE_METRES;
    }

    public static bool IsSmelterFeedstock(ResourceType resourceType)
    {
        return resourceType == ResourceType.Ore || resourceType == ResourceType.Wood;
    }

    // 0 for anything the smelter does not burn.
    public static int HopperRoomFor(in Smelter smelter, ResourceType loadType)
    {
        if (!IsSmelterFeedstock(loadType))
            return 0;
        int amountInHopper = loadType == ResourceType.Ore ? smelter.oreInHopper : smelter.woodInHopper;
        return math.max(0, ConstGameData.Gathering.SMELTER_HOPPER_CAP - amountInHopper);
    }

    // Returns how much of the load fitted; the rest stays with the carrier.
    public static int DepositIntoHopper(ref Smelter smelter, ResourceType loadType, int loadAmount)
    {
        int depositedAmount = math.clamp(loadAmount, 0, HopperRoomFor(in smelter, loadType));
        if (loadType == ResourceType.Ore)
            smelter.oreInHopper += depositedAmount;
        else if (loadType == ResourceType.Wood)
            smelter.woodInHopper += depositedAmount;
        return depositedAmount;
    }

    public static bool ScrapPileNeedsHauler(in Smelter smelter, int scrapInPile)
    {
        return smelter.hauler == Entity.Null && scrapInPile >= ConstGameData.Gathering.SMELTER_HAUL_SCRAP_THRESHOLD;
    }

    // A full pile stops the smelter, so a full hopper never drains and nobody delivers there again to notice the pile.
    public static bool SmelterIsStalledWithoutHauler(in Smelter smelter, int scrapInPile)
    {
        return smelter.hauler == Entity.Null && scrapInPile >= ConstGameData.Gathering.SMELTER_OUTPUT_CAP;
    }

    // deliveryTarget outlives the delivery until the next load is picked up, so a feeder counts for its whole round trip.
    public static bool IsFeedingSmelter(in MinionGatherOrder gatherOrder, Entity smelterEntity)
    {
        return gatherOrder.phase != GatherPhase.None && gatherOrder.deliveryTarget == smelterEntity;
    }
}
