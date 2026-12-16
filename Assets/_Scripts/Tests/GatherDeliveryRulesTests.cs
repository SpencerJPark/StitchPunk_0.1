using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GatherDeliveryRulesTests
    {
        private const int HopperCap = ConstGameData.Gathering.SMELTER_HOPPER_CAP;

        private static readonly Entity Caravan = new Entity { Index = 1, Version = 1 };
        private static readonly Entity NearSmelter = new Entity { Index = 2, Version = 1 };
        private static readonly Entity FarSmelter = new Entity { Index = 3, Version = 1 };

        private static readonly float3 GathererPosition = new float3(15f, 0f, 0f);
        private static readonly float3 NearPosition = new float3(10f, 0f, 0f);
        private static readonly float3 FarPosition = new float3(-10f, 0f, 0f);

        [TestCase(ResourceType.Ore)]
        [TestCase(ResourceType.Wood)]
        public void Feedstock_GoesToTheNearestSmelter_WhicheverIsOfferedFirst(ResourceType loadType)
        {
            Assert.AreEqual(NearSmelter, Choose(loadType, new Smelter(), new Smelter(), true));
            Assert.AreEqual(NearSmelter, Choose(loadType, new Smelter(), new Smelter(), false));
        }

        [Test]
        public void FullHopper_IsSkipped_ForThatResourceOnly()
        {
            Smelter fullOfOre = new Smelter { oreInHopper = HopperCap };
            Assert.AreEqual(FarSmelter, Choose(ResourceType.Ore, fullOfOre, new Smelter(), true));
            Assert.AreEqual(NearSmelter, Choose(ResourceType.Wood, fullOfOre, new Smelter(), true));
            Assert.AreEqual(Caravan, Choose(ResourceType.Ore, fullOfOre, fullOfOre, true));
        }

        [TestCase(ResourceType.ScrapMetal)]
        [TestCase(ResourceType.Corpse)]
        public void AnythingElse_GoesToTheCaravan(ResourceType loadType)
        {
            Assert.AreEqual(Caravan, Choose(loadType, new Smelter(), new Smelter(), true));
        }

        [Test]
        public void SmelterOutsideTheCaravansCamp_IsIgnored()
        {
            float3 abandonedPosition = new float3(ConstGameData.Gathering.SMELTER_CAMP_RANGE_METRES + 1f, 0f, 0f);
            GatherDeliveryRules.DestinationChoice choice = GatherDeliveryRules.StartWithCaravan(Caravan);
            GatherDeliveryRules.ConsiderSmelter(
                ref choice, NearSmelter, new Smelter(), abandonedPosition, ResourceType.Ore, abandonedPosition, float3.zero);
            Assert.AreEqual(Caravan, choice.destination);
        }

        [Test]
        public void Deposit_StopsAtTheCap_AndReportsWhatFitted()
        {
            Smelter smelter = new Smelter { oreInHopper = 3, woodInHopper = HopperCap - 1 };
            Assert.AreEqual(1, GatherDeliveryRules.DepositIntoHopper(ref smelter, ResourceType.Wood, 4));
            Assert.AreEqual(HopperCap, smelter.woodInHopper);
            Assert.AreEqual(3, smelter.oreInHopper);
            Assert.AreEqual(0, GatherDeliveryRules.DepositIntoHopper(ref smelter, ResourceType.ScrapMetal, 4));
        }

        [Test]
        public void ScrapPile_NeedsAHauler_FromTheThreshold_UnlessOneIsAlreadyOnIt()
        {
            int threshold = ConstGameData.Gathering.SMELTER_HAUL_SCRAP_THRESHOLD;
            Assert.IsFalse(GatherDeliveryRules.ScrapPileNeedsHauler(new Smelter(), threshold - 1));
            Assert.IsTrue(GatherDeliveryRules.ScrapPileNeedsHauler(new Smelter(), threshold));
            Assert.IsFalse(GatherDeliveryRules.ScrapPileNeedsHauler(new Smelter { hauler = Caravan }, threshold));
        }

        private static Entity Choose(ResourceType loadType, Smelter nearSmelter, Smelter farSmelter, bool offerNearFirst)
        {
            GatherDeliveryRules.DestinationChoice choice = GatherDeliveryRules.StartWithCaravan(Caravan);
            if (offerNearFirst)
                GatherDeliveryRules.ConsiderSmelter(ref choice, NearSmelter, in nearSmelter, NearPosition, loadType, GathererPosition, float3.zero);
            GatherDeliveryRules.ConsiderSmelter(ref choice, FarSmelter, in farSmelter, FarPosition, loadType, GathererPosition, float3.zero);
            if (!offerNearFirst)
                GatherDeliveryRules.ConsiderSmelter(ref choice, NearSmelter, in nearSmelter, NearPosition, loadType, GathererPosition, float3.zero);
            return choice.destination;
        }
    }
}
