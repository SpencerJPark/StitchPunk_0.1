using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class SimulationTierRulesTests
    {
        [Test]
        public void ZoomScaleIsOneAtZeroMixAndZeroAtAndPastTheSetting()
        {
            Assert.AreEqual(1f, SimulationTierRules.RadiusScaleForStrategicMix(0f, 0.5f), 1e-5f);
            Assert.AreEqual(0f, SimulationTierRules.RadiusScaleForStrategicMix(0.5f, 0.5f), 1e-5f);
            Assert.AreEqual(0f, SimulationTierRules.RadiusScaleForStrategicMix(0.9f, 0.5f), 1e-5f);
        }

        [Test]
        public void FullUnitBetweenEnterAndDropRadiusKeepsFullButPuppetDoesNotBecomeFull()
        {
            Assert.AreEqual(SimulationTier.Full,
                SimulationTierRules.WantedTier(45f, SimulationTier.Full, 40f, 90f, 1.25f));
            Assert.AreEqual(SimulationTier.Puppet,
                SimulationTierRules.WantedTier(45f, SimulationTier.Puppet, 40f, 90f, 1.25f));
        }

        [Test]
        public void PuppetUnitBetweenEnterAndDropRadiusKeepsPuppetButCrowdDoesNotBecomePuppet()
        {
            Assert.AreEqual(SimulationTier.Puppet,
                SimulationTierRules.WantedTier(100f, SimulationTier.Puppet, 40f, 90f, 1.25f));
            Assert.AreEqual(SimulationTier.Crowd,
                SimulationTierRules.WantedTier(100f, SimulationTier.Crowd, 40f, 90f, 1.25f));
        }

        [Test]
        public void ZeroRadiusGivesCrowdEvenAtDistanceZero()
        {
            Assert.AreEqual(SimulationTier.Crowd,
                SimulationTierRules.WantedTier(0f, SimulationTier.Full, 0f, 0f, 1.25f));
        }

        [Test]
        public void FullSlotRankSortsPinnedThenTargetingThenFightingThenNearest()
        {
            float pinnedFar = SimulationTierRules.FullSlotRank(true, false, false, 500f);
            float targetingNear = SimulationTierRules.FullSlotRank(false, true, false, 1f);
            float fightingNear = SimulationTierRules.FullSlotRank(false, false, true, 1f);
            float plainNearest = SimulationTierRules.FullSlotRank(false, false, false, 0f);
            Assert.Less(pinnedFar, targetingNear);
            Assert.Less(targetingNear, fightingNear);
            Assert.Less(fightingNear, plainNearest);
        }

        [Test]
        public void BrainCostWeightScalesWithSizeAndRespectsMinimumAndZeroLargest()
        {
            Assert.AreEqual(1f, SimulationTierRules.BrainCostWeight(20, 20, 0.1f), 1e-5f);
            Assert.AreEqual(0.25f, SimulationTierRules.BrainCostWeight(5, 20, 0.1f), 1e-5f);
            Assert.AreEqual(0.1f, SimulationTierRules.BrainCostWeight(1, 100, 0.1f), 1e-5f);
            Assert.AreEqual(1f, SimulationTierRules.BrainCostWeight(5, 0, 0.1f), 1e-5f);
        }
    }
}
