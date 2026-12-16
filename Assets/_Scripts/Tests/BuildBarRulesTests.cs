using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class BuildBarRulesTests
    {
        [Test]
        public void AfterAPick_StaysDownUntilTheCursorLeavesTheZone_ThenRaisesAgain()
        {
            bool loweredByPick = BuildBarRules.StaysLoweredAfterPick(true, true);
            Assert.IsFalse(BuildBarRules.IsRaised(false, true, loweredByPick));

            loweredByPick = BuildBarRules.StaysLoweredAfterPick(loweredByPick, false);
            loweredByPick = BuildBarRules.StaysLoweredAfterPick(loweredByPick, true);
            Assert.IsTrue(BuildBarRules.IsRaised(false, true, loweredByPick));
        }

        [Test]
        public void HoldingTheKey_RaisesTheBarAnywhere_EvenAfterAPick()
        {
            Assert.IsTrue(BuildBarRules.IsRaised(true, false, false));
            Assert.IsTrue(BuildBarRules.IsRaised(true, true, true));
        }
    }
}
