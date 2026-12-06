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

            layerSettings = new NativeArray<GrassLayerPlacement>(GrassCardPlacement.LayerCount * TerrainTileData.GrassCoverBiomeSlotCount, Allocator.Persistent);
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
                plantId = 0f,
            };
        }

        private int FillChunkZero(int seed, float gridCards, out NativeArray<GrassCardVertex> vertices)
        {
            int capacity = GrassCardPlacement.MaxCardsPerChunk(gridCards);
            vertices = new NativeArray<GrassCardVertex>(capacity * GrassCardPlacement.VerticesPerCard, Allocator.Temp);
            NativeArray<ushort> indices = new NativeArray<ushort>(capacity * GrassCardPlacement.IndicesPerCard, Allocator.Temp);
            int cardCount = GrassCardPlacement.FillChunk(new int2(0, 0), seed, gridCards, layerSettings, coverTileCoordinates, coverCells, loadedTiles, vertices, indices);
            indices.Dispose();
            return cardCount;
        }

        private int FillChunkZeroKeepingIndices(int seed, float gridCards, out NativeArray<GrassCardVertex> vertices, out NativeArray<ushort> indices)
        {
            int capacity = GrassCardPlacement.MaxCardsPerChunk(gridCards);
            vertices = new NativeArray<GrassCardVertex>(capacity * GrassCardPlacement.VerticesPerCard, Allocator.Temp);
            indices = new NativeArray<ushort>(capacity * GrassCardPlacement.IndicesPerCard, Allocator.Temp);
            return GrassCardPlacement.FillChunk(new int2(0, 0), seed, gridCards, layerSettings, coverTileCoordinates, coverCells, loadedTiles, vertices, indices);
        }

        [Test]
        public void FillChunk_TwoPlantsInOneChunk_WriteTheirPlantIdsAndOneContiguousIndexRange()
        {
            const float FirstPlantId = 3f;
            const float SecondPlantId = 7f;
            layerSettings[1] = new GrassLayerPlacement { enabled = 1, cardsPerSquareMetre = 6f, accentChance = 0f, shapeSliceCount = 4, plantId = FirstPlantId };
            layerSettings[2] = new GrassLayerPlacement { enabled = 1, cardsPerSquareMetre = 6f, accentChance = 0f, shapeSliceCount = 4, plantId = SecondPlantId };
            int cellsPerSide = TerrainTileData.GrassCoverCellsPerSide;
            // Chunk (0,0) spans world x 0..8 m; the tile's min corner is at -TileSizeMetres/2, so split at the chunk's own midline.
            float chunkMidlineLocalToTileMetres = TerrainTileData.TileSizeMetres * 0.5f + GrassCardPlacement.ChunkSizeMetres * 0.5f;
            int splitColumnInsideChunk = (int)(chunkMidlineLocalToTileMetres / TerrainTileData.GrassCoverCellSizeMetres);
            for (int cellIndex = 0; cellIndex < cellsPerSide * cellsPerSide; cellIndex++)
                coverCells[cellIndex * TerrainTileData.GrassCoverBytesPerCell] = (cellIndex % cellsPerSide) < splitColumnInsideChunk ? (byte)1 : (byte)2;

            int cardCount = FillChunkZeroKeepingIndices(5, 6f, out NativeArray<GrassCardVertex> vertices, out NativeArray<ushort> indices);

            Assert.Greater(cardCount, 0);
            bool sawFirstPlant = false;
            bool sawSecondPlant = false;
            for (int cardIndex = 0; cardIndex < cardCount; cardIndex++)
            {
                int vertexBase = cardIndex * GrassCardPlacement.VerticesPerCard;
                float plantId = vertices[vertexBase].cardData.w;
                Assert.IsTrue(plantId == FirstPlantId || plantId == SecondPlantId, "card plant id is neither of the two layer plant ids");
                if (plantId == FirstPlantId) sawFirstPlant = true;
                if (plantId == SecondPlantId) sawSecondPlant = true;
                for (int cornerIndex = 1; cornerIndex < GrassCardPlacement.VerticesPerCard; cornerIndex++)
                    Assert.AreEqual(plantId, vertices[vertexBase + cornerIndex].cardData.w);

                int indexBase = cardIndex * GrassCardPlacement.IndicesPerCard;
                Assert.AreEqual(vertexBase, indices[indexBase + 0]);
                Assert.AreEqual(vertexBase + 1, indices[indexBase + 1]);
                Assert.AreEqual(vertexBase + 2, indices[indexBase + 2]);
                Assert.AreEqual(vertexBase, indices[indexBase + 3]);
                Assert.AreEqual(vertexBase + 2, indices[indexBase + 4]);
                Assert.AreEqual(vertexBase + 3, indices[indexBase + 5]);
            }
            Assert.IsTrue(sawFirstPlant, "no card carried the first plant id");
            Assert.IsTrue(sawSecondPlant, "no card carried the second plant id");
            Assert.AreEqual(cardCount * GrassCardPlacement.VerticesPerCard - 1, indices[cardCount * GrassCardPlacement.IndicesPerCard - 1]);
        }

        [Test]
        public void FillChunk_CellsFlaggedFirstOtherBiomeGrowThatPalettesPlant_OwnCellsAndOldGridsKeepTheTilesPlant()
        {
            const float OwnPlantId = 3f;
            const float FirstOtherPlantId = 9f;
            layerSettings[GrassCardPlacement.LayerSettingsIndex(0, 0, 1)] = new GrassLayerPlacement { enabled = 1, cardsPerSquareMetre = 6f, accentChance = 0f, shapeSliceCount = 4, plantId = OwnPlantId };
            layerSettings[GrassCardPlacement.LayerSettingsIndex(0, 1, 1)] = new GrassLayerPlacement { enabled = 1, cardsPerSquareMetre = 6f, accentChance = 0f, shapeSliceCount = 4, plantId = FirstOtherPlantId };

            // Old grid: no biome bits anywhere, so the first-other table must never be read.
            int oldGridCount = FillChunkZero(5, 6f, out NativeArray<GrassCardVertex> oldVertices);
            Assert.Greater(oldGridCount, 0);
            for (int cardIndex = 0; cardIndex < oldGridCount; cardIndex++)
                Assert.AreEqual(OwnPlantId, oldVertices[cardIndex * GrassCardPlacement.VerticesPerCard].cardData.w);

            // Chunk (0,0) spans world x 0..8 m; cells left of the chunk's midline (x = 4) are flagged first-other.
            int cellsPerSide = TerrainTileData.GrassCoverCellsPerSide;
            int splitColumn = (int)((TerrainTileData.TileSizeMetres * 0.5f + GrassCardPlacement.ChunkSizeMetres * 0.5f) / TerrainTileData.GrassCoverCellSizeMetres);
            for (int cellIndex = 0; cellIndex < cellsPerSide * cellsPerSide; cellIndex++)
                coverCells[cellIndex * TerrainTileData.GrassCoverBytesPerCell] = GrassCoverGrid.WithBiomeSlot(GrassLayerIndex, (cellIndex % cellsPerSide) < splitColumn ? 1 : 0);

            int splitCount = FillChunkZero(5, 6f, out NativeArray<GrassCardVertex> splitVertices);
            bool sawFirstOther = false;
            bool sawOwn = false;
            for (int cardIndex = 0; cardIndex < splitCount; cardIndex++)
            {
                GrassCardVertex vertex = splitVertices[cardIndex * GrassCardPlacement.VerticesPerCard];
                bool leftOfMidline = vertex.position.x < 4f;
                Assert.AreEqual(leftOfMidline ? FirstOtherPlantId : OwnPlantId, vertex.cardData.w);
                if (leftOfMidline) sawFirstOther = true; else sawOwn = true;
            }
            Assert.IsTrue(sawFirstOther && sawOwn);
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
