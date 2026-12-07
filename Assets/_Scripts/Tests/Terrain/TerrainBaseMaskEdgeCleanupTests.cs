using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainBaseMaskEdgeCleanupTests
    {
        private const int Resolution = 100;
        private const float TileSizeMetres = 100f;
        private const int TexelsPerCell = 2;

        private static Color32[] GrassMaskWithTwoStoneCellIslands(out int interiorCellX, out int borderCellX)
        {
            Color32[] mask = TerrainSplatCodec.CreateFilledMask(Resolution, TerrainSplatLayer.Grass);
            interiorCellX = 20;
            borderCellX = 0;
            PaintCell(mask, interiorCellX, 20, TerrainSplatLayer.Stone);
            PaintCell(mask, borderCellX, 20, TerrainSplatLayer.Stone);
            return mask;
        }

        private static void PaintCell(Color32[] mask, int cellX, int cellZ, TerrainSplatLayer layer)
        {
            Color32 colour = TerrainSplatCodec.ColourOfLayer(layer);
            for (int texelZ = 0; texelZ < TexelsPerCell; texelZ++)
                for (int texelX = 0; texelX < TexelsPerCell; texelX++)
                    mask[(cellZ * TexelsPerCell + texelZ) * Resolution + cellX * TexelsPerCell + texelX] = colour;
        }

        private static bool CellIsLayer(Color32[] mask, int cellX, int cellZ, TerrainSplatLayer layer)
        {
            Color32 colour = TerrainSplatCodec.ColourOfLayer(layer);
            return mask[cellZ * TexelsPerCell * Resolution + cellX * TexelsPerCell].Equals(colour);
        }

        [Test]
        public void InteriorSingleCellIslandIsRemovedAndBorderOneStaysAndUnchangedTexelsAreIdentical()
        {
            int interiorCellX;
            int borderCellX;
            Color32[] mask = GrassMaskWithTwoStoneCellIslands(out interiorCellX, out borderCellX);
            Color32[] before = (Color32[])mask.Clone();
            TerrainEdgePairTable table = ScriptableObject.CreateInstance<TerrainEdgePairTable>();
            try
            {
                TerrainBaseMaskEdgeCleanup.RemoveSpeckleAndInsertBuffersOnTwoMetreEdgeCells(table, TileSizeMetres, Resolution, mask);
            }
            finally
            {
                Object.DestroyImmediate(table);
            }

            Assert.IsTrue(CellIsLayer(mask, interiorCellX, 20, TerrainSplatLayer.Grass), "interior island should be gone");
            Assert.IsTrue(CellIsLayer(mask, borderCellX, 20, TerrainSplatLayer.Stone), "border-ring island should stay");

            for (int texelZ = 0; texelZ < Resolution; texelZ++)
            {
                for (int texelX = 0; texelX < Resolution; texelX++)
                {
                    bool insideInteriorIslandCell = texelX / TexelsPerCell == interiorCellX && texelZ / TexelsPerCell == 20;
                    if (insideInteriorIslandCell) continue;
                    Assert.IsTrue(mask[texelZ * Resolution + texelX].Equals(before[texelZ * Resolution + texelX]), "texel " + texelX + "," + texelZ + " changed");
                }
            }
        }

        [Test]
        public void NullTableLeavesTheMaskByteIdentical()
        {
            int interiorCellX;
            int borderCellX;
            Color32[] mask = GrassMaskWithTwoStoneCellIslands(out interiorCellX, out borderCellX);
            Color32[] before = (Color32[])mask.Clone();
            TerrainBaseMaskEdgeCleanup.RemoveSpeckleAndInsertBuffersOnTwoMetreEdgeCells(null, TileSizeMetres, Resolution, mask);
            CollectionAssert.AreEqual(before, mask);
        }
    }
}
