using Unity.Entities;

// On a ResourceNode that must survive reaching 0 remaining (the smelter's output pile). PlayerHarvestSystem and
// MinionGatherSystem destroy any other emptied node that has no HarvestableNodeKey or PlacedResourceNode.
public struct KeepWhenEmptied : IComponentData { }

// The smelter (OS-D9/11/12). Finished scrap waits on the same entity's ResourceNode (ScrapMetal, remaining = output),
// so minion gather orders and the player's E collect it like any scrap node. SmelterSystem never touches the ledger.
public struct Smelter : IComponentData
{
    public int oreInHopper;
    public int woodInHopper;
    public float cycleTimer;
    // The one zombie assigned to run this smelter (OS-D33), Entity.Null when unstaffed. Its load is kept here, not on the zombie,
    // so MinionSmelterWorkSystem can put it back if the zombie dies or gets another order.
    public Entity worker;
    public int oreWithWorker;
    public int woodWithWorker;
    public int scrapWithWorker;
}

// Singleton from GatheringPrefabsAuthoring. No singleton in the scene = raiders drop nothing.
public struct GatheringPrefabs : IComponentData
{
    public Entity salvagePilePrefab;
    public Entity logPrefab; // for logs a load puts back; a felled tree brings its own
}

// Scrap something dropped during play, as against a heap the scene was built with.
public struct SalvagePile : IComponentData { }

// A node the scene was built with. Emptied, it is put away (Disabled) rather than destroyed, so loading an older save can bring it back.
public struct PlacedResourceNode : IComponentData
{
    public uint nodeKey; // from where it was placed
}

// Added to a dead raider once its salvage pile has been spawned, so it drops exactly once.
public struct SalvageDropped : IComponentData { }
