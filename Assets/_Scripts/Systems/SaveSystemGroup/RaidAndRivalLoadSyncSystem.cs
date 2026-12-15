using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// CampLoop CL8-3 (Q-SV): after PersistentLoadSystem patches the GameData snapshot, applies it to the live raid schedule and rival
// stations. Stations are matched by baked position (they never move; Entity ids are not stable across sessions); engineers are
// matched through their station. A save also sets hasData with snapshot == live, so every write below is a no-op in that case.
// Not Burst-compiled, like its save twin.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(PersistentLoadSystem))]
public partial struct RaidAndRivalLoadSyncSystem : ISystem
{
    private const float StationMatchDistanceSquared = 0.25f;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameDataTag>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        if (!entityManager.HasComponent<RaidAndRivalSnapshot>(gameDataEntity))
            return;

        RaidAndRivalSnapshot snapshot = entityManager.GetComponentData<RaidAndRivalSnapshot>(gameDataEntity);
        if (snapshot.hasData == 0)
            return;

        snapshot.hasData = 0;
        entityManager.SetComponentData(gameDataEntity, snapshot);

        EntityQuery raidQuery = SystemAPI.QueryBuilder().WithAll<RaidSchedule>().Build();
        if (snapshot.hasRaid == 1 && !raidQuery.IsEmpty)
        {
            NativeArray<Entity> raidEntities = raidQuery.ToEntityArray(Allocator.Temp);
            RaidSchedule raidSchedule = entityManager.GetComponentData<RaidSchedule>(raidEntities[0]);
            raidSchedule.secondsUntilNextRaid = snapshot.secondsUntilNextRaid;
            raidSchedule.wavesLaunched = snapshot.raidWavesLaunched;
            entityManager.SetComponentData(raidEntities[0], raidSchedule);
        }

        EntityQuery stationQuery = SystemAPI.QueryBuilder().WithAll<RivalWorkstation, RivalStationPayoff, Health, LocalTransform>().Build();
        NativeArray<Entity> stationEntities = stationQuery.ToEntityArray(Allocator.Temp);
        NativeArray<bool> stationMatched = new NativeArray<bool>(stationEntities.Length, Allocator.Temp);

        EntityQuery engineerQuery = SystemAPI.QueryBuilder().WithAll<RivalEngineer>().Build();
        NativeArray<Entity> engineerEntities = engineerQuery.ToEntityArray(Allocator.Temp);
        NativeList<Entity> engineersToRemoveGuardPostFrom = new NativeList<Entity>(Allocator.Temp);
        NativeList<Entity> ruinsToDestroy = new NativeList<Entity>(Allocator.Temp);

        for (int entryIndex = 0; entryIndex < snapshot.rivalStations.Length; entryIndex++)
        {
            RivalStationSnapshotEntry entry = snapshot.rivalStations[entryIndex];

            int matchedIndex = -1;
            for (int stationIndex = 0; stationIndex < stationEntities.Length; stationIndex++)
            {
                if (stationMatched[stationIndex])
                    continue;
                float3 livePosition = entityManager.GetComponentData<LocalTransform>(stationEntities[stationIndex]).Position;
                if (math.distancesq(livePosition, entry.stationPosition) <= StationMatchDistanceSquared)
                {
                    matchedIndex = stationIndex;
                    break;
                }
            }

            if (matchedIndex < 0)
            {
                Debug.LogWarning($"[RaidRivalLoad] No rival station at {entry.stationPosition}; its saved state was skipped.");
                continue;
            }

            stationMatched[matchedIndex] = true;
            Entity stationEntity = stationEntities[matchedIndex];

            RivalWorkstation workstation = entityManager.GetComponentData<RivalWorkstation>(stationEntity);
            workstation.budget = entry.budget;
            workstation.secondsUntilNextWave = entry.secondsUntilNextWave;
            workstation.wavesLaunched = entry.wavesLaunched;
            entityManager.SetComponentData(stationEntity, workstation);

            Health health = entityManager.GetComponentData<Health>(stationEntity);
            bool savedDestroyed = entry.healthAmount <= 0;
            bool liveDestroyed = health.healthAmount <= 0;
            health.healthAmount = entry.healthAmount;
            entityManager.SetComponentData(stationEntity, health);

            RivalStationPayoff payoff = entityManager.GetComponentData<RivalStationPayoff>(stationEntity);
            payoff.rewardPaid = entry.rewardPaid;
            if (savedDestroyed && !liveDestroyed)
            {
                // Rewards are already paid in the save, so the payoff system only lays the ruin again.
                payoff.ruinSpawned = 0;
            }
            else if (!savedDestroyed && liveDestroyed)
            {
                if (payoff.spawnedRuin != Entity.Null && entityManager.Exists(payoff.spawnedRuin))
                    ruinsToDestroy.Add(payoff.spawnedRuin);
                payoff.spawnedRuin = Entity.Null;
                payoff.ruinSpawned = 0;
                RivalStationPayoffSystem.SetStationRendered(entityManager, stationEntity, true);
            }
            entityManager.SetComponentData(stationEntity, payoff);

            for (int engineerIndex = 0; engineerIndex < engineerEntities.Length; engineerIndex++)
            {
                Entity engineerEntity = engineerEntities[engineerIndex];
                RivalEngineer engineer = entityManager.GetComponentData<RivalEngineer>(engineerEntity);
                if (engineer.rivalStation != stationEntity || engineer.resolve == entry.engineerResolve)
                    continue;

                engineer.resolve = entry.engineerResolve;
                entityManager.SetComponentData(engineerEntity, engineer);
                // The awareness system only drops the leash when it decides itself, so a restored decision must drop it here.
                if (entry.engineerResolve != RivalEngineerResolve.Undecided && entityManager.HasComponent<GuardPost>(engineerEntity))
                    engineersToRemoveGuardPostFrom.Add(engineerEntity);
            }
        }

        for (int ruinIndex = 0; ruinIndex < ruinsToDestroy.Length; ruinIndex++)
            entityManager.DestroyEntity(ruinsToDestroy[ruinIndex]);
        for (int engineerIndex = 0; engineerIndex < engineersToRemoveGuardPostFrom.Length; engineerIndex++)
            entityManager.RemoveComponent<GuardPost>(engineersToRemoveGuardPostFrom[engineerIndex]);
    }
}
