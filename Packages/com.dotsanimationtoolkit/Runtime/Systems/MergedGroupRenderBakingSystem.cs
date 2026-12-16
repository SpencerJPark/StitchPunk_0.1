// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotsAnimationToolkit
{
    /// <summary>Baking only, on a merged group or shape set entity: what the post-bake system needs to make it drawable.</summary>
    [BakingType]
    public struct MergedGroupRenderRequest : IComponentData
    {
        public UnityObjectRef<Mesh> mesh;
        public UnityObjectRef<Material> material;
        public int layer;
        public uint renderingLayerMask;
        public ShadowCastingMode shadowCastingMode;
        public bool receiveShadows;
        public LightProbeUsage lightProbeUsage;
        public float boundsPadding; // units added on every side, for parts that bones move past the mesh's own bounds
    }

    // Lives in Runtime because only this assembly references Entities Graphics; the filter keeps it out of every game world.
    [WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
    [BakingVersion("dotsanimationtoolkit", 1)]
    // No group named: a baking system defaults to BakingSystemGroup, and PostBakingSystemGroup is not visible from this assembly.
    public partial class MergedGroupRenderBakingSystem : SystemBase
    {
        private EntityQuery requestQuery;

        protected override void OnCreate()
        {
            requestQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { ComponentType.ReadOnly<MergedGroupRenderRequest>() },
                Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities
            });
        }

        // Every pass, not only the first: a rebake that changes the mesh or material must reach the entity.
        protected override void OnUpdate()
        {
            NativeArray<Entity> entities = requestQuery.ToEntityArray(Allocator.Temp);
            NativeArray<MergedGroupRenderRequest> requests = requestQuery.ToComponentDataArray<MergedGroupRenderRequest>(Allocator.Temp);
            for (int requestIndex = 0; requestIndex < entities.Length; requestIndex++)
            {
                MergedGroupRenderRequest request = requests[requestIndex];
                Mesh mesh = request.mesh.Value;
                Material material = request.material.Value;
                if (mesh == null || material == null)
                {
                    Debug.LogError("[DOTS Animation Toolkit] A merged group or shape set has no mesh or no material, so it will not draw.");
                    continue;
                }

                RenderMeshDescription description = new RenderMeshDescription(
                    request.shadowCastingMode,
                    request.receiveShadows,
                    MotionVectorGenerationMode.Camera,
                    request.layer,
                    request.renderingLayerMask,
                    request.lightProbeUsage);
                RenderMeshArray renderMeshArray = new RenderMeshArray(new Material[] { material }, new Mesh[] { mesh });
                RenderMeshUtility.AddComponents(
                    entities[requestIndex],
                    EntityManager,
                    in description,
                    renderMeshArray,
                    MaterialMeshInfo.FromRenderMeshArrayIndices(0, 0));

                if (request.boundsPadding > 0f)
                {
                    RenderBounds renderBounds = EntityManager.GetComponentData<RenderBounds>(entities[requestIndex]);
                    renderBounds.Value.Extents += request.boundsPadding;
                    EntityManager.SetComponentData(entities[requestIndex], renderBounds);
                }
            }

            entities.Dispose();
            requests.Dispose();
        }
    }
}
