// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public class SheetAssembly3DMathTests
    {
        [Test]
        public void SnapToStep_RoundsToNearestStep_AndIgnoresNonPositiveStep()
        {
            Assert.AreEqual(0.05f, SheetAssembly3DMath.SnapToStep(0.07f, 0.05f), 1e-6f);
            Assert.AreEqual(-0.1f, SheetAssembly3DMath.SnapToStep(-0.08f, 0.05f), 1e-6f);
            Assert.AreEqual(0.123f, SheetAssembly3DMath.SnapToStep(0.123f, 0f));
        }

        [Test]
        public void TurnAboutAssemblyAxis_RollTurnLandsOnExactDegrees()
        {
            SheetAssembly3DMath.TurnAboutAssemblyAxis(0f, 0f, 30f, Vector3.forward, 15f,
                out float newPitch, out float newYaw, out float newRoll);

            Assert.AreEqual(0f, newPitch, 1e-4f);
            Assert.AreEqual(0f, newYaw, 1e-4f);
            Assert.AreEqual(45f, newRoll, 1e-4f);
        }

        [Test]
        public void TurnAboutAssemblyAxis_AwkwardStart_ComposesTheSameRotation()
        {
            SheetAssembly3DMath.TurnAboutAssemblyAxis(20f, -35f, 50f, Vector3.right, 15f,
                out float newPitch, out float newYaw, out float newRoll);

            Quaternion expected = Quaternion.AngleAxis(15f, Vector3.right) * Quaternion.Euler(20f, -35f, 50f);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(newPitch, newYaw, newRoll), expected), 0.01f);
        }

        [Test]
        public void PivotInAssemblySpace_MatchesPieceMatrixOrigin([Values(false, true)] bool mirroredFacing)
        {
            SheetAssemblyPose pose = new SheetAssemblyPose
            {
                centre = new Vector2(0.7f, 0.2f),
                depth = -0.003f,
                forward = 0.4f,
                yawDegrees = 25f,
                flipped = true,
            };

            Vector3 expected = pose.PieceToAssemblyMatrix(mirroredFacing).MultiplyPoint3x4(Vector3.zero);
            Vector3 actual = SheetAssembly3DMath.PivotInAssemblySpace(pose, mirroredFacing);

            Assert.AreEqual(expected.x, actual.x, 1e-5f);
            Assert.AreEqual(expected.y, actual.y, 1e-5f);
            Assert.AreEqual(expected.z, actual.z, 1e-5f);
        }

        [Test]
        public void PickNearestPiece_PicksNearerPiece_InEitherListOrder_AndMissesEmptySpace()
        {
            Matrix4x4 worldToCamera = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) *
                Matrix4x4.TRS(new Vector3(0f, 0f, -5f), Quaternion.identity, Vector3.one).inverse;
            Matrix4x4 worldToClip = Matrix4x4.Perspective(60f, 1f, 0.1f, 100f) * worldToCamera;
            Vector2 viewportSize = new Vector2(200f, 200f);

            SheetAssemblyPosedPiece near = BuildUnitSquarePiece(Matrix4x4.Translate(new Vector3(0f, 0f, -1f)));
            SheetAssemblyPosedPiece far = BuildUnitSquarePiece(Matrix4x4.Translate(new Vector3(0.4f, 0f, 0f)));
            List<SheetAssemblyPosedPiece> nearFirst = new List<SheetAssemblyPosedPiece> { near, far };
            List<SheetAssemblyPosedPiece> farFirst = new List<SheetAssemblyPosedPiece> { far, near };

            Vector2 centre = new Vector2(100f, 100f);
            Assert.AreEqual(0, SheetAssembly3DMath.PickNearestPiece(nearFirst, worldToClip, viewportSize, centre));
            Assert.AreEqual(1, SheetAssembly3DMath.PickNearestPiece(farFirst, worldToClip, viewportSize, centre));

            Assert.AreEqual(-1, SheetAssembly3DMath.PickNearestPiece(nearFirst, worldToClip, viewportSize, new Vector2(2f, 2f)));

            Assert.IsTrue(SheetAssembly3DMath.TryProjectToViewport(worldToClip, viewportSize, new Vector3(0.85f, 0f, 0f),
                out Vector2 onlyFarCovers, out float unusedDepth));
            Assert.AreEqual(1, SheetAssembly3DMath.PickNearestPiece(nearFirst, worldToClip, viewportSize, onlyFarCovers));
            Assert.AreEqual(0, SheetAssembly3DMath.PickNearestPiece(farFirst, worldToClip, viewportSize, onlyFarCovers));
        }

        private static SheetAssemblyPosedPiece BuildUnitSquarePiece(Matrix4x4 pieceToAssembly)
        {
            SheetAssemblyPosedPiece piece = new SheetAssemblyPosedPiece();
            piece.piecePositions.Add(new Vector3(-0.5f, -0.5f, 0f));
            piece.piecePositions.Add(new Vector3(0.5f, -0.5f, 0f));
            piece.piecePositions.Add(new Vector3(0.5f, 0.5f, 0f));
            piece.piecePositions.Add(new Vector3(-0.5f, 0.5f, 0f));
            piece.triangles.AddRange(new int[] { 0, 1, 2, 0, 2, 3 });
            piece.pieceToAssembly = pieceToAssembly;
            return piece;
        }
    }
}
