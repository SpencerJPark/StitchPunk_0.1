using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainOutlineDetailTests
    {
        private const float Tolerance = 0.0001f;

        private static List<float2> BuildCounterClockwiseControlPolygon()
        {
            return new List<float2>
            {
                new float2(0f, 0f), new float2(14f, -3f), new float2(28f, 1f), new float2(40f, 6f), new float2(37f, 16f),
                new float2(40f, 26f), new float2(26f, 30f), new float2(15f, 24f), new float2(5f, 30f), new float2(-1f, 15f),
            };
        }

        private static List<float2> BuildClockwiseControlPolygon()
        {
            List<float2> polygon = BuildCounterClockwiseControlPolygon();
            polygon.Reverse();
            return polygon;
        }

        private static List<float2> Translate(IReadOnlyList<float2> polygon, float2 offset)
        {
            List<float2> moved = new List<float2>(polygon.Count);
            for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
                moved.Add(polygon[pointIndex] + offset);
            return moved;
        }

        private static float Cross(float2 origin, float2 first, float2 second)
        {
            float2 toFirst = first - origin;
            float2 toSecond = second - origin;
            return toFirst.x * toSecond.y - toFirst.y * toSecond.x;
        }

        private static bool SegmentsIntersect(float2 startA, float2 endA, float2 startB, float2 endB)
        {
            float sideStartB = Cross(startA, endA, startB);
            float sideEndB = Cross(startA, endA, endB);
            float sideStartA = Cross(startB, endB, startA);
            float sideEndA = Cross(startB, endB, endA);
            return sideStartB * sideEndB < 0f && sideStartA * sideEndA < 0f;
        }

        private static bool HasCrossingSegments(IReadOnlyList<float2> polygon)
        {
            int count = polygon.Count;
            for (int firstIndex = 0; firstIndex < count; firstIndex++)
            {
                for (int secondIndex = firstIndex + 2; secondIndex < count; secondIndex++)
                {
                    bool sharesWrapVertex = firstIndex == 0 && secondIndex == count - 1;
                    if (sharesWrapVertex)
                        continue;
                    if (SegmentsIntersect(polygon[firstIndex], polygon[(firstIndex + 1) % count], polygon[secondIndex], polygon[(secondIndex + 1) % count]))
                        return true;
                }
            }
            return false;
        }

        private static List<float> SegmentLengths(IReadOnlyList<float2> polygon)
        {
            List<float> lengths = new List<float>(polygon.Count);
            for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
                lengths.Add(math.length(polygon[(pointIndex + 1) % polygon.Count] - polygon[pointIndex]));
            return lengths;
        }

        private static List<float> TurnAnglesDegrees(IReadOnlyList<float2> polygon)
        {
            int count = polygon.Count;
            List<float> angles = new List<float>(count);
            for (int pointIndex = 0; pointIndex < count; pointIndex++)
            {
                float2 incoming = math.normalizesafe(polygon[pointIndex] - polygon[(pointIndex + count - 1) % count]);
                float2 outgoing = math.normalizesafe(polygon[(pointIndex + 1) % count] - polygon[pointIndex]);
                float cosine = math.clamp(math.dot(incoming, outgoing), -1f, 1f);
                angles.Add(math.degrees(math.acos(cosine)));
            }
            return angles;
        }

        private static float MeanOf(IReadOnlyList<float> values)
        {
            float sum = 0f;
            for (int valueIndex = 0; valueIndex < values.Count; valueIndex++)
                sum += values[valueIndex];
            return sum / values.Count;
        }

        [Test]
        public void F2_TranslatingControlPointsTranslatesEveryDetailedPoint()
        {
            float2 offset = new float2(137.25f, -58.5f);
            TerrainOutlineDetailSettings settings = TerrainOutlineDetailSettings.Rock;
            List<float2> control = BuildCounterClockwiseControlPolygon();
            List<float2> movedControl = Translate(control, offset);

            List<float2> baseOutline = TerrainOutlineDetail.BuildDetailedOutline(control, settings, 7u);
            List<float2> movedOutline = TerrainOutlineDetail.BuildDetailedOutline(movedControl, settings, 7u);

            Assert.AreEqual(baseOutline.Count, movedOutline.Count);
            for (int pointIndex = 0; pointIndex < baseOutline.Count; pointIndex++)
            {
                float2 difference = movedOutline[pointIndex] - (baseOutline[pointIndex] + offset);
                Assert.Less(math.length(difference), Tolerance, "outline point " + pointIndex);
            }

            List<List<float2>> baseSlabs = TerrainOutlineDetail.BuildBreakawaySlabs(baseOutline, control, settings, 7u);
            List<List<float2>> movedSlabs = TerrainOutlineDetail.BuildBreakawaySlabs(movedOutline, movedControl, settings, 7u);
            Assert.AreEqual(baseSlabs.Count, movedSlabs.Count);
            for (int slabIndex = 0; slabIndex < baseSlabs.Count; slabIndex++)
            {
                Assert.AreEqual(baseSlabs[slabIndex].Count, movedSlabs[slabIndex].Count);
                for (int pointIndex = 0; pointIndex < baseSlabs[slabIndex].Count; pointIndex++)
                {
                    float2 difference = movedSlabs[slabIndex][pointIndex] - (baseSlabs[slabIndex][pointIndex] + offset);
                    Assert.Less(math.length(difference), Tolerance, "slab " + slabIndex + " point " + pointIndex);
                }
            }
        }

        [Test]
        public void SameInputsGiveIdenticalOutput()
        {
            TerrainOutlineDetailSettings settings = TerrainOutlineDetailSettings.Rock;
            List<float2> control = BuildCounterClockwiseControlPolygon();

            List<float2> first = TerrainOutlineDetail.BuildDetailedOutline(control, settings, 7u);
            List<float2> second = TerrainOutlineDetail.BuildDetailedOutline(control, settings, 7u);

            Assert.AreEqual(first.Count, second.Count);
            for (int pointIndex = 0; pointIndex < first.Count; pointIndex++)
                Assert.IsTrue(first[pointIndex].Equals(second[pointIndex]), "outline point " + pointIndex);

            List<List<float2>> firstSlabs = TerrainOutlineDetail.BuildBreakawaySlabs(first, control, settings, 7u);
            List<List<float2>> secondSlabs = TerrainOutlineDetail.BuildBreakawaySlabs(second, control, settings, 7u);
            Assert.AreEqual(firstSlabs.Count, secondSlabs.Count);
            for (int slabIndex = 0; slabIndex < firstSlabs.Count; slabIndex++)
            {
                Assert.AreEqual(firstSlabs[slabIndex].Count, secondSlabs[slabIndex].Count);
                for (int pointIndex = 0; pointIndex < firstSlabs[slabIndex].Count; pointIndex++)
                    Assert.IsTrue(firstSlabs[slabIndex][pointIndex].Equals(secondSlabs[slabIndex][pointIndex]));
            }
        }

        [Test]
        public void OutputIsCounterClockwiseAndSimple()
        {
            TerrainOutlineDetailSettings[] allSettings =
            {
                TerrainOutlineDetailSettings.Rock, TerrainOutlineDetailSettings.DirtBank, TerrainOutlineDetailSettings.Shore,
            };
            List<float2>[] windings = { BuildCounterClockwiseControlPolygon(), BuildClockwiseControlPolygon() };

            for (int settingsIndex = 0; settingsIndex < allSettings.Length; settingsIndex++)
            {
                for (int windingIndex = 0; windingIndex < windings.Length; windingIndex++)
                {
                    for (uint seed = 1u; seed <= 5u; seed++)
                    {
                        List<float2> outline = TerrainOutlineDetail.BuildDetailedOutline(windings[windingIndex], allSettings[settingsIndex], seed);
                        string label = "settings " + settingsIndex + " winding " + windingIndex + " seed " + seed;
                        Assert.Greater(TerrainOutlineDetail.SignedArea(outline), 0f, label);
                        Assert.IsFalse(HasCrossingSegments(outline), label);
                    }
                }
            }
        }

        [Test]
        public void RockOutlineHasUnevenRunsAndHardCorners()
        {
            TerrainOutlineDetailSettings settings = TerrainOutlineDetailSettings.Rock;
            List<float2> control = BuildCounterClockwiseControlPolygon();

            for (uint seed = 1u; seed <= 20u; seed++)
            {
                List<float2> outline = TerrainOutlineDetail.BuildDetailedOutline(control, settings, seed);
                List<float> lengths = SegmentLengths(outline);
                float shortest = lengths.Min();
                float longest = lengths.Max();
                // Crumble caps coarse runs at 3 m and fine runs bottom out near 0.3 m, so the spread tops out near 2.7 m.
                Assert.GreaterOrEqual(longest - shortest, 1.8f, "run length spread, seed " + seed);

                List<float> turns = TurnAnglesDegrees(outline);
                int hardCornerCount = 0;
                int gentleCount = 0;
                for (int turnIndex = 0; turnIndex < turns.Count; turnIndex++)
                {
                    if (turns[turnIndex] > 30f)
                        hardCornerCount++;
                    if (turns[turnIndex] >= 3f && turns[turnIndex] <= 15f)
                        gentleCount++;
                }
                Assert.GreaterOrEqual(hardCornerCount, 4, "hard corners, seed " + seed);
                Assert.Less(gentleCount / (float)turns.Count, 0.6f, "gentle turn share, seed " + seed);
            }
        }

        [Test]
        public void OutlineCrumblesAtEveryScale()
        {
            TerrainOutlineDetailSettings settings = TerrainOutlineDetailSettings.Rock;
            settings.notchChancePerRun = 0f;
            settings.jutChancePerRun = 0f;
            settings.jitterMetres = 0f;
            List<float2> control = new List<float2> { new float2(0f, 0f), new float2(40f, 0f), new float2(40f, 30f), new float2(0f, 30f) };

            List<float2> outline = TerrainOutlineDetail.BuildDetailedOutline(control, settings, 11u);
            List<float> lengths = SegmentLengths(outline);
            List<float> turns = TurnAnglesDegrees(outline);

            Assert.GreaterOrEqual(lengths.Count(length => length < 1f) / (float)lengths.Count, 0.35f, "short segment share");
            Assert.GreaterOrEqual(lengths.Count(length => length >= 1.5f) / (float)lengths.Count, 0.1f, "long segment share");
            Assert.GreaterOrEqual(turns.Count(turn => turn > 25f), 20, "sharp turns");
        }

        // TerrainPlateau.OnEnable bounds its tiles by the smoothed control polygon plus this reach instead of building the outline;
        // an outline that reached further would leave a tile out of the plateau's first rebake after a load.
        [Test]
        public void DetailedOutlineStaysWithinThePlateauTileBoundReach()
        {
            List<float2> irregular = new List<float2>
            {
                new float2(0f, 0f), new float2(18f, -4f), new float2(34f, 3f), new float2(40f, 17f),
                new float2(30f, 24f), new float2(21f, 38f), new float2(8f, 30f), new float2(-3f, 14f),
            };
            List<List<float2>> controlPolygons = new List<List<float2>>
            {
                new List<float2> { new float2(0f, 0f), new float2(40f, 0f), new float2(40f, 30f), new float2(0f, 30f) },
                new List<float2> { new float2(0f, 0f), new float2(100f, 0f), new float2(100f, 8f), new float2(0f, 8f) },
                new List<float2> { new float2(0f, 0f), new float2(6f, 0f), new float2(3f, 5f) },
                BuildCounterClockwiseControlPolygon(),
                irregular,
            };

            float furthestReachMetres = 0f;
            foreach (List<float2> control in controlPolygons)
            {
                List<float2> smoothedControl = TerrainOutlineDetail.BuildSmoothedControlPolygon(control, TerrainOutlineDetailSettings.Shared);
                float2 smoothedMinimum = smoothedControl[0];
                float2 smoothedMaximum = smoothedControl[0];
                foreach (float2 smoothedPoint in smoothedControl)
                {
                    smoothedMinimum = math.min(smoothedMinimum, smoothedPoint);
                    smoothedMaximum = math.max(smoothedMaximum, smoothedPoint);
                }

                for (uint seed = 1u; seed <= 100u; seed++)
                {
                    foreach (float2 outlinePoint in TerrainOutlineDetail.BuildDetailedOutline(control, TerrainOutlineDetailSettings.Shared, seed))
                    {
                        float2 beyondMinimum = smoothedMinimum - outlinePoint;
                        float2 beyondMaximum = outlinePoint - smoothedMaximum;
                        furthestReachMetres = math.max(furthestReachMetres, math.cmax(math.max(beyondMinimum, beyondMaximum)));
                    }
                }
            }

            Assert.LessOrEqual(furthestReachMetres, TerrainPlateau.DetailedOutlineMaxReachBeyondSmoothedControlMetres);
        }

        [Test]
        public void DetailedOutlineHasNoHairpinSpikes()
        {
            List<float2> irregular = new List<float2>
            {
                new float2(0f, 0f), new float2(18f, -4f), new float2(34f, 3f), new float2(40f, 17f),
                new float2(30f, 24f), new float2(21f, 38f), new float2(8f, 30f), new float2(-3f, 14f),
            };
            List<List<float2>> controlPolygons = new List<List<float2>>
            {
                new List<float2> { new float2(0f, 0f), new float2(40f, 0f), new float2(40f, 30f), new float2(0f, 30f) },
                BuildCounterClockwiseControlPolygon(),
                irregular,
            };

            foreach (List<float2> control in controlPolygons)
            {
                for (uint seed = 1u; seed <= 300u; seed++)
                {
                    List<float2> outline = TerrainOutlineDetail.BuildDetailedOutline(control, TerrainOutlineDetailSettings.Shared, seed);
                    Assert.GreaterOrEqual(outline.Count, control.Count * 3, "crumble survives, seed " + seed);

                    float smallestCornerDegrees = 180f;
                    for (int vertexIndex = 0; vertexIndex < outline.Count; vertexIndex++)
                    {
                        float2 toPrevious = outline[(vertexIndex + outline.Count - 1) % outline.Count] - outline[vertexIndex];
                        float2 toNext = outline[(vertexIndex + 1) % outline.Count] - outline[vertexIndex];
                        float cosine = math.dot(toPrevious, toNext) / math.max(math.length(toPrevious) * math.length(toNext), 1e-9f);
                        smallestCornerDegrees = math.min(smallestCornerDegrees, math.degrees(math.acos(math.clamp(cosine, -1f, 1f))));
                    }
                    Assert.GreaterOrEqual(smallestCornerDegrees, TerrainOutlineDetail.MinimumOutlineCornerDegrees - 0.01f, "smallest corner, seed " + seed);
                }
            }
        }

        private static List<float2> SubdivideEveryEdge(IReadOnlyList<float2> polygon, float spacingMetres)
        {
            List<float2> dense = new List<float2>();
            for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
            {
                float2 start = polygon[pointIndex];
                float2 end = polygon[(pointIndex + 1) % polygon.Count];
                int pieceCount = math.max(1, (int)math.ceil(math.length(end - start) / spacingMetres));
                for (int pieceIndex = 0; pieceIndex < pieceCount; pieceIndex++)
                    dense.Add(math.lerp(start, end, pieceIndex / (float)pieceCount));
            }
            return dense;
        }

        private static float MeanDistanceToPolygon(IReadOnlyList<float2> points, IReadOnlyList<float2> polygon)
        {
            float sum = 0f;
            for (int pointIndex = 0; pointIndex < points.Count; pointIndex++)
            {
                float best = float.MaxValue;
                for (int segmentIndex = 0; segmentIndex < polygon.Count; segmentIndex++)
                {
                    float2 start = polygon[segmentIndex];
                    float2 segment = polygon[(segmentIndex + 1) % polygon.Count] - start;
                    float fraction = math.saturate(math.dot(points[pointIndex] - start, segment) / math.max(math.dot(segment, segment), 1e-8f));
                    best = math.min(best, math.distance(points[pointIndex], start + segment * fraction));
                }
                sum += best;
            }
            return sum / points.Count;
        }

        [Test]
        public void OutlineRaggednessDoesNotDependOnControlPointSpacing()
        {
            List<float2> sparse = new List<float2>
            {
                new float2(0f, 0f), new float2(38f, 2f), new float2(40f, 14f), new float2(30f, 25f), new float2(8f, 22f), new float2(-2f, 12f),
            };
            List<float2> dense = SubdivideEveryEdge(sparse, 2.5f);

            float sparseMeanSum = 0f;
            float denseMeanSum = 0f;
            for (uint seed = 1u; seed <= 8u; seed++)
            {
                sparseMeanSum += MeanDistanceToPolygon(TerrainOutlineDetail.BuildDetailedOutline(sparse, TerrainOutlineDetailSettings.Rock, seed), sparse);
                denseMeanSum += MeanDistanceToPolygon(TerrainOutlineDetail.BuildDetailedOutline(dense, TerrainOutlineDetailSettings.Rock, seed), sparse);
            }
            float sparseMean = sparseMeanSum / 8f;
            float denseMean = denseMeanSum / 8f;

            Assert.GreaterOrEqual(denseMean, sparseMean * 0.75f, "dense " + denseMean + " vs sparse " + sparseMean);
            // Floor lowered from 0.25: rim chunks are now rare (long gaps) so the mean deviation is smaller.
            Assert.GreaterOrEqual(denseMean, 0.15f, "dense mean deviation " + denseMean);
        }

        [Test]
        public void RimChunksAreRareAndIrregularNotAToothRow()
        {
            const float arcMetres = 300f;
            float coefficientSum = 0f;
            float chunksPer10MetresSum = 0f;
            int maxChunksInWindow = 0;
            for (uint seed = 1u; seed <= 20u; seed++)
            {
                List<float2> spans = TerrainOutlineDetail.LayArcChunkSpans(arcMetres, seed);
                List<float> spacings = new List<float>();
                for (int spanIndex = 1; spanIndex < spans.Count; spanIndex++)
                {
                    spacings.Add(spans[spanIndex].x - spans[spanIndex - 1].x);
                }
                float mean = spacings.Average();
                float variance = spacings.Select(spacing => (spacing - mean) * (spacing - mean)).Average();
                coefficientSum += math.sqrt(variance) / mean;
                chunksPer10MetresSum += spans.Count / (arcMetres / 10f);
                for (int spanIndex = 0; spanIndex < spans.Count; spanIndex++)
                {
                    int inWindow = spans.Count(span => span.x >= spans[spanIndex].x && span.x < spans[spanIndex].x + 20f);
                    maxChunksInWindow = math.max(maxChunksInWindow, inWindow);
                }
            }
            float meanCoefficient = coefficientSum / 20f;
            float meanChunksPer10Metres = chunksPer10MetresSum / 20f;

            Assert.GreaterOrEqual(meanCoefficient, 0.6f, "start spacing CV " + meanCoefficient + " (old constants gave ~0.23, a periodic tooth row)");
            Assert.LessOrEqual(meanChunksPer10Metres, 1.5f, "chunks per 10 m " + meanChunksPer10Metres + " (old constants gave ~1.85)");
            Assert.LessOrEqual(maxChunksInWindow, 5, "densest 20 m window held " + maxChunksInWindow + " chunks (old constants gave ~5)");
        }

        [Test]
        public void JutsHaveSlantedSidesAndAreShallowerThanTheyAreWide()
        {
            int jutCount = 0;
            for (uint seed = 1u; seed <= 200u; seed++)
            {
                float width = 0.8f + 4.2f * ((seed % 17u) / 16f);
                TerrainOutlineDetail.ArcChunkShapeSample sample = TerrainOutlineDetail.SampleArcChunkShape(width, seed);
                if (!sample.isJut)
                {
                    continue;
                }
                jutCount++;
                Assert.LessOrEqual(sample.depth, sample.width * 0.35f + 1e-4f, "seed " + seed + " jut depth " + sample.depth + " width " + sample.width);
                Assert.GreaterOrEqual(sample.steepSideLength, sample.depth * 0.9f - 1e-4f, "seed " + seed + " steep side " + sample.steepSideLength + " depth " + sample.depth);
            }
            Assert.Greater(jutCount, 60, "too few juts sampled to mean anything: " + jutCount);
        }

        [Test]
        public void ShoreOutlineKeepsHardCornersLikeRock()
        {
            // A14: sand and shore read rocky, never round or evenly wavy.
            TerrainOutlineDetailSettings settings = TerrainOutlineDetailSettings.Shore;
            List<float2> control = BuildCounterClockwiseControlPolygon();

            for (uint seed = 1u; seed <= 20u; seed++)
            {
                List<float2> outline = TerrainOutlineDetail.BuildDetailedOutline(control, settings, seed);
                List<float> turns = TurnAnglesDegrees(outline);
                int hardCornerCount = 0;
                int gentleCount = 0;
                for (int turnIndex = 0; turnIndex < turns.Count; turnIndex++)
                {
                    if (turns[turnIndex] > 30f)
                        hardCornerCount++;
                    if (turns[turnIndex] >= 3f && turns[turnIndex] <= 15f)
                        gentleCount++;
                }
                Assert.GreaterOrEqual(hardCornerCount, 4, "shore hard corners, seed " + seed);
                Assert.Less(gentleCount / (float)turns.Count, 0.6f, "shore gentle turn share, seed " + seed);
            }
        }
    }
}
