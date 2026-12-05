using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainLookWindPreviewTests
    {
        private const float Tolerance = 0.0001f;
        private const float GustDuration = 3f;

        private static TerrainLookWindValues MakeBaseline()
        {
            TerrainLookWindValues baseline = new TerrainLookWindValues();
            baseline.directionDegrees = 135f;
            baseline.strength = 0.2f;
            baseline.gustiness = 0.4f;
            return baseline;
        }

        private static TerrainLookWindValues MakePreview()
        {
            TerrainLookWindValues preview = new TerrainLookWindValues();
            preview.directionDegrees = 270f;
            preview.strength = 0.7f;
            preview.gustiness = 0.1f;
            return preview;
        }

        private static void AssertValuesEqual(TerrainLookWindValues expected, TerrainLookWindValues actual)
        {
            Assert.AreEqual(expected.directionDegrees, actual.directionDegrees, Tolerance);
            Assert.AreEqual(expected.strength, actual.strength, Tolerance);
            Assert.AreEqual(expected.gustiness, actual.gustiness, Tolerance);
        }

        [Test]
        public void MidGust_ReachesFullStrengthAndKeepsDirection()
        {
            TerrainLookWindValues baseline = MakeBaseline();

            TerrainLookWindValues gust = TerrainLookWindPreview.ComputeGustValues(baseline, GustDuration * 0.5f, GustDuration);

            Assert.AreEqual(1f, gust.strength, Tolerance);
            Assert.AreEqual(1f, gust.gustiness, Tolerance);
            Assert.Greater(gust.strength, baseline.strength);
            Assert.AreEqual(baseline.directionDegrees, gust.directionDegrees, Tolerance);
        }

        [Test]
        public void GustAtOrPastDuration_ReturnsBaselineExactly()
        {
            TerrainLookWindValues baseline = MakeBaseline();

            AssertValuesEqual(baseline, TerrainLookWindPreview.ComputeGustValues(baseline, GustDuration, GustDuration));
            AssertValuesEqual(baseline, TerrainLookWindPreview.ComputeGustValues(baseline, GustDuration + 5f, GustDuration));
            AssertValuesEqual(baseline, TerrainLookWindPreview.ComputeGustValues(baseline, 0f, GustDuration));
        }

        [Test]
        public void GustEnded_WithPreviewActive_ReturnsPreviewValues()
        {
            TerrainLookWindValues preview = MakePreview();

            bool overridden = TerrainLookWindPreview.TryResolveOverride(
                true, preview, true, MakeBaseline(), GustDuration + 0.1f, GustDuration, out TerrainLookWindValues resolved);

            Assert.IsTrue(overridden);
            AssertValuesEqual(preview, resolved);
        }

        [Test]
        public void GustEnded_WithoutPreview_ClearsOverride()
        {
            bool overridden = TerrainLookWindPreview.TryResolveOverride(
                false, MakePreview(), true, MakeBaseline(), GustDuration, GustDuration, out TerrainLookWindValues resolved);

            Assert.IsFalse(overridden);
        }

        [Test]
        public void GustRunning_BeatsPreview()
        {
            TerrainLookWindValues baseline = MakeBaseline();

            bool overridden = TerrainLookWindPreview.TryResolveOverride(
                true, MakePreview(), true, baseline, GustDuration * 0.5f, GustDuration, out TerrainLookWindValues resolved);

            Assert.IsTrue(overridden);
            Assert.AreEqual(1f, resolved.strength, Tolerance);
            Assert.AreEqual(baseline.directionDegrees, resolved.directionDegrees, Tolerance);
        }
    }
}
