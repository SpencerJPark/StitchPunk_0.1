using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MinionSmelterWorkSystemTests
    {
        private const int WorkerLoad = ConstGameData.Gathering.SMELTER_WORKER_LOAD;

        private static readonly float3 SmelterPosition = new float3(10f, 0f, 0f);
        private static readonly float3 BesideTheSmelter = new float3(11.5f, 0f, 0f);

        private World testWorld;
        private Entity player;
        private Entity station;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MinionSmelterWorkSystemTests");
            brainLibraryBlob = BuildBrainLibrary();
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            testWorld.SetTime(new TimeData(10.0, 0.1f));

            player = entityManager.CreateEntity(
                typeof(Player), typeof(LocalTransform), typeof(ResourceChangeRequest), typeof(ResourceStack), typeof(PlayerWorkstationLink));
            station = entityManager.CreateEntity(typeof(Workstation), typeof(LocalTransform));
            entityManager.SetComponentData(station, LocalTransform.Identity);
            entityManager.SetComponentData(station, new Workstation { ownerPlayer = player });
            entityManager.SetComponentData(player, new PlayerWorkstationLink { workstation = station });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
        }

        [Test]
        public void AssignedZombie_FetchesFromStorage_FeedsTheHopper_AndBringsTheScrapBack()
        {
            SetStorage(4, 20);
            Entity smelter = CreateSmelter(0, 0, 2);
            Entity minion = CreateMinion(BesideTheSmelter);
            Assign(minion, smelter);

            RunWorkSystem();
            Assert.AreEqual(GatherPhase.SmelterStorageTrip, OrderOf(minion).phase);
            Assert.AreEqual(0, PileOf(smelter));

            RunWorkSystem();
            AssertWalksTo(minion, float3.zero);

            MoveTo(minion, float3.zero);
            RunWorkSystem();
            Assert.AreEqual(2, QueuedChange(ResourceType.ScrapMetal));
            Assert.AreEqual(-4, QueuedChange(ResourceType.Ore));
            Assert.AreEqual(-4, QueuedChange(ResourceType.Wood), "Only the wood the ore needs");
            SetStorage(0, 16);

            RunWorkSystem();
            AssertWalksTo(minion, SmelterPosition - new float3(ConstGameData.Minions.BUILDING_STAND_DISTANCE_METRES, 0f, 0f)); // storage side, not inside it

            MoveTo(minion, BesideTheSmelter);
            RunWorkSystem();
            Assert.AreEqual(4, SmelterOf(smelter).oreInHopper);
            Assert.AreEqual(4, SmelterOf(smelter).woodInHopper);
            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(minion).phase);
        }

        [Test]
        public void NothingToSmelt_WaitsAtTheSmelter_UntilOreArrives()
        {
            SetStorage(0, 20);
            Entity smelter = CreateSmelter(0, 0, 0);
            Entity minion = CreateMinion(BesideTheSmelter);
            Assign(minion, smelter);

            RunWorkSystem();
            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(minion).phase);
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<UtilityActions>(minion).Length);

            SetStorage(1, 20);
            RunWorkSystem();
            Assert.AreEqual(GatherPhase.SmelterStorageTrip, OrderOf(minion).phase);
        }

        [TestCase(false, Description = "Re-ordered")]
        [TestCase(true, Description = "Killed")]
        public void LosingTheWorkerMidTrip_PutsItsLoadBack(bool killed)
        {
            SetStorage(0, 0);
            Entity smelter = CreateSmelter(1, 1, 0);
            Entity minion = CreateMinion(new float3(5f, 0f, 0f));
            Assign(minion, smelter);
            Smelter loadedSmelter = SmelterOf(smelter);
            loadedSmelter.oreWithWorker = 2;
            loadedSmelter.woodWithWorker = 3;
            loadedSmelter.scrapWithWorker = 4;
            testWorld.EntityManager.SetComponentData(smelter, loadedSmelter);

            if (killed) testWorld.EntityManager.SetComponentEnabled<Dead>(minion, true);
            else GatherOrderWriter.EndGather(testWorld.EntityManager, minion);
            RunWorkSystem();

            Assert.AreEqual(Entity.Null, SmelterOf(smelter).worker);
            Assert.AreEqual(3, SmelterOf(smelter).oreInHopper);
            Assert.AreEqual(4, SmelterOf(smelter).woodInHopper);
            Assert.AreEqual(4, PileOf(smelter));
            Assert.AreEqual(0, SmelterOf(smelter).scrapWithWorker);
            Assert.AreEqual(GatherPhase.None, OrderOf(minion).phase);
        }

        [Test]
        public void AssigningAGroup_TakesOnlyTheNearest_AndReplacesTheOldWorker()
        {
            Entity smelter = CreateSmelter(0, 0, 0);
            Entity oldWorker = CreateMinion(BesideTheSmelter);
            Assign(oldWorker, smelter);
            Entity farMinion = CreateMinion(new float3(30f, 0f, 0f));
            Entity nearMinion = CreateMinion(new float3(13f, 0f, 0f));

            NativeArray<Entity> group = new NativeArray<Entity>(new[] { farMinion, nearMinion }, Allocator.Temp);
            Assert.IsTrue(GatherOrderWriter.AssignSmelterWorker(testWorld.EntityManager, group, player, smelter));
            group.Dispose();

            Assert.AreEqual(nearMinion, SmelterOf(smelter).worker);
            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(nearMinion).phase);
            Assert.AreEqual(GatherPhase.None, OrderOf(farMinion).phase);
            Assert.AreEqual(GatherPhase.None, OrderOf(oldWorker).phase);
        }

        [Test]
        public void TwoWorkersAtStorageTogether_NeverTakeTheSameOre()
        {
            SetStorage(WorkerLoad, 50);
            Entity firstSmelter = CreateSmelter(0, 0, 0);
            Entity secondSmelter = CreateSmelter(0, 0, 0);
            Entity firstMinion = CreateMinion(BesideTheSmelter);
            Entity secondMinion = CreateMinion(BesideTheSmelter);
            Assign(firstMinion, firstSmelter);
            Assign(secondMinion, secondSmelter);
            RunWorkSystem();
            Assert.AreEqual(GatherPhase.SmelterStorageTrip, OrderOf(secondMinion).phase);

            MoveTo(firstMinion, float3.zero);
            MoveTo(secondMinion, float3.zero);
            RunWorkSystem();

            Assert.AreEqual(-WorkerLoad, QueuedChange(ResourceType.Ore));
        }

        [Test]
        public void WithStoresAtCamp_VisitsEachOne_AndLeavesTheCaravanAlone()
        {
            SetStorage(0, 0);
            float3 besideScrap = new float3(1.6f, 0f, 20f);
            float3 besideOre = new float3(1.6f, 0f, -10f);
            float3 besideWood = new float3(1.6f, 0f, -20f);
            Entity scrapStore = CreateStore(ResourceType.ScrapMetal, new float3(0f, 0f, 20f), 0, 60);
            Entity oreStore = CreateStore(ResourceType.Ore, new float3(0f, 0f, -10f), 3, 60);
            Entity woodStore = CreateStore(ResourceType.Wood, new float3(0f, 0f, -20f), 50, 60);
            Entity smelter = CreateSmelter(0, 0, 2);
            Entity minion = CreateMinion(BesideTheSmelter);
            Assign(minion, smelter);

            RunWorkSystem();
            MoveTo(minion, besideScrap);
            RunWorkSystem();
            MoveTo(minion, besideOre);
            RunWorkSystem();
            Assert.AreEqual(GatherPhase.SmelterStorageTrip, OrderOf(minion).phase, "Still needs the wood");
            MoveTo(minion, besideWood);
            RunWorkSystem();

            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(minion).phase);
            Assert.AreEqual(2, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(scrapStore)[0].value);
            Assert.AreEqual(-3, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(oreStore)[0].value);
            Assert.AreEqual(-3, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(woodStore)[0].value);
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length);
        }

        [Test]
        public void FullCaravan_WorkerStillFetchesOre_AndKeepsItsScrap()
        {
            SetStorage(5, 5);
            LimitCaravanTo(10);
            Entity smelter = CreateSmelter(0, 0, 2);
            Entity minion = CreateMinion(BesideTheSmelter);
            Assign(minion, smelter);
            RunWorkSystem();
            MoveTo(minion, float3.zero);
            RunWorkSystem();

            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(minion).phase);
            Assert.AreEqual(5, SmelterOf(smelter).oreWithWorker);
            Assert.AreEqual(2, SmelterOf(smelter).scrapWithWorker);
            Assert.AreEqual(0, QueuedChange(ResourceType.ScrapMetal));
        }

        [Test]
        public void Loader_CarriesFromTheStoreToTheCaravan_UntilTheCaravanIsFull()
        {
            SetStorage(0, 0);
            LimitCaravanTo(8);
            Entity store = CreateStore(ResourceType.Wood, new float3(0f, 0f, 20f), 50, 60);
            Entity minion = CreateMinion(new float3(0f, 0f, 5f));
            Assert.AreEqual(1, OrderToStore(minion, store).loadingCount);

            RunLoadSystem();
            AssertWalksTo(minion, new float3(0f, 0f, 20f - ConstGameData.Minions.BUILDING_STAND_DISTANCE_METRES));
            MoveTo(minion, new float3(0f, 0f, 18.4f));
            RunLoadSystem();
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(store).Length, "Still the store's until it arrives");
            MoveTo(minion, float3.zero);
            RunLoadSystem();
            Assert.AreEqual(6, QueuedChange(ResourceType.Wood));
            Assert.AreEqual(-6, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(store)[0].value);

            MoveTo(minion, new float3(0f, 0f, 18.4f));
            RunLoadSystem();
            MoveTo(minion, float3.zero);
            RunLoadSystem();
            Assert.AreEqual(8, QueuedChange(ResourceType.Wood), "Only the last 2 fit");
            RunLoadSystem();
            Assert.AreEqual(GatherPhase.None, OrderOf(minion).phase);
        }

        [Test]
        public void Loader_WhoseCaravanDroveOff_StandsDown_AndTheGoodsStay()
        {
            SetStorage(0, 0);
            Entity store = CreateStore(ResourceType.Wood, new float3(0f, 0f, 20f), 50, 60);
            Entity minion = CreateMinion(new float3(0f, 0f, 18.4f));
            OrderToStore(minion, store);
            RunLoadSystem();
            Assert.AreEqual(GatherPhase.CarryingToCaravan, OrderOf(minion).phase);

            testWorld.EntityManager.SetComponentData(station, LocalTransform.FromPosition(new float3(500f, 0f, 0f)));
            RunLoadSystem();

            Assert.AreEqual(GatherPhase.None, OrderOf(minion).phase);
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(store).Length);
        }

        [Test]
        public void OrderingAGathererToAStore_DeliversThereFirst_ThenLoadsOnTheSecondOrder()
        {
            Entity store = CreateStore(ResourceType.Wood, new float3(0f, 0f, 20f), 50, 60);
            Entity gatherer = CreateMinion(float3.zero);
            testWorld.EntityManager.SetComponentData(gatherer, new MinionGatherOrder { phase = GatherPhase.ToNode, resourceType = ResourceType.Wood });

            Assert.AreEqual(1, OrderToStore(gatherer, store).deliveringCount);
            Assert.AreEqual(GatherPhase.ToNode, OrderOf(gatherer).phase);
            Assert.AreEqual(store, OrderOf(gatherer).preferredStore);

            Assert.AreEqual(1, OrderToStore(gatherer, store).loadingCount);
            Assert.AreEqual(GatherPhase.LoadingAtStore, OrderOf(gatherer).phase);
        }

        private GatherOrderWriter.StoreOrderResult OrderToStore(Entity minion, Entity store)
        {
            NativeArray<Entity> single = new NativeArray<Entity>(new[] { minion }, Allocator.Temp);
            GatherOrderWriter.StoreOrderResult result = GatherOrderWriter.OrderToStore(testWorld.EntityManager, single, player, store, true);
            single.Dispose();
            return result;
        }

        private void LimitCaravanTo(int sharedLimit)
        {
            testWorld.EntityManager.AddBuffer<StorageCapacity>(player)
                .Add(new StorageCapacity { resourceType = CargoSpace.SHARED_LIMIT_ROW, cap = sharedLimit });
        }

        private void RunLoadSystem()
        {
            testWorld.GetOrCreateSystem<MinionCaravanLoadSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private Entity CreateStore(ResourceType resourceType, float3 position, int amount, int capacity)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity store = entityManager.CreateEntity(
                typeof(CampStore), typeof(LocalTransform), typeof(ResourceStack), typeof(StorageCapacity), typeof(ResourceChangeRequest));
            entityManager.SetComponentData(store, new CampStore { resourceType = resourceType });
            entityManager.SetComponentData(store, LocalTransform.FromPosition(position));
            entityManager.GetBuffer<ResourceStack>(store).Add(new ResourceStack { resourceType = resourceType, amount = amount });
            entityManager.GetBuffer<StorageCapacity>(store).Add(new StorageCapacity { resourceType = resourceType, cap = capacity });
            return store;
        }

        // CampPower_System.md CP-D2
        [Test]
        public void TheGeneratorsZombie_RefillsItFromStorage_AndLosesNothingWhenPulledOff()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity generator = entityManager.CreateEntity(typeof(GeneratorFuel), typeof(PowerGenerator), typeof(LocalTransform));
            entityManager.SetComponentData(generator, LocalTransform.FromPosition(SmelterPosition));
            entityManager.SetComponentData(generator, new GeneratorFuel { woodInHopper = ConstGameData.Power.GENERATOR_REFILL_AT_WOOD_LEFT + 1 });
            SetStorage(0, 50);
            Entity minion = CreateMinion(BesideTheSmelter);
            NativeArray<Entity> single = new NativeArray<Entity>(new[] { minion }, Allocator.Temp);
            Assert.IsTrue(GatherOrderWriter.AssignGeneratorWorker(entityManager, single, player, generator));
            single.Dispose();

            RunGeneratorWorkSystem();
            Assert.AreEqual(GatherPhase.TendingGenerator, OrderOf(minion).phase, "Still enough wood in it");

            GeneratorFuel fuel = entityManager.GetComponentData<GeneratorFuel>(generator);
            fuel.woodInHopper = 1;
            entityManager.SetComponentData(generator, fuel);
            RunGeneratorWorkSystem();
            RunGeneratorWorkSystem();
            AssertWalksTo(minion, float3.zero);

            MoveTo(minion, float3.zero);
            RunGeneratorWorkSystem();
            Assert.AreEqual(-ConstGameData.Power.GENERATOR_WORKER_LOAD, QueuedChange(ResourceType.Wood));
            MoveTo(minion, BesideTheSmelter);
            RunGeneratorWorkSystem();
            Assert.AreEqual(1 + ConstGameData.Power.GENERATOR_WORKER_LOAD, entityManager.GetComponentData<GeneratorFuel>(generator).woodInHopper);

            fuel = entityManager.GetComponentData<GeneratorFuel>(generator);
            fuel.woodWithWorker = 3;
            entityManager.SetComponentData(generator, fuel);
            GatherOrderWriter.EndGather(entityManager, minion);
            RunGeneratorWorkSystem();
            fuel = entityManager.GetComponentData<GeneratorFuel>(generator);
            Assert.AreEqual(Entity.Null, fuel.worker);
            Assert.AreEqual(4 + ConstGameData.Power.GENERATOR_WORKER_LOAD, fuel.woodInHopper);
        }

        private void RunGeneratorWorkSystem()
        {
            testWorld.GetOrCreateSystem<MinionGeneratorWorkSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private void Assign(Entity minion, Entity smelter)
        {
            NativeArray<Entity> single = new NativeArray<Entity>(new[] { minion }, Allocator.Temp);
            Assert.IsTrue(GatherOrderWriter.AssignSmelterWorker(testWorld.EntityManager, single, player, smelter));
            single.Dispose();
        }

        // Also clears the queue, standing in for ResourceChangeSystem having applied it.
        private void SetStorage(int ore, int wood)
        {
            DynamicBuffer<ResourceStack> stack = testWorld.EntityManager.GetBuffer<ResourceStack>(player);
            stack.Clear();
            stack.Add(new ResourceStack { resourceType = ResourceType.Ore, amount = ore });
            stack.Add(new ResourceStack { resourceType = ResourceType.Wood, amount = wood });
            testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Clear();
        }

        private int QueuedChange(ResourceType resourceType)
        {
            DynamicBuffer<ResourceChangeRequest> requests = testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player);
            int total = 0;
            for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
                if (requests[requestIndex].resourceType == resourceType) total += requests[requestIndex].value;
            return total;
        }

        private Entity CreateSmelter(int oreInHopper, int woodInHopper, int scrapInPile)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity smelter = entityManager.CreateEntity(typeof(Smelter), typeof(ResourceNode), typeof(KeepWhenEmptied), typeof(LocalTransform));
            entityManager.SetComponentData(smelter, LocalTransform.FromPosition(SmelterPosition));
            entityManager.SetComponentData(smelter, new Smelter { oreInHopper = oreInHopper, woodInHopper = woodInHopper });
            entityManager.SetComponentData(smelter, new ResourceNode
            {
                resourceType = ResourceType.ScrapMetal, remaining = scrapInPile, harvestSeconds = 3f, loadPerTrip = 1,
            });
            return smelter;
        }

        private Entity CreateMinion(float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity minion = entityManager.CreateEntity(
                typeof(PlayerUnitBrain), typeof(Dead), typeof(MinionGatherOrder), typeof(LocalTransform), typeof(UnitData), typeof(UtilityActions));
            entityManager.SetComponentEnabled<Dead>(minion, false);
            entityManager.SetComponentData(minion, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(minion, new UnitData { unitType = UnitType.MaleCitizen });
            return minion;
        }

        private void MoveTo(Entity minion, float3 position)
        {
            testWorld.EntityManager.SetComponentData(minion, LocalTransform.FromPosition(position));
        }

        private void AssertWalksTo(Entity minion, float3 expectedDestination)
        {
            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(minion);
            Assert.Greater(actions.Length, 0);
            Assert.Less(math.distance(expectedDestination, actions[actions.Length - 1].targetPosition), 0.001f);
        }

        private MinionGatherOrder OrderOf(Entity minion)
        {
            return testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
        }

        private Smelter SmelterOf(Entity smelter)
        {
            return testWorld.EntityManager.GetComponentData<Smelter>(smelter);
        }

        private int PileOf(Entity smelter)
        {
            return testWorld.EntityManager.GetComponentData<ResourceNode>(smelter).remaining;
        }

        private void RunWorkSystem()
        {
            testWorld.GetOrCreateSystem<MinionSmelterWorkSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private static BlobAssetReference<BrainLibraryBlob> BuildBrainLibrary()
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob root = ref builder.ConstructRoot<BrainLibraryBlob>();

            int brainCount = BlobLibraryUtils.EnumCount<UnitType>();
            BlobBuilderArray<BrainBlob> brainsBuilder = builder.Allocate(ref root.brains, brainCount);
            for (int brainIndex = 0; brainIndex < brainCount; brainIndex++)
            {
                brainsBuilder[brainIndex].unitType = (UnitType)brainIndex;
                if ((UnitType)brainIndex == UnitType.MaleCitizen)
                {
                    BlobBuilderArray<int> actionDefIndices =
                        builder.Allocate(ref brainsBuilder[brainIndex].actionDefIndices, 1);
                    actionDefIndices[0] = 0;
                }
                else
                {
                    builder.Allocate(ref brainsBuilder[brainIndex].actionDefIndices, 0);
                }
            }

            BlobBuilderArray<ActionDefBlob> actionDefsBuilder = builder.Allocate(ref root.actionDefs, 1);
            actionDefsBuilder[0].actionType = ActionType.Wander;
            builder.Allocate(ref actionDefsBuilder[0].considerations, 0);

            BlobAssetReference<BrainLibraryBlob> blob =
                builder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            builder.Dispose();
            return blob;
        }
    }
}
