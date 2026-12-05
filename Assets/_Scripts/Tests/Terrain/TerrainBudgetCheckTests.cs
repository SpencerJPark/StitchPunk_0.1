using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainBudgetCheckTests
    {
        private TerrainPlatformProfile[] tierPresets;

        [SetUp]
        public void CreateAllTierPresets()
        {
            tierPresets = TerrainBudgetCheck.CreateAllTierPresets();
        }

        [TearDown]
        public void DestroyAllTierPresets()
        {
            for (int presetIndex = 0; presetIndex < tierPresets.Length; presetIndex++)
                Object.DestroyImmediate(tierPresets[presetIndex]);
        }

        private static TerrainBudgetInput BuildTinyTile()
        {
            TerrainBudgetInput input = new TerrainBudgetInput();
            input.tileCoordinate = new Vector2Int(2, -1);
            input.decalCount = 10;
            input.propCount = 10;
            input.ribbonVertexCount = 100;
            input.groundVertexCount = 1000;
            input.maskResolution = 128;
            input.diskMegabytes = 0.5f;
            return input;
        }

        private static int CountFindingsForTier(List<TerrainBudgetFinding> findings, TerrainPlatformTier tier)
        {
            int count = 0;
            for (int findingIndex = 0; findingIndex < findings.Count; findingIndex++)
            {
                if (findings[findingIndex].tier == tier)
                    count++;
            }
            return count;
        }

        [Test]
        public void GroundVerticesOverSwitchLimitOnlyProducesOneSwitchFinding()
        {
            TerrainBudgetInput input = BuildTinyTile();
            input.groundVertexCount = 41200;

            List<TerrainBudgetFinding> findings = TerrainBudgetCheck.FindOverBudget(in input, tierPresets);

            Assert.AreEqual(1, findings.Count);
            Assert.AreEqual(TerrainPlatformTier.Switch, findings[0].tier);
            Assert.AreEqual("ground vertices", findings[0].what);
            Assert.AreEqual(41200f, findings[0].actual);
            Assert.AreEqual(30000f, findings[0].limit);
            Assert.AreEqual("Tile (2, -1): 41,200 ground vertices. Switch allows 30,000.", findings[0].plainMessage);
        }

        [Test]
        public void GroundVerticesOverSwitchAndDeckLimitsSkipsPc()
        {
            TerrainBudgetInput input = BuildTinyTile();
            input.groundVertexCount = 50000;

            List<TerrainBudgetFinding> findings = TerrainBudgetCheck.FindOverBudget(in input, tierPresets);

            Assert.AreEqual(1, CountFindingsForTier(findings, TerrainPlatformTier.Switch));
            Assert.AreEqual(1, CountFindingsForTier(findings, TerrainPlatformTier.SteamDeck));
            Assert.AreEqual(0, CountFindingsForTier(findings, TerrainPlatformTier.PC));
        }

        [Test]
        public void EverythingUnderEveryLimitProducesNoFindings()
        {
            TerrainBudgetInput input = BuildTinyTile();

            List<TerrainBudgetFinding> findings = TerrainBudgetCheck.FindOverBudget(in input, tierPresets);

            Assert.AreEqual(0, findings.Count);
        }

        [Test]
        public void EachOfTheSixLimitsProducesExactlyOneSwitchFinding()
        {
            string[] expectedWhat =
            {
                "decals and props", "interactable props", "ribbon vertices",
                "ground vertices", "disk megabytes", "mask resolution"
            };
            for (int limitIndex = 0; limitIndex < expectedWhat.Length; limitIndex++)
            {
                TerrainBudgetInput input = BuildTinyTile();
                switch (limitIndex)
                {
                    case 0: input.decalCount = 401; break;
                    case 1: input.propCount = 151; break;
                    case 2: input.ribbonVertexCount = 3001; break;
                    case 3: input.groundVertexCount = 30001; break;
                    case 4: input.diskMegabytes = 1.1f; break;
                    default: input.maskResolution = 257; break;
                }

                List<TerrainBudgetFinding> findings = TerrainBudgetCheck.FindOverBudget(in input, tierPresets);

                Assert.AreEqual(1, CountFindingsForTier(findings, TerrainPlatformTier.Switch), expectedWhat[limitIndex]);
                for (int findingIndex = 0; findingIndex < findings.Count; findingIndex++)
                {
                    if (findings[findingIndex].tier == TerrainPlatformTier.Switch)
                        Assert.AreEqual(expectedWhat[limitIndex], findings[findingIndex].what);
                }
            }
        }

        [Test]
        public void MessageContainsTierNameAndBothNumbers()
        {
            TerrainBudgetInput input = BuildTinyTile();
            input.ribbonVertexCount = 3500;

            List<TerrainBudgetFinding> findings = TerrainBudgetCheck.FindOverBudget(in input, tierPresets);

            Assert.AreEqual(1, findings.Count);
            StringAssert.Contains("Switch", findings[0].plainMessage);
            StringAssert.Contains("3,500", findings[0].plainMessage);
            StringAssert.Contains("3,000", findings[0].plainMessage);
        }
    }
}
