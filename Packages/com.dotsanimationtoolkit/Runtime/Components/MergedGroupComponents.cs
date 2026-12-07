// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace DotsAnimationToolkit
{
    /// <summary>Per-instance <c>_VatPoseRow</c> shader property on each merged group entity; <see cref="MergedPose.NoPoseRow"/> plays the baked animation.</summary>
    [MaterialProperty("_VatPoseRow")]
    public struct VatPoseRowProperty : IComponentData
    {
        public float Value;
    }

    public static class MergedPose
    {
        public const int NoPoseRow = -1;
    }

    /// <summary>The pose row an actor holds in the shared pose texture; <see cref="MergedPose.NoPoseRow"/> = none held.</summary>
    public struct ActorPoseRow : IComponentData
    {
        public int row;
    }

    /// <summary>Where a ragdoll body's matrix goes; the zero value means "drives its node", so default-built bodies stay unmerged.</summary>
    public struct MergedBone
    {
        public int groupIndexPlusOne; // 0 = not merged
        public int boneIndex;

        public int GroupIndex
        {
            get { return groupIndexPlusOne - 1; }
        }

        public bool IsMerged
        {
            get { return groupIndexPlusOne > 0; }
        }

        public static MergedBone ForGroup(int groupIndex, int boneIndex)
        {
            return new MergedBone { groupIndexPlusOne = groupIndex + 1, boneIndex = boneIndex };
        }
    }

    /// <summary>Singleton: height of the shared pose-row texture. Default 1024.</summary>
    public struct PoseRowTextureConfig : IComponentData
    {
        public int rowCount;
    }

    /// <summary>Baked per actor: what ragdoll capture and socket-follow need for a piece that has no entity. Parent-before-child.</summary>
    public struct MergedBoneBlob
    {
        public int targetIndex;
        public int parentMergedBone; // -1 = actor visual root
        public TargetRestPose restPose;
        public int groupIndex;
        public int boneIndex;
    }

    public struct MergedRigBlob
    {
        public BlobArray<MergedBoneBlob> bones;
        public BlobArray<float4x4> restBoneInverse;
    }

    /// <summary>On the actor: its baked merged-bone data.</summary>
    public struct MergedRig : IComponentData
    {
        public BlobAssetReference<MergedRigBlob> Value;
    }

    /// <summary>On each merged group entity: which actor it belongs to and where its bones start in the actor's pose row.</summary>
    public struct MergedGroup : IComponentData
    {
        public Entity actor;
        public int groupIndex;
        public int firstBoneColumn;
        public int boneCount;
    }
}
