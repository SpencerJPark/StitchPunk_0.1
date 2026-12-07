using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class MergeGroupClipBakerTests
    {
        private const uint ParentTargetId = 11u;
        private const uint ChildTargetId = 22u;
        private const uint StaticTargetId = 33u;
        private const float FramesPerSecond = 4f; // one second at 4 fps = 4 samples, at times 0, .25, .5, .75
        private const float Tolerance = 1e-3f;

        private AuthoringTestAssets assets;
        private GameObject root;
        private RigAsset rig;
        private ClipSetAsset clipSet;
        private ClipAsset clip;

        [SetUp]
        public void SetUp()
        {
            assets = new AuthoringTestAssets();

            root = new GameObject("MergeBakeRoot");
            GameObject parent = GameObject.CreatePrimitive(PrimitiveType.Quad);
            parent.name = "Parent";
            parent.transform.SetParent(root.transform, false);
            parent.transform.localPosition = new Vector3(2f, 0f, 0f);
            GameObject child = GameObject.CreatePrimitive(PrimitiveType.Quad);
            child.name = "Child";
            child.transform.SetParent(parent.transform, false);
            child.transform.localPosition = new Vector3(1f, 0f, 0f);
            GameObject staticNode = GameObject.CreatePrimitive(PrimitiveType.Quad);
            staticNode.name = "Static";
            staticNode.transform.SetParent(root.transform, false);
            staticNode.transform.localPosition = new Vector3(0f, 3f, 0f);

            rig = assets.CreateRig("Rig", 101UL, new uint[] { ParentTargetId, ChildTargetId, StaticTargetId });
            rig.sourcePrefab = root;
            rig.targets[0].sourceNodePath = "Parent";
            rig.targets[1].sourceNodePath = "Parent/Child";
            rig.targets[2].sourceNodePath = "Static";
            rig.EnsureStableIds();

            clip = assets.CreateClip("Clip", 202UL, 1f);
            clip.defaultLoop = LoopMode.Once;
            TransformTrack parentTrack = AuthoringTestAssets.AddTransformTrack(
                clip, ParentTargetId, TrackBlendOp.Override, AnimatedChannels.Rotation);
            AuthoringTestAssets.AddTransformKey(parentTrack, 0f, float3.zero, 0f, new float3(1f), Interpolation.Linear);
            AuthoringTestAssets.AddTransformKey(parentTrack, 1f, float3.zero, 90f, new float3(1f), Interpolation.Linear);
            clipSet = assets.CreateSet("Set", rig, 303UL, clip);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            assets.DestroyAll();
        }

        private static ResolvedMergeGroup GroupOf(params int[] memberTargetIndices)
        {
            ResolvedMergeGroup group = new ResolvedMergeGroup();
            group.memberTargetIndices.AddRange(memberTargetIndices);
            return group;
        }

        // Fails if the baker skips ancestor composition, composes in the wrong order, or samples at the wrong time.
        [Test]
        public void ChildOfRotatingParent_MatchesRootSpaceMatrix_AtFirstMiddleLastFrame()
        {
            Matrix4x4[][] rows = MergeGroupClipBaker.BakeBoneRows(rig, clipSet, GroupOf(1), clip, FramesPerSecond);

            Assert.IsNotNull(rows);
            Assert.AreEqual(4, rows.Length);
            int[] frames = { 0, 2, 3 };
            for (int frameSlot = 0; frameSlot < frames.Length; frameSlot++)
            {
                int frameIndex = frames[frameSlot];
                float angleRadians = Mathf.Deg2Rad * 90f * frameIndex / 4f;
                Vector3 expected = new Vector3(2f + Mathf.Cos(angleRadians), Mathf.Sin(angleRadians), 0f);
                Vector3 actual = rows[frameIndex][0].GetColumn(3);
                Assert.AreEqual(expected.x, actual.x, Tolerance, "frame " + frameIndex + " x");
                Assert.AreEqual(expected.y, actual.y, Tolerance, "frame " + frameIndex + " y");
            }
        }

        // Fails if a target with no track is posed from anything but its prefab node's rest transform.
        [Test]
        public void TargetWithNoTrack_HoldsRest()
        {
            Matrix4x4[][] rows = MergeGroupClipBaker.BakeBoneRows(rig, clipSet, GroupOf(2), clip, FramesPerSecond);

            Assert.IsNotNull(rows);
            for (int frameIndex = 0; frameIndex < rows.Length; frameIndex++)
            {
                Vector3 actual = rows[frameIndex][0].GetColumn(3);
                Assert.AreEqual(0f, actual.x, Tolerance);
                Assert.AreEqual(3f, actual.y, Tolerance);
            }
        }

        // Fails if a looping clip loses its duplicated first frame (the loop-safe row VatTextureBaker also adds).
        [Test]
        public void LoopingClip_AppendsDuplicateOfFirstFrame()
        {
            clip.defaultLoop = LoopMode.Loop;

            Matrix4x4[][] rows = MergeGroupClipBaker.BakeBoneRows(rig, clipSet, GroupOf(1), clip, FramesPerSecond);

            Assert.IsNotNull(rows);
            Assert.AreEqual(5, rows.Length);
            Assert.AreEqual(rows[0][0], rows[4][0]);
        }
    }
}
