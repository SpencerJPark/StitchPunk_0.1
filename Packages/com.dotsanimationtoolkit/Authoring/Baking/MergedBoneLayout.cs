// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Authoring
{
    public sealed class MergedBoneLayoutEntry
    {
        public uint targetStableId;
        public int targetIndexInRig;
        public int groupIndex;
        public int boneIndexInGroup;
        /// <summary>Index into MergedBoneLayout.bones, -1 = the visual root.</summary>
        public int parentBone;
        /// <summary>Nearest self-or-ancestor bone a ragdoll body drives, -1 = none.</summary>
        public int bodySourceBone;
        /// <summary>The bone's node at rest in the source prefab root's space.</summary>
        public Matrix4x4 restRootMatrix;
        /// <summary>Rest matrix relative to parentBone's node, or to the root when parentBone is -1; unmerged static ancestors are folded in.</summary>
        public Matrix4x4 restLocalToParentBone;
        public string nodePath;
    }

    public sealed class MergedGroupLayoutEntry
    {
        public RigMergeGroup group;
        public VatPartTextures part;
        public int groupIndex;
        public int firstBone;
        public int boneCount;
        public uint anchorTargetStableId;
        public bool isPlain;
    }

    public sealed class MergedBoneLayout
    {
        public List<MergedGroupLayoutEntry> groups = new List<MergedGroupLayoutEntry>();
        public List<MergedBoneLayoutEntry> bones = new List<MergedBoneLayoutEntry>();

        public bool TryGetBone(uint targetStableId, out int boneIndex)
        {
            for (int index = 0; index < bones.Count; index++)
            {
                if (bones[index].targetStableId == targetStableId)
                {
                    boneIndex = index;
                    return true;
                }
            }
            boneIndex = -1;
            return false;
        }

        public bool IsMergedNodePath(string nodePath)
        {
            MergedGroupLayoutEntry ignored;
            return TryGetGroupOfNodePath(nodePath, out ignored);
        }

        public bool TryGetGroupOfNodePath(string nodePath, out MergedGroupLayoutEntry group)
        {
            for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++)
            {
                List<string> pieceNodePaths = groups[groupIndex].part.pieceNodePaths;
                if (pieceNodePaths != null && pieceNodePaths.Contains(nodePath))
                {
                    group = groups[groupIndex];
                    return true;
                }
            }
            group = null;
            return false;
        }
    }

    public static class MergedBoneLayoutBuilder
    {
        // Null on any stale or unsupported input so the caller falls back to layered form, never half-merged.
        public static MergedBoneLayout Build(RigAsset rig, VatTextureSetAsset vatTextures)
        {
            // RigAsset.sourcePrefab only exists in the Editor, and so does baking; a player build must still compile this.
#if UNITY_EDITOR
            GameObject sourcePrefab = rig == null ? null : rig.sourcePrefab;
#else
            GameObject sourcePrefab = null;
#endif
            if (rig == null || vatTextures == null || rig.forceLayeredForm || sourcePrefab == null
                || rig.mergeGroups == null || rig.mergeGroups.Count == 0)
            {
                return null;
            }

            Transform root = sourcePrefab.transform;
            MergedBoneLayout layout = new MergedBoneLayout();
            List<Transform> boneNodes = new List<Transform>();
            Dictionary<Transform, int> boneIndexByNode = new Dictionary<Transform, int>();
            int vatGroupCount = 0;

            for (int mergeIndex = 0; mergeIndex < rig.mergeGroups.Count; mergeIndex++)
            {
                RigMergeGroup group = rig.mergeGroups[mergeIndex];
                VatPartTextures part;
                if (group == null || !vatTextures.TryGetGroupPart(group.StableId, out part))
                {
                    continue;
                }
                // A failed bake leaves no bone texture; a group entity without one would render garbage.
                if (!part.isPlainGroup && part.boneTexture == null)
                {
                    continue;
                }

                MergedGroupLayoutEntry groupEntry = new MergedGroupLayoutEntry();
                groupEntry.group = group;
                groupEntry.part = part;
                groupEntry.isPlain = part.isPlainGroup;
                layout.groups.Add(groupEntry);

                if (groupEntry.isPlain)
                {
                    groupEntry.groupIndex = -1;
                    groupEntry.firstBone = -1;
                    groupEntry.boneCount = 0;
                    groupEntry.anchorTargetStableId = group.memberTargetIds != null && group.memberTargetIds.Count > 0
                        ? group.memberTargetIds[0]
                        : 0u;
                    continue;
                }

                groupEntry.groupIndex = vatGroupCount;
                vatGroupCount++;
                groupEntry.firstBone = layout.bones.Count;
                groupEntry.boneCount = part.boneTargetIds.Count;
                groupEntry.anchorTargetStableId = groupEntry.boneCount > 0 ? part.boneTargetIds[0] : 0u;

                for (int boneInGroup = 0; boneInGroup < part.boneTargetIds.Count; boneInGroup++)
                {
                    uint targetStableId = part.boneTargetIds[boneInGroup];
                    int targetIndex = FindTargetIndex(rig, targetStableId);
                    Transform node = null;
                    if (targetIndex >= 0)
                    {
                        string sourceNodePath = rig.targets[targetIndex].sourceNodePath;
                        node = string.IsNullOrEmpty(sourceNodePath) ? root : root.Find(sourceNodePath);
                    }
                    if (node == null)
                    {
                        Debug.LogWarning("MergedBoneLayoutBuilder: merged bone target " + targetStableId
                            + " is missing from rig '" + rig.name + "' or its node is gone; the bake is stale, using layered form.");
                        return null;
                    }

                    MergedBoneLayoutEntry entry = new MergedBoneLayoutEntry();
                    entry.targetStableId = targetStableId;
                    entry.targetIndexInRig = targetIndex;
                    entry.groupIndex = groupEntry.groupIndex;
                    entry.boneIndexInGroup = boneInGroup;
                    entry.parentBone = -1;
                    entry.bodySourceBone = -1;
                    entry.nodePath = rig.targets[targetIndex].sourceNodePath ?? string.Empty;
                    entry.restRootMatrix = root.worldToLocalMatrix * node.localToWorldMatrix;
                    layout.bones.Add(entry);
                    boneNodes.Add(node);
                    if (!boneIndexByNode.ContainsKey(node))
                    {
                        boneIndexByNode.Add(node, layout.bones.Count - 1);
                    }
                }
            }

            if (layout.groups.Count == 0)
            {
                return null;
            }
            if (layout.bones.Count > PoseRowStore.BonesPerRow)
            {
                Debug.LogWarning("MergedBoneLayoutBuilder: rig '" + rig.name + "' has " + layout.bones.Count
                    + " merged bones, over the " + PoseRowStore.BonesPerRow + " a pose row holds; using layered form.");
                return null;
            }

            for (int boneIndex = 0; boneIndex < layout.bones.Count; boneIndex++)
            {
                MergedBoneLayoutEntry entry = layout.bones[boneIndex];
                Transform ancestor = boneNodes[boneIndex].parent;
                int parentBone = -1;
                while (ancestor != null)
                {
                    int found;
                    if (boneIndexByNode.TryGetValue(ancestor, out found))
                    {
                        parentBone = found;
                        break;
                    }
                    ancestor = ancestor.parent;
                }
                entry.parentBone = parentBone;
                entry.restLocalToParentBone = parentBone < 0
                    ? entry.restRootMatrix
                    : layout.bones[parentBone].restRootMatrix.inverse * entry.restRootMatrix;
            }

            HashSet<uint> bodyTargetIds = new HashSet<uint>();
            if (rig.ragdollBodies != null)
            {
                for (int bodyIndex = 0; bodyIndex < rig.ragdollBodies.Count; bodyIndex++)
                {
                    RagdollBodyDefinition body = rig.ragdollBodies[bodyIndex];
                    if (body != null)
                    {
                        bodyTargetIds.Add(body.address.targetId);
                    }
                }
            }
            // A parent can sit in a later group, so resolve each bone by walking up rather than in one sweep.
            for (int boneIndex = 0; boneIndex < layout.bones.Count; boneIndex++)
            {
                int walk = boneIndex;
                int guard = 0;
                while (walk >= 0 && !bodyTargetIds.Contains(layout.bones[walk].targetStableId) && guard <= layout.bones.Count)
                {
                    walk = layout.bones[walk].parentBone;
                    guard++;
                }
                layout.bones[boneIndex].bodySourceBone = walk;
            }
            return layout;
        }

        private static int FindTargetIndex(RigAsset rig, uint targetStableId)
        {
            if (rig.targets == null)
            {
                return -1;
            }
            for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
            {
                if (rig.targets[targetIndex] != null && rig.targets[targetIndex].stableId == targetStableId)
                {
                    return targetIndex;
                }
            }
            return -1;
        }
    }
}
