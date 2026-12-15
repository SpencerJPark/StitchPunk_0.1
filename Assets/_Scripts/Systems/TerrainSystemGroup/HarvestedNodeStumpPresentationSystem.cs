using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// A node's visual parts swap when it empties (tree stump, open grave): each child render part is shown or collapsed to near-zero scale.
// The "whole" parts of graves shrink step by step as the node empties; a tree's whole part (TreeFelling) stays full size, swings
// down about its base while it topples, then hides (OS-D30), and its stump shows from the moment the chop completes.
[BurstCompile]
[UpdateInGroup(typeof(TerrainSystemGroup))]
[UpdateAfter(typeof(HarvestedNodeRestoreSystem))]
public partial struct HarvestedNodeStumpPresentationSystem : ISystem
{
    private const float HiddenScale = 0.001f;

    private ComponentLookup<HarvestedNodeStump> harvestedNodeStumpLookup;
    private ComponentLookup<ResourceNode> resourceNodeLookup;
    private ComponentLookup<ResourceNodePresentation> resourceNodePresentationLookup;
    private ComponentLookup<TreeFelling> treeFellingLookup;

    private EntityQuery visualPartsMissingRestingMatrixQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<HarvestedNodeVisualPart>();
        harvestedNodeStumpLookup = state.GetComponentLookup<HarvestedNodeStump>(true);
        resourceNodeLookup = state.GetComponentLookup<ResourceNode>(true);
        resourceNodePresentationLookup = state.GetComponentLookup<ResourceNodePresentation>(true);
        treeFellingLookup = state.GetComponentLookup<TreeFelling>(true);
        visualPartsMissingRestingMatrixQuery = SystemAPI.QueryBuilder()
            .WithAll<HarvestedNodeVisualPart, LocalToWorld>()
            .WithNone<HarvestedNodeVisualPartRestingMatrix>()
            .Build();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        if (!visualPartsMissingRestingMatrixQuery.IsEmptyIgnoreFilter)
        {
            NativeArray<Entity> newParts = visualPartsMissingRestingMatrixQuery.ToEntityArray(Allocator.Temp);
            state.EntityManager.AddComponent<HarvestedNodeVisualPartRestingMatrix>(visualPartsMissingRestingMatrixQuery);
            for (int partIndex = 0; partIndex < newParts.Length; partIndex++)
            {
                Entity part = newParts[partIndex];
                state.EntityManager.SetComponentData(part, new HarvestedNodeVisualPartRestingMatrix
                {
                    localToWorld = state.EntityManager.GetComponentData<LocalToWorld>(part).Value
                });
            }
            newParts.Dispose();
        }

        harvestedNodeStumpLookup.Update(ref state);
        resourceNodeLookup.Update(ref state);
        resourceNodePresentationLookup.Update(ref state);
        treeFellingLookup.Update(ref state);
        state.Dependency = new ApplyVisualPartVisibilityJob
        {
            harvestedNodeStumpLookup = harvestedNodeStumpLookup,
            resourceNodeLookup = resourceNodeLookup,
            resourceNodePresentationLookup = resourceNodePresentationLookup,
            treeFellingLookup = treeFellingLookup,
            toppleDurationSeconds = ConstGameData.Gathering.TREE_TOPPLE_SECONDS
        }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct ApplyVisualPartVisibilityJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<HarvestedNodeStump> harvestedNodeStumpLookup;
        [ReadOnly] public ComponentLookup<ResourceNode> resourceNodeLookup;
        [ReadOnly] public ComponentLookup<ResourceNodePresentation> resourceNodePresentationLookup;
        [ReadOnly] public ComponentLookup<TreeFelling> treeFellingLookup;
        public float toppleDurationSeconds;

        // These are static tile entities, so LocalToWorld is written directly; a dynamic part would have it overwritten by the transform system.
        private void Execute(ref LocalToWorld localToWorld, in HarvestedNodeVisualPartRestingMatrix restingMatrix, in HarvestedNodeVisualPart visualPart)
        {
            bool nodeIsEmpty;
            ResourceNode resourceNode = default;
            bool hasResourceNode = resourceNodeLookup.HasComponent(visualPart.node);
            if (hasResourceNode)
            {
                resourceNode = resourceNodeLookup[visualPart.node];
            }

            if (harvestedNodeStumpLookup.HasComponent(visualPart.node))
            {
                nodeIsEmpty = harvestedNodeStumpLookup.IsComponentEnabled(visualPart.node);
            }
            else if (hasResourceNode)
            {
                nodeIsEmpty = resourceNode.remaining <= 0;
            }
            else
            {
                return;
            }

            float4x4 target;
            if (treeFellingLookup.TryGetComponent(visualPart.node, out TreeFelling treeFelling))
            {
                target = TreeFellingPartMatrix(restingMatrix.localToWorld, visualPart.showWhenStump != 0, nodeIsEmpty, treeFelling);
                WriteIfChanged(ref localToWorld, target);
                return;
            }

            bool visible = nodeIsEmpty == (visualPart.showWhenStump != 0);
            if (!visible)
            {
                target = math.mul(restingMatrix.localToWorld, float4x4.Scale(HiddenScale));
            }
            else if (visualPart.showWhenStump != 0)
            {
                target = restingMatrix.localToWorld;
            }
            else
            {
                float stepScale = 1f;
                if (hasResourceNode && resourceNodePresentationLookup.HasComponent(visualPart.node))
                {
                    ResourceNodePresentation presentation = resourceNodePresentationLookup[visualPart.node];
                    stepScale = ResourceNodeVisualStepMath.Scale(resourceNode.remaining, presentation.fullAmount, presentation.fullScale, presentation.emptyScale);
                }

                target = math.mul(restingMatrix.localToWorld, float4x4.Scale(stepScale));
            }

            WriteIfChanged(ref localToWorld, target);
        }

        private float4x4 TreeFellingPartMatrix(float4x4 restingLocalToWorld, bool isStumpPart, bool nodeIsEmpty, TreeFelling treeFelling)
        {
            bool standingWhole = treeFelling.phase == TreeFellingPhase.Standing && !nodeIsEmpty;
            if (isStumpPart)
            {
                return standingWhole ? math.mul(restingLocalToWorld, float4x4.Scale(HiddenScale)) : restingLocalToWorld;
            }

            if (standingWhole)
            {
                return restingLocalToWorld;
            }

            if (treeFelling.phase == TreeFellingPhase.Toppling)
            {
                float angleRadians = TreeFellingRules.ToppleAngleRadians(treeFelling.toppleElapsedSeconds, toppleDurationSeconds);
                return TreeFellingRules.ToppledMatrix(restingLocalToWorld, treeFelling.fallDirection, angleRadians);
            }

            return math.mul(restingLocalToWorld, float4x4.Scale(HiddenScale));
        }

        private static void WriteIfChanged(ref LocalToWorld localToWorld, float4x4 target)
        {
            if (math.lengthsq(localToWorld.Value.c0 - target.c0) + math.lengthsq(localToWorld.Value.c1 - target.c1)
                + math.lengthsq(localToWorld.Value.c2 - target.c2) <= 1e-10f)
            {
                return;
            }

            localToWorld.Value = target;
        }
    }
}
