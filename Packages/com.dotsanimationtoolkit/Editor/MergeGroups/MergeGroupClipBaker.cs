using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using Unity.Mathematics;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // A115 MV-D6: bakes each merge-group member's root-space matrix per frame by sampling the real runtime ClipSampler.
    public static class MergeGroupClipBaker
    {
        // [frame][bone]: each member target's matrix in the space of rig.sourcePrefab's root at that frame. bone = position in resolvedGroup.memberTargetIndices.
        public static Matrix4x4[][] BakeBoneRows(
            RigAsset rig,
            ClipSetAsset clipSet,
            ResolvedMergeGroup resolvedGroup,
            ClipAsset clip,
            float framesPerSecond)
        {
            if (rig == null || rig.sourcePrefab == null || clipSet == null || resolvedGroup == null || clip == null)
            {
                Debug.LogWarning("MergeGroupClipBaker: rig, rig.sourcePrefab, clip set, group and clip must all be set.");
                return null;
            }

            Transform rootTransform = rig.sourcePrefab.transform;
            Dictionary<Transform, uint> targetIdByNode = new Dictionary<Transform, uint>();
            SampledPoseWriter writer = new SampledPoseWriter();
            for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
            {
                RigTargetDefinition target = rig.targets[targetIndex];
                Transform node = string.IsNullOrEmpty(target.sourceNodePath)
                    ? null
                    : rootTransform.Find(target.sourceNodePath);
                if (node == null)
                {
                    continue;
                }
                uint targetId = target.Id.Value;
                targetIdByNode[node] = targetId;
                writer.restPoseByTarget[targetId] = RestPoseCapture.FromTransform(node, 0);
            }

            RegistryTargetPoser poser = new RegistryTargetPoser();
            try
            {
                RegistryBuildOutcome outcome = poser.Rebuild(rig, new List<ClipSetAsset> { clipSet });
                if (outcome != RegistryBuildOutcome.Built)
                {
                    Debug.LogWarning("MergeGroupClipBaker: clip registry did not build (" + outcome + ") " + poser.FailureMessage);
                    return null;
                }
                if (!poser.IsClipInRegistry(clip.Id.Value))
                {
                    Debug.LogWarning("MergeGroupClipBaker: clip '" + clip.name + "' is not in the registry built from clip set '" + clipSet.name + "'.");
                    return null;
                }

                // Same rule as VatTextureBaker.SampleClip: sampleCount frames at i / sampleCount, plus a duplicated first frame when the clip loops.
                int sampleCount = Mathf.Max(1, Mathf.RoundToInt(clip.duration * framesPerSecond));
                bool isLoopSafe = clip.defaultLoop == LoopMode.Loop;
                int frameCount = isLoopSafe ? sampleCount + 1 : sampleCount;
                Matrix4x4[][] rowsByFrame = new Matrix4x4[frameCount][];

                for (int frameIndex = 0; frameIndex < sampleCount; frameIndex++)
                {
                    float normalizedTime = (float)frameIndex / sampleCount;
                    writer.sampledPoseByTarget.Clear();
                    poser.PoseTargets(clip.Id.Value, normalizedTime, writer);

                    Matrix4x4[] boneRow = new Matrix4x4[resolvedGroup.memberTargetIndices.Count];
                    for (int boneIndex = 0; boneIndex < boneRow.Length; boneIndex++)
                    {
                        RigTargetDefinition member = rig.targets[resolvedGroup.memberTargetIndices[boneIndex]];
                        Transform memberNode = string.IsNullOrEmpty(member.sourceNodePath)
                            ? null
                            : rootTransform.Find(member.sourceNodePath);
                        boneRow[boneIndex] = memberNode == null
                            ? Matrix4x4.identity
                            : ComposeRootSpaceMatrix(memberNode, rootTransform, targetIdByNode, writer);
                    }
                    rowsByFrame[frameIndex] = boneRow;
                }

                if (isLoopSafe)
                {
                    rowsByFrame[sampleCount] = rowsByFrame[0];
                }
                return rowsByFrame;
            }
            finally
            {
                poser.Dispose();
            }
        }

        private static Matrix4x4 ComposeRootSpaceMatrix(
            Transform memberNode,
            Transform rootTransform,
            Dictionary<Transform, uint> targetIdByNode,
            SampledPoseWriter writer)
        {
            Matrix4x4 composed = LocalMatrixOf(memberNode, targetIdByNode, writer);
            Transform ancestor = memberNode.parent;
            while (ancestor != null && ancestor != rootTransform)
            {
                composed = LocalMatrixOf(ancestor, targetIdByNode, writer) * composed;
                ancestor = ancestor.parent;
            }
            return composed;
        }

        private static Matrix4x4 LocalMatrixOf(
            Transform node,
            Dictionary<Transform, uint> targetIdByNode,
            SampledPoseWriter writer)
        {
            uint targetId;
            TargetPose sampledPose;
            if (targetIdByNode.TryGetValue(node, out targetId)
                && writer.sampledPoseByTarget.TryGetValue(targetId, out sampledPose))
            {
                // quaternion.Euler is ZXY, the same call TransformApplySystem makes.
                quaternion rotation = quaternion.Euler(sampledPose.rotation);
                return Matrix4x4.TRS(
                    new Vector3(sampledPose.localPosition.x, sampledPose.localPosition.y, sampledPose.localPosition.z),
                    new Quaternion(rotation.value.x, rotation.value.y, rotation.value.z, rotation.value.w),
                    new Vector3(sampledPose.scale.x, sampledPose.scale.y, sampledPose.scale.z));
            }
            return Matrix4x4.TRS(node.localPosition, node.localRotation, node.localScale);
        }

        private sealed class SampledPoseWriter : RegistryTargetPoser.ITargetPoseWriter
        {
            public readonly Dictionary<uint, TargetRestPose> restPoseByTarget = new Dictionary<uint, TargetRestPose>();

            public readonly Dictionary<uint, TargetPose> sampledPoseByTarget = new Dictionary<uint, TargetPose>();

            public bool TryGetRestPose(uint targetId, out TargetRestPose restPose)
            {
                return restPoseByTarget.TryGetValue(targetId, out restPose);
            }

            public void WritePose(uint targetId, in TargetPose pose)
            {
                sampledPoseByTarget[targetId] = pose;
            }
        }
    }
}
