using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Hybrid.Baking;
using Unity.Rendering;

// A baker may only add components to its own entity, so the renderer entities are stamped here.
// A multi-material MeshRenderer bakes into one additional entity per material, so those are stamped too.
[BakingVersion("stitchpunk", 1)]
[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
[UpdateInGroup(typeof(PostBakingSystemGroup))]
public partial struct DollhouseRendererBakingSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        NativeList<Entity> drawingEntities = new NativeList<Entity>(Allocator.Temp);
        NativeList<Entity> drawingPieceRoots = new NativeList<Entity>(Allocator.Temp);

        foreach ((DynamicBuffer<DollhouseRendererBakingElement> rendererElements, Entity pieceRoot) in
            SystemAPI.Query<DynamicBuffer<DollhouseRendererBakingElement>>()
                .WithOptions(EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities)
                .WithEntityAccess())
        {
            for (int elementIndex = 0; elementIndex < rendererElements.Length; elementIndex++)
            {
                Entity rendererEntity = rendererElements[elementIndex].rendererEntity;
                if (rendererEntity == Entity.Null) continue;

                if (state.EntityManager.HasComponent<MaterialMeshInfo>(rendererEntity))
                {
                    drawingEntities.Add(rendererEntity);
                    drawingPieceRoots.Add(pieceRoot);
                }

                if (!state.EntityManager.HasBuffer<AdditionalEntitiesBakingData>(rendererEntity)) continue;
                DynamicBuffer<AdditionalEntitiesBakingData> additionalEntities =
                    state.EntityManager.GetBuffer<AdditionalEntitiesBakingData>(rendererEntity, true);
                for (int additionalIndex = 0; additionalIndex < additionalEntities.Length; additionalIndex++)
                {
                    Entity additionalEntity = additionalEntities[additionalIndex].Value;
                    if (!state.EntityManager.HasComponent<MaterialMeshInfo>(additionalEntity)) continue;
                    drawingEntities.Add(additionalEntity);
                    drawingPieceRoots.Add(pieceRoot);
                }
            }
        }

        for (int drawingIndex = 0; drawingIndex < drawingEntities.Length; drawingIndex++)
        {
            Entity drawingEntity = drawingEntities[drawingIndex];
            DollhouseRenderer dollhouseRenderer = new DollhouseRenderer { pieceRoot = drawingPieceRoots[drawingIndex] };
            DollhouseFadeMaterialProperty fadeMaterialProperty = new DollhouseFadeMaterialProperty { shown01 = 1f };

            if (state.EntityManager.HasComponent<DollhouseRenderer>(drawingEntity))
                state.EntityManager.SetComponentData(drawingEntity, dollhouseRenderer);
            else
                state.EntityManager.AddComponentData(drawingEntity, dollhouseRenderer);

            if (state.EntityManager.HasComponent<DollhouseFadeMaterialProperty>(drawingEntity))
                state.EntityManager.SetComponentData(drawingEntity, fadeMaterialProperty);
            else
                state.EntityManager.AddComponentData(drawingEntity, fadeMaterialProperty);
        }
    }
}
