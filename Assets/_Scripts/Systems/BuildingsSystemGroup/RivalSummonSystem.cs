using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// CampLoop Phase 7: the rival station's summon loop, a timer plus a budget instead of a ledger (CL-A7);
// RaidSpawnSystem spawns what it queues.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct RivalSummonSystem : ISystem
{
    private const float ZOMBIE_SPACING_METRES = 1.2f; // a row across the spawn point so they do not stack

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<RivalWorkstation>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        bool foundPlayerStation = false;
        Entity playerStationEntity = Entity.Null;
        foreach ((RefRO<Workstation> workstation, RefRO<Health> health, RefRO<LocalTransform> transform, Entity entity) in
                 SystemAPI.Query<RefRO<Workstation>, RefRO<Health>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            if (workstation.ValueRO.ownerPlayer == Entity.Null || health.ValueRO.healthAmount <= 0)
                continue;
            foundPlayerStation = true;
            playerStationEntity = entity;
            break;
        }

        float deltaTime = SystemAPI.Time.DeltaTime;
        foreach ((RefRW<RivalWorkstation> rival, RefRO<Health> health, RefRO<LocalTransform> transform, DynamicBuffer<PendingRaiderSpawn> pendingZombies) in
                 SystemAPI.Query<RefRW<RivalWorkstation>, RefRO<Health>, RefRO<LocalTransform>, DynamicBuffer<PendingRaiderSpawn>>())
        {
            if (health.ValueRO.healthAmount <= 0)
                continue;

            rival.ValueRW.budget = math.min(rival.ValueRO.budgetCap, rival.ValueRO.budget + rival.ValueRO.budgetPerSecond * deltaTime);

            // The countdown holds while the player has no standing station, like the raid (CL-A15).
            if (!foundPlayerStation)
                continue;

            rival.ValueRW.secondsUntilNextWave -= deltaTime;
            if (rival.ValueRO.secondsUntilNextWave > 0f)
                continue;

            int zombiesPerWave = rival.ValueRO.zombiesPerWave;
            int zombieCost = rival.ValueRO.zombieCost;
            int affordableZombies = AffordableZombieCount(rival.ValueRO.budget, zombieCost, zombiesPerWave);
            if (affordableZombies < 1)
            {
                // The wave waits for the budget instead of being skipped.
                rival.ValueRW.secondsUntilNextWave = 0f;
                continue;
            }

            rival.ValueRW.budget -= affordableZombies * zombieCost;
            for (int zombieIndex = 0; zombieIndex < affordableZombies; zombieIndex++)
            {
                pendingZombies.Add(new PendingRaiderSpawn
                {
                    unitType = rival.ValueRO.zombieUnitType,
                    position = ZombieSpawnPosition(transform.ValueRO.Position, transform.ValueRO.Rotation, rival.ValueRO.summonSpawnLocalOffset, zombieIndex, affordableZombies),
                    targetWorkstation = playerStationEntity,
                    defendWithinMetres = rival.ValueRO.zombieDefendWithinMetres,
                });
            }

            float secondsBetweenWaves = rival.ValueRO.secondsBetweenWaves;
            if (secondsBetweenWaves <= 0f)
                secondsBetweenWaves = float.MaxValue;
            // The wait is not carried over; it restarts.
            rival.ValueRW.secondsUntilNextWave = secondsBetweenWaves;
            rival.ValueRW.wavesLaunched++;
        }
    }

    public static int AffordableZombieCount(float budget, int zombieCost, int zombiesPerWave)
    {
        if (zombieCost <= 0)
            return zombiesPerWave;
        return math.max(0, math.min(zombiesPerWave, (int)math.floor(budget / zombieCost)));
    }

    public static float3 ZombieSpawnPosition(float3 stationPosition, quaternion stationRotation, float3 summonSpawnLocalOffset, int zombieIndex, int zombieCount)
    {
        float3 rowOffset = new float3((zombieIndex - (zombieCount - 1) * 0.5f) * ZOMBIE_SPACING_METRES, 0f, 0f);
        return stationPosition + math.rotate(stationRotation, summonSpawnLocalOffset + rowOffset);
    }
}
