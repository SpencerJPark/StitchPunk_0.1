using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class MergeGroupMeshBuilderTests
    {
        private GameObject root;
        private RigAsset rig;
        private Mesh builtMesh;
        private readonly List<Object> createdObjects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Root");
            createdObjects.Add(root);
            AddQuad("A", new Vector3(1f, 0f, 0f));
            AddQuad("B", new Vector3(0f, 2f, 0.5f));
            rig = ScriptableObject.CreateInstance<RigAsset>();
            rig.sourcePrefab = root;
            RigTargetDefinition targetA = new RigTargetDefinition();
            targetA.sourceNodePath = "A";
            RigTargetDefinition targetB = new RigTargetDefinition();
            targetB.sourceNodePath = "B";
            rig.targets.Add(targetA);
            rig.targets.Add(targetB);
            builtMesh = new Mesh();
            createdObjects.Add(rig);
            createdObjects.Add(builtMesh);
        }

        [TearDown]
        public void TearDown()
        {
            for (int objectIndex = 0; objectIndex < createdObjects.Count; objectIndex++)
            {
                Object.DestroyImmediate(createdObjects[objectIndex]);
            }
            createdObjects.Clear();
        }

        private void AddQuad(string name, Vector3 localPosition)
        {
            GameObject quadObject = new GameObject(name);
            quadObject.transform.SetParent(root.transform, false);
            quadObject.transform.localPosition = localPosition;
            Mesh quad = new Mesh();
            quad.vertices = new[] { new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 1f, 0f), new Vector3(0f, 1f, 0f) };
            quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quadObject.AddComponent<MeshFilter>().sharedMesh = quad;
            createdObjects.Add(quad);
        }

        private static ResolvedMergeGroup BuildGroup(int firstBoneTarget, int secondBoneTarget)
        {
            ResolvedMergeGroup group = new ResolvedMergeGroup();
            group.memberTargetIndices.Add(0);
            group.memberTargetIndices.Add(1);
            group.pieces.Add(new ResolvedMergePiece { nodePath = "A", boneTargetIndex = firstBoneTarget });
            group.pieces.Add(new ResolvedMergePiece { nodePath = "B", boneTargetIndex = secondBoneTarget });
            return group;
        }

        // Fails if the builder writes the wrong bone index or a weight other than 1 for any vertex.
        [Test]
        public void EveryVertex_WeightsFullyToItsPiecesBone()
        {
            Matrix4x4[] restMatrices;
            string failureReason;
            Assert.IsTrue(MergeGroupMeshBuilder.TryBuild(rig, BuildGroup(0, 1), builtMesh, out restMatrices, out failureReason), failureReason);
            List<Vector4> boneIndices = new List<Vector4>();
            List<Vector4> boneWeights = new List<Vector4>();
            builtMesh.GetUVs(1, boneIndices);
            builtMesh.GetUVs(2, boneWeights);
            Assert.AreEqual(8, boneIndices.Count);
            for (int vertexIndex = 0; vertexIndex < 8; vertexIndex++)
            {
                Assert.AreEqual(vertexIndex < 4 ? 0f : 1f, boneIndices[vertexIndex].x);
                Assert.AreEqual(new Vector4(1f, 0f, 0f, 0f), boneWeights[vertexIndex]);
            }
        }

        // Fails if pieces are appended out of list order, which would change back-to-front draw order.
        [Test]
        public void Triangles_AreInDrawOrder()
        {
            Matrix4x4[] restMatrices;
            string failureReason;
            Assert.IsTrue(MergeGroupMeshBuilder.TryBuild(rig, BuildGroup(0, 1), builtMesh, out restMatrices, out failureReason), failureReason);
            int[] triangles = builtMesh.triangles;
            Assert.AreEqual(12, triangles.Length);
            for (int index = 0; index < 6; index++)
            {
                Assert.Less(triangles[index], 4);
                Assert.GreaterOrEqual(triangles[index + 6], 4);
            }
        }

        // Fails if a non-target piece is moved onto its target's offset or weighted to the wrong bone.
        [Test]
        public void NonTargetPiece_UsesItsTargetsBone_AndKeepsItsOwnOffset()
        {
            Matrix4x4[] restMatrices;
            string failureReason;
            Assert.IsTrue(MergeGroupMeshBuilder.TryBuild(rig, BuildGroup(0, 0), builtMesh, out restMatrices, out failureReason), failureReason);
            List<Vector4> boneIndices = new List<Vector4>();
            builtMesh.GetUVs(1, boneIndices);
            Assert.AreEqual(0f, boneIndices[4].x);
            Vector3 secondPieceFirstVertex = builtMesh.vertices[4];
            Assert.AreEqual(0f, secondPieceFirstVertex.x, 1e-5f);
            Assert.AreEqual(2f, secondPieceFirstVertex.y, 1e-5f);
            Assert.AreEqual(0.5f, secondPieceFirstVertex.z, 1e-5f);
        }

        // Fails if the rest matrices are local or world rather than prefab-root space.
        [Test]
        public void RestBoneMatrices_AreRootSpace()
        {
            root.transform.position = new Vector3(10f, 10f, 10f);
            Matrix4x4[] restMatrices;
            string failureReason;
            Assert.IsTrue(MergeGroupMeshBuilder.TryBuild(rig, BuildGroup(0, 1), builtMesh, out restMatrices, out failureReason), failureReason);
            Assert.AreEqual(2, restMatrices.Length);
            Assert.AreEqual(new Vector3(1f, 0f, 0f), (Vector3)restMatrices[0].GetColumn(3));
            Assert.AreEqual(new Vector3(0f, 2f, 0.5f), (Vector3)restMatrices[1].GetColumn(3));
        }

        // Fails if the builder drops the per-piece colour region index or writes it to the wrong vertices.
        [Test]
        public void GroupWithColourRegionsWritesEachPiecesRegionIntoTheFourthUvChannel()
        {
            ResolvedMergeGroup resolvedGroup = BuildGroup(0, 1);
            resolvedGroup.group = new RigMergeGroup();
            resolvedGroup.group.colourRegions.Add(new RigMergeColourRegion { displayName = "First" });
            resolvedGroup.group.colourRegions.Add(new RigMergeColourRegion { displayName = "Second" });
            resolvedGroup.pieces[0].colourRegionIndex = 0;
            resolvedGroup.pieces[1].colourRegionIndex = 1;
            Matrix4x4[] restMatrices;
            string failureReason;
            Assert.IsTrue(MergeGroupMeshBuilder.TryBuild(rig, resolvedGroup, builtMesh, out restMatrices, out failureReason), failureReason);
            List<Vector4> colourRegionChannel = new List<Vector4>();
            builtMesh.GetUVs(3, colourRegionChannel);
            Assert.AreEqual(builtMesh.vertexCount, colourRegionChannel.Count);
            Assert.AreEqual(8, colourRegionChannel.Count);
            for (int vertexIndex = 0; vertexIndex < colourRegionChannel.Count; vertexIndex++)
            {
                Assert.AreEqual(vertexIndex < 4 ? 0f : 1f, colourRegionChannel[vertexIndex].x);
            }
        }

        // Fails if a group with no colour regions starts writing a UV3 channel the shader would then read.
        [Test]
        public void GroupWithoutColourRegionsWritesNoFourthUvChannel()
        {
            ResolvedMergeGroup resolvedGroup = BuildGroup(0, 1);
            resolvedGroup.group = new RigMergeGroup();
            Matrix4x4[] restMatrices;
            string failureReason;
            Assert.IsTrue(MergeGroupMeshBuilder.TryBuild(rig, resolvedGroup, builtMesh, out restMatrices, out failureReason), failureReason);
            List<Vector4> colourRegionChannel = new List<Vector4>();
            builtMesh.GetUVs(3, colourRegionChannel);
            Assert.AreEqual(0, colourRegionChannel.Count);
        }
    }
}
