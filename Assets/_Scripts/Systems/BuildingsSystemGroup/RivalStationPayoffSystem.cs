using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using Unity.Transforms;

// CampLoop CL8 (Q-RW): pays the player once and leaves a ruin once when a rival station's Health reaches 0. The scrap drops as piles
// around the wreck, to be carried off like any other (OpenWorldSlice OS-D19); a scene without GatheringPrefabs pays it straight away.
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
            float3 groundPosition = GroundUnder(ref state, entityManager.GetComponentData<LocalTransform>(stationEntity).Position);

            if (payoff.rewardPaid == 0)
            {
                float budget = entityManager.GetComponentData<RivalWorkstation>(stationEntity).budget;
                Entity pilePrefab = SystemAPI.TryGetSingleton(out GatheringPrefabs gatheringPrefabs) ? gatheringPrefabs.salvagePilePrefab : Entity.Null;
                int scrapReward = (int)math.floor(math.max(0f, budget));
                if (TryPayReward(entityManager, ref state, pilePrefab == Entity.Null ? scrapReward : 0, payoff.corpseReward))
                {
                    payoff.rewardPaid = 1;
                    if (pilePrefab != Entity.Null)
                        DropScrapPiles(entityManager, pilePrefab, groundPosition, scrapReward + ConstGameData.World.RIVAL_WRECK_SCRAP);
                }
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
                        Position = groundPosition,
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

    // The station's origin is its middle, so anything left behind has to find the floor.
    private float3 GroundUnder(ref SystemState state, float3 stationPosition)
    {
        if (!SystemAPI.TryGetSingleton(out PhysicsWorldSingleton physicsWorld)) return stationPosition;
        GroundProbe.TryFindGroundHeight(physicsWorld.CollisionWorld, 1u << ConstGameData.GROUND_LAYER, stationPosition, out float groundHeight);
        return new float3(stationPosition.x, groundHeight, stationPosition.z);
    }

    private static void DropScrapPiles(EntityManager entityManager, Entity pilePrefab, float3 stationPosition, int scrap)
    {
        int pileCount = (scrap + ConstGameData.World.RIVAL_LOOT_SCRAP_PER_PILE - 1) / ConstGameData.World.RIVAL_LOOT_SCRAP_PER_PILE;
        for (int pileIndex = 0; pileIndex < pileCount; pileIndex++)
        {
            float angleRadians = pileIndex * (2f * math.PI / pileCount);
            Entity pile = entityManager.Instantiate(pilePrefab);

            LocalTransform pileTransform = entityManager.GetComponentData<LocalTransform>(pilePrefab);
            pileTransform.Position = stationPosition
                + new float3(math.cos(angleRadians), 0f, math.sin(angleRadians)) * ConstGameData.World.RIVAL_LOOT_RING_METRES;
            entityManager.SetComponentData(pile, pileTransform);

            ResourceNode pileNode = entityManager.GetComponentData<ResourceNode>(pilePrefab);
            pileNode.resourceType = ResourceType.ScrapMetal;
            pileNode.remaining = math.min(ConstGameData.World.RIVAL_LOOT_SCRAP_PER_PILE, scrap - pileIndex * ConstGameData.World.RIVAL_LOOT_SCRAP_PER_PILE);
            entityManager.SetComponentData(pile, pileNode);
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

    private bool TryPayReward(EntityManager entityManager, ref SystemState state, int scrapReward, int corpseReward)
    {
        if (!SystemAPI.TryGetSingletonEntity<Player>(out Entity playerEntity))
            return false;
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (!entityManager.HasBuffer<ResourceChangeRequest>(ledgerHolder))
            return false;

        DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder);
        if (scrapReward > 0)
            requests.Add(new ResourceChangeRequest { resourceType = ResourceType.ScrapMetal, changeType = ResourceChangeType.Add, value = scrapReward });
        if (corpseReward > 0)
            requests.Add(new ResourceChangeRequest { resourceType = ResourceType.Corpse, changeType = ResourceChangeType.Add, value = corpseReward });
        return true;
    }
}
