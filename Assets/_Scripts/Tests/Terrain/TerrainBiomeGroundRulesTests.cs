using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainBiomeGroundRulesTests
    {
        private const float AreaMetres = 600f;
        private const float SampleStepMetres = 1.5f;
        private const float ShareTolerance = 0.05f;

        [Test]
        public void GroundMixRules_PaintEachLayerWithinFivePercentOfTheRequestedShare()
        {
            TerrainBiomeGroundMix mix = new TerrainBiomeGroundMix
            {
                grassShare01 = 0.5f,
                forestShare01 = 0.2f,
                stoneShare01 = 0.05f,
                special1Share01 = 0.15f,
                patchSizeMetres = 30f
            };
            List<TerrainBiomeRule> rules = TerrainBiomeGroundRules.FromMix(mix);

            int[] layerCounts = new int[5];
            int totalSamples = 0;
            for (float worldZ = 0f; worldZ < AreaMetres; worldZ += SampleStepMetres)
            {
                for (float worldX = 0f; worldX < AreaMetres; worldX += SampleStepMetres)
                {
                    layerCounts[(int)LayerAtIgnoringHeightAndSlope(rules, worldX, worldZ)]++;
                    totalSamples++;
                }
            }

            Assert.AreEqual(0.10f, layerCounts[(int)TerrainSplatLayer.Dirt] / (float)totalSamples, ShareTolerance, "dirt");
            Assert.AreEqual(0.50f, layerCounts[(int)TerrainSplatLayer.Grass] / (float)totalSamples, ShareTolerance, "grass");
            Assert.AreEqual(0.20f, layerCounts[(int)TerrainSplatLayer.Forest] / (float)totalSamples, ShareTolerance, "forest");
            Assert.AreEqual(0.05f, layerCounts[(int)TerrainSplatLayer.Stone] / (float)totalSamples, ShareTolerance, "stone");
            Assert.AreEqual(0.15f, layerCounts[(int)TerrainSplatLayer.Special1] / (float)totalSamples, ShareTolerance, "special1");
        }

        [Test]
        public void GroundMixRules_KeepEveryShareWhenTheGroundIsLaidAsAPatchworkOfStrips()
        {
            TerrainBiomeGroundMix mix = new TerrainBiomeGroundMix
            {
                grassShare01 = 0.4f,
                forestShare01 = 0.1f,
                special1Share01 = 0.4f,
                patchSizeMetres = 30f,
                special1FieldWidthMetres = 12f
            };
            List<TerrainBiomeRule> rules = TerrainBiomeGroundRules.FromMix(mix);

            int[] layerCounts = new int[5];
            int totalSamples = 0;
            for (float worldZ = 0f; worldZ < AreaMetres; worldZ += SampleStepMetres)
            {
                for (float worldX = 0f; worldX < AreaMetres; worldX += SampleStepMetres)
                {
                    layerCounts[(int)LayerAtIgnoringHeightAndSlope(rules, worldX, worldZ)]++;
                    totalSamples++;
                }
            }

            Assert.AreEqual(0.10f, layerCounts[(int)TerrainSplatLayer.Dirt] / (float)totalSamples, ShareTolerance, "dirt");
            Assert.AreEqual(0.40f, layerCounts[(int)TerrainSplatLayer.Grass] / (float)totalSamples, ShareTolerance, "grass");
            Assert.AreEqual(0.10f, layerCounts[(int)TerrainSplatLayer.Forest] / (float)totalSamples, ShareTolerance, "forest");
            Assert.AreEqual(0.40f, layerCounts[(int)TerrainSplatLayer.Special1] / (float)totalSamples, ShareTolerance, "special1");
        }

        [Test]
        public void PatchworkNeighbouringStripsInAParcelAreRarelyTheSameCrop()
        {
            const float stripWidthMetres = 12f;
            TerrainBiomeGroundMix mix = new TerrainBiomeGroundMix
            {
                grassShare01 = 0.42f,
                forestShare01 = 0.08f,
                special1Share01 = 0.4f,
                patchSizeMetres = 30f,
                special1FieldWidthMetres = stripWidthMetres
            };
            List<TerrainBiomeRule> rules = TerrainBiomeGroundRules.FromMix(mix);
            int sameCropPairs = 0;
            int totalPairs = 0;
            float2 seedOffset = new float2(0f, 0f);
            for (float worldZ = 3f; worldZ < AreaMetres; worldZ += 9f)
            {
                for (float worldX = 3f; worldX < AreaMetres; worldX += 9f)
                {
                    float2 here = new float2(worldX, worldZ);
                    FieldParcelSample parcel = TerrainFieldPattern.Sample(here, stripWidthMetres, seedOffset);
                    float2 acrossDirection = new float2(-math.sin(parcel.directionRadians), math.cos(parcel.directionRadians));
                    float2 next = here + acrossDirection * stripWidthMetres;
                    FieldParcelSample nextParcel = TerrainFieldPattern.Sample(next, stripWidthMetres, seedOffset);
                    if (nextParcel.parcelId != parcel.parcelId) continue;
                    if (LayerAtIgnoringHeightAndSlope(rules, here.x, here.y) == LayerAtIgnoringHeightAndSlope(rules, next.x, next.y)) sameCropPairs++;
                    totalPairs++;
                }
            }

            Assert.Greater(totalPairs, 200);
            Assert.Less(sameCropPairs / (float)totalPairs, 0.12f);
        }

        [Test]
        public void RulesOf_UsesExactRulesWhenPresentAndTheGroundMixWhenTheListIsEmpty()
        {
            TerrainBiome biome = ScriptableObject.CreateInstance<TerrainBiome>();
            try
            {
                biome.groundMix = new TerrainBiomeGroundMix { grassShare01 = 0.4f, patchSizeMetres = 20f };
                biome.exactGroundRules = new List<TerrainBiomeRule>
                {
                    new TerrainBiomeRule { layer = TerrainSplatLayer.Stone, noiseThreshold = 0.77f, weight = 1f }
                };

                List<TerrainBiomeRule> exactResult = TerrainBiomeGroundRules.RulesOf(biome);
                Assert.AreEqual(1, exactResult.Count);
                Assert.AreEqual(TerrainSplatLayer.Stone, exactResult[0].layer);
                Assert.AreEqual(0.77f, exactResult[0].noiseThreshold);

                biome.exactGroundRules.Clear();
                List<TerrainBiomeRule> mixResult = TerrainBiomeGroundRules.RulesOf(biome);
                List<TerrainBiomeRule> expectedFromMix = TerrainBiomeGroundRules.FromMix(biome.groundMix);
                Assert.AreEqual(expectedFromMix.Count, mixResult.Count);
                Assert.Greater(mixResult.Count, 0);
                Assert.AreEqual(expectedFromMix[0].layer, mixResult[0].layer);
                Assert.AreEqual(expectedFromMix[0].noiseThreshold, mixResult[0].noiseThreshold);
            }
            finally
            {
                Object.DestroyImmediate(biome);
            }
        }

        // Mirrors TerrainProceduralGenerator.BiomeLayerAt without warp, rotation, height or slope.
        private static TerrainSplatLayer LayerAtIgnoringHeightAndSlope(List<TerrainBiomeRule> rules, float worldX, float worldZ)
        {
            float2 seedOffset = new float2(0f, 0f);
            TerrainSplatLayer chosenLayer = TerrainSplatLayer.Dirt;
            for (int ruleIndex = 0; ruleIndex < rules.Count; ruleIndex++)
            {
                TerrainBiomeRule rule = rules[ruleIndex];
                if (rule.fieldWidthMetres > 0f)
                {
                    float fieldValue01 = TerrainFieldPattern.FieldValue01(new float2(worldX, worldZ), rule.fieldWidthMetres, seedOffset);
                    if (fieldValue01 * rule.weight >= rule.noiseThreshold)
                        chosenLayer = rule.layer;
                    continue;
                }
                float2 ruleNoisePosition = new float2(worldX, worldZ) * rule.noiseFrequency + seedOffset + new float2(ruleIndex * 17.3f, 0f);
                float ruleNoise01 = noise.snoise(ruleNoisePosition) * 0.5f + 0.5f;
                if (ruleNoise01 * rule.weight >= rule.noiseThreshold)
                    chosenLayer = rule.layer;
            }
            return chosenLayer;
        }
    }
}
