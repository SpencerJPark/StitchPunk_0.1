using Unity.Entities;
using UnityEngine;

// The director places this in the slice scene; no singleton = no salvage drops.
public class GatheringPrefabsAuthoring : MonoBehaviour
{
    public GameObject salvagePilePrefab;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<GatheringPrefabsAuthoring>
    {
        public override void Bake(GatheringPrefabsAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new GatheringPrefabs
            {
                salvagePilePrefab = authoring.salvagePilePrefab != null
                    ? GetEntity(authoring.salvagePilePrefab, TransformUsageFlags.Dynamic)
                    : Entity.Null
            });
        }
    }
}
