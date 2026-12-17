using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// The part of the camp record that lies on the ground: logs, dropped scrap, and what is left in the rocks, graves and wrecks the scene was
// built with. Main thread; CampSaveCapture and CampRestoreSystem call it.
public static class GroundSave
{
    public static GroundRecord Capture(EntityManager entityManager)
    {
        List<LooseItemRecord> looseItems = new List<LooseItemRecord>();
        CaptureLogs(entityManager, looseItems);
        CaptureLogsOfFallingTrees(entityManager, looseItems);
        CaptureSalvagePiles(entityManager, looseItems);
        return new GroundRecord { hasData = true, looseItems = looseItems.ToArray(), placedNodes = CapturePlacedNodes(entityManager) };
    }

    // Returns the spawned items in the record's order, Entity.Null where one could not be spawned.
    public static Entity[] Restore(EntityManager entityManager, GroundRecord ground)
    {
        // An older save says nothing about the ground, so it stays as it is.
        if (ground == null || !ground.hasData) return Array.Empty<Entity>();

        RestoreTrees(entityManager);
        RestorePlacedNodes(entityManager, ground.placedNodes);
        DestroyAll<LogPiece>(entityManager);
        DestroyAll<SalvagePile>(entityManager);
        return SpawnLooseItems(entityManager, ground.looseItems);
    }

