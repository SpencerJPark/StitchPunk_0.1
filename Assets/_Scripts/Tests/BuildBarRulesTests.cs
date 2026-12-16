using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class BuildBarRulesTests
    {
        private const bool InLowerHalf = true;
        private const bool InUpperHalf = false;
        private const bool WhereBarSits = true;
        private const bool AboveTheBar = false;

        [Test]
        public void AfterAPick_StaysDownWhilePlacingInTheLowerHalf_AndReturnsWhenTheCursorComesBackDown()
        {
            BuildBarPickState pickState = BuildBarPickState.LoweredUntilCursorLeavesTheBar;

            pickState = BuildBarRules.NextPickState(pickState, InLowerHalf, WhereBarSits);
            Assert.IsFalse(BuildBarRules.IsRaised(false, InLowerHalf, pickState), "Cursor still where it clicked the card");

            pickState = BuildBarRules.NextPickState(pickState, InLowerHalf, AboveTheBar);
            Assert.IsFalse(BuildBarRules.IsRaised(false, InLowerHalf, pickState), "Placing in the lower half");

            pickState = BuildBarRules.NextPickState(pickState, InLowerHalf, WhereBarSits);
            Assert.IsTrue(BuildBarRules.IsRaised(false, InLowerHalf, pickState), "Back for another building");
        }

        [Test]
        public void AfterAPick_LeavingTheLowerHalf_LetsTheWholeHalfRaiseItAgain()
        {
            BuildBarPickState pickState = BuildBarRules.NextPickState(
                BuildBarPickState.LoweredUntilCursorReturnsToTheBar, InUpperHalf, AboveTheBar);
            pickState = BuildBarRules.NextPickState(pickState, InLowerHalf, AboveTheBar);
            Assert.IsTrue(BuildBarRules.IsRaised(false, InLowerHalf, pickState));
        }

        [Test]
        public void HoldingTheKey_RaisesTheBarAnywhere_EvenAfterAPick()
        {
            Assert.IsTrue(BuildBarRules.IsRaised(true, InUpperHalf, BuildBarPickState.NotLowered));
            Assert.IsTrue(BuildBarRules.IsRaised(true, InLowerHalf, BuildBarPickState.LoweredUntilCursorLeavesTheBar));
        }
    }
}
