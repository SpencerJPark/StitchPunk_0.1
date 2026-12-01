using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    // World Builder F5: the plateau brush edits a pond's hollow, and the pond's water follows or goes with it.
    [TestFixture]
    public sealed class TerrainPlateauBrushWaterTests
    {
        // Far from any world's tiles, so a stroke here touches nothing that is loaded.
        private static readonly Vector2 PondCentre = new Vector2(9000f, 9000f);
        private const float PondHalfSizeMetres = 10f;

        private GameObject hollowObject;
        private GameObject waterObject;
        private TerrainPlateau hollow;
        private TerrainWaterBody water;
        private IDisposable rebakeSuppression;

        [SetUp]
        public void CreatePond()
        {
            // Suppressed for the whole test: a stroke must not open or rebuild tiles of whichever world is open in the Editor.
            rebakeSuppression = TerrainRebakeGate.Suppress();
            hollowObject = new GameObject("TerrainPlateauBrushWaterTestsHollow");
            hollowObject.transform.position = new Vector3(PondCentre.x, 0f, PondCentre.y);
            hollow = hollowObject.AddComponent<TerrainPlateau>();
            hollow.controlPointsLocal = new List<Vector2>
            {
                new Vector2(-PondHalfSizeMetres, -PondHalfSizeMetres), new Vector2(PondHalfSizeMetres, -PondHalfSizeMetres),
                new Vector2(PondHalfSizeMetres, PondHalfSizeMetres), new Vector2(-PondHalfSizeMetres, PondHalfSizeMetres),
            };
            hollow.heightMetres = -0.8f;

            waterObject = new GameObject("TerrainPlateauBrushWaterTestsWater");
            water = waterObject.AddComponent<TerrainWaterBody>();
            water.fitsHollow = hollow;
            TerrainPondWaterFitter.Fit(water);
        }

        [TearDown]
        public void DestroyPond()
        {
            if (hollowObject != null) UnityEngine.Object.DestroyImmediate(hollowObject);
            if (waterObject != null) UnityEngine.Object.DestroyImmediate(waterObject);
            rebakeSuppression.Dispose();
        }

        [Test]
        public void CarvingHalfAPondLeavesASmallerHollowWithItsWaterOverIt()
        {
            float areaBefore = AreaOf(hollow.BuildDetailedOutlineWorld());

            // A fat stroke down the pond's east half.
            List<Vector2> dabs = new List<Vector2>();
            for (float alongZ = -14f; alongZ <= 14f; alongZ += 2f) dabs.Add(PondCentre + new Vector2(8f, alongZ));
            TerrainPlateauBrushCommands.ApplyStroke(dabs, 8f, TerrainPlateauStrokeMode.Carve, 0f, null);

            Assert.IsTrue(hollow != null, "half a pond is still a pond");
            Assert.IsTrue(water != null, "its water stays");
            List<float2> outlineAfter = hollow.BuildDetailedOutlineWorld();
            float areaAfter = AreaOf(outlineAfter);
            Assert.Less(areaAfter, areaBefore * 0.75f, "the stroke took a good part of the hollow");
            Assert.Greater(areaAfter, areaBefore * 0.2f);

            TerrainPondWaterFitter.Fit(water);
            foreach (float2 rimPoint in outlineAfter)
            {
                Assert.GreaterOrEqual(rimPoint.x, water.boundsMin.x, "water box must cover the hollow");
                Assert.LessOrEqual(rimPoint.x, water.boundsMax.x, "water box must cover the hollow");
                Assert.GreaterOrEqual(rimPoint.y, water.boundsMin.z, "water box must cover the hollow");
                Assert.LessOrEqual(rimPoint.y, water.boundsMax.z, "water box must cover the hollow");
            }
            // And it shrank with the hollow: the old box reached the east rim.
            Assert.Less(water.boundsMax.x, PondCentre.x + PondHalfSizeMetres, "water box still reaches where the hollow was carved away");
        }

        [Test]
        public void CarvingAWholePondAwayRemovesItsWaterToo()
        {
            List<Vector2> dabs = new List<Vector2> { PondCentre };
            TerrainPlateauBrushCommands.ApplyStroke(dabs, 30f, TerrainPlateauStrokeMode.Carve, 0f, null);

            Assert.IsTrue(hollow == null, "the hollow is gone");
            Assert.IsTrue(water == null, "a pond with no hollow must not leave a sheet of water behind");
        }

        private static float AreaOf(List<float2> outline)
        {
            float doubledArea = 0f;
            for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            {
                float2 current = outline[pointIndex];
                float2 next = outline[(pointIndex + 1) % outline.Count];
                doubledArea += current.x * next.y - next.x * current.y;
            }
            return math.abs(doubledArea) * 0.5f;
        }
    }
}
