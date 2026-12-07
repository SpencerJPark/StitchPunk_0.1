using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRailConstraintsTests
    {
        private const float MaxGradePercent = 2.5f;
        private const float MinRadiusMetres = 80f;

        private static List<Vector3> SamplePolylineEveryMetre(Vector3[] corners)
        {
            List<Vector3> samples = new List<Vector3>();
            samples.Add(corners[0]);
            for (int cornerIndex = 1; cornerIndex < corners.Length; cornerIndex++)
            {
                Vector3 from = corners[cornerIndex - 1];
                Vector3 to = corners[cornerIndex];
                int steps = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(from, to)));
                for (int step = 1; step <= steps; step++)
                {
                    samples.Add(Vector3.Lerp(from, to, step / (float)steps));
                }
            }
            return samples;
        }

        private static List<Vector3> SampleQuarterCircle(float radiusMetres)
        {
            List<Vector3> samples = new List<Vector3>();
            int steps = Mathf.RoundToInt(radiusMetres * Mathf.PI * 0.5f);
            for (int step = 0; step <= steps; step++)
            {
                float angle = step / (float)steps * Mathf.PI * 0.5f;
                samples.Add(new Vector3(radiusMetres * Mathf.Sin(angle), 0f, radiusMetres * (1f - Mathf.Cos(angle))));
            }
            return samples;
        }

        private static List<TerrainRailWallLoop> SquarePlateauFrom100To200(float heightMetres)
        {
            TerrainRailWallLoop loop = new TerrainRailWallLoop();
            loop.heightMetres = heightMetres;
            loop.outlineWorldXZ = new Vector2[] { new Vector2(100.5f, -50f), new Vector2(200f, -50f), new Vector2(200f, 50f), new Vector2(100.5f, 50f) };
            return new List<TerrainRailWallLoop> { loop };
        }

        [Test]
        public void RailRunningIntoPlateauWall_ReportsTheCliffAndSplitsTheCarve()
        {
            Vector3[] deck = SamplePolylineEveryMetre(new Vector3[] { Vector3.zero, new Vector3(150f, 0f, 0f) }).ToArray();
            List<TerrainRailWallLoop> loops = SquarePlateauFrom100To200(6f);

            List<TerrainRailViolation> violations = TerrainRailConstraints.FindWallCrossings(deck, loops);
            Assert.AreEqual(1, violations.Count);
            Assert.AreEqual(TerrainRailViolationKind.CliffWall, violations[0].kind);
            Assert.AreEqual(100f, violations[0].startArcMetres, 1.5f);
            Assert.AreEqual(6f, violations[0].worstValue, 0.001f);
            StringAssert.Contains("cliff 6.0 m high", TerrainRailConstraints.Describe(violations[0], MaxGradePercent, MinRadiusMetres));

            List<Vector3[]> runs = TerrainRailConstraints.SplitPointsAtWalls(deck, loops);
            Assert.AreEqual(2, runs.Count);
            Assert.AreEqual(100f, runs[0][runs[0].Length - 1].x, 0.01f);
            Assert.AreEqual(101f, runs[1][0].x, 0.01f);
        }

        [Test]
        public void WallCrossingInsideABridgedSpan_IsNotReported()
        {
            Vector3[] deck = SamplePolylineEveryMetre(new Vector3[] { Vector3.zero, new Vector3(150f, 0f, 0f) }).ToArray();
            TerrainViaductSpan span = new TerrainViaductSpan { startArcMetres = 90f, endArcMetres = 115f };
            List<TerrainViaductSpan> spans = new List<TerrainViaductSpan> { span };
            Assert.AreEqual(0, TerrainRailConstraints.FindWallCrossings(deck, SquarePlateauFrom100To200(6f), spans).Count);
            Assert.AreEqual(0, TerrainRailConstraints.FindWallCrossings(deck, SquarePlateauFrom100To200(-0.4f)).Count);
        }

        [Test]
        public void RailBesideThePlateau_HasNoWallCrossing()
        {
            Vector3[] deck = SamplePolylineEveryMetre(new Vector3[] { new Vector3(0f, 0f, 80f), new Vector3(150f, 0f, 80f) }).ToArray();
            Assert.AreEqual(0, TerrainRailConstraints.FindWallCrossings(deck, SquarePlateauFrom100To200(6f)).Count);
        }

        [Test]
        public void StraightFlatLine_HasNoViolations()
        {
            List<Vector3> points = SamplePolylineEveryMetre(new Vector3[] { Vector3.zero, new Vector3(200f, 0f, 0f) });
            Assert.AreEqual(0, TerrainRailConstraints.Check(points, MaxGradePercent, MinRadiusMetres).Count);
        }

        [Test]
        public void Hump_ReportsOneSteepViolationOverTheRamp()
        {
            List<Vector3> points = SamplePolylineEveryMetre(new Vector3[]
            {
                Vector3.zero, new Vector3(100f, 0f, 0f), new Vector3(140f, 4f, 0f), new Vector3(240f, 4f, 0f)
            });
            List<TerrainRailViolation> violations = TerrainRailConstraints.Check(points, MaxGradePercent, MinRadiusMetres);
            Assert.AreEqual(1, violations.Count);
            Assert.AreEqual(TerrainRailViolationKind.TooSteep, violations[0].kind);
            Assert.AreEqual(100f, violations[0].startArcMetres, 2f);
            Assert.AreEqual(40f, violations[0].lengthMetres, 3f);
            Assert.AreEqual(10f, violations[0].worstValue, 0.5f);
        }

        [Test]
        public void FivePercentGrade_IsSteepButTwoPercentIsNot()
        {
            List<Vector3> steep = SamplePolylineEveryMetre(new Vector3[] { Vector3.zero, new Vector3(100f, 5f, 0f) });
            List<Vector3> gentle = SamplePolylineEveryMetre(new Vector3[] { Vector3.zero, new Vector3(100f, 2f, 0f) });
            Assert.AreEqual(1, TerrainRailConstraints.Check(steep, MaxGradePercent, MinRadiusMetres).Count);
            Assert.AreEqual(0, TerrainRailConstraints.Check(gentle, MaxGradePercent, MinRadiusMetres).Count);
        }

        [Test]
        public void TightArc_ReportsTooTightWithSmallestRadius()
        {
            List<TerrainRailViolation> violations = TerrainRailConstraints.Check(SampleQuarterCircle(40f), MaxGradePercent, MinRadiusMetres);
            Assert.AreEqual(1, violations.Count);
            Assert.AreEqual(TerrainRailViolationKind.TooTight, violations[0].kind);
            Assert.AreEqual(40f, violations[0].worstValue, 4f);
        }

        [Test]
        public void WideArc_ReportsNothing()
        {
            Assert.AreEqual(0, TerrainRailConstraints.Check(SampleQuarterCircle(120f), MaxGradePercent, MinRadiusMetres).Count);
        }

        [Test]
        public void StraightLine_NeverReportsTooTight()
        {
            List<Vector3> points = SamplePolylineEveryMetre(new Vector3[] { Vector3.zero, new Vector3(60f, 0f, 90f) });
            foreach (TerrainRailViolation violation in TerrainRailConstraints.Check(points, 100f, MinRadiusMetres))
            {
                Assert.AreNotEqual(TerrainRailViolationKind.TooTight, violation.kind);
            }
        }

        [Test]
        public void Describe_SteepViolationNamesBothGrades()
        {
            TerrainRailViolation violation = new TerrainRailViolation
            {
                kind = TerrainRailViolationKind.TooSteep,
                startArcMetres = 120f,
                lengthMetres = 40f,
                worstValue = 4.2f
            };
            string text = TerrainRailConstraints.Describe(violation, 2.5f, MinRadiusMetres);
            StringAssert.Contains("4.2%", text);
            StringAssert.Contains("2.5%", text);
        }
    }
}
