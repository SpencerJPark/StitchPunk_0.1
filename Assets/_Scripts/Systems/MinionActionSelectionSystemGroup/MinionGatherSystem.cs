using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Drives the harvest -> carry one load -> deposit loop for player minions by emitting Wander options,
// exactly like MinionStandingOrderSystem. Single-threaded on purpose: nodes, corpses and the player
// ledger are shared across minions, so parallel writes would race.
// Loads go to the nearest store at camp for that resource with room, else the caravan (OS-D35, CampStorage).
// Trees (TreeFelling) are chopped through instead of harvested per trip; once they topple into logs, each trip picks up
// one whole log, carries it (LogCarrySystem keeps it in the zombie's arms) and delivers its wood (OS-D30).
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
    private ComponentLookup<PlacedResourceNode>      _placedResourceNodeLookup;
    private ComponentLookup<LogPiece>                _logPieceLookup;
    private ComponentLookup<TreeFelling>             _treeFellingLookup;
    private ComponentLookup<LocalTransform>          _transformLookup;
    private ComponentLookup<ResourceNode>            _resourceNodeLookup;
    private ComponentLookup<Workstation>             _workstationLookup;
    private CampStorage                              _campStorage;
    private ComponentLookup<ResourceLedgerLink>      _resourceLedgerLinkLookup;
    private EntityQuery                              _resourceNodeQuery;
    private EntityQuery                              _corpseQuery;
    private EntityQuery                              _campStoreQuery;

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
        _placedResourceNodeLookup = state.GetComponentLookup<PlacedResourceNode>(true);
        _logPieceLookup     = state.GetComponentLookup<LogPiece>(false);
        _treeFellingLookup  = state.GetComponentLookup<TreeFelling>(false);
        _transformLookup    = state.GetComponentLookup<LocalTransform>(true);
        _resourceNodeLookup = state.GetComponentLookup<ResourceNode>(false);
        _workstationLookup  = state.GetComponentLookup<Workstation>(true);
        _campStorage.CreateLookups(ref state);
        _campStoreQuery     = CampStorage.BuildStoreQuery(ref state);
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        // No smelters: their scrap belongs to the assigned worker, so a scrap gatherer never wanders onto one.
        _resourceNodeQuery  = SystemAPI.QueryBuilder().WithAll<ResourceNode, LocalTransform>().WithNone<Smelter>().Build();
        _corpseQuery        = SystemAPI.QueryBuilder().WithAll<Dead, UnitData, Faction, LocalTransform>().Build();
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
        _placedResourceNodeLookup.Update(ref state);
        _logPieceLookup.Update(ref state);
        _treeFellingLookup.Update(ref state);
        _transformLookup.Update(ref state);
        _resourceNodeLookup.Update(ref state);
        _workstationLookup.Update(ref state);
        _campStorage.Refresh(ref state, _campStoreQuery);
        _resourceLedgerLinkLookup.Update(ref state);

        NativeArray<Entity>         nodeEntities  = _resourceNodeQuery.ToEntityArray(Allocator.TempJob);
        NativeArray<LocalTransform> nodeTransforms = _resourceNodeQuery.ToComponentDataArray<LocalTransform>(Allocator.TempJob);
        NativeArray<Entity>         corpseEntities  = _corpseQuery.ToEntityArray(Allocator.TempJob);
        NativeArray<LocalTransform> corpseTransforms = _corpseQuery.ToComponentDataArray<LocalTransform>(Allocator.TempJob);

        EntityCommandBuffer commandBuffer = SystemAPI
            .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(state.WorldUnmanaged);

        JobHandle gatherHandle = new MinionGatherJob
        {
            campLootLockedLookup = _campLootLockedLookup,
            deadLookup          = _deadLookup,
            despawnLookup       = _despawnLookup,
            factionLookup       = _factionLookup,
            harvestableNodeKeyLookup = _harvestableNodeKeyLookup,
            keepWhenEmptiedLookup = _keepWhenEmptiedLookup,
            placedResourceNodeLookup = _placedResourceNodeLookup,
            logPieceLookup      = _logPieceLookup,
            treeFellingLookup   = _treeFellingLookup,
            transformLookup     = _transformLookup,
            resourceNodeLookup  = _resourceNodeLookup,
            workstationLookup   = _workstationLookup,
            campStorage         = _campStorage,
            resourceLedgerLinkLookup = _resourceLedgerLinkLookup,
            nodeEntities        = nodeEntities,
            nodeTransforms      = nodeTransforms,
            corpseEntities      = corpseEntities,
            corpseTransforms    = corpseTransforms,
            commandBuffer       = commandBuffer,
            aiConfig            = SystemAPI.GetSingleton<BrainLibrary>().blob,
            elapsedTime         = SystemAPI.Time.ElapsedTime,
            deltaTime           = SystemAPI.Time.DeltaTime,
        }.Schedule(state.Dependency);

        gatherHandle = nodeEntities.Dispose(gatherHandle);
        gatherHandle = nodeTransforms.Dispose(gatherHandle);
        gatherHandle = corpseEntities.Dispose(gatherHandle);
        gatherHandle = corpseTransforms.Dispose(gatherHandle);
        state.Dependency = gatherHandle;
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
    public CampStorage                                      campStorage;
    [ReadOnly] public ComponentLookup<ResourceLedgerLink>   resourceLedgerLinkLookup;
    [ReadOnly] public ComponentLookup<CampLootLocked>       campLootLockedLookup;
    [ReadOnly] public ComponentLookup<Dead>                 deadLookup;
    [ReadOnly] public ComponentLookup<Faction>              factionLookup;
    [ReadOnly] public ComponentLookup<HarvestableNodeKey>   harvestableNodeKeyLookup;
    [ReadOnly] public ComponentLookup<KeepWhenEmptied>      keepWhenEmptiedLookup;
    [ReadOnly] public ComponentLookup<PlacedResourceNode>   placedResourceNodeLookup;
    [ReadOnly] public ComponentLookup<LocalTransform>       transformLookup;
    [ReadOnly] public ComponentLookup<Workstation>          workstationLookup;
    [ReadOnly] public NativeArray<Entity>                   nodeEntities;
    [ReadOnly] public NativeArray<LocalTransform>           nodeTransforms;
    [ReadOnly] public NativeArray<Entity>                   corpseEntities;
    [ReadOnly] public NativeArray<LocalTransform>           corpseTransforms;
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
        // The other phases are MinionSmelterWorkSystem's and MinionCaravanLoadSystem's.
        if (gatherOrder.phase != GatherPhase.ToNode && gatherOrder.phase != GatherPhase.Harvesting && gatherOrder.phase != GatherPhase.ToStation) return;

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
            if (gatherOrder.carriedAmount > 0)
            {
                CampStorage.Home home = new CampStorage.Home
                {
                    ledger        = ResourceLedger.HolderOf(workstation.ownerPlayer, in resourceLedgerLinkLookup),
                    campCentre    = stationTransform.Position,
                    handOverPoint = dropPoint,
                };
                CampStorage.Place dropOff = campStorage.FindDropOff(in home, gatherOrder.resourceType, transform.Position, gatherOrder.preferredStore);
                if (!dropOff.IsReachedFrom(transform.Position))
                {
                    IssueMove(ref gatherOrder, ref actions, unitData, dropOff.standPosition);
                    return;
                }
                if (!campStorage.TryDeliver(in dropOff, gatherOrder.resourceType, gatherOrder.carriedAmount, out int delivered))
                    return; // keep carrying until the ledger exists
                gatherOrder.carriedAmount -= delivered;
                if (gatherOrder.carriedAmount > 0) return; // full now: the rest goes to the next store, or waits at the caravan for room
                DeliverCarriedLog(ref gatherOrder);
            }
            // A null node here means the last one emptied with nothing nearby: the work is finished.
            gatherOrder.phase = gatherOrder.node == Entity.Null ? GatherPhase.None : GatherPhase.ToNode;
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
            // One the scene was built with is put away by PlacedNodePutAwaySystem.
            if (nodeEmptied && !harvestableNodeKeyLookup.HasComponent(harvestedNode) && !keepWhenEmptiedLookup.HasComponent(harvestedNode)
                && !placedResourceNodeLookup.HasComponent(harvestedNode)) commandBuffer.DestroyEntity(harvestedNode);
        }

        // Pick the follow-up now: after the node is gone its position is no longer known.
        if (nodeEmptied)
            gatherOrder.node = FindReplacementNode(gatherOrder.resourceType, nodePosition, harvestedNode);

        gatherOrder.carriedAmount = taken;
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

    private void IssueMove(
        ref MinionGatherOrder gatherOrder, ref DynamicBuffer<UtilityActions> actions, in UnitData unitData, float3 destination)
    {
        GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime, destination);
    }

    private static float PlanarDistance(float3 from, float3 to) =>
        math.distance(new float2(from.x, from.z), new float2(to.x, to.z));
}
