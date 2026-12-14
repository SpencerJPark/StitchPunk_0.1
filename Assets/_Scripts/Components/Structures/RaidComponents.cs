using Unity.Entities;
using Unity.Mathematics;

// CampLoop Phase 6, the raid. On the raid-schedule entity baked by RaidScheduleAuthoring.
// RaidWaveSystem ticks the countdown only while the player has a workstation deployed.
public struct RaidSchedule : IComponentData
{
    public UnitType raiderUnitType;
    public int raidersPerWave;
    public float secondsBetweenRaids;
    public float spawnDistanceMetres;
    public float raiderDefendWithinMetres;
    public float secondsUntilNextRaid;   // baked from firstRaidDelaySeconds
    public int wavesLaunched;
}

// Written by RaidWaveSystem on the raid-schedule entity, drained by RaidSpawnSystem.
public struct PendingRaiderSpawn : IBufferElementData
{
    public UnitType unitType;
    public float3 position;
    public Entity targetWorkstation;
    public float defendWithinMetres;
}

// On each raider. RaidTargetAwarenessSystem points it at the station until the station is at 0 HP.
public struct RaidAttacker : IComponentData
{
    public Entity targetWorkstation;
    public float defendWithinMetres;     // a hostile this close is still fought instead of the station
}

// On a structure melee can hit (the workstation). Its body is too big to reach the centre,
// so attack range and approach arrival are measured this much further out.
public struct StructureHitRadius : IComponentData
{
    public float metres;
}
