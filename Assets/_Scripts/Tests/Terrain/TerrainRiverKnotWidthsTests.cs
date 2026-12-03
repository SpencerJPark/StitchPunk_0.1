using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRiverKnotWidthsTests
    {
        [Test]
        public void EveryKnotReadsItsOwnWidthAndTheBlendStaysBetweenItsTwoKnots()
        {
            List<float> widths = new List<float> { 4f, 12f, 6f };

            Assert.AreEqual(4f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 3, 0f), 0.0001f);
            Assert.AreEqual(12f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 3, 1f), 0.0001f);
            Assert.AreEqual(6f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 3, 2f), 0.0001f);
            Assert.AreEqual(8f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 3, 0.5f), 0.0001f);
            Assert.AreEqual(9f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 3, 1.5f), 0.0001f);
        }

        [Test]
        public void AListOutOfStepWithTheSplineIsStretchedOverItNotReadPastItsEnd()
        {
            List<float> widths = new List<float> { 4f, 12f };

            Assert.AreEqual(4f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 5, 0f), 0.0001f);
            Assert.AreEqual(8f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 5, 2f), 0.0001f);
            Assert.AreEqual(12f, TerrainRiverKnotWidths.WidthAtKnotPosition(widths, 5, 4f), 0.0001f);
        }

        [Test]
        public void AnInsertedKnotTakesTheMiddleWidthAndARemovedKnotTakesOnlyItsOwn()
        {
            List<float> widths = new List<float> { 4f, 12f, 6f };

            TerrainRiverKnotWidths.FollowKnotInserted(widths, 4, 1);
            CollectionAssert.AreEqual(new float[] { 4f, 8f, 12f, 6f }, widths);

            TerrainRiverKnotWidths.FollowKnotRemoved(widths, 3, 2);
            CollectionAssert.AreEqual(new float[] { 4f, 8f, 6f }, widths);

            // Already in step (an undo restored both): a late event must not shift the list a second time.
            TerrainRiverKnotWidths.FollowKnotInserted(widths, 3, 1);
            CollectionAssert.AreEqual(new float[] { 4f, 8f, 6f }, widths);
        }

        [Test]
        public void EdgeLinesFollowTheWidthGivenForEachPoint()
        {
            List<Vector3> centre = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f), new Vector3(20f, 0f, 0f) };
            List<float> halfWidths = new List<float> { 1f, 3f, 5f };
            List<Vector3> left = new List<Vector3>();
            List<Vector3> right = new List<Vector3>();

            TerrainRoadEditing.BuildEdgeLines(centre, halfWidths, left, right);

            Assert.AreEqual(1f, left[0].z, 0.0001f);
            Assert.AreEqual(3f, left[1].z, 0.0001f);
            Assert.AreEqual(-5f, right[2].z, 0.0001f);
        }
    }
}
