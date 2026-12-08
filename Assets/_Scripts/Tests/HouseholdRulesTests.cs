using System.Collections.Generic;
using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class HouseholdRulesTests
    {
        [Test]
        public void RefillDayIsDelayPlusBoundedExtraAndVariesBySeed()
        {
            HashSet<float> distinctDays = new HashSet<float>();
            for (uint seed = 0; seed < 50; seed++)
            {
                float refillDay = HouseholdRules.RefillWorldDay(10f, 5f, 3f, seed);
                Assert.GreaterOrEqual(refillDay, 15f);
                Assert.Less(refillDay, 18f);
                distinctDays.Add(refillDay);
            }
            Assert.Greater(distinctDays.Count, 1);
        }

        [Test]
        public void MoveOutDaysAreDistinctAndStrictlyInsideTheGap()
        {
            HashSet<float> moveOutDays = new HashSet<float>();
            for (int survivorIndex = 0; survivorIndex < 4; survivorIndex++)
            {
                float moveOutDay = HouseholdRules.MoveOutWorldDay(10f, 20f, survivorIndex, 4);
                Assert.Greater(moveOutDay, 10f);
                Assert.Less(moveOutDay, 20f);
                moveOutDays.Add(moveOutDay);
            }
            Assert.AreEqual(4, moveOutDays.Count);
        }

        [Test]
        public void FamilySizeStaysInRangeAndReachesBothEnds()
        {
            bool sawMinimum = false;
            bool sawMaximum = false;
            for (uint seed = 0; seed < 200; seed++)
            {
                int familySize = HouseholdRules.RollFamilySize(1, 4, seed);
                Assert.GreaterOrEqual(familySize, 1);
                Assert.LessOrEqual(familySize, 4);
                sawMinimum |= familySize == 1;
                sawMaximum |= familySize == 4;
            }
            Assert.IsTrue(sawMinimum);
            Assert.IsTrue(sawMaximum);
        }

        [Test]
        public void InvertedFamilyRangeReturnsTheMinimum()
        {
            Assert.AreEqual(3, HouseholdRules.RollFamilySize(3, 2, 7u));
        }
    }
}
