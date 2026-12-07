// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class PoseRowReleaseTests
    {
        private const int RowCount = 8;
        private const int HeldRow = 3;

        private World world;
        private NativeArray<float4> texels;
        private NativeArray<Entity> owners;
        private NativeReference<int> dirty;
        private PoseRowAllocator allocator;

        [SetUp]
        public void SetUp()
        {
            world = new World("PoseRowReleaseTests");
            texels = new NativeArray<float4>(1, Allocator.Persistent);
            owners = new NativeArray<Entity>(RowCount, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            dirty = new NativeReference<int>(0, Allocator.Persistent);
            allocator = new PoseRowAllocator(RowCount, Allocator.Persistent);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            texels.Dispose();
            owners.Dispose();
            dirty.Dispose();
            allocator.Dispose();
        }

        [Test]
        public void RowIsFreed_WhenTheRagdollSwitchesOff()
        {
            EntityManager entityManager = world.EntityManager;
            for (int takenCount = 0; takenCount <= HeldRow; takenCount++)
            {
                allocator.Take();
            }
            int freeCountWhileHeld = allocator.FreeCount;

            Entity groupEntity = entityManager.CreateEntity(typeof(VatPoseRowProperty));
            entityManager.SetComponentData(groupEntity, new VatPoseRowProperty { Value = HeldRow });

            Entity actorEntity = entityManager.CreateEntity(
                typeof(RagdollActor), typeof(RagdollState), typeof(RagdollBody), typeof(RagdollRestPose),
                typeof(ActorPoseRow), typeof(MergedGroupRef));
            entityManager.SetComponentEnabled<RagdollActor>(actorEntity, false);
            entityManager.SetComponentData(actorEntity, new RagdollState { flags = RagdollStateFlags.RestoreNeeded });
            entityManager.SetComponentData(actorEntity, new ActorPoseRow { row = HeldRow });
            entityManager.GetBuffer<MergedGroupRef>(actorEntity).Add(new MergedGroupRef { group = groupEntity });
            owners[HeldRow] = actorEntity;

            entityManager.CreateSingleton(new PoseRowStore
            {
                texels = texels,
                rowCount = RowCount,
                allocator = allocator,
                owners = owners,
                dirty = dirty,
            });

            SystemHandle releaseSystem = world.GetOrCreateSystem<RagdollReleaseSystem>();
            releaseSystem.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            Assert.AreEqual(MergedPose.NoPoseRow, entityManager.GetComponentData<VatPoseRowProperty>(groupEntity).Value, "The group must play its baked animation again.");
            Assert.AreEqual(MergedPose.NoPoseRow, entityManager.GetComponentData<ActorPoseRow>(actorEntity).row);
            Assert.AreEqual(freeCountWhileHeld + 1, allocator.FreeCount, "The row must go back to the allocator.");
            Assert.AreEqual(Entity.Null, owners[HeldRow]);
        }
    }
}
