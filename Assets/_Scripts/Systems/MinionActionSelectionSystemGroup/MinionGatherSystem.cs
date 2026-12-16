using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Drives the harvest -> carry one load -> deposit loop for player minions by emitting Wander options,
// exactly like MinionStandingOrderSystem. Single-threaded on purpose: nodes, corpses and the player
// ledger are shared across minions, so parallel writes would race.
// Trees (TreeFelling) are chopped through instead of harvested per trip; once they topple into logs, each trip picks up
// one whole log, carries it (LogCarrySystem keeps it in the zombie's arms) and delivers its wood (OS-D30).
// Ore and wood go into a camp smelter's hopper while it has room (GatherDeliveryRules picks, OS-D31); a delivery that finds
// the scrap pile run up carries a load of it away before going back to gathering.
[BurstCompile]
[UpdateInGroup(typeof(MinionActionSelectionSystemGroup))]
[UpdateAfter(typeof(MinionStandingOrderSystem))]
public partial struct MinionGatherSystem : ISystem
{
    private ComponentLookup<CampLootLocked>          _campLootLockedLookup;
    private ComponentLookup<Dead>                    _deadLookup;
    private ComponentLookup<Despawn>                 _despawnLookup;
    private ComponentLookup<Faction>                 _factionLookup;
    private ComponentLookup<HarvestableNodeKey>      _harvestableNodeKeyLookup;
    private ComponentLookup<KeepWhenEmptied>         _keepWhenEmptiedLookup;
    private ComponentLookup<LogPiece>                _logPieceLookup;
    private ComponentLookup<TreeFelling>             _treeFellingLookup;
    private ComponentLookup<LocalTransform>          _transformLookup;
    private ComponentLookup<ResourceNode>            _resourceNodeLookup;
    private ComponentLookup<MinionGatherOrder>       _gatherOrderLookup;
    private ComponentLookup<Smelter>                 _smelterLookup;
    private ComponentLookup<Workstation>             _workstationLookup;
    private BufferLookup<ResourceChangeRequest>      _requestLookup;
    private ComponentLookup<ResourceLedgerLink>      _resourceLedgerLinkLookup;
    private EntityQuery                              _resourceNodeQuery;
    private EntityQuery                              _corpseQuery;
    private EntityQuery                              _smelterQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<BrainLibrary>();
        _campLootLockedLookup = state.GetComponentLookup<CampLootLocked>(true);
        _deadLookup         = state.GetComponentLookup<Dead>(true);
        _despawnLookup      = state.GetComponentLookup<Despawn>(false);
        _factionLookup      = state.GetComponentLookup<Faction>(true);
        _harvestableNodeKeyLookup = state.GetComponentLookup<HarvestableNodeKey>(true);
        _keepWhenEmptiedLookup = state.GetComponentLookup<KeepWhenEmptied>(true);
        _logPieceLookup     = state.GetComponentLookup<LogPiece>(false);
        _treeFellingLookup  = state.GetComponentLookup<TreeFelling>(false);
        _transformLookup    = state.GetComponentLookup<LocalTransform>(true);
        _resourceNodeLookup = state.GetComponentLookup<ResourceNode>(false);
        _gatherOrderLookup  = state.GetComponentLookup<MinionGatherOrder>(true);
        _smelterLookup      = state.GetComponentLookup<Smelter>(false);
        _workstationLookup  = state.GetComponentLookup<Workstation>(true);
        _requestLookup      = state.GetBufferLookup<ResourceChangeRequest>(false);
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        _resourceNodeQuery  = SystemAPI.QueryBuilder().WithAll<ResourceNode, LocalTransform>().Build();
        _corpseQuery        = SystemAPI.QueryBuilder().WithAll<Dead, UnitData, Faction, LocalTransform>().Build();
        _smelterQuery       = SystemAPI.QueryBuilder().WithAll<Smelter, ResourceNode, LocalTransform>().Build();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _campLootLockedLookup.Update(ref state);
        _deadLookup.Update(ref state);
        _despawnLookup.Update(ref state);
        _factionLookup.Update(ref state);
        _harvestableNodeKeyLookup.Update(ref state);
        _keepWhenEmptiedLookup.Update(ref state);
        _logPieceLookup.Update(ref state);
        _treeFellingLookup.Update(ref state);
        _transformLookup.Update(ref state);
        _resourceNodeLookup.Update(ref state);
        _gatherOrderLookup.Update(ref state);
        _smelterLookup.Update(ref state);
        _workstationLookup.Update(ref state);
        _requestLookup.Update(ref state);
        _resourceLedgerLinkLookup.Update(ref state);

