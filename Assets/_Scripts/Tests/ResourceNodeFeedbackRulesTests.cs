using NUnit.Framework;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class ResourceNodeFeedbackRulesTests
    {
        private const float Tolerance = 0.00001f;

        [Test]
        public void DefaultInteractVerb_MapsKnownResourcesAndFallsBackToGather()
        {
            Assert.AreEqual("Chop", ResourceNodeFeedbackRules.DefaultInteractVerb(ResourceType.Wood));
            Assert.AreEqual("Dig", ResourceNodeFeedbackRules.DefaultInteractVerb(ResourceType.Corpse));
            Assert.AreEqual("Mine", ResourceNodeFeedbackRules.DefaultInteractVerb(ResourceType.Ore));
            Assert.AreEqual("Salvage", ResourceNodeFeedbackRules.DefaultInteractVerb(ResourceType.ScrapMetal));
            Assert.AreEqual("Gather", ResourceNodeFeedbackRules.DefaultInteractVerb(ResourceType.Electricity));
        }

        [Test]
        public void ResourceUnitName_IsLowercaseNoun()
        {
            Assert.AreEqual("wood", ResourceNodeFeedbackRules.ResourceUnitName(ResourceType.Wood));
            Assert.AreEqual("scrap", ResourceNodeFeedbackRules.ResourceUnitName(ResourceType.ScrapMetal));
        }

        [Test]
        public void Scale_InterpolatesLinearlyAndClamps()
        {
            Assert.AreEqual(1f, ResourceNodeVisualStepMath.Scale(10, 10, 1f, 0.5f), Tolerance);
            Assert.AreEqual(0.75f, ResourceNodeVisualStepMath.Scale(5, 10, 1f, 0.5f), Tolerance);
            Assert.AreEqual(0.5f, ResourceNodeVisualStepMath.Scale(0, 10, 1f, 0.5f), Tolerance);
            Assert.AreEqual(1f, ResourceNodeVisualStepMath.Scale(12, 10, 1f, 0.5f), Tolerance);
        }

        [Test]
        public void Scale_ZeroFullAmountIsAlwaysFull()
        {
            Assert.AreEqual(1f, ResourceNodeVisualStepMath.Scale(3, 0, 1f, 0.5f), Tolerance);
        }

        [Test]
        public void ResolveSmelterState_PicksTheMissingInput()
        {
            Assert.AreEqual(SmelterDisplayState.NeedsOreAndWood, ResourceNodeFeedbackRules.ResolveSmelterState(0, 0, 0, 20));
            Assert.AreEqual(SmelterDisplayState.NeedsOre, ResourceNodeFeedbackRules.ResolveSmelterState(0, 3, 0, 20));
            Assert.AreEqual(SmelterDisplayState.NeedsWood, ResourceNodeFeedbackRules.ResolveSmelterState(3, 0, 0, 20));
            Assert.AreEqual(SmelterDisplayState.Smelting, ResourceNodeFeedbackRules.ResolveSmelterState(3, 3, 0, 20));
        }

        [Test]
        public void ResolveSmelterState_FullWinsOverEmptyHopper()
        {
            Assert.AreEqual(SmelterDisplayState.Full, ResourceNodeFeedbackRules.ResolveSmelterState(3, 3, 20, 20));
            Assert.AreEqual(SmelterDisplayState.Full, ResourceNodeFeedbackRules.ResolveSmelterState(0, 0, 20, 20));
        }

        [Test]
        public void SmelterStateWord_NeedsWood()
        {
            Assert.AreEqual("Needs wood", ResourceNodeFeedbackRules.SmelterStateWord(SmelterDisplayState.NeedsWood));
        }
    }
}
