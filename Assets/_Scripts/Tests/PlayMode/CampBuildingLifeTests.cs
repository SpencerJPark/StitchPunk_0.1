using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // Taking buildings down (OS-D38), camps left behind (OS-D16) and charging batteries.
    public sealed class CampBuildingLifeTests
    {
        private const float SecondsPerDay = 1440f;
        private const int BuildingCostWood = 8;
        private const int CaravanSpace = 60;

        private World testWorld;
        private EntityManager entityManager;
        private BlobAssetReference<BuildingLibraryBlob> libraryBlob;
        private Entity player;
        private Entity caravan;
        private Entity clock;
        private Entity ruinPrefab;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CampBuildingLifeTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            entityManager = testWorld.EntityManager;

            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref BuildingLibraryBlob root = ref blobBuilder.ConstructRoot<BuildingLibraryBlob>();
            BlobBuilderArray<BuildingDefinitionBlob> definitions = blobBuilder.Allocate(ref root.definitions, 1);
            definitions[0].displayName = "Test Building";
            definitions[0].footprintCells = new int2(1, 1);
            BlobBuilderArray<BuildingCostBlob> cost = blobBuilder.Allocate(ref definitions[0].cost, 1);
            cost[0] = new BuildingCostBlob { resourceType = ResourceType.Wood, amount = BuildingCostWood };
            libraryBlob = blobBuilder.CreateBlobAssetReference<BuildingLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();

            ruinPrefab = entityManager.CreateEntity(typeof(LocalTransform), typeof(Prefab));
            Entity library = entityManager.CreateEntity(typeof(BuildingLibrary), typeof(BuildingRuinPrefab));
            entityManager.SetComponentData(library, new BuildingLibrary { library = libraryBlob });
            entityManager.SetComponentData(library, new BuildingRuinPrefab { prefab = ruinPrefab });

            clock = entityManager.CreateEntity(typeof(WorldClock));
            SetClock(0.0);

            caravan = CreateLedger(float3.zero);
            entityManager.GetBuffer<StorageCapacity>(caravan).Add(new StorageCapacity { resourceType = CargoSpace.SHARED_LIMIT_ROW, cap = CaravanSpace });
            entityManager.GetBuffer<StorageCapacity>(caravan).Add(new StorageCapacity { resourceType = ResourceType.Electricity, cap = 100 });
            SetStock(caravan, ResourceType.Wood, 0);
            SetStock(caravan, ResourceType.Ore, 0);
            SetStock(caravan, ResourceType.ScrapMetal, 0);
            SetStock(caravan, ResourceType.Electricity, 0);

            player = entityManager.CreateEntity(
                typeof(Player), typeof(LocalTransform), typeof(PlayerWorkstationLink), typeof(ResourceLedgerLink),
                typeof(PlayerBuildMode), typeof(BuildCursorInput), typeof(BuildPreview));
            entityManager.SetComponentData(player, LocalTransform.Identity);
            entityManager.SetComponentData(player, new PlayerWorkstationLink { workstation = caravan });
            entityManager.SetComponentData(player, new ResourceLedgerLink { ledgerHolder = caravan });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (libraryBlob.IsCreated) libraryBlob.Dispose();
            while (CommandFeedback.TryDequeue(out string ignoredMessage)) { }
        }

        [Test]
        public void HoldingX_TakesTheBuildingDown_AndReturnsHalfItsCostAndItsContents()
        {
            Entity store = CreateStore(new int2(3, 0), ResourceType.Ore, 10, 60);
            PointAt(new int2(3, 0), true);

            HoldFor(3);

            Assert.IsFalse(entityManager.Exists(store));
            Assert.AreEqual(BuildingCostWood / 2, Queued(caravan, ResourceType.Wood));
            Assert.AreEqual(10, Queued(caravan, ResourceType.Ore));
        }

        [Test]
        public void ATapDoesNothing()
        {
            Entity store = CreateStore(new int2(3, 0), ResourceType.Ore, 10, 60);
            PointAt(new int2(3, 0), true);
            HoldFor(2); // the first update only finds the building: 0.5 s held, under the limit
            PointAt(new int2(3, 0), false);
            HoldFor(1);

            Assert.IsTrue(entityManager.Exists(store));
            Assert.AreEqual(0f, entityManager.GetComponentData<BuildPreview>(player).takeDownHeldSeconds);
        }

        [Test]
        public void ContentsGoToAnotherStoreFirst()
        {
            CreateStore(new int2(3, 0), ResourceType.Ore, 10, 60);
            Entity otherStore = CreateStore(new int2(6, 0), ResourceType.Ore, 53, 60);
            PointAt(new int2(3, 0), true);

            HoldFor(3);

            Assert.AreEqual(7, Queued(otherStore, ResourceType.Ore));
            Assert.AreEqual(3, Queued(caravan, ResourceType.Ore));
        }

        [Test]
        public void WithNoRoomForTheContents_ItStays_AndNothingMoves()
        {
            SetStock(caravan, ResourceType.Wood, 48); // 12 left: the 10 ore and the 4 wood back fit singly but not together
            Entity store = CreateStore(new int2(3, 0), ResourceType.Ore, 10, 60);
            PointAt(new int2(3, 0), true);

            HoldFor(6);

            Assert.IsTrue(entityManager.Exists(store));
            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(caravan).Length);
            Assert.Less(entityManager.GetComponentData<BuildPreview>(player).takeDownHeldSeconds, 0f, "A refusal must not repeat while X stays down");
        }

        [Test]
        public void ASmelterGivesBackWhatIsInIt_AndWhatItsWorkerCarries()
        {
            Entity smelter = CreateBuilding(new int2(3, 0));
            entityManager.AddComponentData(smelter, new Smelter { oreInHopper = 4, woodInHopper = 3, oreWithWorker = 2, scrapWithWorker = 1 });
            entityManager.AddComponentData(smelter, new ResourceNode { resourceType = ResourceType.ScrapMetal, remaining = 5 });
            PointAt(new int2(3, 0), true);

            HoldFor(3);

            Assert.IsFalse(entityManager.Exists(smelter));
            Assert.AreEqual(6, Queued(caravan, ResourceType.Ore));
            Assert.AreEqual(3 + BuildingCostWood / 2, Queued(caravan, ResourceType.Wood));
            Assert.AreEqual(6, Queued(caravan, ResourceType.ScrapMetal));
        }

        [Test]
        public void ACampYouStayAt_NeverDecays()
        {
            Entity building = CreateBuilding(new int2(3, 0));
            PassDays(10);
            Assert.IsTrue(entityManager.Exists(building));
        }

        [Test]
        public void ABuildingLeftBehind_BecomesARuin()
        {
            Entity building = CreateBuilding(new int2(3, 0));
            DriveAway(200f);

            PassDays(1);
            Assert.IsTrue(entityManager.Exists(building), "One day away is too soon");
            PassDays(3);

            Assert.IsFalse(entityManager.Exists(building));
            EntityQuery ruinQuery = entityManager.CreateEntityQuery(typeof(BuildingRuin));
            Assert.AreEqual(1, ruinQuery.CalculateEntityCount());
            Assert.AreNotEqual(BuildingFate.Robbed, ruinQuery.GetSingleton<BuildingRuin>().fate);
        }

        [Test]
        public void ComingBack_StartsTheClockAgain()
        {
            Entity building = CreateBuilding(new int2(3, 0));
            DriveAway(200f);
            PassDays(1);
            DriveAway(0f);
            PassDays(1);
            DriveAway(200f);
            PassDays(1);
            Assert.IsTrue(entityManager.Exists(building));
        }

        [Test]
        public void AStoreLeftBehind_IsRobbedBeforeItIsLost()
        {
            Entity store = CreateStore(new int2(3, 0), ResourceType.Wood, 50, 60);
            DriveAway(200f);

            for (int day = 0; day < 30 && entityManager.GetComponentData<BuildingNeglect>(store).timesRobbed == 0; day++) PassDays(1);

            Assert.IsTrue(entityManager.Exists(store));
            Assert.AreEqual(BuildingFate.Robbed, entityManager.GetComponentData<BuildingNeglect>(store).news);
            Assert.AreEqual(30, entityManager.GetBuffer<ResourceStack>(store)[0].amount);

            PassDays(60);
            Assert.IsFalse(entityManager.Exists(store), "A store does not last for ever either");
        }

        [Test]
        public void FartherAway_IsFaster_AndStoresLastLonger()
        {
            Assert.AreEqual(0f, LeftBehindRules.NeglectPerDay(ConstGameData.LeftBehind.NEAR_METRES, false));
            Assert.Greater(LeftBehindRules.NeglectPerDay(600f, false), LeftBehindRules.NeglectPerDay(100f, false));
            Assert.Less(LeftBehindRules.NeglectPerDay(200f, true), LeftBehindRules.NeglectPerDay(200f, false));
        }

        [Test]
        public void TheFurnace_ChargesTheBatteryWiredToTheCaravan_OnceTheCaravanIsFull()
        {
            CreateFurnace();
            Entity looseBattery = CreateStore(new int2(5, 0), ResourceType.Electricity, 0, 100);
            Entity battery = CreateStore(new int2(3, 0), ResourceType.Electricity, 0, 100);
            entityManager.AddComponentData(looseBattery, new PowerStorage());
            entityManager.AddComponentData(looseBattery, new PowerNode { gridNumber = 7 });
            entityManager.AddComponentData(battery, new PowerStorage());
            entityManager.AddComponentData(battery, new PowerNode { wireCount = 1, gridNumber = 7 });
            entityManager.AddComponentData(caravan, new PowerNode { wireCount = 1, gridNumber = 7 });
            SetStock(caravan, ResourceType.Wood, 5);
            SetStock(caravan, ResourceType.Electricity, 99);

            RunSystem<WorkstationFurnaceSystem>();

            Assert.AreEqual(-1, Queued(caravan, ResourceType.Wood));
            Assert.AreEqual(1, Queued(caravan, ResourceType.Electricity));
            Assert.AreEqual(1, Queued(battery, ResourceType.Electricity));
            Assert.AreEqual(0, Queued(looseBattery, ResourceType.Electricity));
        }

        [Test]
        public void TheFurnace_WaitsRatherThanWasteWood_WhenEverythingIsFull()
        {
            Entity furnace = CreateFurnace();
            CreateStore(new int2(3, 0), ResourceType.Electricity, 100, 100);
            SetStock(caravan, ResourceType.Wood, 5);
            SetStock(caravan, ResourceType.Electricity, 100);

            RunSystem<WorkstationFurnaceSystem>();

            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(caravan).Length);
            Assert.IsTrue(entityManager.GetComponentData<WorkstationFurnace>(furnace).hasNowhereToCharge);
        }

        private Entity CreateFurnace()
        {
            Entity furnace = entityManager.CreateEntity(
                typeof(Workstation), typeof(WorkstationFurnace), typeof(WorkstationFurnaceToggleRequest), typeof(WorkstationFurnaceRateStepRequest));
            entityManager.SetComponentEnabled<WorkstationFurnaceToggleRequest>(furnace, false);
            entityManager.SetComponentEnabled<WorkstationFurnaceRateStepRequest>(furnace, false);
            entityManager.SetComponentData(furnace, new Workstation { ownerPlayer = player });
            entityManager.SetComponentData(furnace, new WorkstationFurnace
            {
                isBurning = true, burnRate = FurnaceBurnRate.High, lowRateSecondsPerWood = 0.5f, mediumRateSecondsPerWood = 0.5f,
                highRateSecondsPerWood = 0.5f, electricityPerWood = 2
            });
            return furnace;
        }

        private Entity CreateBuilding(int2 cell)
        {
            Entity building = entityManager.CreateEntity(typeof(LocalTransform), typeof(PlacedBuilding), typeof(BuildingNeglect));
            entityManager.SetComponentData(building, LocalTransform.FromPosition(BuildGridMath.CellCentre(cell, ConstGameData.Building.CELL_SIZE_METRES, 0f)));
            entityManager.SetComponentData(building, new PlacedBuilding { originCell = cell });
            return building;
        }

        private Entity CreateStore(int2 cell, ResourceType resourceType, int amount, int capacity)
        {
            Entity store = CreateBuilding(cell);
            entityManager.AddComponentData(store, new CampStore { resourceType = resourceType });
            entityManager.AddBuffer<ResourceChangeRequest>(store);
            entityManager.AddBuffer<StorageCapacity>(store).Add(new StorageCapacity { resourceType = resourceType, cap = capacity });
            entityManager.AddBuffer<ResourceStack>(store).Add(new ResourceStack { resourceType = resourceType, amount = amount });
            return store;
        }

        private Entity CreateLedger(float3 position)
        {
            Entity ledger = entityManager.CreateEntity(typeof(LocalTransform), typeof(ResourceStack), typeof(StorageCapacity), typeof(ResourceChangeRequest));
            entityManager.SetComponentData(ledger, LocalTransform.FromPosition(position));
            return ledger;
        }

        private void SetStock(Entity ledger, ResourceType resourceType, int amount)
        {
            DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ledger);
            for (int rowIndex = 0; rowIndex < stack.Length; rowIndex++)
            {
                if (stack[rowIndex].resourceType != resourceType) continue;
                stack[rowIndex] = new ResourceStack { resourceType = resourceType, amount = amount };
                return;
            }
            stack.Add(new ResourceStack { resourceType = resourceType, amount = amount });
        }

        private int Queued(Entity ledger, ResourceType resourceType)
        {
            int total = 0;
            DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(ledger);
            for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
                if (requests[requestIndex].resourceType == resourceType) total += requests[requestIndex].value;
            return total;
        }

        private void PointAt(int2 cell, bool holdsX)
        {
            float3 cellCentre = BuildGridMath.CellCentre(cell, ConstGameData.Building.CELL_SIZE_METRES, 0f);
            entityManager.SetComponentData(player, new BuildCursorInput
            {
                rayOrigin = cellCentre + new float3(0f, 10f, 0f), rayDirection = new float3(0f, -1f, 0f), hasRay = true, takeDownHeld = holdsX
            });
            BuildPreview preview = entityManager.GetComponentData<BuildPreview>(player);
            preview.hasPreview = true;
            preview.ghostPosition = cellCentre;
            entityManager.SetComponentData(player, preview);
        }

        private void HoldFor(int updates)
        {
            for (int updateIndex = 0; updateIndex < updates; updateIndex++) RunSystem<BuildTakeDownSystem>();
        }

        private void DriveAway(float metres)
        {
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(metres, 0f, 0f)));
            entityManager.SetComponentData(caravan, LocalTransform.FromPosition(new float3(metres, 0f, 0f)));
        }

        private void PassDays(int days)
        {
            const int ChecksPerDay = 24;
            for (int checkIndex = 0; checkIndex < days * ChecksPerDay; checkIndex++)
            {
                SetClock(entityManager.GetComponentData<WorldClock>(clock).totalWorldSeconds + SecondsPerDay / ChecksPerDay);
                RunSystem<LeftBehindBuildingSystem>();
            }
        }

        private void SetClock(double totalWorldSeconds)
        {
            entityManager.SetComponentData(clock, new WorldClock { weekNumber = 1, secondsPerDay = SecondsPerDay, totalWorldSeconds = totalWorldSeconds });
        }

        private void RunSystem<T>() where T : unmanaged, ISystem
        {
            SystemHandle handle = testWorld.GetOrCreateSystem<T>();
            handle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
