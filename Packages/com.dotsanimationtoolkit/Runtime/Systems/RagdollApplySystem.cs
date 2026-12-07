// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit
{
    /// <summary>
    /// Runs after <c>RagdollSolveSystem</c>: writes every active ragdoll's solved pose back onto
    /// its nodes' <see cref="LocalTransform"/>. Must write every frame, even a sleeping one —
    /// <c>TransformApplySystem</c> stomps every visible part's <c>LocalTransform</c> unconditionally
    /// earlier in the frame, so skipping this write on a "nothing changed" sleeping frame lets that
    /// animated pose stand uncorrected and a settled ragdoll snaps back to its animated stance.
    /// </summary>
    [UpdateInGroup(typeof(AnimationToolkitRagdollSystemGroup))]
    [UpdateAfter(typeof(RagdollSolveSystem))]
    [BurstCompile]
    public partial struct RagdollApplySystem : ISystem
    {
        private EntityQuery unfrozenMergedRagdollQuery;
        private EntityQuery mergedRagdollWithoutFrozenComponentQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RagdollBody>();
            // Merged actors are baked with RagdollFrozen, but an actor without it is never frozen, so two queries.
            unfrozenMergedRagdollQuery = SystemAPI.QueryBuilder()
                .WithAll<RagdollActor, MergedRig, ActorPoseRow>().WithDisabled<RagdollFrozen>().Build();
            mergedRagdollWithoutFrozenComponentQuery = SystemAPI.QueryBuilder()
                .WithAll<RagdollActor, MergedRig, ActorPoseRow>().WithNone<RagdollFrozen>().Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool poseRowStoreExists = SystemAPI.TryGetSingleton<PoseRowStore>(out PoseRowStore poseRowStore);
            ApplyRagdollJob applyJob = new ApplyRagdollJob
            {
                localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(),
                parentLookup = SystemAPI.GetComponentLookup<Parent>(true),
                localToWorldLookup = SystemAPI.GetComponentLookup<LocalToWorld>(true),
                mergedRigLookup = SystemAPI.GetComponentLookup<MergedRig>(true),
                actorPoseRowLookup = SystemAPI.GetComponentLookup<ActorPoseRow>(true),
                ragdollFrozenLookup = SystemAPI.GetComponentLookup<RagdollFrozen>(true),
                poseRowStoreExists = poseRowStoreExists,
                poseRowTexels = poseRowStoreExists ? poseRowStore.texels : default
            };
            state.Dependency = applyJob.ScheduleParallel(state.Dependency);

            // Set directly: PoseRowTextureSystem.MarkDirty lives on a managed class, which this Burst system must not call.
            // IsEmpty (not IsEmptyIgnoreFilter) honours the enabled bits, so a frozen corpse stops forcing uploads.
            bool anyMergedRowWrittenThisFrame =
                !unfrozenMergedRagdollQuery.IsEmpty || !mergedRagdollWithoutFrozenComponentQuery.IsEmpty;
            if (poseRowStoreExists && poseRowStore.dirty.IsCreated && anyMergedRowWrittenThisFrame)
            {
                poseRowStore.dirty.Value = 1;
            }
        }
    }

    // Parallel-safe despite the restriction disable: each actor's RagdollBody buffer names only
    // nodes in that same actor's own hierarchy, so different actors' Execute calls write disjoint
    // node entities even though the safety system cannot prove that statically.
    [BurstCompile]
    [WithAll(typeof(RagdollActor))]
    internal partial struct ApplyRagdollJob : IJobEntity
    {
        [NativeDisableParallelForRestriction] public ComponentLookup<LocalTransform> localTransformLookup;
        [ReadOnly] public ComponentLookup<Parent> parentLookup;

        [ReadOnly] public ComponentLookup<LocalToWorld> localToWorldLookup;
        [ReadOnly] public ComponentLookup<MergedRig> mergedRigLookup;
        [ReadOnly] public ComponentLookup<ActorPoseRow> actorPoseRowLookup;
        [ReadOnly] public ComponentLookup<RagdollFrozen> ragdollFrozenLookup;
        public bool poseRowStoreExists;
        // Each actor writes only its own pose row, so parallel writes never overlap.
        // Container safety is off as well: a world with no pose-row store passes a default array, which a job may not otherwise hold.
        [NativeDisableParallelForRestriction] [NativeDisableContainerSafetyRestriction] public NativeArray<float4> poseRowTexels;

        private void Execute(Entity actorEntity, in DynamicBuffer<RagdollBody> bodyElements)
        {
            // RagdollFrozen is opt-in on ragdoll actors, so it is read through a lookup, not a query filter.
            // Frozen skips only the merged texel writes (texels persist); node bodies are re-applied every frame because TransformApplySystem stomps them.
            bool isFrozen = ragdollFrozenLookup.HasComponent(actorEntity) && ragdollFrozenLookup.IsComponentEnabled(actorEntity);

            bool canWriteMergedRow = false;
            int rowIndex = -1;
            MergedRig mergedRig = default;
            float4x4 groupLocalToWorld = float4x4.identity;
            float4x4 groupWorldToLocal = float4x4.identity;
            if (!isFrozen && poseRowStoreExists && mergedRigLookup.HasComponent(actorEntity) && actorPoseRowLookup.HasComponent(actorEntity))
            {
                mergedRig = mergedRigLookup[actorEntity];
                rowIndex = actorPoseRowLookup[actorEntity].row;
                if (rowIndex >= 0 && rowIndex < poseRowTexels.Length / (PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone)
                    && mergedRig.Value.IsCreated && localToWorldLookup.HasComponent(mergedRig.visualRoot))
                {
                    groupLocalToWorld = localToWorldLookup[mergedRig.visualRoot].Value;
                    groupWorldToLocal = math.inverse(groupLocalToWorld);
                    canWriteMergedRow = true;
                }
            }

            for (int bodyIndex = 0; bodyIndex < bodyElements.Length; bodyIndex++)
            {
                RagdollBody body = bodyElements[bodyIndex];
                if (body.mergedBone.IsMerged)
                {
                    int boneIndex = body.mergedBone.boneIndex;
                    if (canWriteMergedRow && boneIndex >= 0 && boneIndex < PoseRowStore.BonesPerRow
                        && boneIndex < mergedRig.Value.Value.restBoneInverse.Length)
                    {
                        // Same boxCenter rule as the node path: unscaled, rotated by the body orientation.
                        float4x4 restBoneInverse = mergedRig.Value.Value.restBoneInverse[boneIndex];
                        // Rest world scale only: a sampled animated scale is not kept once the body is rigid.
                        float4x4 restNodeWorld = math.mul(groupLocalToWorld, math.inverse(restBoneInverse));
                        MergedPoseMath.ExtractSignedScaleAndRotation(
                            in restNodeWorld, out float3 nodeWorldScale, out quaternion restRotationUnused);
                        MergedPoseMath.BodyWorldPoseToBoneRow(
                            in body.state.position, in body.state.orientation, in body.parameters.boxCenter,
                            in nodeWorldScale, in groupWorldToLocal, in restBoneInverse, out float3x4 boneRow);
                        WriteBoneRow(rowIndex, boneIndex, in boneRow);
                    }
                    continue;
                }

                Entity node = body.node;
                if (!localTransformLookup.HasComponent(node))
                {
                    continue;
                }

                // Invert RagdollCaptureSystem's boxCenter fold-in to recover the node's own world pose.
                float3 nodeWorldPosition =
                    body.state.position - math.mul(body.state.orientation, body.parameters.boxCenter);
                quaternion nodeWorldRotation = body.state.orientation;

                // Bodies are written shallowest-first (RagdollBody's own ordering guarantee), so by
                // the time this reaches a child body, a parent that is itself a body already holds
                // this frame's solved LocalTransform, and this walk picks that up rather than a stale one.
                RagdollTransformMath.ComputeParentWorldTransform(
                    in node, in localTransformLookup, in parentLookup, out LocalTransform parentWorldTransform);

                float parentScale = parentWorldTransform.Scale;
                float3 localPosition = math.abs(parentScale) > 1e-8f
                    ? math.mul(math.inverse(parentWorldTransform.Rotation), nodeWorldPosition - parentWorldTransform.Position)
                        / parentScale
                    : float3.zero;
                quaternion localRotation = math.mul(math.inverse(parentWorldTransform.Rotation), nodeWorldRotation);

                // Scale is preserved, not reset: the solver tracks only position and orientation, so
                // a node's scale is whatever TransformApplySystem already wrote it to this frame.
                float existingScale = localTransformLookup[node].Scale;
                localTransformLookup[node] = new LocalTransform
                {
                    Position = localPosition,
                    Rotation = localRotation,
                    Scale = existingScale
                };
            }

            if (canWriteMergedRow)
            {
                // Second pass, after every body wrote: a bone without a body rigidly follows its source bone's fresh texels.
                ref MergedRigBlob rigBlob = ref mergedRig.Value.Value;
                int boneCount = math.min(rigBlob.bones.Length, PoseRowStore.BonesPerRow);
                for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
                {
                    int sourceBone = rigBlob.bones[boneIndex].bodySourceBone;
                    if (sourceBone < 0 || sourceBone == boneIndex || sourceBone >= PoseRowStore.BonesPerRow)
                    {
                        continue;
                    }

                    for (int matrixRow = 0; matrixRow < PoseRowStore.TexelsPerBone; matrixRow++)
                    {
                        poseRowTexels[PoseRowStore.TexelIndex(rowIndex, boneIndex, matrixRow)] =
                            poseRowTexels[PoseRowStore.TexelIndex(rowIndex, sourceBone, matrixRow)];
                    }
                }
            }
        }

        private void WriteBoneRow(int rowIndex, int boneIndex, in float3x4 boneRow)
        {
            for (int matrixRow = 0; matrixRow < PoseRowStore.TexelsPerBone; matrixRow++)
            {
                poseRowTexels[PoseRowStore.TexelIndex(rowIndex, boneIndex, matrixRow)] =
                    new float4(boneRow.c0[matrixRow], boneRow.c1[matrixRow], boneRow.c2[matrixRow], boneRow.c3[matrixRow]);
            }
        }
    }
}
