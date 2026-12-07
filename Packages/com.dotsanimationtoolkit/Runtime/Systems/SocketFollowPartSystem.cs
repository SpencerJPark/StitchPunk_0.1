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

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SocketFollow>();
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

            bool hasPoseRowStore = SystemAPI.TryGetSingleton(out PoseRowStore poseRowStore);
            SocketFollowPartJob followJob = new SocketFollowPartJob
            {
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