        NativeArray<Entity>         nodeEntities  = _resourceNodeQuery.ToEntityArray(Allocator.TempJob);
        NativeArray<LocalTransform> nodeTransforms = _resourceNodeQuery.ToComponentDataArray<LocalTransform>(Allocator.TempJob);
        NativeArray<Entity>         corpseEntities  = _corpseQuery.ToEntityArray(Allocator.TempJob);
        NativeArray<LocalTransform> corpseTransforms = _corpseQuery.ToComponentDataArray<LocalTransform>(Allocator.TempJob);

        NativeArray<Entity>         smelterEntities = _smelterQuery.ToEntityArray(Allocator.TempJob);

        EntityCommandBuffer commandBuffer = SystemAPI
            .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(state.WorldUnmanaged);

        // A job of its own: the gather job writes MinionGatherOrder, so it cannot also look up another zombie's.
        JobHandle releaseHaulsHandle = new ReleaseAbandonedScrapHaulsJob
        {
            gatherOrderLookup = _gatherOrderLookup,
            deadLookup        = _deadLookup,
        }.Schedule(state.Dependency);

        JobHandle gatherHandle = new MinionGatherJob
        {
            campLootLockedLookup = _campLootLockedLookup,
            deadLookup          = _deadLookup,
            despawnLookup       = _despawnLookup,
            factionLookup       = _factionLookup,
            harvestableNodeKeyLookup = _harvestableNodeKeyLookup,
            keepWhenEmptiedLookup = _keepWhenEmptiedLookup,
            logPieceLookup      = _logPieceLookup,
            treeFellingLookup   = _treeFellingLookup,
            transformLookup     = _transformLookup,
            resourceNodeLookup  = _resourceNodeLookup,
            smelterLookup       = _smelterLookup,
            workstationLookup   = _workstationLookup,
            requestLookup       = _requestLookup,
            resourceLedgerLinkLookup = _resourceLedgerLinkLookup,
            nodeEntities        = nodeEntities,
            nodeTransforms      = nodeTransforms,
            corpseEntities      = corpseEntities,
            corpseTransforms    = corpseTransforms,
            smelterEntities     = smelterEntities,
            commandBuffer       = commandBuffer,
            aiConfig            = SystemAPI.GetSingleton<BrainLibrary>().blob,
            elapsedTime         = SystemAPI.Time.ElapsedTime,
            deltaTime           = SystemAPI.Time.DeltaTime,
        }.Schedule(releaseHaulsHandle);

        gatherHandle = nodeEntities.Dispose(gatherHandle);
        gatherHandle = nodeTransforms.Dispose(gatherHandle);
        gatherHandle = corpseEntities.Dispose(gatherHandle);
        gatherHandle = corpseTransforms.Dispose(gatherHandle);
        gatherHandle = smelterEntities.Dispose(gatherHandle);
        state.Dependency = gatherHandle;
    }
}

// Frees a smelter whose hauler died, was re-ordered or is gone, and puts the scrap it was carrying back on the pile.
// A finished haul clears itself in MinionGatherJob and never gets here.
[BurstCompile]
public partial struct ReleaseAbandonedScrapHaulsJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<MinionGatherOrder> gatherOrderLookup;
    [ReadOnly] public ComponentLookup<Dead>              deadLookup;

    public void Execute(Entity smelterEntity, ref Smelter smelter, ref ResourceNode outputPile)
    {
        if (smelter.hauler == Entity.Null || IsStillHauling(smelter.hauler, smelterEntity)) return;

        outputPile.remaining += smelter.scrapWithHauler;
        smelter.hauler = Entity.Null;
        smelter.scrapWithHauler = 0;
    }

    private bool IsStillHauling(Entity hauler, Entity smelterEntity)
    {
        if (!gatherOrderLookup.TryGetComponent(hauler, out MinionGatherOrder gatherOrder)) return false;
        if (deadLookup.HasComponent(hauler) && deadLookup.IsComponentEnabled(hauler)) return false;
        return gatherOrder.haulSmelter == smelterEntity
            && (gatherOrder.phase == GatherPhase.ToStalledSmelter || gatherOrder.phase == GatherPhase.HaulingScrap);
    }
}

