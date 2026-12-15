using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainNavCellRulesTests
    {
        private static TerrainNavCellInput FlatGround(byte groundCost)
        {
            TerrainNavCellInput input = new TerrainNavCellInput();
            input.groundCost = groundCost;
            input.roadCost = TerrainNavCellRules.LeaveGroundCost;
            return input;
        }

        private static void BakeFlatTileNav(float heightSampleMetres, float? seaLevelMetres, bool useLegacyOverload, out byte[] costs, out byte[] surface)
        {
            GameObject tileObject = new GameObject("NavSeaTestTile");
            TerrainTileData tileData = ScriptableObject.CreateInstance<TerrainTileData>();
            try
            {
                Vector2Int farCoordinate = new Vector2Int(-900, -900);
                tileData.coordinate = farCoordinate;
                tileData.EnsureHeightArrays();
                for (int index = 0; index < tileData.baseHeights.Length; index++)
                {
                    tileData.baseHeights[index] = heightSampleMetres;
                }
                TerrainTile tile = tileObject.AddComponent<TerrainTile>();
                tile.tileCoordinate = farCoordinate;
                tile.tileData = tileData;

                int cellCount = TerrainNavBaker.CellsPerSide * TerrainNavBaker.CellsPerSide;
                costs = new byte[cellCount];
                surface = new byte[cellCount];
                List<TerrainCrossing> crossings = new List<TerrainCrossing>();
                if (useLegacyOverload)
                {
                    TerrainNavBaker.ComputeTileNav(tile, crossings, 0, costs, surface);
                }
                else
                {
                    TerrainNavBaker.ComputeTileNav(tile, crossings, 0, costs, surface, seaLevelMetres);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tileObject);
                UnityEngine.Object.DestroyImmediate(tileData);
            }
        }

        private static int CountCellsWith(byte[] costs, byte[] surface, byte expectedCost, TerrainSurface expectedSurface)
        {
            int matching = 0;
            for (int index = 0; index < costs.Length; index++)
            {
                if (costs[index] == expectedCost && surface[index] == (byte)expectedSurface)
                {
                    matching++;
                }
            }
            return matching;
        }

        [Test]
        public void IsUnderSea_GroundBelowSeaLevelIsSea_AboveIsNot_AndNoSeaLevelNeverIs()
        {
            Assert.IsTrue(TerrainNavCellRules.IsUnderSea(-12f, -10f));
            Assert.IsFalse(TerrainNavCellRules.IsUnderSea(-8f, -10f));
            Assert.IsFalse(TerrainNavCellRules.IsUnderSea(-12f, null));
            Assert.IsFalse(TerrainNavCellRules.IsUnderSea(-500f, null));
        }

        [Test]
        public void NavBake_CellsBelowSeaLevelBakeAsDeepWaterWalls()
        {
            byte[] costs;
            byte[] surface;
            BakeFlatTileNav(-12f, -10f, false, out costs, out surface);
            int cellCount = TerrainNavBaker.CellsPerSide * TerrainNavBaker.CellsPerSide;
            Assert.AreEqual(cellCount, CountCellsWith(costs, surface, TerrainNavCellRules.WallCost, TerrainSurface.Deep));
        }

        [Test]
        public void NavBake_CellsAboveSeaLevelAreUntouched()
        {
            byte[] costs;
            byte[] surface;
            BakeFlatTileNav(-8f, -10f, false, out costs, out surface);
            int cellCount = TerrainNavBaker.CellsPerSide * TerrainNavBaker.CellsPerSide;
            Assert.AreEqual(cellCount, CountCellsWith(costs, surface, 1, TerrainSurface.Normal));
        }

        [Test]
        public void NavBake_WithoutSeaLevelBakesExactlyAsBefore()
        {
            byte[] costs;
            byte[] surface;
            byte[] legacyCosts;
            byte[] legacySurface;
            BakeFlatTileNav(-12f, null, false, out costs, out surface);
            BakeFlatTileNav(-12f, null, true, out legacyCosts, out legacySurface);
            int cellCount = TerrainNavBaker.CellsPerSide * TerrainNavBaker.CellsPerSide;
            Assert.AreEqual(cellCount, CountCellsWith(costs, surface, 1, TerrainSurface.Normal));
            CollectionAssert.AreEqual(legacyCosts, costs);
            CollectionAssert.AreEqual(legacySurface, surface);
        }

        [Test]
        public void DeepWaterIsAWall()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.deepWater = true;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(TerrainNavCellRules.WallCost, cell.cost);
            Assert.AreEqual(TerrainSurface.Deep, cell.surface);
        }

        [Test]
        public void TerraceWallBeatsRoadAndIsAWall()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.onRoad = true;
            input.roadCost = 2;
            input.crossesTerraceWall = true;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(TerrainNavCellRules.WallCost, cell.cost);
            Assert.AreEqual(TerrainSurface.Normal, cell.surface);
        }

        [Test]
        public void SlopeOfExactlyFortyFiveDegreesIsAWallButFortyFourPointNineIsNot()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.slopeDegrees = 45f;
            Assert.AreEqual(TerrainNavCellRules.WallCost, TerrainNavCellRules.Classify(input).cost);
            input.slopeDegrees = 44.9f;
            Assert.AreNotEqual(TerrainNavCellRules.WallCost, TerrainNavCellRules.Classify(input).cost);
        }

        [Test]
        public void HeavySlopeKeepsTheLargerOfGroundAndHeavyCost()
        {
            TerrainNavCellInput input = FlatGround(10);
            input.slopeDegrees = 30f;
            Assert.AreEqual(TerrainNavCellRules.HeavyCost, TerrainNavCellRules.Classify(input).cost);
            input.groundCost = 80;
            Assert.AreEqual(80, TerrainNavCellRules.Classify(input).cost);
        }

        [Test]
        public void ShallowWaterBeatsRoad()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.shallowWater = true;
            input.onRoad = true;
            input.roadCost = 3;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(TerrainSurface.Shallow, cell.surface);
            Assert.AreEqual(TerrainNavCellRules.HeavyCost, cell.cost);
        }

        [Test]
        public void RoadWithLeaveGroundCostKeepsGroundCostAndOtherwiseUsesRoadCost()
        {
            TerrainNavCellInput input = FlatGround(7);
            input.onRoad = true;
            Assert.AreEqual(7, TerrainNavCellRules.Classify(input).cost);
            input.roadCost = 3;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(3, cell.cost);
            Assert.AreEqual(TerrainSurface.Road, cell.surface);
        }

        [Test]
        public void SteepRoadIsStillHeavy()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.onRoad = true;
            input.roadCost = 2;
            input.slopeDegrees = 30f;
            Assert.AreEqual(TerrainNavCellRules.HeavyCost, TerrainNavCellRules.Classify(input).cost);
        }

        [Test]
        public void RailOnDryFlatGroundIsRailAtGroundCost()
        {
            TerrainNavCellInput input = FlatGround(3);
            input.onRail = true;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(3, cell.cost);
            Assert.AreEqual(TerrainSurface.Rail, cell.surface);
        }

        [Test]
        public void RailUnderDeepWaterIsStillDeepWall()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.onRail = true;
            input.deepWater = true;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(TerrainNavCellRules.WallCost, cell.cost);
            Assert.AreEqual(TerrainSurface.Deep, cell.surface);
        }

        [Test]
        public void RoadWinsOverRailAtLevelCrossing()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.onRoad = true;
            input.roadCost = 2;
            input.onRail = true;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(2, cell.cost);
            Assert.AreEqual(TerrainSurface.Road, cell.surface);
        }

        [Test]
        public void RailOnFiftyDegreeSlopeIsAWallAndNotRail()
        {
            TerrainNavCellInput input = FlatGround(1);
            input.onRail = true;
            input.slopeDegrees = 50f;
            TerrainNavCell cell = TerrainNavCellRules.Classify(input);
            Assert.AreEqual(TerrainNavCellRules.WallCost, cell.cost);
            Assert.AreEqual(TerrainSurface.Normal, cell.surface);
        }

        [Test]
        public void BridgeClearsDeepWallToRoadAtGroundCost()
        {
            TerrainNavCellInput input = FlatGround(4);
            input.deepWater = true;
            TerrainNavCell crossed = TerrainNavCellRules.ApplyCrossing(TerrainNavCellRules.Classify(input), true, 4);
            Assert.AreEqual(TerrainSurface.Road, crossed.surface);
            Assert.AreEqual(4, crossed.cost);
        }

        [Test]
        public void FordTurnsDeepIntoShallowAndLeavesNormalAlone()
        {
            TerrainNavCell deepCell = new TerrainNavCell { cost = TerrainNavCellRules.WallCost, surface = TerrainSurface.Deep };
            TerrainNavCell forded = TerrainNavCellRules.ApplyCrossing(deepCell, false, 1);
            Assert.AreEqual(TerrainSurface.Shallow, forded.surface);
            Assert.AreEqual(TerrainNavCellRules.HeavyCost, forded.cost);

            TerrainNavCell normalCell = new TerrainNavCell { cost = 9, surface = TerrainSurface.Normal };
            TerrainNavCell unchanged = TerrainNavCellRules.ApplyCrossing(normalCell, false, 1);
            Assert.AreEqual(9, unchanged.cost);
            Assert.AreEqual(TerrainSurface.Normal, unchanged.surface);
        }
    }
}
