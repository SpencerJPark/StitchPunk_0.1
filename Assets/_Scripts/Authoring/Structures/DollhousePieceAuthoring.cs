using DotsAnimationToolkit.Authoring;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Put on a prop prefab root. Interior Owner is the building this piece is the front or roof of; empty for a plain prop.
public class DollhousePieceAuthoring : MonoBehaviour
{
    [SerializeField] private GameObject interiorOwner;

    [BakingVersion("stitchpunk", 2)]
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
                EncapsulateCorners(mesh.bounds, meshToRoot, ref minimum, ref maximum);
                anyBounds = true;
            }

            // Card art has no MeshRenderer; its own shape gives the bounds.
            ShapeSetRendererAuthoring[] shapeRenderers = GetComponentsInChildren<ShapeSetRendererAuthoring>();
            foreach (ShapeSetRendererAuthoring shapeRenderer in shapeRenderers)
            {
                DependsOn(shapeRenderer.transform);
                DependsOn(shapeRenderer.shapeSet);
                int shapeIndex = shapeRenderer.shapeSet != null ? shapeRenderer.shapeSet.FindShapeIndex(shapeRenderer.shapeName) : -1;
                if (shapeIndex < 0) continue;

                float4x4 shapeToRoot = math.mul(rootWorldToLocal, (float4x4)shapeRenderer.transform.localToWorldMatrix);
                Bounds shapeBounds = shapeRenderer.shapeSet.shapes[shapeIndex].bounds;
                EncapsulateCorners(shapeBounds, shapeToRoot, ref minimum, ref maximum);
                anyBounds = true;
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
            foreach (ShapeSetRendererAuthoring shapeRenderer in shapeRenderers)
                rendererElements.Add(new DollhouseRendererBakingElement
                {
                    rendererEntity = GetEntity(shapeRenderer.gameObject, TransformUsageFlags.Renderable),
                });
        }

        private static void EncapsulateCorners(Bounds bounds, float4x4 boundsToRoot, ref float3 minimum, ref float3 maximum)
        {
            float3 center = bounds.center;
            float3 extents = bounds.extents;
            for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
            {
                float3 corner = center + extents * new float3(
                    (cornerIndex & 1) == 0 ? -1f : 1f,
                    (cornerIndex & 2) == 0 ? -1f : 1f,
                    (cornerIndex & 4) == 0 ? -1f : 1f);
                float3 rootSpaceCorner = math.transform(boundsToRoot, corner);
                minimum = math.min(minimum, rootSpaceCorner);
                maximum = math.max(maximum, rootSpaceCorner);
            }
        }
    }
}