[BurstCompile]
[WithAll(typeof(PlayerUnitBrain))]
[WithPresent(typeof(Dead))]
public partial struct MinionGatherJob : IJobEntity
{

    public ComponentLookup<Despawn>                         despawnLookup;
    public ComponentLookup<ResourceNode>                    resourceNodeLookup;
    public ComponentLookup<LogPiece>                        logPieceLookup;
    public ComponentLookup<TreeFelling>                     treeFellingLookup;
    public ComponentLookup<Smelter>                         smelterLookup;
    public BufferLookup<ResourceChangeRequest>              requestLookup;
    [ReadOnly] public ComponentLookup<ResourceLedgerLink>   resourceLedgerLinkLookup;
    [ReadOnly] public ComponentLookup<CampLootLocked>       campLootLockedLookup;
    [ReadOnly] public ComponentLookup<Dead>                 deadLookup;
    [ReadOnly] public ComponentLookup<Faction>              factionLookup;
    [ReadOnly] public ComponentLookup<HarvestableNodeKey>   harvestableNodeKeyLookup;
    [ReadOnly] public ComponentLookup<KeepWhenEmptied>      keepWhenEmptiedLookup;
    [ReadOnly] public ComponentLookup<LocalTransform>       transformLookup;
    [ReadOnly] public ComponentLookup<Workstation>          workstationLookup;
    [ReadOnly] public NativeArray<Entity>                   nodeEntities;
    [ReadOnly] public NativeArray<LocalTransform>           nodeTransforms;
    [ReadOnly] public NativeArray<Entity>                   corpseEntities;
    [ReadOnly] public NativeArray<LocalTransform>           corpseTransforms;
    [ReadOnly] public NativeArray<Entity>                   smelterEntities;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob>  aiConfig;
    public EntityCommandBuffer commandBuffer;
    public double elapsedTime;
    public float  deltaTime;

