using System;
using UnityEngine;

[Serializable]
public struct BuildingCostLine
{
    public ResourceType resourceType;
    public int amount;
}

[CreateAssetMenu(menuName = "Stitch Punk/Buildings/Building Definition")]
public class BuildingDefinitionSO : ScriptableObject
{
    public string buildingId;
    public string displayName;
    [Tooltip("Cells along world X and Z before rotation")]
    public Vector2Int footprintCells = new Vector2Int(1, 1);
    public BuildingCostLine[] cost;
    [Tooltip("Wire joins two buildings instead of being placed, so it needs no prefab")]
    public BuildingPlacementRule placement;
    [Tooltip("Baked to an entity prefab; needs a collider so it obstructs cells")]
    public GameObject prefab;
    [Tooltip("Only for a prefab without a Shape Set Renderer; otherwise the ghost draws the building's own shape")]
    public GameObject ghost;
}
