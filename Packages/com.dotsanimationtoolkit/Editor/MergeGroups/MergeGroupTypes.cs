using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>One piece of a merge group, resolved against the rig: where its mesh lives and whose bone it rides.</summary>
    public sealed class ResolvedMergePiece
    {
        public string nodePath = string.Empty; // from the rig's sourcePrefab root

        public int boneTargetIndex; // index into rig.targets of the target whose bone this piece rides; itself when the piece is a target

        public int colourRegionIndex; // index into group.colourRegions; 0 when the group has none
    }

    /// <summary>A merge group that passed validation (A115, MV-D8 and MV-D17).</summary>
    public sealed class ResolvedMergeGroup
    {
        public RigMergeGroup group;

        public List<int> memberTargetIndices = new List<int>(); // bones, as indices into rig.targets, parent before child

        public List<ResolvedMergePiece> pieces = new List<ResolvedMergePiece>(); // draw order, back to front; targets and non-targets

        public bool isPlain; // MV-D17: no clip moves one member against another, so no bone texture is needed
    }

    public sealed class MergeGroupReport
    {
        public List<ResolvedMergeGroup> groups = new List<ResolvedMergeGroup>();

        public List<string> refusals = new List<string>(); // one sentence each, naming the group and the piece
    }

    /// <summary>One ragdoll body's root-relative pose per recorded frame (A115, MV-D12).</summary>
    public sealed class RecordedBodyTrack
    {
        public uint targetId;

        public List<Vector3> positions = new List<Vector3>();

        public List<Quaternion> rotations = new List<Quaternion>();
    }
}
