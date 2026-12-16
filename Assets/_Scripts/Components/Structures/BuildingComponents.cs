using Unity.Entities;
using Unity.Mathematics;

// On every placed building: its occupancy. Footprint = library footprint rotated by rotationQuarterTurns, starting at originCell.
public struct PlacedBuilding : IComponentData
{
    public int definitionIndex;
    public int2 originCell;
    public int rotationQuarterTurns;
}

// On every placed building: how close it is to being robbed or lost while the player is away (OS-D16, LeftBehindBuildingSystem).
public struct BuildingNeglect : IComponentData
{
    public double lastCheckedWorldSeconds;
    public float neglect01;
    public int timesRobbed;
    // Shown over the building once the player is back, until the time runs out.
    public BuildingFate news;
    public float newsWorldSecondsLeft;
}

// What is left of a building that was raided or burnt while the player was away.
public struct BuildingRuin : IComponentData
{
    public int definitionIndex;
    public BuildingFate fate;
    public double happenedWorldSeconds;
}

// On the BuildingLibrary entity. Missing = lost buildings leave nothing behind.
public struct BuildingRuinPrefab : IComponentData
{
    public Entity prefab;
}
