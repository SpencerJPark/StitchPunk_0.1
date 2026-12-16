using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class PlayerHarvestSystemTests
    {
        private const float SecondsPerUpdate = 0.5f;

        private World testWorld;
        private SystemHandle harvestSystem;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PlayerHarvestSystemTests");
            testWorld.SetTime(new TimeData(10.0, SecondsPerUpdate));
            harvestSystem = testWorld.GetOrCreateSystem<PlayerHarvestSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            while (CommandFeedback.TryDequeue(out string message)) { }
        }

        [Test]
        public void Harvest_HeldUnderTwoSeconds_QueuesNothing_ThenOneAtTwoSeconds()
        {
            Entity node = CreateNode(ResourceType.Wood, 5);
            Entity player = CreatePlayer(node);

            RunUpdates(3);
            Assert.AreEqual(0, ReadRequests(player).Length);

            RunUpdates(1);
            DynamicBuffer<ResourceChangeRequest> requests = ReadRequests(player);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.Wood, requests[0].resourceType);
            Assert.AreEqual(1, requests[0].value);
            Assert.AreEqual(4, testWorld.EntityManager.GetComponentData<ResourceNode>(node).remaining);
        }

        [Test]
        public void Harvest_ReleasedEarly_Stops()
        {
            Entity node = CreateNode(ResourceType.Wood, 5);
            Entity player = CreatePlayer(node);

            RunUpdates(2);
            testWorld.EntityManager.SetComponentEnabled<InteractHeldPlayerInput>(player, false);
            RunUpdates(1);
            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerHarvest>(player));

            testWorld.EntityManager.SetComponentEnabled<InteractHeldPlayerInput>(player, true);
            RunUpdates(6);
            Assert.AreEqual(0, ReadRequests(player).Length);
        }

        [Test]
        public void Grave_GivesExactlyOneCorpse_AndDestroysOnlyTheMound()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity headstone = entityManager.CreateEntity(typeof(LocalTransform));
            Entity mound = CreateNode(ResourceType.Corpse, 1);
            Entity player = CreatePlayer(mound);

            RunUpdates(4);

            DynamicBuffer<ResourceChangeRequest> requests = ReadRequests(player);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.Corpse, requests[0].resourceType);
            Assert.AreEqual(1, requests[0].value);
            Assert.IsFalse(entityManager.Exists(mound));
            Assert.IsTrue(entityManager.Exists(headstone));
            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerHarvest>(player));

            RunUpdates(6);
            Assert.AreEqual(1, ReadRequests(player).Length);
        }

        [Test]
        public void Smelter_EmptiedByTending_IsNotDestroyed()
        {
            Entity smelter = CreateSmelter(1, 0, 0);
            Entity player = CreatePlayer(smelter);

            RunUpdates(1);

            DynamicBuffer<ResourceChangeRequest> requests = ReadRequests(player);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.ScrapMetal, requests[0].resourceType);
            Assert.AreEqual(1, requests[0].value);
            Assert.IsTrue(testWorld.EntityManager.Exists(smelter));
        }

        [Test]
        public void Tending_CollectsBeforeLoading()
        {
            Entity smelter = CreateSmelter(2, 0, 0);
            Entity player = CreatePlayer(smelter);
            SetLedger(player, ResourceType.Ore, 5);
            SetLedger(player, ResourceType.Wood, 5);

            RunUpdates(2);
            DynamicBuffer<ResourceChangeRequest> requests = ReadRequests(player);
            Assert.AreEqual(2, requests.Length);
            Assert.AreEqual(ResourceType.ScrapMetal, requests[0].resourceType);
            Assert.AreEqual(ResourceType.ScrapMetal, requests[1].resourceType);
            Smelter afterCollecting = testWorld.EntityManager.GetComponentData<Smelter>(smelter);
            Assert.AreEqual(0, afterCollecting.oreInHopper);
            Assert.AreEqual(0, afterCollecting.woodInHopper);

            RunUpdates(1);
            requests = ReadRequests(player);
            Assert.AreEqual(4, requests.Length);
            Assert.AreEqual(ResourceType.Ore, requests[2].resourceType);
            Assert.AreEqual(-1, requests[2].value);
            Assert.AreEqual(ResourceType.Wood, requests[3].resourceType);
            Assert.AreEqual(-1, requests[3].value);
            Smelter afterLoading = testWorld.EntityManager.GetComponentData<Smelter>(smelter);
            Assert.AreEqual(1, afterLoading.oreInHopper);
            Assert.AreEqual(1, afterLoading.woodInHopper);
        }

        [Test]
        public void Tending_RespectsHopperCap()
        {
            int hopperCap = ConstGameData.Gathering.SMELTER_HOPPER_CAP;
            Entity smelter = CreateSmelter(0, hopperCap, hopperCap);
            Entity player = CreatePlayer(smelter);
            SetLedger(player, ResourceType.Ore, 50);
            SetLedger(player, ResourceType.Wood, 50);

            RunUpdates(1);

            Assert.AreEqual(0, ReadRequests(player).Length);
            Smelter afterTending = testWorld.EntityManager.GetComponentData<Smelter>(smelter);
            Assert.AreEqual(hopperCap, afterTending.oreInHopper);
            Assert.AreEqual(hopperCap, afterTending.woodInHopper);
            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerHarvest>(player));
        }

        [Test]
        public void LockedLoot_IsNotHarvested()
        {
            Entity node = CreateNode(ResourceType.Wood, 3);
            testWorld.EntityManager.AddComponentData(node, new CampLootLocked { camp = Entity.Null });
            Entity player = CreatePlayer(node);

            RunUpdates(1);

            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<OnInteractPlayerInput>(player));
            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerHarvest>(player));
        }

        [Test]
        public void FullCaravan_RefusesMore_UntilAStoreAtCampHasRoom()
        {
            Entity node = CreateNode(ResourceType.Wood, 5);
            Entity player = CreatePlayer(node);
            Entity caravan = CreateCaravan(player, 10, 10);

            RunUpdates(4);
            Assert.AreEqual(0, ReadRequests(caravan).Length);
            Assert.AreEqual(5, testWorld.EntityManager.GetComponentData<ResourceNode>(node).remaining, "Nothing is dug up and lost");

            Entity store = CreateStore(0, 5);
            testWorld.EntityManager.SetComponentEnabled<OnInteractPlayerInput>(player, true);
            RunUpdates(4);
            Assert.AreEqual(0, ReadRequests(caravan).Length);
            Assert.AreEqual(1, ReadRequests(store)[0].value);
        }

        [Test]
        public void LogThatOnlyPartlyFits_LeavesTheRestOnTheGround()
        {
            Entity log = CreateNode(ResourceType.Wood, 4);
            testWorld.EntityManager.AddComponentData(log, new LogPiece { woodAmount = 4 });
            Entity player = CreatePlayer(log);
            Entity caravan = CreateCaravan(player, 7, 10);

            RunUpdates(1);

            Assert.AreEqual(3, ReadRequests(caravan)[0].value);
            Assert.AreEqual(1, testWorld.EntityManager.GetComponentData<ResourceNode>(log).remaining);
            Assert.AreEqual(1, testWorld.EntityManager.GetComponentData<LogPiece>(log).woodAmount);
        }

        [TestCase(false, -2, 2, Description = "E loads the caravan")]
        [TestCase(true, 2, -2, Description = "Shift+E puts away")]
        public void HoldingAtAStore_MovesGoodsBetweenItAndTheCaravan(bool putAway, int expectedStoreChange, int expectedCaravanChange)
        {
            Entity store = CreateStore(8, 60);
            Entity player = CreatePlayer(store);
            Entity caravan = CreateCaravan(player, 5, 60);
            testWorld.EntityManager.SetComponentData(player, new InteractHeldPlayerInput { putAwayHeld = putAway });

            RunUpdates(1);

            Assert.AreEqual(expectedStoreChange, ReadRequests(store)[0].value);
            Assert.AreEqual(expectedCaravanChange, ReadRequests(caravan)[0].value);
        }

        [Test]
        public void LoadingFromAStore_StopsAtTheCaravansLimit()
        {
            Entity store = CreateStore(8, 60);
            Entity player = CreatePlayer(store);
            Entity caravan = CreateCaravan(player, 9, 10);

            RunUpdates(3);

            Assert.AreEqual(1, ReadRequests(caravan).Length);
            Assert.AreEqual(1, ReadRequests(caravan)[0].value);
            Assert.AreEqual(-1, ReadRequests(store)[0].value);
            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerHarvest>(player));
        }

        [TestCase(8, 0)]
        [TestCase(7, 1)]
        public void ABodyNeedsThreeSpacesInTheCaravan(int woodAboard, int bodiesStored)
        {
            Entity mound = CreateNode(ResourceType.Corpse, 1);
            Entity player = CreatePlayer(mound);
            Entity caravan = CreateCaravan(player, woodAboard, 10);

            RunUpdates(4);

            Assert.AreEqual(bodiesStored, ReadRequests(caravan).Length);
            Assert.AreEqual(bodiesStored == 0, testWorld.EntityManager.Exists(mound));
        }

        private Entity CreateCaravan(Entity player, int woodAboard, int sharedLimit)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity caravan = entityManager.CreateEntity(
                typeof(LocalTransform), typeof(ResourceStack), typeof(StorageCapacity), typeof(ResourceChangeRequest));
            entityManager.GetBuffer<ResourceStack>(caravan).Add(new ResourceStack { resourceType = ResourceType.Wood, amount = woodAboard });
            entityManager.GetBuffer<StorageCapacity>(caravan).Add(new StorageCapacity { resourceType = CargoSpace.SHARED_LIMIT_ROW, cap = sharedLimit });
            entityManager.AddComponentData(player, new ResourceLedgerLink { ledgerHolder = caravan });
            return caravan;
        }

        private Entity CreateStore(int wood, int capacity)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity store = entityManager.CreateEntity(
                typeof(CampStore), typeof(LocalTransform), typeof(ResourceStack), typeof(StorageCapacity), typeof(ResourceChangeRequest));
            entityManager.SetComponentData(store, new CampStore { resourceType = ResourceType.Wood });
            entityManager.GetBuffer<ResourceStack>(store).Add(new ResourceStack { resourceType = ResourceType.Wood, amount = wood });
            entityManager.GetBuffer<StorageCapacity>(store).Add(new StorageCapacity { resourceType = ResourceType.Wood, cap = capacity });
            return store;
        }

        private void RunUpdates(int updateCount)
        {
            for (int updateIndex = 0; updateIndex < updateCount; updateIndex++)
                harvestSystem.Update(testWorld.Unmanaged);
        }

        private DynamicBuffer<ResourceChangeRequest> ReadRequests(Entity player)
        {
            return testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player);
        }

        private Entity CreateNode(ResourceType resourceType, int remaining)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity node = entityManager.CreateEntity();
            entityManager.AddComponentData(node, new ResourceNode { resourceType = resourceType, remaining = remaining });
            return node;
        }

        private Entity CreateSmelter(int scrapRemaining, int oreInHopper, int woodInHopper)
        {
            Entity smelter = CreateNode(ResourceType.ScrapMetal, scrapRemaining);
            testWorld.EntityManager.AddComponentData(smelter, new Smelter { oreInHopper = oreInHopper, woodInHopper = woodInHopper });
            testWorld.EntityManager.AddComponent<KeepWhenEmptied>(smelter);
            return smelter;
        }

        // Starts mid-press: E just pressed and still held, aimed at targetNode.
        private Entity CreatePlayer(Entity targetNode)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = entityManager.CreateEntity();
            entityManager.AddComponent<Player>(player);
            entityManager.AddComponentData(player, new Target { entity = targetNode });
            entityManager.AddComponent<OnInteractPlayerInput>(player);
            entityManager.AddComponent<InteractHeldPlayerInput>(player);
            entityManager.AddComponent<PlayerHarvest>(player);
            entityManager.SetComponentEnabled<PlayerHarvest>(player, false);
            DynamicBuffer<ResourceStack> stack = entityManager.AddBuffer<ResourceStack>(player);
            stack.Add(new ResourceStack { resourceType = ResourceType.Wood, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.Ore, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.Corpse, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.ScrapMetal, amount = 0 });
            entityManager.AddBuffer<ResourceChangeRequest>(player);
            return player;
        }

        private void SetLedger(Entity player, ResourceType resourceType, int amount)
        {
            DynamicBuffer<ResourceStack> stack = testWorld.EntityManager.GetBuffer<ResourceStack>(player);
            for (int rowIndex = 0; rowIndex < stack.Length; rowIndex++)
            {
                if (stack[rowIndex].resourceType != resourceType) continue;
                stack[rowIndex] = new ResourceStack { resourceType = resourceType, amount = amount };
            }
        }
    }
}
