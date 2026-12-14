using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainProceduralGeneratorTests
    {
        private const int SamplesPerSide = TerrainTileData.HeightSamplesPerSide;

        private TerrainGenerationProfile profile;

        [SetUp]
        public void CreateProfile()
        {
            profile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
        }

        [TearDown]
        public void DestroyProfile()
        {
            UnityEngine.Object.DestroyImmediate(profile);
        }

        [Test]
        public void AdjacentTilesShareTheirEdgeExactly()
        {
            profile.heightLayers.Clear();
            profile.heightLayers.Add(new TerrainHeightLayer { frequencyPerMetre = 0.013f, amplitudeMetres = 8f, octaves = 4, lacunarity = 2f, gain = 0.5f });
            profile.heightLayers.Add(new TerrainHeightLayer { frequencyPerMetre = 0.071f, amplitudeMetres = 1.5f, octaves = 2, lacunarity = 2.1f, gain = 0.45f });
            profile.mountainCentreWorld = new Vector2(60f, 40f);
            profile.mountainRadiusMetres = 90f;
            profile.mountainHeightMetres = 50f;

            float[] origin = GenerateTile(new Vector2Int(0, 0));
            float[] east = GenerateTile(new Vector2Int(1, 0));
            float[] north = GenerateTile(new Vector2Int(0, 1));

            for (int sampleIndex = 0; sampleIndex < SamplesPerSide; sampleIndex++)
            {
                Assert.AreEqual(origin[sampleIndex * SamplesPerSide + 100], east[sampleIndex * SamplesPerSide + 0]);
                Assert.AreEqual(origin[100 * SamplesPerSide + sampleIndex], north[0 * SamplesPerSide + sampleIndex]);
            }
        }

        [Test]
        public void SameSeedTwice_GivesIdenticalHeightsAndMask()
        {
            float[] firstHeights = GenerateTile(new Vector2Int(2, -1));
            float[] secondHeights = GenerateTile(new Vector2Int(2, -1));
            CollectionAssert.AreEqual(firstHeights, secondHeights);

            Color32[] firstMask = new Color32[64 * 64];
            Color32[] secondMask = new Color32[64 * 64];
            TerrainProceduralGenerator.GenerateBaseMask(profile, new Vector2Int(2, -1), 64, firstMask);
            TerrainProceduralGenerator.GenerateBaseMask(profile, new Vector2Int(2, -1), 64, secondMask);
            CollectionAssert.AreEqual(firstMask, secondMask);

            profile.seed = profile.seed + 7;
            float[] differentSeedHeights = GenerateTile(new Vector2Int(2, -1));
            CollectionAssert.AreNotEqual(firstHeights, differentSeedHeights);
        }

        [Test]
        public void MountainPeakSitsAtItsCentreAtTheConfiguredHeight()
        {
            profile.heightLayers.Clear();
            profile.baseHeightMetres = 0f;
            profile.mountainCentreWorld = new Vector2(20f, 30f);
            profile.mountainRadiusMetres = 60f;
            profile.mountainHeightMetres = 300f;

            Assert.AreEqual(300f, TerrainProceduralGenerator.AnalyticHeightAt(profile, 20f, 30f), 1f);

            float[] heights = GenerateTile(new Vector2Int(0, 0));
            float maximumHeight = float.MinValue;
            for (int sampleIndex = 0; sampleIndex < heights.Length; sampleIndex++)
            {
                maximumHeight = Mathf.Max(maximumHeight, heights[sampleIndex]);
            }
            Assert.AreEqual(300f, maximumHeight, 1f);
            Assert.AreEqual(300f, heights[80 * SamplesPerSide + 70], 1f);
        }

        [Test]
        public void FlatProfile_GivesAFlatTile()
        {
            profile.heightLayers.Clear();
            profile.baseHeightMetres = 2.5f;
            profile.mountainRadiusMetres = 0f;
            // Only the grass-everywhere rule: the default forest rule is noise-driven and would legitimately mix colours on flat ground.
            profile.biomeRules.RemoveRange(1, profile.biomeRules.Count - 1);

            float[] heights = GenerateTile(new Vector2Int(0, 0));
            for (int sampleIndex = 0; sampleIndex < heights.Length; sampleIndex++)
            {
                Assert.AreEqual(2.5f, heights[sampleIndex]);
            }

            Color32[] mask = new Color32[32 * 32];
            TerrainProceduralGenerator.GenerateBaseMask(profile, new Vector2Int(0, 0), 32, mask);
            for (int texelIndex = 1; texelIndex < mask.Length; texelIndex++)
            {
                Assert.AreEqual(mask[0], mask[texelIndex]);
            }
        }

        [Test]
        public void BiomeSlopeRule_PaintsStoneOnASteepMountainFlank()
        {
            profile.heightLayers.Clear();
            profile.baseHeightMetres = 0f;
            profile.mountainCentreWorld = Vector2.zero;
            profile.mountainRadiusMetres = 100f;
            profile.mountainHeightMetres = 100f;

            // Tile (0,0) spans world -50..50, so texel 90 of 100 is near x = 40 and z = 0.5
            Color32[] mask = new Color32[100 * 100];
            TerrainProceduralGenerator.GenerateBaseMask(profile, new Vector2Int(0, 0), 100, mask);
            Assert.AreEqual(TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Stone), mask[50 * 100 + 90]);

            // Tile (2,0) spans world 150..250, texel 50 is near x = 200
            Color32[] flatMask = new Color32[100 * 100];
            TerrainProceduralGenerator.GenerateBaseMask(profile, new Vector2Int(2, 0), 100, flatMask);
            Assert.AreNotEqual(TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Stone), flatMask[50 * 100 + 50]);
        }

        private void MakeFlatNoiselessProfile()
        {
            profile.heightLayers.Clear();
            profile.baseHeightMetres = 0f;
            profile.landLiftMetres = 0f;
            profile.mountainRadiusMetres = 0f;
            profile.flattenBelowMetres = -1000f;
            profile.mountains = new System.Collections.Generic.List<TerrainMountainFeature>();
            profile.flatAreas = new System.Collections.Generic.List<TerrainFlatArea>();
        }

        private float HeightAt(float worldX, float worldZ)
        {
            return TerrainProceduralGenerator.AnalyticHeightAt(profile, worldX, worldZ);
        }

        [Test]
        public void Ridge_RaisesSegmentMidpointByItsHeight_AndNothingBeyondRadius()
        {
            MakeFlatNoiselessProfile();
            float heightWithoutRidge = HeightAt(50f, 0f);
            float farHeightWithoutRidge = HeightAt(50f, 40f);

            profile.mountains.Add(new TerrainMountainFeature
            {
                startWorld = new Vector2(0f, 0f),
                endWorld = new Vector2(100f, 0f),
                radiusMetres = 20f,
                heightMetres = 30f
            });

            Assert.AreEqual(heightWithoutRidge + 30f, HeightAt(50f, 0f), 1e-3f);
            Assert.AreEqual(farHeightWithoutRidge, HeightAt(50f, 40f));
        }

        [Test]
        public void OverlappingPeaks_TakeTheMaximumNotTheSum()
        {
            MakeFlatNoiselessProfile();
            profile.mountains.Add(new TerrainMountainFeature { startWorld = Vector2.zero, endWorld = Vector2.zero, radiusMetres = 50f, heightMetres = 20f });
            profile.mountains.Add(new TerrainMountainFeature { startWorld = Vector2.zero, endWorld = Vector2.zero, radiusMetres = 50f, heightMetres = 35f });

            Assert.AreEqual(35f, HeightAt(0f, 0f), 1e-3f);
        }

        [Test]
        public void FlatArea_PinsHeightInsideFlatRadius_AndLeavesBeyondBlendEndUntouched()
        {
            MakeFlatNoiselessProfile();
            profile.mountains.Add(new TerrainMountainFeature { startWorld = Vector2.zero, endWorld = Vector2.zero, radiusMetres = 80f, heightMetres = 60f });
            float untouchedFar = HeightAt(70f, 0f);
            float untouchedNear = HeightAt(5f, 0f);
            Assert.AreNotEqual(5f, untouchedNear);

            profile.flatAreas.Add(new TerrainFlatArea { centreWorld = Vector2.zero, flatRadiusMetres = 10f, blendEndRadiusMetres = 40f, heightMetres = 5f });

            Assert.AreEqual(5f, HeightAt(5f, 0f));
            Assert.AreEqual(5f, HeightAt(0f, 0f));
            Assert.AreEqual(untouchedFar, HeightAt(70f, 0f));
        }

        [Test]
        public void NullMountainAndFlatAreaLists_DoNotThrow()
        {
            MakeFlatNoiselessProfile();
            profile.mountains = null;
            profile.flatAreas = null;

            Assert.DoesNotThrow(() => HeightAt(12f, 34f));
        }

        private const float BigWorldHalfExtentMetres = 550f;
        private const float RidgeDepthMetres = 200f;

        private static TerrainGenerationProfile CreateBigWorldEdgeProfile()
        {
            TerrainGenerationProfile bigWorldProfile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            bigWorldProfile.seed = 20261206;
            bigWorldProfile.heightLayers.Clear();
            bigWorldProfile.heightLayers.Add(new TerrainHeightLayer { frequencyPerMetre = 0.006f, amplitudeMetres = 7f, octaves = 3, lacunarity = 2f, gain = 0.45f });
            bigWorldProfile.heightLayers.Add(new TerrainHeightLayer { frequencyPerMetre = 0.02f, amplitudeMetres = 1.2f, octaves = 2, lacunarity = 2f, gain = 0.5f });
            bigWorldProfile.mountains = new System.Collections.Generic.List<TerrainMountainFeature>
            {
                new TerrainMountainFeature { startWorld = new Vector2(300f, -500f), endWorld = new Vector2(500f, -300f), radiusMetres = 150f, heightMetres = 40f }
            };
            bigWorldProfile.landMinWorld = new Vector2(-BigWorldHalfExtentMetres, -BigWorldHalfExtentMetres);
            bigWorldProfile.landMaxWorld = new Vector2(BigWorldHalfExtentMetres, BigWorldHalfExtentMetres);
            bigWorldProfile.coastFalloff = new TerrainCoastFalloff
            {
                enabled = true,
                seaLevelMetres = -16f,
                falloffWidthMetres = 150f,
                seaFloorDepthMetres = 8f,
                beachHalfHeightMetres = 1.5f,
                seaOnSouthEdge = true,
                seaOnEastEdge = true,
                seaOnWestEdge = true,
                seaOnNorthEdge = false
            };
            bigWorldProfile.horizonRidge = new TerrainHorizonRidge
            {
                enabled = true,
                edge = TerrainWorldEdgeSide.North,
                heightMetres = 70f,
                depthTiles = 2,
                wallWidthMetres = 40f
            };
            return bigWorldProfile;
        }

        [Test]
        public void CoastFalloff_GroundAlongTheSouthEastAndWestEdgesIsUnderTheSeaAtEverySample()
        {
            TerrainGenerationProfile bigWorldProfile = CreateBigWorldEdgeProfile();
            try
            {
                float seaLevel = bigWorldProfile.coastFalloff.seaLevelMetres;
                float[] insetsMetres = { 0f, 20f };
                for (int insetIndex = 0; insetIndex < insetsMetres.Length; insetIndex++)
                {
                    float inset = insetsMetres[insetIndex];
                    for (float along = -BigWorldHalfExtentMetres; along <= BigWorldHalfExtentMetres; along += 10f)
                    {
                        AssertUnderTheSea(bigWorldProfile, along, -BigWorldHalfExtentMetres + inset, seaLevel);
                    }
                    for (float along = -BigWorldHalfExtentMetres; along <= 350f; along += 10f)
                    {
                        AssertUnderTheSea(bigWorldProfile, BigWorldHalfExtentMetres - inset, along, seaLevel);
                        AssertUnderTheSea(bigWorldProfile, -BigWorldHalfExtentMetres + inset, along, seaLevel);
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bigWorldProfile);
            }
        }

        private static void AssertUnderTheSea(TerrainGenerationProfile bigWorldProfile, float worldX, float worldZ, float seaLevel)
        {
            float height = TerrainProceduralGenerator.AnalyticHeightAt(bigWorldProfile, worldX, worldZ);
            Assert.Less(height, seaLevel, "Ground at (" + worldX + ", " + worldZ + ") is " + height + " m, not under the sea at " + seaLevel + " m");
        }

        [Test]
        public void CoastFalloff_LeavesTheLandInteriorUntouched()
        {
            TerrainGenerationProfile bigWorldProfile = CreateBigWorldEdgeProfile();
            TerrainGenerationProfile plainProfile = CreateBigWorldEdgeProfile();
            try
            {
                plainProfile.coastFalloff.enabled = false;
                plainProfile.horizonRidge.enabled = false;
                for (float worldX = -350f; worldX <= 350f; worldX += 175f)
                {
                    for (float worldZ = -350f; worldZ <= 300f; worldZ += 162.5f)
                    {
                        float expected = TerrainProceduralGenerator.AnalyticHeightAt(plainProfile, worldX, worldZ);
                        float actual = TerrainProceduralGenerator.AnalyticHeightAt(bigWorldProfile, worldX, worldZ);
                        Assert.AreEqual(expected, actual, 1e-4f, "Interior height changed at (" + worldX + ", " + worldZ + ")");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bigWorldProfile);
                UnityEngine.Object.DestroyImmediate(plainProfile);
            }
        }

        [Test]
        public void HorizonRidge_InnerFaceIsSteeperThanTheNavSlopeLimitAtEverySample()
        {
            TerrainGenerationProfile bigWorldProfile = CreateBigWorldEdgeProfile();
            try
            {
                float navSlopeLimit = Mathf.Tan(45f * Mathf.Deg2Rad);
                for (float worldX = -525f; worldX <= 525f; worldX += 25f)
                {
                    float largestSlope = 0f;
                    for (float worldZ = BigWorldHalfExtentMetres - RidgeDepthMetres - 10f; worldZ <= BigWorldHalfExtentMetres; worldZ += 1f)
                    {
                        float heightNorth = TerrainProceduralGenerator.AnalyticHeightAt(bigWorldProfile, worldX, worldZ + 1f);
                        float heightSouth = TerrainProceduralGenerator.AnalyticHeightAt(bigWorldProfile, worldX, worldZ - 1f);
                        largestSlope = Mathf.Max(largestSlope, (heightNorth - heightSouth) / 2f);
                    }
                    Assert.Greater(largestSlope, navSlopeLimit, "Ridge face at x = " + worldX + " only reaches slope " + largestSlope);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bigWorldProfile);
            }
        }

        [Test]
        public void HorizonRidge_CrestStandsWellAboveTheLand()
        {
            TerrainGenerationProfile bigWorldProfile = CreateBigWorldEdgeProfile();
            TerrainGenerationProfile plainProfile = CreateBigWorldEdgeProfile();
            try
            {
                plainProfile.horizonRidge.enabled = false;
                float crestZ = BigWorldHalfExtentMetres - 60f;
                float minimumRise = 0.85f * bigWorldProfile.horizonRidge.heightMetres - 0.01f;
                for (float worldX = -525f; worldX <= 525f; worldX += 25f)
                {
                    float rise = TerrainProceduralGenerator.AnalyticHeightAt(bigWorldProfile, worldX, crestZ)
                        - TerrainProceduralGenerator.AnalyticHeightAt(plainProfile, worldX, crestZ);
                    Assert.GreaterOrEqual(rise, minimumRise, "Crest at x = " + worldX + " only stands " + rise + " m above the land");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bigWorldProfile);
                UnityEngine.Object.DestroyImmediate(plainProfile);
            }
        }

        [Test]
        public void WorldEdge_AdjacentTilesStillShareTheirEdgeExactly()
        {
            TerrainGenerationProfile bigWorldProfile = CreateBigWorldEdgeProfile();
            try
            {
                float[] ridgeSouthTile = GenerateTile(bigWorldProfile, new Vector2Int(5, 4));
                float[] ridgeNorthTile = GenerateTile(bigWorldProfile, new Vector2Int(5, 5));
                float[] coastWestTile = GenerateTile(bigWorldProfile, new Vector2Int(-5, -5));
                float[] coastEastTile = GenerateTile(bigWorldProfile, new Vector2Int(-4, -5));

                for (int sampleIndex = 0; sampleIndex < SamplesPerSide; sampleIndex++)
                {
                    Assert.AreEqual(ridgeSouthTile[100 * SamplesPerSide + sampleIndex], ridgeNorthTile[0 * SamplesPerSide + sampleIndex]);
                    Assert.AreEqual(coastWestTile[sampleIndex * SamplesPerSide + 100], coastEastTile[sampleIndex * SamplesPerSide + 0]);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bigWorldProfile);
            }
        }

        [Test]
        public void WorldEdge_DisabledByDefault_ProfileOutputIsUnchanged()
        {
            Assert.IsFalse(profile.coastFalloff.enabled);
            Assert.IsFalse(profile.horizonRidge.enabled);
            Assert.AreEqual(3.25f, TerrainProceduralGenerator.ApplyCoastFalloff(profile, 540f, -540f, 3.25f));
            Assert.AreEqual(3.25f, TerrainProceduralGenerator.ApplyHorizonRidge(profile, 540f, -540f, 3.25f));
        }

        private static float[] GenerateTile(TerrainGenerationProfile tileProfile, Vector2Int tileCoordinate)
        {
            float[] heights = new float[TerrainTileData.HeightSampleCount];
            TerrainProceduralGenerator.GenerateHeights(tileProfile, tileCoordinate, heights);
            return heights;
        }

        private float[] GenerateTile(Vector2Int tileCoordinate)
        {
            float[] heights = new float[TerrainTileData.HeightSampleCount];
            TerrainProceduralGenerator.GenerateHeights(profile, tileCoordinate, heights);
            return heights;
        }
    }
}
