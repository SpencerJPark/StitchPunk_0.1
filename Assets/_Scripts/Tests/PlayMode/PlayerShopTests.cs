using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class PlayerShopTests
    {
        private const int SpotId = 700;
        private const float SecondsPerDay = 240f;
        private const float SecondsPerHour = SecondsPerDay / 24f;
        private const int PriceToTakeOver = 120;

        private World testWorld;
        private EntityManager entityManager;
        private Entity clock;
        private Entity gameData;
        private Entity player;
        private Entity counter;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PlayerShopTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0d;
            testWorld.CreateSystem<EndSimulationEntityCommandBufferSystem>();
            clock = entityManager.CreateEntity(typeof(WorldClock));
            gameData = entityManager.CreateEntity(typeof(GameDataTag), typeof(SaveRequest));
            player = entityManager.CreateEntity(
                typeof(Player), typeof(LocalTransform), typeof(ResourceChangeRequest), typeof(ResourceStack), typeof(StorageCapacity));
            SetCoins(200);

            counter = entityManager.CreateEntity(
                typeof(ShopCounter), typeof(LocalTransform), typeof(ShopOpen), typeof(ShopRequest), typeof(TradeGoods), typeof(TradeGoodsStock), typeof(ZombiePrice));
            entityManager.SetComponentData(counter, LocalTransform.Identity);
            entityManager.SetComponentData(counter, new ShopCounter
            {
                spotId = SpotId, opensAtHour = 7f, closesAtHour = 19f, owner = ShopOwner.Player, priceToTakeOver = PriceToTakeOver,
            });
            entityManager.GetBuffer<TradeGoods>(counter).Add(new TradeGoods { resourceType = ResourceType.Currency });
            DynamicBuffer<ZombiePrice> prices = entityManager.GetBuffer<ZombiePrice>(counter);
            prices.Add(new ZombiePrice { unitType = UnitType.PlayerZombie, priceInFullHealth = 20 });
            prices.Add(new ZombiePrice { unitType = UnitType.PlayerZombieBrute, priceInFullHealth = 36 });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [TestCase(119, false)]
        [TestCase(120, true)]
        public void TakingOverAnEmptyShop_CostsItsPrice(int coins, bool takesOver)
        {
            SetCoins(coins);
            ShopCounter toLet = entityManager.GetComponentData<ShopCounter>(counter);
            toLet.owner = ShopOwner.ToLet;
            entityManager.SetComponentData(counter, toLet);

            Press(new ShopRequest { kind = ShopRequestKind.TakeOver });

            Assert.AreEqual(takesOver ? ShopOwner.Player : ShopOwner.ToLet, entityManager.GetComponentData<ShopCounter>(counter).owner);
            Assert.AreEqual(takesOver ? -PriceToTakeOver : 0, QueuedCoins());
        }

        [Test]
        public void PuttingUpAndTakingBack_MovesTheNearestZombieOutOfTheArmyAndIn()
        {
            Entity farZombie = AddZombie(UnitType.PlayerZombie, 8f, 100);
            Entity nearZombie = AddZombie(UnitType.PlayerZombie, 4f, 100);

            Press(new ShopRequest { kind = ShopRequestKind.PutZombieUpForSale, unitType = UnitType.PlayerZombie });
            Assert.IsTrue(entityManager.HasComponent<ZombieForSale>(nearZombie));
            Assert.IsFalse(entityManager.IsComponentEnabled<Minion>(nearZombie));
            Assert.IsFalse(entityManager.HasComponent<ZombieForSale>(farZombie));

            Press(new ShopRequest { kind = ShopRequestKind.TakeZombieBack, unitType = UnitType.PlayerZombie });
            Assert.IsFalse(entityManager.HasComponent<ZombieForSale>(nearZombie));
            Assert.IsFalse(entityManager.HasComponent<PinnedActive>(nearZombie));
            Assert.IsTrue(entityManager.IsComponentEnabled<Minion>(nearZombie));
        }

        [Test]
        public void OnlySixFit_AndAFreedPlaceIsUsedAgain()
        {
            for (int zombieIndex = 0; zombieIndex < 8; zombieIndex++) AddZombie(UnitType.PlayerZombie, 4f, 100);
            for (int pressIndex = 0; pressIndex < 8; pressIndex++)
                Press(new ShopRequest { kind = ShopRequestKind.PutZombieUpForSale, unitType = UnitType.PlayerZombie });
            Assert.AreEqual(ConstGameData.Shops.MAXIMUM_ZOMBIES_FOR_SALE, ForSaleCount());

            // The first one back leaves place 0 empty.
            Press(new ShopRequest { kind = ShopRequestKind.TakeZombieBack, unitType = UnitType.PlayerZombie });
            Press(new ShopRequest { kind = ShopRequestKind.PutZombieUpForSale, unitType = UnitType.PlayerZombie });
            Assert.AreEqual(ConstGameData.Shops.MAXIMUM_ZOMBIES_FOR_SALE, ForSaleCount());
        }

        // Twelve opening hours. A zombie in charge sells one every two, the player one every hour.
        [TestCase(0f, 1f, 12f, 0)]
        [TestCase(2.5f, 30f, 12f, 1)]
        [TestCase(2.5f, 1f, 12f, 2)]
        [TestCase(2.5f, 1f, 22f, 0)]
        public void CustomersComeWhileSomeoneServes_TwiceAsOftenForThePlayer(float hours, float playerMetresAway, float startHour, int expectedSales)
        {
            for (int zombieIndex = 0; zombieIndex < 4; zombieIndex++) AddForSale(UnitType.PlayerZombie, 100, zombieIndex);
            AddMinder(GatherPhase.MindingShop);
            entityManager.SetComponentData(player, LocalTransform.FromPosition(playerMetresAway, 0f, 0f));

            RunHours(startHour, hours);

            Assert.AreEqual(4 - expectedSales, ForSaleCount());
            Assert.AreEqual(20 * expectedSales, Till());
        }

        // Near the shop the sale waits for someone to walk up; if they never get there it goes through anyway (SH-D6).
        [TestCase(true)]
        [TestCase(false)]
        public void WithThePlayerNear_ATownspersonWalksUpBeforeTheSale(bool theyArrive)
        {
            AddForSale(UnitType.PlayerZombie, 100, 0);
            entityManager.SetComponentData(player, LocalTransform.FromPosition(1f, 0f, 0f));
            Entity townsperson = entityManager.CreateEntity(
                typeof(Citizen), typeof(UtilityBrain), typeof(StateMachine), typeof(LocalTransform), typeof(Dead), typeof(EmoteState));
            entityManager.SetComponentEnabled<Dead>(townsperson, false);
            entityManager.SetComponentData(townsperson, new Citizen { districtId = 1 });
            entityManager.SetComponentData(townsperson, LocalTransform.FromPosition(0f, 0f, 15f));
            Entity nearerBandit = entityManager.Instantiate(townsperson);
            entityManager.SetComponentData(nearerBandit, new Citizen());
            entityManager.SetComponentData(nearerBandit, LocalTransform.FromPosition(0f, 0f, 5f));

            RunHours(10f, 1.3f);
            StateMachine stateMachine = entityManager.GetComponentData<StateMachine>(townsperson);
            Assert.AreEqual(BehaviorType.Wander, stateMachine.pendingBehavior);
            Assert.AreEqual(ConstGameData.Shops.CUSTOMER_STANDS_IN_FRONT_METRES, stateMachine.pendingTargetPosition.z, 0.001f);
            Assert.AreEqual(1, ForSaleCount());

            if (theyArrive) entityManager.SetComponentData(townsperson, LocalTransform.FromPosition(stateMachine.pendingTargetPosition));
            RunHours(11.3f, theyArrive ? 0.1f : ConstGameData.Shops.SALE_WAITS_AT_MOST_SECONDS / SecondsPerHour);

            Assert.AreEqual(0, ForSaleCount());
            Assert.AreEqual(theyArrive ? EmoteIcon.Happy : EmoteIcon.None, entityManager.GetComponentData<EmoteState>(townsperson).icon);
        }

        [Test]
        public void NobodyServing_NothingSells()
        {
            AddForSale(UnitType.PlayerZombie, 100, 0);
            entityManager.SetComponentData(player, LocalTransform.FromPosition(30f, 0f, 0f));

            RunHours(10f, 5f);

            Assert.AreEqual(1, ForSaleCount());
        }

        [Test]
        public void AHurtZombieSellsForItsShare_AndWalksOff()
        {
            Entity brute = AddForSale(UnitType.PlayerZombieBrute, 50, 0);

            RunHours(10f, 1.5f);

            Assert.AreEqual(18, Till());
            Assert.IsTrue(entityManager.HasComponent<DeliveredToClient>(brute));
        }

        [Test]
        public void EmptyingTheTill_PaysThePlayerOnce()
        {
            DynamicBuffer<TradeGoods> goodsRows = entityManager.GetBuffer<TradeGoods>(counter);
            goodsRows[0] = new TradeGoods { resourceType = ResourceType.Currency, amount = 47 };

            Press(new ShopRequest { kind = ShopRequestKind.EmptyTill });
            Press(new ShopRequest { kind = ShopRequestKind.EmptyTill });

            Assert.AreEqual(47, QueuedCoins());
            Assert.AreEqual(0, Till());
        }

        [Test]
        public void LeavingAZombieInCharge_LastsUntilItGetsAnotherOrder()
        {
            Entity zombie = AddZombie(UnitType.PlayerZombie, 1f, 100);
            Press(new ShopRequest { kind = ShopRequestKind.LeaveZombieInCharge });
            Assert.AreEqual(GatherPhase.MindingShop, entityManager.GetComponentData<MinionGatherOrder>(zombie).phase);
            entityManager.SetComponentData(player, LocalTransform.FromPosition(30f, 0f, 0f));
            RunHours(12f, 0.1f);
            Assert.AreEqual(zombie, entityManager.GetComponentData<ShopCounter>(counter).server);

            GatherOrderWriter.EndGather(entityManager, zombie);
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary());
            testWorld.GetOrCreateSystem<MinionShopWorkSystem>().Update(testWorld.Unmanaged);
            testWorld.GetExistingSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
            RunHours(12f, 0.1f);

            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<ShopCounter>(counter).server);
        }

        [Test]
        public void LoadingASave_BringsBackWhoOwnsTheShopAndItsTill()
        {
            DynamicBuffer<TradeGoods> goodsRows = entityManager.GetBuffer<TradeGoods>(counter);
            goodsRows[0] = new TradeGoods { resourceType = ResourceType.Currency, amount = 33 };
            testWorld.GetOrCreateSystem<ShopSaveSyncSystem>().Update(testWorld.Unmanaged);

            goodsRows = entityManager.GetBuffer<TradeGoods>(counter);
            goodsRows[0] = new TradeGoods { resourceType = ResourceType.Currency };
            ShopCounter fresh = entityManager.GetComponentData<ShopCounter>(counter);
            fresh.owner = ShopOwner.ToLet;
            entityManager.SetComponentData(counter, fresh);
            testWorld.GetOrCreateSystem<ShopLoadSyncSystem>().Update(testWorld.Unmanaged);

            Assert.AreEqual(ShopOwner.Player, entityManager.GetComponentData<ShopCounter>(counter).owner);
            Assert.AreEqual(33, Till());
        }

        private Entity AddZombie(UnitType unitType, float metresAway, int health)
        {
            Entity zombie = entityManager.CreateEntity(
                typeof(UnitData), typeof(Health), typeof(LocalTransform), typeof(Minion), typeof(Dead), typeof(MinionGatherOrder), typeof(UtilityActions));
            entityManager.SetComponentData(zombie, new UnitData { unitType = unitType });
            entityManager.SetComponentData(zombie, new Health { healthAmount = health, healthAmountMax = 100 });
            entityManager.SetComponentData(zombie, LocalTransform.FromPosition(0f, 0f, -metresAway));
            entityManager.SetComponentEnabled<Dead>(zombie, false);
            return zombie;
        }

        private Entity AddForSale(UnitType unitType, int health, int placeIndex)
        {
            Entity zombie = AddZombie(unitType, 3f, health);
            entityManager.SetComponentEnabled<Minion>(zombie, false);
            entityManager.AddComponentData(zombie, new ZombieForSale { counterSpotId = SpotId, placeIndex = placeIndex });
            return zombie;
        }

        private void AddMinder(GatherPhase phase)
        {
            Entity minder = AddZombie(UnitType.PlayerZombie, 1f, 100);
            entityManager.SetComponentData(minder, new MinionGatherOrder { phase = phase });
            entityManager.AddComponentData(minder, new ShopMinder { counterSpotId = SpotId });
        }

        private void Press(ShopRequest request)
        {
            entityManager.SetComponentEnabled<ShopOpen>(counter, true);
            entityManager.GetBuffer<ShopRequest>(counter).Add(request);
            testWorld.GetOrCreateSystem<PlayerShopSystem>().Update(testWorld.Unmanaged);
            entityManager.GetBuffer<ShopRequest>(counter).Clear();
        }

        private void RunHours(float startHour, float hours)
        {
            const float StepHours = 0.1f;
            for (float hoursRun = 0f; hoursRun < hours; hoursRun += StepHours)
            {
                elapsedSeconds += StepHours * SecondsPerHour;
                testWorld.SetTime(new TimeData(elapsedSeconds, StepHours * SecondsPerHour));
                entityManager.SetComponentData(clock, new WorldClock
                {
                    secondsPerDay = SecondsPerDay, timeOfDay01 = (startHour + hoursRun) / 24f, weekNumber = 1,
                });
                testWorld.GetOrCreateSystem<ShopServiceSystem>().Update(testWorld.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
                testWorld.GetOrCreateSystem<ShopSalesSystem>().Update(testWorld.Unmanaged);
            }
        }

        private int ForSaleCount()
        {
            return entityManager.CreateEntityQuery(typeof(ZombieForSale)).CalculateEntityCount();
        }

        private int Till()
        {
            return entityManager.GetBuffer<TradeGoods>(counter)[0].amount;
        }

        private void SetCoins(int coins)
        {
            DynamicBuffer<ResourceStack> stacks = entityManager.GetBuffer<ResourceStack>(player);
            stacks.Clear();
            stacks.Add(new ResourceStack { resourceType = ResourceType.Currency, amount = coins });
            DynamicBuffer<StorageCapacity> capacities = entityManager.GetBuffer<StorageCapacity>(player);
            capacities.Clear();
            capacities.Add(new StorageCapacity { resourceType = ResourceType.Currency, cap = 1000 });
        }

        private int QueuedCoins()
        {
            int queued = 0;
            foreach (ResourceChangeRequest change in entityManager.GetBuffer<ResourceChangeRequest>(player))
                if (change.resourceType == ResourceType.Currency) queued += change.value;
            return queued;
        }
    }
}
