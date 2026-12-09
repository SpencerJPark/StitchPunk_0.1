// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>One route: a rig target's sprite frame lands in one numbered frame slot of this part.</summary>
    [Serializable]
    public sealed class RigSlotTrackEntry
    {
        [Tooltip("For people only: what this slot shows, for example Eye. The bake never reads it.")]
        public string slotLabel = string.Empty;

        [Tooltip("Stable id of the rig target whose sprite track drives this slot.")]
        public uint targetStableId;

        [Tooltip("Which of this part's 16 frame slots the target drives.")]
        [Range(0, RigSlotRef.MaximumSlotCount - 1)]
        public int slotIndex;

        [Tooltip("Frame the slot shows while no clip keys it.")]
        [Min(0)]
        public int restFrame;
    }

    /// <summary>
    /// Sits beside <see cref="RigTargetAuthoring"/> on a part that draws several pictures at once.
    /// Each entry sends one rig target's sprite frame into one of this part's frame slots, so that
    /// target needs no part object of its own.
    /// </summary>
    [AddComponentMenu("DOTS Animation Toolkit/Rig Slot Tracks")]
    [DisallowMultipleComponent]
    public sealed class RigSlotTracksAuthoring : MonoBehaviour
    {
        // One target may appear in several entries (two eyes share one track); one slot may not.
        public List<RigSlotTrackEntry> slotTracks = new List<RigSlotTrackEntry>();
    }
}
