using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Written by the far-view bake onto each copied renderer in a Strategic_* scene; never placed by hand.
[AddComponentMenu("")]
public class FarViewPropAuthoring : MonoBehaviour
{
    public Vector2Int tileCoordinate;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<FarViewPropAuthoring>
    {
        public override void Bake(FarViewPropAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Renderable);
            AddComponent(entity, new FarViewProp
            {
                tileCoordinate = new int2(authoring.tileCoordinate.x, authoring.tileCoordinate.y)
            });
        }
    }
}
