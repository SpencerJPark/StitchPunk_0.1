// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>
    /// Bakes a part's slot routes: one <see cref="RigSlotBakeLink"/> per valid entry, and the
    /// <c>SlotFrames*Property</c> components for the slot groups in use, seeded with each slot's rest frame.
    /// </summary>
    public sealed class RigSlotTracksBaker : Baker<RigSlotTracksAuthoring>
    {
        private const string MessagePrefix = "[DOTS Animation Toolkit] ";

        /// <inheritdoc />
        public override void Bake(RigSlotTracksAuthoring authoring)
        {
            ActorAuthoring actorAuthoring = GetComponentInParent<ActorAuthoring>();
            if (actorAuthoring == null)
            {
                Debug.LogError(
                    MessagePrefix + "Rig slot tracks on '" + authoring.name +
                    "' have no Actor component on any parent, so they belong to no actor and are skipped.",
                    authoring);
                return;
            }
            if (authoring.slotTracks == null || authoring.slotTracks.Count == 0)
            {
                return;
            }

            // Same flags as RigTargetBaker: both bakers describe the same entity.
            Entity partEntity = GetEntity(TransformUsageFlags.Dynamic | TransformUsageFlags.NonUniformScale);
            Entity actorEntity = GetEntity(actorAuthoring, TransformUsageFlags.Dynamic);
            DynamicBuffer<RigSlotBakeLink> bakeLinks = AddBuffer<RigSlotBakeLink>(partEntity);

            bool4 groupInUse = false;
            float4x4 restFramesByGroup = float4x4.zero;
            string[] slotClaimedByLabel = new string[RigSlotRef.MaximumSlotCount];

            for (int entryIndex = 0; entryIndex < authoring.slotTracks.Count; entryIndex++)
            {
                RigSlotTrackEntry entry = authoring.slotTracks[entryIndex];
                if (entry == null)
                {
                    continue;
                }
                string entryName = string.IsNullOrEmpty(entry.slotLabel) ? "entry " + entryIndex.ToString() : entry.slotLabel;
                if (entry.slotIndex < 0 || entry.slotIndex >= RigSlotRef.MaximumSlotCount)
                {
                    Debug.LogError(
                        MessagePrefix + "Slot track '" + entryName + "' on '" + authoring.name + "' names slot " +
                        entry.slotIndex.ToString() + "; a part has slots 0 to " +
                        (RigSlotRef.MaximumSlotCount - 1).ToString() + ". The entry is skipped.",
                        authoring);
                    continue;
                }
                if (slotClaimedByLabel[entry.slotIndex] != null)
                {
                    Debug.LogError(
                        MessagePrefix + "Slot track '" + entryName + "' on '" + authoring.name + "' claims slot " +
                        entry.slotIndex.ToString() + ", which '" + slotClaimedByLabel[entry.slotIndex] +
                        "' already drives. A slot takes one target. The second entry is skipped.",
                        authoring);
                    continue;
                }
                slotClaimedByLabel[entry.slotIndex] = entryName;

                int groupIndex = entry.slotIndex >> 2;
                int laneIndex = entry.slotIndex & 3;
                groupInUse[groupIndex] = true;
                float4 groupRestFrames = restFramesByGroup[groupIndex];
                groupRestFrames[laneIndex] = entry.restFrame;
                restFramesByGroup[groupIndex] = groupRestFrames;

                bakeLinks.Add(new RigSlotBakeLink
                {
                    actorRoot = actorEntity,
                    targetId = entry.targetStableId,
                    restFrame = entry.restFrame,
                    slotIndex = (byte)entry.slotIndex,
                    authoringPath = AuthoringPathHash.PathOf(this, authoring.transform)
                });
            }

            if (groupInUse[0]) AddComponent(partEntity, new SlotFramesAProperty { Value = restFramesByGroup[0] });
            if (groupInUse[1]) AddComponent(partEntity, new SlotFramesBProperty { Value = restFramesByGroup[1] });
            if (groupInUse[2]) AddComponent(partEntity, new SlotFramesCProperty { Value = restFramesByGroup[2] });
            if (groupInUse[3]) AddComponent(partEntity, new SlotFramesDProperty { Value = restFramesByGroup[3] });
        }
    }
}
