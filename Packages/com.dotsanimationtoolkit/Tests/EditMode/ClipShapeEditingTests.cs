// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class ClipShapeEditingTests
    {
        private const uint DoorTargetId = 0x11u;
        private const uint HatchTargetId = 0x22u;
        private const uint DoorTagId = 0x33u;
        private const uint GateTagId = 0x44u;

        private AuthoringTestAssets assets;
        private RigAsset rig;
        private ClipAsset clip;

        [SetUp]
        public void SetUp()
        {
            assets = new AuthoringTestAssets();
            rig = assets.CreateRig("Rig", 1UL, new uint[] { DoorTargetId, HatchTargetId });
            clip = assets.CreateClip("Clip", 2UL, 1f);
            ClipKeyClipboard.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            ClipKeyClipboard.Clear();
            assets.DestroyAll();
        }

        private ShapeTrack AddDoorTrack(uint tagId, params (float time, string shapeName)[] keys)
        {
            ShapeTrack track = new ShapeTrack { targetId = DoorTargetId, tagId = tagId };
            foreach ((float time, string shapeName) key in keys)
            {
                track.keys.Add(new ShapeKey { normalizedTime = key.time, shapeName = key.shapeName });
            }
            clip.shapeTracks.Add(track);
            return track;
        }

        [Test]
        public void PickingAShape_KeysItInTimeOrder_OrChangesTheKeyThere()
        {
            ShapeTrack track = AddDoorTrack(0u, (0f, "Shut"), (1f, "Open"));

            Assert.AreEqual(1, ClipShapeEditing.SetShapeAt(track, 0.5f, "Half"));
            Assert.AreEqual(1, ClipShapeEditing.SetShapeAt(track, 0.5f, "Ajar"));

            Assert.AreEqual(3, track.keys.Count);
            Assert.AreEqual("Ajar", track.keys[1].shapeName);
            Assert.IsFalse(track.keys[1].morphToNext, "A new key snaps unless it is told to morph.");
        }

        [Test]
        public void AddingAShapeComponent_MakesOneTrackForThePart()
        {
            ClipObjectRef door = ClipObjectRef.RigTarget(DoorTargetId, 0u);

            ClipComponentInstance added = ClipComponentModel.Add(clip, rig, door, ClipComponentKind.Shape, string.Empty);

            Assert.AreEqual(0, added.index);
            Assert.AreEqual(DoorTargetId, clip.shapeTracks[0].targetId);
            Assert.IsFalse(ClipComponentModel.CanAdd(clip, rig, door, ClipComponentKind.Shape, out string _), "A part draws one shape.");
            Assert.IsTrue(ClipComponentModel.Remove(clip, rig, added));
            Assert.AreEqual(0, clip.shapeTracks.Count);
        }

        [Test]
        public void ShapeKeysPasteOntoAnotherPart()
        {
            AddDoorTrack(0u, (0.25f, "Shut"), (0.5f, "Open"));
            List<KeyAddress> addresses = new List<KeyAddress>
            {
                new KeyAddress(TimelineTrackKind.Shape, 0, 0), new KeyAddress(TimelineTrackKind.Shape, 0, 1)
            };
            ClipKeyClipboard.Copy(clip, addresses);
            Assert.AreEqual(2, ClipKeyClipboard.KeyCount);

            ClipKeyClipboard.Paste(clip, rig, new List<ClipObjectRef> { ClipObjectRef.RigTarget(HatchTargetId, 0u) }, 0.5f);

            Assert.AreEqual(2, clip.shapeTracks.Count);
            ShapeTrack pasted = clip.shapeTracks[1];
            Assert.AreEqual(HatchTargetId, pasted.targetId);
            Assert.AreEqual("Open", pasted.keys[1].shapeName);
            Assert.AreEqual(0.75f, pasted.keys[1].normalizedTime, 1e-5f);
        }

        [Test]
        public void MovingATag_MergesShapeRows()
        {
            AddDoorTrack(DoorTagId, (0f, "Shut"), (0.5f, "Half"));
            ShapeTrack gateTrack = AddDoorTrack(GateTagId, (0.5f, "Ajar"), (1f, "Open"));

            ClipComponentModel.TagMoveOutcome outcome = ClipComponentModel.MoveTracksToTag(clip, DoorTagId, GateTagId);

            Assert.AreEqual(1, outcome.mergedTrackCount);
            Assert.AreEqual(1, clip.shapeTracks.Count);
            CollectionAssert.AreEqual(
                new[] { "Shut", "Half", "Open" }, gateTrack.keys.ConvertAll(key => key.shapeName), "The moved key wins a shared time.");
        }
    }
}
