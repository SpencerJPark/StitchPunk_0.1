// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public class CutoutSliceCutsTests
    {
        static void FillBlock(bool[] mask, Vector2Int size, RectInt block)
        {
            for (int pixelY = block.y; pixelY < block.yMax; pixelY++)
            {
                for (int pixelX = block.x; pixelX < block.xMax; pixelX++)
                {
                    mask[pixelY * size.x + pixelX] = true;
                }
            }
        }

        static Vector2 CentreOf(RectInt block)
        {
            return new Vector2(block.x + block.width * 0.5f, block.y + block.height * 0.5f);
        }

        static CutoutCut MakeCut(string sliceName, string cutName, bool isFound)
        {
            return new CutoutCut
            {
                stableId = CutoutCut.NewStableId(),
                name = cutName,
                sliceName = sliceName,
                isFoundByIslandFinder = isFound,
                outlinePixels = new List<Vector2> { new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 4f), new Vector2(0f, 4f) }
            };
        }

        static CutoutCut MakeSquareCut(string sliceName, string cutName, Rect rect, Vector2Int frameSize)
        {
            CutoutCut cut = CutoutCutEditing.MakeRectangleCut(new List<CutoutCut>(), sliceName, rect, frameSize);
            cut.name = cutName;
            return cut;
        }

        [Test]
        public void FindIslands_OnOneSlice_MakesOneNamedCutPerIsland()
        {
            Vector2Int size = new Vector2Int(96, 32);
            bool[] mask = new bool[size.x * size.y];
            RectInt[] blocks = { new RectInt(4, 10, 12, 12), new RectInt(40, 10, 12, 12), new RectInt(76, 10, 12, 12) };
            foreach (RectInt block in blocks)
            {
                FillBlock(mask, size, block);
            }

            List<CutoutCut> cuts = CutoutSliceIslandBuilder.BuildCutsForSlice(mask, size, "Arm", CutoutSliceIslandSettings.Default);

            Assert.AreEqual(3, cuts.Count);
            HashSet<string> stableIds = new HashSet<string>();
            for (int cutIndex = 0; cutIndex < cuts.Count; cutIndex++)
            {
                Assert.AreEqual("Arm_" + (cutIndex + 1), cuts[cutIndex].name);
                Assert.AreEqual("Arm", cuts[cutIndex].sliceName);
                Assert.IsTrue(cuts[cutIndex].isFoundByIslandFinder);
                Assert.IsTrue(CutoutCutEditing.HasValidPointOrder(cuts[cutIndex].outlinePixels));
                stableIds.Add(cuts[cutIndex].stableId);
                for (int blockIndex = 0; blockIndex < blocks.Length; blockIndex++)
                {
                    bool contains = CutoutAlphaTracer.ContainsPoint(cuts[cutIndex].outlinePixels, CentreOf(blocks[blockIndex]));
                    Assert.AreEqual(blockIndex == cutIndex, contains, "cut " + cutIndex + " vs block " + blockIndex);
                }
            }
            Assert.AreEqual(3, stableIds.Count);
        }

        [Test]
        public void ReplaceFoundCutsOfSlice_ReplacesOnlyFoundCutsOfThatSlice()
        {
            CutoutCut oldFoundArm = MakeCut("Arm", "Arm_1", true);
            CutoutCut handDrawnArm = MakeCut("Arm", "Arm_2", false);
            CutoutCut foundLeg = MakeCut("Leg", "Leg_1", true);
            List<CutoutCut> allCuts = new List<CutoutCut> { oldFoundArm, handDrawnArm, foundLeg };
            List<CutoutCut> newCuts = new List<CutoutCut> { MakeCut("Arm", "Arm_1", true), MakeCut("Arm", "Arm_2", true) };

            int removedCount = CutoutSliceIslandBuilder.ReplaceFoundCutsOfSlice(allCuts, "Arm", newCuts);

            Assert.AreEqual(1, removedCount);
            Assert.IsFalse(allCuts.Contains(oldFoundArm));
            Assert.AreSame(handDrawnArm, allCuts[0]);
            Assert.AreSame(foundLeg, allCuts[1]);
            Assert.AreEqual(4, allCuts.Count);
            List<CutoutCut> armCuts = CutoutCutEditing.CutsOfSlice(allCuts, "Arm");
            HashSet<string> armNames = new HashSet<string>();
            foreach (CutoutCut armCut in armCuts)
            {
                Assert.IsTrue(armNames.Add(armCut.name), "duplicate name " + armCut.name);
            }
            Assert.AreEqual("Arm_2", handDrawnArm.name);
        }

        [Test]
        public void SplitByLine_ThroughASquare_KeepsPointOrderAndAreaAndIdentity()
        {
            Vector2Int frameSize = new Vector2Int(40, 40);
            CutoutCut original = MakeSquareCut("Arm", "Hand", new Rect(2f, 2f, 20f, 20f), frameSize);
            string originalStableId = original.stableId;
            float originalArea = PolygonTriangulator.SignedArea(original.outlinePixels);
            List<CutoutCut> allCuts = new List<CutoutCut> { original };

            bool didSplit = CutoutCutEditing.TrySplitByLine(allCuts, original, new Vector2(8f, -5f), new Vector2(8f, 30f), out CutoutCut secondPart, out string failureReason);

            Assert.IsTrue(didSplit, failureReason);
            Assert.IsTrue(CutoutCutEditing.HasValidPointOrder(original.outlinePixels));
            Assert.IsTrue(CutoutCutEditing.HasValidPointOrder(secondPart.outlinePixels));
            float areaSum = PolygonTriangulator.SignedArea(original.outlinePixels) + PolygonTriangulator.SignedArea(secondPart.outlinePixels);
            Assert.AreEqual(originalArea, areaSum, 0.01f);
            Assert.AreEqual(originalStableId, original.stableId);
            Assert.AreEqual("Hand", original.name);
            Assert.AreNotEqual(originalStableId, secondPart.stableId);
            Assert.AreNotEqual(original.name, secondPart.name);
        }

        [Test]
        public void SplitByLine_CrossingAConcaveShapeMoreThanTwice_IsRefusedAndLeavesTheOutlineUntouched()
        {
            CutoutCut uShape = MakeCut("Arm", "Fork", false);
            uShape.outlinePixels = new List<Vector2>
            {
                new Vector2(0f, 0f), new Vector2(30f, 0f), new Vector2(30f, 30f), new Vector2(20f, 30f),
                new Vector2(20f, 10f), new Vector2(10f, 10f), new Vector2(10f, 30f), new Vector2(0f, 30f)
            };
            List<Vector2> outlineBefore = new List<Vector2>(uShape.outlinePixels);

            bool didSplit = CutoutCutEditing.TrySplitByLine(new List<CutoutCut> { uShape }, uShape, new Vector2(-5f, 20f), new Vector2(35f, 20f), out CutoutCut secondPart, out string failureReason);

            Assert.IsFalse(didSplit);
            Assert.IsNull(secondPart);
            Assert.IsNotEmpty(failureReason);
            CollectionAssert.AreEqual(outlineBefore, uShape.outlinePixels);
        }

        [Test]
        public void Merge_OfTwoTouchingSquares_KeepsPointOrderAndCoversBoth()
        {
            Vector2Int frameSize = new Vector2Int(40, 20);
            CutoutCut left = MakeSquareCut("Arm", "Left", new Rect(5f, 5f, 10f, 10f), frameSize);
            CutoutCut right = MakeSquareCut("Arm", "Right", new Rect(15f, 5f, 10f, 10f), frameSize);

            bool didMerge = CutoutCutEditing.TryMerge(left, right, frameSize, 0f, out string failureReason);

            Assert.IsTrue(didMerge, failureReason);
            Assert.IsTrue(CutoutCutEditing.HasValidPointOrder(left.outlinePixels));
            Assert.IsTrue(CutoutAlphaTracer.ContainsPoint(left.outlinePixels, new Vector2(10f, 10f)));
            Assert.IsTrue(CutoutAlphaTracer.ContainsPoint(left.outlinePixels, new Vector2(20f, 10f)));
        }

        static CutoutCut MakeTwoShapeCut(Vector2Int frameSize)
        {
            CutoutCut left = MakeSquareCut("Arm", "Left", new Rect(5f, 5f, 10f, 10f), frameSize);
            CutoutCut right = MakeSquareCut("Arm", "Right", new Rect(25f, 5f, 10f, 10f), frameSize);
            bool didMerge = CutoutCutEditing.TryMerge(left, right, frameSize, 0f, out string failureReason);
            Assert.IsTrue(didMerge, failureReason);
            return left;
        }

        [Test]
        public void Merge_OfTwoSeparatedSquares_MakesOneCutWithTwoShapesAndFillsNothing()
        {
            Vector2Int frameSize = new Vector2Int(40, 20);
            CutoutCut left = MakeSquareCut("Arm", "Left", new Rect(5f, 5f, 10f, 10f), frameSize);
            CutoutCut right = MakeSquareCut("Arm", "Right", new Rect(25f, 5f, 10f, 10f), frameSize);
            float areaBefore = CutoutMeshBuilder.AreaFractionOfQuad(left.outlinePixels, frameSize)
                + CutoutMeshBuilder.AreaFractionOfQuad(right.outlinePixels, frameSize);

            bool didMerge = CutoutCutEditing.TryMerge(left, right, frameSize, 0f, out string failureReason);

            Assert.IsTrue(didMerge, failureReason);
            Assert.AreEqual(2, left.ShapeCount);
            float areaAfter = 0f;
            for (int shapeIndex = 0; shapeIndex < left.ShapeCount; shapeIndex++)
            {
                Assert.IsTrue(CutoutCutEditing.HasValidPointOrder(left.OutlineOfShape(shapeIndex)));
                areaAfter += CutoutMeshBuilder.AreaFractionOfQuad(left.OutlineOfShape(shapeIndex), frameSize);
                Assert.IsFalse(CutoutAlphaTracer.ContainsPoint(left.OutlineOfShape(shapeIndex), new Vector2(20f, 10f)));
            }
            Assert.AreEqual(areaBefore, areaAfter, 1e-4f);
        }

        [Test]
        public void SplitByIslands_OfATwoShapeCut_GivesTwoCutsBack()
        {
            Vector2Int frameSize = new Vector2Int(40, 20);
            CutoutCut left = MakeTwoShapeCut(frameSize);
            bool[] mask = new bool[frameSize.x * frameSize.y];
            FillBlock(mask, frameSize, new RectInt(5, 5, 10, 10));
            FillBlock(mask, frameSize, new RectInt(25, 5, 10, 10));
            List<CutoutCut> allCuts = new List<CutoutCut> { left };

            bool didSplit = CutoutCutEditing.TrySplitByIslands(allCuts, left, mask, frameSize,
                CutoutIslandFinder.DefaultJoinDistancePixels, 0f, out List<CutoutCut> extraParts, out string failureReason);

            Assert.IsTrue(didSplit, failureReason);
            Assert.AreEqual(1, left.ShapeCount);
            Assert.AreEqual(1, extraParts.Count);
            Assert.AreEqual(1, extraParts[0].ShapeCount);
            Assert.AreNotEqual(left.name, extraParts[0].name);
        }

        [Test]
        public void SplitByLine_OfATwoShapeCut_IsRefused()
        {
            Vector2Int frameSize = new Vector2Int(40, 20);
            CutoutCut left = MakeTwoShapeCut(frameSize);

            bool didSplit = CutoutCutEditing.TrySplitByLine(new List<CutoutCut> { left }, left, new Vector2(10f, 0f), new Vector2(10f, 20f),
                out CutoutCut secondPart, out string failureReason);

            Assert.IsFalse(didSplit);
            Assert.IsNull(secondPart);
            Assert.IsNotEmpty(failureReason);
            Assert.AreEqual(2, left.ShapeCount);
        }

        [Test]
        public void MeshOfATwoShapeCut_HasTheSumOfEachShapesTriangles()
        {
            Vector2Int frameSize = new Vector2Int(40, 20);
            CutoutCut eyes = MakeTwoShapeCut(frameSize);
            List<IReadOnlyList<Vector2>> outlines = new List<IReadOnlyList<Vector2>>();
            List<IReadOnlyList<Vector2Int>> innerEdges = new List<IReadOnlyList<Vector2Int>>();
            int expectedTriangleCount = 0;
            for (int shapeIndex = 0; shapeIndex < eyes.ShapeCount; shapeIndex++)
            {
                outlines.Add(eyes.OutlineOfShape(shapeIndex));
                innerEdges.Add(eyes.InnerEdgesOfShape(shapeIndex));
                expectedTriangleCount += eyes.OutlineOfShape(shapeIndex).Count - 2;
            }
            Mesh mesh = new Mesh();
            try
            {
                bool isBuilt = CutoutMeshBuilder.TryBuildShapes(outlines, innerEdges, frameSize, eyes.pivotPixels, 100f,
                    CutoutFacing.NegativeZ, CutoutNormalMode.Flat, 0f, mesh, out string failureReason);

                Assert.IsTrue(isBuilt, failureReason);
                Assert.AreEqual(expectedTriangleCount, mesh.triangles.Length / 3);
                Assert.AreEqual(expectedTriangleCount, eyes.TotalTriangleCount);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void MoveCutsToSlice_RehomesAMissingSliceCutWithAUniqueNameAndKeepsItsOutlineAndId()
        {
            string[] sliceNames = { "Arm", "Leg" };
            CutoutCut armResident = MakeCut("Arm", "Hand", false);
            CutoutCut orphan = MakeCut("OldArm", "Hand", true);
            CutoutCut legCut = MakeCut("Leg", "Foot", false);
            List<CutoutCut> allCuts = new List<CutoutCut> { armResident, orphan, legCut };

            List<CutoutCut> missingBefore = CutoutCutEditing.CutsWithMissingSlice(allCuts, sliceNames);

            Assert.AreEqual(1, missingBefore.Count);
            Assert.AreSame(orphan, missingBefore[0]);
            string stableIdBefore = orphan.stableId;
            List<Vector2> outlineBefore = new List<Vector2>(orphan.outlinePixels);

            int movedCount = CutoutCutEditing.MoveCutsToSlice(allCuts, new List<CutoutCut> { orphan }, "Arm");

            Assert.AreEqual(1, movedCount);
            Assert.AreEqual("Arm", orphan.sliceName);
            Assert.AreEqual("Hand_2", orphan.name);
            Assert.AreEqual(stableIdBefore, orphan.stableId);
            CollectionAssert.AreEqual(outlineBefore, orphan.outlinePixels);
            Assert.IsFalse(orphan.isFoundByIslandFinder);
            Assert.AreEqual(0, CutoutCutEditing.CutsWithMissingSlice(allCuts, sliceNames).Count);
        }

        [Test]
        public void MoveCutsToSlice_WithNoTargetSlice_ChangesNothing()
        {
            CutoutCut orphan = MakeCut("OldArm", "Hand", true);
            List<CutoutCut> allCuts = new List<CutoutCut> { orphan };

            int movedCount = CutoutCutEditing.MoveCutsToSlice(allCuts, new List<CutoutCut> { orphan }, string.Empty);

            Assert.AreEqual(0, movedCount);
            Assert.AreEqual("OldArm", orphan.sliceName);
            Assert.AreEqual("Hand", orphan.name);
        }

        [Test]
        public void Merge_OfCutsOnDifferentSlices_IsRefusedWithAReason()
        {
            Vector2Int frameSize = new Vector2Int(40, 20);
            CutoutCut armCut = MakeSquareCut("Arm", "Hand", new Rect(5f, 5f, 10f, 10f), frameSize);
            CutoutCut legCut = MakeSquareCut("Leg", "Foot", new Rect(15f, 5f, 10f, 10f), frameSize);

            bool didMerge = CutoutCutEditing.TryMerge(armCut, legCut, frameSize, 0f, out string failureReason);

            Assert.IsFalse(didMerge);
            Assert.IsNotEmpty(failureReason);
        }

        [Test]
        public void Rename_ToANameTakenInTheSameSlice_IsRefusedButAcceptedOnAnotherSlice()
        {
            CutoutCut armHand = MakeCut("Arm", "Hand", false);
            CutoutCut armFoot = MakeCut("Arm", "Foot", false);
            CutoutCut legHand = MakeCut("Leg", "Hand", false);
            List<CutoutCut> allCuts = new List<CutoutCut> { armHand, armFoot, legHand };

            bool renamedWithinSlice = CutoutCutEditing.TryRename(allCuts, armFoot, "Hand", out string failureReason);
            bool renamedAcrossSlices = CutoutCutEditing.TryRename(allCuts, legHand, "Foot", out string acrossFailureReason);

            Assert.IsFalse(renamedWithinSlice);
            Assert.IsNotEmpty(failureReason);
            Assert.AreEqual("Foot", armFoot.name);
            Assert.IsTrue(renamedAcrossSlices, acrossFailureReason);
            Assert.AreEqual("Foot", legHand.name);
        }
    }
}
