using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainFeatureDrapeTests
    {
        [Test]
        public void SlopedGround_EveryDrapedSampleSitsOnTheGround()
        {
            List<Vector3> samples = new List<Vector3> { new Vector3(0f, 9f, 0f), new Vector3(7f, 9f, 3f), new Vector3(12f, 9f, 3f) };

            List<Vector3> draped = TerrainFeatureDrape.DrapePolyline(samples, (x, z) => 0.3f * x, 1f);

            foreach (Vector3 point in draped)
            {
                Assert.AreEqual(0.3f * point.x, point.y, 0.01f);
            }
        }

        [Test]
        public void LongChordIsSubdividedToFollowABump_ShortChordIsNot()
        {
            System.Func<float, float, float> bump = (x, z) => Mathf.Max(0f, 3f - Mathf.Abs(x - 5f) * 1.2f);
            List<Vector3> longChord = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f) };
            List<Vector3> shortChord = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(0.5f, 0f, 0f) };

            List<Vector3> drapedLong = TerrainFeatureDrape.DrapePolyline(longChord, bump, 1f);
            List<Vector3> drapedShort = TerrainFeatureDrape.DrapePolyline(shortChord, bump, 1f);

            Assert.Greater(drapedLong.Count, 2);
            float highest = 0f;
            foreach (Vector3 point in drapedLong)
            {
                highest = Mathf.Max(highest, point.y);
            }
            Assert.AreEqual(3f, highest, 0.01f);
            Assert.AreEqual(2, drapedShort.Count);
        }

        [Test]
        public void ReprojectKnots_WorldYEqualsGroundAndLocalYAbsorbsTheTransformOffset()
        {
            Matrix4x4 localToWorld = Matrix4x4.Translate(new Vector3(0f, 5f, 0f));
            List<Vector3> knots = new List<Vector3> { new Vector3(2f, 0.4f, 3f) };

            TerrainFeatureDrape.ReprojectKnotsToGround(knots, localToWorld, (x, z) => 0f);

            Assert.AreEqual(0f, localToWorld.MultiplyPoint3x4(knots[0]).y, 0.01f);
            Assert.AreEqual(-5f, knots[0].y, 0.01f);
        }
    }
}
