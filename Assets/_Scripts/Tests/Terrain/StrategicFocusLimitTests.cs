using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class StrategicFocusLimitTests
    {
        private const float ToleranceMetres = 1.0f;
        private const float PitchDegrees = 28f;
        private const float DistanceMetres = 510f;
        private const float VerticalFieldOfViewDegrees = 20f;
        private const float FarClipMetres = 4000f;
        private const float SeaReachMetres = 4000f;

        private static float4 ComputeTodaysFootprint()
        {
            float pitchRadians = math.radians(PitchDegrees);
            float3 offset = new float3(0f, DistanceMetres * math.sin(pitchRadians), -DistanceMetres * math.cos(pitchRadians));
            return StrategicFocusLimit.ComputeGroundFootprintExtents(offset, VerticalFieldOfViewDegrees, 16f / 9f, FarClipMetres);
        }

        private static TerrainWorldBounds MakeSeaAndRidgeWorld(float backdropDistanceMetres)
        {
            return new TerrainWorldBounds
            {
                landMinMetres = new float2(-550f, -550f),
                landMaxMetres = new float2(550f, 550f),
                seaEdges = (byte)(TerrainWorldEdges.South | TerrainWorldEdges.East | TerrainWorldEdges.West),
                horizonEdge = TerrainWorldEdges.North,
                horizonBackdropDistanceMetres = backdropDistanceMetres,
            };
        }

        [Test]
        public void TodaysRig_FootprintMatchesTheHandDerivedExtents()
        {
            float4 footprint = ComputeTodaysFootprint();

            Assert.AreEqual(-239.1f, footprint.x, ToleranceMetres);
            Assert.AreEqual(-143.6f, footprint.y, ToleranceMetres);
            Assert.AreEqual(239.1f, footprint.z, ToleranceMetres);
            Assert.AreEqual(286.5f, footprint.w, ToleranceMetres);
        }

        [Test]
        public void FootprintIsMirroredAcrossTheViewAxis()
        {
            float4 footprint = ComputeTodaysFootprint();

            Assert.AreEqual(-footprint.z, footprint.x, 0.01f);
        }

        [Test]
        public void BareLandWorld_FocusIsInsetByTheFootprint()
        {
            bool fits = StrategicFocusLimit.TryComputeFocusRectangle(
                new float2(-550f, -550f), new float2(550f, 550f), float4.zero, ComputeTodaysFootprint(),
                out float2 focusMin, out float2 focusMax);

            Assert.IsTrue(fits);
            Assert.AreEqual(-310.9f, focusMin.x, ToleranceMetres);
            Assert.AreEqual(-406.4f, focusMin.y, ToleranceMetres);
            Assert.AreEqual(310.9f, focusMax.x, ToleranceMetres);
            Assert.AreEqual(263.5f, focusMax.y, ToleranceMetres);
        }

        [Test]
        public void SeaAndRidgeWorld_FocusReachesTheLandEdgeButNeverLeavesIt()
        {
            TerrainWorldBounds bounds = MakeSeaAndRidgeWorld(300f);

            float4 reach = StrategicFocusLimit.ComputeDrawnReachBeyondLand(bounds, SeaReachMetres);
            bool fits = StrategicFocusLimit.TryComputeFocusRectangle(
                bounds.landMinMetres, bounds.landMaxMetres, reach, ComputeTodaysFootprint(),
                out float2 focusMin, out float2 focusMax);

            Assert.AreEqual(new float4(4000f, 4000f, 4000f, 300f), reach);
            Assert.IsTrue(fits);
            Assert.AreEqual(-550f, focusMin.x, ToleranceMetres);
            Assert.AreEqual(-550f, focusMin.y, ToleranceMetres);
            Assert.AreEqual(550f, focusMax.x, ToleranceMetres);
            Assert.AreEqual(550f, focusMax.y, ToleranceMetres);
        }

        [Test]
        public void ShortBackdrop_PullsTheNorthLimitIn()
        {
            TerrainWorldBounds bounds = MakeSeaAndRidgeWorld(100f);

            float4 reach = StrategicFocusLimit.ComputeDrawnReachBeyondLand(bounds, SeaReachMetres);
            bool fits = StrategicFocusLimit.TryComputeFocusRectangle(
                bounds.landMinMetres, bounds.landMaxMetres, reach, ComputeTodaysFootprint(),
                out float2 focusMin, out float2 focusMax);

            Assert.IsTrue(fits);
            Assert.AreEqual(363.5f, focusMax.y, ToleranceMetres);
            Assert.AreEqual(-550f, focusMin.x, ToleranceMetres);
            Assert.AreEqual(-550f, focusMin.y, ToleranceMetres);
            Assert.AreEqual(550f, focusMax.x, ToleranceMetres);
        }

        [Test]
        public void WorldNarrowerThanTheView_CollapsesToTheCentreAndReportsIt()
        {
            bool fits = StrategicFocusLimit.TryComputeFocusRectangle(
                new float2(-150f, -150f), new float2(150f, 150f), float4.zero, ComputeTodaysFootprint(),
                out float2 focusMin, out float2 focusMax);

            Assert.IsFalse(fits);
            Assert.AreEqual(0f, focusMin.x, 0.01f);
            Assert.AreEqual(0f, focusMax.x, 0.01f);
            Assert.AreEqual(0f, focusMin.y, 0.01f);
            Assert.AreEqual(0f, focusMax.y, 0.01f);
        }

        [Test]
        public void ClampFocus_ClampsXAndZAndKeepsHeight()
        {
            float3 clamped = StrategicFocusLimit.ClampFocus(
                new float3(900f, 12f, -900f), new float2(-310.9f, -406.4f), new float2(310.9f, 263.5f));

            Assert.AreEqual(310.9f, clamped.x, 0.01f);
            Assert.AreEqual(12f, clamped.y, 0.01f);
            Assert.AreEqual(-406.4f, clamped.z, 0.01f);
        }
    }
}
