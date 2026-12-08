using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class HouseholdPanicRuleTests
    {
        [Test]
        public void ZombifiedRelativeRuleOnlyHoldsForTheSameNonZeroHouseholdWhenUndead()
        {
            Assert.IsTrue(FleeAwarenessSystem.IsZombifiedRelative(7, 7, true));
            Assert.IsFalse(FleeAwarenessSystem.IsZombifiedRelative(7, 7, false));
            Assert.IsFalse(FleeAwarenessSystem.IsZombifiedRelative(7, 8, true));
            Assert.IsFalse(FleeAwarenessSystem.IsZombifiedRelative(0, 0, true));
        }
    }
}