    public void Execute(
        Entity                            minionEntity,
        ref MinionGatherOrder             gatherOrder,
        EnabledRefRO<Dead>                deadEnabled,
        in LocalTransform                 transform,
        in UnitData                       unitData,
        ref DynamicBuffer<UtilityActions> actions)
    {
        if (gatherOrder.phase == GatherPhase.None) return;

        // Dying ends the job, so a revived minion doesn't resume an old trip with a stale load.
        if (deadEnabled.ValueRO)
        {
            gatherOrder.phase = GatherPhase.None;
            gatherOrder.carriedAmount = 0;
            return;
        }

        if (!workstationLookup.TryGetComponent(gatherOrder.station, out Workstation workstation)
            || !transformLookup.TryGetComponent(gatherOrder.station, out LocalTransform stationTransform))
        {
            gatherOrder.phase = GatherPhase.None;
            return;
        }
        float3 dropPoint = stationTransform.Position + math.rotate(stationTransform.Rotation, workstation.summonSpawnLocalOffset);
        // A dead body has no ResourceNode; a grave mound or any other node does, whatever its resource type.
        bool   isBodyHaul = !resourceNodeLookup.HasComponent(gatherOrder.node);

        if (gatherOrder.phase == GatherPhase.ToStation)
        {
            CarryLoadToItsDestination(
                minionEntity, ref gatherOrder, ref actions, unitData, transform.Position, workstation.ownerPlayer, stationTransform.Position, dropPoint);
            return;
        }
        if (gatherOrder.phase == GatherPhase.ToStalledSmelter)
        {
            WalkToStalledSmelterAndTakeScrap(minionEntity, ref gatherOrder, ref actions, unitData, transform.Position);
            return;
        }
        if (gatherOrder.phase == GatherPhase.HaulingScrap)
        {
            CarryScrapAway(minionEntity, ref gatherOrder, ref actions, unitData, transform.Position, workstation.ownerPlayer, stationTransform.Position, dropPoint);
            return;
        }

        // A toppling tree has no wood left on it yet no logs either: wait by it for the logs rather than wander to the next tree.
        if (treeFellingLookup.TryGetComponent(gatherOrder.node, out TreeFelling topplingTree) && topplingTree.phase == TreeFellingPhase.Toppling
            && transformLookup.TryGetComponent(gatherOrder.node, out LocalTransform topplingTreeTransform))
        {
            if (gatherOrder.phase == GatherPhase.ToNode
                && PlanarDistance(transform.Position, topplingTreeTransform.Position) > ConstGameData.Minions.GATHER_NODE_REACH_METRES)
                IssueMove(ref gatherOrder, ref actions, unitData, topplingTreeTransform.Position);
            return;
        }

        float3 nodePosition;
        bool   nodeIsValid = TryGetNodePosition(gatherOrder.node, isBodyHaul, out nodePosition);

        if (gatherOrder.phase == GatherPhase.Harvesting && !nodeIsValid)
        {
            gatherOrder.phase = GatherPhase.ToNode;
            return;
        }

        if (gatherOrder.phase == GatherPhase.ToNode && !nodeIsValid)
        {
            float3 searchCenter = transformLookup.TryGetComponent(gatherOrder.node, out LocalTransform lostNodeTransform)
                ? lostNodeTransform.Position
                : gatherOrder.lastIssuedDestination;
            Entity replacement = FindReplacementNode(gatherOrder.resourceType, searchCenter, gatherOrder.node);
            if (replacement != Entity.Null)
            {
                gatherOrder.node = replacement;
                isBodyHaul       = !resourceNodeLookup.HasComponent(replacement);
                TryGetNodePosition(replacement, isBodyHaul, out nodePosition);
            }
            else if (gatherOrder.carriedAmount > 0)
            {
                gatherOrder.phase = GatherPhase.ToStation;
                return;
            }
            else
            {
                gatherOrder.phase = GatherPhase.None;
                if (PlanarDistance(transform.Position, dropPoint) > ConstGameData.Minions.GATHER_STATION_REACH_METRES)
                    IssueMove(ref gatherOrder, ref actions, unitData, dropPoint);
                return;
            }
        }

        if (gatherOrder.phase == GatherPhase.ToNode)
        {
            if (PlanarDistance(transform.Position, nodePosition) <= ConstGameData.Minions.GATHER_NODE_REACH_METRES)
            {
                gatherOrder.phase        = GatherPhase.Harvesting;
                gatherOrder.harvestTimer = 0f;
                return;
            }
            IssueMove(ref gatherOrder, ref actions, unitData, nodePosition);
            return;
        }

        // Harvesting
        if (!isBodyHaul && treeFellingLookup.HasComponent(gatherOrder.node))
        {
            ChopTree(gatherOrder.node, nodePosition, transform.Position);
            return;
        }

        gatherOrder.harvestTimer += deltaTime;
        float harvestSeconds = ConstGameData.Minions.GATHER_CORPSE_HARVEST_SECONDS;
        ResourceNode resourceNode = default;
        if (!isBodyHaul)
        {
            resourceNodeLookup.TryGetComponent(gatherOrder.node, out resourceNode);
            harvestSeconds = resourceNode.harvestSeconds;
        }
        if (gatherOrder.harvestTimer < harvestSeconds) return;

        Entity harvestedNode = gatherOrder.node;
        bool   nodeEmptied   = true;
        int    taken;
        if (isBodyHaul)
        {
            taken = 1;
            if (despawnLookup.HasComponent(harvestedNode))
                despawnLookup.SetComponentEnabled(harvestedNode, true);
            else
                commandBuffer.DestroyEntity(harvestedNode);
        }
        else if (logPieceLookup.TryGetComponent(harvestedNode, out LogPiece logPiece))
        {
            // A log goes whole into the zombie's arms; remaining 0 keeps everyone else off it while it is carried.
            taken = resourceNode.remaining;
            resourceNode.remaining = 0;
            resourceNodeLookup[harvestedNode] = resourceNode;
            logPiece.carrier = minionEntity;
            logPieceLookup[harvestedNode] = logPiece;
            gatherOrder.carriedLog = harvestedNode;
        }
        else
        {
            taken = math.min(math.max(resourceNode.loadPerTrip, 1), resourceNode.remaining);
            resourceNode.remaining -= taken;
            resourceNodeLookup[harvestedNode] = resourceNode;
            nodeEmptied = resourceNode.remaining <= 0;
            // A keyed node (a terrain tree) stays as a stump; the harvested-node ledger regrows it. A KeepWhenEmptied node (the smelter) stays too.
            if (nodeEmptied && !harvestableNodeKeyLookup.HasComponent(harvestedNode) && !keepWhenEmptiedLookup.HasComponent(harvestedNode)) commandBuffer.DestroyEntity(harvestedNode);
        }

        // Pick the follow-up now: after the node is gone its position is no longer known.
        if (nodeEmptied)
            gatherOrder.node = FindReplacementNode(gatherOrder.resourceType, nodePosition, harvestedNode);

        gatherOrder.carriedAmount = taken;
        gatherOrder.deliveryTarget = Entity.Null;
        gatherOrder.harvestTimer  = 0f;
        gatherOrder.phase         = GatherPhase.ToStation;
    }

