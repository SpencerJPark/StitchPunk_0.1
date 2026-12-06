using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRailMaskCodecTests
    {
        private static readonly Color32 RoadMaskPainted = new Color32(0, 0, 0, 255);
        private static readonly Color32 RoadMaskEmpty = new Color32(0, 0, 0, 0);

        private static TerrainNavCell ClassifyLikeANavBake(Color32 roadMaskPixel, bool hasRailMask, Color32 railMaskPixel, bool deepWater)
        {
            TerrainNavCellInput input = new TerrainNavCellInput();
            input.groundCost = 3;
            input.roadCost = 2;
            input.deepWater = deepWater;
            input.onRoad = TerrainRailMaskCodec.ResolveOnRoad(roadMaskPixel, hasRailMask, railMaskPixel);
            input.onRail = TerrainRailMaskCodec.ResolveOnRail(hasRailMask, railMaskPixel);
            return TerrainNavCellRules.Classify(input);
        }

        [Test]
        public void RailOnlyTexelWithBallastInRoadMaskIsRailNotRoad()
        {
            Color32 railMaskPixel = TerrainRailMaskCodec.Encode(true, false);
            Assert.IsFalse(TerrainRailMaskCodec.ResolveOnRoad(RoadMaskPainted, true, railMaskPixel));
            Assert.IsTrue(TerrainRailMaskCodec.ResolveOnRail(true, railMaskPixel));
            TerrainNavCell cell = ClassifyLikeANavBake(RoadMaskPainted, true, railMaskPixel, false);
            Assert.AreEqual(TerrainSurface.Rail, cell.surface);
            Assert.AreEqual(3, cell.cost);
        }

        [Test]
        public void RailPlusRoadTexelIsRoad()
        {
            Color32 railMaskPixel = TerrainRailMaskCodec.Encode(true, true);
            Assert.IsTrue(TerrainRailMaskCodec.ResolveOnRoad(RoadMaskPainted, true, railMaskPixel));
            Assert.IsTrue(TerrainRailMaskCodec.ResolveOnRail(true, railMaskPixel));
            TerrainNavCell cell = ClassifyLikeANavBake(RoadMaskPainted, true, railMaskPixel, false);
            Assert.AreEqual(TerrainSurface.Road, cell.surface);
            Assert.AreEqual(2, cell.cost);
        }

        [Test]
        public void RailUnderDeepWaterStaysDeepWall()
        {
            Color32 railMaskPixel = TerrainRailMaskCodec.Encode(true, false);
            TerrainNavCell cell = ClassifyLikeANavBake(RoadMaskPainted, true, railMaskPixel, true);
            Assert.AreNotEqual(TerrainSurface.Rail, cell.surface);
            Assert.AreEqual(TerrainSurface.Deep, cell.surface);
            Assert.AreEqual(TerrainNavCellRules.WallCost, cell.cost);
        }

        [Test]
        public void TileWithoutRailMaskUsesPlainRoadAlphaAndNeverRail()
        {
            Color32 ignoredRailMaskPixel = TerrainRailMaskCodec.Encode(true, false);
            Assert.IsTrue(TerrainRailMaskCodec.ResolveOnRoad(RoadMaskPainted, false, ignoredRailMaskPixel));
            Assert.IsFalse(TerrainRailMaskCodec.ResolveOnRail(false, ignoredRailMaskPixel));
            TerrainNavCell cell = ClassifyLikeANavBake(RoadMaskPainted, false, ignoredRailMaskPixel, false);
            Assert.AreEqual(TerrainSurface.Road, cell.surface);
            Assert.IsFalse(TerrainRailMaskCodec.ResolveOnRoad(RoadMaskEmpty, false, ignoredRailMaskPixel));
        }

        [Test]
        public void EncodeRoundTripsAllFourCombinations()
        {
            bool[] flagValues = new bool[] { false, true };
            foreach (bool railCovers in flagValues)
            {
                foreach (bool roadCovers in flagValues)
                {
                    Color32 pixel = TerrainRailMaskCodec.Encode(railCovers, roadCovers);
                    Assert.AreEqual(railCovers, TerrainRailMaskCodec.IsUnderRail(pixel));
                    Assert.AreEqual(roadCovers, TerrainRailMaskCodec.IsRoadAlsoCovering(pixel));
                    Assert.AreEqual(0, pixel.b);
                }
            }
        }
    }
}
