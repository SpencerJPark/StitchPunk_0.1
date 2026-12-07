using Unity.Entities;
using UnityEngine;

// On the unit root. HealthBarSystem instantiates the overlay prefab while the unit is damaged or selected.
public class HealthBarAuthoring : MonoBehaviour
{
    [Tooltip("Bar prefab asset carrying HealthBarOverlayVisualAuthoring. Leave empty for no bar.")]
    public GameObject healthBarOverlayPrefab;
    public float heightAboveUnit = 2.6f;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<HealthBarAuthoring>
    {
        public override void Bake(HealthBarAuthoring authoring)
        {
            if (authoring.healthBarOverlayPrefab == null) return;

            Entity unitEntity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(unitEntity, new HealthBarOverlay
            {
                overlayPrefab = GetEntity(authoring.healthBarOverlayPrefab, TransformUsageFlags.Dynamic),
                heightAboveUnit = authoring.heightAboveUnit,
            });
        }
    }
}
