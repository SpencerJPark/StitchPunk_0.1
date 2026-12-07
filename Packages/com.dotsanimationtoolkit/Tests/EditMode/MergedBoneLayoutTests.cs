// Copyright (c) 2026 Spencer Park. All rights reserved.

using DotsAnimationToolkit.Authoring;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class MergedBoneLayoutTests
    {
        private GameObject root;
        private RigAsset rig;
        private VatTextureSetAsset set;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Root");
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            GameObject arm = new GameObject("Arm");
            arm.transform.SetParent(body.transform, false);
            arm.transform.localPosition = new Vector3(1f, 0f, 0f);
            GameObject hand = new GameObject("Hand");
            hand.transform.SetParent(arm.transform, false);
            GameObject flap = new GameObject("Flap");
            flap.transform.SetParent(body.transform, false);

            rig = ScriptableObject.CreateInstance<RigAsset>();
            rig.sourcePrefab = root;
            rig.targets.Add(MakeTarget("Body", "Body"));
            rig.targets.Add(MakeTarget("Arm", "Body/Arm"));
            rig.targets.Add(MakeTarget("Hand", "Body/Arm/Hand"));

            RigMergeGroup firstGroup = new RigMergeGroup();
            firstGroup.stableId = 101u;
            RigMergeGroup secondGroup = new RigMergeGroup();
            secondGroup.stableId = 102u;
            rig.mergeGroups.Add(firstGroup);
            rig.mergeGroups.Add(secondGroup);
            rig.EnsureStableIds();

            set = ScriptableObject.CreateInstance<VatTextureSetAsset>();
            set.parts.Add(MakePart(101u, rig.targets[0].stableId));
            set.parts.Add(MakePart(102u, rig.targets[1].stableId, rig.targets[2].stableId));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(rig);
            Object.DestroyImmediate(set);
        }

        // Fails if bones are numbered per group instead of group after group, or if a parent is searched only inside its own group.
        [Test]
        public void BonesAreNumberedGroupAfterGroup_WithParentsAcrossGroups()
        {
            MergedBoneLayout layout = MergedBoneLayoutBuilder.Build(rig, set);

            Assert.IsNotNull(layout);
            Assert.AreEqual(3, layout.bones.Count);
            Assert.AreEqual(0, layout.groups[0].firstBone);
            Assert.AreEqual(1, layout.groups[1].firstBone);
            Assert.AreEqual(1, layout.groups[1].groupIndex);
            int bodyBone;
            int armBone;
            int handBone;
            Assert.IsTrue(layout.TryGetBone(rig.targets[0].stableId, out bodyBone));
            Assert.IsTrue(layout.TryGetBone(rig.targets[1].stableId, out armBone));
            Assert.IsTrue(layout.TryGetBone(rig.targets[2].stableId, out handBone));
            Assert.AreEqual(-1, layout.bones[bodyBone].parentBone);
            Assert.AreEqual(bodyBone, layout.bones[armBone].parentBone);
            Assert.AreEqual(armBone, layout.bones[handBone].parentBone);
            Assert.AreEqual(1f, layout.bones[armBone].restLocalToParentBone.GetColumn(3).x, 0.0001f);
        }

        // Fails if bodySourceBone only checks the bone itself, or is resolved before cross-group parents exist.
        [Test]
        public void BodySource_FallsBackToAncestorWithABody()
        {
            RagdollBodyDefinition bodyDefinition = new RagdollBodyDefinition();
            bodyDefinition.address.targetId = rig.targets[0].stableId;
            rig.ragdollBodies.Add(bodyDefinition);

            MergedBoneLayout layout = MergedBoneLayoutBuilder.Build(rig, set);

            int bodyBone;
            int handBone;
            layout.TryGetBone(rig.targets[0].stableId, out bodyBone);
            layout.TryGetBone(rig.targets[2].stableId, out handBone);
            Assert.AreEqual(bodyBone, layout.bones[handBone].bodySourceBone);
            Assert.AreEqual(bodyBone, layout.bones[bodyBone].bodySourceBone);
        }

        // Fails if forceLayeredForm stops vetoing the merged form.
        [Test]
        public void ForceLayered_ReturnsNull()
        {
            rig.forceLayeredForm = true;
            Assert.IsNull(MergedBoneLayoutBuilder.Build(rig, set));
        }

        // Fails if a stale bone id is skipped (half-merge) instead of rejecting the whole layout.
        [Test]
        public void StaleBoneId_ReturnsNull()
        {
            set.parts[1].boneTargetIds.Add(0xDEADBEEFu);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("stale"));
            Assert.IsNull(MergedBoneLayoutBuilder.Build(rig, set));
        }

        // Fails if a layout past one pose row's width is returned, which would write into another unit's row.
        [Test]
        public void MoreThanSixtyFourBones_ReturnsNull()
        {
            for (int extraBone = 0; extraBone < 64; extraBone++)
            {
                set.parts[1].boneTargetIds.Add(rig.targets[2].stableId);
            }
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("merged bones"));
            Assert.IsNull(MergedBoneLayoutBuilder.Build(rig, set));
        }

        private static RigTargetDefinition MakeTarget(string displayName, string sourceNodePath)
        {
            RigTargetDefinition target = new RigTargetDefinition();
            target.displayName = displayName;
            target.sourceNodePath = sourceNodePath;
            return target;
        }

        private static VatPartTextures MakePart(uint mergeGroupId, params uint[] boneTargetIds)
        {
            VatPartTextures part = new VatPartTextures();
            part.mergeGroupId = mergeGroupId;
            // Build skips a non-plain group whose bone texture failed to bake.
            part.boneTexture = new Texture2D(1, 1);
            part.boneTargetIds.AddRange(boneTargetIds);
            return part;
        }
    }
}
