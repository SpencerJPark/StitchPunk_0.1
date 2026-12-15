using UnityEngine;

[CreateAssetMenu(menuName = "Stitch Punk/Buildings/Building Library")]
public class BuildingLibrarySO : ScriptableObject
{
    [Tooltip("Index in this array is the definitionIndex used everywhere (blob, prefab buffer, PlacedBuilding)")]
    public BuildingDefinitionSO[] definitions;
}
