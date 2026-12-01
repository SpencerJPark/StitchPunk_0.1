using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    // World Builder H1-H3: what a handle gesture does once it is let go. The gestures themselves need a hand on the mouse.
    [TestFixture]
    public sealed class TerrainPlateauHandleCommandsTests
    {
        // Far from any world's tiles, so an edit here touches nothing that is loaded.
        private static readonly Vector2 PlateauCentre = new Vector2(9000f, -9000f);

        private GameObject plateauObject;
        private TerrainPlateau plateau;
        private TerrainGeneratedMarker marker;
        private TerrainRamp ramp;
        private IDisposable rebakeSuppression;

        [SetUp]
        public void CreateSquarePlateauWithARampOnItsEastEdge()
        {
            rebakeSuppression = TerrainRebakeGate.Suppress();
            plateauObject = new GameObject("TerrainPlateauHandleCommandsTestsPlateau");
            plateauObject.transform.position = new Vector3(PlateauCentre.x, 0f, PlateauCentre.y);
            plateau = plateauObject.AddComponent<TerrainPlateau>();
            plateau.controlPointsLocal = new List<Vector2>
            {
                new Vector2(-10f, -10f), new Vector2(10f, -10f), new Vector2(10f, 10f), new Vector2(-10f, 10f),
            };
            plateau.heightMetres = 4f;
            marker = plateauObject.AddComponent<TerrainGeneratedMarker>();

            GameObject rampObject = new GameObject("Ramp");
            rampObject.transform.SetParent(plateauObject.transform, false);
            ramp = rampObject.AddComponent<TerrainRamp>();
            ramp.controlEdgeIndex = 1;
            ramp.alongEdge01 = 0.5f;
        }

        [TearDown]
        public void DestroyPlateau()
        {
            if (plateauObject != null) UnityEngine.Object.DestroyImmediate(plateauObject);
            rebakeSuppression.Dispose();
        }

        [Test]
        public void MovingAPointMovesOnlyThatPointAndLocksTheGeneratedPlateau()
        {
            List<float2> before = plateau.ControlPointsWorldInAuthoredOrder();
            Vector2 newPlace = PlateauCentre + new Vector2(16f, 14f);

            Assert.IsTrue(TerrainPlateauHandleCommands.MoveControlPoint(plateau, 2, newPlace));

            List<float2> after = plateau.ControlPointsWorldInAuthoredOrder();
            Assert.AreEqual(before.Count, after.Count);
            Assert.Less(math.distance(after[2], new float2(newPlace.x, newPlace.y)), 0.001f, "the dragged point");
            for (int pointIndex = 0; pointIndex < before.Count; pointIndex++)
                if (pointIndex != 2) Assert.Less(math.distance(after[pointIndex], before[pointIndex]), 0.001f, "point " + pointIndex + " must stay where it was in the world");
            Assert.IsTrue(marker.locked, "a hand edit must survive the next generation");
        }

        [Test]
        public void ARampKeepsItsPlaceOnTheGroundWhenAPointIsAddedBeforeItsEdge()
        {
            float2 rampPlaceBefore = ramp.ToSurfaceInput(0).edgePointWorld;

            // A new point on the south edge shifts every later edge's index by one.
            Assert.IsTrue(TerrainPlateauHandleCommands.InsertControlPoint(plateau, 0, PlateauCentre + new Vector2(0f, -13f)));

            Assert.AreEqual(5, plateau.controlPointsLocal.Count);
            Assert.AreEqual(2, ramp.controlEdgeIndex, "the east edge is now edge 2");
            Assert.Less(math.distance(ramp.ToSurfaceInput(0).edgePointWorld, rampPlaceBefore), 0.01f, "the ramp jumped to another edge");
        }

        [Test]
        public void ATriangleKeepsItsLastThreePoints()
        {
            Assert.IsTrue(TerrainPlateauHandleCommands.RemoveControlPoint(plateau, 3));
            Assert.AreEqual(3, plateau.controlPointsLocal.Count);
            Assert.IsFalse(TerrainPlateauHandleCommands.RemoveControlPoint(plateau, 0), "a plateau needs three points");
            Assert.AreEqual(3, plateau.controlPointsLocal.Count);
        }

        [Test]
        public void AHeightDragNeverTakesAPlateauThroughTheGround()
        {
            TerrainPlateauHandleCommands.SetHeight(plateau, 7.3f);
            Assert.AreEqual(7.3f, plateau.heightMetres, 1e-4f, "free height, no snapping");

            TerrainPlateauHandleCommands.SetHeight(plateau, -5f);
            Assert.AreEqual(TerrainPlateauBrushCommands.SmallestHeightMetres, plateau.heightMetres, 1e-4f, "a raised plateau stops just above the ground");

            plateau.heightMetres = -2f;
            TerrainPlateauHandleCommands.SetHeight(plateau, 3f);
            Assert.AreEqual(-TerrainPlateauBrushCommands.SmallestHeightMetres, plateau.heightMetres, 1e-4f, "a pit stays a pit");
        }
    }
}