    // Chop progress is in wood units at the node's old harvest rate, so one zombie fells a tree in the time it used to strip it.
    private void ChopTree(Entity tree, float3 treePosition, float3 chopperPosition)
    {
        TreeFelling treeFelling = treeFellingLookup[tree];
        ResourceNode treeNode = resourceNodeLookup[tree];
        float chopWoodPerSecond = math.max(treeNode.loadPerTrip, 1) / math.max(treeNode.harvestSeconds, 0.01f);
        TreeFellingRules.AddChopAndStartToppleWhenChoppedThrough(
            ref treeFelling, ref treeNode, chopWoodPerSecond * deltaTime, treePosition, chopperPosition);
        treeFellingLookup[tree] = treeFelling;
        resourceNodeLookup[tree] = treeNode;
    }

    // The destination is picked once per load and kept, so a zombie bound for the caravan does not turn back each time the
    // smelter burns a unit. It changes only when the chosen smelter fills up or goes.
    private void CarryLoadToItsDestination(
        Entity minionEntity, ref MinionGatherOrder gatherOrder, ref DynamicBuffer<UtilityActions> actions, in UnitData unitData,
        float3 minionPosition, Entity ownerPlayer, float3 stationPosition, float3 dropPoint)
    {
        if (!DeliveryTargetStillTakesTheLoad(in gatherOrder, stationPosition))
            gatherOrder.deliveryTarget = PickDeliveryTarget(in gatherOrder, minionPosition, stationPosition);

        if (gatherOrder.deliveryTarget != gatherOrder.station)
        {
            Entity smelterEntity   = gatherOrder.deliveryTarget;
            float3 smelterPosition = transformLookup[smelterEntity].Position;
            if (PlanarDistance(minionPosition, smelterPosition) > ConstGameData.Minions.GATHER_SMELTER_REACH_METRES)
            {
                IssueMove(ref gatherOrder, ref actions, unitData, smelterPosition);
                return;
            }

            Smelter smelter = smelterLookup[smelterEntity];
            gatherOrder.carriedAmount -= GatherDeliveryRules.DepositIntoHopper(ref smelter, gatherOrder.resourceType, gatherOrder.carriedAmount);
            smelterLookup[smelterEntity] = smelter;
            if (gatherOrder.carriedAmount > 0)
            {
                // What did not fit goes on in the same trip.
                KeepOnlyTheSurplusInCarriedLog(in gatherOrder);
                gatherOrder.deliveryTarget = PickDeliveryTarget(in gatherOrder, minionPosition, stationPosition);
                return;
            }

            DeliverCarriedLog(ref gatherOrder);
            ResumeGathering(ref gatherOrder);
            if (GatherDeliveryRules.ScrapPileNeedsHauler(in smelter, resourceNodeLookup[smelterEntity].remaining))
                TakeScrapFromPile(minionEntity, ref gatherOrder, smelterEntity);
            return;
        }

        if (PlanarDistance(minionPosition, dropPoint) > ConstGameData.Minions.GATHER_STATION_REACH_METRES)
        {
            IssueMove(ref gatherOrder, ref actions, unitData, dropPoint);
            return;
        }
        if (gatherOrder.carriedAmount > 0)
        {
            if (!TryAddToLedger(ownerPlayer, gatherOrder.resourceType, gatherOrder.carriedAmount))
                return; // keep carrying until the ledger exists
            gatherOrder.carriedAmount = 0;
            DeliverCarriedLog(ref gatherOrder);
        }
        ResumeGathering(ref gatherOrder);
        GoUnblockAStalledSmelter(minionEntity, ref gatherOrder, minionPosition, stationPosition);
    }

