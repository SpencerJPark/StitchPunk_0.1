using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainSurfaceFieldTests
    {
        private static float2[] Rectangle(float minimumX, float minimumZ, float maximumX, float maximumZ)
        {
            return new[]
            {
                new float2(minimumX, minimumZ), new float2(maximumX, minimumZ),
                new float2(maximumX, maximumZ), new float2(minimumX, maximumZ)
            };
        }

        private static TerrainSurfacePlateauInput Plateau(float2[] outline, float heightMetres, int parentIndex, int stableId)
        {
            return new TerrainSurfacePlateauInput
            {
                outlineWorld = outline, heightMetres = heightMetres, parentIndex = parentIndex, ledgeMetres = 3f, stableId = stableId
            };
        }

        private static float DistanceToBoundary(float2 point, IReadOnlyList<float2> outline)
        {
            float nearest = float.MaxValue;
            for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            {
                float2 segmentStart = outline[pointIndex];
                float2 segment = outline[(pointIndex + 1) % outline.Count] - segmentStart;
                float along = math.saturate(math.dot(point - segmentStart, segment) / math.lengthsq(segment));
                nearest = math.min(nearest, math.distance(point, segmentStart + segment * along));
            }
            return nearest;
        }

        [Test]
        public void SeamBakedFromBothTilesGivesIdenticalOffsets()
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                Plateau(Rectangle(48f, -30f, 100f, 30f), 6f, -1, 0),
                Plateau(Rectangle(60f, -10f, 90f, 10f), 3f, 0, 1),
                Plateau(Rectangle(70f, 33f, 130f, 48f), 5f, -1, 2),
                // Sticks out of its parent into tile A; only the parent's clamp keeps it away from the seam.
                Plateau(Rectangle(40f, 36f, 100f, 45f), 2f, 2, 3)
            };
            List<TerrainSurfaceRampInput> ramps = new List<TerrainSurfaceRampInput>
            {
                new TerrainSurfaceRampInput
                {
                    plateauIndex = 0, edgePointWorld = new float2(48f, 0f), outwardDirection = new float2(-1f, 0f),
                    widthMetres = 6f, runMetres = 10f, protrudes = true
                }
            };

            TerrainSurfaceField tileA = TerrainSurfaceField.BuildForRect(plateaus, ramps, new float2(-50f, -50f), new float2(50f, 50f), 4f);
            TerrainSurfaceField tileB = TerrainSurfaceField.BuildForRect(plateaus, ramps, new float2(50f, -50f), new float2(150f, 50f), 4f);

            for (int sampleIndex = 0; sampleIndex < 200; sampleIndex++)
            {
                float2 point = new float2(50f, -50f + 100f * sampleIndex / 199f);
                Assert.AreEqual(tileB.OffsetAt(point), tileA.OffsetAt(point), "z=" + point.y);
            }
        }

        [Test]
        public void AlongWallRampClimbsFromTheGroundToTheTopAndEndsOnALevelLanding()
        {
            // Counter-clockwise, a point every 2 m: the path is built on the outline's own points.
            List<float2> outlinePoints = new List<float2>();
            for (float alongX = 0f; alongX < 40f; alongX += 2f) outlinePoints.Add(new float2(alongX, 0f));
            for (float alongZ = 0f; alongZ < 30f; alongZ += 2f) outlinePoints.Add(new float2(40f, alongZ));
            for (float alongX = 40f; alongX > 0f; alongX -= 2f) outlinePoints.Add(new float2(alongX, 30f));
            for (float alongZ = 30f; alongZ > 0f; alongZ -= 2f) outlinePoints.Add(new float2(0f, alongZ));
            const float plateauHeightMetres = 6f;
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput> { Plateau(outlinePoints.ToArray(), plateauHeightMetres, -1, 0) };
            List<TerrainSurfaceRampInput> ramps = new List<TerrainSurfaceRampInput>
            {
                new TerrainSurfaceRampInput
                {
                    plateauIndex = 0, edgePointWorld = new float2(10f, 0f), widthMetres = 3f, runMetres = 15f,
                    kind = TerrainRampKind.AlongWall, runsClockwise = false
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, ramps);
            Assert.AreEqual(1, field.RampCount);

            float2[] footprint = field.GetRampFootprintOutline(0);
            int rungCount = footprint.Length / 2;
            float previousOffset = -1f;
            int rungsLevelWithTheTop = 0;
            for (int rungIndex = 0; rungIndex < rungCount; rungIndex++)
            {
                float2 wallPoint = footprint[rungIndex];
                float2 outerPoint = footprint[footprint.Length - 1 - rungIndex];
                Assert.AreEqual(3f, math.distance(wallPoint, outerPoint), 0.01f, "path width at rung " + rungIndex);
                TerrainSurfaceSample sample = field.Sample(math.lerp(wallPoint, outerPoint, 0.5f));
                Assert.IsTrue(sample.onRamp, "rung " + rungIndex);
                Assert.GreaterOrEqual(sample.offsetMetres, previousOffset - 1e-4f, "the path dips at rung " + rungIndex);
                previousOffset = sample.offsetMetres;
                if (sample.offsetMetres > plateauHeightMetres - 1e-3f) rungsLevelWithTheTop++;
                // Outside the path the ground is untouched, so its outer side is a wall of the path's own height.
                Assert.AreEqual(0f, field.OffsetAt(math.lerp(wallPoint, outerPoint, 1.2f)), 1e-4f, "beyond rung " + rungIndex);
            }
            Assert.AreEqual(0f, field.OffsetAt(math.lerp(footprint[0], footprint[footprint.Length - 1], 0.5f)), 1e-3f, "the foot is at ground level");
            Assert.AreEqual(plateauHeightMetres, previousOffset, 1e-3f, "the top is level with the plateau");
            Assert.GreaterOrEqual(rungsLevelWithTheTop, 2, "a unit needs a level landing to step onto the plateau");
            Assert.GreaterOrEqual(field.AlongWallPathLengthMetres(0), 15f + TerrainSurfaceField.AlongWallLandingMetres - 0.01f);
        }

        [Test]
        public void AlongWallRampIntoAPitStartsOnALevelLandingAtGroundLevelAndEndsOnThePitFloor()
        {
            List<float2> outlinePoints = new List<float2>();
            for (float alongX = 0f; alongX < 40f; alongX += 2f) outlinePoints.Add(new float2(alongX, 0f));
            for (float alongZ = 0f; alongZ < 30f; alongZ += 2f) outlinePoints.Add(new float2(40f, alongZ));
            for (float alongX = 40f; alongX > 0f; alongX -= 2f) outlinePoints.Add(new float2(alongX, 30f));
            for (float alongZ = 30f; alongZ > 0f; alongZ -= 2f) outlinePoints.Add(new float2(0f, alongZ));
            const float pitDepthMetres = 4f;
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput> { Plateau(outlinePoints.ToArray(), -pitDepthMetres, -1, 0) };
            List<TerrainSurfaceRampInput> ramps = new List<TerrainSurfaceRampInput>
            {
                new TerrainSurfaceRampInput
                {
                    plateauIndex = 0, edgePointWorld = new float2(10f, 0f), widthMetres = 3f, runMetres = 10f,
                    kind = TerrainRampKind.AlongWall, runsClockwise = false
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, ramps);

            float2[] footprint = field.GetRampFootprintOutline(0);
            int rungCount = footprint.Length / 2;
            float previousOffset = 1f;
            int rungsLevelWithTheGround = 0;
            for (int rungIndex = 0; rungIndex < rungCount; rungIndex++)
            {
                float2 pathMiddle = math.lerp(footprint[rungIndex], footprint[footprint.Length - 1 - rungIndex], 0.5f);
                Assert.Greater(pathMiddle.y, 0f, "the path into a pit runs inside the pit, rung " + rungIndex);
                float offset = field.OffsetAt(pathMiddle);
                Assert.LessOrEqual(offset, previousOffset + 1e-4f, "the path climbs again at rung " + rungIndex);
                previousOffset = offset;
                if (offset > -1e-3f) rungsLevelWithTheGround++;
            }
            // The ground outside the pit is what the path's top must be level with, for long enough to step across the rim.
            Assert.GreaterOrEqual(rungsLevelWithTheGround, 2, "no level stretch at ground level: nothing can step off the top of the path");
            Assert.AreEqual(-pitDepthMetres, previousOffset, 1e-3f, "the path ends on the pit floor");
        }

        [Test]
        public void RampsNeverStepByWallThresholdAlongTheirFootprint()
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                Plateau(Rectangle(-50f, -50f, 50f, 50f), 6f, -1, 0)
            };
            List<TerrainSurfaceRampInput> ramps = new List<TerrainSurfaceRampInput>
            {
                new TerrainSurfaceRampInput
                {
                    plateauIndex = 0, edgePointWorld = new float2(50f, -20f), outwardDirection = new float2(1f, 0f),
                    widthMetres = 6f, runMetres = 12f, protrudes = true
                },
                new TerrainSurfaceRampInput
                {
                    plateauIndex = 0, edgePointWorld = new float2(-50f, 20f), outwardDirection = new float2(-1f, 0f),
                    widthMetres = 6f, runMetres = 12f, protrudes = false
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, ramps);

            foreach (TerrainSurfaceRampInput ramp in ramps)
            {
                float2 across = new float2(-ramp.outwardDirection.y, ramp.outwardDirection.x);
                float startT = (ramp.protrudes ? -TerrainSurfaceField.RampInnerOverlapMetres : -ramp.runMetres) - 2f;
                float endT = (ramp.protrudes ? ramp.runMetres : TerrainSurfaceField.RampInnerOverlapMetres) + 2f;
                float halfWidth = ramp.widthMetres * 0.5f;
                foreach (float acrossOffset in new[] { 0f, halfWidth - 0.3f, -(halfWidth - 0.3f) })
                {
                    float previousOffset = float.NaN;
                    float maximumStep = 0f;
                    for (float distance = startT; distance <= endT; distance += 0.25f)
                    {
                        float2 point = ramp.edgePointWorld + ramp.outwardDirection * distance + across * acrossOffset;
                        float offset = field.OffsetAt(point);
                        if (!float.IsNaN(previousOffset))
                            maximumStep = math.max(maximumStep, math.abs(offset - previousOffset));
                        previousOffset = offset;
                    }
                    Assert.Less(maximumStep, TerrainSurfaceField.WallThresholdMetres, "protrudes=" + ramp.protrudes + " across=" + acrossOffset);
                }
            }
        }

        [Test]
        public void ChildOutlineIsClampedInsideParentByTheLedge()
        {
            float2[] childOutline =
            {
                new float2(-5f, -5f), new float2(20f, 2f), new float2(45f, 20f), new float2(20f, 38f),
                new float2(10f, 20f), new float2(0f, 45f), new float2(39f, 39f)
            };
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                Plateau(Rectangle(0f, 0f, 40f, 40f), 5f, -1, 0),
                Plateau(childOutline, 2f, 0, 1)
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());

            IReadOnlyList<float2> parentResolved = field.ResolvedOutline(0);
            IReadOnlyList<float2> childResolved = field.ResolvedOutline(1);
            Assert.AreEqual(childOutline.Length, childResolved.Count);
            for (int pointIndex = 0; pointIndex < childResolved.Count; pointIndex++)
            {
                float2 point = childResolved[pointIndex];
                Assert.That(point.x > 0f && point.x < 40f && point.y > 0f && point.y < 40f, "point " + pointIndex + " outside parent: " + point);
                Assert.GreaterOrEqual(DistanceToBoundary(point, parentResolved), 3f - 1e-3f, "point " + pointIndex);
            }
        }
    }
}
