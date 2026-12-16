using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Main-thread writes of a minion's gather or smelter job. In Utils so the PlayMode tests can give the same orders the player does.
public static class GatherOrderWriter
{
    public static void EndGather(EntityManager entityManager, Entity minion)
    {
        if (!entityManager.HasComponent<MinionGatherOrder>(minion)) return;
        MinionGatherOrder gatherOrder = entityManager.GetComponentData<MinionGatherOrder>(minion);
        gatherOrder.phase = GatherPhase.None;
        gatherOrder.carriedAmount = 0;
        entityManager.SetComponentData(minion, gatherOrder);
    }

    // Callers check PlayerHasDeployedWorkstation first so the warning logs once, not per minion.
    public static bool StartGather(EntityManager entityManager, Entity minion, Entity playerEntity, Entity target)
    {
        if (!entityManager.HasComponent<MinionGatherOrder>(minion)) return false;
        if (!entityManager.HasComponent<PlayerWorkstationLink>(playerEntity)) return false;
        Entity station = entityManager.GetComponentData<PlayerWorkstationLink>(playerEntity).workstation;
        if (station == Entity.Null) return false;

        ResourceType resourceType = entityManager.HasComponent<ResourceNode>(target)
            ? entityManager.GetComponentData<ResourceNode>(target).resourceType
            : ResourceType.Corpse;

        entityManager.SetComponentData(minion, new MinionGatherOrder
        {
            phase = GatherPhase.ToNode,
            node = target,
            resourceType = resourceType,
            station = station,
            harvestTimer = 0f,
            carriedAmount = 0,
            lastIssuedDestination = new float3(float.MaxValue),
            lastIssuedTime = -1000,
        });
        if (entityManager.HasComponent<MinionStandingOrder>(minion))
        {
            MinionStandingOrder standingOrder = entityManager.GetComponentData<MinionStandingOrder>(minion);
            standingOrder.type = StandingOrderType.None;
            entityManager.SetComponentData(minion, standingOrder);
        }
        if (entityManager.HasComponent<PlayerUnitBrain>(minion))
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minion, true);
        return true;
    }

    public struct StoreOrderResult
    {
        public int deliveringCount;
        public int loadingCount;
    }

    // Right-click on a store. A zombie bringing in what it holds delivers here from now on; any other one, or the same one ordered here a
    // second time, loads the caravan from it (OS-D37). With canLoad false those keep doing what they were.
    public static StoreOrderResult OrderToStore(
        EntityManager entityManager, NativeArray<Entity> minions, Entity playerEntity, Entity storeEntity, bool canLoad)
    {
        ResourceType storedType = entityManager.GetComponentData<CampStore>(storeEntity).resourceType;
        StoreOrderResult result = default;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            Entity minion = minions[minionIndex];
            if (!entityManager.HasComponent<MinionGatherOrder>(minion)) continue;
            MinionGatherOrder gatherOrder = entityManager.GetComponentData<MinionGatherOrder>(minion);
            if (BringsIn(in gatherOrder, storedType) && gatherOrder.preferredStore != storeEntity)
            {
                gatherOrder.preferredStore = storeEntity;
                entityManager.SetComponentData(minion, gatherOrder);
                result.deliveringCount++;
                continue;
            }
            if (!canLoad || !StartGather(entityManager, minion, playerEntity, storeEntity)) continue;
            MinionGatherOrder loadOrder = entityManager.GetComponentData<MinionGatherOrder>(minion);
            loadOrder.phase = GatherPhase.LoadingAtStore;
            loadOrder.resourceType = storedType;
            entityManager.SetComponentData(minion, loadOrder);
            result.loadingCount++;
        }
        return result;
    }

    private static bool BringsIn(in MinionGatherOrder gatherOrder, ResourceType resourceType)
    {
        return gatherOrder.resourceType == resourceType && gatherOrder.phase != GatherPhase.None
            && gatherOrder.phase != GatherPhase.LoadingAtStore && gatherOrder.phase != GatherPhase.CarryingToCaravan;
    }

    // One zombie runs a smelter (OpenWorldSlice OS-D33): the nearest of the ordered ones that can. The rest keep what they were doing.
    // A worker already there is sent off the job; its load goes back first.
    public static bool AssignSmelterWorker(EntityManager entityManager, NativeArray<Entity> minions, Entity playerEntity, Entity smelterEntity)
    {
        Entity nearestMinion = FindNearestThatCanWork(entityManager, minions, smelterEntity);
        if (nearestMinion == Entity.Null || !StartGather(entityManager, nearestMinion, playerEntity, smelterEntity)) return false;

        MinionGatherOrder workOrder = entityManager.GetComponentData<MinionGatherOrder>(nearestMinion);
        workOrder.phase = GatherPhase.TendingSmelter;
        entityManager.SetComponentData(nearestMinion, workOrder);

        Smelter smelter = entityManager.GetComponentData<Smelter>(smelterEntity);
        if (smelter.worker == nearestMinion) return true;
        if (smelter.worker != Entity.Null)
        {
            SendOffTheJob(entityManager, smelter.worker, smelterEntity);
            ResourceNode outputPile = entityManager.GetComponentData<ResourceNode>(smelterEntity);
            SmelterWorkRules.ReleaseWorker(ref smelter, ref outputPile);
            entityManager.SetComponentData(smelterEntity, outputPile);
        }
        smelter.worker = nearestMinion;
        entityManager.SetComponentData(smelterEntity, smelter);
        return true;
    }

    // One zombie keeps a wood generator fed (CampPower_System.md), chosen and replaced as at a smelter.
    public static bool AssignGeneratorWorker(EntityManager entityManager, NativeArray<Entity> minions, Entity playerEntity, Entity generatorEntity)
    {
        Entity nearestMinion = FindNearestThatCanWork(entityManager, minions, generatorEntity);
        if (nearestMinion == Entity.Null || !StartGather(entityManager, nearestMinion, playerEntity, generatorEntity)) return false;

        MinionGatherOrder workOrder = entityManager.GetComponentData<MinionGatherOrder>(nearestMinion);
        workOrder.phase = GatherPhase.TendingGenerator;
        workOrder.resourceType = ResourceType.Wood;
        entityManager.SetComponentData(nearestMinion, workOrder);

        GeneratorFuel fuel = entityManager.GetComponentData<GeneratorFuel>(generatorEntity);
        if (fuel.worker == nearestMinion) return true;
        if (fuel.worker != Entity.Null)
        {
            SendOffTheJob(entityManager, fuel.worker, generatorEntity);
            PowerRules.ReleaseGeneratorWorker(ref fuel);
        }
        fuel.worker = nearestMinion;
        entityManager.SetComponentData(generatorEntity, fuel);
        return true;
    }

    // Only if it is still on this job: it may have had a newer order this frame.
    private static void SendOffTheJob(EntityManager entityManager, Entity worker, Entity buildingEntity)
    {
        if (entityManager.Exists(worker) && entityManager.HasComponent<MinionGatherOrder>(worker)
            && entityManager.GetComponentData<MinionGatherOrder>(worker).node == buildingEntity)
            EndGather(entityManager, worker);
    }

    private static Entity FindNearestThatCanWork(EntityManager entityManager, NativeArray<Entity> minions, Entity buildingEntity)
    {
        float3 buildingPosition = entityManager.GetComponentData<LocalTransform>(buildingEntity).Position;
        Entity nearestMinion = Entity.Null;
        float nearestDistanceSquared = float.MaxValue;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            Entity candidate = minions[minionIndex];
            if (!entityManager.HasComponent<MinionGatherOrder>(candidate) || !entityManager.HasComponent<LocalTransform>(candidate)) continue;
            if (entityManager.HasComponent<Dead>(candidate) && entityManager.IsComponentEnabled<Dead>(candidate)) continue;
            float distanceSquared = math.distancesq(buildingPosition, entityManager.GetComponentData<LocalTransform>(candidate).Position);
            if (distanceSquared >= nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            nearestMinion = candidate;
        }
        return nearestMinion;
    }
}
