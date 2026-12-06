using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRailStampMathTests
    {
        private static Vector3[] BuildLineAlongX(float startX, float endX, float z, float height)
        {
            List<Vector3> points = new List<Vector3>();
            for (float x = startX; x <= endX + 0.001f; x += 1f)
            {
                points.Add(new Vector3(x, height, z));
            }
            return points.ToArray();
        }

        private static Vector3[] BuildLineAlongZ(float x, float startZ, float endZ, float height)
        {
            List<Vector3> points = new List<Vector3>();
            for (float z = startZ; z <= endZ + 0.001f; z += 1f)
            {
                points.Add(new Vector3(x, height, z));
            }
            return points.ToArray();
        }

        private static TerrainViaductSpan MakeSpan(float startArcMetres, float endArcMetres)
        {
            return new TerrainViaductSpan
            {
                startArcMetres = startArcMetres,
                endArcMetres = endArcMetres,
                pierBasePositions = new List<Vector3>()
            };
        }

        [Test]
        public void Split_OneSpan_GivesTwoRunsMeetingSpanEdges()
        {
            Vector3[] points = BuildLineAlongX(0f, 100f, 0f, 0f);
            List<Vector3[]> runs = TerrainRailStampMath.SplitPointsOutsideSpans(
                points, new List<TerrainViaductSpan> { MakeSpan(30f, 50f) });

            Assert.AreEqual(2, runs.Count);
            Assert.AreEqual(30f, runs[0][runs[0].Length - 1].x, 0.001f);
            Assert.AreEqual(50f, runs[1][0].x, 0.001f);
            foreach (Vector3[] run in runs)
            {
                foreach (Vector3 point in run)
                {
                    Assert.IsFalse(point.x > 30.001f && point.x < 49.999f);
                }
            }
        }

        [Test]
        public void Split_NoSpans_ReturnsSameArrayInstance()
        {
            Vector3[] points = BuildLineAlongX(0f, 10f, 0f, 0f);
            List<Vector3[]> runs = TerrainRailStampMath.SplitPointsOutsideSpans(points, new List<TerrainViaductSpan>());

            Assert.AreEqual(1, runs.Count);
            Assert.AreSame(points, runs[0]);
        }

        [Test]
        public void Split_SpanCoveringWholeLine_ReturnsNoRuns()
        {
            Vector3[] points = BuildLineAlongX(0f, 100f, 0f, 0f);
            List<Vector3[]> runs = TerrainRailStampMath.SplitPointsOutsideSpans(
                points, new List<TerrainViaductSpan> { MakeSpan(0f, 100f) });

            Assert.AreEqual(0, runs.Count);
        }

        [Test]
        public void Split_SinglePointRun_IsDropped()
        {
            Vector3[] points = BuildLineAlongX(0f, 100f, 0f, 0f);
            List<Vector3[]> runs = TerrainRailStampMath.SplitPointsOutsideSpans(
                points, new List<TerrainViaductSpan> { MakeSpan(0.5f, 98.5f) });

            Assert.AreEqual(1, runs.Count);
            Assert.AreEqual(99f, runs[0][0].x, 0.001f);
            Assert.AreEqual(2, runs[0].Length);
        }

        [Test]
        public void Crossings_RoadAcrossRail_GivesOneCrossingAtRailHeight()
        {
            Vector3[] rail = BuildLineAlongX(0f, 40f, 0f, 5f);
            Vector3[] road = BuildLineAlongZ(20f, -10f, 10f, 0f);
            List<Vector3> crossings = TerrainRailStampMath.FindLevelCrossings(rail, road, 2f);

            Assert.AreEqual(1, crossings.Count);
            Assert.AreEqual(20f, crossings[0].x, 0.001f);
            Assert.AreEqual(5f, crossings[0].y, 0.001f);
        }

        [Test]
        public void Crossings_RoadBesideRail_GivesNone()
        {
            Vector3[] rail = BuildLineAlongX(0f, 40f, 0f, 5f);
            Vector3[] road = BuildLineAlongX(0f, 40f, 3f, 0f);

            Assert.AreEqual(0, TerrainRailStampMath.FindLevelCrossings(rail, road, 2f).Count);
        }

        [Test]
        public void Crossings_NearbyPassesMerge_DistantPassesStaySeparate()
        {
            Vector3[] rail = BuildLineAlongX(0f, 60f, 0f, 5f);
            List<Vector3> roadPoints = new List<Vector3>();
            roadPoints.AddRange(BuildLineAlongZ(20f, -3f, 3f, 0f));
            roadPoints.AddRange(BuildLineAlongZ(22f, -3f, 3f, 0f));
            Assert.AreEqual(1, TerrainRailStampMath.FindLevelCrossings(rail, roadPoints.ToArray(), 2f).Count);

            roadPoints.Clear();
            roadPoints.AddRange(BuildLineAlongZ(10f, -3f, 3f, 0f));
            roadPoints.AddRange(BuildLineAlongZ(40f, -3f, 3f, 0f));
            Assert.AreEqual(2, TerrainRailStampMath.FindLevelCrossings(rail, roadPoints.ToArray(), 2f).Count);
        }

        [Test]
        public void Flatten_PointInsideBedTakesRailHeight_FarPointKeepsOwn()
        {
            Vector3[] road =
            {
                new Vector3(1f, 0f, 0f),
                new Vector3(5f, 2f, 0f)
            };
            TerrainRailStampMath.FlattenRoadPointsToRailGrade(road, new List<Vector3> { new Vector3(0f, 7f, 0f) }, 2f);

            Assert.AreEqual(7f, road[0].y, 0.001f);
            Assert.AreEqual(2f, road[1].y, 0.001f);
        }
    }
}
