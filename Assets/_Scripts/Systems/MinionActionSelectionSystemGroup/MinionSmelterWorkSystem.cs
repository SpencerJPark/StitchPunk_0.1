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
    private BufferLookup<ResourceChangeRequest> _requestLookup;
    private BufferLookup<ResourceStack>         _stackLookup;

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
        _requestLookup            = state.GetBufferLookup<ResourceChangeRequest>(false);
        _stackLookup              = state.GetBufferLookup<ResourceStack>(true);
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
        _requestLookup.Update(ref state);
        _stackLookup.Update(ref state);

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
            requestLookup            = _requestLookup,
            stackLookup              = _stackLookup,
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
    public BufferLookup<ResourceChangeRequest>             requestLookup;
    [ReadOnly] public BufferLookup<ResourceStack>          stackLookup;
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

        // Phase 3 storage (OS-Q6) replaces the caravan here: its position, and its stock in place of the ledger.
        float3 storagePosition = stationTransform.Position + math.rotate(stationTransform.Rotation, workstation.summonSpawnLocalOffset);
        Entity storageLedger   = ResourceLedger.HolderOf(workstation.ownerPlayer, in resourceLedgerLinkLookup);

        if (gatherOrder.phase == GatherPhase.SmelterStorageTrip)
        {
            if (math.distance(transform.Position.xz, storagePosition.xz) > ConstGameData.Minions.GATHER_STATION_REACH_METRES)
            {
                GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime, storagePosition);
                return;
            }
            if (!TryUnloadScrapAndPickUpFeed(storageLedger, ref smelter)) return; // keep carrying until the ledger exists
            smelterLookup[smelterEntity] = smelter;
            gatherOrder.phase = GatherPhase.TendingSmelter;
            return;
        }

        if (math.distance(transform.Position.xz, smelterTransform.Position.xz) > ConstGameData.Minions.GATHER_SMELTER_REACH_METRES)
        {
            GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime,
                SmelterWorkRules.WorkSpot(smelterTransform.Position, storagePosition));
            return;
        }

        ResourceNode outputPile = resourceNodeLookup[smelterEntity];
        SmelterWorkRules.PutWorkerFeedInHopper(ref smelter);
        SmelterWorkRules.FeedLoad feedWaiting = PlanFeedFromLedger(storageLedger, in smelter);
        if (SmelterWorkRules.IsInStationCamp(stationTransform.Position, smelterTransform.Position)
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

    private bool TryUnloadScrapAndPickUpFeed(Entity storageLedger, ref Smelter smelter)
    {
        if (!requestLookup.TryGetBuffer(storageLedger, out DynamicBuffer<ResourceChangeRequest> requests)) return false;

        ResourceLedger.QueueAdd(ref requests, ResourceType.ScrapMetal, smelter.scrapWithWorker);
        smelter.scrapWithWorker = 0;

        SmelterWorkRules.FeedLoad feedLoad = PlanFeedFromLedger(storageLedger, in smelter);
        ResourceLedger.QueueAdd(ref requests, ResourceType.Ore, -feedLoad.ore);
        ResourceLedger.QueueAdd(ref requests, ResourceType.Wood, -feedLoad.wood);
        smelter.oreWithWorker  += feedLoad.ore;
        smelter.woodWithWorker += feedLoad.wood;
        return true;
    }

    private SmelterWorkRules.FeedLoad PlanFeedFromLedger(Entity storageLedger, in Smelter smelter)
    {
        if (!stackLookup.TryGetBuffer(storageLedger, out DynamicBuffer<ResourceStack> stack)
            || !requestLookup.TryGetBuffer(storageLedger, out DynamicBuffer<ResourceChangeRequest> requests))
            return default;
        return SmelterWorkRules.PlanFeedLoad(
            in smelter, UnspentAmount(in stack, in requests, ResourceType.Ore), UnspentAmount(in stack, in requests, ResourceType.Wood));
    }

    // Counts spends already queued this frame, so two workers at the caravan together cannot take the same ore.
    private static int UnspentAmount(
        in DynamicBuffer<ResourceStack> stack, in DynamicBuffer<ResourceChangeRequest> requests, ResourceType resourceType)
    {
        int amount = ResourceLedger.Get(in stack, resourceType);
        for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
        {
            ResourceChangeRequest request = requests[requestIndex];
            if (request.resourceType == resourceType && request.changeType == ResourceChangeType.Add && request.value < 0)
                amount += request.value;
        }
        return amount;
    }
}
