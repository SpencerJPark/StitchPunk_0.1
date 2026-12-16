using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// On a card quad under an AnimalAuthoring root, next to VisualBillboardAuthoring. The painting faces right and stands on its bottom edge.
public class AnimalCardAuthoring : MonoBehaviour
{
    public Vector2 sizeMetres = Vector2.one;
    public AnimalCardUse use;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<AnimalCardAuthoring>
    {
        public override void Bake(AnimalCardAuthoring authoring)
        {
            // NonUniformScale: AnimalPoseSystem draws through PostTransformMatrix.
            Entity entity = GetEntity(TransformUsageFlags.Dynamic | TransformUsageFlags.NonUniformScale);
            AddComponent(entity, new AnimalCard
            {
                sizeMetres = new float2(authoring.sizeMetres.x, authoring.sizeMetres.y),
                use = authoring.use,
                facing = 1f,
            });
        }
    }
}
