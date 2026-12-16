using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Drives the zombie assigned to a smelter (OS-D33): fetch ore and wood from storage, feed the hopper while there is something to
// smelt, bring the scrap back to storage, wait by the smelter when there is nothing to do. GatherOrderWriter.AssignSmelterWorker assigns it.
// Single-threaded on purpose: smelters and the player ledger are shared.
[BurstCompile]
[UpdateInGroup(typeof(MinionActionSelectionSystemGroup))]
[UpdateAfter(typeof(MinionGatherSystem))]
public partial struct MinionSmelterWorkSystem : ISystem
{
    private ComponentLookup<Dead>               _deadLookup;
    private ComponentLookup<LocalTransform>     _transformLookup;
    private ComponentLookup<MinionGatherOrder>  _gatherOrderLookup;
    private ComponentLookup<ResourceLedgerLink> _resourceLedgerLinkLookup;
    private ComponentLookup<ResourceNode>       _resourceNodeLookup;
    private ComponentLookup<Smelter>            _smelterLookup;
    private ComponentLookup<Workstation>        _workstationLookup;
    private CampStorage                         _campStorage;
    private EntityQuery                         _campStoreQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<BrainLibrary>();
        _deadLookup               = state.GetComponentLookup<Dead>(true);
        _transformLookup          = state.GetComponentLookup<LocalTransform>(true);
        _gatherOrderLookup        = state.GetComponentLookup<MinionGatherOrder>(true);
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        _resourceNodeLookup       = state.GetComponentLookup<ResourceNode>(false);
        _smelterLookup            = state.GetComponentLookup<Smelter>(false);
        _workstationLookup        = state.GetComponentLookup<Workstation>(true);
        _campStorage.CreateLookups(ref state);
        _campStoreQuery           = CampStorage.BuildStoreQuery(ref state);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _deadLookup.Update(ref state);
        _transformLookup.Update(ref state);
        _gatherOrderLookup.Update(ref state);
        _resourceLedgerLinkLookup.Update(ref state);
        _resourceNodeLookup.Update(ref state);
        _smelterLookup.Update(ref state);
        _workstationLookup.Update(ref state);
        _campStorage.Refresh(ref state, _campStoreQuery);

        // A job of its own: the work job writes MinionGatherOrder, so it cannot also look up another zombie's.
        JobHandle releaseHandle = new ReleaseLostSmelterWorkersJob
        {
            gatherOrderLookup = _gatherOrderLookup,
            deadLookup        = _deadLookup,
        }.Schedule(state.Dependency);

        state.Dependency = new MinionSmelterWorkJob
        {
            transformLookup          = _transformLookup,
            resourceLedgerLinkLookup = _resourceLedgerLinkLookup,
            resourceNodeLookup       = _resourceNodeLookup,
            smelterLookup            = _smelterLookup,
            workstationLookup        = _workstationLookup,
            campStorage              = _campStorage,
            aiConfig                 = SystemAPI.GetSingleton<BrainLibrary>().blob,
            elapsedTime              = SystemAPI.Time.ElapsedTime,
        }.Schedule(releaseHandle);
    }
}

// Frees a smelter whose worker died, was given another order or is gone, and puts its load back.
[BurstCompile]
public partial struct ReleaseLostSmelterWorkersJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<MinionGatherOrder> gatherOrderLookup;
    [ReadOnly] public ComponentLookup<Dead>              deadLookup;

    public void Execute(Entity smelterEntity, ref Smelter smelter, ref ResourceNode outputPile)
    {
        if (smelter.worker == Entity.Null || IsStillWorkingHere(smelter.worker, smelterEntity)) return;
        SmelterWorkRules.ReleaseWorker(ref smelter, ref outputPile);
    }

    private bool IsStillWorkingHere(Entity worker, Entity smelterEntity)
    {
        if (!gatherOrderLookup.TryGetComponent(worker, out MinionGatherOrder gatherOrder)) return false;
        if (deadLookup.HasComponent(worker) && deadLookup.IsComponentEnabled(worker)) return false;
        return gatherOrder.node == smelterEntity
            && (gatherOrder.phase == GatherPhase.TendingSmelter || gatherOrder.phase == GatherPhase.SmelterStorageTrip);
    }
}

[BurstCompile]
[WithAll(typeof(PlayerUnitBrain))]
[WithPresent(typeof(Dead))]
public partial struct MinionSmelterWorkJob : IJobEntity
{
    public ComponentLookup<ResourceNode>                   resourceNodeLookup;
    public ComponentLookup<Smelter>                        smelterLookup;
    public CampStorage                                     campStorage;
    [ReadOnly] public ComponentLookup<LocalTransform>      transformLookup;
    [ReadOnly] public ComponentLookup<ResourceLedgerLink>  resourceLedgerLinkLookup;
    [ReadOnly] public ComponentLookup<Workstation>         workstationLookup;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob> aiConfig;
    public double elapsedTime;

