using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

// Takes an emptied rock, wreck or scrap heap out of the world without destroying it (PlacedResourceNode). After the visual step, which
// stops it being the player's target while the queries still see it.
[BurstCompile]
[UpdateInGroup(typeof(TerrainSystemGroup))]
[UpdateAfter(typeof(ResourceNodeVisualStepSystem))]
public partial struct PlacedNodePutAwaySystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<PlacedResourceNode>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeList<Entity> emptiedNodes = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<ResourceNode> resourceNode, Entity node)
            in SystemAPI.Query<RefRO<ResourceNode>>().WithAll<PlacedResourceNode>().WithNone<KeepWhenEmptied>().WithEntityAccess())
            if (resourceNode.ValueRO.remaining <= 0) emptiedNodes.Add(node);

        for (int nodeIndex = 0; nodeIndex < emptiedNodes.Length; nodeIndex++)
            SetInWorld(state.EntityManager, emptiedNodes[nodeIndex], false);
        emptiedNodes.Dispose();
    }

    // A scene object has no LinkedEntityGroup, so its art is found through the Child hierarchy.
    public static void SetInWorld(EntityManager entityManager, Entity node, bool isInWorld)
    {
        NativeList<Entity> hierarchy = new NativeList<Entity>(Allocator.Temp);
        hierarchy.Add(node);
        for (int entityIndex = 0; entityIndex < hierarchy.Length; entityIndex++)
        {
            if (!entityManager.HasBuffer<Child>(hierarchy[entityIndex])) continue;
            DynamicBuffer<Child> children = entityManager.GetBuffer<Child>(hierarchy[entityIndex], true);
            for (int childIndex = 0; childIndex < children.Length; childIndex++) hierarchy.Add(children[childIndex].Value);
        }
        if (isInWorld) entityManager.RemoveComponent<Disabled>(hierarchy.AsArray());
        else entityManager.AddComponent<Disabled>(hierarchy.AsArray());
        hierarchy.Dispose();
    }
}
