// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>What a paste did, so the window can say so rather than appearing to do nothing.</summary>
    public struct ClipKeyPasteResult
    {
        /// <summary>Keys actually written into the destination.</summary>
        public int keyCount;

        /// <summary>Components created because the destination did not have them.</summary>
        public int addedComponentCount;

        /// <summary>Keys with nowhere to go — a component that could not be created.</summary>
        public int droppedKeyCount;

        /// <summary>Whether the paste declared a rig part, and so wrote the rig as well as the clip.</summary>
        public bool touchedRig;
    }

    /// <summary>
    /// Copy/paste buffer for timeline keys. Holds objects and their components, not track indices,
    /// so paste can retarget onto a different object; a destination missing a component gets one
    /// (declaring an unclaimed node a part, same as Add Component); poses convert between the two
    /// transform kinds via <see cref="ClipKeyConversion"/>; and times are stored relative to the
    /// earliest copied key, so paste lands the group at the playhead with its rhythm intact.
    /// </summary>
    public static class ClipKeyClipboard
    {
        // Which object a copied track was bound to, in the terms the asset binds by: a part carries
        // an id, a node carries a name. Held so a paste with nothing selected can put the keys back
        // where they came from.
        private struct CopiedOwner : IEquatable<CopiedOwner>
        {
            public uint targetId;
            public string boneName;

            public bool Equals(CopiedOwner other)
            {
                return targetId == other.targetId
                    && string.Equals(boneName, other.boneName, StringComparison.Ordinal);
            }
        }

        // One component's worth of copied keys, and the settings to recreate it with — the settings
        // travel because a sprite key's number is only interpretable beside its track's mode and
        // base index, and are applied only to a track this paste created, never an existing one.
        private sealed class CopiedTrack
        {
            public int objectIndex;
            public CopiedOwner owner;

            /// <summary>Transform, BoneTransform, Flipbook or Shape — the kinds that hold keys.</summary>
            public ClipComponentKind kind;

            /// <summary>Which flipbook of its object this was. Always 0 for the transform kinds.</summary>
            public int ordinal;

            public TrackBlendOp blendOp;
            public AnimatedChannels channels;
            public SpriteFrameMode spriteMode;
            public SpriteSliceSpace sliceSpace;
            public int baseIndex;
            public ShapeSetAsset shapeSet;

            public readonly List<TransformKey> transformKeys = new List<TransformKey>();
            public readonly List<BoneKey> boneKeys = new List<BoneKey>();
            public readonly List<SpriteKey> spriteKeys = new List<SpriteKey>();
            public readonly List<ShapeKey> shapeKeys = new List<ShapeKey>();
        }

        private static readonly List<CopiedTrack> copiedTracks = new List<CopiedTrack>();
        private static readonly List<EventMarker> eventMarkers = new List<EventMarker>();
        private static readonly List<CopiedOwner> copiedOwners = new List<CopiedOwner>();
        private static readonly List<ClipComponentInstance> instanceScratch =
            new List<ClipComponentInstance>();

        /// <summary>The destinations of the paste in flight, updated as objects become parts.</summary>
        private static readonly List<ClipObjectRef> workingDestinations =
            new List<ClipObjectRef>();

        /// <summary>Whether anything is on the clipboard.</summary>
        public static bool HasContent
        {
            get { return copiedTracks.Count > 0 || eventMarkers.Count > 0; }
        }

        // How many distinct objects the copied keys came from. Paste reads this to decide how to
        // spread the buffer over the selection: one source goes onto every selected object, several are matched in order.
        public static int ObjectCount
        {
            get { return copiedOwners.Count; }
        }

        /// <summary>Keys held, across every object and component.</summary>
        public static int KeyCount
        {
            get
            {
                int total = eventMarkers.Count;
                for (int trackIndex = 0; trackIndex < copiedTracks.Count; trackIndex++)
                {
                    CopiedTrack track = copiedTracks[trackIndex];
                    total += track.transformKeys.Count + track.boneKeys.Count
                        + track.spriteKeys.Count + track.shapeKeys.Count;
                }
                return total;
            }
        }

        public static void Clear()
        {
            copiedTracks.Clear();
            eventMarkers.Clear();
            copiedOwners.Clear();
        }

        /// <summary>Replaces the buffer with the given selection of <paramref name="clip"/>.</summary>
        public static void Copy(ClipAsset clip, IEnumerable<KeyAddress> addresses)
        {
            Clear();
            if (clip == null || addresses == null)
            {
                return;
            }

            float earliestTime = float.MaxValue;
            foreach (KeyAddress address in addresses)
            {
                float keyTime;
                if (CopyOne(clip, address, out keyTime))
                {
                    earliestTime = keyTime < earliestTime ? keyTime : earliestTime;
                }
            }

            if (!HasContent)
            {
                return;
            }
            Rebase(earliestTime);
        }

        // Pastes the buffer onto destinations, anchored at atTime. An empty destination list means
        // "back where it came from" (duplicate-at-playhead with nothing selected). One copied object
        // broadcasts onto every destination; several are matched in order, and a mismatch beyond
        // those two shapes pastes as far as the shorter list goes and reports the rest dropped. The
        // caller owns the undo group, the dirty flags, and re-sorting the appended keys.
        public static ClipKeyPasteResult Paste(
            ClipAsset clip, RigAsset rig, IReadOnlyList<ClipObjectRef> destinations, float atTime)
        {
            ClipKeyPasteResult result = new ClipKeyPasteResult();
            bool pastesBackOntoSource = false;
            if (clip == null || !HasContent)
            {
                return result;
            }

            // Events belong to the clip rather than to any object, so they land whatever is
            // selected — including nothing.
            for (int markerIndex = 0; markerIndex < eventMarkers.Count; markerIndex++)
            {
                EventMarker marker = eventMarkers[markerIndex];
                marker.normalizedTime = atTime + marker.normalizedTime;
                if (clip.events == null)
                {
                    clip.events = new List<EventMarker>();
                }
                clip.events.Add(marker);
                result.keyCount++;
            }

            // Held in a list of its own, and written back to, because pasting a flipbook onto an
            // unclaimed node declares it a part. Re-reading the caller's list for the next track of
            // the same object would ask the rig to declare it a second time — harmless, since
            // adoption is idempotent, but it would report the rig touched on every track and would
            // depend on that idempotence rather than on knowing what just happened.
            workingDestinations.Clear();
            if (destinations != null)
            {
                for (int index = 0; index < destinations.Count; index++)
                {
                    workingDestinations.Add(destinations[index]);
                }
            }
            if (workingDestinations.Count == 0)
            {
                for (int ownerIndex = 0; ownerIndex < copiedOwners.Count; ownerIndex++)
                {
                    workingDestinations.Add(OwnerAsObjectRef(copiedOwners[ownerIndex]));
                }
                pastesBackOntoSource = true;
            }

            for (int trackIndex = 0; trackIndex < copiedTracks.Count; trackIndex++)
            {
                CopiedTrack track = copiedTracks[trackIndex];

                // One copied object broadcasts onto the whole selection; several pair up by
                // position. Pasting back onto the source is always pairwise — the buffer's own
                // objects are the destinations, so there is nothing to spread.
                bool broadcasts = !pastesBackOntoSource && copiedOwners.Count == 1;
                if (broadcasts)
                {
                    for (int index = 0; index < workingDestinations.Count; index++)
                    {
                        PasteTrackOnto(clip, rig, track, index, atTime, ref result);
                    }
                    continue;
                }

                if (track.objectIndex >= workingDestinations.Count)
                {
                    result.droppedKeyCount += KeyCountOf(track);
                    continue;
                }
                PasteTrackOnto(clip, rig, track, track.objectIndex, atTime, ref result);
            }

            workingDestinations.Clear();
            return result;
        }

        // -----------------------------------------------------------------------------------
        // Copy.
        // -----------------------------------------------------------------------------------

        /// <summary>Files one address into its object's component. False when it addresses nothing.</summary>
        private static bool CopyOne(ClipAsset clip, KeyAddress address, out float keyTime)
        {
            keyTime = 0f;
            switch (address.trackKind)
            {
                case TimelineTrackKind.Transform:
                {
                    TransformTrack track = GetAt(clip.transformTracks, address.trackIndex);
                    if (track == null || !HasKeyAt(track.keys, address.keyIndex))
                    {
                        return false;
                    }
                    TransformKey key = track.keys[address.keyIndex];
                    keyTime = key.normalizedTime;

                    CopiedOwner owner = new CopiedOwner
                    {
                        targetId = track.targetId,
                        boneName = string.Empty
                    };
                    CopiedTrack copied = ResolveCopiedTrack(
                        owner, ClipComponentKind.Transform, 0);
                    copied.blendOp = track.blendOp;
                    copied.channels = track.channels;
                    copied.transformKeys.Add(key);
                    return true;
                }
                case TimelineTrackKind.Bone:
                {
                    BoneTrack track = GetAt(clip.boneTracks, address.trackIndex);
                    if (track == null || !HasKeyAt(track.keys, address.keyIndex))
                    {
                        return false;
                    }
                    BoneKey key = track.keys[address.keyIndex];
                    keyTime = key.normalizedTime;

                    CopiedOwner owner = new CopiedOwner
                    {
                        targetId = 0u,
                        boneName = track.boneName ?? string.Empty
                    };
                    CopiedTrack copied = ResolveCopiedTrack(
                        owner, ClipComponentKind.BoneTransform, 0);
                    copied.boneKeys.Add(key);
                    return true;
                }
                case TimelineTrackKind.Sprite:
                {
                    SpriteTrack track = GetAt(clip.spriteTracks, address.trackIndex);
                    if (track == null || !HasKeyAt(track.keys, address.keyIndex))
                    {
                        return false;
                    }
                    SpriteKey key = track.keys[address.keyIndex];
                    keyTime = key.normalizedTime;

                    CopiedOwner owner = new CopiedOwner
                    {
                        targetId = track.targetId,
                        boneName = string.Empty
                    };

                    // The ordinal is the track's position among its own object's flipbooks, not in
                    // the clip's list. That is what survives a paste onto an object whose tracks
                    // were authored in a different order — "its second flipbook" means the same
                    // thing on both sides, and a list index does not.
                    CopiedTrack copied = ResolveCopiedTrack(
                        owner, ClipComponentKind.Flipbook,
                        FlipbookOrdinal(clip, track.targetId, address.trackIndex));
                    copied.spriteMode = track.mode;
                    copied.sliceSpace = track.sliceSpace;
                    copied.baseIndex = track.baseIndex;
                    copied.spriteKeys.Add(key);
                    return true;
                }
                case TimelineTrackKind.Shape:
                {
                    ShapeTrack track = GetAt(clip.shapeTracks, address.trackIndex);
                    if (track == null || !HasKeyAt(track.keys, address.keyIndex))
                    {
                        return false;
                    }
                    ShapeKey key = track.keys[address.keyIndex];
                    keyTime = key.normalizedTime;

                    CopiedOwner owner = new CopiedOwner
                    {
                        targetId = track.targetId,
                        boneName = string.Empty
                    };
                    CopiedTrack copied = ResolveCopiedTrack(owner, ClipComponentKind.Shape, 0);
                    copied.shapeSet = track.shapeSet;
                    copied.shapeKeys.Add(key);
                    return true;
                }
                default:
                {
                    int flatIndex = EventLaneAddressing.ResolveFlatIndex(
                        clip.events, address.trackIndex, address.keyIndex);
                    if (clip.events == null || flatIndex < 0)
                    {
                        return false;
                    }
                    EventMarker marker = clip.events[flatIndex];
                    keyTime = marker.normalizedTime;
                    eventMarkers.Add(marker);
                    return true;
                }
            }
        }

        /// <summary>How many of this object's flipbook tracks come before the one at an index.</summary>
        private static int FlipbookOrdinal(ClipAsset clip, uint targetId, int trackIndex)
        {
            int ordinal = 0;
            for (int index = 0; index < trackIndex && index < clip.spriteTracks.Count; index++)
            {
                SpriteTrack track = clip.spriteTracks[index];
                if (track != null && track.targetId == targetId)
                {
                    ordinal++;
                }
            }
            return ordinal;
        }

        /// <summary>The buffer entry for one object's one component, created on first sight.</summary>
        private static CopiedTrack ResolveCopiedTrack(
            CopiedOwner owner, ClipComponentKind kind, int ordinal)
        {
            for (int trackIndex = 0; trackIndex < copiedTracks.Count; trackIndex++)
            {
                CopiedTrack candidate = copiedTracks[trackIndex];
                if (candidate.owner.Equals(owner) && candidate.kind == kind
                    && candidate.ordinal == ordinal)
                {
                    return candidate;
                }
            }

            int objectIndex = copiedOwners.IndexOf(owner);
            if (objectIndex < 0)
            {
                objectIndex = copiedOwners.Count;
                copiedOwners.Add(owner);
            }

            CopiedTrack created = new CopiedTrack
            {
                objectIndex = objectIndex,
                owner = owner,
                kind = kind,
                ordinal = ordinal
            };
            copiedTracks.Add(created);
            return created;
        }

        /// <summary>Rebases every held time so the buffer stores offsets, not positions.</summary>
        private static void Rebase(float earliestTime)
        {
            for (int trackIndex = 0; trackIndex < copiedTracks.Count; trackIndex++)
            {
                CopiedTrack track = copiedTracks[trackIndex];
                for (int keyIndex = 0; keyIndex < track.transformKeys.Count; keyIndex++)
                {
                    TransformKey key = track.transformKeys[keyIndex];
                    key.normalizedTime -= earliestTime;
                    track.transformKeys[keyIndex] = key;
                }
                for (int keyIndex = 0; keyIndex < track.boneKeys.Count; keyIndex++)
                {
                    BoneKey key = track.boneKeys[keyIndex];
                    key.normalizedTime -= earliestTime;
                    track.boneKeys[keyIndex] = key;
                }
                for (int keyIndex = 0; keyIndex < track.spriteKeys.Count; keyIndex++)
                {
                    SpriteKey key = track.spriteKeys[keyIndex];
                    key.normalizedTime -= earliestTime;
                    track.spriteKeys[keyIndex] = key;
                }
                for (int keyIndex = 0; keyIndex < track.shapeKeys.Count; keyIndex++)
                {
                    ShapeKey key = track.shapeKeys[keyIndex];
                    key.normalizedTime -= earliestTime;
                    track.shapeKeys[keyIndex] = key;
                }
            }
            for (int markerIndex = 0; markerIndex < eventMarkers.Count; markerIndex++)
            {
                EventMarker marker = eventMarkers[markerIndex];
                marker.normalizedTime -= earliestTime;
                eventMarkers[markerIndex] = marker;
            }
        }

        // -----------------------------------------------------------------------------------
        // Paste.
        // -----------------------------------------------------------------------------------

        /// <summary>
        /// Writes one copied component's keys onto one destination object, creating what it needs.
        /// </summary>
        private static void PasteTrackOnto(
            ClipAsset clip, RigAsset rig, CopiedTrack copied, int destinationIndex,
            float atTime, ref ClipKeyPasteResult result)
        {
            ClipObjectRef destination = workingDestinations[destinationIndex];
            if (!destination.IsValid)
            {
                result.droppedKeyCount += KeyCountOf(copied);
                return;
            }

            // The destination decides which transform kind the pose lands on, not the source. A
            // part is posed on a transform track and a node by name, and a paste that honoured the
            // source's choice would write a track the bake does not read for this object.
            ClipComponentKind wantedKind = copied.kind == ClipComponentKind.Flipbook || copied.kind == ClipComponentKind.Shape
                ? copied.kind
                : ClipComponentModel.TransformKindFor(destination);

            int trackIndex = EnsureComponent(
                clip, rig, ref destination, wantedKind, copied, ref result);
            workingDestinations[destinationIndex] = destination;
            if (trackIndex < 0)
            {
                result.droppedKeyCount += KeyCountOf(copied);
                return;
            }

            switch (wantedKind)
            {
                case ClipComponentKind.Transform:
                {
                    List<TransformKey> keys = clip.transformTracks[trackIndex].keys;
                    for (int keyIndex = 0; keyIndex < copied.transformKeys.Count; keyIndex++)
                    {
                        TransformKey key = copied.transformKeys[keyIndex];
                        key.normalizedTime += atTime;
                        keys.Add(key);
                        result.keyCount++;
                    }
                    for (int keyIndex = 0; keyIndex < copied.boneKeys.Count; keyIndex++)
                    {
                        TransformKey key =
                            ClipKeyConversion.ToTransformKey(copied.boneKeys[keyIndex]);
                        key.normalizedTime += atTime;
                        keys.Add(key);
                        result.keyCount++;
                    }
                    return;
                }
                case ClipComponentKind.BoneTransform:
                {
                    List<BoneKey> keys = clip.boneTracks[trackIndex].keys;
                    for (int keyIndex = 0; keyIndex < copied.boneKeys.Count; keyIndex++)
                    {
                        BoneKey key = copied.boneKeys[keyIndex];
                        key.normalizedTime += atTime;
                        keys.Add(key);
                        result.keyCount++;
                    }
                    for (int keyIndex = 0; keyIndex < copied.transformKeys.Count; keyIndex++)
                    {
                        BoneKey key = ClipKeyConversion.ToBoneKey(copied.transformKeys[keyIndex]);
                        key.normalizedTime += atTime;
                        keys.Add(key);
                        result.keyCount++;
                    }
                    return;
                }
                case ClipComponentKind.Shape:
                {
                    List<ShapeKey> keys = clip.shapeTracks[trackIndex].keys;
                    for (int keyIndex = 0; keyIndex < copied.shapeKeys.Count; keyIndex++)
                    {
                        ShapeKey key = copied.shapeKeys[keyIndex];
                        key.normalizedTime += atTime;
                        keys.Add(key);
                        result.keyCount++;
                    }
                    return;
                }
                default:
                {
                    List<SpriteKey> keys = clip.spriteTracks[trackIndex].keys;
                    for (int keyIndex = 0; keyIndex < copied.spriteKeys.Count; keyIndex++)
                    {
                        SpriteKey key = copied.spriteKeys[keyIndex];
                        key.normalizedTime += atTime;
                        keys.Add(key);
                        result.keyCount++;
                    }
                    return;
                }
            }
        }

        // The clip-list index of the destination's component, adding it when it has none. Adding
        // one can declare an unclaimed node a part, which is why destination is taken by ref — every
        // lookup after that has to know the object now has an id.
        /// <returns>The index, or −1 when the component could not be made.</returns>
        private static int EnsureComponent(
            ClipAsset clip, RigAsset rig, ref ClipObjectRef destination, ClipComponentKind kind,
            CopiedTrack copied, ref ClipKeyPasteResult result)
        {
            int wantedOrdinal = kind == ClipComponentKind.Flipbook ? copied.ordinal : 0;

            for (int attempt = 0; attempt <= wantedOrdinal + 1; attempt++)
            {
                ClipComponentModel.CollectInstancesOfKind(
                    clip, rig, destination, kind, instanceScratch);
                if (wantedOrdinal < instanceScratch.Count
                    && instanceScratch[wantedOrdinal].HasTrack)
                {
                    return instanceScratch[wantedOrdinal].index;
                }

                string unavailableReason;
                if (!ClipComponentModel.CanAdd(clip, rig, destination, kind, out unavailableReason))
                {
                    return -1;
                }

                bool promotes = ClipComponentModel.RequiresRigTarget(kind)
                    && !destination.HasRigTarget;
                ClipComponentInstance added = ClipComponentModel.Add(
                    clip, rig, destination, kind, DescribeAddedName(destination, kind));
                if (!added.HasTrack)
                {
                    return -1;
                }
                result.addedComponentCount++;
                ApplySourceSettings(clip, kind, added.index, copied);

                if (promotes)
                {
                    result.touchedRig = true;
                    rig.EnsureStableIds();
                    RigTargetDefinition promoted =
                        ClipComponentModel.FindTargetForNode(rig, destination);
                    if (promoted != null)
                    {
                        destination = destination.WithRigTarget(promoted.Id.Value);
                    }
                }
            }
            return -1;
        }

        // Gives a freshly created track the settings its source had. Only ever called on a track
        // this paste just made — applying them to an existing track would retune animation somebody else authored.
        private static void ApplySourceSettings(
            ClipAsset clip, ClipComponentKind kind, int trackIndex, CopiedTrack copied)
        {
            if (kind == ClipComponentKind.Flipbook)
            {
                SpriteTrack track = GetAt(clip.spriteTracks, trackIndex);
                if (track == null || copied.kind != ClipComponentKind.Flipbook)
                {
                    return;
                }
                track.mode = copied.spriteMode;
                track.sliceSpace = copied.sliceSpace;
                track.baseIndex = copied.baseIndex;
                return;
            }

            if (kind == ClipComponentKind.Shape)
            {
                ShapeTrack shapeTrack = GetAt(clip.shapeTracks, trackIndex);
                if (shapeTrack != null)
                {
                    shapeTrack.shapeSet = copied.shapeSet;
                }
                return;
            }

            if (kind != ClipComponentKind.Transform)
            {
                return;
            }
            TransformTrack transformTrack = GetAt(clip.transformTracks, trackIndex);

            // Only from a transform source. A bone track has no blend op or channel mask to give,
            // and stamping the struct defaults over a new track would mask out every channel.
            if (transformTrack == null || copied.kind != ClipComponentKind.Transform)
            {
                return;
            }
            transformTrack.blendOp = copied.blendOp;
            transformTrack.channels = copied.channels;
        }

        /// <summary>The label a component created by a paste carries, when its kind has one.</summary>
        private static string DescribeAddedName(
            ClipObjectRef destination, ClipComponentKind kind)
        {
            if (ClipComponentModel.Scope(kind) != ClipComponentScope.Rig)
            {
                return string.Empty;
            }
            return string.IsNullOrEmpty(destination.boneName)
                ? "Pasted " + ClipComponentModel.DisplayName(kind)
                : destination.boneName;
        }

        // The object a copied track came from, as something paste can bind to. Deliberately thin
        // (an id or a name, no hierarchy path): enough to find an existing component for a paste
        // back onto the source, not enough to declare a new part.
        private static ClipObjectRef OwnerAsObjectRef(CopiedOwner owner)
        {
            if (owner.targetId != 0u)
            {
                return ClipObjectRef.RigTarget(owner.targetId, 0u);
            }
            return ClipObjectRef.Bone(owner.boneName, 0u, 0u, string.Empty);
        }

        private static int KeyCountOf(CopiedTrack track)
        {
            return track.transformKeys.Count + track.boneKeys.Count + track.spriteKeys.Count + track.shapeKeys.Count;
        }

        private static TItem GetAt<TItem>(List<TItem> list, int index) where TItem : class
        {
            if (list == null || index < 0 || index >= list.Count)
            {
                return null;
            }
            return list[index];
        }

        private static bool HasKeyAt<TItem>(List<TItem> list, int index)
        {
            return list != null && index >= 0 && index < list.Count;
        }
    }
}
