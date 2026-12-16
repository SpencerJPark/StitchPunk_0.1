using Unity.Entities;

// On a ResourceNode that must survive reaching 0 remaining (the smelter's output pile). PlayerHarvestSystem and
// MinionGatherSystem destroy any other unkeyed emptied node.
public struct KeepWhenEmptied : IComponentData { }

// The smelter (OS-D9/11/12). Finished scrap waits on the same entity's ResourceNode (ScrapMetal, remaining = output),
// so minion gather orders and the player's E collect it like any scrap node. SmelterSystem never touches the ledger.
public struct Smelter : IComponentData
{
    public int oreInHopper;
    public int woodInHopper;
    public float cycleTimer;
    // The one zombie taking scrap away (OS-D31), Entity.Null when free. scrapWithHauler goes back on the pile if its haul is cut short.
    public Entity hauler;
    public int scrapWithHauler;
}

// Singleton from GatheringPrefabsAuthoring. No singleton in the scene = raiders drop nothing.
public struct GatheringPrefabs : IComponentData
{
    public Entity salvagePilePrefab;
}

// Added to a dead raider once its salvage pile has been spawned, so it drops exactly once.
public struct SalvageDropped : IComponentData { }
