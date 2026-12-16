using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// CampLoop Phase 6. Counts down to each raid and queues its raiders; RaidSpawnSystem spawns them. Raids grow, and end for good once every
// rival station in the scene has fallen (OpenWorldSlice OS-D19). A scene without one keeps its raids.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct RaidWaveSystem : ISystem
{
    private const float GOLDEN_ANGLE_RADIANS = 2.399963f; // each wave comes from a different side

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
        if (!foundStation || EveryRivalStationHasFallen(ref state))
            return;

        float deltaTime = SystemAPI.Time.DeltaTime;
        bool raidSetOut = false;
        foreach ((RefRW<RaidSchedule> schedule, DynamicBuffer<PendingRaiderSpawn> pendingRaiders) in
                 SystemAPI.Query<RefRW<RaidSchedule>, DynamicBuffer<PendingRaiderSpawn>>())
        {
            schedule.ValueRW.secondsUntilNextRaid -= deltaTime;
            if (schedule.ValueRO.secondsUntilNextRaid > 0f)
                continue;

            int waveIndex = schedule.ValueRO.wavesLaunched;
            int raidersPerWave = RaidersInWave(schedule.ValueRO.raidersPerWave, waveIndex);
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
            raidSetOut = true;
        }

        if (raidSetOut)
        {
            EntityCommandBuffer soundCommandBuffer = new EntityCommandBuffer(Allocator.Temp);
            SoundUtil.Play(ref soundCommandBuffer, SoundType.RaidWarning, stationPosition);
            soundCommandBuffer.Playback(state.EntityManager);
            soundCommandBuffer.Dispose();
        }
    }

    public static int RaidersInWave(int raidersInFirstWave, int waveIndex)
    {
        int grownWave = raidersInFirstWave + waveIndex / ConstGameData.World.RAIDS_PER_EXTRA_RAIDER;
        return math.min(grownWave, math.max(raidersInFirstWave, ConstGameData.World.MOST_RAIDERS_PER_WAVE));
    }

    private bool EveryRivalStationHasFallen(ref SystemState state)
    {
        bool foundRival = false;
        foreach (RefRO<Health> rivalHealth in SystemAPI.Query<RefRO<Health>>().WithAll<RivalWorkstation>())
        {
            if (rivalHealth.ValueRO.healthAmount > 0)
                return false;
            foundRival = true;
        }
        return foundRival;
    }

    public static float3 RaiderSpawnPosition(float3 stationPosition, int waveIndex, int raiderIndex, int raidersPerWave, float spawnDistanceMetres)
    {
        float baseAngle = waveIndex * GOLDEN_ANGLE_RADIANS;
        float angle = baseAngle + (raiderIndex - (raidersPerWave - 1) * 0.5f) * ConstGameData.World.RAIDER_SPREAD_RADIANS;
        return stationPosition + new float3(math.cos(angle), 0f, math.sin(angle)) * spawnDistanceMetres;
    }
}
