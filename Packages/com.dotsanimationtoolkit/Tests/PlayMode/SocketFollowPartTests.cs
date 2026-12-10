// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class SocketFollowPartTests
    {
        private const float Tolerance = 1e-4f;

        private World testWorld;
        private BlobAssetReference<ClipRegistryBlob> registry;
        private BlobAssetReference<MergedRigBlob> mergedRigBlob;
        private float4x4 boneRestMatrix;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SocketFollowPartTests");
            registry = PlaybackTestActor.BuildRegistry(new PlaybackTestActor.ClipSpec[0]);
            BuildMergedRig();
        }

        [TearDown]
        public void TearDown()
        {
            testWorld.Dispose();
            registry.Dispose();
            mergedRigBlob.Dispose();
        }

        // Breaks if the follower ignores the sampled bone, drops its own local matrix, or multiplies in the wrong order.
        [Test]
        public void Follower_LandsOnBoneRootMatrixTimesItsOwnLocal()
        {
            Entity actorEntity = CreateActor(-1);
            float4x4 ownLocalMatrix = float4x4.Translate(new float3(0f, 1f, 0f));
            Entity followerEntity = CreateFollower(actorEntity, ownLocalMatrix);

            testWorld.GetOrCreateSystem<SocketFollowPartSystem>().Update(testWorld.Unmanaged);

            AssertFollowerMatrix(followerEntity, math.mul(boneRestMatrix, ownLocalMatrix));
        }

        // Breaks if a held pose row is ignored (follower keeps the clip pose) or the row is not multiplied by the rest bone.
        [Test]
        public void Follower_ReadsThePoseRow_WhenTheActorHoldsOne()
        {
            const int poseRow = 3;
            float4x4 rowMatrix = float4x4.TRS(new float3(0f, 0f, 5f), quaternion.RotateX(0.5f), new float3(1f));
            NativeArray<float4> texels = new NativeArray<float4>(
                8 * PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone, Allocator.Persistent);
            for (int rowIndex = 0; rowIndex < 8; rowIndex++)
            {
                for (int boneColumn = 0; boneColumn < PoseRowStore.BonesPerRow; boneColumn++)
                {
                    float4x4 matrix = rowIndex == poseRow && boneColumn == 0 ? rowMatrix : float4x4.identity;
                    texels[PoseRowStore.TexelIndex(rowIndex, boneColumn, 0)] = new float4(matrix.c0.x, matrix.c1.x, matrix.c2.x, matrix.c3.x);
                    texels[PoseRowStore.TexelIndex(rowIndex, boneColumn, 1)] = new float4(matrix.c0.y, matrix.c1.y, matrix.c2.y, matrix.c3.y);
                    texels[PoseRowStore.TexelIndex(rowIndex, boneColumn, 2)] = new float4(matrix.c0.z, matrix.c1.z, matrix.c2.z, matrix.c3.z);
                }
            }

            Entity storeEntity = testWorld.EntityManager.CreateEntity();
            testWorld.EntityManager.AddComponentData(storeEntity, new PoseRowStore { texels = texels, rowCount = 8 });

            Entity actorEntity = CreateActor(poseRow);
            float4x4 ownLocalMatrix = float4x4.Translate(new float3(0f, 1f, 0f));
            Entity followerEntity = CreateFollower(actorEntity, ownLocalMatrix);

            testWorld.GetOrCreateSystem<SocketFollowPartSystem>().Update(testWorld.Unmanaged);

            float4x4 expectedBoneRoot = math.mul(rowMatrix, boneRestMatrix);
            AssertFollowerMatrix(followerEntity, math.mul(expectedBoneRoot, ownLocalMatrix));
            texels.Dispose();
        }

        // Breaks if followers do not read the shared buffer (it stays at identity) or the sampler writes more than one element per bone.
        [Test]
        public void TwoFollowersOnOneBone_ShareOneSampledSlot_AndMatchTheDirectPath()
        {
            Entity actorEntity = CreateActor(-1);
            AddSharedSampling(actorEntity, 0f);
            float4x4 firstLocal = float4x4.Translate(new float3(0f, 1f, 0f));
            float4x4 secondLocal = float4x4.Translate(new float3(0f, 0f, 3f));
            Entity firstFollower = CreateFollower(actorEntity, firstLocal, 0);
            Entity secondFollower = CreateFollower(actorEntity, secondLocal, 0);

            UpdateAt(0.0, 0.016);

            AssertFollowerMatrix(firstFollower, math.mul(boneRestMatrix, firstLocal));
            AssertFollowerMatrix(secondFollower, math.mul(boneRestMatrix, secondLocal));
            Assert.That(testWorld.EntityManager.GetBuffer<FollowedBonePose>(actorEntity).Length, Is.EqualTo(1));
        }

        // Breaks if a follower is re-posed on frames its body does not sample (the sentinel gets overwritten off tick).
        [Test]
        public void Follower_StepsOnlyOnTheBodysSampleTicks()
        {
            Entity actorEntity = CreateActor(-1);
            AddSharedSampling(actorEntity, 2f);
            float4x4 ownLocalMatrix = float4x4.Translate(new float3(0f, 1f, 0f));
            Entity followerEntity = CreateFollower(actorEntity, ownLocalMatrix, 0);
            UpdateAt(0.0, 0.016);

            LocalTransform sentinel = LocalTransform.FromPosition(new float3(99f, 99f, 99f));
            testWorld.EntityManager.SetComponentData(followerEntity, sentinel);

            UpdateAt(0.1, 0.1);
            Assert.That(testWorld.EntityManager.GetComponentData<LocalTransform>(followerEntity).Position, Is.EqualTo(sentinel.Position));

            UpdateAt(0.6, 0.5);
            AssertFollowerMatrix(followerEntity, math.mul(boneRestMatrix, ownLocalMatrix));
        }

        // Breaks if an animated follower (a head) waits for the body's tick: ApplyTargetPoseJob moves it to its own local
        // pose every frame, so between ticks it would sit at the actor's feet.
        [Test]
        public void FollowerWithItsOwnPose_IsReposedBetweenTheBodysSampleTicks()
        {
            Entity actorEntity = CreateActor(-1);
            AddSharedSampling(actorEntity, 2f);
            Entity followerEntity = CreateFollower(actorEntity, float4x4.identity, 0);
            testWorld.EntityManager.AddComponentData(followerEntity, new TargetPose
            {
                localPosition = new float3(0f, 1f, 0f),
                rotation = float3.zero,
                scale = new float3(1f)
            });
            UpdateAt(0.0, 0.016);

            testWorld.EntityManager.SetComponentData(followerEntity, LocalTransform.FromPosition(new float3(99f, 99f, 99f)));
            UpdateAt(0.1, 0.1);

            AssertFollowerMatrix(followerEntity, math.mul(boneRestMatrix, float4x4.Translate(new float3(0f, 1f, 0f))));
        }

        // Breaks if the follower ignores a hidden actor and writes the stale buffered pose (sampledThisFrame stays 1 once the job skips the actor).
        [Test]
        public void Follower_HoldsStill_WhenTheActorIsNotVisible()
        {
            Entity actorEntity = CreateActor(-1);
            AddSharedSampling(actorEntity, 0f);
            Entity followerEntity = CreateFollower(actorEntity, float4x4.Translate(new float3(0f, 1f, 0f)), 0);
            UpdateAt(0.0, 0.016);

            LocalTransform sentinel = LocalTransform.FromPosition(new float3(99f, 99f, 99f));
            testWorld.EntityManager.SetComponentData(followerEntity, sentinel);
            testWorld.EntityManager.SetComponentEnabled<AnimVisible>(actorEntity, false);
            UpdateAt(0.016, 0.016);

            Assert.That(testWorld.EntityManager.GetComponentData<LocalTransform>(followerEntity).Position, Is.EqualTo(sentinel.Position));
        }

        // Breaks if a never-sampled actor waits for its first tick: the follower would stay at identity until then.
        [Test]
        public void Follower_IsPosedOnTheFirstUpdate_EvenOffTick()
        {
            Entity actorEntity = CreateActor(-1);
            AddSharedSampling(actorEntity, 2f);
            float4x4 ownLocalMatrix = float4x4.Translate(new float3(0f, 1f, 0f));
            Entity followerEntity = CreateFollower(actorEntity, ownLocalMatrix, 0);

            UpdateAt(0.1, 0.1);

            AssertFollowerMatrix(followerEntity, math.mul(boneRestMatrix, ownLocalMatrix));
        }

        private void UpdateAt(double elapsedTime, double deltaTime)
        {
            testWorld.SetTime(new Unity.Core.TimeData(elapsedTime, (float)deltaTime));
            testWorld.GetOrCreateSystem<SocketFollowPartSystem>().Update(testWorld.Unmanaged);
        }

        private void AddSharedSampling(Entity actorEntity, float rateHz)
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponentData(actorEntity, new SampleSettings { rateHz = rateHz });
            entityManager.AddComponent<AnimVisible>(actorEntity);
            DynamicBuffer<FollowedBonePose> followedBones = entityManager.AddBuffer<FollowedBonePose>(actorEntity);
            followedBones.Add(new FollowedBonePose { mergedBoneIndex = 0, boneRootMatrix = float4x4.identity });
            entityManager.AddComponentData(actorEntity, new FollowedBoneSampleState());
        }

        private void BuildMergedRig()
        {
            TargetRestPose restPose = new TargetRestPose
            {
                localPosition = new float3(2f, 0f, 0f),
                rotation = new float3(0f, 0f, math.PI * 0.5f),
                scale = new float3(1f)
            };
            boneRestMatrix = float4x4.TRS(restPose.localPosition, quaternion.Euler(restPose.rotation), new float3(1f));

            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref MergedRigBlob root = ref builder.ConstructRoot<MergedRigBlob>();
            BlobBuilderArray<MergedBoneBlob> bones = builder.Allocate(ref root.bones, 1);
            bones[0] = new MergedBoneBlob
            {
                targetIndex = 0,
                parentMergedBone = -1,
                restPose = restPose,
                groupIndex = 0,
                boneIndex = 0,
                bodySourceBone = -1
            };
            BlobBuilderArray<float4x4> inverses = builder.Allocate(ref root.restBoneInverse, 1);
            inverses[0] = math.inverse(boneRestMatrix);
            mergedRigBlob = builder.CreateBlobAssetReference<MergedRigBlob>(Allocator.Persistent);
            builder.Dispose();
        }

        private Entity CreateActor(int poseRow)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity actorEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(actorEntity, new ClipRegistry { Value = registry });
            entityManager.AddBuffer<PlaybackLayer>(actorEntity);
            entityManager.AddComponentData(actorEntity, new MergedRig { Value = mergedRigBlob });
            entityManager.AddComponentData(actorEntity, new ActorPoseRow { row = poseRow });
            return actorEntity;
        }

        private Entity CreateFollower(Entity actorEntity, float4x4 ownLocalMatrix, int followedBoneSlot = -1)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity followerEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(followerEntity, new SocketFollow
            {
                actor = actorEntity,
                mergedBoneIndex = 0,
                restLocalMatrix = ownLocalMatrix,
                followedBoneSlot = followedBoneSlot
            });
            entityManager.AddComponentData(followerEntity, LocalTransform.Identity);
            entityManager.AddComponentData(followerEntity, new PostTransformMatrix { Value = float4x4.identity });
            return followerEntity;
        }

        private void AssertFollowerMatrix(Entity followerEntity, float4x4 expected)
        {
            LocalTransform localTransform = testWorld.EntityManager.GetComponentData<LocalTransform>(followerEntity);
            PostTransformMatrix postTransformMatrix = testWorld.EntityManager.GetComponentData<PostTransformMatrix>(followerEntity);
            float4x4 actual = math.mul(localTransform.ToMatrix(), postTransformMatrix.Value);
            for (int columnIndex = 0; columnIndex < 4; columnIndex++)
            {
                Assert.That(math.length(actual[columnIndex] - expected[columnIndex]), Is.LessThan(Tolerance), "column " + columnIndex);
            }
        }
    }
}
