// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit
{
    /// <summary>
    /// <c>OrderFirst</c> in <see cref="AnimationToolkitRagdollSystemGroup"/>: seeds a ragdoll's
    /// first substep the moment its <see cref="RagdollActor"/> switches on — captures the pre-drop
    /// pose, seeds every body's world position/orientation, resolves and caches the billboard
    /// gravity frame, and consumes an optional <see cref="RagdollLaunch"/>. Every other system in
    /// the group reads <see cref="RagdollBody.state"/> or the cached frame, so both must hold this
    /// frame's freshly seeded values before <c>RagdollSolveSystem</c> predicts a substep from them.
    /// </summary>
    [UpdateInGroup(typeof(AnimationToolkitRagdollSystemGroup), OrderFirst = true)]
    [BurstCompile]
    public partial struct RagdollCaptureSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RagdollBody>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SeedMergedActorsOnSwitchOn(ref state);

            CaptureRagdollJob captureJob = new CaptureRagdollJob
            {
                localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
                parentLookup = SystemAPI.GetComponentLookup<Parent>(true),
                postTransformMatrixLookup = SystemAPI.GetComponentLookup<PostTransformMatrix>(true),
                billboardMemberLookup = SystemAPI.GetComponentLookup<BillboardMember>(true),
                billboardRootElementLookup = SystemAPI.GetBufferLookup<BillboardRootElement>(true),
                mergedRigLookup = SystemAPI.GetComponentLookup<MergedRig>(true),
                localToWorldLookup = SystemAPI.GetComponentLookup<LocalToWorld>(true),
                launchLookup = SystemAPI.GetComponentLookup<RagdollLaunch>()
            };
            state.Dependency = captureJob.ScheduleParallel(state.Dependency);
        }

        // Main thread: the row allocator is not thread safe. Merged bodies are seeded here, so the
        // capture job skips them and only node bodies take its path.
        private void SeedMergedActorsOnSwitchOn(ref SystemState state)
        {
            if (!SystemAPI.HasSingleton<PoseRowStore>())
            {
                return;
            }
            // Only a merged ragdoll that is on and not yet frozen can need seeding. Without one, return before
            // CompleteDependency: it stalled the main thread every frame of a crowd with no ragdoll in it.
            EntityQuery liveMergedRagdollQuery = SystemAPI.QueryBuilder()
                .WithAll<MergedRig, ActorPoseRow, RagdollActor>().WithNone<RagdollFrozen>().Build();
            if (liveMergedRagdollQuery.IsEmpty)
            {
                return;
            }

            // Completes the previous frame's jobs on RagdollBody/PlaybackLayer before main-thread access.
            state.CompleteDependency();

            RefRW<PoseRowStore> poseRowStoreReference = SystemAPI.GetSingletonRW<PoseRowStore>();
            ComponentLookup<LocalToWorld> localToWorldLookup = SystemAPI.GetComponentLookup<LocalToWorld>(true);
            ComponentLookup<VatPoseRowProperty> poseRowPropertyLookup = SystemAPI.GetComponentLookup<VatPoseRowProperty>();

            foreach ((
                RefRO<RagdollState> ragdollState,
                RefRO<MergedRig> mergedRig,
                RefRO<ClipRegistry> clipRegistry,
                RefRW<ActorPoseRow> actorPoseRow,
                EnabledRefRW<RagdollActor> ragdollActorEnabled,
                DynamicBuffer<PlaybackLayer> playbackLayers,
                DynamicBuffer<RagdollBody> bodyElements,
                Entity actorEntity)
                in SystemAPI.Query<
                    RefRO<RagdollState>,
                    RefRO<MergedRig>,
                    RefRO<ClipRegistry>,
                    RefRW<ActorPoseRow>,
                    EnabledRefRW<RagdollActor>,
                    DynamicBuffer<PlaybackLayer>,
                    DynamicBuffer<RagdollBody>>().WithEntityAccess())
            {
                // An EnabledRefRW parameter filters to enabled actors only.
                if ((ragdollState.ValueRO.flags & RagdollStateFlags.CaptureNeeded) == 0)
                {
                    continue;
                }
                if (!mergedRig.ValueRO.Value.IsCreated || !clipRegistry.ValueRO.Value.IsCreated)
                {
                    // Without the blobs the bodies would simulate from position 0; switching off makes the host play a baked death.
                    ragdollActorEnabled.ValueRW = false;
                    continue;
                }

                if (actorPoseRow.ValueRO.row < 0)
                {
                    actorPoseRow.ValueRW.row = poseRowStoreReference.ValueRW.allocator.Take();
                    int takenRow = actorPoseRow.ValueRO.row;
                    if (takenRow >= 0 && poseRowStoreReference.ValueRO.owners.IsCreated
                        && takenRow < poseRowStoreReference.ValueRO.owners.Length)
                    {
                        poseRowStoreReference.ValueRW.owners[takenRow] = actorEntity;
                    }
                }
                int row = actorPoseRow.ValueRO.row;
                if (row < 0 || row >= poseRowStoreReference.ValueRO.rowCount)
                {
                    // No free row: stays off with CaptureNeeded set and row -1 (the host plays a baked death); the capture job skips disabled actors.
                    ragdollActorEnabled.ValueRW = false;
                    continue;
                }

                float4x4 visualRootLocalToWorld = float4x4.identity;
                if (localToWorldLookup.HasComponent(mergedRig.ValueRO.visualRoot))
                {
                    visualRootLocalToWorld = localToWorldLookup[mergedRig.ValueRO.visualRoot].Value;
                }

                DynamicBuffer<MergedGroupRef> mergedGroupRefs = SystemAPI.GetBuffer<MergedGroupRef>(actorEntity);
                for (int groupIndex = 0; groupIndex < mergedGroupRefs.Length; groupIndex++)
                {
                    Entity groupEntity = mergedGroupRefs[groupIndex].group;
                    if (poseRowPropertyLookup.HasComponent(groupEntity))
                    {
                        poseRowPropertyLookup[groupEntity] = new VatPoseRowProperty { Value = row };
                    }
                }

                ref MergedRigBlob mergedRigBlob = ref mergedRig.ValueRO.Value.Value;
                ref ClipRegistryBlob registryBlob = ref clipRegistry.ValueRO.Value.Value;
                NativeArray<PlaybackLayer> layerArray = playbackLayers.AsNativeArray();

                int boneCount = math.min(mergedRigBlob.bones.Length, PoseRowStore.BonesPerRow);
                for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
                {
                    MergedPoseMath.SampleMergedBoneRootPose(
                        ref registryBlob, in layerArray, ref mergedRigBlob, boneIndex, out float4x4 boneRootMatrix);
                    float4x4 skinMatrix = math.mul(boneRootMatrix, mergedRigBlob.restBoneInverse[boneIndex]);
                    for (int matrixRow = 0; matrixRow < PoseRowStore.TexelsPerBone; matrixRow++)
                    {
                        poseRowStoreReference.ValueRW.texels[PoseRowStore.TexelIndex(row, boneIndex, matrixRow)] =
                            new float4(
                                skinMatrix.c0[matrixRow],
                                skinMatrix.c1[matrixRow],
                                skinMatrix.c2[matrixRow],
                                skinMatrix.c3[matrixRow]);
                    }
                }
                // Set directly rather than via PoseRowTextureSystem.MarkDirty: that is a managed SystemBase's static, not callable from this Burst system.
                poseRowStoreReference.ValueRW.dirty.Value = 1;

                DynamicBuffer<RagdollBody> writableBodyElements = bodyElements;
                for (int bodyIndex = 0; bodyIndex < writableBodyElements.Length; bodyIndex++)
                {
                    RagdollBody body = writableBodyElements[bodyIndex];
                    if (!body.mergedBone.IsMerged
                        || body.mergedBone.boneIndex < 0
                        || body.mergedBone.boneIndex >= mergedRigBlob.bones.Length)
                    {
                        continue;
                    }

                    MergedPoseMath.SampleMergedBoneRootPose(
                        ref registryBlob, in layerArray, ref mergedRigBlob, body.mergedBone.boneIndex, out float4x4 bodyRootMatrix);
                    float4x4 bodyWorldMatrix = math.mul(visualRootLocalToWorld, bodyRootMatrix);
                    MergedPoseMath.ExtractSignedScaleAndRotation(
                        in bodyWorldMatrix, out float3 bodyWorldScaleUnused, out quaternion bodyWorldRotation);

                    RagdollBodyState seededState = default;
                    seededState.orientation = bodyWorldRotation;
                    seededState.position = bodyWorldMatrix.c3.xyz
                        + math.mul(bodyWorldRotation, body.parameters.boxCenter);
                    seededState.linearVelocity = float3.zero;
                    seededState.angularVelocity = float3.zero;
                    body.state = seededState;
                    writableBodyElements[bodyIndex] = body;
                }
            }
        }
    }

    // WithPresent(RagdollActor), read explicitly via EnabledRefRO below, rather than a naked
    // EnabledRefRO<RagdollActor> parameter: that would silently enrol RagdollActor as an
    // enabled-filtered All component, which happens to read correctly here but would be the wrong
    // filter the moment this job's shape was copied for something that also needed disabled actors.
    [BurstCompile]
    [WithPresent(typeof(RagdollActor))]
    internal partial struct CaptureRagdollJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<LocalTransform> localTransformLookup;
        [ReadOnly] public ComponentLookup<Parent> parentLookup;
        [ReadOnly] public ComponentLookup<PostTransformMatrix> postTransformMatrixLookup;
        [ReadOnly] public ComponentLookup<BillboardMember> billboardMemberLookup;
        [ReadOnly] public BufferLookup<BillboardRootElement> billboardRootElementLookup;
        [ReadOnly] public ComponentLookup<MergedRig> mergedRigLookup;
        [ReadOnly] public ComponentLookup<LocalToWorld> localToWorldLookup;

        // Not [ReadOnly]: capture both reads a pending launch and disables it once consumed.
        [NativeDisableParallelForRestriction] public ComponentLookup<RagdollLaunch> launchLookup;

        private void Execute(
            Entity actorEntity,
            EnabledRefRO<RagdollActor> ragdollActorEnabled,
            in RagdollRigConfig rigConfig,
            ref RagdollState ragdollState,
            ref DynamicBuffer<RagdollBody> bodyElements,
            ref DynamicBuffer<RagdollRestPose> restPoseElements)
        {
            if (!ragdollActorEnabled.ValueRO)
            {
                return;
            }
            if ((ragdollState.flags & RagdollStateFlags.CaptureNeeded) == 0)
            {
                return;
            }
            if (bodyElements.Length == 0)
            {
                // Cannot happen through ActorBaker's opt-in-or-nothing rule, but a Burst-compiled
                // job has no assert to lean on, so this stays a defensive early-out rather than an
                // index into an empty buffer.
                return;
            }

            Entity mergedVisualRoot = Entity.Null;
            float4x4 mergedVisualRootLocalToWorld = float4x4.identity;
            bool hasMergedVisualRoot = false;
            if (mergedRigLookup.HasComponent(actorEntity))
            {
                mergedVisualRoot = mergedRigLookup[actorEntity].visualRoot;
                if (localToWorldLookup.HasComponent(mergedVisualRoot))
                {
                    mergedVisualRootLocalToWorld = localToWorldLookup[mergedVisualRoot].Value;
                    hasMergedVisualRoot = true;
                }
            }

            for (int bodyIndex = 0; bodyIndex < bodyElements.Length; bodyIndex++)
            {
                ref RagdollBody body = ref bodyElements.ElementAt(bodyIndex);
                if (body.mergedBone.IsMerged)
                {
                    // Seeded on the main thread from its shown bone pose.
                    continue;
                }
                Entity node = body.node;
                if (!localTransformLookup.HasComponent(node))
                {
                    continue;
                }

                // The rest pose is the node's own local values, not a world quantity — restoring it
                // later is a direct write-back, no chain to walk.
                restPoseElements[bodyIndex] = new RagdollRestPose
                {
                    localTransform = localTransformLookup[node],
                    postTransformMatrix = postTransformMatrixLookup.HasComponent(node)
                        ? postTransformMatrixLookup[node]
                        : new PostTransformMatrix { Value = float4x4.identity }
                };

                quaternion nodeWorldRotation;
                float3 nodeWorldPosition;
                if (hasMergedVisualRoot)
                {
                    // A merged actor's loose parts hang under a follower (PostTransformMatrix) under the merged root;
                    // the LocalTransform-only walk would miss both, so walk full matrices anchored at the root's LocalToWorld.
                    RagdollTransformMath.ComputeWorldMatrixWithAnchor(
                        in node, in localTransformLookup, in parentLookup, in postTransformMatrixLookup,
                        mergedVisualRoot, in mergedVisualRootLocalToWorld, out float4x4 nodeWorldMatrix);
                    MergedPoseMath.ExtractSignedScaleAndRotation(
                        in nodeWorldMatrix, out float3 nodeWorldScaleUnused, out nodeWorldRotation);
                    nodeWorldPosition = nodeWorldMatrix.c3.xyz;
                }
                else
                {
                    RagdollTransformMath.ComputeWorldTransform(
                        in node, in localTransformLookup, in parentLookup, out LocalTransform nodeWorldTransform);
                    nodeWorldRotation = nodeWorldTransform.Rotation;
                    nodeWorldPosition = nodeWorldTransform.Position;
                }

                // The solver's body frame is the box's own center of mass, not the node's origin —
                // boxCenter folds in here.
                RagdollBodyState seededState = default;
                seededState.orientation = nodeWorldRotation;
                seededState.position = nodeWorldPosition
                    + math.mul(nodeWorldRotation, body.parameters.boxCenter);
                seededState.linearVelocity = float3.zero;
                seededState.angularVelocity = float3.zero;
                body.state = seededState;
            }

            // The gravity frame is resolved from the root body's node: RagdollBody's own
            // shallowest-first ordering guarantees index 0 has no ragdolled ancestor. Re-resolved
            // every step by RagdollSolveSystem thereafter. Only attempted in Planar2D — Spatial3D
            // reads world gravity directly and never needs a frame.
            quaternion frameRotation = quaternion.identity;
            if (rigConfig.space == RagdollSpace.Planar2D)
            {
                Entity rootNode = bodyElements[0].node;
                if (billboardMemberLookup.HasComponent(rootNode))
                {
                    BillboardMember member = billboardMemberLookup[rootNode];
                    // Failure (no root, or the root was removed since bake) falls back to world
                    // identity, so a ragdoll on a rig with no billboard root simulates in the world
                    // XY plane rather than refusing to run.
                    BillboardApi.TryGetFrame(in member, in billboardRootElementLookup, out frameRotation);
                }
                else if (bodyElements[0].mergedBone.IsMerged && mergedRigLookup.HasComponent(actorEntity))
                {
                    // A merged root body has no node; the merged root sits under the billboard node, so its world rotation is the frame.
                    Entity visualRoot = mergedRigLookup[actorEntity].visualRoot;
                    if (localToWorldLookup.HasComponent(visualRoot))
                    {
                        float4x4 visualRootMatrix = localToWorldLookup[visualRoot].Value;
                        MergedPoseMath.ExtractSignedScaleAndRotation(in visualRootMatrix, out float3 ignoredScale, out frameRotation);
                    }
                }
            }
            ragdollState.frameRotation = frameRotation;
            RagdollSolver.ComputePlaneNormal(in frameRotation, out float3 planeNormal);
            ragdollState.planeNormal = planeNormal;

            // The actor root's own world position, captured once here and never revisited — unlike
            // frameRotation, this does not need to track anything after the drop.
            RagdollTransformMath.ComputeWorldTransform(
                in actorEntity, in localTransformLookup, in parentLookup, out LocalTransform actorWorldTransform);
            ragdollState.planeOrigin = actorWorldTransform.Position;

            ragdollState.substepAccumulator = 0f;
            ragdollState.sleepTimer = 0f;
            ragdollState.flags &= ~(RagdollStateFlags.CaptureNeeded | RagdollStateFlags.Sleeping);

            // Raised here rather than by whoever enables the ragdoll, because this is the moment a
            // rest pose actually exists to restore. Setting it any earlier would let
            // RagdollReleaseSystem write an uncaptured (zeroed) buffer over a perfectly good animated pose.
            ragdollState.flags |= RagdollStateFlags.RestoreNeeded;

            if (launchLookup.HasComponent(actorEntity))
            {
                // Lands on the root body only: RagdollLaunch carries no body index, and the root is
                // what every other body's joint/limit constraints anchor against, so a hit there
                // propagates through the chain over the following substeps.
                RagdollLaunch launch = launchLookup[actorEntity];
                ref RagdollBody rootBody = ref bodyElements.ElementAt(0);
                RagdollBodyState rootState = rootBody.state;
                RagdollSolver.ApplyLaunchImpulse(
                    in rootBody.parameters, ref rootState,
                    in launch.worldImpulse, in launch.worldPoint, in launch.worldTorque);
                rootBody.state = rootState;
                launchLookup.SetComponentEnabled(actorEntity, false);
            }
        }
    }
}
