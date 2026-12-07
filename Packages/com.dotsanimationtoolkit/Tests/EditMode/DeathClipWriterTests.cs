// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class DeathClipWriterTests
    {
        private const string TempFolderName = "__A115Temp";
        private const string TempFolder = "Assets/" + TempFolderName;
        private const float FramesPerSecond = 30f;

        private GameObject root;
        private RigAsset rig;
        private ClipSetAsset clipSet;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Root");
            root.transform.position = new Vector3(0f, 1f, 0f);
            GameObject upper = new GameObject("A");
            upper.transform.SetParent(root.transform, false);
            upper.transform.localPosition = new Vector3(0f, -0.3f, 0f);
            // A static, unrecorded node between two bodies exercises the rest-matrix half of the parent chain.
            GameObject middle = new GameObject("M");
            middle.transform.SetParent(upper.transform, false);
            middle.transform.localPosition = new Vector3(0.1f, -0.1f, 0f);
            middle.transform.localRotation = Quaternion.Euler(0f, 0f, 20f);
            GameObject lower = new GameObject("B");
            lower.transform.SetParent(middle.transform, false);
            lower.transform.localPosition = new Vector3(0f, -0.3f, 0f);

            rig = ScriptableObject.CreateInstance<RigAsset>();
            rig.sourcePrefab = root;
            string[] paths = { string.Empty, "A", "A/M/B" };
            for (int index = 0; index < paths.Length; index++)
            {
                RigTargetDefinition target = new RigTargetDefinition();
                target.stableId = (uint)(index + 1);
                target.sourceNodePath = paths[index];
                rig.targets.Add(target);

                RagdollBodyDefinition body = new RagdollBodyDefinition();
                body.stableId = (uint)(index + 1);
                body.address = new RigNodeAddress { kind = RigNodeAddressKind.RigTarget, targetId = (uint)(index + 1) };
                body.boxSize = new float3(0.3f, 0.3f, 0.3f);
                body.mass = 1f;
                rig.ragdollBodies.Add(body);
            }

            if (!AssetDatabase.IsValidFolder(TempFolder))
            {
                AssetDatabase.CreateFolder("Assets", TempFolderName);
            }
            clipSet = ScriptableObject.CreateInstance<ClipSetAsset>();
            clipSet.EnsureStableIds();
            AssetDatabase.CreateAsset(clipSet, TempFolder + "/DeathTestSet.asset");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(TempFolder);
            Object.DestroyImmediate(rig);
            Object.DestroyImmediate(root);
        }

        // Fails if the key convention (offset from rest, Euler ZXY degrees, parent-relative) drifts from what the sampler adds back.
        [Test]
        public void KeyedPose_ReproducesTheRecordedRootPose()
        {
            List<ClipAsset> clips = DeathClipWriter.WriteDeathClips(rig, clipSet, 1, 1, 1f, FramesPerSecond, 1f);
            Assert.AreEqual(1, clips.Count);
            Assert.AreEqual("Death_0_0", clips[0].name);
            Assert.AreEqual(3, clips[0].transformTracks.Count);

            // The writer launches along +X with a 0.3 upward share, so re-record with exactly that impulse and seed.
            List<RecordedBodyTrack> recording = RagdollDeathClipRecorder.Record(rig, new Vector3(1f, 0.3f, 0f), 1u, 1f, FramesPerSecond);

            Dictionary<uint, Matrix4x4> rebuiltByTarget = new Dictionary<uint, Matrix4x4>();
            for (int trackIndex = 0; trackIndex < clips[0].transformTracks.Count; trackIndex++)
            {
                TransformTrack track = clips[0].transformTracks[trackIndex];
                TransformKey lastKey = track.keys[track.keys.Count - 1];
                Assert.AreEqual(1f, lastKey.normalizedTime, 1e-5f);
                uint targetId = track.targetId;
                Transform node = FindNode(targetId);
                Matrix4x4 local;
                if (node == root.transform)
                {
                    local = Matrix4x4.TRS(lastKey.position, ToQuaternion(lastKey.rotation), Vector3.one);
                }
                else
                {
                    float3 restEuler = RestPoseCapture.ExtractZxyEulerRadians(node.localRotation);
                    Vector3 position = node.localPosition + (Vector3)lastKey.position;
                    local = Matrix4x4.TRS(position, ToQuaternion(lastKey.rotation + math.degrees(restEuler)), Vector3.one);
                }
                rebuiltByTarget[targetId] = local;
            }

            for (int index = 0; index < recording.Count; index++)
            {
                RecordedBodyTrack recorded = recording[index];
                Transform node = FindNode(recorded.targetId);
                // Recorded ancestors compose from their own rebuilt root-relative pose, never from rest.
                Matrix4x4 composed = ComposeRootRelative(node, rebuiltByTarget);
                Vector3 expectedPosition = recorded.positions[recorded.positions.Count - 1];
                Quaternion expectedRotation = recorded.rotations[recorded.rotations.Count - 1];
                Assert.AreEqual(0f, Vector3.Distance(expectedPosition, composed.GetColumn(3)), 1e-3f, "position of target " + recorded.targetId);
                Assert.AreEqual(1f, Mathf.Abs(Quaternion.Dot(expectedRotation, composed.rotation)), 1e-3f, "rotation of target " + recorded.targetId);
            }
        }

        private Matrix4x4 ComposeRootRelative(Transform node, Dictionary<uint, Matrix4x4> rebuiltByTarget)
        {
            Matrix4x4 composed = Matrix4x4.identity;
            Transform current = node;
            while (current != null)
            {
                uint targetId = TargetIdOf(current);
                if (current == root.transform)
                {
                    return rebuiltByTarget[targetId] * composed;
                }
                if (targetId != 0u)
                {
                    composed = rebuiltByTarget[targetId] * composed;
                }
                else
                {
                    composed = Matrix4x4.TRS(current.localPosition, current.localRotation, current.localScale) * composed;
                }
                current = current.parent;
            }
            return composed;
        }

        private uint TargetIdOf(Transform node)
        {
            for (int index = 0; index < rig.targets.Count; index++)
            {
                string path = rig.targets[index].sourceNodePath;
                Transform candidate = string.IsNullOrEmpty(path) ? root.transform : root.transform.Find(path);
                if (candidate == node)
                {
                    return rig.targets[index].Id.Value;
                }
            }
            return 0u;
        }

        private Transform FindNode(uint targetId)
        {
            for (int index = 0; index < rig.targets.Count; index++)
            {
                if (rig.targets[index].Id.Value == targetId)
                {
                    string path = rig.targets[index].sourceNodePath;
                    return string.IsNullOrEmpty(path) ? root.transform : root.transform.Find(path);
                }
            }
            return null;
        }

        private static Quaternion ToQuaternion(float3 eulerDegreesZxy)
        {
            quaternion rotation = quaternion.Euler(math.radians(eulerDegreesZxy));
            return new Quaternion(rotation.value.x, rotation.value.y, rotation.value.z, rotation.value.w);
        }
    }
}
