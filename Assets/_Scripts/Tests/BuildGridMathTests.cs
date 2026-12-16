using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class BuildGridMathTests
    {
        private const float CellHeight = 1.5f;

        // A cell centre must map back to its own cell; 0.49 off-centre stays, 0.51 crosses to the neighbour.
        [Test]
        public void WorldToCell_CellCentre_RoundTrips()
        {
            int2[] cells = { new int2(0, 0), new int2(3, -7), new int2(-12, 5) };
            float[] cellSizes = { 1f, 2f };

            foreach (float cellSize in cellSizes)
            {
                foreach (int2 cell in cells)
                {
                    float3 centre = BuildGridMath.CellCentre(cell, cellSize, CellHeight);
                    Assert.AreEqual(cell, BuildGridMath.WorldToCell(centre, cellSize), "Centre of " + cell + " at size " + cellSize);

                    float3 insideX = centre + new float3(0.49f * cellSize, 0f, 0f);
                    float3 insideZ = centre + new float3(0f, 0f, -0.49f * cellSize);
                    Assert.AreEqual(cell, BuildGridMath.WorldToCell(insideX, cellSize), "+0.49 x of " + cell + " at size " + cellSize);
                    Assert.AreEqual(cell, BuildGridMath.WorldToCell(insideZ, cellSize), "-0.49 z of " + cell + " at size " + cellSize);

                    float3 pastX = centre + new float3(0.51f * cellSize, 0f, 0f);
                    float3 pastZ = centre + new float3(0f, 0f, -0.51f * cellSize);
                    Assert.AreEqual(cell + new int2(1, 0), BuildGridMath.WorldToCell(pastX, cellSize), "+0.51 x of " + cell + " at size " + cellSize);
                    Assert.AreEqual(cell + new int2(0, -1), BuildGridMath.WorldToCell(pastZ, cellSize), "-0.51 z of " + cell + " at size " + cellSize);
                }
            }
        }

        // A 2x1 footprint covers two cells along x at even turns and two along z at odd turns, from the min corner.
        [Test]
        public void RotatedTwoByOneFootprint_CoversExpectedCells()
        {
            int2 origin = new int2(5, -3);
            int2 footprint = new int2(2, 1);
            NativeList<int2> cells = new NativeList<int2>(Allocator.Temp);
            try
            {
                int[] alongX = { 0, 2, 4 };
                foreach (int turns in alongX)
                {
                    BuildGridMath.FootprintCells(origin, footprint, turns, cells);
                    AssertCells(cells, new int2(5, -3), new int2(6, -3));
                }

                int[] alongZ = { 1, 3, -1 };
                foreach (int turns in alongZ)
                {
                    BuildGridMath.FootprintCells(origin, footprint, turns, cells);
                    AssertCells(cells, new int2(5, -3), new int2(5, -2));
                }
            }
            finally
            {
                cells.Dispose();
            }
        }

        // An even footprint has no centre cell, so the cursor on a cell centre offsets it by half a cell.
        [Test]
        public void OriginCellForCursor_CentresEvenFootprint()
        {
            int2 size = new int2(2, 2);
            float3 cursor = new float3(10.5f, 0f, 4.5f);

            int2 origin = BuildGridMath.OriginCellForCursor(cursor, size, 1f);
            float3 centre = BuildGridMath.FootprintCentre(origin, size, 1f, CellHeight);

            Assert.AreEqual(new int2(10, 4), origin);
            Assert.AreEqual(10.5f, centre.x, 0.0001f);
            Assert.AreEqual(CellHeight, centre.y, 0.0001f);
            Assert.AreEqual(4.5f, centre.z, 0.0001f);
        }

        [Test]
        public void IsCellInsideZone_IsASquareOfWholeCells()
        {
            int2 centre = new int2(3, -2);
            int half = 20;
            // (23,18) is 28 m from the centre, outside the old 20 m circle but inside the square.
            int2[] inside = { centre, new int2(23, -2), new int2(3, 18), new int2(-17, -22), new int2(23, 18) };
            int2[] outside = { new int2(24, -2), new int2(3, -23), new int2(24, 19), new int2(-18, -2) };

            foreach (int2 cell in inside)
            {
                Assert.IsTrue(BuildGridMath.IsCellInsideZone(cell, centre, half), "Expected inside: " + cell);
            }
            foreach (int2 cell in outside)
            {
                Assert.IsFalse(BuildGridMath.IsCellInsideZone(cell, centre, half), "Expected outside: " + cell);
            }
        }

        [Test]
        public void ZoneCornerIndexMath_MatchesCellCorners()
        {
            int half = 2;
            int2 centre = new int2(10, 4);
            Assert.AreEqual(5, BuildGridMath.ZoneCellsPerSide(half));
            Assert.AreEqual(6, BuildGridMath.ZoneCornersPerSide(half));
            Assert.AreEqual(0, BuildGridMath.ZoneCornerIndex(new int2(0, 0), half), "Corner (0,0)");
            Assert.AreEqual(13, BuildGridMath.ZoneCornerIndex(new int2(1, 2), half), "Corner (1,2)");
            Assert.AreEqual(35, BuildGridMath.ZoneCornerIndex(new int2(5, 5), half), "Corner (5,5)");

            float3 minCornerPosition = BuildGridMath.ZoneCornerWorldPosition(new int2(0, 0), centre, half, 1f, CellHeight);
            float3 maxCornerPosition = BuildGridMath.ZoneCornerWorldPosition(new int2(5, 5), centre, half, 1f, CellHeight);
            Assert.AreEqual(7.5f, minCornerPosition.x, 0.0001f, "Min corner x");
            Assert.AreEqual(CellHeight, minCornerPosition.y, 0.0001f, "Min corner y");
            Assert.AreEqual(1.5f, minCornerPosition.z, 0.0001f, "Min corner z");
            Assert.AreEqual(12.5f, maxCornerPosition.x, 0.0001f, "Max corner x");
            Assert.AreEqual(CellHeight, maxCornerPosition.y, 0.0001f, "Max corner y");
            Assert.AreEqual(6.5f, maxCornerPosition.z, 0.0001f, "Max corner z");

            int4 cornerIndices;
            Assert.IsTrue(BuildGridMath.TryGetCellCornerIndices(new int2(8, 2), centre, half, out cornerIndices));
            Assert.AreEqual(new int4(0, 6, 7, 1), cornerIndices, "Min cell corners");
            Assert.IsTrue(BuildGridMath.TryGetCellCornerIndices(new int2(12, 6), centre, half, out cornerIndices));
            Assert.AreEqual(new int4(28, 34, 35, 29), cornerIndices, "Max cell corners");
            Assert.IsTrue(BuildGridMath.TryGetCellCornerIndices(new int2(9, 2), centre, half, out cornerIndices));
            Assert.AreEqual(new int4(1, 7, 8, 2), cornerIndices, "Neighbour cell shares corners 1 and 7 with (8,2)");
            Assert.IsFalse(BuildGridMath.TryGetCellCornerIndices(new int2(13, 4), centre, half, out cornerIndices), "Past max x");
            Assert.IsFalse(BuildGridMath.TryGetCellCornerIndices(new int2(8, 1), centre, half, out cornerIndices), "Past min z");

            int2 probeCell = new int2(9, 3);
            Assert.IsTrue(BuildGridMath.TryGetCellCornerIndices(probeCell, centre, half, out cornerIndices));
            float3 probeCentre = BuildGridMath.CellCentre(probeCell, 1f, CellHeight);
            for (int slot = 0; slot < 4; slot++)
            {
                int cornerIndex = cornerIndices[slot];
                int2 cornerCoordinate = new int2(cornerIndex % 6, cornerIndex / 6);
                float3 cornerPosition = BuildGridMath.ZoneCornerWorldPosition(cornerCoordinate, centre, half, 1f, CellHeight);
                Assert.AreEqual(0.5f, math.abs(cornerPosition.x - probeCentre.x), 0.0001f, "Corner slot " + slot + " x");
                Assert.AreEqual(0.5f, math.abs(cornerPosition.z - probeCentre.z), 0.0001f, "Corner slot " + slot + " z");
            }
        }

        private static void AssertCells(NativeList<int2> actual, int2 first, int2 second)
        {
            Assert.AreEqual(2, actual.Length);
            Assert.IsTrue(Contains(actual, first), "Missing " + first);
            Assert.IsTrue(Contains(actual, second), "Missing " + second);
        }

        private static bool Contains(NativeList<int2> cells, int2 target)
        {
            for (int index = 0; index < cells.Length; index++)
            {
                if (cells[index].Equals(target))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
