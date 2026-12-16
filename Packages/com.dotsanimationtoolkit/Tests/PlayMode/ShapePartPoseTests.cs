// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class ShapePartPoseTests
    {
        private const int RowCount = 4;
        private const int ArmPartId = 2;
        private const float Tolerance = 1e-4f;

        private World world;
        private NativeArray<float4> texels;
        private NativeArray<Entity> owners;
        private NativeReference<int> dirty;
        private NativeReference<JobHandle> pendingShapeWrites;
        private NativeReference<int> shapeRowsChanged;
        private PoseRowAllocator allocator;

        [SetUp]
        public void SetUp()
        {
            world = new World("ShapePartPoseTests");
            texels = new NativeArray<float4>(
                RowCount * PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone, Allocator.Persistent);
            owners = new NativeArray<Entity>(RowCount, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            dirty = new NativeReference<int>(0, Allocator.Persistent);
            pendingShapeWrites = new NativeReference<JobHandle>(Allocator.Persistent);
            shapeRowsChanged = new NativeReference<int>(Allocator.Persistent);
            allocator = new PoseRowAllocator(RowCount, Allocator.Persistent);
            world.EntityManager.CreateSingleton(new PoseRowStore
            {
                texels = texels,
                rowCount = RowCount,
                allocator = allocator,
                owners = owners,
                dirty = dirty,
                pendingShapeWrites = pendingShapeWrites,
                shapeRowsChanged = shapeRowsChanged,
            });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            texels.Dispose();
            owners.Dispose();
            dirty.Dispose();
            pendingShapeWrites.Dispose();
            shapeRowsChanged.Dispose();
            allocator.Dispose();
        }

        private Entity CreateInstanceWithArm(float3 shoulderPosition, out Entity armBone)
        {
            EntityManager entityManager = world.EntityManager;
            Entity instance = entityManager.CreateEntity(
                typeof(LocalTransform), typeof(ShapePoseRow), typeof(VatPoseRowProperty), typeof(ShapePartBone));
            entityManager.SetComponentData(instance, LocalTransform.FromPosition(100f, 0f, 0f));
            entityManager.SetComponentData(instance, new ShapePoseRow { row = MergedPose.NoPoseRow });
            entityManager.SetComponentData(instance, new VatPoseRowProperty { Value = MergedPose.NoPoseRow });

            armBone = entityManager.CreateEntity(typeof(LocalTransform), typeof(Parent));
            entityManager.SetComponentData(armBone, LocalTransform.FromPosition(shoulderPosition));
            entityManager.SetComponentData(armBone, new Parent { Value = instance });
            entityManager.GetBuffer<ShapePartBone>(instance).Add(new ShapePartBone
            {
                bone = armBone,
                partId = ArmPartId,
                restBoneInverse = math.inverse(float4x4.Translate(shoulderPosition)),
            });

            entityManager.AddBuffer<LinkedEntityGroup>(instance).Add(instance);
            entityManager.GetBuffer<LinkedEntityGroup>(instance).Add(armBone);
            return instance;
        }

        private void UpdateSystem()
        {
            world.GetOrCreateSystem<ShapePartPoseSystem>().Update(world.Unmanaged);
            world.EntityManager.CompleteAllTrackedJobs();
        }

        private float3 MovePointByPart(Entity instance, int partId, float3 pointInInstanceSpace)
        {
            int row = world.EntityManager.GetComponentData<ShapePoseRow>(instance).row;
            float4 point = new float4(pointInInstanceSpace, 1f);
            int firstTexel = PoseRowStore.TexelIndex(row, partId, 0);
            return new float3(
                math.dot(texels[firstTexel], point),
                math.dot(texels[firstTexel + 1], point),
                math.dot(texels[firstTexel + 2], point));
        }

        private static void AssertClose(float3 expected, float3 actual, string message)
        {
            Assert.Less(math.distance(expected, actual), Tolerance, message + " Expected " + expected + ", got " + actual);
        }

        [Test]
        public void ATurnedBone_SwingsItsPartAroundItself_AndLeavesTheOthers()
        {
            float3 shoulder = new float3(1f, 2f, 0f);
            Entity instance = CreateInstanceWithArm(shoulder, out Entity armBone);
            world.EntityManager.SetComponentData(
                armBone, LocalTransform.FromPositionRotation(shoulder, quaternion.RotateZ(math.PI * 0.5f)));

            UpdateSystem();

            AssertClose(shoulder, MovePointByPart(instance, ArmPartId, shoulder), "The shoulder is the pivot.");
            AssertClose(
                shoulder + new float3(0f, 1f, 0f),
                MovePointByPart(instance, ArmPartId, shoulder + new float3(1f, 0f, 0f)),
                "The hand must swing a quarter turn.");
            AssertClose(new float3(3f, 4f, 5f), MovePointByPart(instance, 0, new float3(3f, 4f, 5f)), "Another part must stay put.");
        }

        [Test]
        public void AStillPart_AsksForNoUpload()
        {
            CreateInstanceWithArm(new float3(1f, 2f, 0f), out Entity armBone);
            UpdateSystem();
            Assert.AreEqual(1, shapeRowsChanged.Value, "The first pose must be uploaded.");

            shapeRowsChanged.Value = 0;
            UpdateSystem();
            Assert.AreEqual(0, shapeRowsChanged.Value, "Nothing moved, so the pose texture must not be sent again.");
        }

        // The store starts as identity, so a part at rest changes no value. Unsent, the texture row is uninitialised memory.
        [Test]
        public void ANewlyTakenRow_IsUploaded_EvenWhenThePartNeverMoved()
        {
            for (int texelIndex = 0; texelIndex < texels.Length; texelIndex++)
            {
                float4 identityRow = float4.zero;
                identityRow[texelIndex % PoseRowStore.TexelsPerBone] = 1f;
                texels[texelIndex] = identityRow;
            }

            CreateInstanceWithArm(new float3(1f, 2f, 0f), out Entity armBone);
            UpdateSystem();

            Assert.AreEqual(0, shapeRowsChanged.Value, "The case under test: no value changed.");
            Assert.AreEqual(1, dirty.Value, "A row the texture has never held must be uploaded.");
        }

        [Test]
        public void AnInstantiatedCopy_TakesItsOwnRow()
        {
            EntityManager entityManager = world.EntityManager;
            Entity original = CreateInstanceWithArm(new float3(1f, 2f, 0f), out Entity armBone);
            UpdateSystem();

            Entity copy = entityManager.Instantiate(original);
            UpdateSystem();

            int originalRow = entityManager.GetComponentData<ShapePoseRow>(original).row;
            int copyRow = entityManager.GetComponentData<ShapePoseRow>(copy).row;
            Assert.GreaterOrEqual(copyRow, 0);
            Assert.AreNotEqual(originalRow, copyRow, "A shared row would make both move together.");
            Assert.AreEqual((float)copyRow, entityManager.GetComponentData<VatPoseRowProperty>(copy).Value);
        }
    }
}
