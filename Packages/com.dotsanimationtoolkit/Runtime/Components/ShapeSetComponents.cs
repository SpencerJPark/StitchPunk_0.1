// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace DotsAnimationToolkit
{
    /// <summary>Per-instance <c>_ShapeIndex</c>: the shape this instance draws from its shape set. Plain data, any system may write it; look names up with <see cref="ShapeSetLookupApi"/>.</summary>
    [MaterialProperty("_ShapeIndex")]
    public struct ShapeIndexProperty : IComponentData
    {
        public float Value;
    }

    /// <summary>Per-instance <c>_ShapeIndexB</c>: the shape a blend moves toward.</summary>
    [MaterialProperty("_ShapeIndexB")]
    public struct ShapeBlendTargetProperty : IComponentData
    {
        public float Value;
    }

    /// <summary>Per-instance <c>_ShapeBlend</c>: 0 draws the shape, 1 draws the blend target, and the texture switches at 0.5. 0 skips the second read.</summary>
    [MaterialProperty("_ShapeBlend")]
    public struct ShapeBlendProperty : IComponentData
    {
        public float Value; // [0, 1]
    }

    /// <summary>The names of the shapes and parts in this instance's shape set, so no system hard-codes an index.</summary>
    public struct ShapeSetLookup : IComponentData
    {
        public BlobAssetReference<ShapeSetLookupBlob> Value;
    }

    /// <summary>On a shape set instance: one transform that moves one fused part. The transform must be a descendant of the instance.</summary>
    [InternalBufferCapacity(0)]
    public struct ShapePartBone : IBufferElementData
    {
        public Entity bone;
        public int partId;
        public float4x4 restBoneInverse; // inverse of the bone's rest matrix in the instance's space
    }

    /// <summary>The pose row a shape set instance with part bones holds in the shared pose texture.</summary>
    public struct ShapePoseRow : IComponentData
    {
        public int row; // MergedPose.NoPoseRow = none held

        // A freed row still holds its last owner's matrices, so a newly taken one starts from identity.
        public byte needsIdentityFill;
    }
}
