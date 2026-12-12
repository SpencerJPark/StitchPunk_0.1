using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class DollhouseViewMathTests
    {
        private static readonly float3 ViewerEnd = new float3(0f, 0f, 0f);
        private static readonly float3 PlayerEnd = new float3(0f, 0f, 10f);
        private const float RadiusMetres = 0.5f;

        private static Unity.Mathematics.AABB BoxAt(float3 centre, float3 halfSize)
        {
            return new Unity.Mathematics.AABB { Center = centre, Extents = halfSize };
        }

        [Test]
        public void Capsule_TouchesABoxSittingOnTheLine()
        {
            Unity.Mathematics.AABB box = BoxAt(new float3(0f, 0f, 5f), new float3(1f, 1f, 1f));
            Assert.IsTrue(DollhouseViewMath.CapsuleTouchesBounds(ViewerEnd, PlayerEnd, RadiusMetres, box));
        }

        [Test]
        public void Capsule_MissesABoxBesideTheLineFurtherAwayThanTheRadius()
        {
            Unity.Mathematics.AABB box = BoxAt(new float3(3f, 0f, 5f), new float3(1f, 1f, 1f));
            Assert.IsFalse(DollhouseViewMath.CapsuleTouchesBounds(ViewerEnd, PlayerEnd, RadiusMetres, box));
        }

        [Test]
        public void Capsule_MissesBoxesBeyondEitherEndByMoreThanTheRadius()
        {
            Unity.Mathematics.AABB boxBehindThePlayer = BoxAt(new float3(0f, 0f, 12f), new float3(1f, 1f, 1f));
            Unity.Mathematics.AABB boxBehindTheViewer = BoxAt(new float3(0f, 0f, -2f), new float3(1f, 1f, 1f));
            Assert.IsFalse(DollhouseViewMath.CapsuleTouchesBounds(ViewerEnd, PlayerEnd, RadiusMetres, boxBehindThePlayer));
            Assert.IsFalse(DollhouseViewMath.CapsuleTouchesBounds(ViewerEnd, PlayerEnd, RadiusMetres, boxBehindTheViewer));
        }

        [Test]
        public void Capsule_TouchesABoxContainingTheWholeLine()
        {
            Unity.Mathematics.AABB box = BoxAt(new float3(0f, 0f, 5f), new float3(20f, 20f, 20f));
            Assert.IsTrue(DollhouseViewMath.CapsuleTouchesBounds(ViewerEnd, PlayerEnd, RadiusMetres, box));
        }

        [Test]
        public void FadeStep_ReachesExactlyZeroAndOneAndNeverOvershoots()
        {
            Assert.AreEqual(0f, DollhouseViewMath.StepFadeTowardsTarget(1f, true, 10f));
            Assert.AreEqual(1f, DollhouseViewMath.StepFadeTowardsTarget(0f, false, 10f));

            float shown01 = 1f;
            for (int stepIndex = 0; stepIndex < 40; stepIndex++)
            {
                shown01 = DollhouseViewMath.StepFadeTowardsTarget(shown01, true, 0.016f);
                Assert.GreaterOrEqual(shown01, 0f);
                Assert.LessOrEqual(shown01, 1f);
            }
            Assert.AreEqual(0f, shown01);

            for (int stepIndex = 0; stepIndex < 40; stepIndex++)
            {
                shown01 = DollhouseViewMath.StepFadeTowardsTarget(shown01, false, 0.016f);
                Assert.GreaterOrEqual(shown01, 0f);
                Assert.LessOrEqual(shown01, 1f);
            }
            Assert.AreEqual(1f, shown01);
        }
    }
}
