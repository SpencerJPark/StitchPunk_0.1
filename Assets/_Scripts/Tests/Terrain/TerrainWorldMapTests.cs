using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainWorldMapTests
    {
        private const int FixedSeed = 20261205;

        private List<TerrainBiome> createdBiomes;
        private TerrainWorldMap createdMap;
        private Dictionary<Vector2Int, TerrainBiome> savedOverrides;

        [SetUp]
        public void CreateBiomesAndMapAndSaveOverrides()
        {
            savedOverrides = TerrainBiomeLookup.WorldMapBiomeOverrides;
            TerrainBiomeLookup.WorldMapBiomeOverrides = null;
            createdBiomes = new List<TerrainBiome>();
            for (int biomeIndex = 0; biomeIndex < 3; biomeIndex++)
            {
                TerrainBiome biome = ScriptableObject.CreateInstance<TerrainBiome>();
                biome.displayName = "World map test biome " + biomeIndex;
                createdBiomes.Add(biome);
            }
            createdMap = ScriptableObject.CreateInstance<TerrainWorldMap>();
        }

        [TearDown]
        public void DestroyCreatedAssetsAndRestoreOverrides()
        {
            TerrainBiomeLookup.WorldMapBiomeOverrides = savedOverrides;
            for (int biomeIndex = 0; biomeIndex < createdBiomes.Count; biomeIndex++)
            {
                Object.DestroyImmediate(createdBiomes[biomeIndex]);
            }
            createdBiomes.Clear();
            Object.DestroyImmediate(createdMap);
        }

        private static TerrainWorldMapCell MakeCell(Vector2Int coordinate, TerrainBiome biome, bool locked)
        {
            TerrainWorldMapCell cell = new TerrainWorldMapCell();
            cell.coordinate = coordinate;
            cell.biome = biome;
            cell.seedOffset = 0;
            cell.locked = locked;
            return cell;
        }

        [Test]
        public void CellBiome_MapOverrideWinsOverSeedPick()
        {
            TerrainBiome wantedBiome = createdBiomes[0];
            Vector2Int foundCell = new Vector2Int(int.MinValue, int.MinValue);
            TerrainBiome originalPick = null;
            for (int cellX = -10; cellX <= 10 && originalPick == null; cellX++)
            {
                for (int cellZ = -10; cellZ <= 10 && originalPick == null; cellZ++)
                {
                    Vector2Int cell = new Vector2Int(cellX, cellZ);
                    TerrainBiome pick = TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, cell);
                    if (!ReferenceEquals(pick, wantedBiome))
                    {
                        foundCell = cell;
                        originalPick = pick;
                    }
                }
            }
            Assert.IsNotNull(originalPick, "Scan should find a cell whose seed pick is not the wanted biome");

            Dictionary<Vector2Int, TerrainBiome> overrides = new Dictionary<Vector2Int, TerrainBiome>();
            overrides[foundCell] = wantedBiome;
            TerrainBiomeLookup.WorldMapBiomeOverrides = overrides;
            Assert.AreSame(wantedBiome, TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, foundCell));

            overrides.Remove(foundCell);
            Assert.AreSame(originalPick, TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, foundCell));
        }

        [Test]
        public void CellBiome_NullOrEmptyOverridesChangeNothing()
        {
            List<Vector2Int> cells = new List<Vector2Int>();
            for (int cellIndex = 0; cellIndex < 20; cellIndex++)
            {
                cells.Add(new Vector2Int(cellIndex * 3 - 25, cellIndex % 7 - 3));
            }

            List<TerrainBiome> withNull = new List<TerrainBiome>();
            TerrainBiomeLookup.WorldMapBiomeOverrides = null;
            for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
            {
                withNull.Add(TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, cells[cellIndex]));
            }

            TerrainBiomeLookup.WorldMapBiomeOverrides = new Dictionary<Vector2Int, TerrainBiome>();
            for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
            {
                Assert.AreSame(withNull[cellIndex], TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, cells[cellIndex]));
            }

            Dictionary<Vector2Int, TerrainBiome> farAway = new Dictionary<Vector2Int, TerrainBiome>();
            farAway[new Vector2Int(5000, 5000)] = createdBiomes[1];
            TerrainBiomeLookup.WorldMapBiomeOverrides = farAway;
            for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
            {
                Assert.AreSame(withNull[cellIndex], TerrainBiomeLookup.CellBiome(createdBiomes, FixedSeed, cells[cellIndex]));
            }
        }

        [Test]
        public void PaintChangeSet_ApplyThenRevert_RoundTripsAndSkipsLockedAndUnchangedCells()
        {
            Vector2Int changedCell = new Vector2Int(0, 0);
            Vector2Int lockedCell = new Vector2Int(1, 0);
            Vector2Int unchangedCell = new Vector2Int(2, 0);
            Vector2Int newCell = new Vector2Int(3, 0);
            createdMap.SetCell(MakeCell(changedCell, createdBiomes[1], false));
            createdMap.SetCell(MakeCell(lockedCell, createdBiomes[1], true));
            createdMap.SetCell(MakeCell(unchangedCell, createdBiomes[0], false));

            List<Vector2Int> painted = new List<Vector2Int> { changedCell, lockedCell, unchangedCell, newCell };
            List<TerrainWorldMapCellChange> changes = TerrainWorldMapLogic.BuildPaintChangeSet(createdMap, painted, createdBiomes[0]);
            Assert.AreEqual(2, changes.Count);

            TerrainWorldMapLogic.ApplyChangeSet(createdMap, changes);
            TerrainWorldMapCell result;
            Assert.IsTrue(createdMap.TryGetCell(changedCell, out result));
            Assert.AreSame(createdBiomes[0], result.biome);
            Assert.IsTrue(createdMap.TryGetCell(newCell, out result));
            Assert.AreSame(createdBiomes[0], result.biome);
            Assert.IsTrue(createdMap.TryGetCell(lockedCell, out result));
            Assert.AreSame(createdBiomes[1], result.biome);

            TerrainWorldMapLogic.RevertChangeSet(createdMap, changes);
            Assert.IsTrue(createdMap.TryGetCell(changedCell, out result));
            Assert.AreSame(createdBiomes[1], result.biome);
            Assert.IsFalse(createdMap.TryGetCell(newCell, out result), "Cell that had no entry must be removed on revert");
            Assert.IsTrue(createdMap.TryGetCell(lockedCell, out result));
            Assert.AreSame(createdBiomes[1], result.biome);
            Assert.IsTrue(createdMap.TryGetCell(unchangedCell, out result));
            Assert.AreSame(createdBiomes[0], result.biome);
        }

        [Test]
        public void BiomeOverrides_RoundTripPaintedCells()
        {
            createdMap.SetCell(MakeCell(new Vector2Int(-2, 4), createdBiomes[2], false));
            createdMap.SetCell(MakeCell(new Vector2Int(7, 1), createdBiomes[0], true));

            Dictionary<Vector2Int, TerrainBiome> overrides = TerrainWorldMapLogic.BuildBiomeOverrides(createdMap);
            Assert.AreEqual(2, overrides.Count);
            Assert.AreSame(createdBiomes[2], overrides[new Vector2Int(-2, 4)]);
            Assert.AreSame(createdBiomes[0], overrides[new Vector2Int(7, 1)]);
            Assert.IsFalse(overrides.ContainsKey(new Vector2Int(0, 0)));
        }

        [Test]
        public void CellsInRectangle_ReturnsInclusiveCellsForAnyCornerOrder()
        {
            List<Vector2Int> forward = TerrainWorldMapLogic.CellsInRectangle(new Vector2Int(-1, 2), new Vector2Int(1, 3));
            List<Vector2Int> backward = TerrainWorldMapLogic.CellsInRectangle(new Vector2Int(1, 3), new Vector2Int(-1, 2));
            List<Vector2Int> mixed = TerrainWorldMapLogic.CellsInRectangle(new Vector2Int(1, 2), new Vector2Int(-1, 3));

            Assert.AreEqual(6, forward.Count);
            CollectionAssert.AreEquivalent(forward, backward);
            CollectionAssert.AreEquivalent(forward, mixed);
            CollectionAssert.Contains(forward, new Vector2Int(-1, 2));
            CollectionAssert.Contains(forward, new Vector2Int(1, 3));
            CollectionAssert.Contains(forward, new Vector2Int(0, 3));
            CollectionAssert.AllItemsAreUnique(forward);

            List<Vector2Int> single = TerrainWorldMapLogic.CellsInRectangle(new Vector2Int(4, 4), new Vector2Int(4, 4));
            Assert.AreEqual(1, single.Count);
        }

        [Test]
        public void PickRerollTargets_SkipsLockedAndHandAuthoredAndNamesThem()
        {
            Vector2Int plainCellA = new Vector2Int(0, 0);
            Vector2Int lockedCell = new Vector2Int(1, 0);
            Vector2Int handAuthoredCell = new Vector2Int(2, 0);
            Vector2Int plainCellB = new Vector2Int(3, 0);
            createdMap.SetCell(MakeCell(plainCellA, createdBiomes[0], false));
            createdMap.SetCell(MakeCell(lockedCell, createdBiomes[1], true));
            createdMap.SetCell(MakeCell(handAuthoredCell, createdBiomes[2], false));
            createdMap.SetCell(MakeCell(plainCellB, createdBiomes[0], false));

            List<Vector2Int> selected = new List<Vector2Int> { plainCellA, lockedCell, handAuthoredCell, plainCellB };
            List<Vector2Int> skippedLocked = new List<Vector2Int>();
            List<Vector2Int> skippedHandAuthored = new List<Vector2Int>();
            List<Vector2Int> targets = TerrainWorldMapLogic.PickRerollTargets(
                createdMap,
                selected,
                (Vector2Int cell) => cell.x == 2,
                skippedLocked,
                skippedHandAuthored);

            CollectionAssert.AreEquivalent(new List<Vector2Int> { plainCellA, plainCellB }, targets);
            CollectionAssert.AreEquivalent(new List<Vector2Int> { lockedCell }, skippedLocked);
            CollectionAssert.AreEquivalent(new List<Vector2Int> { handAuthoredCell }, skippedHandAuthored);
        }

        [Test]
        public void NextSeedOffset_IsDeterministicNonZeroAndDifferent()
        {
            for (int currentOffset = -4; currentOffset <= 4; currentOffset++)
            {
                for (int cellX = -2; cellX <= 2; cellX++)
                {
                    Vector2Int coordinate = new Vector2Int(cellX, cellX * 2 + 1);
                    int first = TerrainWorldMapLogic.NextSeedOffset(currentOffset, coordinate);
                    int second = TerrainWorldMapLogic.NextSeedOffset(currentOffset, coordinate);
                    Assert.AreEqual(first, second);
                    Assert.AreNotEqual(0, first);
                    Assert.AreNotEqual(currentOffset, first);
                }
            }
        }

        [Test]
        public void AddSeededRelief_LeavesEveryEdgeSampleUnchangedAndMovesTheInterior()
        {
            const int side = 101;
            const int band = 12;
            Vector2Int tile = new Vector2Int(2, -1);

            float[] relief = new float[side * side];
            TerrainWorldMapLogic.AddSeededRelief(relief, tile, 5, side, band, 2f);
            for (int index = 0; index < side; index++)
            {
                Assert.AreEqual(0f, relief[index], "bottom edge");
                Assert.AreEqual(0f, relief[(side - 1) * side + index], "top edge");
                Assert.AreEqual(0f, relief[index * side], "left edge");
                Assert.AreEqual(0f, relief[index * side + side - 1], "right edge");
            }
            bool interiorMoved = false;
            for (int index = 0; index < relief.Length; index++)
            {
                if (relief[index] != 0f)
                {
                    interiorMoved = true;
                    break;
                }
            }
            Assert.IsTrue(interiorMoved, "Some interior sample should be nonzero");

            float[] zeroOffset = new float[side * side];
            TerrainWorldMapLogic.AddSeededRelief(zeroOffset, tile, 0, side, band, 2f);
            for (int index = 0; index < zeroOffset.Length; index++)
            {
                Assert.AreEqual(0f, zeroOffset[index]);
            }

            float[] otherOffset = new float[side * side];
            TerrainWorldMapLogic.AddSeededRelief(otherOffset, tile, 9, side, band, 2f);
            bool differs = false;
            for (int index = 0; index < relief.Length; index++)
            {
                if (relief[index] != otherOffset[index])
                {
                    differs = true;
                    break;
                }
            }
            Assert.IsTrue(differs, "Two seed offsets should give different interiors");
        }

        [Test]
        public void CopyNeighbourSeam_MakesSharedSamplesEqualForAllFourDirections()
        {
            const int side = 5;
            Vector2Int[] directions =
            {
                new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1)
            };

            for (int directionIndex = 0; directionIndex < directions.Length; directionIndex++)
            {
                Vector2Int direction = directions[directionIndex];
                float[] heights = new float[side * side];
                float[] neighbour = new float[side * side];
                for (int index = 0; index < heights.Length; index++)
                {
                    heights[index] = index + 1f;
                    neighbour[index] = 1000f + index * 3f;
                }
                float[] original = (float[])heights.Clone();

                TerrainWorldMapLogic.CopyNeighbourSeam(heights, neighbour, side, direction);

                for (int along = 0; along < side; along++)
                {
                    int ownIndex;
                    int neighbourIndex;
                    if (direction.x == 1)
                    {
                        ownIndex = along * side + side - 1;
                        neighbourIndex = along * side;
                    }
                    else if (direction.x == -1)
                    {
                        ownIndex = along * side;
                        neighbourIndex = along * side + side - 1;
                    }
                    else if (direction.y == 1)
                    {
                        ownIndex = (side - 1) * side + along;
                        neighbourIndex = along;
                    }
                    else
                    {
                        ownIndex = along;
                        neighbourIndex = (side - 1) * side + along;
                    }
                    Assert.AreEqual(neighbour[neighbourIndex], heights[ownIndex], "seam " + direction);
                    original[ownIndex] = neighbour[neighbourIndex];
                }

                CollectionAssert.AreEqual(original, heights, "Samples off the seam must be untouched for " + direction);
            }
        }
    }
}
