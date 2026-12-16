using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class SmelterWorkRulesTests
    {
        private const int WorkerLoad = ConstGameData.Gathering.SMELTER_WORKER_LOAD;
        private const int HopperCap = ConstGameData.Gathering.SMELTER_HOPPER_CAP;
        private const int RefillAt = ConstGameData.Gathering.SMELTER_REFILL_AT_CYCLES_LEFT;

        [TestCase(0, 0, 0, 50, 0, 0, Description = "No ore anywhere: no wood leaves storage")]
        [TestCase(0, 0, 50, 0, 0, 0, Description = "No wood anywhere: ore stays in storage")]
        [TestCase(0, 0, 2, 50, 2, 2, Description = "Wood matches the ore there is")]
        [TestCase(0, 5, 3, 50, 3, 0, Description = "Wood already in the hopper counts")]
        [TestCase(0, 0, 50, 50, WorkerLoad, WorkerLoad, Description = "One load at most")]
        [TestCase(HopperCap, HopperCap, 50, 50, 0, 0, Description = "Full hopper")]
        public void PlanFeedLoad_TakesOnlyWhatCanBeSmelted(
            int oreInHopper, int woodInHopper, int oreInStorage, int woodInStorage, int expectedOre, int expectedWood)
        {
            Smelter smelter = new Smelter { oreInHopper = oreInHopper, woodInHopper = woodInHopper };

            SmelterWorkRules.FeedLoad feedLoad = SmelterWorkRules.PlanFeedLoad(in smelter, oreInStorage, woodInStorage);

            Assert.AreEqual(expectedOre, feedLoad.ore);
            Assert.AreEqual(expectedWood, feedLoad.wood);
        }

        [TestCase(0, 0, false, false, Description = "Nothing to smelt and nothing to carry: wait")]
        [TestCase(0, 1, false, true, Description = "Fire out: bring the last scrap home")]
        [TestCase(RefillAt + 1, 1, true, false, Description = "Plenty burning: stay")]
        [TestCase(RefillAt, 0, true, true, Description = "Running low with feed waiting: refill")]
        [TestCase(RefillAt, 0, false, false, Description = "Running low with nothing to fetch: stay")]
        [TestCase(HopperCap, WorkerLoad, false, true, Description = "A full load of scrap waiting")]
        public void ShouldGoToStorage(int cyclesInHopper, int scrapInPile, bool feedIsWaiting, bool expected)
        {
            Smelter smelter = new Smelter { oreInHopper = cyclesInHopper, woodInHopper = cyclesInHopper };
            SmelterWorkRules.FeedLoad feedWaiting = new SmelterWorkRules.FeedLoad { ore = feedIsWaiting ? 1 : 0, wood = feedIsWaiting ? 1 : 0 };

            Assert.AreEqual(expected, SmelterWorkRules.ShouldGoToStorage(in smelter, scrapInPile, in feedWaiting));
        }
    }
}