    private bool DeliveryTargetStillTakesTheLoad(in MinionGatherOrder gatherOrder, float3 stationPosition)
    {
        if (gatherOrder.deliveryTarget == Entity.Null) return false;
        if (gatherOrder.deliveryTarget == gatherOrder.station) return true;
        return gatherOrder.carriedAmount > 0
            && smelterLookup.TryGetComponent(gatherOrder.deliveryTarget, out Smelter smelter)
            && transformLookup.TryGetComponent(gatherOrder.deliveryTarget, out LocalTransform smelterTransform)
            && GatherDeliveryRules.HopperRoomFor(in smelter, gatherOrder.resourceType) > 0
            && GatherDeliveryRules.IsInStationCamp(stationPosition, smelterTransform.Position);
    }

    private Entity PickDeliveryTarget(in MinionGatherOrder gatherOrder, float3 minionPosition, float3 stationPosition)
    {
        GatherDeliveryRules.DestinationChoice choice = GatherDeliveryRules.StartWithCaravan(gatherOrder.station);
        if (gatherOrder.carriedAmount <= 0) return choice.destination;
        for (int smelterIndex = 0; smelterIndex < smelterEntities.Length; smelterIndex++)
        {
            Entity  smelterEntity = smelterEntities[smelterIndex];
            Smelter smelter       = smelterLookup[smelterEntity];
            GatherDeliveryRules.ConsiderSmelter(
                ref choice, smelterEntity, in smelter, transformLookup[smelterEntity].Position, gatherOrder.resourceType, minionPosition, stationPosition);
        }
        return choice.destination;
    }

    private bool TryAddToLedger(Entity ownerPlayer, ResourceType resourceType, int amount)
    {
        Entity ledgerHolder = ResourceLedger.HolderOf(ownerPlayer, in resourceLedgerLinkLookup);
        if (!requestLookup.TryGetBuffer(ledgerHolder, out DynamicBuffer<ResourceChangeRequest> playerRequests)) return false;
        ResourceLedger.QueueAdd(ref playerRequests, resourceType, amount);
        return true;
    }

    private static void ResumeGathering(ref MinionGatherOrder gatherOrder)
    {
        gatherOrder.haulSmelter = Entity.Null;
        // A null node here means the last one emptied with nothing nearby: the work is finished.
        gatherOrder.phase = gatherOrder.node == Entity.Null ? GatherPhase.None : GatherPhase.ToNode;
    }

    // Only ore and wood gatherers: they are the ones the stalled smelter is turning away.
    private void GoUnblockAStalledSmelter(Entity minionEntity, ref MinionGatherOrder gatherOrder, float3 minionPosition, float3 stationPosition)
    {
        if (!GatherDeliveryRules.IsSmelterFeedstock(gatherOrder.resourceType)) return;

        Entity nearestStalledSmelter = Entity.Null;
        float  nearestDistance       = float.MaxValue;
        for (int smelterIndex = 0; smelterIndex < smelterEntities.Length; smelterIndex++)
        {
            Entity  candidate         = smelterEntities[smelterIndex];
            Smelter candidateSmelter  = smelterLookup[candidate];
            float3  candidatePosition = transformLookup[candidate].Position;
            if (!GatherDeliveryRules.SmelterIsStalledWithoutHauler(in candidateSmelter, resourceNodeLookup[candidate].remaining)) continue;
            if (!GatherDeliveryRules.IsInStationCamp(stationPosition, candidatePosition)) continue;
            float distance = PlanarDistance(minionPosition, candidatePosition);
            if (distance >= nearestDistance) continue;
            nearestDistance       = distance;
            nearestStalledSmelter = candidate;
        }
        if (nearestStalledSmelter == Entity.Null) return;

        Smelter stalledSmelter = smelterLookup[nearestStalledSmelter];
        stalledSmelter.hauler = minionEntity;
        smelterLookup[nearestStalledSmelter] = stalledSmelter;
        gatherOrder.haulSmelter = nearestStalledSmelter;
        gatherOrder.phase       = GatherPhase.ToStalledSmelter;
    }

    private void WalkToStalledSmelterAndTakeScrap(
        Entity minionEntity, ref MinionGatherOrder gatherOrder, ref DynamicBuffer<UtilityActions> actions, in UnitData unitData, float3 minionPosition)
    {
        if (!smelterLookup.HasComponent(gatherOrder.haulSmelter)
            || !transformLookup.TryGetComponent(gatherOrder.haulSmelter, out LocalTransform smelterTransform))
        {
            ResumeGathering(ref gatherOrder);
            return;
        }
        if (PlanarDistance(minionPosition, smelterTransform.Position) > ConstGameData.Minions.GATHER_SMELTER_REACH_METRES)
        {
            IssueMove(ref gatherOrder, ref actions, unitData, smelterTransform.Position);
            return;
        }
        TakeScrapFromPile(minionEntity, ref gatherOrder, gatherOrder.haulSmelter);
    }

