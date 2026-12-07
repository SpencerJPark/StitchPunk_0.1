using Unity.Entities;
using UnityEngine;

// On the health bar prefab asset: one quad whose shader draws background and fill from _HealthFill.
public class HealthBarOverlayVisualAuthoring : MonoBehaviour
{
    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<HealthBarOverlayVisualAuthoring>
    {
        public override void Bake(HealthBarOverlayVisualAuthoring authoring)
        {
            Entity barEntity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(barEntity, new HealthBarOverlayVisual { unit = Entity.Null });
            AddComponent(barEntity, new HealthBarFill { Value = 1f });
        }
    }
}
