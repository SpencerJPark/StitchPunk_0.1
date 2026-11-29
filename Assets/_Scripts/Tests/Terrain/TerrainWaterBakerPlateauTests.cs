using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainWaterBakerPlateauTests
    {
        private const int MaskResolution = 256;
        private const float WaterLevelMetres = 1f;
        private const float PlateauRimWestX = -9.95f;
        private const float DeepBlocksBelowDepthMetres = 5f;

        private TerrainTileData tileData;

        [SetUp]
        public void SetUp()
        {
            tileData = ScriptableObject.CreateInstance<TerrainTileData>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(tileData);
        }

        private byte[] shallowMask;
        private byte[] deepMask;

        // Rim sits 0.05 m west of a 1 m height sample so the ground grid has a full metre of interpolation inside it.
        private void BakeWithPlateauOfHeight(float plateauHeightMetres)
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[]
                    {
                        new float2(PlateauRimWestX, -10f), new float2(10f, -10f), new float2(10f, 10f), new float2(PlateauRimWestX, 10f)
                    },
                    heightMetres = plateauHeightMetres, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                }
            };
            TerrainSurfaceField surfaceField = TerrainSurfaceField.BuildForRect(
                plateaus, new List<TerrainSurfaceRampInput>(), new float2(-50f, -50f), new float2(50f, 50f), 4f);

            int surfaceSamplesPerSide = TerrainTileData.SurfaceSamplesPerSide;
            tileData.surfaceOffsetMetres = new float[surfaceSamplesPerSide * surfaceSamplesPerSide];
            for (int surfaceZ = 0; surfaceZ < surfaceSamplesPerSide; surfaceZ++)
            {
                for (int surfaceX = 0; surfaceX < surfaceSamplesPerSide; surfaceX++)
                {
                    tileData.surfaceOffsetMetres[surfaceZ * surfaceSamplesPerSide + surfaceX] =
                        surfaceField.OffsetAt(new float2(-50f + surfaceX * 0.5f, -50f + surfaceZ * 0.5f));
                }
            }

            int samplesPerSide = TerrainTileData.HeightSamplesPerSide;
            float[] flatTerrain = new float[TerrainTileData.HeightSampleCount];
            float[] noRiverDelta = new float[TerrainTileData.HeightSampleCount];
            float[] coarseGround = new float[TerrainTileData.HeightSampleCount];
            for (int sampleZ = 0; sampleZ < samplesPerSide; sampleZ++)
            {
                for (int sampleX = 0; sampleX < samplesPerSide; sampleX++)
                {
                    coarseGround[sampleZ * samplesPerSide + sampleX] =
                        tileData.surfaceOffsetMetres[sampleZ * 2 * surfaceSamplesPerSide + sampleX * 2];
                }
            }

            TerrainWaterBodyStamp waterBody = new TerrainWaterBodyStamp
            {
                boundsMin = new Vector3(-50f, -50f, -50f),
                boundsMax = new Vector3(50f, 50f, 50f),
                waterLevelMetres = WaterLevelMetres,
                deepBlocksBelowDepthMetres = DeepBlocksBelowDepthMetres
            };
            List<(TerrainWaterBody body, TerrainWaterBodyStamp stamp)> bodies =
                new List<(TerrainWaterBody body, TerrainWaterBodyStamp stamp)> { (null, waterBody) };
            List<TerrainRiverStamp> rivers = new List<TerrainRiverStamp>();

            shallowMask = new byte[MaskResolution * MaskResolution];
            deepMask = new byte[MaskResolution * MaskResolution];
            TerrainWaterBodyBuilder.RasteriseSurfaceMasks(waterBody, Vector2Int.zero, MaskResolution, coarseGround, shallowMask, deepMask);

            TerrainWaterBaker.ReplaceMasksInsidePlateausWithRaisedGroundMasks(
                tileData, Vector2Int.zero, MaskResolution, rivers, bodies, flatTerrain, noRiverDelta, surfaceField, shallowMask, deepMask);
        }

        private static int TexelIndexAt(float worldX, float worldZ)
        {
            float texelSizeMetres = TerrainTileData.TileSizeMetres / MaskResolution;
            int column = Mathf.FloorToInt((worldX + 50f) / texelSizeMetres);
            int row = Mathf.FloorToInt((worldZ + 50f) / texelSizeMetres);
            return row * MaskResolution + column;
        }

        [Test]
        public void PlateauJustAboveWaterHasNoWaterInsideItsRim()
        {
            BakeWithPlateauOfHeight(WaterLevelMetres + 0.1f);

            foreach (float metresInsideRim in new[] { 0.3f, 0.8f })
            {
                int texelIndex = TexelIndexAt(PlateauRimWestX + metresInsideRim, 0f);
                Assert.AreEqual(0, shallowMask[texelIndex], "shallow " + metresInsideRim + " m inside the rim");
                Assert.AreEqual(0, deepMask[texelIndex], "deep " + metresInsideRim + " m inside the rim");
            }
        }

        [Test]
        public void PlateauBelowWaterSurfaceStaysWater()
        {
            BakeWithPlateauOfHeight(WaterLevelMetres - 0.3f);

            foreach (float metresInsideRim in new[] { 0.5f, 10f })
            {
                int texelIndex = TexelIndexAt(PlateauRimWestX + metresInsideRim, 0f);
                Assert.AreNotEqual(0, shallowMask[texelIndex] + deepMask[texelIndex], "water " + metresInsideRim + " m inside the rim");
            }
        }
    }
}
