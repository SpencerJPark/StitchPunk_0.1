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
    public class SheetAssembly3DPoseTests
    {
        private const int SliceCount = 6;
        private const int SliceSizePixels = 16;
        private const string CutName = "Piece";

        private readonly List<Object> createdObjects = new List<Object>();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            foreach (Object createdObject in createdObjects)
            {
                Object.DestroyImmediate(createdObject);
            }

            createdObjects.Clear();
        }

        private CutoutAsset MakeSixSliceCutout(Texture2DArray array)
        {
            CutoutAsset cutout = ScriptableObject.CreateInstance<CutoutAsset>();
            createdObjects.Add(cutout);
            cutout.flipbook = array;
            cutout.arrayMode = CutoutArrayMode.Cuts;
            for (int sliceIndex = 0; sliceIndex < SliceCount; sliceIndex++)
            {
                string sliceName = "S" + sliceIndex;
                cutout.generatedSliceNames.Add(sliceName);
                CutoutCut cut = new CutoutCut
                {
                    stableId = CutoutCut.NewStableId(),
                    name = CutName,
                    sliceName = sliceName,
                    pivotPixels = new Vector2(8f, 2f),
                };
                cut.outlinePixels.Add(new Vector2(2f, 2f));
                cut.outlinePixels.Add(new Vector2(14f, 2f));
                cut.outlinePixels.Add(new Vector2(14f, 14f));
                cut.outlinePixels.Add(new Vector2(2f, 14f));
                cutout.cuts.Add(cut);
            }

            return cutout;
        }

        private FlipbookAsset MakeFlipbook(Texture2DArray array)
        {
            FlipbookAsset flipbook = ScriptableObject.CreateInstance<FlipbookAsset>();
            flipbook.texture = array;
            createdObjects.Add(flipbook);
            return flipbook;
        }

        private Texture2DArray MakeArray()
        {
            Texture2DArray array = new Texture2DArray(SliceSizePixels, SliceSizePixels, SliceCount, TextureFormat.RGBA32, false);
            createdObjects.Add(array);
            return array;
        }

        private CutoutAsset lastCutout;

        private SheetAssemblyAsset MakeSixCutAssemblyPosedIn3D()
        {
            Texture2DArray array = MakeArray();
            lastCutout = MakeSixSliceCutout(array);
            FlipbookAsset flipbook = MakeFlipbook(array);
            SheetAssemblyAsset assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            createdObjects.Add(assembly);
            assembly.SetFacingCount(1);
            for (int partIndex = 0; partIndex < SliceCount; partIndex++)
            {
                assembly.AddPart(flipbook, "Part" + partIndex, lastCutout);
                assembly.parts[partIndex].cutAddress = "S" + partIndex + "/" + CutName;
            }

            SheetAssemblyView view = assembly.CreateViewForFacing(0, null, false);
            for (int partIndex = 0; partIndex < SliceCount; partIndex++)
            {
                view.poses[partIndex] = new SheetAssemblyPose
                {
                    centre = new Vector2(0.1f * partIndex, 0.05f - 0.2f * partIndex),
                    size = new Vector2(1f + 0.1f * partIndex, 2f - 0.1f * partIndex),
                    depth = -0.01f * partIndex - 0.003f,
                    flipped = partIndex == 4,
                    rotationDegrees = 3f * partIndex,
                    forward = 0.05f * (partIndex + 1),
                    pitchDegrees = 5f * (partIndex + 1),
                    yawDegrees = -7f * (partIndex + 1),
                };
            }

            return assembly;
        }

        private static List<SheetAssemblyPosedPiece> BuildPiecesAndProblems(SheetAssemblyAsset assembly, out List<string> problems)
        {
            List<SheetAssemblyPosedPiece> pieces = new List<SheetAssemblyPosedPiece>();
            problems = new List<string>();
            SheetAssemblyPieceBuilder.BuildPosedPieces(assembly, 0, pieces, problems);
            return pieces;
        }

        [Test]
        public void SixCutAssemblyPosedIn3D_RoundTripsThroughSerialization()
        {
            SheetAssemblyAsset original = MakeSixCutAssemblyPosedIn3D();
            SheetAssemblyAsset loaded = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            createdObjects.Add(loaded);

            // CopySerialized goes through the serialized form and keeps object references; JSON drops references to
            // objects that were never saved as assets, which every object in this fixture is.
            EditorUtility.CopySerialized(original, loaded);

            Assert.AreEqual(SliceCount, loaded.parts.Count);
            SheetAssemblyView originalView = original.ViewForFacing(0);
            SheetAssemblyView loadedView = loaded.ViewForFacing(0);
            for (int partIndex = 0; partIndex < SliceCount; partIndex++)
            {
                Assert.AreEqual(original.parts[partIndex].cutAddress, loaded.parts[partIndex].cutAddress);
                Assert.AreSame(original.parts[partIndex].cutout, loaded.parts[partIndex].cutout);
                SheetAssemblyPose expected = originalView.poses[partIndex];
                SheetAssemblyPose actual = loadedView.poses[partIndex];
                Assert.AreEqual(expected.centre, actual.centre, "centre " + partIndex);
                Assert.AreEqual(expected.size, actual.size, "size " + partIndex);
                Assert.AreEqual(expected.depth, actual.depth, 1e-6f, "depth " + partIndex);
                Assert.AreEqual(expected.flipped, actual.flipped, "flipped " + partIndex);
                Assert.AreEqual(expected.rotationDegrees, actual.rotationDegrees, 1e-6f, "rotation " + partIndex);
                Assert.AreEqual(expected.drawing, actual.drawing, "drawing " + partIndex);
                Assert.AreEqual(expected.forward, actual.forward, 1e-6f, "forward " + partIndex);
                Assert.AreEqual(expected.pitchDegrees, actual.pitchDegrees, 1e-6f, "pitch " + partIndex);
                Assert.AreEqual(expected.yawDegrees, actual.yawDegrees, 1e-6f, "yaw " + partIndex);
            }

            List<SheetAssemblyPosedPiece> originalPieces = BuildPiecesAndProblems(original, out List<string> originalProblems);
            List<SheetAssemblyPosedPiece> loadedPieces = BuildPiecesAndProblems(loaded, out List<string> loadedProblems);
            Assert.IsEmpty(originalProblems);
            Assert.IsEmpty(loadedProblems);
            Assert.AreEqual(SliceCount, originalPieces.Count);
            Assert.AreEqual(SliceCount, loadedPieces.Count);
            for (int pieceIndex = 0; pieceIndex < SliceCount; pieceIndex++)
            {
                Assert.AreEqual(originalPieces[pieceIndex].piecePositions.Count, loadedPieces[pieceIndex].piecePositions.Count);
                for (int pointIndex = 0; pointIndex < originalPieces[pieceIndex].piecePositions.Count; pointIndex++)
                {
                    Vector3 expectedPoint = originalPieces[pieceIndex].AssemblyPosition(pointIndex);
                    Vector3 actualPoint = loadedPieces[pieceIndex].AssemblyPosition(pointIndex);
                    Assert.AreEqual(expectedPoint.x, actualPoint.x, 1e-5f);
                    Assert.AreEqual(expectedPoint.y, actualPoint.y, 1e-5f);
                    Assert.AreEqual(expectedPoint.z, actualPoint.z, 1e-5f);
                }
            }
        }

        [Test]
        public void OldAssemblyJsonWithout3DFields_OpensFlat()
        {
            Texture2DArray array = MakeArray();
            FlipbookAsset flipbook = MakeFlipbook(array);
            SheetAssemblyAsset oldAssembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            createdObjects.Add(oldAssembly);
            oldAssembly.SetFacingCount(1);
            oldAssembly.AddPart(flipbook, "Body");
            SheetAssemblyView oldView = oldAssembly.CreateViewForFacing(0, null, false);
            oldView.poses[0] = new SheetAssemblyPose
            {
                depth = -0.004f,
                forward = 0.5f,
                pitchDegrees = 10f,
                yawDegrees = 20f,
            };
            oldAssembly.parts[0].cutAddress = "S0/" + CutName;

            string json = EditorJsonUtility.ToJson(oldAssembly);
            string oldJson = Regex.Replace(json, "\"forward\":[^,}]*,?", string.Empty);
            oldJson = Regex.Replace(oldJson, "\"pitchDegrees\":[^,}]*,?", string.Empty);
            oldJson = Regex.Replace(oldJson, "\"yawDegrees\":[^,}]*,?", string.Empty);
            oldJson = Regex.Replace(oldJson, "\"cutAddress\":\"[^\"]*\",?", string.Empty);
            // The removed entries were the last in their object, so a comma may now precede the closing brace.
            oldJson = Regex.Replace(oldJson, ",\\s*}", "}");
            Assert.IsFalse(oldJson.Contains("\"forward\""));
            Assert.IsFalse(oldJson.Contains("\"pitchDegrees\""));
            Assert.IsFalse(oldJson.Contains("\"yawDegrees\""));
            Assert.IsFalse(oldJson.Contains("\"cutAddress\""));

            SheetAssemblyAsset loaded = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            createdObjects.Add(loaded);
            EditorJsonUtility.FromJsonOverwrite(oldJson, loaded);
            // JSON drops references to objects never saved as assets; put the sheet back so only the 3D fields are under test.
            loaded.parts[0].flipbook = flipbook;

            SheetAssemblyPose loadedPose = loaded.ViewForFacing(0).poses[0];
            Assert.AreEqual(0f, loadedPose.forward);
            Assert.AreEqual(0f, loadedPose.pitchDegrees);
            Assert.AreEqual(0f, loadedPose.yawDegrees);
            Assert.IsFalse(loadedPose.HasThreeDimensionalPose);
            Assert.IsEmpty(loaded.parts[0].cutAddress);
            Assert.IsFalse(loaded.parts[0].UsesCut);

            List<SheetAssemblyPosedPiece> pieces = BuildPiecesAndProblems(loaded, out List<string> problems);
            Assert.IsEmpty(problems);
            Assert.AreEqual(1, pieces.Count);
            Assert.AreEqual(loadedPose.depth, pieces[0].AssemblyPosition(0).z, 1e-6f);
        }

        [Test]
        public void CutPartWhoseSliceIsGone_IsAPartProblemNotSliceZero()
        {
            SheetAssemblyAsset assembly = MakeSixCutAssemblyPosedIn3D();
            lastCutout.generatedSliceNames[2] = "Renamed";

            string firstProblem = assembly.FindFirstProblem();
            Assert.IsNotNull(firstProblem);
            StringAssert.StartsWith("Part '", firstProblem);
            StringAssert.Contains("S2", firstProblem);

            List<SheetAssemblyPosedPiece> pieces = BuildPiecesAndProblems(assembly, out List<string> problems);
            Assert.AreEqual(SliceCount - 1, pieces.Count);
            foreach (SheetAssemblyPosedPiece piece in pieces)
            {
                Assert.AreNotEqual(2, piece.partIndex);
            }

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("Part2", problems[0]);
        }

        [Test]
        public void CutPart_UsesTheCutsSliceAndPivot()
        {
            SheetAssemblyAsset assembly = MakeSixCutAssemblyPosedIn3D();

            List<SheetAssemblyPosedPiece> pieces = BuildPiecesAndProblems(assembly, out List<string> problems);
            Assert.IsEmpty(problems);
            SheetAssemblyPosedPiece cutPiece = null;
            foreach (SheetAssemblyPosedPiece piece in pieces)
            {
                if (piece.partIndex == 3)
                {
                    cutPiece = piece;
                }
            }

            Assert.IsNotNull(cutPiece);
            Assert.AreEqual(3, cutPiece.sliceIndex);
            bool foundPivotRelativeCorner = false;
            foreach (Vector3 piecePosition in cutPiece.piecePositions)
            {
                // The outline corner (2,2) sits 6 px left of the pivot (8,2) and level with it, in units of the 16 px slice.
                if (Mathf.Abs(piecePosition.x - (2f - 8f) / SliceSizePixels) < 1e-5f
                    && Mathf.Abs(piecePosition.y - (2f - 2f) / SliceSizePixels) < 1e-5f
                    && Mathf.Abs(piecePosition.z) < 1e-5f)
                {
                    foundPivotRelativeCorner = true;
                }
            }

            Assert.IsTrue(foundPivotRelativeCorner);
        }
    }
}
