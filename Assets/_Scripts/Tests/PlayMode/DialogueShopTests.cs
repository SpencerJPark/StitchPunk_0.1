using NUnit.Framework;
using Unity.Entities;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class DialogueShopTests
    {
        private const int SpotId = 42;

        private World testWorld;
        private EntityManager entityManager;
        private Entity manager;
        private Entity speaker;
        private Entity counter;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("DialogueShopTests");
            entityManager = testWorld.EntityManager;
            speaker = entityManager.CreateEntity(typeof(LocalTransform), typeof(ShopLink));
            entityManager.SetComponentData(speaker, new ShopLink { counterSpotId = SpotId });
            manager = entityManager.CreateEntity(typeof(DialogueManagerTag), typeof(ActiveDialogue), typeof(OnDialogueEvent));
            entityManager.SetComponentData(manager, new ActiveDialogue { speakerEntity = speaker });
            entityManager.SetComponentEnabled<OnDialogueEvent>(manager, false);
            counter = entityManager.CreateEntity(typeof(ShopCounter), typeof(LocalTransform), typeof(ShopOpen), typeof(ShopRequest), typeof(TradeGoods));
            entityManager.SetComponentData(counter, LocalTransform.FromPosition(200f, 0f, 0f));
            entityManager.SetComponentData(counter, new ShopCounter { spotId = SpotId });
            entityManager.SetComponentEnabled<ShopOpen>(counter, false);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void TheShopOpensWhenTheConversationEnds_NotBefore()
        {
            Raise(DialogueIds.Events.OpenShop);
            Assert.IsFalse(entityManager.IsComponentEnabled<ShopOpen>(counter), "the conversation is still on screen");

            entityManager.SetComponentEnabled<ActiveDialogue>(manager, false);
            UpdateDialogue();

            Assert.IsTrue(entityManager.IsComponentEnabled<ShopOpen>(counter));
            Assert.AreEqual(speaker, entityManager.GetComponentData<ShopOpen>(counter).speaker);
        }

        // Nobody is at the counter, which is far away: the speaker sells for it, until the player walks off from them.
        [TestCase(2f, true)]
        [TestCase(30f, false)]
        public void TheSpeakerSellsForTheShop_WhileThePlayerStaysWithThem(float playerMetresFromSpeaker, bool staysOpen)
        {
            entityManager.CreateEntity(typeof(WorldClock));
            Entity player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(playerMetresFromSpeaker, 0f, 0f));
            Raise(DialogueIds.Events.OpenShop);
            entityManager.SetComponentEnabled<ActiveDialogue>(manager, false);
            UpdateDialogue();

            Assert.IsTrue(ShopPeople.TradesNow(entityManager, counter));
            testWorld.GetOrCreateSystem<ShopTradeSystem>().Update(testWorld.Unmanaged);

            Assert.AreEqual(staysOpen, entityManager.IsComponentEnabled<ShopOpen>(counter));
        }

        private void Raise(int eventId)
        {
            entityManager.SetComponentData(manager, new OnDialogueEvent { eventId = eventId });
            entityManager.SetComponentEnabled<OnDialogueEvent>(manager, true);
            UpdateDialogue();
            entityManager.SetComponentEnabled<OnDialogueEvent>(manager, false);
        }

        private void UpdateDialogue()
        {
            testWorld.GetOrCreateSystem<DialogueShopSystem>().Update(testWorld.Unmanaged);
        }
    }
}
