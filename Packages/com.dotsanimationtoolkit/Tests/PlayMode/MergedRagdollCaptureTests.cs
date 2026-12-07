// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class MergedRagdollCaptureTests
    {
        private const int TestRowCount = 4;

        [Test]
        public void MergedBody_IsSeededFromTheShownBonePose()
        {
            World world = new World("MergedRagdollCaptureTests");
            BlobAssetReference<ClipRegistryBlob> registry = default;
            BlobAssetReference<MergedRigBlob> mergedRigBlob = default;
            PoseRowStore poseRowStore = default;
            try
            {
                EntityManager entityManager = world.EntityManager;
                registry = PlaybackTestActor.BuildRegistry(new PlaybackTestActor.ClipSpec[0], 1);
                mergedRigBlob = BuildSingleBoneRig(new float3(0f, 1f, 0f));

                poseRowStore = new PoseRowStore
                {
                    texels = new NativeArray<float4>(
                        TestRowCount * PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone,
                        Allocator.Persistent),
                    rowCount = TestRowCount,
                    allocator = new PoseRowAllocator(TestRowCount, Allocator.Persistent),
                    dirty = new NativeReference<int>(0, Allocator.Persistent)
                };
                Entity storeEntity = entityManager.CreateEntity();
                entityManager.AddComponentData(storeEntity, poseRowStore);

                Entity visualRoot = entityManager.CreateEntity(typeof(LocalToWorld));
                entityManager.SetComponentData(
                    visualRoot, new LocalToWorld { Value = float4x4.Translate(new float3(5f, 0f, 0f)) });
                Entity groupEntity = entityManager.CreateEntity(typeof(VatPoseRowProperty));

                Entity actor = entityManager.CreateEntity(
                    typeof(RagdollActor),
                    typeof(RagdollRigConfig),
                    typeof(RagdollState),
                    typeof(ClipRegistry),
                    typeof(MergedRig),
                    typeof(ActorPoseRow),
                    typeof(LocalTransform));
                entityManager.AddBuffer<RagdollBody>(actor);
                entityManager.AddBuffer<RagdollRestPose>(actor);
                entityManager.AddBuffer<PlaybackLayer>(actor);
                entityManager.AddBuffer<MergedGroupRef>(actor);
                entityManager.SetComponentData(actor, LocalTransform.Identity);
                entityManager.SetComponentData(actor, new RagdollState { flags = RagdollStateFlags.CaptureNeeded });
                entityManager.SetComponentData(actor, new ClipRegistry { Value = registry });
                entityManager.SetComponentData(
                    actor, new MergedRig { Value = mergedRigBlob, visualRoot = visualRoot });
                entityManager.SetComponentData(actor, new ActorPoseRow { row = MergedPose.NoPoseRow });
                entityManager.GetBuffer<MergedGroupRef>(actor).Add(new MergedGroupRef { group = groupEntity });

                RagdollBody body = default;
                body.node = Entity.Null;
                body.parentBodyIndex = -1;
                body.mergedBone = MergedBone.ForGroup(0, 0);
                body.parameters.boxCenter = float3.zero;
                entityManager.GetBuffer<RagdollBody>(actor).Add(body);
                entityManager.GetBuffer<RagdollRestPose>(actor).Add(default);

                entityManager.SetComponentEnabled<RagdollActor>(actor, true);

                SystemHandle captureHandle = world.GetOrCreateSystem<RagdollCaptureSystem>();
                captureHandle.Update(world.Unmanaged);
                entityManager.CompleteAllTrackedJobs();

                float3 seededPosition = entityManager.GetBuffer<RagdollBody>(actor)[0].state.position;
                Assert.AreEqual(5f, seededPosition.x, 1e-3f);
                Assert.AreEqual(1f, seededPosition.y, 1e-3f);
                Assert.AreEqual(0f, seededPosition.z, 1e-3f);
                Assert.AreEqual(0, entityManager.GetComponentData<ActorPoseRow>(actor).row);
                Assert.AreEqual(0f, entityManager.GetComponentData<VatPoseRowProperty>(groupEntity).Value);

                // Bone at rest times restBoneInverse is identity: three identity matrix rows.
                for (int matrixRow = 0; matrixRow < PoseRowStore.TexelsPerBone; matrixRow++)
                {
                    float4 expectedTexel = new float4(0f);
                    expectedTexel[matrixRow] = 1f;
                    float4 actualTexel = poseRowStore.texels[PoseRowStore.TexelIndex(0, 0, matrixRow)];
                    Assert.AreEqual(expectedTexel.x, actualTexel.x, 1e-3f, "texel " + matrixRow);
                    Assert.AreEqual(expectedTexel.y, actualTexel.y, 1e-3f, "texel " + matrixRow);
                    Assert.AreEqual(expectedTexel.z, actualTexel.z, 1e-3f, "texel " + matrixRow);
                    Assert.AreEqual(expectedTexel.w, actualTexel.w, 1e-3f, "texel " + matrixRow);
                }
                Assert.AreEqual(1, poseRowStore.dirty.Value);
            }
            finally
            {
                world.Dispose();
                if (poseRowStore.texels.IsCreated)
                {
                    poseRowStore.texels.Dispose();
                    poseRowStore.allocator.Dispose();
                    poseRowStore.dirty.Dispose();
                }
                if (registry.IsCreated)
                {
                    registry.Dispose();
                }
                if (mergedRigBlob.IsCreated)
                {
                    mergedRigBlob.Dispose();
                }
            }
        }

        // Fails if capture seeds nothing and still lets the ragdoll run when the pose-row store is full: the unit would simulate from position 0.
        [Test]
        public void NoFreeRow_LeavesTheRagdollOff()
        {
            World world = new World("MergedRagdollCaptureNoRowTests");
            BlobAssetReference<ClipRegistryBlob> registry = default;
            BlobAssetReference<MergedRigBlob> mergedRigBlob = default;
            PoseRowStore poseRowStore = default;
            try
            {
                EntityManager entityManager = world.EntityManager;
                registry = PlaybackTestActor.BuildRegistry(new PlaybackTestActor.ClipSpec[0], 1);
                mergedRigBlob = BuildSingleBoneRig(new float3(0f, 1f, 0f));

                PoseRowAllocator fullAllocator = new PoseRowAllocator(1, Allocator.Persistent);
                fullAllocator.Take();
                poseRowStore = new PoseRowStore
                {
                    texels = new NativeArray<float4>(
                        PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone, Allocator.Persistent),
                    rowCount = 1,
                    allocator = fullAllocator,
                    dirty = new NativeReference<int>(0, Allocator.Persistent)
                };
                Entity storeEntity = entityManager.CreateEntity();
                entityManager.AddComponentData(storeEntity, poseRowStore);

                Entity visualRoot = entityManager.CreateEntity(typeof(LocalToWorld));
                entityManager.SetComponentData(visualRoot, new LocalToWorld { Value = float4x4.identity });

                Entity actor = entityManager.CreateEntity(
                    typeof(RagdollActor),
                    typeof(RagdollRigConfig),
                    typeof(RagdollState),
                    typeof(ClipRegistry),
                    typeof(MergedRig),
                    typeof(ActorPoseRow),
                    typeof(LocalTransform));
                entityManager.AddBuffer<RagdollBody>(actor);
                entityManager.AddBuffer<RagdollRestPose>(actor);
                entityManager.AddBuffer<PlaybackLayer>(actor);
                entityManager.AddBuffer<MergedGroupRef>(actor);
                entityManager.SetComponentData(actor, LocalTransform.Identity);
                entityManager.SetComponentData(actor, new RagdollState { flags = RagdollStateFlags.CaptureNeeded });
                entityManager.SetComponentData(actor, new ClipRegistry { Value = registry });
                entityManager.SetComponentData(actor, new MergedRig { Value = mergedRigBlob, visualRoot = visualRoot });
                entityManager.SetComponentData(actor, new ActorPoseRow { row = MergedPose.NoPoseRow });

                RagdollBody body = default;
                body.node = Entity.Null;
                body.parentBodyIndex = -1;
                body.mergedBone = MergedBone.ForGroup(0, 0);
                entityManager.GetBuffer<RagdollBody>(actor).Add(body);
                entityManager.GetBuffer<RagdollRestPose>(actor).Add(default);
                entityManager.SetComponentEnabled<RagdollActor>(actor, true);

                world.GetOrCreateSystem<RagdollCaptureSystem>().Update(world.Unmanaged);
                entityManager.CompleteAllTrackedJobs();

                Assert.IsFalse(entityManager.IsComponentEnabled<RagdollActor>(actor), "no row means the ragdoll must not run");
                Assert.AreEqual(MergedPose.NoPoseRow, entityManager.GetComponentData<ActorPoseRow>(actor).row);
                Assert.AreNotEqual(
                    0, (int)(entityManager.GetComponentData<RagdollState>(actor).flags & RagdollStateFlags.CaptureNeeded),
                    "CaptureNeeded stays set");
            }
            finally
            {
                world.Dispose();
                if (poseRowStore.texels.IsCreated)
                {
                    poseRowStore.texels.Dispose();
                    poseRowStore.allocator.Dispose();
                    poseRowStore.dirty.Dispose();
                }
                if (registry.IsCreated)
                {
                    registry.Dispose();
                }
                if (mergedRigBlob.IsCreated)
                {
                    mergedRigBlob.Dispose();
                }
            }
        }

        private static BlobAssetReference<MergedRigBlob> BuildSingleBoneRig(float3 restTranslation)
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            try
            {
                ref MergedRigBlob root = ref builder.ConstructRoot<MergedRigBlob>();
                BlobBuilderArray<MergedBoneBlob> boneArray = builder.Allocate(ref root.bones, 1);
                boneArray[0] = new MergedBoneBlob
                {
                    targetIndex = 0,
                    parentMergedBone = -1,
                    restPose = new TargetRestPose
                    {
                        localPosition = restTranslation,
                        rotation = float3.zero,
                        scale = new float3(1f)
                    },
                    groupIndex = 0,
                    boneIndex = 0,
                    bodySourceBone = -1
                };
                BlobBuilderArray<float4x4> inverseArray = builder.Allocate(ref root.restBoneInverse, 1);
                inverseArray[0] = float4x4.Translate(-restTranslation);
                return builder.CreateBlobAssetReference<MergedRigBlob>(Allocator.Persistent);
            }
            finally
            {
                builder.Dispose();
            }
        }
    }
}
