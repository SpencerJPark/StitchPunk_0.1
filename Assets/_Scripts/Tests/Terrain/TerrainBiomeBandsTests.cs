using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainBiomeBandsTests
    {
        private const int WorldSeed = 20261132;
        private const float BoundaryTolerance = 1e-5f;

        private readonly List<TerrainBiome> createdBiomes = new List<TerrainBiome>();

        [TearDown]
        public void DestroyCreatedBiomes()
        {
            foreach (TerrainBiome biome in createdBiomes) Object.DestroyImmediate(biome);
            createdBiomes.Clear();
        }

        private static TerrainBiomeBand GroundBand(float upperBound01, TerrainSplatLayer layer)
        {
            return new TerrainBiomeBand { upperBound01 = upperBound01, outcome = TerrainBiomeBandOutcome.GroundLayer, groundLayer = layer };
        }

        private static TerrainBiomeNoiseStack StackOf(float patchSizeMetres, params TerrainBiomeBand[] bands)
        {
            TerrainBiomeNoiseStack stack = new TerrainBiomeNoiseStack();
            stack.shape = TerrainBiomeNoiseShape.Default();
            stack.shape.patchSizeMetres = patchSizeMetres;
            stack.bands = new List<TerrainBiomeBand>(bands);
            return stack;
        }

        private TerrainBiome BiomeWithStack(TerrainBiomeNoiseStack stack)
        {
            TerrainBiome biome = ScriptableObject.CreateInstance<TerrainBiome>();
            createdBiomes.Add(biome);
            biome.noiseStacks = new List<TerrainBiomeNoiseStack> { stack };
            return biome;
        }

        [Test]
        public void BandStripRoundTripsToRulesAndBackToTheSameBoundaries()
        {
            TerrainBiomeNoiseStack stack = StackOf(40f,
                GroundBand(0.2f, TerrainSplatLayer.Dirt),
                GroundBand(0.5f, TerrainSplatLayer.Grass),
                GroundBand(0.8f, TerrainSplatLayer.Forest),
                GroundBand(1f, TerrainSplatLayer.Stone));
            TerrainBiome biome = BiomeWithStack(stack);

            List<TerrainBiomeRule> rules = TerrainBiomeBands.ToGroundRules(biome);

            Assert.AreEqual(4, rules.Count);
            float[] expectedThresholds = { 0f, 0.2f, 0.5f, 0.8f };
            for (int ruleIndex = 0; ruleIndex < rules.Count; ruleIndex++)
                Assert.AreEqual(expectedThresholds[ruleIndex], rules[ruleIndex].noiseThreshold, BoundaryTolerance);

            float[] boundaries = TerrainBiomeBands.BoundariesOf(stack);
            Assert.AreEqual(rules.Count, boundaries.Length);
            for (int ruleIndex = 0; ruleIndex < rules.Count; ruleIndex++)
            {
                float rebuiltUpperBound = ruleIndex + 1 < rules.Count ? rules[ruleIndex + 1].noiseThreshold : 1f;
                Assert.AreEqual(boundaries[ruleIndex], rebuiltUpperBound, BoundaryTolerance);
            }
        }

        [Test]
        public void MeasuredShareOfEachBandMatchesItsWidth()
        {
            // Patches of 25 m (not 40 m): a 400 m area holds only ~16x16 of them, so the sampling error of a patchy
            // field is a few percent and 0.05 is the tightest tolerance it can hold. The equalisation table makes
            // the mean share exact; only the finite-area patch count adds scatter.
            TerrainBiomeNoiseStack stack = StackOf(25f,
                GroundBand(0.3f, TerrainSplatLayer.Dirt),
                GroundBand(0.7f, TerrainSplatLayer.Grass),
                GroundBand(1f, TerrainSplatLayer.Forest));
            float[] expectedShares = { 0.3f, 0.4f, 0.3f };

            float[] measuredShares = TerrainBiomeBands.MeasureShares(stack, WorldSeed, 400f, 2f);

            Assert.AreEqual(3, measuredShares.Length);
            for (int bandIndex = 0; bandIndex < measuredShares.Length; bandIndex++)
                Assert.AreEqual(expectedShares[bandIndex], measuredShares[bandIndex], 0.05f, "band " + bandIndex);
        }

        [Test]
        public void StrongerRuleOutputThroughTheRealRuleSemanticsMatchesBandIndexAt()
        {
            TerrainBiomeNoiseStack stack = StackOf(30f,
                GroundBand(0.25f, TerrainSplatLayer.Dirt),
                GroundBand(0.5f, TerrainSplatLayer.Grass),
                GroundBand(0.75f, TerrainSplatLayer.Forest),
                GroundBand(1f, TerrainSplatLayer.Stone));
            TerrainBiome biome = BiomeWithStack(stack);
            List<TerrainBiomeRule> rules = TerrainBiomeBands.ToGroundRules(biome);
            System.Random random = new System.Random(77);

            for (int pointIndex = 0; pointIndex < 2000; pointIndex++)
            {
                float worldX = (float)(random.NextDouble() * 2000.0 - 1000.0);
                float worldZ = (float)(random.NextDouble() * 2000.0 - 1000.0);

                TerrainSplatLayer layer = TerrainSplatLayer.Dirt;
                foreach (TerrainBiomeRule rule in rules)
                {
                    if (TerrainBiomeBands.Noise01(rule.stackNoise, WorldSeed, worldX, worldZ) * rule.weight >= rule.noiseThreshold)
                        layer = rule.layer;
                }

                float noise01 = TerrainBiomeBands.Noise01(stack.shape, WorldSeed, worldX, worldZ);
                TerrainSplatLayer expectedLayer = stack.bands[TerrainBiomeBands.BandIndexAt(stack, noise01)].groundLayer;
                Assert.AreEqual(expectedLayer, layer, "at " + worldX + ", " + worldZ);
            }
        }

        [Test]
        public void BiomeWithoutNoiseStacksGivesTheSameRulesAsTheGroundMix()
        {
            TerrainBiome biome = ScriptableObject.CreateInstance<TerrainBiome>();
            createdBiomes.Add(biome);
            biome.noiseStacks = new List<TerrainBiomeNoiseStack>();

            List<TerrainBiomeRule> actualRules = TerrainBiomeGroundRules.RulesOf(biome);
            List<TerrainBiomeRule> expectedRules = TerrainBiomeGroundRules.FromMix(biome.groundMix);

            Assert.IsNotEmpty(expectedRules);
            Assert.AreEqual(expectedRules.Count, actualRules.Count);
            for (int ruleIndex = 0; ruleIndex < expectedRules.Count; ruleIndex++)
            {
                Assert.AreEqual(expectedRules[ruleIndex].layer, actualRules[ruleIndex].layer);
                Assert.AreEqual(expectedRules[ruleIndex].noiseFrequency, actualRules[ruleIndex].noiseFrequency);
                Assert.AreEqual(expectedRules[ruleIndex].noiseThreshold, actualRules[ruleIndex].noiseThreshold);
                Assert.AreEqual(expectedRules[ruleIndex].weight, actualRules[ruleIndex].weight);
                Assert.IsFalse(actualRules[ruleIndex].useStackNoise);
            }
        }

        [Test]
        public void RaisedBandsReportOnlyRaisedBandsWithTheirHeightAndNoiseRange()
        {
            TerrainBiomeBand raisedBand = new TerrainBiomeBand
            {
                upperBound01 = 0.7f,
                outcome = TerrainBiomeBandOutcome.RaisedGround,
                raisedHeightMetres = 4f
            };
            TerrainBiome biome = BiomeWithStack(StackOf(40f,
                GroundBand(0.4f, TerrainSplatLayer.Grass),
                raisedBand,
                GroundBand(1f, TerrainSplatLayer.Forest)));

            List<TerrainBiomeBands.RaisedBand> raisedBands = TerrainBiomeBands.RaisedBands(biome);
            List<TerrainBiomeRule> groundRules = TerrainBiomeBands.ToGroundRules(biome);

            Assert.AreEqual(1, raisedBands.Count);
            Assert.AreEqual(0.4f, raisedBands[0].lower01, BoundaryTolerance);
            Assert.AreEqual(0.7f, raisedBands[0].upper01, BoundaryTolerance);
            Assert.AreEqual(4f, raisedBands[0].heightMetres, BoundaryTolerance);
            Assert.AreEqual(2, groundRules.Count);
        }

        [Test]
        public void NoiseIsTheSameForTheSameWorldPositionAndDiffersWithSeed()
        {
            TerrainBiomeNoiseShape shape = TerrainBiomeNoiseShape.Default();
            bool anyValueDiffers = false;

            for (int pointIndex = 0; pointIndex < 50; pointIndex++)
            {
                float worldX = pointIndex * 13.7f - 300f;
                float worldZ = pointIndex * 7.3f + 41f;

                float firstRead = TerrainBiomeBands.Noise01(shape, 20261132, worldX, worldZ);
                float secondRead = TerrainBiomeBands.Noise01(shape, 20261132, worldX, worldZ);
                Assert.AreEqual(firstRead, secondRead);

                float otherSeedRead = TerrainBiomeBands.Noise01(shape, 20261133, worldX, worldZ);
                if (!Mathf.Approximately(firstRead, otherSeedRead)) anyValueDiffers = true;
            }

            Assert.IsTrue(anyValueDiffers, "seeds 20261132 and 20261133 produced identical noise at all 50 points");
        }
    }
}
