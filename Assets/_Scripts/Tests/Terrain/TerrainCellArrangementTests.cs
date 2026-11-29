using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainCellArrangementTests
    {
        private const float AreaTolerance = 1e-4f;
        private static readonly float2 CellMin = new float2(0f, 0f);
        private static readonly float2 CellMax = new float2(1f, 1f);

        private static List<List<float2>> SplitUnitCell(params float4[] segments)
        {
            List<List<float2>> pieces = TerrainCellArrangement.SplitCell(CellMin, CellMax, segments);
            AssertPiecesTileTheCell(pieces);
            return pieces;
        }

        private static void AssertPiecesTileTheCell(List<List<float2>> pieces)
        {
            float totalArea = 0f;
            foreach (List<float2> piece in pieces)
            {
                float pieceArea = TerrainCellArrangement.SignedArea(piece);
                Assert.Greater(pieceArea, 0f, "piece must be counter-clockwise with area");
                Assert.IsTrue(IsSimple(piece), "piece must be simple");
                totalArea += pieceArea;
                AssertTriangulationCoversPiece(piece, pieceArea);
            }
            Assert.AreEqual(1f, totalArea, AreaTolerance);
        }

        private static void AssertTriangulationCoversPiece(List<float2> piece, float pieceArea)
        {
            List<int> triangles = TerrainCellArrangement.TriangulateSimplePolygon(piece);
            Assert.AreEqual((piece.Count - 2) * 3, triangles.Count);
            float triangleAreaSum = 0f;
            for (int triangleStart = 0; triangleStart < triangles.Count; triangleStart += 3)
            {
                List<float2> triangle = new List<float2>
                {
                    piece[triangles[triangleStart]],
                    piece[triangles[triangleStart + 1]],
                    piece[triangles[triangleStart + 2]]
                };
                float triangleArea = TerrainCellArrangement.SignedArea(triangle);
                Assert.Greater(triangleArea, 0f, "triangle must be counter-clockwise");
                triangleAreaSum += triangleArea;
            }
            Assert.AreEqual(pieceArea, triangleAreaSum, AreaTolerance);
        }

        private static bool IsSimple(List<float2> polygon)
        {
            int count = polygon.Count;
            for (int first = 0; first < count; first++)
            {
                for (int second = first + 1; second < count; second++)
                {
                    if (math.lengthsq(polygon[first] - polygon[second]) < 1e-10f) return false;
                    bool adjacent = second == first + 1 || (first == 0 && second == count - 1);
                    if (adjacent) continue;
                    if (SegmentsCrossStrictly(polygon[first], polygon[(first + 1) % count], polygon[second], polygon[(second + 1) % count]))
                        return false;
                }
            }
            return true;
        }

        private static bool SegmentsCrossStrictly(float2 firstStart, float2 firstEnd, float2 secondStart, float2 secondEnd)
        {
            float startSide = Cross(firstEnd - firstStart, secondStart - firstStart);
            float endSide = Cross(firstEnd - firstStart, secondEnd - firstStart);
            float firstStartSide = Cross(secondEnd - secondStart, firstStart - secondStart);
            float firstEndSide = Cross(secondEnd - secondStart, firstEnd - secondStart);
            return startSide * endSide < -1e-12f && firstStartSide * firstEndSide < -1e-12f;
        }

        private static float Cross(float2 first, float2 second)
        {
            return first.x * second.y - first.y * second.x;
        }

        private static float2 Centroid(List<float2> polygon)
        {
            float2 sum = float2.zero;
            foreach (float2 point in polygon)
                sum += point;
            return sum / polygon.Count;
        }

        [Test]
        public void NoSegmentsGivesTheWholeCell()
        {
            List<List<float2>> pieces = SplitUnitCell();
            Assert.AreEqual(1, pieces.Count);
        }

        [Test]
        public void OneCrossingSegmentGivesTwoPieces()
        {
            List<List<float2>> pieces = SplitUnitCell(new float4(0f, 0.3f, 1f, 0.7f));
            Assert.AreEqual(2, pieces.Count);
        }

        [Test]
        public void TwoCrossingSegmentsGiveFourPieces()
        {
            List<List<float2>> pieces = SplitUnitCell(new float4(0f, 0f, 1f, 1f), new float4(0f, 1f, 1f, 0f));
            Assert.AreEqual(4, pieces.Count);
        }

        [Test]
        public void ConcaveNotchChainGivesTwoPiecesOneConcave()
        {
            List<List<float2>> pieces = SplitUnitCell(
                new float4(0.2f, 0f, 0.2f, 0.5f),
                new float4(0.2f, 0.5f, 0.8f, 0.5f),
                new float4(0.8f, 0.5f, 0.8f, 0f));
            Assert.AreEqual(2, pieces.Count);
            int concavePieceCount = 0;
            foreach (List<float2> piece in pieces)
            {
                for (int index = 0; index < piece.Count; index++)
                {
                    float2 previous = piece[(index + piece.Count - 1) % piece.Count];
                    float2 next = piece[(index + 1) % piece.Count];
                    if (Cross(piece[index] - previous, next - piece[index]) < -1e-6f)
                    {
                        concavePieceCount++;
                        break;
                    }
                }
            }
            Assert.AreEqual(1, concavePieceCount);
        }

        [Test]
        public void DanglingSegmentIsIgnored()
        {
            List<List<float2>> pieces = SplitUnitCell(new float4(0f, 0.5f, 0.6f, 0.5f));
            Assert.AreEqual(1, pieces.Count);
        }

        [Test]
        public void FloatingLoopSubdividesAndIsCovered()
        {
            List<List<float2>> pieces = SplitUnitCell(
                new float4(0.4f, 0.4f, 0.6f, 0.4f),
                new float4(0.6f, 0.4f, 0.6f, 0.6f),
                new float4(0.6f, 0.6f, 0.4f, 0.6f),
                new float4(0.4f, 0.6f, 0.4f, 0.4f));
            bool anyPieceInsideLoop = false;
            foreach (List<float2> piece in pieces)
            {
                float2 centroid = Centroid(piece);
                if (centroid.x > 0.4f && centroid.x < 0.6f && centroid.y > 0.4f && centroid.y < 0.6f)
                    anyPieceInsideLoop = true;
            }
            Assert.IsTrue(anyPieceInsideLoop);
        }

        [Test]
        public void ConcavePolygonTriangulates()
        {
            List<float2> polygon = new List<float2>
            {
                new float2(0f, 0f), new float2(1f, 0f), new float2(2f, 0f), new float2(2f, 1f),
                new float2(1f, 1f), new float2(1f, 2f), new float2(0f, 2f), new float2(0f, 1f)
            };
            float polygonArea = TerrainCellArrangement.SignedArea(polygon);
            Assert.AreEqual(3f, polygonArea, AreaTolerance);
            AssertTriangulationCoversPiece(polygon, polygonArea);
        }
    }
}
