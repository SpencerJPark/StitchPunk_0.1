using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// StitchPunk.UI has no Unity.Transforms reference; its world-anchored presenters read positions through here.
public static class EntityWorldPosition
{
    public static bool TryGet(EntityManager entityManager, Entity entity, out float3 worldPosition)
    {
        if (entity != Entity.Null && entityManager.Exists(entity) && entityManager.HasComponent<LocalToWorld>(entity))
        {
            worldPosition = entityManager.GetComponentData<LocalToWorld>(entity).Position;
            return true;
        }

        worldPosition = float3.zero;
        return false;
    }
}
