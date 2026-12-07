// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class MergedPoseMathTests
    {
        private const float Tolerance = 1e-4f;

        private static void AssertMatrixNear(float4x4 expected, float4x4 actual)
        {
            for (int columnIndex = 0; columnIndex < 4; columnIndex++)
            {
                Assert.That(math.length(expected[columnIndex] - actual[columnIndex]), Is.LessThan(Tolerance));
            }
        }

        // Fails if the box-centre fold-out is dropped or sign-flipped, or the group/rest matrices are composed in the wrong order.
        [Test]
        public void BodyPose_RoundTrips_ThroughBoneRow_WithRotatedScaledGroup()
        {
            quaternion groupRotation = quaternion.Euler(0.3f, 1.1f, -0.4f);
            float4x4 groupLocalToWorld = float4x4.TRS(new float3(5f, -2f, 3f), groupRotation, new float3(2f));
            float4x4 groupWorldToLocal = math.inverse(groupLocalToWorld);
            float4x4 restBone = float4x4.TRS(new float3(0.2f, 1f, -0.5f), quaternion.Euler(0.5f, 0.1f, 0.9f), new float3(1.5f));
            float4x4 restBoneInverse = math.inverse(restBone);
            float3 boxCenter = new float3(0.1f, 0.4f, -0.2f);
            float3 bodyPosition = new float3(4f, 1f, -7f);
            quaternion bodyRotation = quaternion.Euler(0.7f, -0.2f, 0.35f);

            float3 unitScale = new float3(1f);
            MergedPoseMath.BodyWorldPoseToBoneRow(
                in bodyPosition, in bodyRotation, in boxCenter, in unitScale, in groupWorldToLocal, in restBoneInverse, out float3x4 boneRow);
            MergedPoseMath.BoneRowToBodyWorldPose(
                in boneRow, in boxCenter, in groupLocalToWorld, in restBone,
                out float3 roundTripPosition, out quaternion roundTripRotation);

            Assert.That(math.length(roundTripPosition - bodyPosition), Is.LessThan(Tolerance));
            float rotationAgreement = math.abs(math.dot(bodyRotation.value, roundTripRotation.value));
            Assert.That(rotationAgreement, Is.EqualTo(1f).Within(Tolerance));
        }

        // Fails if capture/apply drop the node scale (unit scale 2 and a mirrored piece): the row then comes out scaled by 1/2 or unmirrored.
        [Test]
        public void CaptureSeedThenApply_ReproducesTheBoneRow_WithScaledUnitAndMirroredPiece()
        {
            float4x4 groupLocalToWorld = float4x4.TRS(new float3(5f, -2f, 3f), quaternion.Euler(0.3f, 1.1f, -0.4f), new float3(2f));
            float4x4 restBone = float4x4.TRS(new float3(0.2f, 1f, -0.5f), quaternion.Euler(0.5f, 0.1f, 0.9f), new float3(-1f, 1f, 1f));
            float4x4 restBoneInverse = math.inverse(restBone);
            float4x4 animatedRigidOffset = float4x4.TRS(new float3(0.3f, -0.2f, 0.7f), quaternion.Euler(-0.4f, 0.6f, 0.2f), new float3(1f));
            float4x4 boneRootMatrix = math.mul(animatedRigidOffset, restBone);
            float3 boxCenter = new float3(0.1f, 0.4f, -0.2f);

            // Capture side: seed the body from the shown bone pose.
            float4x4 bodyWorldMatrix = math.mul(groupLocalToWorld, boneRootMatrix);
            MergedPoseMath.ExtractSignedScaleAndRotation(in bodyWorldMatrix, out float3 seedScale, out quaternion seedRotation);
            float3 seedPosition = bodyWorldMatrix.c3.xyz + math.mul(seedRotation, boxCenter);

            // Apply side: scale comes from the rest bone's world matrix.
            float4x4 restNodeWorld = math.mul(groupLocalToWorld, math.inverse(restBoneInverse));
            MergedPoseMath.ExtractSignedScaleAndRotation(in restNodeWorld, out float3 restScale, out quaternion restRotationUnused);
            float4x4 groupWorldToLocal = math.inverse(groupLocalToWorld);
            MergedPoseMath.BodyWorldPoseToBoneRow(
                in seedPosition, in seedRotation, in boxCenter, in restScale, in groupWorldToLocal, in restBoneInverse, out float3x4 boneRow);

            float4x4 expected = math.mul(boneRootMatrix, restBoneInverse);
            Assert.That(restScale.x, Is.LessThan(0f), "the mirrored piece keeps its negative x scale");
            Assert.That(math.length(seedScale - restScale), Is.LessThan(Tolerance));
            AssertMatrixNear(
                new float4x4(new float4(expected.c0.xyz, 0f), new float4(expected.c1.xyz, 0f), new float4(expected.c2.xyz, 0f), new float4(expected.c3.xyz, 1f)),
                new float4x4(new float4(boneRow.c0, 0f), new float4(boneRow.c1, 0f), new float4(boneRow.c2, 0f), new float4(boneRow.c3, 1f)));
        }

        // Fails if the rotation order is not ZXY or the scale is applied before the rotation.
        [Test]
        public void TargetPoseToLocalMatrix_MatchesEulerZXY()
        {
            TargetPose pose = new TargetPose
            {
                localPosition = new float3(1f, 2f, 3f),
                rotation = new float3(0.4f, -0.9f, 1.3f),
                scale = new float3(1f, 2f, -0.5f)
            };

            MergedPoseMath.TargetPoseToLocalMatrix(in pose, out float4x4 localMatrix);

            float4x4 expected = float4x4.TRS(pose.localPosition, quaternion.EulerZXY(pose.rotation), pose.scale);
            AssertMatrixNear(expected, localMatrix);
        }

        // Fails if the chain is composed child * parent, or the parent walk stops early.
        [Test]
        public void TwoBoneChain_ChildIsParentTimesChild()
        {
            TargetRestPose parentRest = new TargetRestPose
            {
                localPosition = new float3(1f, 0f, 0f), rotation = new float3(0f, 0f, 0.8f), scale = new float3(1f), restSliceIndex = 0
            };
            TargetRestPose childRest = new TargetRestPose
            {
                localPosition = new float3(0f, 2f, 0f), rotation = new float3(0.3f, 0f, 0f), scale = new float3(1f, 2f, 1f), restSliceIndex = 0
            };

            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            BlobAssetReference<MergedRigBlob> rigReference;
            try
            {
                ref MergedRigBlob root = ref builder.ConstructRoot<MergedRigBlob>();
                BlobBuilderArray<MergedBoneBlob> bones = builder.Allocate(ref root.bones, 2);
                bones[0] = new MergedBoneBlob { targetIndex = 0, parentMergedBone = -1, restPose = parentRest };
                bones[1] = new MergedBoneBlob { targetIndex = 1, parentMergedBone = 0, restPose = childRest };
                BlobBuilderArray<float4x4> inverses = builder.Allocate(ref root.restBoneInverse, 2);
                inverses[0] = float4x4.identity;
                inverses[1] = float4x4.identity;
                rigReference = builder.CreateBlobAssetReference<MergedRigBlob>(Allocator.Persistent);
            }
            finally
            {
                builder.Dispose();
            }

            BlobAssetReference<ClipRegistryBlob> registryReference =
                TestBlobFactory.BuildRegistry(new TestBlobFactory.ClipSpec[0], new uint[0]);
            NativeArray<PlaybackLayer> noLayers = new NativeArray<PlaybackLayer>(0, Allocator.Temp);
            try
            {
                MergedPoseMath.SampleMergedBoneRootPose(
                    ref registryReference.Value, in noLayers, ref rigReference.Value, 1, out float4x4 childRoot);

                float4x4 parentMatrix = float4x4.TRS(parentRest.localPosition, quaternion.EulerZXY(parentRest.rotation), parentRest.scale);
                float4x4 childMatrix = float4x4.TRS(childRest.localPosition, quaternion.EulerZXY(childRest.rotation), childRest.scale);
                AssertMatrixNear(math.mul(parentMatrix, childMatrix), childRoot);
            }
            finally
            {
                noLayers.Dispose();
                registryReference.Dispose();
                rigReference.Dispose();
            }
        }
    }
}
