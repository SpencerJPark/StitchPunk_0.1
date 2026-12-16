using DotsAnimationToolkit.Authoring;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// A store for one resource: wood, ore, scrap (OS-D35). Starts empty.
public class CampStoreAuthoring : MonoBehaviour
{
    [SearchableEnum] public ResourceType resourceType = ResourceType.Wood;
    [Tooltip("Most it holds")] [Min(1)] public int capacity = 60;
    [Tooltip("Shape shown while it holds nothing. Empty: the art never changes")] public string emptyShapeName;
    [Tooltip("Shape shown while it is part full. The art's own shape is the full one")] public string partFullShapeName;

    [BakingVersion("stitchpunk", 4)]
    public class Baker : Baker<CampStoreAuthoring>
    {
        public override void Bake(CampStoreAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new CampStore { resourceType = authoring.resourceType });
            AddBuffer<ResourceStack>(entity).Add(new ResourceStack { resourceType = authoring.resourceType, amount = 0 });
            AddBuffer<StorageCapacity>(entity).Add(new StorageCapacity { resourceType = authoring.resourceType, cap = math.max(authoring.capacity, 1) });
            AddBuffer<ResourceChangeRequest>(entity);
            AddComponent<PlayerInteractable>(entity); // E loads the caravan from it (OS-D37)
            if (authoring.resourceType == ResourceType.Electricity) AddComponent(entity, new PowerStorage());
            BakeFillLevels(authoring, entity);
        }

        private void BakeFillLevels(CampStoreAuthoring authoring, Entity entity)
        {
            if (string.IsNullOrEmpty(authoring.emptyShapeName) || string.IsNullOrEmpty(authoring.partFullShapeName)) return;

            ShapeSetRendererAuthoring art = GetComponentInChildren<ShapeSetRendererAuthoring>();
            if (art == null) return;

            DependsOn(art.shapeSet);
            if (!ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.emptyShapeName, out int emptyShapeIndex, out string problem)
                || !ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.partFullShapeName, out int partFullShapeIndex, out problem)
                || !ShapeSetValidation.TryResolveShape(art.shapeSet, art.shapeName, out int fullShapeIndex, out problem))
            {
                Debug.LogError("[CampStore] '" + authoring.name + "' will always look full. " + problem, authoring);
                return;
            }

            AddComponent(entity, new CampStoreArt
            {
                artEntity = GetEntity(art, TransformUsageFlags.Renderable),
                emptyShapeIndex = emptyShapeIndex,
                partFullShapeIndex = partFullShapeIndex,
                fullShapeIndex = fullShapeIndex,
            });
        }
    }
}