    private void TakeScrapFromPile(Entity minionEntity, ref MinionGatherOrder gatherOrder, Entity smelterEntity)
    {
        Smelter      smelter    = smelterLookup[smelterEntity];
        ResourceNode outputPile = resourceNodeLookup[smelterEntity];
        int          scrapTaken = math.min(ConstGameData.Gathering.SMELTER_HAUL_SCRAP_PER_LOAD, outputPile.remaining);
        if (scrapTaken <= 0)
        {
            // The player emptied the pile first.
            FreeSmelterFromHauler(minionEntity, smelterEntity);
            ResumeGathering(ref gatherOrder);
            return;
        }

        outputPile.remaining -= scrapTaken;
        resourceNodeLookup[smelterEntity] = outputPile;
        smelter.hauler = minionEntity;
        smelter.scrapWithHauler = scrapTaken;
        smelterLookup[smelterEntity] = smelter;

        gatherOrder.haulSmelter   = smelterEntity;
        gatherOrder.carriedAmount = scrapTaken;
        gatherOrder.phase         = GatherPhase.HaulingScrap;
    }

    private void CarryScrapAway(
        Entity minionEntity, ref MinionGatherOrder gatherOrder, ref DynamicBuffer<UtilityActions> actions, in UnitData unitData,
        float3 minionPosition, Entity ownerPlayer, float3 stationPosition, float3 dropPoint)
    {
        Entity haulDestination = GatherDeliveryRules.ScrapHaulDestination(gatherOrder.station);
        float3 haulPosition    = haulDestination != gatherOrder.station && transformLookup.TryGetComponent(haulDestination, out LocalTransform storageTransform)
            ? storageTransform.Position
            : dropPoint;
        if (PlanarDistance(minionPosition, haulPosition) > ConstGameData.Minions.GATHER_STATION_REACH_METRES)
        {
            IssueMove(ref gatherOrder, ref actions, unitData, haulPosition);
            return;
        }

        // Phase 3 storage with stock of its own (OS-Q6) takes the scrap here instead of the caravan ledger.
        if (!TryAddToLedger(ownerPlayer, ResourceType.ScrapMetal, gatherOrder.carriedAmount))
            return;
        gatherOrder.carriedAmount = 0;
        FreeSmelterFromHauler(minionEntity, gatherOrder.haulSmelter);
        ResumeGathering(ref gatherOrder);
        GoUnblockAStalledSmelter(minionEntity, ref gatherOrder, minionPosition, stationPosition);
    }

    private void FreeSmelterFromHauler(Entity minionEntity, Entity smelterEntity)
    {
        if (!smelterLookup.TryGetComponent(smelterEntity, out Smelter smelter) || smelter.hauler != minionEntity) return;
        smelter.hauler = Entity.Null;
        smelter.scrapWithHauler = 0;
        smelterLookup[smelterEntity] = smelter;
    }

    // A dropped log gives back woodAmount, so wood already in the hopper must come off it.
    private void KeepOnlyTheSurplusInCarriedLog(in MinionGatherOrder gatherOrder)
    {
        if (!logPieceLookup.TryGetComponent(gatherOrder.carriedLog, out LogPiece logPiece)) return;
        logPiece.woodAmount = gatherOrder.carriedAmount;
        logPieceLookup[gatherOrder.carriedLog] = logPiece;
    }

    private void DeliverCarriedLog(ref MinionGatherOrder gatherOrder)
    {
        Entity carriedLog = gatherOrder.carriedLog;
        gatherOrder.carriedLog = Entity.Null;
        if (carriedLog == Entity.Null || !logPieceLookup.TryGetComponent(carriedLog, out LogPiece logPiece)) return;
        // Cleared first so LogCarrySystem never mistakes the delivered log for a dropped one before the destroy plays back.
        logPiece.carrier = Entity.Null;
        logPiece.woodAmount = 0;
        logPieceLookup[carriedLog] = logPiece;
        commandBuffer.DestroyEntity(carriedLog);
    }

