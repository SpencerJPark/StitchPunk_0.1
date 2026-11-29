using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainEdgeTuftPlacementTests
    {
        private const float EdgeLengthMetres = 40f;
        private const float MinimumVisibleGapMetres = 1.2f;

        private static List<float> PlaceRimCardCentresAlongStraightEdge(uint seed)
        {
            TerrainSurfaceWallEdge edge = new TerrainSurfaceWallEdge();
            edge.start = new float2(0f, 0f);
            edge.end = new float2(EdgeLengthMetres, 0f);
            edge.lowerNormal = new float2(0f, -1f);
            edge.rimHeightMetres = 7f;
            edge.footHeightMetres = 0f;

            List<TerrainEdgeTuftCard> cards = new List<TerrainEdgeTuftCard>();
            TerrainEdgeTuftPlacement.PlaceCards(new List<TerrainSurfaceWallEdge> { edge }, seed, TerrainEdgeTuftSettings.Default, cards);

            List<float> centresX = new List<float>();
            for (int cardIndex = 0; cardIndex < cards.Count; cardIndex++)
            {
                if (cards[cardIndex].isFoot) continue;
                centresX.Add((cards[cardIndex].bottomLeft.x + cards[cardIndex].bottomRight.x) * 0.5f);
            }
            centresX.Sort();
            return centresX;
        }

        [Test]
        public void CardsNeverOverhangTheirWallSegment()
        {
            const float tolerance = 1e-3f;
            uint[] seeds = { 12345u, 1u, 2u, 3u, 4u, 5u, 6u, 7u, 8u };
            foreach (uint seed in seeds)
            {
                TerrainSurfaceWallEdge edge = new TerrainSurfaceWallEdge();
                edge.start = new float2(0f, 0f);
                edge.end = new float2(EdgeLengthMetres, 0f);
                edge.lowerNormal = new float2(0f, -1f);
                edge.rimHeightMetres = 7f;
                edge.footHeightMetres = 0f;

                List<TerrainEdgeTuftCard> cards = new List<TerrainEdgeTuftCard>();
                TerrainEdgeTuftPlacement.PlaceCards(new List<TerrainSurfaceWallEdge> { edge }, seed, TerrainEdgeTuftSettings.Default, cards);

                Assert.That(cards.Count, Is.GreaterThan(0), "seed " + seed);
                for (int cardIndex = 0; cardIndex < cards.Count; cardIndex++)
                {
                    float[] cornerAlongs =
                    {
                        cards[cardIndex].bottomLeft.x, cards[cardIndex].bottomRight.x,
                        cards[cardIndex].topLeft.x, cards[cardIndex].topRight.x
                    };
                    foreach (float cornerAlong in cornerAlongs)
                    {
                        Assert.That(cornerAlong, Is.InRange(-tolerance, EdgeLengthMetres + tolerance), "seed " + seed);
                    }
                }
            }
        }

        [Test]
        public void RimCardsOnAStraightEdgeKeepRealCoverageAndShowGaps()
        {
            uint[] seeds = { 12345u, 1u, 2u, 3u, 4u, 5u, 6u, 7u, 8u };
            float stepCount = EdgeLengthMetres / TerrainEdgeTuftSettings.Default.cardSpacingMetres;
            int seedsWithVisibleGaps = 0;

            foreach (uint seed in seeds)
            {
                List<float> centresX = PlaceRimCardCentresAlongStraightEdge(seed);
                float keptFraction = centresX.Count / stepCount;
                Assert.That(keptFraction, Is.InRange(0.3f, 0.95f), "seed " + seed);

                int gapCount = 0;
                for (int centreIndex = 1; centreIndex < centresX.Count; centreIndex++)
                {
                    if (centresX[centreIndex] - centresX[centreIndex - 1] > MinimumVisibleGapMetres) gapCount++;
                }
                if (gapCount >= 2) seedsWithVisibleGaps++;
            }

            Assert.That(seedsWithVisibleGaps, Is.GreaterThanOrEqualTo(6));
        }
    }
}
