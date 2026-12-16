using UnityEngine;

[CreateAssetMenu(menuName = "Stitch Punk/Buildings/Building Library")]
public class BuildingLibrarySO : ScriptableObject
{
    [Tooltip("Index in this array is the definitionIndex used everywhere (blob, prefab buffer, PlacedBuilding)")]
    public BuildingDefinitionSO[] definitions;
    [Tooltip("Left where a building was raided or burnt while the player was away; sized for a 2 x 2 footprint")]
    public GameObject ruinPrefab;
}
