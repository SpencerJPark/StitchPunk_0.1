using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

// CampLoop CL8-3 (Q-SV): copies the raid timer and every rival station into the GameData snapshot just before PersistentSaveSystem
// serializes it. Stations are keyed by baked position (they never move; Entity ids are not stable across sessions); the engineer's
// resolve is read through its station. Not Burst-compiled: it adds a component to GameData and logs warnings.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct RaidAndRivalSaveSyncSystem : ISystem
{
    private bool warnedAboutMultipleRaidSchedules;

    public void OnCreate(ref SystemState state)
    {
        // No raid or rival requirement: load can only restore into components GameData already has, so the snapshot must exist everywhere.
        state.RequireForUpdate<GameDataTag>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();

        if (!entityManager.HasComponent<RaidAndRivalSnapshot>(gameDataEntity))
            entityManager.AddComponent<RaidAndRivalSnapshot>(gameDataEntity);

        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;

        RaidAndRivalSnapshot snapshot = default;
        snapshot.hasData = 1;

        EntityQuery raidQuery = SystemAPI.QueryBuilder().WithAll<RaidSchedule>().Build();
        int raidScheduleCount = raidQuery.CalculateEntityCount();
        if (raidScheduleCount >= 1)
        {
            NativeArray<RaidSchedule> raidSchedules = raidQuery.ToComponentDataArray<RaidSchedule>(Allocator.Temp);
            snapshot.hasRaid = 1;
            snapshot.secondsUntilNextRaid = raidSchedules[0].secondsUntilNextRaid;
            snapshot.raidWavesLaunched = raidSchedules[0].wavesLaunched;
            if (raidScheduleCount > 1 && !warnedAboutMultipleRaidSchedules)
            {
                warnedAboutMultipleRaidSchedules = true;
                Debug.LogWarning("[RaidRivalSave] More than one RaidSchedule exists; only the first one is saved.");
            }
        }

        EntityQuery engineerQuery = SystemAPI.QueryBuilder().WithAll<RivalEngineer>().Build();
        NativeArray<RivalEngineer> engineers = engineerQuery.ToComponentDataArray<RivalEngineer>(Allocator.Temp);

        EntityQuery stationQuery = SystemAPI.QueryBuilder().WithAll<RivalWorkstation, RivalStationPayoff, Health, LocalTransform>().Build();
        NativeArray<Entity> stationEntities = stationQuery.ToEntityArray(Allocator.Temp);
        for (int stationIndex = 0; stationIndex < stationEntities.Length; stationIndex++)
        {
            if (snapshot.rivalStations.Length >= snapshot.rivalStations.Capacity)
            {
                Debug.LogWarning($"[RaidRivalSave] The save holds {snapshot.rivalStations.Capacity} rival stations; {stationEntities.Length - stationIndex} were left out.");
                break;
            }

            Entity stationEntity = stationEntities[stationIndex];
            RivalWorkstation workstation = entityManager.GetComponentData<RivalWorkstation>(stationEntity);
            RivalStationPayoff payoff = entityManager.GetComponentData<RivalStationPayoff>(stationEntity);
            Health health = entityManager.GetComponentData<Health>(stationEntity);
            LocalTransform transform = entityManager.GetComponentData<LocalTransform>(stationEntity);

            RivalEngineerResolve engineerResolve = RivalEngineerResolve.Undecided;
            for (int engineerIndex = 0; engineerIndex < engineers.Length; engineerIndex++)
            {
                if (engineers[engineerIndex].rivalStation == stationEntity && engineers[engineerIndex].resolve != RivalEngineerResolve.Undecided)
                {
                    engineerResolve = engineers[engineerIndex].resolve;
                    break;
                }
            }

            snapshot.rivalStations.Add(new RivalStationSnapshotEntry
            {
                stationPosition = transform.Position,
                budget = workstation.budget,
                secondsUntilNextWave = workstation.secondsUntilNextWave,
                wavesLaunched = workstation.wavesLaunched,
                healthAmount = health.healthAmount,
                rewardPaid = payoff.rewardPaid,
                engineerResolve = engineerResolve,
            });
        }

        entityManager.SetComponentData(gameDataEntity, snapshot);
    }
}
