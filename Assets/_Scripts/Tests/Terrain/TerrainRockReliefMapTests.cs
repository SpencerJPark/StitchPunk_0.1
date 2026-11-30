using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRockReliefMapTests
    {
        private const string MapLoadedMessage = "RockRelief_HeightLow.png failed to load, so every sample below would be meaningless";

        private static readonly float[] AlongWallDistancesMetres = { 0f, 0.37f, 1.9f, 5.3f, 9.1f, 13.77f };

        [Test]
        public void ZoneBoundariesAreContinuous()
        {
            Assert.IsTrue(TerrainRockReliefMap.IsLoaded, MapLoadedMessage);

            const float probeOffsetMetres = 0.001f;
            float[] wallHeightsMetres = { 6f, 1f };

            foreach (float wallHeightMetres in wallHeightsMetres)
            {
                float zoneDepthMetres = TerrainRockReliefMap.ZoneDepthMetres(wallHeightMetres);
                float[] boundaryHeightsAboveFoot = { wallHeightMetres - zoneDepthMetres, zoneDepthMetres };

                foreach (float boundaryHeightAboveFoot in boundaryHeightsAboveFoot)
                {
                    foreach (float alongMetres in AlongWallDistancesMetres)
                    {
                        float belowBoundary = TerrainRockReliefMap.SampleProtrusionMetres(
                            alongMetres, boundaryHeightAboveFoot - probeOffsetMetres, wallHeightMetres);
                        float aboveBoundary = TerrainRockReliefMap.SampleProtrusionMetres(
                            alongMetres, boundaryHeightAboveFoot + probeOffsetMetres, wallHeightMetres);

                        Assert.Less(Mathf.Abs(aboveBoundary - belowBoundary), 0.01f,
                            "Jump across boundary at " + boundaryHeightAboveFoot + " m, wall " + wallHeightMetres + " m, along " + alongMetres + " m");
                    }
                }

                foreach (float alongMetres in AlongWallDistancesMetres)
                {
                    float nearFoot = TerrainRockReliefMap.SampleProtrusionMetres(alongMetres, probeOffsetMetres, wallHeightMetres);
                    float nearTop = TerrainRockReliefMap.SampleProtrusionMetres(alongMetres, wallHeightMetres - probeOffsetMetres, wallHeightMetres);

                    Assert.IsFalse(float.IsNaN(nearFoot), "NaN near foot, wall " + wallHeightMetres + " m");
                    Assert.IsFalse(float.IsNaN(nearTop), "NaN near top, wall " + wallHeightMetres + " m");
                    Assert.That(nearFoot, Is.InRange(0f, 1.2f));
                    Assert.That(nearTop, Is.InRange(0f, 1.2f));
                }
            }
        }

        [Test]
        public void AlongWallWrapsAtTheMapLength()
        {
            Assert.IsTrue(TerrainRockReliefMap.IsLoaded, MapLoadedMessage);

            float[] wallHeightsMetres = { 1f, 3f, 6f, 9f };

            foreach (float wallHeightMetres in wallHeightsMetres)
            {
                float uScale = TerrainRockReliefMap.UScaleForWallHeight(wallHeightMetres);
                float wrapLengthMetres = TerrainRockReliefMap.MapLengthMetres * uScale;
                float[] heightsAboveFoot = { 0.3f, wallHeightMetres * 0.5f, wallHeightMetres - 0.3f };

                foreach (float heightAboveFoot in heightsAboveFoot)
                {
                    float atOrigin = TerrainRockReliefMap.SampleProtrusionMetres(0f, heightAboveFoot, wallHeightMetres);
                    float oneMapForward = TerrainRockReliefMap.SampleProtrusionMetres(wrapLengthMetres, heightAboveFoot, wallHeightMetres);
                    float oneMapBackward = TerrainRockReliefMap.SampleProtrusionMetres(-wrapLengthMetres, heightAboveFoot, wallHeightMetres);

                    Assert.AreEqual(atOrigin, oneMapForward, 1e-4f, "Forward wrap, wall " + wallHeightMetres + " m, height " + heightAboveFoot);
                    Assert.AreEqual(atOrigin, oneMapBackward, 1e-4f, "Backward wrap, wall " + wallHeightMetres + " m, height " + heightAboveFoot);
                }
            }
        }

        [Test]
        public void LowWallAmplitudeIsCapped()
        {
            Assert.IsTrue(TerrainRockReliefMap.IsLoaded, MapLoadedMessage);

            const float lowWallHeightMetres = 0.4f;
            const int alongSampleCount = 64;
            const int heightSampleCount = 9;

            float wrapLengthMetres = TerrainRockReliefMap.MapLengthMetres * TerrainRockReliefMap.UScaleForWallHeight(lowWallHeightMetres);
            float largestProtrusionMetres = 0f;

            for (int alongIndex = 0; alongIndex < alongSampleCount; alongIndex++)
            {
                float alongMetres = wrapLengthMetres * alongIndex / (alongSampleCount - 1);
                for (int heightIndex = 0; heightIndex < heightSampleCount; heightIndex++)
                {
                    float heightAboveFoot = lowWallHeightMetres * heightIndex / (heightSampleCount - 1);
                    float protrusionMetres = TerrainRockReliefMap.SampleProtrusionMetres(alongMetres, heightAboveFoot, lowWallHeightMetres);
                    largestProtrusionMetres = Mathf.Max(largestProtrusionMetres, protrusionMetres);
                }
            }

            Assert.LessOrEqual(largestProtrusionMetres, 0.22f + 1e-3f);

            float meanBottomRowMetres = TerrainRockReliefMap.MeanBottomRowProtrusionMetres(6f);
            // Rule: the foot flare's mean reach is a real toe (at least 0.3 m on a 6 m wall) but never beyond the map amplitude; round 27's convex map measures about 0.83 x amplitude.
            Assert.That(meanBottomRowMetres, Is.InRange(0.3f, TerrainRockReliefMap.AmplitudeMetres(6f)));
        }
    }
}
