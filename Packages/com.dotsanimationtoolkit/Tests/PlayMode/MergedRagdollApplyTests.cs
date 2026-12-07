// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    /// <summary>Covers the merged-body branch of <c>RagdollApplySystem</c>: pose-row texels instead of a node write.</summary>
    public sealed class MergedRagdollApplyTests
    {
        private const int ActorRow = 2;
        private const int RowCount = 4;
        private const float SentinelValue = -99f;

        private World testWorld;
        private BlobAssetReference<MergedRigBlob> rigBlob;
        private NativeArray<float4> texels;
        private NativeReference<int> dirty;

        private Entity actorEntity;
        private Entity nodeEntity;
        private Entity bystanderEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MergedRagdollApplyTests");
            EntityManager entityManager = testWorld.EntityManager;

            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref MergedRigBlob root = ref builder.ConstructRoot<MergedRigBlob>();
            BlobBuilderArray<MergedBoneBlob> bones = builder.Allocate(ref root.bones, 2);
            bones[0] = new MergedBoneBlob { parentMergedBone = -1, boneIndex = 0, bodySourceBone = 0 };
            bones[1] = new MergedBoneBlob { parentMergedBone = 0, boneIndex = 1, bodySourceBone = 0 };
            BlobBuilderArray<float4x4> restInverses = builder.Allocate(ref root.restBoneInverse, 2);
            restInverses[0] = float4x4.identity;
            restInverses[1] = float4x4.identity;
            rigBlob = builder.CreateBlobAssetReference<MergedRigBlob>(Allocator.Persistent);
            builder.Dispose();

            texels = new NativeArray<float4>(
                RowCount * PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone, Allocator.Persistent);
            for (int texelIndex = 0; texelIndex < texels.Length; texelIndex++)
            {
                texels[texelIndex] = new float4(SentinelValue);
            }
            dirty = new NativeReference<int>(Allocator.Persistent);

            Entity storeEntity = entityManager.CreateEntity(typeof(PoseRowStore));
            entityManager.SetComponentData(storeEntity, new PoseRowStore { texels = texels, rowCount = RowCount, dirty = dirty });

            Entity visualRoot = entityManager.CreateEntity(typeof(LocalToWorld));
            entityManager.SetComponentData(visualRoot, new LocalToWorld { Value = float4x4.identity });

            nodeEntity = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(nodeEntity, LocalTransform.Identity);
            bystanderEntity = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(bystanderEntity, LocalTransform.FromPosition(new float3(7f, 7f, 7f)));

            actorEntity = entityManager.CreateEntity(typeof(RagdollActor), typeof(MergedRig), typeof(ActorPoseRow));
            entityManager.SetComponentData(actorEntity, new MergedRig { Value = rigBlob, visualRoot = visualRoot });
            entityManager.SetComponentData(actorEntity, new ActorPoseRow { row = ActorRow });

            DynamicBuffer<RagdollBody> bodies = entityManager.AddBuffer<RagdollBody>(actorEntity);
            bodies.Add(new RagdollBody
            {
                parentBodyIndex = -1,
                state = new RagdollBodyState { position = float3.zero, orientation = quaternion.identity },
                mergedBone = MergedBone.ForGroup(0, 0)
            });
            bodies.Add(new RagdollBody
            {
                node = nodeEntity,
                parentBodyIndex = -1,
                state = new RagdollBodyState { position = new float3(5f, 0f, 0f), orientation = quaternion.identity }
            });
        }

        [TearDown]
        public void TearDown()
        {
            testWorld.Dispose();
            rigBlob.Dispose();
            texels.Dispose();
            dirty.Dispose();
        }

        // Fails if a merged body still writes its node, writes no texels, or the node body stops being applied.
        [Test]
        public void MovedMergedBody_ChangesItsRowEntry_AndNoNode()
        {
            EntityManager entityManager = testWorld.EntityManager;
            DynamicBuffer<RagdollBody> bodies = entityManager.GetBuffer<RagdollBody>(actorEntity);
            RagdollBody mergedBody = bodies[0];
            mergedBody.state.position = new float3(0f, 3f, 0f);
            bodies[0] = mergedBody;

            RunApplySystem();

            AssertTexelRow(ActorRow, 0, new float4(1f, 0f, 0f, 0f), new float4(0f, 1f, 0f, 3f), new float4(0f, 0f, 1f, 0f));
            Assert.AreEqual(
                5f, entityManager.GetComponentData<LocalTransform>(nodeEntity).Position.x, 1e-4f,
                "The node body must still write its node.");
            Assert.AreEqual(
                new float3(7f, 7f, 7f), entityManager.GetComponentData<LocalTransform>(bystanderEntity).Position,
                "No entity other than the node body's node may have its LocalTransform changed.");
            Assert.AreEqual(1, dirty.Value, "Writing a row must mark the store dirty.");
        }

        // Fails if a bone without a body is left stale instead of copying its source bone's texels.
        [Test]
        public void BodilessBone_CopiesItsSourceBone()
        {
            DynamicBuffer<RagdollBody> bodies = testWorld.EntityManager.GetBuffer<RagdollBody>(actorEntity);
            RagdollBody mergedBody = bodies[0];
            mergedBody.state.position = new float3(0f, 3f, 0f);
            bodies[0] = mergedBody;

            RunApplySystem();

            AssertTexelRow(ActorRow, 1, new float4(1f, 0f, 0f, 0f), new float4(0f, 1f, 0f, 3f), new float4(0f, 0f, 1f, 0f));
        }

        // Fails if a frozen actor's node bodies stop being written (the animation stomps them each frame), if its texels are rewritten, or if a frozen corpse still marks the store dirty.
        [Test]
        public void FrozenActor_StillWritesNodes_ButNoTexels_AndDoesNotMarkDirty()
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponent<RagdollFrozen>(actorEntity);
            entityManager.SetComponentEnabled<RagdollFrozen>(actorEntity, true);
            DynamicBuffer<RagdollBody> bodies = entityManager.GetBuffer<RagdollBody>(actorEntity);
            RagdollBody mergedBody = bodies[0];
            mergedBody.state.position = new float3(0f, 3f, 0f);
            bodies[0] = mergedBody;

            RunApplySystem();

            Assert.AreEqual(5f, entityManager.GetComponentData<LocalTransform>(nodeEntity).Position.x, 1e-4f, "The frozen actor's node body must still be written.");
            Assert.AreEqual(SentinelValue, texels[PoseRowStore.TexelIndex(ActorRow, 0, 1)].w, "A frozen actor's texels persist untouched.");
            Assert.AreEqual(0, dirty.Value, "A frozen corpse must not force a texture upload.");
        }

        // Fails if the node write-back walks LocalTransform only (ignoring the root's PostTransformMatrix), or reads the follower's
        // one-frame-old LocalTransform instead of the bone texels written in the same job: the head would end off its seeded pose.
        [Test]
        public void NodeUnderFollowerUnderPostTransformRoot_KeepsItsWorldPose()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity visualRoot = entityManager.GetComponentData<MergedRig>(actorEntity).visualRoot;

            quaternion rootRotation = quaternion.RotateX(math.radians(26f));
            float4x4 rootWorldMatrix = float4x4.TRS(new float3(4f, -2f, 6f), rootRotation, new float3(1f));
            entityManager.AddComponentData(visualRoot, LocalTransform.Identity);
            entityManager.AddComponentData(visualRoot, new PostTransformMatrix { Value = rootWorldMatrix });
            entityManager.SetComponentData(visualRoot, new LocalToWorld { Value = rootWorldMatrix });

            // Bone 1 copies bone 0, whose texels become identity in group space when the merged body sits exactly on the root.
            DynamicBuffer<RagdollBody> bodies = entityManager.GetBuffer<RagdollBody>(actorEntity);
            RagdollBody mergedBody = bodies[0];
            mergedBody.state.position = rootWorldMatrix.c3.xyz;
            mergedBody.state.orientation = rootRotation;
            bodies[0] = mergedBody;

            float3 followerPosition = new float3(0.5f, 1f, -0.25f);
            quaternion followerRotation = quaternion.RotateY(math.radians(40f));
            float4x4 followerRestLocalMatrix = float4x4.TRS(followerPosition, followerRotation, new float3(1f));
            Entity followerEntity = entityManager.CreateEntity(
                typeof(LocalTransform), typeof(PostTransformMatrix), typeof(Parent), typeof(SocketFollow));
            // Deliberately stale: the fresh pose has to come from the texels, not from this value.
            entityManager.SetComponentData(followerEntity, LocalTransform.FromPosition(new float3(9f, 9f, 9f)));
            entityManager.SetComponentData(followerEntity, new PostTransformMatrix { Value = float4x4.identity });
            entityManager.SetComponentData(followerEntity, new Parent { Value = visualRoot });
            entityManager.SetComponentData(followerEntity, new SocketFollow
            {
                actor = actorEntity,
                mergedBoneIndex = 1,
                restLocalMatrix = followerRestLocalMatrix,
                followedBoneSlot = -1
            });

            float3 nodePosition = new float3(0.2f, 0.7f, 0.1f);
            quaternion nodeRotation = quaternion.RotateZ(math.radians(15f));
            entityManager.AddComponentData(nodeEntity, new Parent { Value = followerEntity });
            entityManager.SetComponentData(nodeEntity, LocalTransform.FromPositionRotation(nodePosition, nodeRotation));

            // What was drawn before the kill, which capture seeds the body from.
            float4x4 nodeWorldBefore = math.mul(
                rootWorldMatrix, math.mul(followerRestLocalMatrix, float4x4.TRS(nodePosition, nodeRotation, new float3(1f))));
            bodies = entityManager.GetBuffer<RagdollBody>(actorEntity); // the entity creation above invalidated the first handle
            RagdollBody nodeBody = bodies[1];
            nodeBody.state.position = nodeWorldBefore.c3.xyz;
            nodeBody.state.orientation = math.mul(rootRotation, math.mul(followerRotation, nodeRotation));
            bodies[1] = nodeBody;

            RunApplySystem();

            float4x4 nodeWorldAfter = math.mul(
                rootWorldMatrix, math.mul(followerRestLocalMatrix, entityManager.GetComponentData<LocalTransform>(nodeEntity).ToMatrix()));
            for (int columnIndex = 0; columnIndex < 4; columnIndex++)
            {
                Assert.IsTrue(
                    math.all(math.abs(nodeWorldAfter[columnIndex] - nodeWorldBefore[columnIndex]) < 1e-3f),
                    "Column " + columnIndex + " was " + nodeWorldAfter[columnIndex] + ", expected " + nodeWorldBefore[columnIndex]);
            }
        }

        private void RunApplySystem()
        {
            SystemHandle applySystem = testWorld.GetOrCreateSystem<RagdollApplySystem>();
            applySystem.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private void AssertTexelRow(int row, int bone, float4 expectedRow0, float4 expectedRow1, float4 expectedRow2)
        {
            float4[] expectedRows = { expectedRow0, expectedRow1, expectedRow2 };
            for (int matrixRow = 0; matrixRow < PoseRowStore.TexelsPerBone; matrixRow++)
            {
                float4 actual = texels[PoseRowStore.TexelIndex(row, bone, matrixRow)];
                Assert.IsTrue(
                    math.all(math.abs(actual - expectedRows[matrixRow]) < 1e-4f),
                    "Row " + row + " bone " + bone + " texel " + matrixRow + " was " + actual + ", expected " + expectedRows[matrixRow]);
            }
        }
    }
}
