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
    /// A part whose prefab parent was merged away follows that merged bone: world = visual root x bone root
    /// matrix x own local matrix. Needs <c>PostTransformMatrix</c> on the follower (the baker adds it) since
    /// the remainder of the matrix after the bone's rigid part has to live somewhere.
    /// </summary>
    [UpdateInGroup(typeof(AnimationToolkitPresentationSystemGroup))]
    [UpdateAfter(typeof(TransformApplySystem))]
    [UpdateAfter(typeof(AnimationToolkitRagdollSystemGroup))]
    [UpdateBefore(typeof(PoseRowTextureSystem))]
    [UpdateBefore(typeof(SocketResolveSystem))]
    [BurstCompile]
    public partial struct SocketFollowPartSystem : ISystem
    {
        private ComponentLookup<ClipRegistry> clipRegistryLookup;
        private BufferLookup<PlaybackLayer> playbackLayerLookup;
        private ComponentLookup<MergedRig> mergedRigLookup;
        private ComponentLookup<ActorPoseRow> actorPoseRowLookup;
        private ComponentLookup<RagdollActor> ragdollActorLookup;
        private BufferLookup<RagdollBody> ragdollBodyLookup;
        private ComponentLookup<TargetPose> targetPoseLookup;
        private BufferLookup<FollowedBonePose> followedBonePoseLookup;
        private ComponentLookup<FollowedBoneSampleState> followedBoneSampleStateLookup;
        private ComponentLookup<AnimVisible> animVisibleLookup;
        private ComponentLookup<SampleSettings> sampleSettingsLookup;
        private ComponentLookup<AnimLod> animLodLookup;
        private float previousElapsedTime;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SocketFollow>();
            previousElapsedTime = 0f;
            followedBonePoseLookup = state.GetBufferLookup<FollowedBonePose>(true);
            followedBoneSampleStateLookup = state.GetComponentLookup<FollowedBoneSampleState>(true);
            animVisibleLookup = state.GetComponentLookup<AnimVisible>(true);
            sampleSettingsLookup = state.GetComponentLookup<SampleSettings>(true);
            animLodLookup = state.GetComponentLookup<AnimLod>(true);
            clipRegistryLookup = state.GetComponentLookup<ClipRegistry>(true);
            playbackLayerLookup = state.GetBufferLookup<PlaybackLayer>(true);
            mergedRigLookup = state.GetComponentLookup<MergedRig>(true);
            actorPoseRowLookup = state.GetComponentLookup<ActorPoseRow>(true);
            ragdollActorLookup = state.GetComponentLookup<RagdollActor>(true);
            ragdollBodyLookup = state.GetBufferLookup<RagdollBody>(true);
            targetPoseLookup = state.GetComponentLookup<TargetPose>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            clipRegistryLookup.Update(ref state);
            playbackLayerLookup.Update(ref state);
            mergedRigLookup.Update(ref state);
            actorPoseRowLookup.Update(ref state);
            ragdollActorLookup.Update(ref state);
            ragdollBodyLookup.Update(ref state);
            targetPoseLookup.Update(ref state);
            followedBonePoseLookup.Update(ref state);
            followedBoneSampleStateLookup.Update(ref state);
            animVisibleLookup.Update(ref state);
            sampleSettingsLookup.Update(ref state);
            animLodLookup.Update(ref state);

            float currentElapsedTime = (float)SystemAPI.Time.ElapsedTime;
            float defaultSampleRateHz = 0f;
            if (SystemAPI.TryGetSingleton(out AnimationToolkitConfig toolkitConfig))
            {
                defaultSampleRateHz = toolkitConfig.defaultSampleRateHz;
            }

            SampleFollowedBonesJob sampleJob = new SampleFollowedBonesJob
            {
                previousElapsedTime = previousElapsedTime,
                currentElapsedTime = currentElapsedTime,
                defaultSampleRateHz = defaultSampleRateHz,
                animLodLookup = animLodLookup,
                actorPoseRowLookup = actorPoseRowLookup
            };
            state.Dependency = sampleJob.ScheduleParallel(state.Dependency);

            bool hasPoseRowStore = SystemAPI.TryGetSingleton(out PoseRowStore poseRowStore);
            SocketFollowPartJob followJob = new SocketFollowPartJob
            {
                followedBonePoseLookup = followedBonePoseLookup,
                followedBoneSampleStateLookup = followedBoneSampleStateLookup,
                animVisibleLookup = animVisibleLookup,
                sampleSettingsLookup = sampleSettingsLookup,
                clipRegistryLookup = clipRegistryLookup,
                playbackLayerLookup = playbackLayerLookup,
                mergedRigLookup = mergedRigLookup,
                actorPoseRowLookup = actorPoseRowLookup,
                ragdollActorLookup = ragdollActorLookup,
                ragdollBodyLookup = ragdollBodyLookup,
                targetPoseLookup = targetPoseLookup,
                hasPoseRowStore = hasPoseRowStore,
                poseRowTexels = hasPoseRowStore ? poseRowStore.texels : default
            };
            state.Dependency = followJob.ScheduleParallel(state.Dependency);

            previousElapsedTime = currentElapsedTime;
        }
    }

    // Samples each followed bone once per actor on the body's own tick predicate, so followers step with their body.
    [BurstCompile]
    [WithAll(typeof(AnimVisible))]
    internal partial struct SampleFollowedBonesJob : IJobEntity
    {
        public float previousElapsedTime;
        public float currentElapsedTime;
        public float defaultSampleRateHz;
        [ReadOnly] public ComponentLookup<AnimLod> animLodLookup;
        [ReadOnly] public ComponentLookup<ActorPoseRow> actorPoseRowLookup;

        private void Execute(
            Entity actorEntity,
            in MergedRig mergedRig,
            in ClipRegistry clipRegistry,
            in DynamicBuffer<PlaybackLayer> layers,
            in SampleSettings sampleSettings,
            ref DynamicBuffer<FollowedBonePose> followedBones,
            ref FollowedBoneSampleState sampleState)
        {
            sampleState.sampledThisFrame = 0;

            // Pose-row actors are read from the row by the follower, every frame.
            if (actorPoseRowLookup.HasComponent(actorEntity) && actorPoseRowLookup[actorEntity].row >= 0)
            {
                return;
            }

            byte lodLevel = animLodLookup.HasComponent(actorEntity) ? animLodLookup[actorEntity].level : (byte)0;
            float requestedRateHz = sampleSettings.rateHz > 0f ? sampleSettings.rateHz : defaultSampleRateHz;
            float effectiveRateHz = AnimationLodResolver.EffectiveSampleRateHz(lodLevel, requestedRateHz);
            bool shouldSample = ClipSampler.ShouldSample(
                previousElapsedTime, currentElapsedTime, effectiveRateHz, sampleSettings.phase01);
            if (!shouldSample && sampleState.hasSampledOnce != 0)
            {
                return;
            }

            BlobAssetReference<MergedRigBlob> mergedRigReference = mergedRig.Value;
            if (!mergedRigReference.IsCreated)
            {
                return;
            }

            ref MergedRigBlob mergedRigBlob = ref mergedRigReference.Value;
            BlobAssetReference<ClipRegistryBlob> registryReference = clipRegistry.Value;
            ref ClipRegistryBlob registry = ref registryReference.Value;
            DynamicBuffer<PlaybackLayer> layerBuffer = layers;
            NativeArray<PlaybackLayer> layerArray = layerBuffer.AsNativeArray();

            for (int slotIndex = 0; slotIndex < followedBones.Length; slotIndex++)
            {
                FollowedBonePose followedBone = followedBones[slotIndex];
                if (followedBone.mergedBoneIndex < 0 || followedBone.mergedBoneIndex >= mergedRigBlob.bones.Length)
                {
                    continue;
                }

                MergedPoseMath.SampleMergedBoneRootPose(
                    ref registry, in layerArray, ref mergedRigBlob, followedBone.mergedBoneIndex, out float4x4 boneRootMatrix);
                followedBone.boneRootMatrix = boneRootMatrix;
                followedBones[slotIndex] = followedBone;
            }

            sampleState.hasSampledOnce = 1;
            sampleState.sampledThisFrame = 1;
        }
    }

    [BurstCompile]
    internal partial struct SocketFollowPartJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<ClipRegistry> clipRegistryLookup;
        [ReadOnly] public BufferLookup<PlaybackLayer> playbackLayerLookup;
        [ReadOnly] public ComponentLookup<MergedRig> mergedRigLookup;
        [ReadOnly] public ComponentLookup<ActorPoseRow> actorPoseRowLookup;
        [ReadOnly] public ComponentLookup<RagdollActor> ragdollActorLookup;
        [ReadOnly] public BufferLookup<RagdollBody> ragdollBodyLookup;
        [ReadOnly] public ComponentLookup<TargetPose> targetPoseLookup;
        [ReadOnly] public BufferLookup<FollowedBonePose> followedBonePoseLookup;
        [ReadOnly] public ComponentLookup<FollowedBoneSampleState> followedBoneSampleStateLookup;
        [ReadOnly] public ComponentLookup<AnimVisible> animVisibleLookup;
        [ReadOnly] public ComponentLookup<SampleSettings> sampleSettingsLookup;
        public bool hasPoseRowStore;
        [ReadOnly] [NativeDisableContainerSafetyRestriction] public NativeArray<float4> poseRowTexels;

        private void Execute(
            Entity followerEntity,
            in SocketFollow socketFollow,
            ref LocalTransform localTransform,
            ref PostTransformMatrix postTransformMatrix)
        {
            Entity actorEntity = socketFollow.actor;
            if (!mergedRigLookup.HasComponent(actorEntity) || !clipRegistryLookup.HasComponent(actorEntity))
            {
                return;
            }

            bool hasOwnTargetPose = targetPoseLookup.HasComponent(followerEntity);
            if (hasOwnTargetPose && IsDrivenByRagdoll(actorEntity, followerEntity))
            {
                return;
            }

            MergedRig mergedRig = mergedRigLookup[actorEntity];
            if (!mergedRig.Value.IsCreated)
            {
                return;
            }

            ref MergedRigBlob mergedRigBlob = ref mergedRig.Value.Value;
            int boneIndex = socketFollow.mergedBoneIndex;
            if (boneIndex < 0 || boneIndex >= mergedRigBlob.bones.Length)
            {
                return;
            }

            float4x4 boneRootMatrix;
            int poseRow = actorPoseRowLookup.HasComponent(actorEntity) ? actorPoseRowLookup[actorEntity].row : MergedPose.NoPoseRow;
            if (poseRow >= 0 && hasPoseRowStore && boneIndex < PoseRowStore.BonesPerRow)
            {
                float4x4 restBoneInverse = mergedRigBlob.restBoneInverse[boneIndex];
                SocketFollowMath.ReadBoneRootMatrixFromPoseRow(
                    in poseRowTexels, poseRow, boneIndex, in restBoneInverse, out boneRootMatrix);
            }
            else if (CanUseSharedSlot(actorEntity, in socketFollow, poseRow, boneIndex))
            {
                // The shared buffer is only refilled on the body's own sample ticks, so a follower steps exactly when its body does.
                // A follower with its own TargetPose is the exception: ApplyTargetPoseJob rewrote its local transform this
                // frame, so it is re-posed from the last sampled bone, or it sits at its own local pose between ticks.
                if (!animVisibleLookup.IsComponentEnabled(actorEntity))
                {
                    return;
                }

                FollowedBoneSampleState sampleState = followedBoneSampleStateLookup[actorEntity];
                bool reposeBetweenTicks = hasOwnTargetPose && sampleState.hasSampledOnce != 0;
                if (sampleState.sampledThisFrame == 0 && !reposeBetweenTicks)
                {
                    return;
                }

                boneRootMatrix = followedBonePoseLookup[actorEntity][socketFollow.followedBoneSlot].boneRootMatrix;
            }
            else
            {
                ref ClipRegistryBlob registry = ref clipRegistryLookup[actorEntity].Value.Value;
                NativeArray<PlaybackLayer> layers = playbackLayerLookup[actorEntity].AsNativeArray();
                MergedPoseMath.SampleMergedBoneRootPose(
                    ref registry, in layers, ref mergedRigBlob, boneIndex, out boneRootMatrix);
            }

            float4x4 ownLocalMatrix = socketFollow.restLocalMatrix;
            if (hasOwnTargetPose)
            {
                TargetPose ownPose = targetPoseLookup[followerEntity];
                MergedPoseMath.TargetPoseToLocalMatrix(in ownPose, out ownLocalMatrix);
            }

            float4x4 finalMatrix = math.mul(boneRootMatrix, ownLocalMatrix);

            // Position and rotation come from the bone's rigid part; everything else (scale, shear, flips) is the remainder in PostTransformMatrix.
            float3x3 boneRotationBasis = new float3x3(
                math.normalizesafe(boneRootMatrix.c0.xyz, new float3(1f, 0f, 0f)),
                math.normalizesafe(boneRootMatrix.c1.xyz, new float3(0f, 1f, 0f)),
                math.normalizesafe(boneRootMatrix.c2.xyz, new float3(0f, 0f, 1f)));
            quaternion boneRotation = new quaternion(boneRotationBasis);
            float3x3 remainder = math.mul(math.transpose(boneRotationBasis), new float3x3(finalMatrix));

            localTransform.Position = finalMatrix.c3.xyz;
            localTransform.Rotation = boneRotation;
            localTransform.Scale = 1f;
            postTransformMatrix.Value = new float4x4(
                new float4(remainder.c0, 0f),
                new float4(remainder.c1, 0f),
                new float4(remainder.c2, 0f),
                new float4(0f, 0f, 0f, 1f));
        }

        // A default SocketFollow has slot 0, so the actor must really carry the buffer; a pose-row actor keeps its row path.
        private bool CanUseSharedSlot(Entity actorEntity, in SocketFollow socketFollow, int poseRow, int boneIndex)
        {
            if (socketFollow.followedBoneSlot < 0 || poseRow >= 0)
            {
                return false;
            }

            if (ragdollActorLookup.HasComponent(actorEntity) && ragdollActorLookup.IsComponentEnabled(actorEntity))
            {
                return false;
            }

            if (!followedBonePoseLookup.HasBuffer(actorEntity)
                || !followedBoneSampleStateLookup.HasComponent(actorEntity)
                || !sampleSettingsLookup.HasComponent(actorEntity)
                || !animVisibleLookup.HasComponent(actorEntity))
            {
                return false;
            }

            DynamicBuffer<FollowedBonePose> followedBones = followedBonePoseLookup[actorEntity];
            return socketFollow.followedBoneSlot < followedBones.Length
                && followedBones[socketFollow.followedBoneSlot].mergedBoneIndex == boneIndex;
        }

        // A ragdoll body's node is the ragdoll's to move while it is on.
        private bool IsDrivenByRagdoll(Entity actorEntity, Entity followerEntity)
        {
            if (!ragdollActorLookup.HasComponent(actorEntity) || !ragdollActorLookup.IsComponentEnabled(actorEntity))
            {
                return false;
            }

            if (!ragdollBodyLookup.HasBuffer(actorEntity))
            {
                return false;
            }

            DynamicBuffer<RagdollBody> bodies = ragdollBodyLookup[actorEntity];
            for (int bodyIndex = 0; bodyIndex < bodies.Length; bodyIndex++)
            {
                if (bodies[bodyIndex].node == followerEntity)
                {
                    return true;
                }
            }

            return false;
        }

    }

    // One formula for a follower's matrix, shared with RagdollApplySystem, which needs this frame's value before this system runs.
    internal static class SocketFollowMath
    {
        public static void ReadPoseRowMatrix(in NativeArray<float4> poseRowTexels, int poseRow, int boneColumn, out float4x4 rowMatrix)
        {
            float4 texelRow0 = poseRowTexels[PoseRowStore.TexelIndex(poseRow, boneColumn, 0)];
            float4 texelRow1 = poseRowTexels[PoseRowStore.TexelIndex(poseRow, boneColumn, 1)];
            float4 texelRow2 = poseRowTexels[PoseRowStore.TexelIndex(poseRow, boneColumn, 2)];
            rowMatrix = new float4x4(
                new float4(texelRow0.x, texelRow1.x, texelRow2.x, 0f),
                new float4(texelRow0.y, texelRow1.y, texelRow2.y, 0f),
                new float4(texelRow0.z, texelRow1.z, texelRow2.z, 0f),
                new float4(texelRow0.w, texelRow1.w, texelRow2.w, 1f));
        }

        public static void ReadBoneRootMatrixFromPoseRow(
            in NativeArray<float4> poseRowTexels, int poseRow, int boneIndex, in float4x4 restBoneInverse, out float4x4 boneRootMatrix)
        {
            ReadPoseRowMatrix(in poseRowTexels, poseRow, boneIndex, out float4x4 rowMatrix);
            boneRootMatrix = math.mul(rowMatrix, math.inverse(restBoneInverse));
        }
    }
}
