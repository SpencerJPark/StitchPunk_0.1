using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // A115 MV-D8 / MV-D16 / MV-D17: decides which merge groups can bake and which pieces are left out.
    public static class MergeGroupValidation
    {
        private sealed class CandidatePiece
        {
            public string nodePath;
            public Transform node;
            public int targetIndex = -1; // -1 for a non-target piece
            public int boneTargetIndex = -1;
            public int hierarchyOrder;
        }

        public static MergeGroupReport Validate(RigAsset rig, ClipSetAsset clipSet)
        {
            MergeGroupReport report = new MergeGroupReport();
            if (rig == null || rig.mergeGroups == null || rig.mergeGroups.Count == 0)
            {
                return report;
            }
            Transform prefabRoot = rig.sourcePrefab != null ? rig.sourcePrefab.transform : null;
            Dictionary<Transform, int> hierarchyOrderByNode = new Dictionary<Transform, int>();
            if (prefabRoot != null)
            {
                RecordHierarchyOrder(prefabRoot, hierarchyOrderByNode);
            }

            for (int groupIndex = 0; groupIndex < rig.mergeGroups.Count; groupIndex++)
            {
                RigMergeGroup group = rig.mergeGroups[groupIndex];
                if (group == null)
                {
                    continue;
                }
                if (prefabRoot == null)
                {
                    report.refusals.Add(GroupLabel(group) + ": the rig has no source prefab, so the group was left out.");
                    continue;
                }
                ResolveGroup(rig, clipSet, group, prefabRoot, hierarchyOrderByNode, report);
            }
            return report;
        }

        private static void ResolveGroup(RigAsset rig, ClipSetAsset clipSet, RigMergeGroup group, Transform prefabRoot,
            Dictionary<Transform, int> hierarchyOrderByNode, MergeGroupReport report)
        {
            string groupLabel = GroupLabel(group);
            List<CandidatePiece> targetPieces = new List<CandidatePiece>();
            for (int memberIndex = 0; memberIndex < group.memberTargetIds.Count; memberIndex++)
            {
                uint targetId = group.memberTargetIds[memberIndex];
                int targetIndex = FindTargetIndex(rig, targetId);
                if (targetIndex < 0)
                {
                    report.refusals.Add(groupLabel + ": target id " + targetId + " is not in the rig, so that piece was left out.");
                    continue;
                }
                RigTargetDefinition target = rig.targets[targetIndex];
                string pieceLabel = "'" + target.displayName + "'";
                Transform node = PrefabAuthoringBridge.ResolveByPath(prefabRoot, target.sourceNodePath);
                if (node == null || string.IsNullOrEmpty(target.sourceNodePath))
                {
                    report.refusals.Add(groupLabel + ": " + pieceLabel + " was not found in the source prefab, so it was left out.");
                    continue;
                }
                string rendererProblem = DescribeRendererProblem(node, group.material);
                if (rendererProblem != null)
                {
                    report.refusals.Add(groupLabel + ": " + pieceLabel + " " + rendererProblem + ", so it was left out.");
                    continue;
                }
                targetPieces.Add(new CandidatePiece
                {
                    nodePath = target.sourceNodePath,
                    node = node,
                    targetIndex = targetIndex,
                    boneTargetIndex = targetIndex,
                    hierarchyOrder = OrderOf(hierarchyOrderByNode, node)
                });
            }

            RefuseForeignFlipbooks(rig, clipSet, group, targetPieces, report);

            List<CandidatePiece> allPieces = new List<CandidatePiece>(targetPieces);
            for (int pathIndex = 0; pathIndex < group.memberNodePaths.Count; pathIndex++)
            {
                string nodePath = group.memberNodePaths[pathIndex];
                Transform node = PrefabAuthoringBridge.ResolveByPath(prefabRoot, nodePath);
                if (node == null || string.IsNullOrEmpty(nodePath))
                {
                    report.refusals.Add(groupLabel + ": '" + nodePath + "' was not found in the source prefab, so it was left out.");
                    continue;
                }
                string rendererProblem = DescribeRendererProblem(node, group.material);
                if (rendererProblem != null)
                {
                    report.refusals.Add(groupLabel + ": '" + node.name + "' " + rendererProblem + ", so it was left out.");
                    continue;
                }
                CandidatePiece parentPiece = FindNearestMemberAncestor(node, targetPieces);
                if (parentPiece == null)
                {
                    report.refusals.Add(groupLabel + ": '" + node.name + "' has no merged parent in this group.");
                    continue;
                }
                allPieces.Add(new CandidatePiece
                {
                    nodePath = nodePath,
                    node = node,
                    boneTargetIndex = parentPiece.targetIndex,
                    hierarchyOrder = OrderOf(hierarchyOrderByNode, node)
                });
            }

            if (allPieces.Count < 2)
            {
                report.refusals.Add(groupLabel + ": fewer than two pieces can merge, so the whole group was left out.");
                return;
            }

            ResolvedMergeGroup resolved = new ResolvedMergeGroup();
            resolved.group = group;
            List<CandidatePiece> bonesParentFirst = new List<CandidatePiece>(targetPieces);
            bonesParentFirst.Sort((CandidatePiece left, CandidatePiece right) =>
            {
                int depthOrder = DepthOf(left.node).CompareTo(DepthOf(right.node));
                return depthOrder != 0 ? depthOrder : left.hierarchyOrder.CompareTo(right.hierarchyOrder);
            });
            for (int boneIndex = 0; boneIndex < bonesParentFirst.Count; boneIndex++)
            {
                resolved.memberTargetIndices.Add(bonesParentFirst[boneIndex].targetIndex);
            }

            // Camera looks down +z, so the larger z is farther away and draws first.
            allPieces.Sort((CandidatePiece left, CandidatePiece right) =>
            {
                float leftZ = left.node.position.z;
                float rightZ = right.node.position.z;
                if (Mathf.Abs(leftZ - rightZ) > 1e-5f)
                {
                    return rightZ.CompareTo(leftZ);
                }
                return left.hierarchyOrder.CompareTo(right.hierarchyOrder);
            });
            for (int pieceIndex = 0; pieceIndex < allPieces.Count; pieceIndex++)
            {
                string pieceNodePath = allPieces[pieceIndex].nodePath;
                RigTargetDefinition riddenTarget = rig.targets[allPieces[pieceIndex].boneTargetIndex];
                bool pieceIsItsOwnTarget = (riddenTarget.sourceNodePath ?? string.Empty) == pieceNodePath;
                resolved.pieces.Add(new ResolvedMergePiece
                {
                    nodePath = pieceNodePath,
                    boneTargetIndex = allPieces[pieceIndex].boneTargetIndex,
                    colourRegionIndex = pieceIsItsOwnTarget
                        ? resolved.group.ColourRegionIndexOfTarget(riddenTarget.Id.Value)
                        : resolved.group.ColourRegionIndexOfNodePath(pieceNodePath)
                });
            }
            resolved.isPlain = IsPlain(rig, clipSet, targetPieces);
            report.groups.Add(resolved);
        }

        private static string DescribeRendererProblem(Transform node, Material groupMaterial)
        {
            MeshFilter meshFilter = node.GetComponent<MeshFilter>();
            MeshRenderer meshRenderer = node.GetComponent<MeshRenderer>();
            if (meshFilter == null || meshRenderer == null || meshFilter.sharedMesh == null)
            {
                return "has no mesh to merge";
            }
            if (meshRenderer.sharedMaterial != groupMaterial)
            {
                return "uses a different material than the group";
            }
            return null;
        }

        // MV-D16: members may share a flipbook only when their keys match exactly, since one merged mesh has one frame stream.
        private static void RefuseForeignFlipbooks(RigAsset rig, ClipSetAsset clipSet, RigMergeGroup group,
            List<CandidatePiece> targetPieces, MergeGroupReport report)
        {
            if (clipSet == null || clipSet.clips == null)
            {
                return;
            }
            for (int clipIndex = 0; clipIndex < clipSet.clips.Count; clipIndex++)
            {
                ClipAsset clip = clipSet.clips[clipIndex];
                if (clip == null)
                {
                    continue;
                }
                List<SpriteKey> referenceKeys = null;
                for (int pieceIndex = 0; pieceIndex < targetPieces.Count; pieceIndex++)
                {
                    RigTargetDefinition target = rig.targets[targetPieces[pieceIndex].targetIndex];
                    SpriteTrack track = FindSpriteTrack(clip, target);
                    if (track == null)
                    {
                        continue;
                    }
                    if (referenceKeys == null)
                    {
                        referenceKeys = track.keys;
                    }
                    else if (!SpriteKeysMatch(referenceKeys, track.keys))
                    {
                        report.refusals.Add(GroupLabel(group) + ": '" + target.displayName
                            + "' plays a different flipbook than the rest of the group in a clip, so it was left out.");
                        targetPieces.RemoveAt(pieceIndex);
                        pieceIndex--;
                    }
                }
            }
        }

        // MV-D17: plain means no clip moves one member against another.
        private static bool IsPlain(RigAsset rig, ClipSetAsset clipSet, List<CandidatePiece> targetPieces)
        {
            if (clipSet == null || clipSet.clips == null)
            {
                return true;
            }
            int movingMemberCount = 0;
            bool movingMemberHasMemberAncestor = false;
            for (int pieceIndex = 0; pieceIndex < targetPieces.Count; pieceIndex++)
            {
                RigTargetDefinition target = rig.targets[targetPieces[pieceIndex].targetIndex];
                if (!HasTransformTrackInAnyClip(clipSet, target))
                {
                    continue;
                }
                movingMemberCount++;
                if (FindNearestMemberAncestor(targetPieces[pieceIndex].node, targetPieces) != null)
                {
                    movingMemberHasMemberAncestor = true;
                }
            }
            return movingMemberCount == 0 || (movingMemberCount == 1 && !movingMemberHasMemberAncestor);
        }

        private static bool HasTransformTrackInAnyClip(ClipSetAsset clipSet, RigTargetDefinition target)
        {
            for (int clipIndex = 0; clipIndex < clipSet.clips.Count; clipIndex++)
            {
                ClipAsset clip = clipSet.clips[clipIndex];
                if (clip == null || clip.transformTracks == null)
                {
                    continue;
                }
                for (int trackIndex = 0; trackIndex < clip.transformTracks.Count; trackIndex++)
                {
                    if (TrackBindsTarget(clip.transformTracks[trackIndex].tagId, clip.transformTracks[trackIndex].targetId, target))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static SpriteTrack FindSpriteTrack(ClipAsset clip, RigTargetDefinition target)
        {
            if (clip.spriteTracks == null)
            {
                return null;
            }
            for (int trackIndex = 0; trackIndex < clip.spriteTracks.Count; trackIndex++)
            {
                SpriteTrack track = clip.spriteTracks[trackIndex];
                if (track != null && track.keys != null && track.keys.Count > 0 && TrackBindsTarget(track.tagId, track.targetId, target))
                {
                    return track;
                }
            }
            return null;
        }

        private static bool TrackBindsTarget(uint trackTagId, uint trackTargetId, RigTargetDefinition target)
        {
            return trackTagId != 0 ? target.tagId == trackTagId : trackTargetId == target.stableId;
        }

        private static bool SpriteKeysMatch(List<SpriteKey> left, List<SpriteKey> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }
            for (int keyIndex = 0; keyIndex < left.Count; keyIndex++)
            {
                SpriteKey leftKey = left[keyIndex];
                SpriteKey rightKey = right[keyIndex];
                if (leftKey.normalizedTime != rightKey.normalizedTime || leftKey.sliceIndex != rightKey.sliceIndex
                    || leftKey.indexMode != rightKey.indexMode || !leftKey.atlasRect.Equals(rightKey.atlasRect))
                {
                    return false;
                }
            }
            return true;
        }

        private static CandidatePiece FindNearestMemberAncestor(Transform node, List<CandidatePiece> targetPieces)
        {
            Transform walker = node.parent;
            while (walker != null)
            {
                for (int pieceIndex = 0; pieceIndex < targetPieces.Count; pieceIndex++)
                {
                    if (targetPieces[pieceIndex].node == walker)
                    {
                        return targetPieces[pieceIndex];
                    }
                }
                walker = walker.parent;
            }
            return null;
        }

        private static int FindTargetIndex(RigAsset rig, uint targetId)
        {
            for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
            {
                if (rig.targets[targetIndex] != null && rig.targets[targetIndex].stableId == targetId)
                {
                    return targetIndex;
                }
            }
            return -1;
        }

        private static int DepthOf(Transform node)
        {
            int depth = 0;
            for (Transform walker = node.parent; walker != null; walker = walker.parent)
            {
                depth++;
            }
            return depth;
        }

        private static void RecordHierarchyOrder(Transform root, Dictionary<Transform, int> hierarchyOrderByNode)
        {
            hierarchyOrderByNode[root] = hierarchyOrderByNode.Count;
            for (int childIndex = 0; childIndex < root.childCount; childIndex++)
            {
                RecordHierarchyOrder(root.GetChild(childIndex), hierarchyOrderByNode);
            }
        }

        private static int OrderOf(Dictionary<Transform, int> hierarchyOrderByNode, Transform node)
        {
            int order;
            return hierarchyOrderByNode.TryGetValue(node, out order) ? order : int.MaxValue;
        }

        private static string GroupLabel(RigMergeGroup group)
        {
            return string.IsNullOrEmpty(group.displayName) ? "Merge group" : group.displayName;
        }
    }
}
