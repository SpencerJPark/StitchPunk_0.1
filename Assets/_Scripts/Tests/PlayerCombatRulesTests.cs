using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class PlayerCombatRulesTests
    {
        private static readonly float3 Origin = float3.zero;
        private static readonly float3 AimForward = new float3(0f, 0f, 1f);

        private static float3 AtAngle(float degrees, float distance)
        {
            float radians = math.radians(degrees);
            return new float3(math.sin(radians) * distance, 0f, math.cos(radians) * distance);
        }

        [Test]
        public void ScoreAssistTarget_JustInsideConeEdge_IsAccepted()
        {
            float score = PlayerCombatRules.ScoreAssistTarget(Origin, AimForward, AtAngle(29f, 5f), 10f, 30f);

            Assert.Less(score, float.MaxValue);
        }

        [Test]
        public void ScoreAssistTarget_JustOutsideConeEdge_IsRejected()
        {
            float score = PlayerCombatRules.ScoreAssistTarget(Origin, AimForward, AtAngle(31f, 5f), 10f, 30f);

            Assert.AreEqual(float.MaxValue, score);
        }

        [Test]
        public void ScoreAssistTarget_BeyondRange_IsRejected()
        {
            float score = PlayerCombatRules.ScoreAssistTarget(Origin, AimForward, AtAngle(0f, 10.5f), 10f, 30f);

            Assert.AreEqual(float.MaxValue, score);
        }

        [Test]
        public void ScoreAssistTarget_ZeroAim_ScoresPlainDistanceWithNoCone()
        {
            float score = PlayerCombatRules.ScoreAssistTarget(Origin, float3.zero, new float3(-4f, 0f, 0f), 10f, 30f);

            Assert.AreEqual(4f, score, 1e-4f);
        }

        [Test]
        public void ScoreAssistTarget_OnAxisFartherBeatsOffAxisNearer_WhenAnglePenaltyExceedsGap()
        {
            // Off-axis at 25 deg of 30, distance 4: 4 + (25/30)*10*0.5 = ~8.17. On-axis at distance 7 scores 7.
            float offAxisNear = PlayerCombatRules.ScoreAssistTarget(Origin, AimForward, AtAngle(25f, 4f), 10f, 30f);
            float onAxisFar = PlayerCombatRules.ScoreAssistTarget(Origin, AimForward, AtAngle(0f, 7f), 10f, 30f);

            Assert.Less(onAxisFar, offAxisNear);
        }

        [Test]
        public void NextComboStep_ThirdStep_WrapsToFirst()
        {
            Assert.AreEqual((byte)1, PlayerCombatRules.NextComboStep(3, 0.5f));
        }

        [Test]
        public void NextComboStep_WithinWindow_Advances()
        {
            Assert.AreEqual((byte)3, PlayerCombatRules.NextComboStep(2, 0.5f));
        }

        [Test]
        public void NextComboStep_ExpiredWindow_RestartsAtFirst()
        {
            Assert.AreEqual((byte)1, PlayerCombatRules.NextComboStep(2, 0f));
        }

        [Test]
        public void NextComboStep_FromIdle_StartsAtFirst()
        {
            Assert.AreEqual((byte)1, PlayerCombatRules.NextComboStep(0, 1f));
        }

        [Test]
        public void IsParryActive_WindowBoundaries()
        {
            Assert.IsTrue(PlayerCombatRules.IsParryActive(0f, 0.2f));
            Assert.IsTrue(PlayerCombatRules.IsParryActive(0.2f, 0.2f));
            Assert.IsFalse(PlayerCombatRules.IsParryActive(0.21f, 0.2f));
            Assert.IsFalse(PlayerCombatRules.IsParryActive(-0.01f, 0.2f));
        }

        [Test]
        public void IsInFrontArc_AttackerInFront_IsTrueAndBehind_IsFalse()
        {
            Assert.IsTrue(PlayerCombatRules.IsInFrontArc(Origin, AimForward, new float3(0f, 0f, 3f), 60f));
            Assert.IsFalse(PlayerCombatRules.IsInFrontArc(Origin, AimForward, new float3(0f, 0f, -3f), 60f));
        }

        [Test]
        public void IsInFrontArc_IgnoresHeightDifference()
        {
            // In front but far above: a 3D angle would be ~87° and reject it; the planar rule accepts it.
            Assert.IsTrue(PlayerCombatRules.IsInFrontArc(Origin, AimForward, new float3(0f, 50f, 3f), 60f));
        }

        [Test]
        public void RifleLinesHalfAngle_ClosesLinearlyAndClampsPastCloseTime()
        {
            Assert.AreEqual(20f, PlayerCombatRules.RifleLinesHalfAngle(0f, 20f, 2f), 1e-4f);
            Assert.AreEqual(10f, PlayerCombatRules.RifleLinesHalfAngle(1f, 20f, 2f), 1e-4f);
            Assert.AreEqual(0f, PlayerCombatRules.RifleLinesHalfAngle(5f, 20f, 2f), 1e-4f);
        }

        [Test]
        public void IsRiflePowerShot_EdgeIsInclusiveAndBothAnglesMustPass()
        {
            Assert.IsTrue(PlayerCombatRules.IsRiflePowerShot(2f, 2f, 2f));
            Assert.IsFalse(PlayerCombatRules.IsRiflePowerShot(2.1f, 2f, 1f));
            Assert.IsFalse(PlayerCombatRules.IsRiflePowerShot(1f, 2f, 2.1f));
        }

        [Test]
        public void RoundsToReload_ReserveLimitedMagazineLimitedAndNeverNegative()
        {
            Assert.AreEqual(3, PlayerCombatRules.RoundsToReload(6, 1, 3));
            Assert.AreEqual(5, PlayerCombatRules.RoundsToReload(6, 1, 40));
            Assert.AreEqual(0, PlayerCombatRules.RoundsToReload(6, 6, 40));
            Assert.AreEqual(0, PlayerCombatRules.RoundsToReload(6, 9, 40));
        }
    }
}
