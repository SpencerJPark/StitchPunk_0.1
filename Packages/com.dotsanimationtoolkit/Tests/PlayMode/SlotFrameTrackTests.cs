// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class SlotFrameTrackTests
    {
        private const ulong IdleClipId = 100;
        private const int IdleClipIndex = 0;
        private const int SlotTargetIndex = 0;
        private const int KeyedSliceIndex = 7;
        private const int RestFrame = 2;
        private const byte SlotInGroupB = 5;

        private World testWorld;
        private BlobAssetReference<ClipRegistryBlob> registry;
        private Entity actor;
        private double elapsedTime;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SlotFrameTrackTests");
            elapsedTime = 0d;
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;

            if (registry.IsCreated)
            {
                registry.Dispose();
            }
        }

        [Test]
        public void RoutedTargetWritesItsKeyedFrameIntoTheOwnersSlot()
        {
            BuildActorWithKeyedClip();
            Entity ownerPart = BuildOwnerPartWithSlotRef();
            PlayIdleClip();

            RunSample();

            float4 groupB = testWorld.EntityManager.GetComponentData<SlotFramesBProperty>(ownerPart).Value;
            Assert.AreEqual(KeyedSliceIndex, groupB.y, "Slot 5 is group B, lane 1.");
            Assert.AreEqual(-1f, groupB.x);
            Assert.AreEqual(-1f, groupB.z);
            Assert.AreEqual(-1f, groupB.w);
        }

        [Test]
        public void SlotWithNoClipShowsItsRestFrame()
        {
            BuildActorWithKeyedClip();
            Entity ownerPart = BuildOwnerPartWithSlotRef();

            RunSample();

            float4 groupB = testWorld.EntityManager.GetComponentData<SlotFramesBProperty>(ownerPart).Value;
            Assert.AreEqual(RestFrame, groupB.y);
        }

        [Test]
        public void ActorWithoutSlotRefsStillSamplesItsParts()
        {
            Entity part = BuildActorWithKeyedClip();
            PlayIdleClip();

            Assert.IsFalse(
                testWorld.EntityManager.HasBuffer<RigSlotRef>(actor),
                "Guard: the fixture actor must not carry the buffer, or this proves nothing.");

            RunSample();

            Assert.AreEqual(
                KeyedSliceIndex,
                testWorld.EntityManager.GetComponentData<TargetPose>(part).sliceIndex);
        }

        private Entity BuildActorWithKeyedClip()
        {
            registry = PlaybackTestActor.BuildRegistry(
                new[]
                {
                    new PlaybackTestActor.ClipSpec
                    {
                        clipId = IdleClipId,
                        duration = 1f,
                        defaultLoop = LoopMode.Loop,
                        spriteTracks = new[]
                        {
                            new PlaybackTestActor.SpriteTrackSpec
                            {
                                targetIndex = SlotTargetIndex,
                                mode = SpriteFrameMode.Slice,
                                sliceSpace = SpriteSliceSpace.Absolute,
                                keys = new[] { PlaybackTestActor.SliceKey(0f, KeyedSliceIndex) }
                            }
                        }
                    }
                },
                targetCount: 1,
                framesPerVariant: 2);

            actor = PlaybackTestActor.CreateActor(testWorld, registry);
            return PlaybackTestActor.AddPart(
                testWorld,
                actor,
                SlotTargetIndex,
                restSliceIndex: RestFrame,
                asFlipbookPlane: true);
        }

        private Entity BuildOwnerPartWithSlotRef()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity ownerPart = entityManager.CreateEntity();
            entityManager.AddComponentData(
                ownerPart, new SlotFramesBProperty { Value = new float4(-1f) });

            DynamicBuffer<RigSlotRef> slotRefs = entityManager.AddBuffer<RigSlotRef>(actor);
            slotRefs.Add(new RigSlotRef
            {
                ownerPart = ownerPart,
                targetIndex = SlotTargetIndex,
                restFrame = RestFrame,
                slotIndex = SlotInGroupB
            });
            return ownerPart;
        }

        private void PlayIdleClip()
        {
            PlaybackLayer layer = PlaybackTestActor.NewLayer();
            layer.clip = new ClipId(IdleClipId);
            layer.clipIndex = IdleClipIndex;
            layer.time = 0f;
            layer.timeAtFrameStart = 0f;
            layer.speed = 1f;
            layer.loop = LoopMode.Loop;
            layer.flags = PlaybackFlags.Active;
            PlaybackTestActor.SetLayer(testWorld, actor, 0, layer);
        }

        private void RunSample()
        {
            elapsedTime += 0.016f;
            testWorld.SetTime(new TimeData(elapsedTime, 0.016f));

            SystemHandle sampleSystem = testWorld.GetOrCreateSystem<TransformSampleSystem>();
            sampleSystem.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
