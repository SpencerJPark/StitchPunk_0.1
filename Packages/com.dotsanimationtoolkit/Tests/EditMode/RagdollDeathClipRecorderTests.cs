// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class RagdollDeathClipRecorderTests
    {
        private const float RootHeight = 1f;
        private const float Seconds = 2f;
        private const float FramesPerSecond = 30f;

        private GameObject root;
        private RigAsset rig;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Root");
            root.transform.position = new Vector3(0f, RootHeight, 0f);
            GameObject upper = new GameObject("A");
            upper.transform.SetParent(root.transform, false);
            upper.transform.localPosition = new Vector3(0f, -0.3f, 0f);
            GameObject lower = new GameObject("B");
            lower.transform.SetParent(upper.transform, false);
            lower.transform.localPosition = new Vector3(0f, -0.3f, 0f);

            rig = ScriptableObject.CreateInstance<RigAsset>();
            rig.sourcePrefab = root;
            string[] paths = { string.Empty, "A", "A/B" };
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
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(rig);
            Object.DestroyImmediate(root);
        }

        private List<RecordedBodyTrack> RecordWithSeed(uint seed)
        {
            return RagdollDeathClipRecorder.Record(rig, new Vector3(2f, 3f, 0.5f), seed, Seconds, FramesPerSecond);
        }

        // Fails if the recorder reads time, Unity's Random, or leaves solver state behind between runs.
        [Test]
        public void SameSeed_GivesTheSameTracks()
        {
            List<RecordedBodyTrack> first = RecordWithSeed(7u);
            List<RecordedBodyTrack> second = RecordWithSeed(7u);

            Assert.AreEqual(first.Count, second.Count);
            for (int trackIndex = 0; trackIndex < first.Count; trackIndex++)
            {
                Assert.AreEqual(first[trackIndex].positions.Count, second[trackIndex].positions.Count);
                for (int frame = 0; frame < first[trackIndex].positions.Count; frame++)
                {
                    Assert.AreEqual(first[trackIndex].positions[frame], second[trackIndex].positions[frame]);
                    Assert.AreEqual(first[trackIndex].rotations[frame], second[trackIndex].rotations[frame]);
                }
            }
        }

        // Fails if the seed no longer feeds the launch torque and impulse point.
        [Test]
        public void DifferentSeed_GivesDifferentTracks()
        {
            List<RecordedBodyTrack> first = RecordWithSeed(7u);
            List<RecordedBodyTrack> second = RecordWithSeed(8u);

            bool anyDifference = false;
            for (int trackIndex = 0; trackIndex < first.Count && !anyDifference; trackIndex++)
            {
                for (int frame = 0; frame < first[trackIndex].positions.Count; frame++)
                {
                    if (first[trackIndex].positions[frame] != second[trackIndex].positions[frame]
                        || first[trackIndex].rotations[frame] != second[trackIndex].rotations[frame])
                    {
                        anyDifference = true;
                        break;
                    }
                }
            }
            Assert.IsTrue(anyDifference);
        }

        // Fails if ground contacts are missing or built at the wrong height, so bodies fall through the floor.
        [Test]
        public void NoBody_EndsBelowTheGround()
        {
            List<RecordedBodyTrack> tracks = RecordWithSeed(3u);

            Assert.AreEqual(3, tracks.Count);
            for (int trackIndex = 0; trackIndex < tracks.Count; trackIndex++)
            {
                List<Vector3> positions = tracks[trackIndex].positions;
                float worldHeight = positions[positions.Count - 1].y + RootHeight;
                Assert.GreaterOrEqual(worldHeight, -0.05f);
            }
        }

        // Fails if the frame count formula or the per-track list lengths drift from round(seconds * rate) + 1.
        [Test]
        public void FrameCount_MatchesSecondsTimesRate()
        {
            List<RecordedBodyTrack> tracks = RecordWithSeed(3u);

            int expectedFrames = Mathf.RoundToInt(Seconds * FramesPerSecond) + 1;
            for (int trackIndex = 0; trackIndex < tracks.Count; trackIndex++)
            {
                Assert.AreEqual(expectedFrames, tracks[trackIndex].positions.Count);
                Assert.AreEqual(expectedFrames, tracks[trackIndex].rotations.Count);
            }
        }
    }
}
