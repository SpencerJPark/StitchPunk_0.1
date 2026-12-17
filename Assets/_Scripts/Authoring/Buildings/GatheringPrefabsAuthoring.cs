using Unity.Entities;
using UnityEngine;

// The director places this in the slice scene; no singleton = no salvage drops, and a load cannot put logs or scrap back.
public class GatheringPrefabsAuthoring : MonoBehaviour
{
    public GameObject salvagePilePrefab;
    public GameObject logPrefab;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<GatheringPrefabsAuthoring>
    {
        public override void Bake(GatheringPrefabsAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new GatheringPrefabs
            {
                salvagePilePrefab = authoring.salvagePilePrefab != null
                    ? GetEntity(authoring.salvagePilePrefab, TransformUsageFlags.Dynamic)
                    : Entity.Null,
                logPrefab = authoring.logPrefab != null
                    ? GetEntity(authoring.logPrefab, TransformUsageFlags.Dynamic)
                    : Entity.Null
            });
        }
    }
}
