using NUnit.Framework;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class CaravanWorldEdgeGuardTests
    {
        private const float Tolerance = 0.001f;

        private static CaravanSafeLandRect BigWorldRect()
        {
            return CaravanWorldEdgeGuard.SafeLandRect(
                new float2(-550f, -550f), new float2(550f, 550f),
                (byte)(TerrainWorldEdges.South | TerrainWorldEdges.East | TerrainWorldEdges.West),
                (byte)TerrainWorldEdges.North,
                150f, 200f, 30f);
        }

        [Test]
        public void BigWorldRect_IsTheLandInsideTheCoastAndTheRidge()
        {
            CaravanSafeLandRect rect = BigWorldRect();

            Assert.AreEqual(-370f, rect.minimumMetres.x, Tolerance);
            Assert.AreEqual(-370f, rect.minimumMetres.y, Tolerance);
            Assert.AreEqual(370f, rect.maximumMetres.x, Tolerance);
            Assert.AreEqual(320f, rect.maximumMetres.y, Tolerance);
        }

        [Test]
        public void WorldWithNoEdges_KeepsOnlyTheMargin()
        {
            CaravanSafeLandRect rect = CaravanWorldEdgeGuard.SafeLandRect(
                new float2(-550f, -550f), new float2(550f, 550f), 0, 0, 150f, 200f, 30f);

            Assert.AreEqual(-520f, rect.minimumMetres.x, Tolerance);
            Assert.AreEqual(-520f, rect.minimumMetres.y, Tolerance);
            Assert.AreEqual(520f, rect.maximumMetres.x, Tolerance);
            Assert.AreEqual(520f, rect.maximumMetres.y, Tolerance);
        }

        [Test]
        public void Contains_RejectsSeaAndRidge_AcceptsTheMiddle()
        {
            CaravanSafeLandRect rect = BigWorldRect();

            Assert.IsTrue(rect.Contains(new Vector3(0f, 0f, 0f)));
            Assert.IsFalse(rect.Contains(new Vector3(0f, 0f, -500f)));
            Assert.IsFalse(rect.Contains(new Vector3(0f, 0f, 400f)));
            Assert.IsFalse(rect.Contains(new Vector3(500f, 0f, 0f)));
            Assert.IsTrue(rect.Contains(new Vector3(0f, 5f, 300f)));
        }

        [Test]
        public void RoadThatDipsIntoTheSea_IsSplitIntoTwoRuns()
        {
            Vector3[] polyline =
            {
                new Vector3(-300f, 0f, 0f), new Vector3(-200f, 0f, 0f),
                new Vector3(-100f, 0f, -500f), new Vector3(0f, 0f, -500f),
                new Vector3(100f, 0f, 0f), new Vector3(200f, 0f, 0f)
            };
            List<Vector3[]> runs = new List<Vector3[]>();

            CaravanWorldEdgeGuard.AppendRunsInside(polyline, BigWorldRect(), runs);

            Assert.AreEqual(2, runs.Count);
            Assert.AreEqual(2, runs[0].Length);
            Assert.AreEqual(2, runs[1].Length);
            Assert.AreEqual(new Vector3(-300f, 0f, 0f), runs[0][0]);
            Assert.AreEqual(new Vector3(200f, 0f, 0f), runs[1][1]);
        }

        [Test]
        public void LoneInsidePointBetweenOutsidePoints_IsDropped()
        {
            Vector3[] polyline =
            {
                new Vector3(0f, 0f, -500f), new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -500f)
            };
            List<Vector3[]> runs = new List<Vector3[]>();

            CaravanWorldEdgeGuard.AppendRunsInside(polyline, BigWorldRect(), runs);

            Assert.AreEqual(0, runs.Count);
        }

        [Test]
        public void RoadFullyInside_IsKeptWhole()
        {
            Vector3[] polyline =
            {
                new Vector3(-100f, 0f, 0f), new Vector3(0f, 0f, 0f),
                new Vector3(100f, 0f, 0f), new Vector3(200f, 0f, 50f)
            };
            List<Vector3[]> runs = new List<Vector3[]>();

            CaravanWorldEdgeGuard.AppendRunsInside(polyline, BigWorldRect(), runs);

            Assert.AreEqual(1, runs.Count);
            Assert.AreEqual(4, runs[0].Length);
        }

        [Test]
        public void GuardConstants_MatchTheBigWorldBuilder()
        {
            Assert.AreEqual(BigWorldBuilder.CoastFalloffWidthMetres, CaravanWorldEdgeGuard.BigWorldCoastWidthMetres);
            Assert.AreEqual(BigWorldBuilder.RidgeDepthTiles * 100f, CaravanWorldEdgeGuard.BigWorldRidgeDepthMetres);
        }
    }
}
