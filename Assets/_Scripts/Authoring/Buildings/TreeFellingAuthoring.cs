using Unity.Entities;
using UnityEngine;

// A tree that topples and breaks into logs when chopped through, instead of shrinking (OpenWorldSlice OS-D30).
// Pair with ResourceNodeAuthoring (Wood) on the same object; its amount is the wood split across the logs.
[RequireComponent(typeof(ResourceNodeAuthoring))]
public class TreeFellingAuthoring : MonoBehaviour
{
    [Tooltip("Log.prefab: a ResourceNode + LogAuthoring card; 2-3 are spawned along the fallen trunk")]
    public GameObject logPrefab;
    [Tooltip("How far from the stump the fallen trunk reaches; logs spread evenly along it")]
    [Min(0.5f)] public float fallenTrunkLengthMetres = ConstGameData.Gathering.TREE_FALLEN_TRUNK_LENGTH_METRES;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<TreeFellingAuthoring>
    {
        public override void Bake(TreeFellingAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new TreeFelling
            {
                phase = TreeFellingPhase.Standing,
                fallenTrunkLengthMetres = authoring.fallenTrunkLengthMetres,
                logPrefab = authoring.logPrefab != null ? GetEntity(authoring.logPrefab, TransformUsageFlags.Dynamic) : Entity.Null,
            });
        }
    }
}
