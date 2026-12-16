using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class SquadRulesTests
    {
        private const float OnFootCommandRadius = 15f;

        [Test]
        public void ResolveNumberKey_PlainNumberWithSelection_SwitchesToSquad()
        {
            SquadKeyAction action = SquadRules.ResolveNumberKey(2, 2, true, false);

            Assert.AreEqual(SquadKeyAction.SwitchToSquad, action);
        }

        [Test]
        public void ResolveNumberKey_CtrlNumberWithSelection_AssignsSelectionToSquad()
        {
            SquadKeyAction action = SquadRules.ResolveNumberKey(2, 2, true, true);

            Assert.AreEqual(SquadKeyAction.AssignSelectionToSquad, action);
        }

        [Test]
        public void ResolveNumberKey_CtrlNumberWithNothingSelected_SwitchesToSquad()
        {
            SquadKeyAction action = SquadRules.ResolveNumberKey(1, 2, false, true);

            Assert.AreEqual(SquadKeyAction.SwitchToSquad, action);
        }

        [Test]
        public void ResolveNumberKey_LockedSquadNumber_DoesNothing()
        {
            SquadKeyAction action = SquadRules.ResolveNumberKey(3, 2, true, false);

            Assert.AreEqual(SquadKeyAction.None, action);
        }

        [Test]
        public void UnlockOneMoreSquad_FromOne_GoesToTwo()
        {
            Assert.AreEqual(2, SquadRules.UnlockOneMoreSquad(1));
        }

        [Test]
        public void UnlockOneMoreSquad_AtCap_StaysAtCap()
        {
            Assert.AreEqual(4, SquadRules.UnlockOneMoreSquad(4));
        }

        [Test]
        public void IsDoubleTap_SameSquadWithinWindow_IsTrue()
        {
            Assert.IsTrue(SquadRules.IsDoubleTap(2, 10.0, 2, 10.2, 0.3f));
        }

        [Test]
        public void IsDoubleTap_OtherSquad_IsFalse()
        {
            Assert.IsFalse(SquadRules.IsDoubleTap(1, 10.0, 2, 10.2, 0.3f));
        }

        [Test]
        public void IsDoubleTap_OutsideWindow_IsFalse()
        {
            Assert.IsFalse(SquadRules.IsDoubleTap(2, 10.0, 2, 11.0, 0.3f));
        }

        [TestCase(100f, 150f, 0f, Description = "On the body")]
        [TestCase(150f, 150f, 0.5f, Description = "Half a body to the side")]
        [TestCase(100f, 300f, 1f, Description = "A body above the head")]
        public void CursorDistanceFromBody_IsMeasuredInBodyHeights(float cursorX, float cursorY, float expected)
        {
            float distance = SquadRules.CursorDistanceFromBody(new float2(cursorX, cursorY), new float2(100f, 100f), new float2(100f, 200f));

            Assert.AreEqual(expected, distance, 0.001f);
        }

        [Test]
        public void NextSquadIndex_CyclesOneTwoOneWithTwoUnlocked()
        {
            int firstNext = SquadRules.NextSquadIndex(1, 2);
            int secondNext = SquadRules.NextSquadIndex(firstNext, 2);

            Assert.AreEqual(2, firstNext);
            Assert.AreEqual(1, secondNext);
        }

        [Test]
        public void NextSquadIndex_WithNoSquadYet_StartsAtSquadOne()
        {
            int nextIndex = SquadRules.NextSquadIndex(0, 2);

            Assert.AreEqual(1, nextIndex);
        }

        [Test]
        public void HearsCommand_CommanderMounted_HearsFromOneHundredMetersAway()
        {
            bool hears = SquadRules.HearsCommand(true, float3.zero, new float3(100f, 0f, 0f), OnFootCommandRadius);

            Assert.IsTrue(hears);
        }

        [Test]
        public void HearsCommand_CommanderOnFoot_HearsWithinRadiusOnly()
        {
            bool heardAtTenMeters = SquadRules.HearsCommand(false, float3.zero, new float3(10f, 0f, 0f), OnFootCommandRadius);
            bool heardAtTwentyMeters = SquadRules.HearsCommand(false, float3.zero, new float3(20f, 0f, 0f), OnFootCommandRadius);

            Assert.IsTrue(heardAtTenMeters);
            Assert.IsFalse(heardAtTwentyMeters);
        }
    }
}
