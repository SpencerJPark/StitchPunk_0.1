using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRailViaductPlannerTests
    {
        private const float DropThresholdMetres = 4f;

        private static float FlatGround(float worldX, float worldZ)
        {
            return 0f;
        }

        private static List<Vector3> BuildDeckAlongX(int pointCount, Func<float, float> deckHeightAtX, float worldZ)
        {
            List<Vector3> deckPoints = new List<Vector3>(pointCount);
            for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
            {
                deckPoints.Add(new Vector3(pointIndex, deckHeightAtX(pointIndex), worldZ));
            }
            return deckPoints;
        }

        [Test]
        public void DeckBelowThreshold_GivesNoSpan()
        {
            List<Vector3> deckPoints = BuildDeckAlongX(201, worldX => 3f, 0f);
            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, FlatGround, DropThresholdMetres, 12f);
            Assert.AreEqual(0, spans.Count);
        }

        [Test]
        public void HighMiddleSection_GivesOneSpanBracketingTheHighPart()
        {
            Func<float, float> deckHeight = worldX =>
            {
                if (worldX < 60f || worldX > 140f) return 0f;
                if (worldX < 70f) return 6f * (worldX - 60f) / 10f;
                if (worldX > 130f) return 6f * (140f - worldX) / 10f;
                return 6f;
            };
            List<Vector3> deckPoints = BuildDeckAlongX(201, deckHeight, 0f);
            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, FlatGround, DropThresholdMetres, 12f);

            Assert.AreEqual(1, spans.Count);
            Assert.GreaterOrEqual(spans[0].startArcMetres, 60f);
            Assert.LessOrEqual(spans[0].startArcMetres, 70f);
            Assert.GreaterOrEqual(spans[0].endArcMetres, 130f);
            Assert.LessOrEqual(spans[0].endArcMetres, 140f);
        }

        [Test]
        public void PierGaps_NeverExceedSpacing_AndEndsSitOnSpanEnds()
        {
            Func<float, float> deckHeight = worldX => (worldX >= 10f && worldX <= 60f) ? 6f : 0f;
            List<Vector3> deckPoints = BuildDeckAlongX(101, deckHeight, 0f);
            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, FlatGround, DropThresholdMetres, 12f);

            Assert.AreEqual(1, spans.Count);
            List<Vector3> piers = spans[0].pierBasePositions;
            Assert.AreEqual(10f, piers[0].x, 0.001f);
            Assert.AreEqual(60f, piers[piers.Count - 1].x, 0.001f);
            for (int pierIndex = 1; pierIndex < piers.Count; pierIndex++)
            {
                Assert.LessOrEqual(Vector3.Distance(piers[pierIndex - 1], piers[pierIndex]), 12.001f);
            }
        }

        [Test]
        public void TwoSeparateHumps_GiveTwoSpans()
        {
            Func<float, float> deckHeight = worldX =>
                ((worldX >= 20f && worldX <= 50f) || (worldX >= 120f && worldX <= 160f)) ? 6f : 0f;
            List<Vector3> deckPoints = BuildDeckAlongX(201, deckHeight, 0f);
            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, FlatGround, DropThresholdMetres, 12f);
            Assert.AreEqual(2, spans.Count);
        }

        [Test]
        public void PierBaseHeights_MatchTheGroundAtTheirPosition()
        {
            Func<float, float, float> slopedGround = (worldX, worldZ) => 0.1f * worldX + 0.05f * worldZ;
            List<Vector3> deckPoints = new List<Vector3>();
            for (int pointIndex = 0; pointIndex <= 100; pointIndex++)
            {
                float worldX = pointIndex;
                float worldZ = 3f + pointIndex * 0.5f;
                float lift = (pointIndex >= 20 && pointIndex <= 70) ? 6f : 0f;
                deckPoints.Add(new Vector3(worldX, slopedGround(worldX, worldZ) + lift, worldZ));
            }

            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, slopedGround, DropThresholdMetres, 12f);

            Assert.AreEqual(1, spans.Count);
            foreach (Vector3 pier in spans[0].pierBasePositions)
            {
                Assert.AreEqual(slopedGround(pier.x, pier.z), pier.y, 0.0001f);
            }
        }

        private static bool[] WaterBetween(int pointCount, float firstWaterX, float lastWaterX)
        {
            bool[] overWater = new bool[pointCount];
            for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
            {
                overWater[pointIndex] = pointIndex >= firstWaterX && pointIndex <= lastWaterX;
            }
            return overWater;
        }

        [Test]
        public void WaterRunOnFlatLine_GivesOneSpanCoveringTheRunPlusThePad()
        {
            List<Vector3> deckPoints = BuildDeckAlongX(201, worldX => 0f, 0f);
            bool[] overWater = WaterBetween(201, 90f, 102f);
            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, FlatGround, DropThresholdMetres, 12f, overWater, 6f);

            Assert.AreEqual(1, spans.Count);
            Assert.AreEqual(84f, spans[0].startArcMetres, 0.001f);
            Assert.AreEqual(108f, spans[0].endArcMetres, 0.001f);
        }

        [Test]
        public void NoWaterAndNoDrop_GivesNoSpan_EvenWithAWaterArray()
        {
            List<Vector3> deckPoints = BuildDeckAlongX(201, worldX => 0f, 0f);
            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, FlatGround, DropThresholdMetres, 12f, new bool[201], 6f);
            Assert.AreEqual(0, spans.Count);
        }

        [Test]
        public void WaterRunTouchingADropSpan_MergesIntoOneSpan()
        {
            Func<float, float> deckHeight = worldX => (worldX >= 40f && worldX <= 80f) ? 6f : 0f;
            List<Vector3> deckPoints = BuildDeckAlongX(201, deckHeight, 0f);
            bool[] overWater = WaterBetween(201, 85f, 100f);
            List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(deckPoints, FlatGround, DropThresholdMetres, 12f, overWater, 6f);

            Assert.AreEqual(1, spans.Count);
            Assert.AreEqual(40f, spans[0].startArcMetres, 0.001f);
            Assert.AreEqual(106f, spans[0].endArcMetres, 0.001f);
        }
    }
}
