using NUnit.Framework;

namespace StitchPunk.Tests
{
    // The mount press must not dismount (Controls_OpenWorld_Proposal §3.5): E leaves the seat only after
    // it has been seen released once since mounting.
    [TestFixture]
    public sealed class PlayerSeatRulesTests
    {
        [Test]
        public void MountPressStillHeld_DoesNotLeaveSeat()
        {
            bool leaveKeyArmed = PlayerSeatRules.IsLeaveKeyArmed(false, true);

            Assert.IsFalse(leaveKeyArmed);
            Assert.IsFalse(PlayerSeatRules.ShouldLeaveSeat(leaveKeyArmed, true));
        }

        [Test]
        public void KeyReleasedOnceThenPressed_LeavesSeat()
        {
            bool armedWhileHeld = PlayerSeatRules.IsLeaveKeyArmed(false, true);
            bool armedAfterRelease = PlayerSeatRules.IsLeaveKeyArmed(armedWhileHeld, false);
            bool armedOnNextPress = PlayerSeatRules.IsLeaveKeyArmed(armedAfterRelease, true);

            Assert.IsTrue(armedOnNextPress);
            Assert.IsTrue(PlayerSeatRules.ShouldLeaveSeat(armedOnNextPress, true));
        }

        [Test]
        public void ArmedButNotPressed_StaysSeated()
        {
            Assert.IsFalse(PlayerSeatRules.ShouldLeaveSeat(true, false));
        }
    }
}
