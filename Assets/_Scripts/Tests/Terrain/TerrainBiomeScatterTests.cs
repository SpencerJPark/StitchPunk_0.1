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
    }
}
