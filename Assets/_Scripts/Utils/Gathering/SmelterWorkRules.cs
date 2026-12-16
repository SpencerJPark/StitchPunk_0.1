using Unity.Mathematics;

// What a zombie assigned to a smelter decides (OpenWorldSlice OS-D33): how much to fetch from storage and when to make the trip.
// Storage is the caravan ledger until Phase 3 storage exists (OS-Q6). Burst-callable: no managed state.
public static class SmelterWorkRules
{
    public struct FeedLoad
    {
        public int ore;
        public int wood;

        public bool IsEmpty => ore <= 0 && wood <= 0;
    }

    // Ore and wood are only worth fetching in pairs, so nothing leaves storage that could not be smelted:
    // no wood is burned without ore, and ore stays put while there is no wood for it.
    public static FeedLoad PlanFeedLoad(in Smelter smelter, int oreInStorage, int woodInStorage)
    {
        int oreHeld  = smelter.oreInHopper + smelter.oreWithWorker;
        int woodHeld = smelter.woodInHopper + smelter.woodWithWorker;
        int smeltableCycles = math.min(
            math.min(oreHeld + math.max(oreInStorage, 0), woodHeld + math.max(woodInStorage, 0)),
            ConstGameData.Gathering.SMELTER_HOPPER_CAP);
        return new FeedLoad
        {
            ore  = math.clamp(smeltableCycles - oreHeld, 0, ConstGameData.Gathering.SMELTER_WORKER_LOAD),
            wood = math.clamp(smeltableCycles - woodHeld, 0, ConstGameData.Gathering.SMELTER_WORKER_LOAD),
        };
    }

    public static bool ShouldGoToStorage(in Smelter smelter, int scrapInPile, in FeedLoad feedWaitingInStorage)
    {
        if (scrapInPile >= ConstGameData.Gathering.SMELTER_WORKER_LOAD) return true;

        int cyclesLeftInHopper = math.min(smelter.oreInHopper, smelter.woodInHopper);
        if (!feedWaitingInStorage.IsEmpty && cyclesLeftInHopper <= ConstGameData.Gathering.SMELTER_REFILL_AT_CYCLES_LEFT) return true;

        // The fire is out: bring home the last few scrap rather than leave them on the pile.
        return cyclesLeftInHopper == 0 && scrapInPile > 0;
    }

    // Whatever does not fit (the player can load the hopper too) stays with the worker until there is room.
    public static void PutWorkerFeedInHopper(ref Smelter smelter)
    {
        int oreDeposited  = math.clamp(ConstGameData.Gathering.SMELTER_HOPPER_CAP - smelter.oreInHopper, 0, smelter.oreWithWorker);
        int woodDeposited = math.clamp(ConstGameData.Gathering.SMELTER_HOPPER_CAP - smelter.woodInHopper, 0, smelter.woodWithWorker);
        smelter.oreInHopper    += oreDeposited;
        smelter.oreWithWorker  -= oreDeposited;
        smelter.woodInHopper   += woodDeposited;
        smelter.woodWithWorker -= woodDeposited;
    }

    // Everything the worker was carrying goes back where it was headed or came from, so pulling it off the job loses nothing.
    // The hopper may briefly sit above its cap; it smelts back down.
    public static void ReleaseWorker(ref Smelter smelter, ref ResourceNode outputPile)
    {
        smelter.oreInHopper  += smelter.oreWithWorker;
        smelter.woodInHopper += smelter.woodWithWorker;
        outputPile.remaining += smelter.scrapWithWorker;
        smelter.oreWithWorker   = 0;
        smelter.woodWithWorker  = 0;
        smelter.scrapWithWorker = 0;
        smelter.worker = Unity.Entities.Entity.Null;
    }

    // Beside the smelter on the side facing storage: units walk through buildings, so its middle would put the worker inside it.
    public static float3 WorkSpot(float3 smelterPosition, float3 storagePosition)
    {
        float2 towardStorage = math.normalizesafe(storagePosition.xz - smelterPosition.xz, new float2(0f, -1f));
        float2 spot = smelterPosition.xz + towardStorage * ConstGameData.Minions.SMELTER_WORK_SPOT_DISTANCE_METRES;
        return new float3(spot.x, smelterPosition.y, spot.y);
    }

    // Smelters carry no owner, so the caravan's camp stands in for one. A worker waits at its smelter while the caravan is away.
    public static bool IsInStationCamp(float3 stationPosition, float3 smelterPosition)
    {
        return math.distancesq(stationPosition.xz, smelterPosition.xz)
            <= ConstGameData.Gathering.SMELTER_CAMP_RANGE_METRES * ConstGameData.Gathering.SMELTER_CAMP_RANGE_METRES;
    }
}
