using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Put on a prop prefab root. Interior Owner is the building this piece is the front or roof of; empty for a plain prop.
public class DollhousePieceAuthoring : MonoBehaviour
{
    [SerializeField] private GameObject interiorOwner;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<DollhousePieceAuthoring>
    {
        public override void Bake(DollhousePieceAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Renderable);
            MeshRenderer[] renderers = GetComponentsInChildren<MeshRenderer>();

            float3 minimum = new float3(float.MaxValue);
            float3 maximum = new float3(float.MinValue);
            bool anyBounds = false;
            float4x4 rootWorldToLocal = authoring.transform.worldToLocalMatrix;
            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                MeshRenderer meshRenderer = renderers[rendererIndex];
                DependsOn(meshRenderer.transform);
                MeshFilter meshFilter = meshRenderer.GetComponent<MeshFilter>();
                if (meshFilter == null || meshFilter.sharedMesh == null) continue;
                Mesh mesh = meshFilter.sharedMesh;
                DependsOn(mesh);

                float4x4 meshToRoot = math.mul(rootWorldToLocal, (float4x4)meshRenderer.transform.localToWorldMatrix);
                float3 meshCenter = mesh.bounds.center;
                float3 meshExtents = mesh.bounds.extents;
                for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
                {
                    float3 corner = meshCenter + meshExtents * new float3(
                        (cornerIndex & 1) == 0 ? -1f : 1f,
                        (cornerIndex & 2) == 0 ? -1f : 1f,
                        (cornerIndex & 4) == 0 ? -1f : 1f);
                    float3 rootSpaceCorner = math.transform(meshToRoot, corner);
                    minimum = math.min(minimum, rootSpaceCorner);
                    maximum = math.max(maximum, rootSpaceCorner);
                    anyBounds = true;
                }
            }
            if (!anyBounds)
            {
                minimum = float3.zero;
                maximum = float3.zero;
            }

            AddComponent(entity, new DollhousePiece
            {
                localBounds = new Unity.Mathematics.AABB
                {
                    Center = (minimum + maximum) * 0.5f,
                    Extents = (maximum - minimum) * 0.5f,
                },
                interiorOwner = authoring.interiorOwner != null ? GetEntity(authoring.interiorOwner, TransformUsageFlags.None) : Entity.Null,
            });
            AddComponent<DollhouseHidden>(entity);
            SetComponentEnabled<DollhouseHidden>(entity, false);
            AddComponent(entity, new DollhouseFade { shown01 = 1f });

            DynamicBuffer<DollhouseRendererBakingElement> rendererElements = AddBuffer<DollhouseRendererBakingElement>(entity);
            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                rendererElements.Add(new DollhouseRendererBakingElement
                {
                    rendererEntity = GetEntity(renderers[rendererIndex].gameObject, TransformUsageFlags.Renderable),
                });
        }
    }
}
