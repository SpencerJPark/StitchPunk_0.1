// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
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
        public int bodySourceBone; // nearest self-or-ancestor merged bone that a ragdoll body drives; -1 = none, the bone holds the pose captured at switch-on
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
        public Entity visualRoot; // the entity every merged group and every bone matrix is relative to
    }

    /// <summary>On each merged group entity: which actor it belongs to and where its bones start in the actor's pose row.</summary>
    public struct MergedGroup : IComponentData
    {
        public Entity actor;
        public int groupIndex;
        public int firstBoneColumn;
        public int boneCount;
    }

    /// <summary>Per-instance <c>_VatBoneColumn</c> on a merged group entity: the group's first bone column in its actor's pose row.</summary>
    [MaterialProperty("_VatBoneColumn")]
    public struct VatBoneColumnProperty : IComponentData
    {
        public float Value;
    }

    /// <summary>On the actor: its merged group entities, so ragdoll capture and release can set their pose row.</summary>
    [InternalBufferCapacity(0)]
    // Baking-world only: the stripped piece the group stands for, so a game baker can copy its own per-piece data onto the group.
    [BakingType]
    public struct MergedGroupAnchorPiece : IComponentData
    {
        public Entity piece;
    }

    // Baking-world only, one per colour region in region order: a stripped piece of that region,
    // so a game baker can read which of its own colours the region takes.
    [BakingType]
    [InternalBufferCapacity(0)]
    public struct MergedGroupColourRegionAnchor : IBufferElementData
    {
        public Entity piece;
    }

    // One per colour region (one per texture in the group's sheet). x, y, z are the colours of the texture's
    // three layers, each packed by PackedTintMath.Pack; w is 1 to tint the layers and 0 to draw the texture's own colours.
    [MaterialProperty("_RegionTintsA")]
    public struct RegionTintsAProperty : IComponentData
    {
        public float4 Value;
    }

    [MaterialProperty("_RegionTintsB")]
    public struct RegionTintsBProperty : IComponentData
    {
        public float4 Value;
    }

    [MaterialProperty("_RegionTintsC")]
    public struct RegionTintsCProperty : IComponentData
    {
        public float4 Value;
    }

    [MaterialProperty("_RegionTintsD")]
    public struct RegionTintsDProperty : IComponentData
    {
        public float4 Value;
    }

    // Three layer colours fit one float each (8 bits a channel), so a region's tints cost one float4 an instance.
    // Must match UnpackTint in Shaders/Nodes/ToolkitRegionLayers.hlsl.
    public static class PackedTintMath
    {
        public const float White = 16777215f;
        private const float DisplayGamma = 2.2f;

        public static float Pack(float3 linearColour)
        {
            float3 displayColour = math.pow(math.saturate(linearColour), 1f / DisplayGamma);
            float3 channelBytes = math.round(displayColour * 255f);
            return channelBytes.x * 65536f + channelBytes.y * 256f + channelBytes.z;
        }

        public static float3 Unpack(float packedColour)
        {
            float redByte = math.floor(packedColour / 65536f);
            float greenByte = math.floor((packedColour - redByte * 65536f) / 256f);
            float blueByte = packedColour - redByte * 65536f - greenByte * 256f;
            return math.pow(new float3(redByte, greenByte, blueByte) / 255f, DisplayGamma);
        }

        public static float4 UntintedRegion(bool tintLayers)
        {
            return new float4(White, White, White, tintLayers ? 1f : 0f);
        }
    }

    [InternalBufferCapacity(2)]
    public struct MergedGroupRef : IBufferElementData
    {
        public Entity group;
    }

    /// <summary>On an unmerged entity whose prefab parent was merged away: it follows that merged bone (MV-D14).</summary>
    public struct SocketFollow : IComponentData
    {
        public Entity actor;
        public int mergedBoneIndex; // index into MergedRigBlob.bones
        public float4x4 restLocalMatrix; // the entity's own local matrix under the bone at rest; a rig part multiplies its sampled pose instead
        public int followedBoneSlot; // index into the actor's FollowedBonePose buffer, -1 = sample directly (old path)
    }

    // One element per distinct bone that any follower of this actor rides. Filled once per sample tick by SampleFollowedBonesJob.
    [InternalBufferCapacity(1)]
    public struct FollowedBonePose : IBufferElementData
    {
        public int mergedBoneIndex;
        public float4x4 boneRootMatrix;
    }

    // On an actor with followers: whether SampleFollowedBonesJob has filled FollowedBonePose yet, and whether it sampled this frame.
    public struct FollowedBoneSampleState : IComponentData
    {
        public byte hasSampledOnce;
        public byte sampledThisFrame;
    }

    /// <summary>Singleton owned by PoseRowTextureSystem: the CPU copy of the pose-row texture and its row allocator.</summary>
    public struct PoseRowStore : IComponentData
    {
        public const int BonesPerRow = 64;
        public const int TexelsPerBone = 3;

        public NativeArray<float4> texels; // rowCount rows of BonesPerRow * TexelsPerBone texels; texel k of bone b on row r is matrix row k with translation in w
        public int rowCount;
        public PoseRowAllocator allocator;
        public NativeArray<Entity> owners; // rowCount entries: the actor holding each row, Entity.Null when free; lets a sweep free the row of a destroyed actor
        public NativeReference<int> dirty; // set to 1 by whoever wrote a row this frame (main thread only); the texture system uploads and clears it

        // ShapePartPoseSystem writes rows from a job. The texture system completes it, then reads whether any texel changed.
        public NativeReference<JobHandle> pendingShapeWrites;
        public NativeReference<int> shapeRowsChanged;

        public static int TexelIndex(int row, int boneColumn, int matrixRow)
        {
            return row * BonesPerRow * TexelsPerBone + boneColumn * TexelsPerBone + matrixRow;
        }
    }
}
