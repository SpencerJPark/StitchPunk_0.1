using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// A store for one resource: wood, ore, scrap (OS-D35). Starts empty.
public class CampStoreAuthoring : MonoBehaviour
{
    [SearchableEnum] public ResourceType resourceType = ResourceType.Wood;
    [Tooltip("Most it holds")] [Min(1)] public int capacity = 60;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<CampStoreAuthoring>
    {
        public override void Bake(CampStoreAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new CampStore { resourceType = authoring.resourceType });
            AddBuffer<ResourceStack>(entity).Add(new ResourceStack { resourceType = authoring.resourceType, amount = 0 });
            AddBuffer<StorageCapacity>(entity).Add(new StorageCapacity { resourceType = authoring.resourceType, cap = math.max(authoring.capacity, 1) });
            AddBuffer<ResourceChangeRequest>(entity);
        }
    }
}
