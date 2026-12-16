// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public class SheetAssemblyPieceGeometryTests
    {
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

        private SheetAssemblyAsset MakeOneFacingAssemblyWithOnePart(SheetAssemblyPose pose)
        {
            Texture2DArray array = new Texture2DArray(4, 4, 2, TextureFormat.RGBA32, false);
            FlipbookAsset flipbook = ScriptableObject.CreateInstance<FlipbookAsset>();
            flipbook.texture = array;
            SheetAssemblyAsset assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            createdObjects.Add(array);
            createdObjects.Add(flipbook);
            createdObjects.Add(assembly);

            assembly.SetFacingCount(2);
            assembly.AddPart(flipbook, "Body");
            SheetAssemblyView frontView = assembly.CreateViewForFacing(0, null, false);
            frontView.poses[0] = pose;
            assembly.SetFacingToMirrorOf(1, 0);
            return assembly;
        }

        private static List<SheetAssemblyPosedPiece> BuildPieces(SheetAssemblyAsset assembly, int facingIndex)
        {
            List<SheetAssemblyPosedPiece> pieces = new List<SheetAssemblyPosedPiece>();
            List<string> problems = new List<string>();
            SheetAssemblyPieceBuilder.BuildPosedPieces(assembly, facingIndex, pieces, problems);
            Assert.IsEmpty(problems);
            Assert.AreEqual(1, pieces.Count);
            return pieces;
        }

        [Test]
        public void FlatPose_PlacesTheSquareWhereThe2DCanvasDraws()
        {
            SheetAssemblyPose pose = new SheetAssemblyPose
            {
                centre = new Vector2(1f, 2f),
                size = new Vector2(2f, 4f),
                depth = -0.003f,
                rotationDegrees = 90f,
            };
            SheetAssemblyPosedPiece piece = BuildPieces(MakeOneFacingAssemblyWithOnePart(pose), 0)[0];

            Assert.IsFalse(pose.HasThreeDimensionalPose);
            Assert.AreEqual(4, piece.piecePositions.Count);
            // Unit square corner (0,0) is piece (-0.5,-0.5): scaled to (-1,-2), turned 90° anticlockwise to (2,-1), moved by the centre.
            Vector3 firstCorner = piece.AssemblyPosition(0);
            Assert.AreEqual(3f, firstCorner.x, 1e-4f);
            Assert.AreEqual(1f, firstCorner.y, 1e-4f);
            Assert.AreEqual(-0.003f, firstCorner.z, 1e-6f);
        }

        [Test]
        public void ForwardMovesTowardTheViewerOnTopOfDrawOrderDepth()
        {
            SheetAssemblyPose pose = new SheetAssemblyPose { depth = -0.002f, forward = 0.5f };
            SheetAssemblyPosedPiece piece = BuildPieces(MakeOneFacingAssemblyWithOnePart(pose), 0)[0];

            Assert.IsTrue(pose.HasThreeDimensionalPose);
            Assert.AreEqual(-0.502f, piece.AssemblyPosition(0).z, 1e-5f);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void EveryTriangleFacesTheViewer_InTheOwnAndTheMirroredFacing(int facingIndex)
        {
            SheetAssemblyPose pose = new SheetAssemblyPose { centre = new Vector2(0.7f, 0f), yawDegrees = 30f, pitchDegrees = -20f, flipped = true };
            SheetAssemblyPosedPiece piece = BuildPieces(MakeOneFacingAssemblyWithOnePart(pose), facingIndex)[0];

            Vector3 frontNormal = piece.AssemblyNormal;
            Assert.Less(frontNormal.z, 0f, "the piece still faces the front camera");
            for (int triangleStart = 0; triangleStart < piece.triangles.Count; triangleStart += 3)
            {
                Vector3 firstCorner = piece.AssemblyPosition(piece.triangles[triangleStart]);
                Vector3 secondCorner = piece.AssemblyPosition(piece.triangles[triangleStart + 1]);
                Vector3 thirdCorner = piece.AssemblyPosition(piece.triangles[triangleStart + 2]);
                // Unity's front face is clockwise from the viewer, which makes this cross product point at the viewer.
                Vector3 windingNormal = Vector3.Cross(secondCorner - firstCorner, thirdCorner - firstCorner);
                Assert.Greater(Vector3.Dot(windingNormal, frontNormal), 0f, "triangle at " + triangleStart);
            }
        }

        [Test]
        public void MirroredFacing_MirrorsPositionsInX()
        {
            SheetAssemblyPose pose = new SheetAssemblyPose { centre = new Vector2(0.7f, 0.2f), yawDegrees = 25f };
            SheetAssemblyAsset assembly = MakeOneFacingAssemblyWithOnePart(pose);
            SheetAssemblyPosedPiece ownPiece = BuildPieces(assembly, 0)[0];
            SheetAssemblyPosedPiece mirroredPiece = BuildPieces(assembly, 1)[0];

            for (int pointIndex = 0; pointIndex < ownPiece.piecePositions.Count; pointIndex++)
            {
                Vector3 ownPoint = ownPiece.AssemblyPosition(pointIndex);
                Vector3 mirroredPoint = mirroredPiece.AssemblyPosition(pointIndex);
                Assert.AreEqual(-ownPoint.x, mirroredPoint.x, 1e-4f);
                Assert.AreEqual(ownPoint.y, mirroredPoint.y, 1e-4f);
                Assert.AreEqual(ownPoint.z, mirroredPoint.z, 1e-4f);
            }
        }

        [Test]
        public void ChoosingACut_LeavesTheArtWhereItWas()
        {
            SheetAssemblyPose pose = new SheetAssemblyPose
            {
                centre = new Vector2(1f, 2f), size = new Vector2(2f, 4f), rotationDegrees = 30f, pitchDegrees = 20f, yawDegrees = 15f,
                flipped = true
            };
            SheetAssemblyAsset assembly = MakeOneFacingAssemblyWithOnePart(pose);
            SheetAssemblyPosedPiece wholeSlice = BuildPieces(assembly, 0)[0];

            CutoutAsset cutout = ScriptableObject.CreateInstance<CutoutAsset>();
            createdObjects.Add(cutout);
            cutout.flipbook = wholeSlice.array;
            cutout.generatedSliceNames = new List<string> { "First", "Second" };
            cutout.arrayMode = CutoutArrayMode.Cuts;
            cutout.cuts.Add(new CutoutCut
            {
                name = "Square",
                sliceName = "First",
                outlinePixels = new List<Vector2> { new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 4f), new Vector2(0f, 4f) },
                pivotPixels = new Vector2(2f, 0f)
            });
            SheetAssemblyCutPartEditing.SetPartShapeInPlace(assembly, 0, cutout, "First/Square");
            SheetAssemblyPosedPiece cut = BuildPieces(assembly, 0)[0];

            Assert.AreEqual(new Vector3(-0.5f, 0f, 0f), cut.piecePositions[0], "the cut turns about its own pivot");
            for (int pointIndex = 0; pointIndex < 4; pointIndex++)
            {
                Assert.AreEqual(wholeSlice.sliceUvs[pointIndex], cut.sliceUvs[pointIndex]);
                Assert.Less(Vector3.Distance(wholeSlice.AssemblyPosition(pointIndex), cut.AssemblyPosition(pointIndex)), 1e-4f);
            }
        }
    }
}
