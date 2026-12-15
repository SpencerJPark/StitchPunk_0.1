using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class RaiseBarRulesTests
    {
        private static SummonCostBlob BuildCost(int corpses, int scrapMetal, int electricity)
        {
            return new SummonCostBlob { corpses = corpses, scrapMetal = scrapMetal, electricity = electricity };
        }

        [Test]
        public void BoothCount_FewOptions_PadsToMinimum()
        {
            Assert.AreEqual(8, RaiseBarRules.BoothCount(3, 8, 0));
        }

        [Test]
        public void BoothCount_MoreOptionsThanMinimum_UsesOptionCount()
        {
            Assert.AreEqual(12, RaiseBarRules.BoothCount(12, 8, 0));
        }

        [Test]
        public void BoothCount_WidthFitsMoreThanMinimum_UsesFit()
        {
            Assert.AreEqual(11, RaiseBarRules.BoothCount(3, 8, 11));
        }

        [Test]
        public void BoothCount_NegativeOptionCount_TreatedAsZero()
        {
            Assert.AreEqual(8, RaiseBarRules.BoothCount(-5, 8, 0));
        }

        [Test]
        public void AffordableRaiseCount_LimitedByScrap_ReturnsBudgetedCount()
        {
            SummonCostBlob cost = BuildCost(1, 2, 0);
            Assert.AreEqual(3, RaiseBarRules.AffordableRaiseCount(5, cost, 10, 6, 0));
        }

        [Test]
        public void AffordableRaiseCount_EnoughForRequest_ReturnsRequest()
        {
            SummonCostBlob cost = BuildCost(1, 2, 0);
            Assert.AreEqual(1, RaiseBarRules.AffordableRaiseCount(1, cost, 10, 6, 0));
        }

        [Test]
        public void AffordableRaiseCount_CannotAffordOne_ReturnsZero()
        {
            SummonCostBlob cost = BuildCost(1, 2, 0);
            Assert.AreEqual(0, RaiseBarRules.AffordableRaiseCount(5, cost, 10, 1, 0));
        }

        [Test]
        public void AffordableRaiseCount_AllZeroCost_ReturnsRequested()
        {
            SummonCostBlob cost = BuildCost(0, 0, 0);
            Assert.AreEqual(7, RaiseBarRules.AffordableRaiseCount(7, cost, 0, 0, 0));
        }

        [Test]
        public void AffordableRaiseCount_RequestedZero_ReturnsZero()
        {
            SummonCostBlob cost = BuildCost(1, 2, 0);
            Assert.AreEqual(0, RaiseBarRules.AffordableRaiseCount(0, cost, 10, 6, 0));
        }

        [Test]
        public void ShortfallText_Affordable_IsEmpty()
        {
            SummonCostBlob cost = BuildCost(1, 2, 0);
            Assert.AreEqual("", RaiseBarRules.ShortfallText(cost, 1, 2, 0));
        }

        [Test]
        public void ShortfallText_ShortScrap_NamesScrap()
        {
            SummonCostBlob cost = BuildCost(1, 4, 0);
            Assert.AreEqual("Need 2 scrap", RaiseBarRules.ShortfallText(cost, 1, 2, 0));
        }

        [Test]
        public void ShortfallText_ShortCorpseAndScrap_JoinsWithComma()
        {
            SummonCostBlob cost = BuildCost(1, 2, 0);
            Assert.AreEqual("Need 1 corpse, 2 scrap", RaiseBarRules.ShortfallText(cost, 0, 0, 0));
        }

        [Test]
        public void ShortfallText_ShortThreeCorpses_UsesPlural()
        {
            SummonCostBlob cost = BuildCost(3, 0, 0);
            Assert.AreEqual("Need 3 corpses", RaiseBarRules.ShortfallText(cost, 0, 0, 0));
        }

        [Test]
        public void ShortfallText_ShortElectricity_NamesElectricity()
        {
            SummonCostBlob cost = BuildCost(0, 0, 4);
            Assert.AreEqual("Need 4 electricity", RaiseBarRules.ShortfallText(cost, 0, 0, 0));
        }

        [Test]
        public void StepHighlight_ClampsAtFirstBooth()
        {
            Assert.AreEqual(0, RaiseBarRules.StepHighlight(0, -1, 4));
        }

        [Test]
        public void StepHighlight_ClampsAtLastOption()
        {
            Assert.AreEqual(3, RaiseBarRules.StepHighlight(3, 1, 4));
        }

        [Test]
        public void StepHighlight_MovesOneBoothInRange()
        {
            Assert.AreEqual(2, RaiseBarRules.StepHighlight(1, 1, 4));
        }

        [Test]
        public void StepHighlight_NoOptions_ReturnsZero()
        {
            Assert.AreEqual(0, RaiseBarRules.StepHighlight(5, 1, 0));
        }

        [Test]
        public void BoothDisplayName_StationVariants_UseShortNames()
        {
            Assert.AreEqual("Zombie", RaiseBarRules.BoothDisplayName(UnitType.PlayerZombie));
            Assert.AreEqual("Runner", RaiseBarRules.BoothDisplayName(UnitType.PlayerZombieRunner));
            Assert.AreEqual("Brute", RaiseBarRules.BoothDisplayName(UnitType.PlayerZombieBrute));
        }
    }
}
