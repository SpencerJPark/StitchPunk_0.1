// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using System.Text.RegularExpressions;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public class CutoutSliceCutsLookupTests
    {
        readonly List<Object> createdObjects = new List<Object>();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            foreach (Object createdObject in createdObjects)
            {
                Object.DestroyImmediate(createdObject);
            }
            createdObjects.Clear();
        }

        FlipbookAsset MakeFlipbook(params (string name, int index)[] frameSpecs)
        {
            FlipbookAsset flipbook = ScriptableObject.CreateInstance<FlipbookAsset>();
            createdObjects.Add(flipbook);
            flipbook.frames = new List<FlipbookFrame>();
            foreach ((string name, int index) frameSpec in frameSpecs)
            {
                flipbook.frames.Add(new FlipbookFrame { name = frameSpec.name, index = frameSpec.index });
            }
            return flipbook;
        }

        CutoutAsset MakeCutoutWithHandOnArm(FlipbookAsset flipbook)
        {
            CutoutAsset cutout = ScriptableObject.CreateInstance<CutoutAsset>();
            createdObjects.Add(cutout);
            cutout.flipbook = flipbook;
            cutout.arrayMode = CutoutArrayMode.Cuts;
            cutout.cuts.Add(new CutoutCut
            {
                stableId = CutoutCut.NewStableId(),
                name = "Hand",
                sliceName = "Arm",
                outlinePixels = new List<Vector2> { new Vector2(0f, 0f), new Vector2(8f, 0f), new Vector2(4f, 8f) }
            });
            return cutout;
        }

        [Test]
        public void TryResolve_AfterTheSliceIsRenamed_ReportsInsteadOfResolvingToLayerZero()
        {
            FlipbookAsset flipbook = MakeFlipbook(("Body", 0), ("Arm", 1));
            CutoutAsset cutout = MakeCutoutWithHandOnArm(flipbook);

            bool resolvedBefore = CutoutCutLookupApi.TryResolve(cutout, "Arm/Hand", out CutoutCutResolution before, out string beforeReason);
            Assert.IsTrue(resolvedBefore, beforeReason);
            Assert.AreEqual(1, before.sliceIndex);
            Assert.AreEqual(0, CutoutCutValidation.FindProblems(cutout).Count);

            flipbook.frames[1].name = "Limb";
            bool resolvedAfter = CutoutCutLookupApi.TryResolve(cutout, "Arm/Hand", out CutoutCutResolution after, out string afterReason);

            Assert.IsFalse(resolvedAfter);
            Assert.AreEqual(-1, after.sliceIndex);
            Assert.IsNotEmpty(afterReason);
            StringAssert.Contains("Arm", afterReason);
            Assert.AreEqual(1, CutoutCutValidation.FindProblems(cutout).Count);
        }

        [Test]
        public void TryResolve_AfterSlicesAreReordered_FollowsTheCutToItsArt()
        {
            FlipbookAsset flipbook = MakeFlipbook(("Body", 0), ("Arm", 1));
            CutoutAsset cutout = MakeCutoutWithHandOnArm(flipbook);

            flipbook.frames[0].index = 1;
            flipbook.frames[1].index = 0;
            bool resolved = CutoutCutLookupApi.TryResolve(cutout, "Arm/Hand", out CutoutCutResolution resolution, out string failureReason);

            Assert.IsTrue(resolved, failureReason);
            Assert.AreEqual(0, resolution.sliceIndex);
        }

        [Test]
        public void TryResolve_WhenTheSliceNameIsOnTwoLayers_IsAmbiguousAndFails()
        {
            FlipbookAsset flipbook = MakeFlipbook(("Arm", 0), ("Arm", 1));
            CutoutAsset cutout = MakeCutoutWithHandOnArm(flipbook);

            bool resolved = CutoutCutLookupApi.TryResolve(cutout, "Arm/Hand", out CutoutCutResolution resolution, out string failureReason);

            Assert.IsFalse(resolved);
            Assert.AreEqual(-1, resolution.sliceIndex);
            Assert.IsNotEmpty(failureReason);
        }

        [Test]
        public void EnsureGeneratedSliceNames_OnABareArray_WritesStableNamesOnce()
        {
            Texture2DArray bareArray = new Texture2DArray(4, 4, 3, TextureFormat.RGBA32, false);
            createdObjects.Add(bareArray);
            CutoutAsset cutout = ScriptableObject.CreateInstance<CutoutAsset>();
            createdObjects.Add(cutout);
            cutout.flipbook = bareArray;

            bool changedFirst = CutoutSliceNameResolver.EnsureGeneratedSliceNames(cutout);
            List<string> namesAfterFirst = new List<string>(cutout.generatedSliceNames);
            bool changedSecond = CutoutSliceNameResolver.EnsureGeneratedSliceNames(cutout);

            Assert.IsTrue(changedFirst);
            CollectionAssert.AreEqual(new[] { "Layer_00", "Layer_01", "Layer_02" }, namesAfterFirst);
            Assert.IsFalse(changedSecond);
            CollectionAssert.AreEqual(namesAfterFirst, cutout.generatedSliceNames);
        }

        [Test]
        public void LoadingJsonSavedBeforeCuts_ComesBackAsUnionWithTheSameShape()
        {
            CutoutAsset original = ScriptableObject.CreateInstance<CutoutAsset>();
            createdObjects.Add(original);
            original.outlinePixels = new List<Vector2> { new Vector2(1f, 1f), new Vector2(9f, 1f), new Vector2(5f, 9f) };
            original.originPixels = new Vector2(5f, 1f);
            original.pixelsPerUnit = 64f;
            original.arrayMode = CutoutArrayMode.Cuts;
            string json = EditorJsonUtility.ToJson(original);
            Assert.IsTrue(json.Contains("\"arrayMode\""));

            string oldJson = Regex.Replace(json, "\"arrayMode\"\\s*:\\s*\\d+\\s*,?", string.Empty);
            oldJson = Regex.Replace(oldJson, "\"(cuts|generatedSliceNames)\"\\s*:\\s*\\[[^\\]]*\\]\\s*,?", string.Empty);
            oldJson = Regex.Replace(oldJson, ",\\s*}", "}");
            Assert.IsFalse(oldJson.Contains("\"arrayMode\""));
            Assert.IsFalse(oldJson.Contains("\"cuts\""));
            Assert.IsFalse(oldJson.Contains("\"generatedSliceNames\""));

            CutoutAsset loaded = ScriptableObject.CreateInstance<CutoutAsset>();
            createdObjects.Add(loaded);
            EditorJsonUtility.FromJsonOverwrite(oldJson, loaded);

            Assert.AreEqual(CutoutArrayMode.Union, loaded.arrayMode);
            Assert.AreEqual(0, loaded.cuts.Count);
            Assert.IsFalse(loaded.IsCutsMode);
            CollectionAssert.AreEqual(original.outlinePixels, loaded.outlinePixels);
            Assert.AreEqual(original.originPixels, loaded.originPixels);
            Assert.AreEqual(original.pixelsPerUnit, loaded.pixelsPerUnit);
        }
    }
}
