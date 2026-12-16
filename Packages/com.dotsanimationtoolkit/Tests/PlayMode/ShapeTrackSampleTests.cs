// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class ShapeTrackSampleTests
    {
        private const ulong OpenClipId = 100;
        private const int DoorTargetIndex = 0;

        private World testWorld;
        private BlobAssetReference<ClipRegistryBlob> registry;
        private BlobAssetReference<ShapeSetLookupBlob> shapeNames;
        private Entity actor;
        private Entity door;
        private double elapsedTime;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("ShapeTrackSampleTests");
            elapsedTime = 0d;

            // The set lists its shapes in another order than the clip keys them, so an index can never pass for a name.
            ShapeSetAsset doorSet = ScriptableObject.CreateInstance<ShapeSetAsset>();
            foreach (string shapeName in new[] { "Open", "Half", "Ajar", "Shut" })
            {
                doorSet.shapes.Add(new ShapeSetShape { name = shapeName, stableId = shapeName });
                doorSet.bakedShapeStableIds.Add(shapeName);
            }

            shapeNames = ShapeSetLookupBuilder.Build(doorSet, Allocator.Persistent);
            Object.DestroyImmediate(doorSet);
        }

        [TearDown]
        public void TearDown()
        {
            testWorld.Dispose();
            shapeNames.Dispose();
            if (registry.IsCreated)
            {
                registry.Dispose();
            }
        }

        [Test]
        public void ADoorStepsThroughFourShapes_ThenStaysOpenWhenTheClipStops()
        {
            BuildDoor(MakeKey(0f, "Shut"), MakeKey(0.25f, "Ajar"), MakeKey(0.5f, "Half"), MakeKey(0.75f, "Open"));

            List<float> shownShapes = new List<float>();
            foreach (float clipTime in new[] { 0.1f, 0.3f, 0.6f, 0.9f })
            {
                PlayAt(clipTime, PlaybackFlags.Active);
                shownShapes.Add(testWorld.EntityManager.GetComponentData<ShapeIndexProperty>(door).Value);
            }

            CollectionAssert.AreEqual(new[] { 3f, 2f, 1f, 0f }, shownShapes);

            PlayAt(0.1f, PlaybackFlags.None);
            Assert.AreEqual(0f, testWorld.EntityManager.GetComponentData<ShapeIndexProperty>(door).Value);
        }

        [Test]
        public void AMorphKeyWritesBothShapesAndTheBlend()
        {
            BuildDoor(MakeKey(0f, "Shut", true), MakeKey(1f, "Open"));

            PlayAt(0.25f, PlaybackFlags.Active);

            EntityManager entityManager = testWorld.EntityManager;
            Assert.AreEqual(3f, entityManager.GetComponentData<ShapeIndexProperty>(door).Value);
            Assert.AreEqual(0f, entityManager.GetComponentData<ShapeBlendTargetProperty>(door).Value);
            Assert.AreEqual(0.25f, entityManager.GetComponentData<ShapeBlendProperty>(door).Value, 1e-5f);
        }

        [Test]
        public void AShapeTheSetLacks_LeavesTheDoorAsItWas()
        {
            BuildDoor(MakeKey(0f, "Melted"));
            testWorld.EntityManager.SetComponentData(door, new ShapeIndexProperty { Value = 2f });

            PlayAt(0.5f, PlaybackFlags.Active);

            Assert.AreEqual(2f, testWorld.EntityManager.GetComponentData<ShapeIndexProperty>(door).Value);
        }

        private static ShapeKeyBlob MakeKey(float normalizedTime, string shapeName, bool morphToNext = false)
        {
            return new ShapeKeyBlob
            {
                normalizedTime = normalizedTime,
                shapeNameHash = ShapeSetLookupApi.HashShapeName(ShapeSetLookupBuilder.ToFixedName(shapeName)),
                morphToNext = morphToNext
            };
        }

        private void BuildDoor(params ShapeKeyBlob[] keys)
        {
            registry = PlaybackTestActor.BuildRegistry(
                new[]
                {
                    new PlaybackTestActor.ClipSpec
                    {
                        clipId = OpenClipId,
                        shapeTracks = new[] { new PlaybackTestActor.ShapeTrackSpec { targetIndex = DoorTargetIndex, keys = keys } }
                    }
                },
                targetCount: 1);
            actor = PlaybackTestActor.CreateActor(testWorld, registry);
            door = PlaybackTestActor.AddPart(testWorld, actor, DoorTargetIndex);

            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponentData(door, new ShapeSetLookup { Value = shapeNames });
            entityManager.AddComponentData(door, new ShapeIndexProperty());
            entityManager.AddComponentData(door, new ShapeBlendTargetProperty());
            entityManager.AddComponentData(door, new ShapeBlendProperty());
        }

        private void PlayAt(float clipTime, PlaybackFlags flags)
        {
            PlaybackLayer layer = PlaybackTestActor.NewLayer();
            layer.clip = new ClipId(OpenClipId);
            layer.clipIndex = 0;
            layer.time = clipTime;
            layer.speed = 1f;
            layer.flags = flags;
            PlaybackTestActor.SetLayer(testWorld, actor, 0, layer);

            elapsedTime += 0.016d;
            testWorld.SetTime(new TimeData(elapsedTime, 0.016f));
            testWorld.GetOrCreateSystem<TransformSampleSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
