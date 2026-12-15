using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GroundPlantScaleTests
    {
        private const float MaxScale = 3f;
        private const float Tolerance = 1e-4f;
        private const float OnFootCloseViewDistance = 16.5f;
        private const float CaravanCloseViewDistance = 57f;

        [TestCase(0.25f, 1f, 1f)]
        [TestCase(0.12f, 1f, 2.5f)]
        [TestCase(0.5f, 0.6f, 3f)]
        [TestCase(0.05f, 1f, 1.7f)]
        public void CoveredGroundStaysConstantAcrossPresenceValues(float presence, float zoomedOut, float distanceScale)
        {
            float shareKept = GroundPlantScale.ShareKept(presence, zoomedOut, distanceScale);
            float zoomShare = GroundPlantScale.ZoomShare(presence, zoomedOut);
            float size = GroundPlantScale.SizeOfKept(distanceScale, 1f, zoomShare);
            Assert.AreEqual(1f, shareKept * size * size, Tolerance);
        }

        [Test]
        public void CoverageDialScalesCoveredGround()
        {
            float zoomShare = GroundPlantScale.ZoomShare(0.25f, 1f);
            float shareKept = GroundPlantScale.ShareKept(0.25f, 1f, 1f);
            float size = GroundPlantScale.SizeOfKept(1f, 0.5f, zoomShare);
            Assert.AreEqual(0.5f, shareKept * size * size, Tolerance);
        }

        [TestCase(OnFootCloseViewDistance)]
        [TestCase(CaravanCloseViewDistance)]
        public void CloseViewAtFocusKeepsEveryCardAtNaturalSize(float closeViewDistance)
        {
            float reference = GroundPlantScale.ReferenceDistance(closeViewDistance, ConstGameData.Grass.GROUND_PLANT_MINIMUM_REFERENCE_DISTANCE_METRES);
            float distanceScale = GroundPlantScale.DistanceScale(closeViewDistance, reference, MaxScale);
            float zoomShare = GroundPlantScale.ZoomShare(0.12f, 0f);
            Assert.AreEqual(1f, GroundPlantScale.ShareKept(0.12f, 0f, distanceScale), Tolerance);
            Assert.AreEqual(1f, GroundPlantScale.SizeOfKept(distanceScale, 1f, zoomShare), Tolerance);
        }

        [Test]
        public void OnFootReferenceStaysAtTheTunedMinimum()
        {
            Assert.AreEqual(40f, GroundPlantScale.ReferenceDistance(OnFootCloseViewDistance, 40f), Tolerance);
            Assert.AreEqual(CaravanCloseViewDistance, GroundPlantScale.ReferenceDistance(CaravanCloseViewDistance, 40f), Tolerance);
        }

        [Test]
        public void FullZoomOutGivesTheSameShareAndSizeInBothModesAtTheSameCardDistanceInReferenceUnits()
        {
            float onFootReference = GroundPlantScale.ReferenceDistance(OnFootCloseViewDistance, 40f);
            float caravanReference = GroundPlantScale.ReferenceDistance(CaravanCloseViewDistance, 40f);
            float cardDistanceInReferenceUnits = 2.2f;
            float onFootScale = GroundPlantScale.DistanceScale(cardDistanceInReferenceUnits * onFootReference, onFootReference, MaxScale);
            float caravanScale = GroundPlantScale.DistanceScale(cardDistanceInReferenceUnits * caravanReference, caravanReference, MaxScale);
            float zoomShare = GroundPlantScale.ZoomShare(0.25f, 1f);
            Assert.AreEqual(GroundPlantScale.ShareKept(0.25f, 1f, onFootScale), GroundPlantScale.ShareKept(0.25f, 1f, caravanScale), Tolerance);
            Assert.AreEqual(GroundPlantScale.SizeOfKept(onFootScale, 1f, zoomShare), GroundPlantScale.SizeOfKept(caravanScale, 1f, zoomShare), Tolerance);
            Assert.AreEqual(0.25f / (2.2f * 2.2f), GroundPlantScale.ShareKept(0.25f, 1f, onFootScale), Tolerance);
        }

        [Test]
        public void WheatGrowsTwoTimesAndGrassAboutTwoPointNineTimesAtFullZoomOut()
        {
            Assert.AreEqual(2f, GroundPlantScale.SizeOfKept(1f, 1f, GroundPlantScale.ZoomShare(0.25f, 1f)), Tolerance);
            Assert.AreEqual(2.887f, GroundPlantScale.SizeOfKept(1f, 1f, GroundPlantScale.ZoomShare(0.12f, 1f)), 0.001f);
        }
    }
}
