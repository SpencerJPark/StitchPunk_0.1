using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Not Burst-compiled: the horde API is managed and structural.
[UpdateInGroup(typeof(SpawnInitSystemGroup))]
[UpdateAfter(typeof(PopulationSpawnResetSystem))]
[UpdateBefore(typeof(DesignRandomizeSystem))]
public partial struct CrowdGroupInitSystem : ISystem
{
    private const int SHEPHERD_PRIORITY = 1;
    private const int MEMBER_PRIORITY = 0;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<CrowdGroup>();
    }

    public void OnUpdate(ref SystemState state)
    {
        NativeList<Entity> arrivalEntities = new NativeList<Entity>(Allocator.Temp);
        NativeList<int> arrivalGroupIds = new NativeList<int>(Allocator.Temp);
        NativeList<float3> arrivalPositions = new NativeList<float3>(Allocator.Temp);

        foreach ((RefRO<SpawnedForPopulationSlot> stamp, RefRO<LocalTransform> localTransform, Entity arrivalEntity) in
                 SystemAPI.Query<RefRO<SpawnedForPopulationSlot>, RefRO<LocalTransform>>().WithAll<NewlySpawned>().WithEntityAccess())
        {
            if (stamp.ValueRO.slotKey != PopulationSlotKeys.CrowdGroup) continue;
            arrivalEntities.Add(arrivalEntity);
            arrivalGroupIds.Add(stamp.ValueRO.districtId);
            arrivalPositions.Add(localTransform.ValueRO.Position);
        }

        if (arrivalEntities.Length == 0) return;

        NativeHashMap<int, Entity> groupEntityById = new NativeHashMap<int, Entity>(8, Allocator.Temp);
        foreach ((RefRO<CrowdGroup> crowdGroup, Entity groupEntity) in SystemAPI.Query<RefRO<CrowdGroup>>().WithEntityAccess())
        {
            groupEntityById[crowdGroup.ValueRO.groupId] = groupEntity;
        }

        EntityManager entityManager = state.EntityManager;
        for (int arrivalIndex = 0; arrivalIndex < arrivalEntities.Length; arrivalIndex++)
        {
            if (!groupEntityById.TryGetValue(arrivalGroupIds[arrivalIndex], out Entity groupEntity)) continue;

            Entity arrivalEntity = arrivalEntities[arrivalIndex];
            CrowdGroup crowdGroup = entityManager.GetComponentData<CrowdGroup>(groupEntity);

            int joinPriority = MEMBER_PRIORITY;
            bool hordeIsAlive = crowdGroup.hordeEntity != Entity.Null
                && entityManager.Exists(crowdGroup.hordeEntity)
                && entityManager.HasComponent<Horde>(crowdGroup.hordeEntity);
            if (!hordeIsAlive)
            {
                crowdGroup.hordeEntity = HordeUtils.CreateHorde(entityManager, arrivalPositions[arrivalIndex]);
                entityManager.SetComponentData(groupEntity, crowdGroup);
                joinPriority = SHEPHERD_PRIORITY;
            }

            HordeUtils.JoinHorde(entityManager, arrivalEntity, crowdGroup.hordeEntity, joinPriority);

            // District 0: a hand-placed group is never recycled.
            entityManager.SetComponentData(arrivalEntity, new Citizen
            {
                kind = PopulationKind.Filler,
                roleIndex = crowdGroup.roleIndex,
                districtId = 0,
            });

            if (entityManager.HasComponent<RandomizeDesign>(arrivalEntity))
            {
                entityManager.SetComponentEnabled<RandomizeDesign>(arrivalEntity, true);
            }
        }
    }
}
