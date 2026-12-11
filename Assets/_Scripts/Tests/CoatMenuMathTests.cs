using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class CoatMenuMathTests
    {
        [Test]
        public void TimeScale_IsExactlyOneAtTheStartAndExactlyZeroAtTheEnd()
        {
            Assert.AreEqual(1f, CoatMenuMath.TimeScaleForOpenProgress(0f));
            Assert.AreEqual(0f, CoatMenuMath.TimeScaleForOpenProgress(1f));
            Assert.AreEqual(1f, CoatMenuMath.TimeScaleForOpenProgress(-0.5f));
            Assert.AreEqual(0f, CoatMenuMath.TimeScaleForOpenProgress(1.5f));
        }

        [Test]
        public void TimeScale_NeverRisesAsProgressRises()
        {
            const int stepCount = 200;
            float previousTimeScale = CoatMenuMath.TimeScaleForOpenProgress(0f);
            for (int stepIndex = 1; stepIndex <= stepCount; stepIndex++)
            {
                float timeScale = CoatMenuMath.TimeScaleForOpenProgress((float)stepIndex / stepCount);
                Assert.LessOrEqual(timeScale, previousTimeScale, "step " + stepIndex);
                previousTimeScale = timeScale;
            }
        }

        [Test]
        public void PickRectangle_IncludesInteriorEdgesAndCornersButNotOutside()
        {
            float2 minimum = new float2(10f, 20f);
            float2 maximum = new float2(30f, 60f);
            Assert.IsTrue(CoatMenuMath.PickRectangleContainsPoint(minimum, maximum, new float2(20f, 40f)));
            Assert.IsFalse(CoatMenuMath.PickRectangleContainsPoint(minimum, maximum, new float2(31f, 40f)));
            Assert.IsFalse(CoatMenuMath.PickRectangleContainsPoint(minimum, maximum, new float2(20f, 19f)));
            Assert.IsTrue(CoatMenuMath.PickRectangleContainsPoint(minimum, maximum, new float2(10f, 40f)));
            Assert.IsTrue(CoatMenuMath.PickRectangleContainsPoint(minimum, maximum, new float2(20f, 60f)));
            Assert.IsTrue(CoatMenuMath.PickRectangleContainsPoint(minimum, maximum, minimum));
            Assert.IsTrue(CoatMenuMath.PickRectangleContainsPoint(minimum, maximum, maximum));
        }

        [Test]
        public void PurseFullness_IsEmptyAtZeroFullAtTheCapAndBetweenInTheMiddle()
        {
            Assert.AreEqual(0f, CoatMenuMath.PurseFullness01(-10));
            Assert.AreEqual(0f, CoatMenuMath.PurseFullness01(0));
            Assert.AreEqual(1f, CoatMenuMath.PurseFullness01(500));
            Assert.AreEqual(1f, CoatMenuMath.PurseFullness01(100000));
            float halfway = CoatMenuMath.PurseFullness01(250);
            Assert.Greater(halfway, 0f);
            Assert.Less(halfway, 1f);
        }
    }
}
