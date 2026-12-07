// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Entities;
using Unity.Mathematics;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>Baking only, on the actor: an entity whose prefab node was merged into a group mesh and must not reach the runtime.</summary>
    [BakingType]
    internal struct MergedPieceStrip : IBufferElementData
    {
        public Entity piece;
    }

    /// <summary>Baking only, on the actor: an entity that stays but whose prefab parent was merged away (MV-D14).</summary>
    [BakingType]
    internal struct MergedFollowerLink : IBufferElementData
    {
        public Entity follower;
        public Entity mergedRoot; // the follower's new parent
        public int mergedBoneIndex;
        public float4x4 restLocalMatrix;
    }
}
