using Unity.Entities;
using Unity.Mathematics;

// CampLoop Phase 7, the rival corpse engineer's station. A budget, not a ledger (CL-A7), and no Workstation
// component, so no player-station system ever sees it (CL-A17). RivalSummonSystem spends the budget on waves
// queued into the station's PendingRaiderSpawn buffer; RaidSpawnSystem spawns them as raiders.
public struct RivalWorkstation : IComponentData
{
    public UnitType zombieUnitType;
    public int zombiesPerWave;
    public int zombieCost;
    public float budget;
    public float budgetPerSecond;
    public float budgetCap;
    public float secondsBetweenWaves;
    public float secondsUntilNextWave;   // baked from firstWaveDelaySeconds
    public float3 summonSpawnLocalOffset;
    public float zombieDefendWithinMetres;
    public int wavesLaunched;
}

public enum RivalEngineerResolve : byte
{
    Undecided = 0,
    Flee = 1,
    Fight = 2,
}

// On the engineer unit. RivalEngineerAwarenessSystem decides once, when its station falls, and then keeps
// emitting that choice: a Flee from the player, or attacks on the player.
public struct RivalEngineer : IComponentData
{
    public Entity rivalStation;
    public RivalEngineerResolve resolve;
}

// CampLoop CL8 (Q-RW): what destroying a rival station pays and leaves behind. RivalStationPayoffSystem pays once into the
// player ledger (ScrapMetal = floor(budget), Corpse = corpseReward) and instantiates ruinPrefab once at the station.
// spawnedRuin lets an in-session load back to before the fall remove the ruin again.
public struct RivalStationPayoff : IComponentData
{
    public Entity ruinPrefab;       // Entity.Null = nothing spawns
    public int corpseReward;
    public byte rewardPaid;
    public byte ruinSpawned;
    public Entity spawnedRuin;
}

// One rival station in the save, found again on load by its baked position (stations never move). No bool fields: the save
// layer copies raw bytes. 32 bytes.
public struct RivalStationSnapshotEntry
{
    public float3 stationPosition;
    public float budget;
    public float secondsUntilNextWave;
    public int wavesLaunched;
    public int healthAmount;
    public byte rewardPaid;
    public RivalEngineerResolve engineerResolve;   // the station's engineer (one per station by scene contract)
}

// On GameData (CL8-3, Q-SV). GameData was 13,296 of 16,320 bytes in Play on 2026-12-14, so this stays far under 2 KB:
// 4 + 4 + 4 + 512 = 524 bytes (fixture RaidAndRivalSaveRoundTripTests checks the bound).
public struct RaidAndRivalSnapshot : IComponentData, IPersist
{
    public byte hasData;
    public byte hasRaid;                 // the scene's single RaidSchedule (one per scene by authoring contract)
    public float secondsUntilNextRaid;
    public int raidWavesLaunched;
    public Unity.Collections.FixedList512Bytes<RivalStationSnapshotEntry> rivalStations;   // fifteen stations
}
