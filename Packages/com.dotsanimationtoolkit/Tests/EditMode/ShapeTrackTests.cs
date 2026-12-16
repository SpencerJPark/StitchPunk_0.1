// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using NUnit.Framework;
using Unity.Collections;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class ShapeTrackTests
    {
        private const uint DoorTargetId = 0x11u;
        private const uint FrameTargetId = 0x22u;

        private AuthoringTestAssets assets;
        private BlobAssetReferenceScope registryScope;

        [SetUp]
        public void SetUp()
        {
            assets = new AuthoringTestAssets();
            registryScope = new BlobAssetReferenceScope(assets);
        }

        [TearDown]
        public void TearDown()
        {
            registryScope.Dispose();
            assets.DestroyAll();
        }

        private static int HashOf(string shapeName)
        {
            return ShapeSetLookupApi.HashShapeName(ShapeSetLookupBuilder.ToFixedName(shapeName));
        }

        private static ShapeKey MakeKey(float normalizedTime, string shapeName, bool morphToNext = false)
        {
            return new ShapeKey { normalizedTime = normalizedTime, shapeName = shapeName, morphToNext = morphToNext };
        }

        private ClipAsset MakeClip(ulong clipStableId, params ShapeKey[] keys)
        {
            ClipAsset clip = assets.CreateClip("Clip" + clipStableId, clipStableId, 1f);
            clip.shapeTracks.Add(new ShapeTrack { targetId = DoorTargetId, keys = new List<ShapeKey>(keys) });
            return clip;
        }

        private void BuildRegistry(params ClipAsset[] clips)
        {
            RigAsset rig = assets.CreateRig("Rig", 0x101UL, new uint[] { DoorTargetId, FrameTargetId });
            registryScope.Build(assets.CreateSet("Set", rig, 0x202UL, clips));
        }

        private ShapeSample SampleFirstClip(float normalizedTime)
        {
            ShapeSample sample = default;
            ShapeTrackSampler.ApplyClipShapes(ref registryScope.Registry.Value.clips[0], 0, normalizedTime, ref sample);
            return sample;
        }

        [TestCase(0f, "Shut")]
        [TestCase(0.24f, "Shut")]
        [TestCase(0.25f, "Ajar")]
        [TestCase(0.5f, "Half")]
        [TestCase(1f, "Open")]
        public void ShapesSnapAtTheirKeys(float normalizedTime, string expectedShape)
        {
            BuildRegistry(MakeClip(1UL, MakeKey(0f, "Shut"), MakeKey(0.25f, "Ajar"), MakeKey(0.5f, "Half"), MakeKey(0.75f, "Open")));

            ShapeSample sample = SampleFirstClip(normalizedTime);

            Assert.AreEqual(1, registryScope.Registry.Value.hasShapeTracks);
            Assert.AreEqual(HashOf(expectedShape), sample.shapeNameHash);
            Assert.AreEqual(0f, sample.blend);
        }

        [Test]
        public void AMorphKeyBlendsToTheNextShape_AndTheNextKeySnapsAgain()
        {
            BuildRegistry(MakeClip(1UL, MakeKey(0f, "Shut", true), MakeKey(0.5f, "Half"), MakeKey(1f, "Open")));

            ShapeSample halfway = SampleFirstClip(0.25f);
            Assert.AreEqual(HashOf("Shut"), halfway.shapeNameHash);
            Assert.AreEqual(HashOf("Half"), halfway.blendTargetNameHash);
            Assert.AreEqual(0.5f, halfway.blend, 1e-5f);
            Assert.AreEqual(0f, SampleFirstClip(0.75f).blend);
        }

        [Test]
        public void AKeyWithNoShape_AndAnUndrivenPart_AskForNothing()
        {
            BuildRegistry(MakeClip(1UL, MakeKey(0f, string.Empty)));
            Assert.AreEqual(ShapeSetLookupApi.NoShapeHash, SampleFirstClip(0f).shapeNameHash);

            ShapeSample otherPart = default;
            ShapeTrackSampler.ApplyClipShapes(ref registryScope.Registry.Value.clips[0], 1, 0f, ref otherPart);
            Assert.AreEqual(ShapeSetLookupApi.NoShapeHash, otherPart.shapeNameHash);
        }

        [TestCase(0.2f, "Shut")]
        [TestCase(0.8f, "Open")]
        public void ACrossfadeSwitchesShapeAtItsMidpoint(float blendElapsed, string expectedShape)
        {
            BuildRegistry(MakeClip(1UL, MakeKey(0f, "Shut")), MakeClip(2UL, MakeKey(0f, "Open")));
            NativeArray<PlaybackLayer> layers = new NativeArray<PlaybackLayer>(1, Allocator.Temp);
            layers[0] = new PlaybackLayer
            {
                clipIndex = 1, previousClipIndex = 0, speed = 1f,
                blendElapsed = blendElapsed, blendDuration = 1f, flags = PlaybackFlags.Active | PlaybackFlags.Blending
            };

            ShapeTrackSampler.CompositeLayers(ref registryScope.Registry.Value, in layers, 0, false, out ShapeSample sample);

            Assert.AreEqual(HashOf(expectedShape), sample.shapeNameHash);
            layers.Dispose();
        }

        [Test]
        public void ChangingAShapeName_ChangesTheContentHash()
        {
            ClipAsset clip = MakeClip(1UL, MakeKey(0f, "Shut"));
            BuildRegistry(clip);
            Unity.Entities.Hash128 hashBefore = registryScope.ContentHash;

            clip.shapeTracks[0].keys[0] = MakeKey(0f, "Open");
            registryScope.Build(assets.CreateSet("Set", assets.CreateRig("Rig", 0x101UL, new uint[] { DoorTargetId, FrameTargetId }), 0x202UL, clip));

            Assert.AreNotEqual(hashBefore, registryScope.ContentHash);
        }

        [Test]
        public void AShapeTheSetDoesNotHave_IsAWarning()
        {
            ShapeSetAsset shapeSet = assets.Create<ShapeSetAsset>("DoorSet");
            shapeSet.shapes.Add(new ShapeSetShape { name = "Shut", stableId = "shut" });
            ClipAsset clip = MakeClip(1UL, MakeKey(0f, "Shut"), MakeKey(0.5f, "Melted"));
            clip.shapeTracks[0].shapeSet = shapeSet;
            RigAsset rig = assets.CreateRig("Rig", 0x101UL, new uint[] { DoorTargetId });

            List<ValidationMessage> messages = assets.ValidateBindOf(assets.CreateSet("Set", rig, 0x202UL, clip));

            List<ValidationMessage> shapeMessages = messages.FindAll(message => message.code == ValidationCode.V43);
            Assert.AreEqual(1, shapeMessages.Count);
            Assert.IsFalse(shapeMessages[0].IsError);
            StringAssert.Contains("Melted", shapeMessages[0].text);
        }
    }
}
