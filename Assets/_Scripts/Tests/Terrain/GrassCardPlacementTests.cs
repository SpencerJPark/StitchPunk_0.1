using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GrassCardPlacementTests
    {
        private const int SamplesPerSide = 101;
        private const float FlatGroundHeight = 2.5f;
        private const byte GrassLayerIndex = 1;

        private BlobAssetReference<TerrainTileHeightBlob> flatBlob;
        private NativeArray<TerrainTileHeightField> loadedTiles;
        private NativeArray<int2> coverTileCoordinates;
        private NativeArray<byte> coverCells;
        private NativeArray<GrassLayerPlacement> layerSettings;

        [SetUp]
        public void BuildFlatTileWithGrassCover()
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref TerrainTileHeightBlob root = ref builder.ConstructRoot<TerrainTileHeightBlob>();
            root.samplesPerSide = SamplesPerSide;
            root.sampleSpacingMetres = 1f;
            BlobBuilderArray<float> heights = builder.Allocate(ref root.groundHeights, SamplesPerSide * SamplesPerSide);
            for (int sampleIndex = 0; sampleIndex < heights.Length; sampleIndex++)
                heights[sampleIndex] = FlatGroundHeight;
            flatBlob = builder.CreateBlobAssetReference<TerrainTileHeightBlob>(Allocator.Persistent);
            builder.Dispose();

            loadedTiles = new NativeArray<TerrainTileHeightField>(1, Allocator.Persistent);
            loadedTiles[0] = new TerrainTileHeightField { blob = flatBlob, coordinate = new int2(0, 0) };

            coverTileCoordinates = new NativeArray<int2>(1, Allocator.Persistent);
            coverTileCoordinates[0] = new int2(0, 0);
            coverCells = new NativeArray<byte>(TerrainTileData.GrassCoverByteCount, Allocator.Persistent);
            for (int cellIndex = 0; cellIndex < TerrainTileData.GrassCoverCellsPerSide * TerrainTileData.GrassCoverCellsPerSide; cellIndex++)
            {
                coverCells[cellIndex * TerrainTileData.GrassCoverBytesPerCell] = GrassLayerIndex;
                coverCells[cellIndex * TerrainTileData.GrassCoverBytesPerCell + 1] = 0;
            }

            layerSettings = new NativeArray<GrassLayerPlacement>(GrassCardPlacement.LayerCount, Allocator.Persistent);
        }

        [TearDown]
        public void DisposeEverything()
        {
            layerSettings.Dispose();
            coverCells.Dispose();
            coverTileCoordinates.Dispose();
            loadedTiles.Dispose();
            flatBlob.Dispose();
        }

        private void EnableGrassLayer(float cardsPerSquareMetre)
        {
            layerSettings[GrassLayerIndex] = new GrassLayerPlacement
            {
                enabled = 1,
                cardsPerSquareMetre = cardsPerSquareMetre,
                accentChance = 0.2f,
                shapeSliceCount = 4,
                accentSliceCount = 2,
                plantKind = 0f,
            };
        }

        private int FillChunkZero(int seed, float gridCards, out NativeArray<GrassCardVertex> vertices)
        {
            int capacity = GrassCardPlacement.MaxCardsPerChunk(gridCards);
            vertices = new NativeArray<GrassCardVertex>(capacity * GrassCardPlacement.VerticesPerCard, Allocator.Temp);
            NativeArray<ushort> indices = new NativeArray<ushort>(GrassCardPlacement.PlantKindCount * capacity * GrassCardPlacement.IndicesPerCard, Allocator.Temp);
            NativeArray<int> cardCountPerKind = new NativeArray<int>(GrassCardPlacement.PlantKindCount, Allocator.Temp);
            int cardCount = GrassCardPlacement.FillChunk(new int2(0, 0), seed, gridCards, layerSettings, coverTileCoordinates, coverCells, loadedTiles, vertices, indices, cardCountPerKind);
            cardCountPerKind.Dispose();
            indices.Dispose();
            return cardCount;
        }

        [Test]
        public void SameSeedGivesSameCards()
        {
            EnableGrassLayer(6f);

            int countFirst = FillChunkZero(7, 6f, out NativeArray<GrassCardVertex> verticesFirst);
            int countSecond = FillChunkZero(7, 6f, out NativeArray<GrassCardVertex> verticesSecond);
            int countOtherSeed = FillChunkZero(8, 6f, out NativeArray<GrassCardVertex> verticesOtherSeed);

            Assert.Greater(countFirst, 0);
            Assert.AreEqual(countFirst, countSecond);
            for (int vertexIndex = 0; vertexIndex < countFirst * GrassCardPlacement.VerticesPerCard; vertexIndex++)
            {
                Assert.AreEqual(verticesFirst[vertexIndex].position, verticesSecond[vertexIndex].position);
                Assert.AreEqual(verticesFirst[vertexIndex].cardData, verticesSecond[vertexIndex].cardData);
            }
            Assert.AreNotEqual(verticesFirst[0].position, verticesOtherSeed[0].position);
            Assert.Greater(countOtherSeed, 0);
        }

        [Test]
        public void NoCardsOnLayerWithoutSettings()
        {
            layerSettings[1] = new GrassLayerPlacement { enabled = 0, cardsPerSquareMetre = 6f, shapeSliceCount = 4 };
            layerSettings[2] = new GrassLayerPlacement { enabled = 1, cardsPerSquareMetre = 6f, shapeSliceCount = 4 };

            int cardCount = FillChunkZero(3, 6f, out NativeArray<GrassCardVertex> vertices);

            Assert.AreEqual(0, cardCount);
        }

        [Test]
        public void CardCountWithinDensityBudget()
        {
            const float LayerCardsPerSquareMetre = 6f;
            const float GridCardsPerSquareMetre = 24f;
            EnableGrassLayer(LayerCardsPerSquareMetre);

            int cardCount = FillChunkZero(11, GridCardsPerSquareMetre, out NativeArray<GrassCardVertex> vertices);

            // Grid is 40x40 = 1600 cells (density 25), so thinning keeps ~6/25 of them: ~384 cards.
            // Without the thinning step every cell would place a card (~1600) and fail the upper bound.
            float expectedCardCount = LayerCardsPerSquareMetre * GrassCardPlacement.ChunkSizeMetres * GrassCardPlacement.ChunkSizeMetres;
            Assert.Less(cardCount, GrassCardPlacement.MaxCardsPerChunk(GridCardsPerSquareMetre) / 2);
            Assert.GreaterOrEqual(cardCount, 0.75f * expectedCardCount);
            Assert.LessOrEqual(cardCount, 1.15f * expectedCardCount);
            for (int vertexIndex = 0; vertexIndex < cardCount * GrassCardPlacement.VerticesPerCard; vertexIndex++)
                Assert.AreEqual(FlatGroundHeight, vertices[vertexIndex].position.y, 0.0001f);
        }
    }
}
