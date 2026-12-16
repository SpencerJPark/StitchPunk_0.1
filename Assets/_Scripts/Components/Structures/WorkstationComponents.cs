using Unity.Entities;
using Unity.Mathematics;

// The camp workstation (CampLoop_System.md §4). Faction-agnostic so a rival engineer's station
// (Phase 7) can reuse it with ownerPlayer = Entity.Null.
public struct Workstation : IComponentData
{
    public Entity ownerPlayer;
    public float3 mountLocalOffset;
    public float3 summonSpawnLocalOffset;
    public float3 rallyLocalOffset;       // centre of the formation new summons walk to
}

public enum FurnaceBurnRate : byte { Low, Medium, High }

// On/off and the burn rate are separate player controls (OS-D27): off keeps the chosen rate for when it is lit again.
public struct WorkstationFurnace : IComponentData
{
    public bool isBurning;
    public FurnaceBurnRate burnRate;
    public float lowRateSecondsPerWood;
    public float mediumRateSecondsPerWood;
    public float highRateSecondsPerWood;
    public int electricityPerWood;
    public float burnTimer;
    public bool hasNowhereToCharge; // the caravan and the batteries at camp are full, so the fire waits
}

public struct WorkstationRecipes : IComponentData
{
    public int revivalRoundScrapCost;
    public int revivalRoundElectricityCost;
    public int repairWoodCost;
    public int repairHealthAmount;
    public int scrapPerAmmoBatch;
    public int pistolRoundsPerBatch;
    public int blunderbussShotPerBatch;
    public int rifleRoundsPerBatch;
}

// Which unit types this station offers, baked from WorkstationAuthoring.
public struct WorkstationSummonOption : IBufferElementData
{
    public UnitType unitType;
    public float buildSeconds;
}

// Appended by the station menu; WorkstationSummonSystem pays for, queues and clears these.
public struct WorkstationSummonRequest : IBufferElementData
{
    public UnitType unitType;
}

// Only the head entry ticks (one build at a time, CL-A8).
public struct WorkstationSummonQueueEntry : IBufferElementData
{
    public UnitType unitType;
    public float remainingSeconds;
    public float totalSeconds;
}

// Finished builds waiting for WorkstationSummonSpawnSystem (LateSimulation) to instantiate them.
public struct PendingMinionSpawn : IBufferElementData
{
    public UnitType unitType;
    public float3 position;
    // Set by CaravanExitSequenceSystem for a walk-out summon: the spawn gets a CaravanExitWalker with these.
    public bool walksOutOfCaravan;
    public CaravanExitWalker caravanExitWalker;
}

public struct CraftRevivalRoundRequest : IComponentData, IEnableableComponent
{
    public int count;
}

public struct CraftAmmoRequest : IComponentData, IEnableableComponent
{
    public ResourceType ammo;
    public int batches;
}

public struct WorkstationRepairRequest: IComponentData, IEnableableComponent { }

public struct WorkstationPackUpRequest : IComponentData, IEnableableComponent { }

// Raised on the workstation entity; PlayerRestSystem heals the owner player to full.
public struct RestRequest : IComponentData, IEnableableComponent { }

public struct WorkstationFurnaceToggleRequest : IComponentData, IEnableableComponent { }

// Raised by the station menu: steps the furnace's burn rate Low → Medium → High → Low.
public struct WorkstationFurnaceRateStepRequest : IComponentData, IEnableableComponent { }

// The caravan's lightning rod (Weather_System.md 3.3, DECISION 7: caravan only). Baked disabled; enabled = installed. Its numbers
// (catch radius, chance, electricity per strike, scrap cost) live on WeatherLibrarySO.
public struct LightningRod : IComponentData, IEnableableComponent { }

// Raised by the station menu; LightningRodSystem pays the scrap and enables LightningRod once.
public struct InstallLightningRodRequest : IComponentData, IEnableableComponent { }

// On GameData (only GameData and minions are saved): whether the player's caravan carries a rod.
public struct CaravanUpgradeSnapshot : IComponentData, IPersist
{
    public byte hasData;
    public byte hasLightningRod;
}

// Rally slots handed out recently; a slot stays claimed for a few seconds so a unit still walking
// to it is not double-booked before it arrives.
public struct WorkstationRallyClaim : IBufferElementData
{
    public int slotIndex;
    public double claimedTime;
}
