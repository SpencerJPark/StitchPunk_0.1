using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

// CampLoop CL8 (Q-RW): pays the player once and leaves a ruin once when a rival station's Health reaches 0.
// Placeholder until the break animation (owner, 2026-12-14): the station's own meshes are hidden while its ruin stands.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[UpdateAfter(typeof(RivalSummonSystem))]
public partial struct RivalStationPayoffSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<RivalStationPayoff>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeList<Entity> destroyedStationsWithWork = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<Health> health, RefRO<RivalStationPayoff> payoff, Entity entity) in
                 SystemAPI.Query<RefRO<Health>, RefRO<RivalStationPayoff>>().WithAll<RivalWorkstation>().WithEntityAccess())
        {
            if (health.ValueRO.healthAmount > 0)
                continue;
            if (payoff.ValueRO.rewardPaid == 0 || payoff.ValueRO.ruinSpawned == 0)
                destroyedStationsWithWork.Add(entity);
        }

        if (destroyedStationsWithWork.Length == 0)
            return;

        EntityManager entityManager = state.EntityManager;
        for (int stationIndex = 0; stationIndex < destroyedStationsWithWork.Length; stationIndex++)
        {
            Entity stationEntity = destroyedStationsWithWork[stationIndex];
            RivalStationPayoff payoff = entityManager.GetComponentData<RivalStationPayoff>(stationEntity);

            if (payoff.rewardPaid == 0)
            {
                float budget = entityManager.GetComponentData<RivalWorkstation>(stationEntity).budget;
                if (TryPayReward(entityManager, ref state, budget, payoff.corpseReward))
                    payoff.rewardPaid = 1;
            }

            if (payoff.ruinSpawned == 0)
            {
                if (payoff.ruinPrefab != Entity.Null)
                {
                    LocalTransform stationTransform = entityManager.GetComponentData<LocalTransform>(stationEntity);
                    float ruinScale = 1f;
                    if (entityManager.HasComponent<LocalTransform>(payoff.ruinPrefab))
                        ruinScale = entityManager.GetComponentData<LocalTransform>(payoff.ruinPrefab).Scale;
                    Entity ruinEntity = entityManager.Instantiate(payoff.ruinPrefab);
                    entityManager.SetComponentData(ruinEntity, new LocalTransform
                    {
                        Position = stationTransform.Position,
                        Rotation = stationTransform.Rotation,
                        Scale = ruinScale,
                    });
                    payoff.spawnedRuin = ruinEntity;
                    SetStationRendered(entityManager, stationEntity, false);
                }
                payoff.ruinSpawned = 1;
            }

            entityManager.SetComponentData(stationEntity, payoff);
        }
    }

    // A scene object has no LinkedEntityGroup, so the station's rendered children are found through the Child hierarchy.
    public static void SetStationRendered(EntityManager entityManager, Entity stationEntity, bool isRendered)
    {
        NativeList<Entity> pending = new NativeList<Entity>(Allocator.Temp);
        pending.Add(stationEntity);
        while (pending.Length > 0)
        {
            Entity current = pending[pending.Length - 1];
            pending.RemoveAt(pending.Length - 1);
            if (entityManager.HasComponent<MaterialMeshInfo>(current))
                entityManager.SetComponentEnabled<MaterialMeshInfo>(current, isRendered);
            if (!entityManager.HasBuffer<Child>(current))
                continue;
            DynamicBuffer<Child> children = entityManager.GetBuffer<Child>(current, true);
            for (int childIndex = 0; childIndex < children.Length; childIndex++)
                pending.Add(children[childIndex].Value);
        }
        pending.Dispose();
    }

    private bool TryPayReward(EntityManager entityManager, ref SystemState state, float budget, int corpseReward)
    {
        if (!SystemAPI.TryGetSingletonEntity<Player>(out Entity playerEntity))
            return false;
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (!entityManager.HasBuffer<ResourceChangeRequest>(ledgerHolder))
            return false;

        DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder);
        int scrapReward = (int)math.floor(math.max(0f, budget));
        if (scrapReward > 0)
            requests.Add(new ResourceChangeRequest { resourceType = ResourceType.ScrapMetal, changeType = ResourceChangeType.Add, value = scrapReward });
        if (corpseReward > 0)
            requests.Add(new ResourceChangeRequest { resourceType = ResourceType.Corpse, changeType = ResourceChangeType.Add, value = corpseReward });
        return true;
    }
}
