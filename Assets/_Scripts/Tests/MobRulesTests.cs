using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class MobRulesTests
    {
        [Test]
        public void Incident_AddsKillAmountWhenLethalAndHitAmountOtherwise()
        {
            Assert.AreEqual(15f, MobRules.OutrageAfterIncident(5f, true, 10f, 1f), 0.0001f);
            Assert.AreEqual(6f, MobRules.OutrageAfterIncident(5f, false, 10f, 1f), 0.0001f);
        }

        [Test]
        public void Decay_NeverGoesBelowZero_AndRemovesDeltaTimesRateAbove()
        {
            Assert.AreEqual(0f, MobRules.OutrageAfterDecay(1f, 10f, 2f), 0.0001f);
            Assert.AreEqual(4f, MobRules.OutrageAfterDecay(10f, 3f, 2f), 0.0001f);
        }

        [Test]
        public void Reinforcements_CountPendingSpawns_AndNeverGoNegative()
        {
            Assert.AreEqual(0, MobRules.ReinforcementsToSpawn(30, 10, 40));
            Assert.AreEqual(5, MobRules.ReinforcementsToSpawn(30, 5, 40));
            Assert.AreEqual(0, MobRules.ReinforcementsToSpawn(45, 3, 40));
        }

        [Test]
        public void ShouldBreak_TrueAtExactlyHalfDead_FalseAboveAndForEmptyMob()
        {
            Assert.IsTrue(MobRules.ShouldBreak(20, 40, 0.5f));
            Assert.IsFalse(MobRules.ShouldBreak(21, 40, 0.5f));
            Assert.IsFalse(MobRules.ShouldBreak(0, 0, 0.5f));
        }
    }
}
