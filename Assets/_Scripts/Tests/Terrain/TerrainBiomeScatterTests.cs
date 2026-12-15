using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainBiomeScatterTests
    {
        private sealed class AllGrassSampler : ITerrainScatterSampler
        {
            public float HeightAt(float worldX, float worldZ)
            {
                return 5f;
            }

            public Vector3 NormalAt(float worldX, float worldZ)
            {
                return Vector3.up;
            }

            public bool TryGetBiome(float worldX, float worldZ, out float dirt, out float grass, out float forest, out float stone)
            {
                dirt = 0f;
                grass = 1f;
                forest = 0f;
                stone = 0f;
                return true;
            }
        }

        private sealed class SlopingGrassSampler : ITerrainScatterSampler
        {
            public float HeightAt(float worldX, float worldZ)
            {
                return 4f + worldX * 0.02f;
            }

            public Vector3 NormalAt(float worldX, float worldZ)
            {
                return Vector3.up;
            }

            public bool TryGetBiome(float worldX, float worldZ, out float dirt, out float grass, out float forest, out float stone)
            {
                dirt = 0f;
                grass = 1f;
                forest = 0f;
                stone = 0f;
                return true;
            }
        }

        private static void SetCoast(TerrainGenerationProfile profile, bool enabled, float seaLevelMetres)
        {
            TerrainCoastFalloff coast = profile.coastFalloff;
            coast.enabled = enabled;
            coast.seaLevelMetres = seaLevelMetres;
            profile.coastFalloff = coast;
        }

        [Test]
        public void SpawnableDensityPerHectareYieldsThatManyPlacementsOnOneHectare()
        {
            GameObject standIn = new GameObject("Stand-in");
            TerrainScatterSet set = null;
            try
            {
                TerrainBiomeSpawnable spawnable = new TerrainBiomeSpawnable
                {
                    prefab = standIn,
                    densityPerHectare = 60f,
                    minSpacingMetres = 2f,
                    allowedLayers = new TerrainSplatLayer[] { TerrainSplatLayer.Grass },
                    clusterStrength01 = 0f
                };
                set = TerrainBiomeScatter.ScatterSetFromSpawnables(new List<TerrainBiomeSpawnable> { spawnable });
                List<TerrainScatterRule> rules = TerrainScatterGenerator.RulesFrom(set);
                List<TerrainScatterPlacement> placements = TerrainScatterPlanner.Plan(rules, new AllGrassSampler(), new Rect(0f, 0f, 100f, 100f), 7, new List<TerrainScatterObstacle>());

                Assert.That(placements.Count, Is.InRange(48, 72));
            }
            finally
            {
                if (set != null)
                {
                    Object.DestroyImmediate(set);
                }
                Object.DestroyImmediate(standIn);
            }
        }

        [Test]
        public void AllowedLayersBecomeRuleWeights()
        {
            GameObject standIn = new GameObject("Stand-in");
            TerrainScatterSet forestOnlySet = null;
            TerrainScatterSet anyGroundSet = null;
            try
            {
                TerrainBiomeSpawnable forestOnly = new TerrainBiomeSpawnable
                {
                    prefab = standIn,
                    densityPerHectare = 10f,
                    allowedLayers = new TerrainSplatLayer[] { TerrainSplatLayer.Forest }
                };
                TerrainBiomeSpawnable anyGround = new TerrainBiomeSpawnable
                {
                    prefab = standIn,
                    densityPerHectare = 10f,
                    allowedLayers = new TerrainSplatLayer[0]
                };
                forestOnlySet = TerrainBiomeScatter.ScatterSetFromSpawnables(new List<TerrainBiomeSpawnable> { forestOnly });
                anyGroundSet = TerrainBiomeScatter.ScatterSetFromSpawnables(new List<TerrainBiomeSpawnable> { anyGround });

                TerrainScatterRuleData forestRule = forestOnlySet.rules[0];
                Assert.AreEqual(1f, forestRule.onForest);
                Assert.AreEqual(0f, forestRule.onDirt);
                Assert.AreEqual(0f, forestRule.onGrass);
                Assert.AreEqual(0f, forestRule.onStone);

                TerrainScatterRuleData anyRule = anyGroundSet.rules[0];
                Assert.AreEqual(1f, anyRule.onDirt);
                Assert.AreEqual(1f, anyRule.onGrass);
                Assert.AreEqual(1f, anyRule.onForest);
                Assert.AreEqual(1f, anyRule.onStone);
            }
            finally
            {
                if (forestOnlySet != null)
                {
                    Object.DestroyImmediate(forestOnlySet);
                }
                if (anyGroundSet != null)
                {
                    Object.DestroyImmediate(anyGroundSet);
                }
                Object.DestroyImmediate(standIn);
            }
        }

        [Test]
        public void SeaFilter_RejectsAPointBelowSeaLevelAndKeepsOneAbove()
        {
            TerrainGenerationProfile profile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            try
            {
                SetCoast(profile, true, 5f);
                ITerrainScatterSampler filtered = TerrainBiomeScatter.WithSeaFilter(new SlopingGrassSampler(), profile);
                float dirt;
                float grass;
                float forest;
                float stone;
                Assert.IsFalse(filtered.TryGetBiome(10f, 50f, out dirt, out grass, out forest, out stone));
                Assert.AreEqual(0f, grass);
                Assert.IsTrue(filtered.TryGetBiome(90f, 50f, out dirt, out grass, out forest, out stone));
                Assert.AreEqual(1f, grass);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void SeaFilter_WithoutCoastReturnsTheSamplerUntouched()
        {
            TerrainGenerationProfile profile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            try
            {
                SetCoast(profile, false, 5f);
                SlopingGrassSampler inner = new SlopingGrassSampler();
                ITerrainScatterSampler result = TerrainBiomeScatter.WithSeaFilter(inner, profile);
                Assert.AreSame(inner, result);
                float dirt;
                float grass;
                float forest;
                float stone;
                Assert.IsTrue(result.TryGetBiome(10f, 50f, out dirt, out grass, out forest, out stone));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void SeaFilter_PlannerPlantsNothingBelowSeaLevel()
        {
            GameObject standIn = new GameObject("Stand-in");
            TerrainGenerationProfile profile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            TerrainScatterSet set = null;
            try
            {
                SetCoast(profile, true, 5f);
                TerrainBiomeSpawnable spawnable = new TerrainBiomeSpawnable
                {
                    prefab = standIn,
                    densityPerHectare = 60f,
                    minSpacingMetres = 2f,
                    allowedLayers = new TerrainSplatLayer[] { TerrainSplatLayer.Grass },
                    clusterStrength01 = 0f
                };
                set = TerrainBiomeScatter.ScatterSetFromSpawnables(new List<TerrainBiomeSpawnable> { spawnable });
                List<TerrainScatterRule> rules = TerrainScatterGenerator.RulesFrom(set);
                ITerrainScatterSampler filtered = TerrainBiomeScatter.WithSeaFilter(new SlopingGrassSampler(), profile);
                List<TerrainScatterPlacement> placements = TerrainScatterPlanner.Plan(rules, filtered, new Rect(0f, 0f, 100f, 100f), 7, new List<TerrainScatterObstacle>());

                Assert.Greater(placements.Count, 0);
                foreach (TerrainScatterPlacement placement in placements)
                {
                    Assert.GreaterOrEqual(placement.position.x, 51.4f, "planted below sea level at x=" + placement.position.x);
                }
            }
            finally
            {
                if (set != null)
                {
                    UnityEngine.Object.DestroyImmediate(set);
                }
                UnityEngine.Object.DestroyImmediate(profile);
                UnityEngine.Object.DestroyImmediate(standIn);
            }
        }
    }
}
