using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// CampLoop Phase 6. Counts down to each raid and queues its raiders; RaidSpawnSystem spawns them.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct RaidWaveSystem : ISystem
{
    private const float GOLDEN_ANGLE_RADIANS = 2.399963f; // each wave comes from a different side
    private const float RAIDER_SPREAD_RADIANS = 0.15f;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<RaidSchedule>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        bool foundStation = false;
        Entity stationEntity = Entity.Null;
        float3 stationPosition = float3.zero;
        foreach ((RefRO<Workstation> workstation, RefRO<Health> health, RefRO<LocalTransform> transform, Entity entity) in
                 SystemAPI.Query<RefRO<Workstation>, RefRO<Health>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            if (workstation.ValueRO.ownerPlayer == Entity.Null || health.ValueRO.healthAmount <= 0)
                continue;
            foundStation = true;
            stationEntity = entity;
            stationPosition = transform.ValueRO.Position;
            break;
        }
        // The countdown holds while the player has no standing station (design call CL-A15).
        if (!foundStation)
            return;

        float deltaTime = SystemAPI.Time.DeltaTime;
        foreach ((RefRW<RaidSchedule> schedule, DynamicBuffer<PendingRaiderSpawn> pendingRaiders) in
                 SystemAPI.Query<RefRW<RaidSchedule>, DynamicBuffer<PendingRaiderSpawn>>())
        {
            schedule.ValueRW.secondsUntilNextRaid -= deltaTime;
            if (schedule.ValueRO.secondsUntilNextRaid > 0f)
                continue;

            int waveIndex = schedule.ValueRO.wavesLaunched;
            int raidersPerWave = schedule.ValueRO.raidersPerWave;
            for (int raiderIndex = 0; raiderIndex < raidersPerWave; raiderIndex++)
            {
                pendingRaiders.Add(new PendingRaiderSpawn
                {
                    unitType = schedule.ValueRO.raiderUnitType,
                    position = RaiderSpawnPosition(stationPosition, waveIndex, raiderIndex, raidersPerWave, schedule.ValueRO.spawnDistanceMetres),
                    targetWorkstation = stationEntity,
                    defendWithinMetres = schedule.ValueRO.raiderDefendWithinMetres,
                });
            }

            float secondsBetweenRaids = schedule.ValueRO.secondsBetweenRaids;
            if (secondsBetweenRaids <= 0f)
                secondsBetweenRaids = float.MaxValue;
            schedule.ValueRW.secondsUntilNextRaid += secondsBetweenRaids;
            schedule.ValueRW.wavesLaunched++;
        }
    }

    public static float3 RaiderSpawnPosition(float3 stationPosition, int waveIndex, int raiderIndex, int raidersPerWave, float spawnDistanceMetres)
    {
        float baseAngle = waveIndex * GOLDEN_ANGLE_RADIANS;
        float angle = baseAngle + (raiderIndex - (raidersPerWave - 1) * 0.5f) * RAIDER_SPREAD_RADIANS;
        return stationPosition + new float3(math.cos(angle), 0f, math.sin(angle)) * spawnDistanceMetres;
    }
}