    // After the zombies have their jobs back. A log whose zombie is gone stays on the ground.
    public static void GiveCarriedLogsBack(EntityManager entityManager, GroundRecord ground, Entity[] looseItems)
    {
        using (EntityQuery zombieQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PersistId>(), ComponentType.ReadWrite<MinionGatherOrder>()))
        using (NativeArray<Entity> zombies = zombieQuery.ToEntityArray(Allocator.Temp))
        {
            for (int itemIndex = 0; itemIndex < looseItems.Length; itemIndex++)
            {
                LooseItemRecord record = ground.looseItems[itemIndex];
                if (looseItems[itemIndex] == Entity.Null || string.IsNullOrEmpty(record.carrierPersistId)) continue;
                Unity.Entities.Hash128 carrierId = new Unity.Entities.Hash128(record.carrierPersistId);
                foreach (Entity zombie in zombies)
                    if (entityManager.GetComponentData<PersistId>(zombie).value == carrierId) PutLogInArms(entityManager, looseItems[itemIndex], zombie);
            }
        }
    }

    private static void CaptureLogs(EntityManager entityManager, List<LooseItemRecord> records)
    {
        using (EntityQuery logQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<LogPiece>(), ComponentType.ReadOnly<LocalTransform>()))
        using (NativeArray<Entity> logs = logQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity log in logs)
            {
                LogPiece logPiece = entityManager.GetComponentData<LogPiece>(log);
                if (logPiece.woodAmount <= 0) continue;
                LocalTransform transform = entityManager.GetComponentData<LocalTransform>(log);
                bool isCarried = entityManager.HasComponent<PersistId>(logPiece.carrier);
                records.Add(new LooseItemRecord
                {
                    isLog = true,
                    // Where it would land, in case its zombie is not there when the save is loaded.
                    position = isCarried ? transform.Position - math.up() * ConstGameData.Gathering.LOG_CARRY_HEIGHT_METRES : transform.Position,
                    rotation = transform.Rotation,
                    amount = logPiece.woodAmount,
                    carrierPersistId = isCarried ? entityManager.GetComponentData<PersistId>(logPiece.carrier).value.ToString() : "",
                });
            }
        }
    }

    // Already a stump in the tree ledger, with no logs yet: saved as the logs it is about to break into (TreeFellingSystem).
    private static void CaptureLogsOfFallingTrees(EntityManager entityManager, List<LooseItemRecord> records)
    {
        using (EntityQuery treeQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TreeFelling>(), ComponentType.ReadOnly<LocalToWorld>()))
        using (NativeArray<Entity> trees = treeQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity tree in trees)
            {
                TreeFelling felling = entityManager.GetComponentData<TreeFelling>(tree);
                if (felling.phase != TreeFellingPhase.Toppling || felling.woodForLogs <= 0) continue;
                float3 treePosition = entityManager.GetComponentData<LocalToWorld>(tree).Position;
                uint treeSeed = TreeFellingRules.TreeSeed(treePosition);
                int logCount = TreeFellingRules.LogCountForWood(treeSeed, felling.woodForLogs);
                for (int logIndex = 0; logIndex < logCount; logIndex++)
                {
                    records.Add(new LooseItemRecord
                    {
                        isLog = true,
                        position = TreeFellingRules.LogPosition(treePosition, felling.fallDirection, felling.fallenTrunkLengthMetres, logIndex, logCount),
                        rotation = TreeFellingRules.LogRotation(felling.fallDirection, treeSeed, logIndex),
                        amount = TreeFellingRules.WoodForLog(felling.woodForLogs, logCount, logIndex),
                        carrierPersistId = "",
                    });
                }
            }
        }
    }

    private static void CaptureSalvagePiles(EntityManager entityManager, List<LooseItemRecord> records)
    {
        using (EntityQuery pileQuery = entityManager.CreateEntityQuery(
            ComponentType.ReadOnly<SalvagePile>(), ComponentType.ReadOnly<ResourceNode>(), ComponentType.ReadOnly<LocalTransform>()))
        using (NativeArray<Entity> piles = pileQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity pile in piles)
            {
                int remaining = entityManager.GetComponentData<ResourceNode>(pile).remaining;
                if (remaining <= 0) continue;
                LocalTransform transform = entityManager.GetComponentData<LocalTransform>(pile);
                records.Add(new LooseItemRecord { position = transform.Position, rotation = transform.Rotation, amount = remaining, carrierPersistId = "" });
            }
        }
    }

    private static PlacedNodeRecord[] CapturePlacedNodes(EntityManager entityManager)
    {
        List<PlacedNodeRecord> records = new List<PlacedNodeRecord>();
        using (EntityQuery placedQuery = PlacedNodeQuery(entityManager))
        using (NativeArray<Entity> placedNodes = placedQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity node in placedNodes)
            {
                records.Add(new PlacedNodeRecord
                {
                    nodeKey = entityManager.GetComponentData<PlacedResourceNode>(node).nodeKey,
                    remaining = entityManager.GetComponentData<ResourceNode>(node).remaining,
                });
            }
        }
        return records.ToArray();
    }

    private static void RestorePlacedNodes(EntityManager entityManager, PlacedNodeRecord[] records)
    {
        using (EntityQuery placedQuery = PlacedNodeQuery(entityManager))
        using (NativeArray<Entity> placedNodes = placedQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity node in placedNodes)
            {
                uint nodeKey = entityManager.GetComponentData<PlacedResourceNode>(node).nodeKey;
                foreach (PlacedNodeRecord record in records)
                {
                    if (record.nodeKey != nodeKey) continue;
                    ResourceNode resourceNode = entityManager.GetComponentData<ResourceNode>(node);
                    resourceNode.remaining = record.remaining;
                    entityManager.SetComponentData(node, resourceNode);
                    // Emptied ones are put away again by PlacedNodePutAwaySystem.
                    if (record.remaining > 0 && entityManager.HasComponent<Disabled>(node)) PlacedNodePutAwaySystem.SetInWorld(entityManager, node, true);
                }
            }
        }
    }

    private static EntityQuery PlacedNodeQuery(EntityManager entityManager)
    {
        return new EntityQueryBuilder(Allocator.Temp)
            .WithAll<PlacedResourceNode, ResourceNode>()
            .WithOptions(EntityQueryOptions.IncludeDisabledEntities)
            .Build(entityManager);
    }

    // The ledger only ever turns trees into stumps, so one felled since the save would stay down with its logs removed.
    private static void RestoreTrees(EntityManager entityManager)
    {
        using (EntityQuery ledgerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<HarvestedNodeLedger>()))
        using (EntityQuery treeQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<HarvestableNodeKey, TreeFelling, ResourceNode>().WithPresent<HarvestedNodeStump>().Build(entityManager))
        using (NativeArray<Entity> trees = treeQuery.ToEntityArray(Allocator.Temp))
        {
            if (ledgerQuery.IsEmptyIgnoreFilter) return;
            DynamicBuffer<HarvestedNodeLedgerEntry> ledger = entityManager.GetBuffer<HarvestedNodeLedgerEntry>(ledgerQuery.GetSingletonEntity(), true);
            foreach (Entity tree in trees)
            {
                HarvestableNodeKey nodeKey = entityManager.GetComponentData<HarvestableNodeKey>(tree);
                bool isCut = HarvestedNodeMath.IndexOfKey(in ledger, nodeKey.nodeKey) >= 0;

                ResourceNode wood = entityManager.GetComponentData<ResourceNode>(tree);
                wood.remaining = isCut ? 0 : nodeKey.fullAmount;
                entityManager.SetComponentData(tree, wood);
                entityManager.SetComponentEnabled<HarvestedNodeStump>(tree, isCut);

                TreeFelling felling = entityManager.GetComponentData<TreeFelling>(tree);
                felling.phase = isCut ? TreeFellingPhase.Felled : TreeFellingPhase.Standing;
                felling.choppedWood = 0f;
                felling.toppleElapsedSeconds = 0f;
                felling.woodForLogs = 0;
                entityManager.SetComponentData(tree, felling);
            }
        }
    }

    // As an array: destroying by query refuses an entity whose linked children are not in the query too.
    private static void DestroyAll<TMarker>(EntityManager entityManager) where TMarker : unmanaged, IComponentData
    {
        using (EntityQuery query = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TMarker>()))
        using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
        {
            entityManager.DestroyEntity(entities);
        }
    }

    private static Entity[] SpawnLooseItems(EntityManager entityManager, LooseItemRecord[] records)
    {
        Entity[] looseItems = new Entity[records.Length];
        GatheringPrefabs prefabs = default;
        using (EntityQuery prefabQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<GatheringPrefabs>()))
        {
            if (!prefabQuery.IsEmptyIgnoreFilter) prefabs = prefabQuery.GetSingleton<GatheringPrefabs>();
        }
        for (int itemIndex = 0; itemIndex < records.Length; itemIndex++)
        {
            LooseItemRecord record = records[itemIndex];
            Entity prefab = record.isLog ? prefabs.logPrefab : prefabs.salvagePilePrefab;
            if (prefab == Entity.Null)
            {
                Debug.LogWarning($"[GroundSave] This scene's GatheringPrefabs has no {(record.isLog ? "log" : "salvage pile")}: {record.amount} left out.");
                continue;
            }

            Entity item = entityManager.Instantiate(prefab);
            LocalTransform transform = entityManager.GetComponentData<LocalTransform>(prefab);
            transform.Position = record.position;
            transform.Rotation = record.rotation;
            entityManager.SetComponentData(item, transform);
            ResourceNode resourceNode = entityManager.GetComponentData<ResourceNode>(item);
            resourceNode.resourceType = record.isLog ? ResourceType.Wood : ResourceType.ScrapMetal;
            resourceNode.remaining = record.amount;
            entityManager.SetComponentData(item, resourceNode);
            if (record.isLog) entityManager.SetComponentData(item, new LogPiece { woodAmount = record.amount, carrier = Entity.Null });
            looseItems[itemIndex] = item;
        }
        return looseItems;
    }

    private static void PutLogInArms(EntityManager entityManager, Entity log, Entity zombie)
    {
        MinionGatherOrder order = entityManager.GetComponentData<MinionGatherOrder>(zombie);
        order.carriedLog = log;
        entityManager.SetComponentData(zombie, order);

        LogPiece logPiece = entityManager.GetComponentData<LogPiece>(log);
        logPiece.carrier = zombie;
        entityManager.SetComponentData(log, logPiece);
        // Nothing left on the ground to gather; LogCarrySystem moves it with the zombie.
        ResourceNode resourceNode = entityManager.GetComponentData<ResourceNode>(log);
        resourceNode.remaining = 0;
        entityManager.SetComponentData(log, resourceNode);
        LocalTransform transform = entityManager.GetComponentData<LocalTransform>(log);
        transform.Position += math.up() * ConstGameData.Gathering.LOG_CARRY_HEIGHT_METRES;
        entityManager.SetComponentData(log, transform);
    }
}
