// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;

namespace DotsAnimationToolkit
{
    [BurstCompile]
    public static class MergedPoseMath
    {
        // restBoneInverse/restBone carry the rest scale; the body pose is rigid, so only the group matrices may scale.
        [BurstCompile]
        public static void BodyWorldPoseToBoneRow(
            in float3 bodyWorldPosition,
            in quaternion bodyWorldRotation,
            in float3 boxCenter,
            in float4x4 groupWorldToLocal,
            in float4x4 restBoneInverse,
            out float3x4 boneRow)
        {
            // Same fold-out of the box centre ApplyRagdollJob uses to recover the node's own world pose.
            float3 nodeWorldPosition = bodyWorldPosition - math.mul(bodyWorldRotation, boxCenter);
            float4x4 nodeWorld = float4x4.TRS(nodeWorldPosition, bodyWorldRotation, new float3(1f));
            float4x4 boneMatrix = math.mul(groupWorldToLocal, math.mul(nodeWorld, restBoneInverse));
            boneRow = new float3x4(boneMatrix.c0.xyz, boneMatrix.c1.xyz, boneMatrix.c2.xyz, boneMatrix.c3.xyz);
        }

        [BurstCompile]
        public static void BoneRowToBodyWorldPose(
            in float3x4 boneRow,
            in float3 boxCenter,
            in float4x4 groupLocalToWorld,
            in float4x4 restBone,
            out float3 bodyWorldPosition,
            out quaternion bodyWorldRotation)
        {
            float4x4 boneMatrix = new float4x4(
                new float4(boneRow.c0, 0f),
                new float4(boneRow.c1, 0f),
                new float4(boneRow.c2, 0f),
                new float4(boneRow.c3, 1f));
            float4x4 nodeWorld = math.mul(groupLocalToWorld, math.mul(boneMatrix, restBone));
            bodyWorldRotation = new quaternion(new float3x3(nodeWorld.c0.xyz, nodeWorld.c1.xyz, nodeWorld.c2.xyz));
            bodyWorldPosition = nodeWorld.c3.xyz + math.mul(bodyWorldRotation, boxCenter);
        }

        // Position and Euler ZXY with scale last, exactly what ApplyTargetPoseJob writes (LocalTransform times PostTransformMatrix).
        [BurstCompile]
        public static void TargetPoseToLocalMatrix(in TargetPose pose, out float4x4 localMatrix)
        {
            localMatrix = math.mul(
                float4x4.TRS(pose.localPosition, quaternion.Euler(pose.rotation), new float3(1f)),
                float4x4.Scale(pose.scale));
        }

        [BurstCompile]
        public static void SampleMergedBoneRootPose(
            ref ClipRegistryBlob registry,
            in NativeArray<PlaybackLayer> layers,
            ref MergedRigBlob mergedRig,
            int mergedBoneIndex,
            out float4x4 rootSpaceMatrix)
        {
            rootSpaceMatrix = float4x4.identity;
            int boneIndex = mergedBoneIndex;
            // The step cap stops a corrupt parent cycle from spinning forever.
            for (int stepCount = 0; boneIndex >= 0 && stepCount < mergedRig.bones.Length; stepCount++)
            {
                ref MergedBoneBlob bone = ref mergedRig.bones[boneIndex];
                ClipSampler.CompositeLayers(
                    ref registry, in layers, bone.targetIndex, in bone.restPose, false, out TargetPose pose);
                TargetPoseToLocalMatrix(in pose, out float4x4 localMatrix);
                rootSpaceMatrix = math.mul(localMatrix, rootSpaceMatrix);
                boneIndex = bone.parentMergedBone;
            }
        }
    }
}
