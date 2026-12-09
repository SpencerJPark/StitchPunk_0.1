// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>
    /// The bake-time half of a slot route, on the owner part: what <c>RigSlotTracksBaker</c> knows,
    /// carried as entity data so <c>RigBindingBakingSystem</c> can resolve the target id on the actor.
    /// </summary>
    // BakingType, not TemporaryBakingType, for the same reason as RigPartBakeLink: the binding pass
    // rebuilds every actor's whole RigSlotRef buffer and must still see parts not re-baked this time.
    [BakingType]
    [InternalBufferCapacity(0)]
    internal struct RigSlotBakeLink : IBufferElementData
    {
        public Entity actorRoot;

        /// <summary>Still to be resolved into a dense target index.</summary>
        public uint targetId;

        public int restFrame;

        public byte slotIndex;

        /// <summary>Diagnostic text only — never an identity, nothing may key off it.</summary>
        public FixedString128Bytes authoringPath;
    }
}
