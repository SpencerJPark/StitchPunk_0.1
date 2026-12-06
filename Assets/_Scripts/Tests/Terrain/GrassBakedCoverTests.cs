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
