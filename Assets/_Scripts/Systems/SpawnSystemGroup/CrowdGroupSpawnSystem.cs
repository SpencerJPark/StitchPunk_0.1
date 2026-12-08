using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

[BurstCompile]
[UpdateInGroup(typeof(SpawnSystemGroup))]
[UpdateBefore(typeof(UnitSpawnerSystem))]
public partial struct CrowdGroupSpawnSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<CrowdGroup>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeList<Entity> groupsToSpawn = new NativeList<Entity>(Allocator.Temp);

        // UnitSpawner is usually disabled, so the query must not filter on its enabled state.
        foreach ((RefRO<CrowdGroup> crowdGroup, Entity groupEntity) in
                 SystemAPI.Query<RefRO<CrowdGroup>>().WithPresent<UnitSpawner>().WithEntityAccess())
        {
            if (crowdGroup.ValueRO.hasSpawned || crowdGroup.ValueRO.memberCount <= 0) continue;
            groupsToSpawn.Add(groupEntity);
        }

        EntityManager entityManager = state.EntityManager;
        for (int groupIndex = 0; groupIndex < groupsToSpawn.Length; groupIndex++)
        {
            Entity groupEntity = groupsToSpawn[groupIndex];
            CrowdGroup crowdGroup = entityManager.GetComponentData<CrowdGroup>(groupEntity);
            UnitSpawner unitSpawner = entityManager.GetComponentData<UnitSpawner>(groupEntity);

            unitSpawner.spawnCount = crowdGroup.memberCount;
            unitSpawner.populationSlotKey = PopulationSlotKeys.CrowdGroup;
            unitSpawner.districtId = crowdGroup.groupId;
            entityManager.SetComponentData(groupEntity, unitSpawner);
            entityManager.SetComponentEnabled<UnitSpawner>(groupEntity, true);

            crowdGroup.hasSpawned = true;
            entityManager.SetComponentData(groupEntity, crowdGroup);
        }

        groupsToSpawn.Dispose();
    }
}
