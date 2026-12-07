// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // Turns ragdoll recordings into Death_<direction>_<variant> clips beside the clip set (A115, MV-D12).
    // Key convention (ClipSampler.ApplyClipToPose, Override): position = offset ADDED to the target's rest local
    // position; rotation = Euler ZXY degrees ADDED component-wise to the rest Euler (RestPoseCapture). The root
    // target is the exception: it has no parent, so its offset is the recorded root-relative pose itself.
    public static class DeathClipWriter
    {
        private const float UpwardImpulseShare = 0.3f;
        private const float TwoPi = 2f * math.PI;

        private sealed class BodyNode
        {
            public Transform node;
            public RecordedBodyTrack track;
            public bool isRoot;
        }

        public static List<ClipAsset> WriteDeathClips(
            RigAsset rig, ClipSetAsset clipSet, int directionCount, int variantCount, float seconds,
            float framesPerSecond, float launchSpeed)
        {
            List<ClipAsset> clips = new List<ClipAsset>();
            if (rig == null || clipSet == null || rig.sourcePrefab == null || directionCount < 1 || variantCount < 1)
            {
                return clips;
            }

            bool isPlanar = rig.ragdollSettings.space == RagdollSpace.Planar2D;
            for (int direction = 0; direction < directionCount; direction++)
            {
                float angleRadians = math.radians(direction * 360f / directionCount);
                // Planar2D simulates in the billboard's XY plane (world XY, frameRotation identity), so Z is dropped there.
                Vector3 launchImpulse = new Vector3(
                    math.cos(angleRadians) * launchSpeed,
                    launchSpeed * UpwardImpulseShare,
                    isPlanar ? 0f : math.sin(angleRadians) * launchSpeed);
                for (int variant = 0; variant < variantCount; variant++)
                {
                    uint seed = (uint)(direction * 7919 + variant * 104729 + 1);
                    List<RecordedBodyTrack> recording =
                        RagdollDeathClipRecorder.Record(rig, launchImpulse, seed, seconds, framesPerSecond);
                    if (recording.Count == 0)
                    {
                        continue;
                    }
                    ClipAsset clip = FindOrCreateClip(clipSet, "Death_" + direction.ToString() + "_" + variant.ToString());
                    if (clip == null)
                    {
                        continue;
                    }
                    WriteRecordingIntoClip(rig, clip, recording, framesPerSecond);
                    EditorUtility.SetDirty(clip);
                    clips.Add(clip);
                }
            }
            AssetDatabase.SaveAssets();
            return clips;
        }

        private static ClipAsset FindOrCreateClip(ClipSetAsset clipSet, string clipName)
        {
            for (int index = 0; index < clipSet.clips.Count; index++)
            {
                if (clipSet.clips[index] != null && clipSet.clips[index].name == clipName)
                {
                    return clipSet.clips[index];
                }
            }
            ClipAsset created = ClipAssetUtility.CreateClipInSet(clipSet);
            if (created != null && !ClipAssetUtility.RenameClip(created, clipName))
            {
                Debug.LogWarning("DeathClipWriter: could not name the new clip '" + clipName + "'; it keeps '" + created.name + "'.");
            }
            return created;
        }

        private static void WriteRecordingIntoClip(
            RigAsset rig, ClipAsset clip, List<RecordedBodyTrack> recording, float framesPerSecond)
        {
            int frameCount = recording[0].positions.Count;
            clip.frameRate = framesPerSecond;
            clip.duration = Mathf.Max(ClipAsset.MinimumDuration, (frameCount - 1) / framesPerSecond);
            clip.defaultLoop = LoopMode.Once;
            clip.transformTracks.Clear();

            GameObject instance = Object.Instantiate(rig.sourcePrefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                Dictionary<Transform, BodyNode> bodyByNode = ResolveBodyNodes(rig, instance.transform, recording);
                foreach (BodyNode body in bodyByNode.Values)
                {
                    clip.transformTracks.Add(BuildTrack(body, bodyByNode, frameCount));
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static Dictionary<Transform, BodyNode> ResolveBodyNodes(
            RigAsset rig, Transform root, List<RecordedBodyTrack> recording)
        {
            Dictionary<Transform, BodyNode> bodyByNode = new Dictionary<Transform, BodyNode>();
            for (int trackIndex = 0; trackIndex < recording.Count; trackIndex++)
            {
                for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
                {
                    RigTargetDefinition target = rig.targets[targetIndex];
                    if (target.Id.Value != recording[trackIndex].targetId)
                    {
                        continue;
                    }
                    Transform node = string.IsNullOrEmpty(target.sourceNodePath) ? root : root.Find(target.sourceNodePath);
                    if (node != null)
                    {
                        bodyByNode[node] = new BodyNode { node = node, track = recording[trackIndex], isRoot = node == root };
                    }
                }
            }
            return bodyByNode;
        }

        private static TransformTrack BuildTrack(BodyNode body, Dictionary<Transform, BodyNode> bodyByNode, int frameCount)
        {
            TransformTrack track = new TransformTrack
            {
                targetId = body.track.targetId,
                blendOp = TrackBlendOp.Override,
                channels = AnimatedChannels.PositionXY | AnimatedChannels.PositionZ | AnimatedChannels.Rotation
            };
            Vector3 restPosition = body.node.localPosition;
            float3 restEuler = RestPoseCapture.ExtractZxyEulerRadians(body.node.localRotation);
            float3 previousEuler = body.isRoot ? float3.zero : restEuler;
            for (int frame = 0; frame < frameCount; frame++)
            {
                Vector3 recordedPosition = body.track.positions[frame];
                Quaternion recordedRotation = body.track.rotations[frame];
                float3 offsetPosition;
                float3 euler;
                if (body.isRoot)
                {
                    offsetPosition = recordedPosition;
                    euler = RestPoseCapture.ExtractZxyEulerRadians(recordedRotation);
                }
                else
                {
                    Matrix4x4 parentMatrix = ParentRootMatrix(body, bodyByNode, frame);
                    Matrix4x4 local = parentMatrix.inverse * Matrix4x4.TRS(recordedPosition, recordedRotation, Vector3.one);
                    offsetPosition = (Vector3)local.GetColumn(3) - restPosition;
                    euler = RestPoseCapture.ExtractZxyEulerRadians(local.rotation);
                }
                euler = UnwrapAgainst(euler, previousEuler);
                previousEuler = euler;
                float3 offsetEuler = body.isRoot ? euler : euler - restEuler;
                track.keys.Add(new TransformKey
                {
                    normalizedTime = frameCount > 1 ? frame / (float)(frameCount - 1) : 0f,
                    position = offsetPosition,
                    rotation = math.degrees(offsetEuler),
                    scale = new float3(1f, 1f, 1f),
                    interpolation = Interpolation.Linear
                });
            }
            return track;
        }

        // Root-space matrix of the node's parent this frame: the nearest recorded ancestor's pose, else rest matrices up to the root.
        private static Matrix4x4 ParentRootMatrix(BodyNode body, Dictionary<Transform, BodyNode> bodyByNode, int frame)
        {
            Matrix4x4 accumulated = Matrix4x4.identity;
            Transform ancestor = body.node.parent;
            while (ancestor != null)
            {
                BodyNode recordedAncestor;
                if (bodyByNode.TryGetValue(ancestor, out recordedAncestor))
                {
                    Matrix4x4 recordedMatrix = Matrix4x4.TRS(
                        recordedAncestor.track.positions[frame], recordedAncestor.track.rotations[frame], Vector3.one);
                    return recordedMatrix * accumulated;
                }
                if (ancestor.parent == null)
                {
                    break;
                }
                accumulated = Matrix4x4.TRS(ancestor.localPosition, ancestor.localRotation, ancestor.localScale) * accumulated;
                ancestor = ancestor.parent;
            }
            return accumulated;
        }

        // Euler angles wrap; keeping each axis within half a turn of the last key stops a Linear key pair spinning the long way.
        private static float3 UnwrapAgainst(float3 euler, float3 previous)
        {
            float3 unwrapped = euler;
            for (int axis = 0; axis < 3; axis++)
            {
                while (unwrapped[axis] - previous[axis] > math.PI)
                {
                    unwrapped[axis] -= TwoPi;
                }
                while (unwrapped[axis] - previous[axis] < -math.PI)
                {
                    unwrapped[axis] += TwoPi;
                }
            }
            return unwrapped;
        }
    }
}