    public void Execute(
        Entity                            minionEntity,
        ref MinionGatherOrder             gatherOrder,
        EnabledRefRO<Dead>                deadEnabled,
        in LocalTransform                 transform,
        in UnitData                       unitData,
        ref DynamicBuffer<UtilityActions> actions)
    {
        if (gatherOrder.phase != GatherPhase.TendingSmelter && gatherOrder.phase != GatherPhase.SmelterStorageTrip) return;

        Entity smelterEntity = gatherOrder.node;
        if (deadEnabled.ValueRO
            || !smelterLookup.TryGetComponent(smelterEntity, out Smelter smelter)
            || smelter.worker != minionEntity
            || !transformLookup.TryGetComponent(smelterEntity, out LocalTransform smelterTransform)
            || !workstationLookup.TryGetComponent(gatherOrder.station, out Workstation workstation)
            || !transformLookup.TryGetComponent(gatherOrder.station, out LocalTransform stationTransform))
        {
            gatherOrder.phase = GatherPhase.None;
            return;
        }

        CampStorage.Home home = new CampStorage.Home
        {
            ledger        = ResourceLedger.HolderOf(workstation.ownerPlayer, in resourceLedgerLinkLookup),
            campCentre    = stationTransform.Position,
            handOverPoint = stationTransform.Position + math.rotate(stationTransform.Rotation, workstation.summonSpawnLocalOffset),
        };

        if (gatherOrder.phase == GatherPhase.SmelterStorageTrip)
        {
            bool tripDone = DoErrandsHere(in home, transform.Position, gatherOrder.preferredStore, ref smelter, out float3 nextStop);
            smelterLookup[smelterEntity] = smelter;
            if (tripDone) gatherOrder.phase = GatherPhase.TendingSmelter;
            else GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime, nextStop);
            return;
        }

        if (math.distance(transform.Position.xz, smelterTransform.Position.xz) > ConstGameData.Minions.BUILDING_REACH_METRES)
        {
            GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime,
                CampStorage.StandPositionBeside(smelterTransform.Position, transform.Position));
            return;
        }

        ResourceNode outputPile = resourceNodeLookup[smelterEntity];
        SmelterWorkRules.PutWorkerFeedInHopper(ref smelter);
        SmelterWorkRules.FeedLoad feedWaiting = PlanFeed(in home, in smelter);
        if (CampStorage.IsInCamp(home.campCentre, smelterTransform.Position)
            && SmelterWorkRules.ShouldGoToStorage(in smelter, outputPile.remaining, in feedWaiting))
        {
            int scrapTaken = math.clamp(ConstGameData.Gathering.SMELTER_WORKER_LOAD - smelter.scrapWithWorker, 0, outputPile.remaining);
            outputPile.remaining    -= scrapTaken;
            smelter.scrapWithWorker += scrapTaken;
            resourceNodeLookup[smelterEntity] = outputPile;
            gatherOrder.phase = GatherPhase.SmelterStorageTrip;
        }
        smelterLookup[smelterEntity] = smelter;
    }

    // Scrap away first, then ore, then the wood for it. Each may be in a different store, so it does whatever is within reach
    // and returns the next place to walk to; true when nothing is left to do.
    private bool DoErrandsHere(
        in CampStorage.Home home, float3 workerPosition, Entity preferredStore, ref Smelter smelter, out float3 nextStop)
    {
        nextStop = workerPosition;
        bool scrapHasNowhereToGo = false;
        while (smelter.scrapWithWorker > 0 && !scrapHasNowhereToGo)
        {
            CampStorage.Place dropOff = campStorage.FindDropOff(in home, ResourceType.ScrapMetal, workerPosition, preferredStore);
            nextStop = dropOff.standPosition;
            if (!dropOff.IsReachedFrom(workerPosition)) return false;
            if (!campStorage.TryDeliver(in dropOff, ResourceType.ScrapMetal, smelter.scrapWithWorker, out int delivered))
                return false; // keep carrying until the ledger exists
            smelter.scrapWithWorker -= delivered;
            scrapHasNowhereToGo = delivered <= 0;
        }
        float3 waitingSpot = nextStop;
        if (!FetchFeedHere(in home, ResourceType.Ore, workerPosition, ref smelter, ref nextStop)
            || !FetchFeedHere(in home, ResourceType.Wood, workerPosition, ref smelter, ref nextStop)) return false;

        // The caravan is full. Taking ore and wood out of it makes the room, so feed the fire first; with nothing to feed it, wait there.
        if (!scrapHasNowhereToGo || smelter.oreWithWorker > 0 || smelter.woodWithWorker > 0) return true;
        nextStop = waitingSpot;
        return false;
    }

    private bool FetchFeedHere(
        in CampStorage.Home home, ResourceType resourceType, float3 workerPosition, ref Smelter smelter, ref float3 nextStop)
    {
        bool fetchesOre = resourceType == ResourceType.Ore;
        while (true)
        {
            SmelterWorkRules.FeedLoad feedLoad = PlanFeed(in home, in smelter);
            int wanted = fetchesOre ? feedLoad.ore : feedLoad.wood;
            if (wanted <= 0 || !campStorage.TryFindSource(in home, resourceType, workerPosition, out CampStorage.Place source)) return true;
            nextStop = source.standPosition;
            if (!source.IsReachedFrom(workerPosition)) return false;
            int taken = campStorage.Take(in source, resourceType, wanted);
            if (taken <= 0) return true;
            if (fetchesOre) smelter.oreWithWorker += taken;
            else smelter.woodWithWorker += taken;
        }
    }

    private SmelterWorkRules.FeedLoad PlanFeed(in CampStorage.Home home, in Smelter smelter)
    {
        return SmelterWorkRules.PlanFeedLoad(
            in smelter, campStorage.AmountAtCamp(in home, ResourceType.Ore), campStorage.AmountAtCamp(in home, ResourceType.Wood));
    }
}
