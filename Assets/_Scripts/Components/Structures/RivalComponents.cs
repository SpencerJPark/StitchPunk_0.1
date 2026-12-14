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
