using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class MergeGroupValidationTests
    {
        private readonly List<Object> createdObjects = new List<Object>();

        private GameObject root;
        private Material groupMaterial;
        private RigAsset rig;

        [SetUp]
        public void SetUp()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Hidden/InternalErrorShader");
            }
            groupMaterial = Track(new Material(shader));
            root = Track(new GameObject("Root"));
            rig = Track(ScriptableObject.CreateInstance<RigAsset>());
            rig.sourcePrefab = root;
        }

        [TearDown]
        public void TearDown()
        {
            for (int objectIndex = 0; objectIndex < createdObjects.Count; objectIndex++)
            {
                if (createdObjects[objectIndex] != null)
                {
                    Object.DestroyImmediate(createdObjects[objectIndex]);
                }
            }
            createdObjects.Clear();
        }

        [Test]
        public void OtherMaterial_IsRefusedByName()
        {
            GameObject body = AddPiece(root.transform, "Body", groupMaterial);
            AddPiece(body.transform, "Arm", groupMaterial);
            Material otherMaterial = Track(new Material(groupMaterial.shader));
            AddPiece(body.transform, "Cape", otherMaterial);
            AddTarget("Body", "Body");
            AddTarget("Arm", "Body/Arm");
            AddTarget("Cape", "Body/Cape");
            AddGroup("Jacket", 0, 1, 2);

            MergeGroupReport report = MergeGroupValidation.Validate(rig, null);

            Assert.AreEqual(1, report.groups.Count);
            Assert.AreEqual(2, report.groups[0].pieces.Count);
            Assert.AreEqual(1, report.refusals.Count);
            StringAssert.Contains("Jacket", report.refusals[0]);
            StringAssert.Contains("Cape", report.refusals[0]);
        }

        [Test]
        public void ForeignFlipbook_IsRefused()
        {
            AddPiece(root.transform, "Body", groupMaterial);
            AddPiece(root.transform, "Face", groupMaterial);
            AddPiece(root.transform, "Mask", groupMaterial);
            AddTarget("Body", "Body");
            AddTarget("Face", "Face");
            AddTarget("Mask", "Mask");
            AddGroup("Head", 0, 1, 2);
            ClipAsset clip = Track(ScriptableObject.CreateInstance<ClipAsset>());
            clip.spriteTracks.Add(MakeSpriteTrack(rig.targets[1].stableId, 0, 1));
            clip.spriteTracks.Add(MakeSpriteTrack(rig.targets[2].stableId, 5, 6)); // different keys than Face
            ClipSetAsset clipSet = MakeClipSet(clip);

            MergeGroupReport report = MergeGroupValidation.Validate(rig, clipSet);

            Assert.AreEqual(1, report.refusals.Count);
            StringAssert.Contains("Mask", report.refusals[0]);
            Assert.AreEqual(2, report.groups[0].pieces.Count);
        }

        [Test]
        public void RigidPair_IsPlain()
        {
            GameObject body = AddPiece(root.transform, "Body", groupMaterial);
            AddPiece(body.transform, "Arm", groupMaterial);
            AddTarget("Body", "Body");
            AddTarget("Arm", "Body/Arm");
            AddGroup("Jacket", 0, 1);
            ClipAsset clip = Track(ScriptableObject.CreateInstance<ClipAsset>());
            clip.transformTracks.Add(MakeTransformTrack(rig.targets[0].stableId));

            MergeGroupReport report = MergeGroupValidation.Validate(rig, MakeClipSet(clip));

            Assert.AreEqual(1, report.groups.Count);
            Assert.IsTrue(report.groups[0].isPlain);
        }

        [Test]
        public void RotatingMember_IsVat()
        {
            GameObject body = AddPiece(root.transform, "Body", groupMaterial);
            AddPiece(body.transform, "Arm", groupMaterial);
            AddTarget("Body", "Body");
            AddTarget("Arm", "Body/Arm");
            AddGroup("Jacket", 0, 1);
            ClipAsset clip = Track(ScriptableObject.CreateInstance<ClipAsset>());
            clip.transformTracks.Add(MakeTransformTrack(rig.targets[1].stableId));

            MergeGroupReport report = MergeGroupValidation.Validate(rig, MakeClipSet(clip));

            Assert.AreEqual(1, report.groups.Count);
            Assert.IsFalse(report.groups[0].isPlain);
        }

        [Test]
        public void NonTargetFlap_RidesItsParentsBone()
        {
            GameObject body = AddPiece(root.transform, "Body", groupMaterial);
            AddPiece(body.transform, "Arm", groupMaterial);
            GameObject arm = body.transform.Find("Arm").gameObject;
            AddPiece(arm.transform, "Flap", groupMaterial);
            AddTarget("Body", "Body");
            AddTarget("Arm", "Body/Arm");
            AddGroup("Jacket", 0, 1);
            rig.mergeGroups[0].memberNodePaths.Add("Body/Arm/Flap");

            MergeGroupReport report = MergeGroupValidation.Validate(rig, null);

            Assert.AreEqual(0, report.refusals.Count);
            ResolvedMergeGroup resolved = report.groups[0];
            Assert.AreEqual(3, resolved.pieces.Count);
            ResolvedMergePiece flap = resolved.pieces.Find((ResolvedMergePiece piece) => piece.nodePath == "Body/Arm/Flap");
            Assert.IsNotNull(flap);
            Assert.AreEqual(1, flap.boneTargetIndex); // Arm is target index 1
        }

        private T Track<T>(T created) where T : Object
        {
            createdObjects.Add(created);
            return created;
        }

        private GameObject AddPiece(Transform parent, string pieceName, Material material)
        {
            GameObject piece = Track(new GameObject(pieceName));
            piece.transform.SetParent(parent, false);
            Mesh quad = Track(new Mesh());
            quad.vertices = new Vector3[] { Vector3.zero, Vector3.right, Vector3.up, new Vector3(1f, 1f, 0f) };
            quad.triangles = new int[] { 0, 2, 1, 1, 2, 3 };
            piece.AddComponent<MeshFilter>().sharedMesh = quad;
            piece.AddComponent<MeshRenderer>().sharedMaterial = material;
            return piece;
        }

        private void AddTarget(string displayName, string nodePath)
        {
            RigTargetDefinition target = new RigTargetDefinition();
            target.displayName = displayName;
            target.sourceNodePath = nodePath;
            rig.targets.Add(target);
            rig.EnsureStableIds();
        }

        private void AddGroup(string displayName, params int[] memberTargetIndices)
        {
            RigMergeGroup group = new RigMergeGroup();
            group.displayName = displayName;
            group.material = groupMaterial;
            for (int memberIndex = 0; memberIndex < memberTargetIndices.Length; memberIndex++)
            {
                group.memberTargetIds.Add(rig.targets[memberTargetIndices[memberIndex]].stableId);
            }
            rig.mergeGroups.Add(group);
        }

        private static SpriteTrack MakeSpriteTrack(uint targetId, int firstSlice, int secondSlice)
        {
            SpriteTrack track = new SpriteTrack();
            track.targetId = targetId;
            SpriteKey firstKey = new SpriteKey();
            firstKey.sliceIndex = firstSlice;
            SpriteKey secondKey = new SpriteKey();
            secondKey.normalizedTime = 0.5f;
            secondKey.sliceIndex = secondSlice;
            track.keys.Add(firstKey);
            track.keys.Add(secondKey);
            return track;
        }

        private static TransformTrack MakeTransformTrack(uint targetId)
        {
            TransformTrack track = new TransformTrack();
            track.targetId = targetId;
            track.keys.Add(new TransformKey());
            return track;
        }

        private ClipSetAsset MakeClipSet(ClipAsset clip)
        {
            ClipSetAsset clipSet = Track(ScriptableObject.CreateInstance<ClipSetAsset>());
            clipSet.clips.Add(clip);
            return clipSet;
        }
    }
}
