using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class ShopCounterTests
    {
        private const int SpotId = 500;
        private const float SecondsPerDay = 240f;
        private const int FullShelf = 10;

        private World testWorld;
        private EntityManager entityManager;
        private Entity clock;
        private Entity gameData;
        private Entity player;
        private Entity counter;
        private Entity keeper;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("ShopCounterTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            entityManager = testWorld.EntityManager;
            clock = entityManager.CreateEntity(typeof(WorldClock));
            gameData = entityManager.CreateEntity(typeof(GameDataTag), typeof(SaveRequest));

            player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform), typeof(Target), typeof(PlayerTalkTarget),
                typeof(OnInteractPlayerInput), typeof(DrivingCaravan), typeof(WorkstationMounted));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(0f, 0f, 2.6f));
            entityManager.SetComponentEnabled<Target>(player, false);
            entityManager.SetComponentEnabled<DrivingCaravan>(player, false);
            entityManager.SetComponentEnabled<WorkstationMounted>(player, false);

            counter = entityManager.CreateEntity(typeof(ShopCounter), typeof(LocalTransform), typeof(ShopOpen), typeof(ShopRequest),
                typeof(TradeGoods), typeof(TradeGoodsStock));
            entityManager.SetComponentData(counter, LocalTransform.Identity);
            entityManager.SetComponentData(counter, new ShopCounter { spotId = SpotId, opensAtHour = 7f, closesAtHour = 19f, restockedOnWorldDay = -1 });
            entityManager.SetComponentEnabled<ShopOpen>(counter, false);
            entityManager.GetBuffer<TradeGoods>(counter).Add(new TradeGoods { resourceType = ResourceType.Wood, amount = 1 });
            entityManager.GetBuffer<TradeGoodsStock>(counter).Add(new TradeGoodsStock { resourceType = ResourceType.Wood, amount = FullShelf });

            keeper = entityManager.CreateEntity(typeof(HouseholdMember), typeof(Resident), typeof(LocalTransform), typeof(Dead), typeof(PlayerUnitBrain));
            entityManager.SetComponentData(keeper, new HouseholdMember { householdId = 3, isPostHolder = true });
            entityManager.SetComponentData(keeper, new Resident { workSpotId = SpotId });
            // Behind the counter, which lies between them and the player.
            entityManager.SetComponentData(keeper, LocalTransform.FromPosition(0f, 0f, -1f));
            entityManager.SetComponentEnabled<Dead>(keeper, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(keeper, false);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
        }

        [TestCase(12f, 0.5f, false, true)]
        [TestCase(20f, 0.5f, false, false)]
        [TestCase(12f, 12f, false, false)]
        [TestCase(12f, 0.5f, true, false)]
        public void KeeperServes_OnlyInOpeningHoursAliveAndAtTheirPost(float hour, float metresFromThePost, bool isDead, bool serves)
        {
            entityManager.SetComponentData(keeper, LocalTransform.FromPosition(metresFromThePost, 0f, 0f));
            entityManager.SetComponentEnabled<Dead>(keeper, isDead);

            RunServiceAt(0, hour);

            Assert.AreEqual(serves ? keeper : Entity.Null, entityManager.GetComponentData<ShopCounter>(counter).server);
        }

        [TestCase(12f, AIPriorityTier.Ambient, ActionType.Wander, true, true)]
        [TestCase(12f, AIPriorityTier.Engage, ActionType.Wander, true, false)]
        [TestCase(12f, AIPriorityTier.Ambient, ActionType.WorkAtPost, true, false)]
        [TestCase(20f, AIPriorityTier.Ambient, ActionType.Wander, false, false)]
        public void AbsentKeeperIsSentToTheirPostDuringOpeningHours_UnlessBusyWithSomethingUrgentOrOnTheWay(
            float hour, int priority, ActionType action, bool wakes, bool isSent)
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob library = ref builder.ConstructRoot<BrainLibraryBlob>();
            BlobBuilderArray<ActionDefBlob> actionDefs = builder.Allocate(ref library.actionDefs, 1);
            actionDefs[0].actionType = ActionType.WorkAtPost;
            actionDefs[0].behavior = BehaviorType.UseSpot;
            BlobBuilderArray<BrainBlob> brains = builder.Allocate(ref library.brains, 1);
            builder.Allocate(ref brains[0].actionDefIndices, 1)[0] = 0;
            brainLibraryBlob = builder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            builder.Dispose();
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            entityManager.AddComponentData(keeper, new UtilityBrain { unitType = (UnitType)0 });

            entityManager.SetComponentData(keeper, LocalTransform.FromPosition(30f, 0f, 0f));
            entityManager.AddComponentData(keeper, new StateMachine { action = action, activeBehavior = BehaviorType.Wander, activePriority = priority });
            entityManager.AddComponent<TierPromotionRequest>(keeper);
            entityManager.SetComponentEnabled<TierPromotionRequest>(keeper, false);

            RunServiceAt(0, hour);

            Assert.AreEqual(wakes, entityManager.IsComponentEnabled<TierPromotionRequest>(keeper));
            StateMachine stateMachine = entityManager.GetComponentData<StateMachine>(keeper);
            Assert.AreEqual(isSent ? ActionType.WorkAtPost : ActionType.Idle, stateMachine.pendingAction);
            Assert.AreEqual(isSent ? counter : Entity.Null, stateMachine.pendingTarget);
        }

        [Test]
        public void ShelfFillsOnceEachMorning_NotAgainTheSameDay()
        {
            RunServiceAt(0, 5f);
            Assert.AreEqual(1, WoodOnTheShelf(), "still shut");
            RunServiceAt(0, 7.5f);
            Assert.AreEqual(FullShelf, WoodOnTheShelf());

            SetWoodOnTheShelf(2);
            RunServiceAt(0, 18f);
            Assert.AreEqual(2, WoodOnTheShelf());
            RunServiceAt(1, 8f);
            Assert.AreEqual(FullShelf, WoodOnTheShelf());
        }

        [TestCase(12f, true)]
        [TestCase(20f, false)]
        public void PressingInteractAtTheCounter_OpensTheShopOnlyWhileSomeoneServes(float hour, bool opens)
        {
            RunServiceAt(0, hour);
            RunTalk();

            PlayerTalkTarget talkTarget = entityManager.GetComponentData<PlayerTalkTarget>(player);
            Assert.AreEqual(counter, talkTarget.shop);
            Assert.AreEqual(opens ? keeper : Entity.Null, talkTarget.person);
            Assert.AreEqual(opens, entityManager.IsComponentEnabled<ShopOpen>(counter));
        }

        [Test]
        public void PanelClosesAtClosingTime()
        {
            RunServiceAt(0, 18.5f);
            RunTalk();
            RunTrade();
            Assert.IsTrue(entityManager.IsComponentEnabled<ShopOpen>(counter));

            RunServiceAt(0, 19.5f);
            RunTrade();

            Assert.IsFalse(entityManager.IsComponentEnabled<ShopOpen>(counter));
        }

        [Test]
        public void LoadingASave_BringsBackTheShelfAndDoesNotFillItAgain()
        {
            RunServiceAt(4, 12f);
            SetWoodOnTheShelf(3);
            testWorld.GetOrCreateSystem<ShopSaveSyncSystem>().Update(testWorld.Unmanaged);

            SetWoodOnTheShelf(9);
            ShopCounter changedCounter = entityManager.GetComponentData<ShopCounter>(counter);
            changedCounter.restockedOnWorldDay = -1;
            entityManager.SetComponentData(counter, changedCounter);
            testWorld.GetOrCreateSystem<ShopLoadSyncSystem>().Update(testWorld.Unmanaged);
            RunServiceAt(4, 13f);

            Assert.AreEqual(3, WoodOnTheShelf());
        }

        private int WoodOnTheShelf()
        {
            return entityManager.GetBuffer<TradeGoods>(counter)[0].amount;
        }

        private void SetWoodOnTheShelf(int amount)
        {
            DynamicBuffer<TradeGoods> goodsRows = entityManager.GetBuffer<TradeGoods>(counter);
            goodsRows[0] = new TradeGoods { resourceType = ResourceType.Wood, amount = amount };
        }

        private void RunServiceAt(int worldDay, float hour)
        {
            entityManager.SetComponentData(clock, new WorldClock
            {
                secondsPerDay = SecondsPerDay, timeOfDay01 = hour / 24f, weekNumber = 1, dayOfWeek = worldDay,
            });
            testWorld.GetOrCreateSystem<ShopServiceSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private void RunTalk()
        {
            testWorld.GetOrCreateSystem<ShopTalkSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private void RunTrade()
        {
            testWorld.GetOrCreateSystem<ShopTradeSystem>().Update(testWorld.Unmanaged);
        }
    }
}
