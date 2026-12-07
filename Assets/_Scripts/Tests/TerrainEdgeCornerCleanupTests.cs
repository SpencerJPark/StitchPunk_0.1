using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainEdgeCornerCleanupTests
    {
        private const int Side = 9;
        private const byte Dirt = 0;
        private const byte Grass = 1;
        private const byte Forest = 2;
        private const byte Stone = 3;

        private static byte[] FilledGrid(byte id)
        {
            byte[] ids = new byte[Side * Side];
            for (int index = 0; index < ids.Length; index++)
            {
                ids[index] = id;
            }
            return ids;
        }

        [Test]
        public void SingleUnpaintedGrassCornerInDirtIsRemoved()
        {
            byte[] ids = FilledGrid(Dirt);
            ids[4 * Side + 4] = Grass;
            TerrainEdgeCornerCleanup.Clean(ids, new bool[ids.Length], Side, 4, 4, null);
            Assert.AreEqual(Dirt, ids[4 * Side + 4]);
        }

        [Test]
        public void SinglePaintedGrassCornerInDirtIsKept()
        {
            byte[] ids = FilledGrid(Dirt);
            bool[] painted = new bool[ids.Length];
            ids[4 * Side + 4] = Grass;
            painted[4 * Side + 4] = true;
            TerrainEdgeCornerCleanup.Clean(ids, painted, Side, 4, 4, null);
            Assert.AreEqual(Grass, ids[4 * Side + 4]);
        }

        [Test]
        public void ForestTouchingStoneGetsGrassBufferBetween()
        {
            byte[] ids = new byte[Side * Side];
            for (int cornerY = 0; cornerY < Side; cornerY++)
            {
                for (int cornerX = 0; cornerX < Side; cornerX++)
                {
                    ids[cornerY * Side + cornerX] = cornerX < 4 ? Forest : Stone;
                }
            }

            TerrainEdgeBufferRule[] rules = { new TerrainEdgeBufferRule { biomeA = Forest, biomeB = Stone, bufferBiome = Grass, bufferWidthCorners = 1 } };
            TerrainEdgeCornerCleanup.Clean(ids, new bool[ids.Length], Side, 1, 1, rules);

            Assert.AreEqual(Grass, ids[4 * Side + 4]);
            for (int cornerY = 0; cornerY < Side; cornerY++)
            {
                for (int cornerX = 0; cornerX < Side - 1; cornerX++)
                {
                    byte left = ids[cornerY * Side + cornerX];
                    byte right = ids[cornerY * Side + cornerX + 1];
                    Assert.IsFalse((left == Forest && right == Stone) || (left == Stone && right == Forest));
                }
            }
        }

        [Test]
        public void RegionAtOrAboveMinimumSizeIsUntouched()
        {
            byte[] ids = FilledGrid(Dirt);
            for (int cornerY = 2; cornerY < 4; cornerY++)
            {
                for (int cornerX = 2; cornerX < 4; cornerX++)
                {
                    ids[cornerY * Side + cornerX] = Grass;
                }
            }

            TerrainEdgeCornerCleanup.Clean(ids, new bool[ids.Length], Side, 4, 4, null);
            Assert.AreEqual(Grass, ids[2 * Side + 2]);
            Assert.AreEqual(Grass, ids[3 * Side + 3]);
        }
    }
}
