using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Nodes without visual parts (rocks, scrap heaps, wrecks, salvage piles) shrink as they empty by scaling their own transform.
// Nodes with visual parts (scalesRoot == 0) belong to HarvestedNodeStumpPresentationSystem. Also keeps PlayerInteractable off on empty nodes.
[BurstCompile]
[UpdateInGroup(typeof(TerrainSystemGroup))]
[UpdateAfter(typeof(HarvestedNodeRestoreSystem))]
public partial struct ResourceNodeVisualStepSystem : ISystem
{
    private EntityQuery nodesMissingRestingScaleQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<ResourceNodePresentation>();
        nodesMissingRestingScaleQuery = SystemAPI.QueryBuilder()
            .WithAll<ResourceNodePresentation, LocalTransform>()
            .WithNone<ResourceNodeRestingScale>()
            .Build();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        if (!nodesMissingRestingScaleQuery.IsEmptyIgnoreFilter)
        {
            NativeArray<Entity> newNodes = nodesMissingRestingScaleQuery.ToEntityArray(Allocator.Temp);
            state.EntityManager.AddComponent<ResourceNodeRestingScale>(nodesMissingRestingScaleQuery);
            for (int nodeIndex = 0; nodeIndex < newNodes.Length; nodeIndex++)
            {
                Entity node = newNodes[nodeIndex];
                state.EntityManager.SetComponentData(node, new ResourceNodeRestingScale
                {
                    restingScale = state.EntityManager.GetComponentData<LocalTransform>(node).Scale
                });
            }
            newNodes.Dispose();
        }

        state.Dependency = new ApplyNodeVisualStepJob().Schedule(state.Dependency);
        state.Dependency = new SyncNodeInteractableWithRemainingJob().Schedule(state.Dependency);
    }

    // An emptied node that stays in the world (stump, dug grave) must stop being the player's target, or it steals E from the
    // next full grave in a graveyard. A regrown node becomes targetable again.
    [BurstCompile]
    [WithNone(typeof(Smelter))]
    [WithAll(typeof(ResourceNodePresentation))]
    [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
    private partial struct SyncNodeInteractableWithRemainingJob : IJobEntity
    {
        private void Execute(in ResourceNode resourceNode, EnabledRefRW<PlayerInteractable> playerInteractableEnabled)
        {
            bool hasSomethingLeft = resourceNode.remaining > 0;
            if (playerInteractableEnabled.ValueRO != hasSomethingLeft)
            {
                playerInteractableEnabled.ValueRW = hasSomethingLeft;
            }
        }
    }

    [BurstCompile]
    [WithNone(typeof(Smelter))]
    private partial struct ApplyNodeVisualStepJob : IJobEntity
    {
        private void Execute(
            ref LocalTransform localTransform,
            in ResourceNode resourceNode,
            in ResourceNodePresentation presentation,
            in ResourceNodeRestingScale restingScale)
        {
            if (presentation.scalesRoot == 0)
            {
                return;
            }

            float targetScale = restingScale.restingScale * ResourceNodeVisualStepMath.Scale(
                resourceNode.remaining, presentation.fullAmount, presentation.fullScale, presentation.emptyScale);
            if (math.abs(localTransform.Scale - targetScale) > 1e-4f)
            {
                localTransform.Scale = targetScale;
            }
        }
    }
}
