using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainBiomeLookupTests
    {
        private const int FixedSeed = 20261132;

        private List<TerrainBiome> createdBiomes;

        [SetUp]
        public void CreateThreeBiomes()
        {
            createdBiomes = new List<TerrainBiome>();
            for (int biomeIndex = 0; biomeIndex < 3; biomeIndex++)
            {
                TerrainBiome biome = ScriptableObject.CreateInstance<TerrainBiome>();
                biome.displayName = "Test biome " + biomeIndex;
                createdBiomes.Add(biome);
            }
        }

        [TearDown]
        public void DestroyCreatedBiomes()
        {
            for (int biomeIndex = 0; biomeIndex < createdBiomes.Count; biomeIndex++)
            {
                Object.DestroyImmediate(createdBiomes[biomeIndex]);
            }
            createdBiomes.Clear();
        }

        [Test]
        public void SameSeedAndPointGiveTheSameSample_ThreeBiomesAppearOverFiveByFiveCells_AndAnotherSeedChangesACell()
        {
            Vector2 point = new Vector2(37.5f, -112.25f);
            TerrainBiomeSample first = TerrainBiomeLookup.BiomeAt(createdBiomes, FixedSeed, point);
            TerrainBiomeSample second = TerrainBiomeLookup.BiomeAt(createdBiomes, FixedSeed, point);
            Assert.AreSame(first.biome, second.biome);
            Assert.AreSame(first.neighbourBiome, second.neighbourBiome);
            Assert.AreEqual(first.neighbourWeight01, second.neighbourWeight01);
            Assert.AreEqual(first.metresToBorder, second.metresToBorder);

            HashSet<TerrainBiome> biomesSeen = new HashSet<TerrainBiome>();
            bool anyCellChangedWithOtherSeed = false;
            for (int cellZ = -2; cellZ <= 2; cellZ++)
            {
                for (int cellX = -2; cellX <= 2; cellX++)
                {
                    Vector2Int cell = new Vector2Int(cellX, cellZ);
                    TerrainBiome biome = TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, cell);
                    biomesSeen.Add(biome);
                    if (biome != TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed + 1, cell))
                    {
                        anyCellChangedWithOtherSeed = true;
                    }
                }
            }
            Assert.GreaterOrEqual(biomesSeen.Count, 2);
            Assert.IsTrue(anyCellChangedWithOtherSeed);
        }

        [Test]
        public void CliffTintChangesSoftlyAcrossABiomeBorderAndIsEachBiomesOwnAwayFromIt()
        {
            List<TerrainBiome> twoBiomes = new List<TerrainBiome> { createdBiomes[0], createdBiomes[1] };
            twoBiomes[0].cliffTint = new Color(0.5f, 0.5f, 0.5f);
            twoBiomes[1].cliffTint = new Color(1.5f, 1.5f, 1.5f);

            const float stepMetres = 0.25f;
            float largestStep = 0f;
            bool sawFirstBiomesOwnTint = false;
            bool sawSecondBiomesOwnTint = false;
            for (float worldZ = -200f; worldZ <= 200f; worldZ += 37f)
            {
                float previousTint = TerrainBiomeCliffTint.TintAt(twoBiomes, FixedSeed, new Vector2(-250f, worldZ)).r;
                for (float worldX = -250f + stepMetres; worldX <= 250f; worldX += stepMetres)
                {
                    float tint = TerrainBiomeCliffTint.TintAt(twoBiomes, FixedSeed, new Vector2(worldX, worldZ)).r;
                    largestStep = Mathf.Max(largestStep, Mathf.Abs(tint - previousTint));
                    if (Mathf.Abs(tint - 0.5f) < 0.001f) sawFirstBiomesOwnTint = true;
                    if (Mathf.Abs(tint - 1.5f) < 0.001f) sawSecondBiomesOwnTint = true;
                    previousTint = tint;
                }
            }

            Assert.IsTrue(sawFirstBiomesOwnTint && sawSecondBiomesOwnTint, "both biomes must show their own tint somewhere");
            Assert.Less(largestStep, 0.08f, "the tint jumped between two points 0.25 m apart");
        }

        [Test]
        public void BordersAreLobed_TheStraightCellEdgeIsNotTheBorderEverywhereAlongItsLength()
        {
            Vector2Int leftCell = default;
            Vector2Int rightCell = default;
            bool pairFound = false;
            for (int cellZ = -4; cellZ <= 4 && !pairFound; cellZ++)
            {
                for (int cellX = -4; cellX <= 4 && !pairFound; cellX++)
                {
                    TerrainBiome leftBiome = TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, new Vector2Int(cellX, cellZ));
                    TerrainBiome rightBiome = TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, new Vector2Int(cellX + 1, cellZ));
                    if (leftBiome != rightBiome)
                    {
                        leftCell = new Vector2Int(cellX, cellZ);
                        rightCell = new Vector2Int(cellX + 1, cellZ);
                        pairFound = true;
                    }
                }
            }
            Assert.IsTrue(pairFound, "No two horizontally adjacent cells with different biomes for this seed.");

            TerrainBiome leftCellBiome = TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, leftCell);
            TerrainBiome rightCellBiome = TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, rightCell);
            float edgeX = leftCell.x * TerrainBiomeLookup.BiomeCellMetres + TerrainBiomeLookup.BiomeCellMetres * 0.5f;
            float startZ = leftCell.y * TerrainBiomeLookup.BiomeCellMetres - 40f;

            int samplesOnTheWrongSide = 0;
            for (int sampleIndex = 0; sampleIndex <= 40; sampleIndex++)
            {
                float worldZ = startZ + sampleIndex * 2f;
                TerrainBiomeSample justLeft = TerrainBiomeLookup.BiomeAt(createdBiomes, FixedSeed, new Vector2(edgeX - 1f, worldZ));
                TerrainBiomeSample justRight = TerrainBiomeLookup.BiomeAt(createdBiomes, FixedSeed, new Vector2(edgeX + 1f, worldZ));
                if (justLeft.biome == rightCellBiome || justRight.biome == leftCellBiome)
                {
                    samplesOnTheWrongSide++;
                }
            }
            Assert.Greater(samplesOnTheWrongSide, 0, "The border followed the straight cell edge to within 1 m everywhere.");
        }

        [Test]
        public void BlendIsContinuousAcrossABorder_AndWeightIsZeroBeyondTheBand()
        {
            const float stepMetres = 0.25f;
            bool crossingFound = false;
            bool farPointChecked = false;

            for (int seedOffset = 0; seedOffset < 20 && !crossingFound; seedOffset++)
            {
                int seed = FixedSeed + seedOffset;
                TerrainBiomeSample previous = TerrainBiomeLookup.BiomeAt(createdBiomes, seed, new Vector2(-300f, 0f));
                for (int stepIndex = 1; stepIndex <= 2400 && !crossingFound; stepIndex++)
                {
                    TerrainBiomeSample current = TerrainBiomeLookup.BiomeAt(createdBiomes, seed, new Vector2(-300f + stepIndex * stepMetres, 0f));
                    if (current.metresToBorder > TerrainBiomeLookup.BiomeBlendBandMetres)
                    {
                        Assert.AreEqual(0f, current.neighbourWeight01);
                        Assert.IsNull(current.neighbourBiome);
                        farPointChecked = true;
                    }
                    if (current.biome != previous.biome)
                    {
                        Assert.GreaterOrEqual(previous.neighbourWeight01, 0.45f);
                        Assert.GreaterOrEqual(current.neighbourWeight01, 0.45f);
                        Assert.AreSame(current.biome, previous.neighbourBiome);
                        Assert.AreSame(previous.biome, current.neighbourBiome);
                        crossingFound = true;
                    }
                    previous = current;
                }
            }
            Assert.IsTrue(crossingFound, "No biome crossing found along the test line.");
            Assert.IsTrue(farPointChecked, "No point farther than the blend band from a border was sampled.");
        }
    }
}
