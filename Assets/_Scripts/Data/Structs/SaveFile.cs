using System;

// JSON save DTOs: JsonUtility-safe primitives only. Component state rides as Base64 raw bytes, so ECS types never appear as fields.
[Serializable]
public class SaveFile
{
    public int version = 1;
    public SaveHeader header;
    public EntityRecord[] entities;
    public CampRecord camp;
}

[Serializable]
public class SaveHeader
{
    public long timestampUnix;
    public double totalPlaySeconds;
    public string sceneLabel;
}

public static class SaveRoles
{
    public const string Player   = "Player";
    public const string GameData = "GameData";
    public const string Minion   = "Minion";
}

[Serializable]
public class EntityRecord
{
    public string role; // "Player" | "GameData" | "Minion"
    public ComponentRecord[] components;

    // Minion-only: empty / 0 for the Player & GameData singletons.
    public string persistId; // PersistId.value (Hash128) as string — stable identity for respawn
    public int unitType;     // (int)UnitType — pool key to respawn the body prefab from
}

[Serializable]
public class ComponentRecord
{
    public string type;    // assembly-qualified type name (short-name fallback on load)
    public bool enabled;   // for IEnableableComponent; ignored otherwise
    public string data;    // Base64 of the component struct's raw bytes
}

// The player's camp. Buildings are keyed by buildingId, not by library index, so reordering the library keeps old saves.
[Serializable]
public class CampRecord
{
    public bool hasData; // false in saves from before camps were saved
    public CaravanRecord caravan;
    public BuildingRecord[] buildings;
    public WireRecord[] wires;
    public RuinRecord[] ruins;
    public ZombieJobRecord[] zombieJobs;
    public GroundRecord ground;
}

// What lies about to be gathered. Which trees are cut is in HarvestedNodeLedgerSnapshot.
[Serializable]
public class GroundRecord
{
    public bool hasData; // false in saves from before the ground was saved
    public LooseItemRecord[] looseItems;
    public PlacedNodeRecord[] placedNodes;
}

// A log, or a pile of scrap something dropped.
[Serializable]
public class LooseItemRecord
{
    public bool isLog;
    public UnityEngine.Vector3 position;
    public UnityEngine.Quaternion rotation;
    public int amount;
    public string carrierPersistId; // the zombie with the log in its arms; empty while it lies on the ground
}

// A rock, grave, wreck or scrap heap the scene was built with.
[Serializable]
public class PlacedNodeRecord
{
    public uint nodeKey;
    public int remaining;
}

[Serializable]
public class CaravanRecord
{
    public bool exists;
    public bool playerWasAboard; // seated inside or at the reins
    public bool playerWasDriving;
    public UnityEngine.Vector3 position;
    public UnityEngine.Quaternion rotation;
    public float headingDegrees;
    public float wheelSpinRadians;
    public float pitchRadians;
    public float rollRadians;
    public int facing;
    public int health;
    public float partialCharge;
    public bool furnaceIsBurning;
    public int furnaceBurnRate;
    public float furnaceBurnTimer;
    public SummonRecord[] paidSummons;
}

// A zombie already paid for that had not stepped out of the caravan yet.
[Serializable]
public class SummonRecord
{
    public int unitType;
    public int exitStyle;
}

[Serializable]
public class BuildingRecord
{
    public string buildingId;
    public UnityEngine.Vector3 position;
    public UnityEngine.Quaternion rotation;
    public int originCellX;
    public int originCellZ;
    public int rotationQuarterTurns;

    public double lastCheckedWorldSeconds;
    public float neglect01;
    public int timesRobbed;
    public int news;
    public float newsWorldSecondsLeft;

    public StockRecord[] stock;
    public float partialCharge;
    public float coolerWarmSeconds;

    public int oreInHopper;
    public int woodInHopper;
    public float smeltTimer;
    public int finishedScrap;
    public float burnSecondsLeft;
    public bool isSwitchedOff;
    public int oreWithWorker;
    public int woodWithWorker;
    public int scrapWithWorker;
}

[Serializable]
public class StockRecord
{
    public int resourceType;
    public int amount;
}

// Indices into CampRecord.buildings, or CampIndex.Caravan.
[Serializable]
public class WireRecord
{
    public int firstBuilding;
    public int secondBuilding;
}

[Serializable]
public class RuinRecord
{
    public string buildingId;
    public UnityEngine.Vector3 position;
    public UnityEngine.Quaternion rotation;
    public int fate;
    public double happenedWorldSeconds;
}

[Serializable]
public class ZombieJobRecord
{
    public string persistId;
    public int phase;
    public int resourceType;
    public int workBuilding;       // the building it works at, or CampIndex.None
    public int preferredStore;
    public bool hasWorldNode;      // a tree, a wreck: found again by where it stands
    public UnityEngine.Vector3 worldNodePosition;
    public float harvestTimer;
    public int carriedAmount;
    public UnityEngine.Vector3 lastDestination;
}

public static class CampIndex
{
    public const int None = -1;
    public const int Caravan = -2;
}
