using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainPlateauFootprintTests
    {
        private static TerrainPlateauFootprint EmptyFootprint()
        {
            return new TerrainPlateauFootprint(new float2(-40f, -40f), new float2(40f, 40f));
        }

        private static float2[] Rectangle(float minimumX, float minimumZ, float maximumX, float maximumZ)
        {
            return new[] { new float2(minimumX, minimumZ), new float2(maximumX, minimumZ), new float2(maximumX, maximumZ), new float2(minimumX, maximumZ) };
        }

        [Test]
        public void ARoundDabTracesToOneCounterClockwiseOutlineWithAPointEveryFewMetres()
        {
            const float RadiusMetres = 10f;
            TerrainPlateauFootprint footprint = EmptyFootprint();
            footprint.StampDisc(new float2(3f, -2f), RadiusMetres, true);

            List<List<float2>> outlines = footprint.TraceControlOutlines();

            Assert.AreEqual(1, outlines.Count);
            List<float2> outline = outlines[0];
            Assert.Greater(TerrainPlateauFootprint.SignedArea(outline), 0f, "counter-clockwise");
            int expectedPointCount = (int)math.round(2f * math.PI * RadiusMetres / TerrainPlateauFootprint.ControlPointSpacingMetres);
            Assert.AreEqual(expectedPointCount, outline.Count, 1);
            foreach (float2 point in outline)
                Assert.AreEqual(RadiusMetres, math.distance(point, new float2(3f, -2f)), 0.75f, "control points sit on the dab's edge");
        }

        [Test]
        public void ACarveRightThroughMakesTwoOutlinesLargestFirst()
        {
            TerrainPlateauFootprint footprint = EmptyFootprint();
            footprint.StampPolygon(Rectangle(-20f, -10f, 20f, 10f), true);
            footprint.StampStroke(new[] { new float2(8f, -16f), new float2(8f, 16f) }, 2f, false);

            List<List<float2>> outlines = footprint.TraceControlOutlines();

            Assert.AreEqual(2, outlines.Count);
            float largerArea = TerrainPlateauFootprint.SignedArea(outlines[0]);
            float smallerArea = TerrainPlateauFootprint.SignedArea(outlines[1]);
            Assert.Greater(largerArea, smallerArea);
            // West piece 26 x 20, east piece 10 x 20, each a little under because the traced corners are rounded.
            Assert.AreEqual(520f, largerArea, 40f);
            Assert.AreEqual(200f, smallerArea, 30f);
        }

        [Test]
        public void ACarveThatDoesNotReachTheEdgeLeavesThePlateauWhole()
        {
            TerrainPlateauFootprint footprint = EmptyFootprint();
            footprint.StampPolygon(Rectangle(-20f, -10f, 20f, 10f), true);
            footprint.StampDisc(float2.zero, 3f, false);

            List<List<float2>> outlines = footprint.TraceControlOutlines();

            Assert.AreEqual(1, outlines.Count, "the hole is not an outline");
            Assert.AreEqual(800f, TerrainPlateauFootprint.SignedArea(outlines[0]), 50f);
        }

        [Test]
        public void AStrokeThatJoinsTwoShapesMakesOneOutline()
        {
            TerrainPlateauFootprint footprint = EmptyFootprint();
            footprint.StampPolygon(Rectangle(-30f, -6f, -12f, 6f), true);
            footprint.StampPolygon(Rectangle(12f, -6f, 30f, 6f), true);
            Assert.AreEqual(2, footprint.TraceControlOutlines().Count);

            // Dabs 24 m apart with a 3 m radius: the stroke must fill the gap between them.
            footprint.StampStroke(new[] { new float2(-12f, 0f), new float2(12f, 0f) }, 3f, true);

            Assert.AreEqual(1, footprint.TraceControlOutlines().Count);
        }
    }
}
