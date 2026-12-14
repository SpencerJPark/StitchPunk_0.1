using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

// CampLoop Phases 6-7. Spawns raiders where RaidWaveSystem or RivalSummonSystem put them; the summon spawner is minion-only, and UnitSpawner places units out of view at random.
[UpdateInGroup(typeof(SpawnSystemGroup))]
public partial struct RaidSpawnSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<UnitDataLibrary>();
        // Any PendingRaiderSpawn buffer, so a rival station runs without a RaidSchedule in the scene.
        state.RequireForUpdate<PendingRaiderSpawn>();
    }

    public void OnUpdate(ref SystemState state)
    {
        bool anyRaiderWaiting = false;
        foreach (DynamicBuffer<PendingRaiderSpawn> waitingRaiders in SystemAPI.Query<DynamicBuffer<PendingRaiderSpawn>>())
        {
            if (waitingRaiders.IsEmpty)
                continue;
            anyRaiderWaiting = true;
            break;
        }
        if (!anyRaiderWaiting)
            return;

        Entity libraryEntity = SystemAPI.GetSingletonEntity<UnitDataLibrary>();
        DynamicBuffer<UnitPrefabEntry> prefabs = SystemAPI.GetBuffer<UnitPrefabEntry>(libraryEntity);

        EntityCommandBuffer ecb = new EntityCommandBuffer(Allocator.Temp);
        int spawnedCount = 0;
        foreach (DynamicBuffer<PendingRaiderSpawn> pendingRaiders in SystemAPI.Query<DynamicBuffer<PendingRaiderSpawn>>())
        {
            for (int index = 0; index < pendingRaiders.Length; index++)
            {
                PendingRaiderSpawn pendingRaider = pendingRaiders[index];
                Entity bodyPrefab = FindBodyPrefab(prefabs, pendingRaider.unitType);
                if (bodyPrefab == Entity.Null)
                {
                    UnityEngine.Debug.LogWarning($"[Raid] No body prefab for {pendingRaider.unitType} in the unit library; raider dropped.");
                    continue;
                }

                Entity newBody = ecb.Instantiate(bodyPrefab);
                ecb.SetComponent(newBody, LocalTransform.FromPosition(pendingRaider.position));
                ecb.AddComponent(newBody, new PoolOwner { unitType = pendingRaider.unitType });
                ecb.SetComponentEnabled<NewlySpawned>(newBody, true);
                ecb.SetComponentEnabled<ActionRequest>(newBody, true);
                ecb.AddComponent(newBody, new RaidAttacker
                {
                    targetWorkstation = pendingRaider.targetWorkstation,
                    defendWithinMetres = pendingRaider.defendWithinMetres,
                });
                spawnedCount++;
            }

            pendingRaiders.Clear();
        }

        ecb.Playback(state.EntityManager);
        ecb.Dispose();

        if (spawnedCount > 0)
            UnityEngine.Debug.Log($"[Raid] {spawnedCount} raiders spawned.");
    }

    private static Entity FindBodyPrefab(DynamicBuffer<UnitPrefabEntry> prefabs, UnitType unitType)
    {
        for (int index = 0; index < prefabs.Length; index++)
        {
            if (prefabs[index].unitType == unitType)
                return prefabs[index].bodyPrefab;
        }
        return Entity.Null;
    }
}
