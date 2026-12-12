#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using SceneGuid = Unity.Entities.Hash128;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainClosedTilePreviewQueueTests
    {
        private static SceneGuid GuidForTile(int tileIndex)
        {
            return new SceneGuid((uint)tileIndex + 1, 0, 0, 0);
        }

        private static List<(SceneGuid sceneGuid, Vector2Int coordinate)> TilesAt(params Vector2Int[] coordinates)
        {
            List<(SceneGuid sceneGuid, Vector2Int coordinate)> tiles = new List<(SceneGuid sceneGuid, Vector2Int coordinate)>();
            for (int tileIndex = 0; tileIndex < coordinates.Length; tileIndex++)
                tiles.Add((GuidForTile(tileIndex), coordinates[tileIndex]));
            return tiles;
        }

        [Test]
        public void NearestTileCentreIsRequestedFirst()
        {
            TerrainClosedTilePreviewQueue queue = new TerrainClosedTilePreviewQueue(1, 10.0);
            queue.SetWanted(TilesAt(new Vector2Int(0, 0), new Vector2Int(-2, 1), new Vector2Int(3, 0), new Vector2Int(1, 0)));

            IReadOnlyList<SceneGuid> firstRequest = queue.TakeTilesToRequest(new Vector2(310f, 20f), 0.0);

            Assert.AreEqual(1, firstRequest.Count);
            Assert.AreEqual(GuidForTile(2), firstRequest[0], "tile (3,0) has the centre nearest the camera at x 310");
        }

        [Test]
        public void NeverMoreThanMaxInFlight()
        {
            TerrainClosedTilePreviewQueue queue = new TerrainClosedTilePreviewQueue(4, 10.0);
            Vector2Int[] coordinates = new Vector2Int[10];
            for (int tileIndex = 0; tileIndex < coordinates.Length; tileIndex++) coordinates[tileIndex] = new Vector2Int(tileIndex, 0);
            queue.SetWanted(TilesAt(coordinates));

            Assert.AreEqual(4, queue.TakeTilesToRequest(Vector2.zero, 0.0).Count);
            Assert.AreEqual(0, queue.TakeTilesToRequest(Vector2.zero, 1.0).Count);
            queue.MarkLoaded(GuidForTile(0));
            Assert.AreEqual(1, queue.TakeTilesToRequest(Vector2.zero, 2.0).Count);
            Assert.AreEqual(4, queue.InFlightCount);
        }

        [Test]
        public void TimedOutTileIsRequestedAgainAfterTheOthers()
        {
            TerrainClosedTilePreviewQueue queue = new TerrainClosedTilePreviewQueue(1, 10.0);
            queue.SetWanted(TilesAt(new Vector2Int(0, 0), new Vector2Int(5, 0)));
            SceneGuid nearTile = GuidForTile(0);
            SceneGuid farTile = GuidForTile(1);

            Assert.AreEqual(nearTile, queue.TakeTilesToRequest(Vector2.zero, 0.0)[0]);
            CollectionAssert.AreEqual(new[] { nearTile }, queue.TakeTimedOut(10.5));
            Assert.AreEqual(farTile, queue.TakeTilesToRequest(Vector2.zero, 10.5)[0], "the timed-out tile waits behind the tile not yet tried");

            CollectionAssert.AreEqual(new[] { farTile }, queue.TakeTimedOut(21.0));
            Assert.AreEqual(nearTile, queue.TakeTilesToRequest(Vector2.zero, 21.0)[0], "a timed-out tile is asked for again, never dropped");
            Assert.IsTrue(queue.AnyWantedNotLoaded);
        }

        [Test]
        public void ParsesNegativeCoordinates()
        {
            Assert.IsTrue(TerrainClosedTilePreviewQueue.TryParseTileCoordinateFromName("Tile_-5_-3", out Vector2Int coordinate));
            Assert.AreEqual(new Vector2Int(-5, -3), coordinate);
            Assert.IsFalse(TerrainClosedTilePreviewQueue.TryParseTileCoordinateFromName("Strategic_0_0", out _));
            Assert.IsFalse(TerrainClosedTilePreviewQueue.TryParseTileCoordinateFromName("Tile_0_0_Data", out _));
        }
    }
}
#endif