    private bool TryGetNodePosition(Entity node, bool isBodyHaul, out float3 position)
    {
        position = default;
        if (node == Entity.Null || !transformLookup.TryGetComponent(node, out LocalTransform nodeTransform)) return false;

        if (isBodyHaul)
        {
            if (!IsHaulableCorpse(node)) return false;
        }
        else if (!resourceNodeLookup.TryGetComponent(node, out ResourceNode resourceNode) || resourceNode.remaining <= 0
                 || campLootLockedLookup.HasComponent(node))
        {
            return false;
        }

        position = nodeTransform.Position;
        return true;
    }

    private bool IsHaulableCorpse(Entity corpse)
    {
        if (!deadLookup.HasComponent(corpse) || !deadLookup.IsComponentEnabled(corpse)) return false;
        if (despawnLookup.HasComponent(corpse) && despawnLookup.IsComponentEnabled(corpse)) return false;
        if (factionLookup.TryGetComponent(corpse, out Faction faction) && faction.factionType == FactionType.Player) return false;
        return true;
    }

    private Entity FindReplacementNode(ResourceType resourceType, float3 center, Entity excluded)
    {
        Entity nearest         = Entity.Null;
        float  nearestDistance = ConstGameData.Minions.GATHER_NEXT_NODE_SEARCH_RADIUS_METRES;

        // Corpse work covers both loose bodies and grave-mound nodes; the node loop below picks up the graves.
        if (resourceType == ResourceType.Corpse)
        {
            for (int corpseIndex = 0; corpseIndex < corpseEntities.Length; corpseIndex++)
            {
                Entity candidate = corpseEntities[corpseIndex];
                if (candidate == excluded || !IsHaulableCorpse(candidate)) continue;
                float distance = PlanarDistance(corpseTransforms[corpseIndex].Position, center);
                if (distance > nearestDistance) continue;
                nearestDistance = distance;
                nearest         = candidate;
            }
        }

        // Logs on the ground first: a felled tree is cleared before the gatherers start on the next one.
        Entity nearestLog         = Entity.Null;
        float  nearestLogDistance = ConstGameData.Minions.GATHER_NEXT_NODE_SEARCH_RADIUS_METRES;
        for (int nodeIndex = 0; nodeIndex < nodeEntities.Length; nodeIndex++)
        {
            Entity candidate = nodeEntities[nodeIndex];
            if (candidate == excluded || campLootLockedLookup.HasComponent(candidate)) continue;
            if (!resourceNodeLookup.TryGetComponent(candidate, out ResourceNode candidateNode)) continue;
            if (candidateNode.resourceType != resourceType || candidateNode.remaining <= 0) continue;
            float distance = PlanarDistance(nodeTransforms[nodeIndex].Position, center);
            if (logPieceLookup.HasComponent(candidate))
            {
                if (distance > nearestLogDistance) continue;
                nearestLogDistance = distance;
                nearestLog         = candidate;
                continue;
            }
            if (distance > nearestDistance) continue;
            nearestDistance = distance;
            nearest         = candidate;
        }
        return nearestLog != Entity.Null ? nearestLog : nearest;
    }

    // Re-adding every frame would restart the behaviour, so only re-issue on a moved goal or a stale order.
    private void IssueMove(
        ref MinionGatherOrder gatherOrder, ref DynamicBuffer<UtilityActions> actions, in UnitData unitData, float3 destination)
    {
        bool goalMoved  = PlanarDistance(gatherOrder.lastIssuedDestination, destination) > ConstGameData.Minions.GATHER_GOAL_MOVED_METRES;
        bool orderStale = elapsedTime - gatherOrder.lastIssuedTime > ConstGameData.Minions.ORDER_REISSUE_INTERVAL_SECONDS;
        if (!goalMoved && !orderStale) return;

        int wanderDefIndex = BrainBlobUtils.GetActionDefIndex(ref aiConfig.Value, unitData.unitType, ActionType.Wander);
        if (wanderDefIndex < 0) return;

        actions.Add(new UtilityActions
        {
            actionType        = ActionType.Wander,
            targetEntity      = Entity.Null,
            targetPosition    = destination,
            hasTargetPosition = true,
            actionDefIndex    = wanderDefIndex,
            isPlayerOrdered   = true,
        });
        gatherOrder.lastIssuedDestination = destination;
        gatherOrder.lastIssuedTime        = elapsedTime;
    }

    private static float PlanarDistance(float3 from, float3 to) =>
        math.distance(new float2(from.x, from.z), new float2(to.x, to.z));
}
