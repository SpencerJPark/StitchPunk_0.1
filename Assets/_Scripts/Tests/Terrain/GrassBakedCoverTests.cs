using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GrassBakedCoverTests
    {
        private static byte[] CreateGridWithMarkers(byte layerAtFirstCell, byte areaAtFirstCell)
        {
            byte[] cells = new byte[TerrainTileData.GrassCoverByteCount];
            for (int byteIndex = 0; byteIndex < cells.Length; byteIndex += TerrainTileData.GrassCoverBytesPerCell) cells[byteIndex] = TerrainTileData.GrassCoverNoLayer;
            cells[0] = layerAtFirstCell;
            cells[1] = areaAtFirstCell;
            return cells;
        }

        [Test]
        public void BakedCoverWinsOverTheAuthoringAssetAndRoundTripsThroughTheBlob()
        {
            TerrainTileData tileData = ScriptableObject.CreateInstance<TerrainTileData>();
            tileData.grassCoverCells = CreateGridWithMarkers(3, 9);
            BlobAssetReference<TerrainTileGrassCoverBlob> blob = GrassCoverGrid.BuildBakedCoverBlob(CreateGridWithMarkers(1, 4));
            NativeArray<byte> coverCells = new NativeArray<byte>(TerrainTileData.GrassCoverByteCount * 2, Allocator.Temp);
            try
            {
                GrassCoverGrid.CopyPreferringBakedCellsIntoSlot(blob, tileData, coverCells, 1);
                int slotStart = TerrainTileData.GrassCoverByteCount;
                Assert.AreEqual(1, coverCells[slotStart]);
                Assert.AreEqual(4, coverCells[slotStart + 1]);
                Assert.AreEqual(TerrainTileData.GrassCoverNoLayer, coverCells[slotStart + TerrainTileData.GrassCoverBytesPerCell]);
            }
            finally
            {
                coverCells.Dispose();
                blob.Dispose();
                Object.DestroyImmediate(tileData);
            }
        }

        [Test]
        public void BiomeFieldInTheLayerByteSurvivesTheBlobAndIsReadBackSeparatelyFromTheLayer()
        {
            BlobAssetReference<TerrainTileGrassCoverBlob> blob = GrassCoverGrid.BuildBakedCoverBlob(CreateGridWithMarkers(GrassCoverGrid.WithBiomeSlot(1, 2), 4));
            NativeArray<byte> coverCells = new NativeArray<byte>(TerrainTileData.GrassCoverByteCount, Allocator.Temp);
            NativeArray<Unity.Mathematics.int2> coverTileCoordinates = new NativeArray<Unity.Mathematics.int2>(1, Allocator.Temp);
            try
            {
                GrassCoverGrid.CopyPreferringBakedCellsIntoSlot(blob, null, coverCells, 0);
                coverTileCoordinates[0] = new Unity.Mathematics.int2(0, 0);
                bool found = GrassCoverGrid.TryGetLayerAndArea(coverTileCoordinates, coverCells, new Unity.Mathematics.float2(-49.75f, -49.75f),
                    out int tileSlotIndex, out byte layerIndex, out byte areaId, out int biomeSlot);
                Assert.IsTrue(found);
                Assert.AreEqual(1, layerIndex);
                Assert.AreEqual(2, biomeSlot);
                Assert.AreEqual(4, areaId);
                Assert.AreEqual(0, GrassCoverGrid.BiomeSlotOf(1), "a byte from a grid baked before the biome field means the tile's own biome");
                Assert.AreEqual(0, GrassCoverGrid.BiomeSlotOf(TerrainTileData.GrassCoverNoLayer));
            }
            finally
            {
                coverTileCoordinates.Dispose();
                coverCells.Dispose();
                blob.Dispose();
            }
        }

        [Test]
        public void WithoutBakedCoverTheAuthoringAssetIsUsedThenNothingGrows()
        {
            TerrainTileData tileData = ScriptableObject.CreateInstance<TerrainTileData>();
            tileData.grassCoverCells = CreateGridWithMarkers(3, 9);
            NativeArray<byte> coverCells = new NativeArray<byte>(TerrainTileData.GrassCoverByteCount, Allocator.Temp);
            try
            {
                GrassCoverGrid.CopyPreferringBakedCellsIntoSlot(default, tileData, coverCells, 0);
                Assert.AreEqual(3, coverCells[0]);
                Assert.AreEqual(9, coverCells[1]);

                GrassCoverGrid.CopyPreferringBakedCellsIntoSlot(default, null, coverCells, 0);
                Assert.AreEqual(TerrainTileData.GrassCoverNoLayer, coverCells[0]);
            }
            finally
            {
                coverCells.Dispose();
                Object.DestroyImmediate(tileData);
            }
        }
    }
}
