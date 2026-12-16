using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

public struct BuildingCostBlob
{
    public ResourceType resourceType;
    public int amount;
}

public struct BuildingDefinitionBlob
{
    public FixedString64Bytes buildingId;
    public FixedString64Bytes displayName;
    public int2 footprintCells;
    public BuildingPlacementRule placement;
    public BlobArray<BuildingCostBlob> cost;
}

public struct BuildingLibraryBlob
{
    public BlobArray<BuildingDefinitionBlob> definitions;
}
