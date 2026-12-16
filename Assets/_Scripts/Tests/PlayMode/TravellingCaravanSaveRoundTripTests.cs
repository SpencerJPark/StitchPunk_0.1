using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class TravellingCaravanSaveRoundTripTests
    {
        private const float PositionTolerance = 0.05f;

        // Real bodies carry one: a destroyed body goes on existing until it is cleaned up.
        private struct LeftBehindAfterDestroy : ICleanupComponentData { }

        private World testWorld;
        private Entity playerEntity;
        private Entity townZone;
        private Entity campZone;
        private Entity wagonA;
        private Entity wagonB;
        private Entity wagonC;
        private Entity crewDummyB;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("TravellingCaravanSaveRoundTripTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            EntityManager entityManager = testWorld.EntityManager;

            playerEntity = entityManager.CreateEntity(typeof(Player));
            entityManager.CreateEntity(typeof(GameDataTag), typeof(SaveRequest));

            Entity clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { totalWorldSeconds = 500.0, secondsPerDay = 1440f, weekNumber = 1 });

            townZone = CreateZone(CaravanStopZoneKind.TownParking, new float3(0f, 0f, 0f), new float3(0f, 0f, 0f), new float3(10f, 0f, 0f), new float3(20f, 0f, 0f));
            campZone = CreateZone(CaravanStopZoneKind.Camp, new float3(100f, 0f, 0f), new float3(100f, 0f, 0f), new float3(110f, 0f, 0f));

            wagonA = CreateWagon(CaravanCrewKind.Trader, TravellingCaravanPhase.Parked, new float3(0f, 0f, 0f), out Entity crewDummyA);
            wagonB = CreateWagon(CaravanCrewKind.Traveller, TravellingCaravanPhase.Travelling, new float3(50f, 0f, 0f), out crewDummyB);
            wagonC = CreateWagon(CaravanCrewKind.Bandit, TravellingCaravanPhase.Abandoned, new float3(20f, 0f, 30f), out Entity crewDummyC);
            Assert.AreNotEqual(Entity.Null, crewDummyA);
            Assert.AreNotEqual(Entity.Null, crewDummyC);

            TravellingCaravan caravanA = entityManager.GetComponentData<TravellingCaravan>(wagonA);
            caravanA.occupiedZone = townZone;
            caravanA.occupiedBayIndex = 0;
            caravanA.stayUntilWorldSeconds = 800.0;
            entityManager.SetComponentData(wagonA, caravanA);
            SetBayOccupant(townZone, 0, wagonA);
            SetCargo(wagonA, new TradeGoods { resourceType = ResourceType.Wood, amount = 7 }, new TradeGoods { resourceType = ResourceType.Currency, amount = 25 });
            entityManager.SetComponentData(wagonA, new Health { healthAmount = 150, healthAmountMax = 200 });

            TravellingCaravan caravanB = entityManager.GetComponentData<TravellingCaravan>(wagonB);
            caravanB.destinationZone = campZone;
            caravanB.destinationBayIndex = 1;
            entityManager.SetComponentData(wagonB, caravanB);
            SetBayOccupant(campZone, 1, wagonB);
            SetCargo(wagonB, new TradeGoods { resourceType = ResourceType.ScrapMetal, amount = 3 });

            DynamicBuffer<CaravanCrewSlot> slotsC = entityManager.GetBuffer<CaravanCrewSlot>(wagonC);
            CaravanCrewSlot deadSlot = slotsC[0];
            deadSlot.isDead = true;
            deadSlot.unit = Entity.Null;
            slotsC[0] = deadSlot;
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
        }

        [Test]
        public void SnapshotRoundTripsWagonsWithCargoAndItineraryPosition()
        {
            EntityManager entityManager = testWorld.EntityManager;

            RunSaveSync();

            TravellingCaravanSnapshot snapshot = entityManager.GetComponentData<TravellingCaravanSnapshot>(playerEntity);
            Assert.AreEqual(3, snapshot.wagons.Length);
            Assert.AreEqual(1, snapshot.hasData);

            ScrambleLiveState();
            RunLoadSync();

            Assert.AreEqual(3, CountWagons());

            TravellingCaravan restoredA = entityManager.GetComponentData<TravellingCaravan>(wagonA);
            Assert.AreEqual(0f, math.distance(new float3(0f, 0f, 0f), entityManager.GetComponentData<LocalTransform>(wagonA).Position), PositionTolerance);
            Assert.AreEqual(TravellingCaravanPhase.Parked, restoredA.phase);
            Assert.AreEqual(townZone, restoredA.occupiedZone);
            Assert.AreEqual(wagonA, entityManager.GetBuffer<CaravanStopBay>(townZone)[0].occupant);
            Assert.AreEqual(800.0, restoredA.stayUntilWorldSeconds, 0.01);
            Assert.AreEqual(7, GetAmount(wagonA, ResourceType.Wood));
            Assert.AreEqual(25, GetAmount(wagonA, ResourceType.Currency));
            Assert.AreEqual(150, entityManager.GetComponentData<Health>(wagonA).healthAmount);

            TravellingCaravan restoredB = entityManager.GetComponentData<TravellingCaravan>(wagonB);
            Assert.AreEqual(0f, math.distance(new float3(50f, 0f, 0f), entityManager.GetComponentData<LocalTransform>(wagonB).Position), PositionTolerance);
            Assert.AreEqual(TravellingCaravanPhase.Boarding, restoredB.phase);
            Assert.AreEqual(campZone, restoredB.destinationZone);
            DynamicBuffer<CaravanRouteWaypoint> route = entityManager.GetBuffer<CaravanRouteWaypoint>(wagonB);
            Assert.Greater(route.Length, 0);
            float3 routeEnd = route[route.Length - 1].position;
            DynamicBuffer<CaravanStopBay> campBays = entityManager.GetBuffer<CaravanStopBay>(campZone);
            bool endsAtCampBay = false;
            for (int bayIndex = 0; bayIndex < campBays.Length; bayIndex++)
            {
                if (math.distance(campBays[bayIndex].position, routeEnd) <= PositionTolerance)
                {
                    endsAtCampBay = true;
                }
            }
            Assert.IsTrue(endsAtCampBay, "The planned route should end at a camp bay.");
            Assert.AreEqual(3, GetAmount(wagonB, ResourceType.ScrapMetal));

            TravellingCaravan restoredC = entityManager.GetComponentData<TravellingCaravan>(wagonC);
            Assert.AreEqual(TravellingCaravanPhase.Abandoned, restoredC.phase);
            Assert.AreEqual(0f, math.distance(new float3(20f, 0f, 30f), entityManager.GetComponentData<LocalTransform>(wagonC).Position), PositionTolerance);
            Assert.IsTrue(entityManager.GetBuffer<CaravanCrewSlot>(wagonC)[0].isDead);
        }

        [Test]
        public void SaveThenSameFrameLoadSync_LeavesLiveWagonsAlone()
        {
            EntityManager entityManager = testWorld.EntityManager;

            RunSaveSync();
            RunLoadSync();

            Assert.AreEqual(TravellingCaravanPhase.Travelling, entityManager.GetComponentData<TravellingCaravan>(wagonB).phase);
            Assert.IsTrue(entityManager.Exists(crewDummyB));
            Assert.AreEqual(0, entityManager.GetComponentData<TravellingCaravanSnapshot>(playerEntity).hasData);
        }

        // A load replaces every body: the parked wagon's own crew is gone and a copy that knows no wagon stands beside it.
        [TestCase(false)]
        [TestCase(true)]
        public void LoadingWhileAWagonStandsWhereItWasSaved_BringsItsCrewBackWithTheirNames(bool crewWereMarkedDeadAlready)
        {
            EntityManager entityManager = testWorld.EntityManager;
            SetNameSeed(wagonA, 77u);
            RunSaveSync();

            SetNameSeed(wagonA, 5u);
            entityManager.DestroyEntity(entityManager.GetBuffer<CaravanCrewSlot>(wagonA)[0].unit);
            if (crewWereMarkedDeadAlready)
            {
                DynamicBuffer<CaravanCrewSlot> crewSlots = entityManager.GetBuffer<CaravanCrewSlot>(wagonA);
                crewSlots[0] = new CaravanCrewSlot { isDead = true };
            }
            Entity strandedCopy = entityManager.CreateEntity(typeof(CaravanCrewMember), typeof(Dead));
            entityManager.SetComponentEnabled<Dead>(strandedCopy, false);
            entityManager.SetComponentEnabled<CaravanCrewMember>(strandedCopy, false);
            RunLoadSync();

            CaravanCrewSlot restoredSlot = entityManager.GetBuffer<CaravanCrewSlot>(wagonA)[0];
            Assert.IsFalse(restoredSlot.isDead);
            Assert.AreEqual(Entity.Null, restoredSlot.unit, "an empty living seat is what makes CaravanCrewSystem spawn them again");
            Assert.IsFalse(entityManager.Exists(strandedCopy));
            Assert.AreEqual(77u, entityManager.GetComponentData<TravellingCaravan>(wagonA).nameSeed);
        }

        private void SetNameSeed(Entity wagonEntity, uint nameSeed)
        {
            TravellingCaravan wagon = testWorld.EntityManager.GetComponentData<TravellingCaravan>(wagonEntity);
            wagon.nameSeed = nameSeed;
            testWorld.EntityManager.SetComponentData(wagonEntity, wagon);
        }

        [Test]
        public void MissingWagons_AreSpawnedFromTheirTemplate()
        {
            EntityManager entityManager = testWorld.EntityManager;

            Entity pristine = CreateWagon(CaravanCrewKind.Traveller, TravellingCaravanPhase.Parked, new float3(500f, 0f, 500f), out Entity pristineCrew);
            Assert.AreNotEqual(Entity.Null, pristineCrew);
            Entity wagonPrefab = entityManager.Instantiate(pristine);
            entityManager.AddComponent<Prefab>(wagonPrefab);
            entityManager.DestroyEntity(pristine);

            Entity populationEntity = entityManager.CreateEntity(typeof(CaravanPopulationState));
            entityManager.SetComponentData(populationEntity, new CaravanPopulationState { templatesTaken = 1 });
            DynamicBuffer<CaravanWagonTemplate> templates = entityManager.AddBuffer<CaravanWagonTemplate>(populationEntity);
            templates.Add(new CaravanWagonTemplate { wagonPrefab = wagonPrefab, crewKind = CaravanCrewKind.Traveller, startingCount = 1 });

            RunSaveSync();
            entityManager.DestroyEntity(wagonB);
            Assert.AreEqual(2, CountWagons());

            RunLoadSync();

            Assert.AreEqual(3, CountWagons());
            bool foundRestoredTraveller = false;
            EntityQuery wagonQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TravellingCaravan>());
            NativeArray<Entity> wagons = wagonQuery.ToEntityArray(Allocator.Temp);
            for (int wagonIndex = 0; wagonIndex < wagons.Length; wagonIndex++)
            {
                Entity wagon = wagons[wagonIndex];
                float3 position = entityManager.GetComponentData<LocalTransform>(wagon).Position;
                if (math.distance(position, new float3(50f, 0f, 0f)) <= PositionTolerance
                    && GetAmount(wagon, ResourceType.ScrapMetal) == 3
                    && entityManager.GetComponentData<TravellingCaravan>(wagon).phase == TravellingCaravanPhase.Boarding)
                {
                    foundRestoredTraveller = true;
                }
            }
            wagons.Dispose();
            wagonQuery.Dispose();
            Assert.IsTrue(foundRestoredTraveller, "A wagon at (50,0,0) carrying ScrapMetal 3 in phase Boarding should exist after the load.");
        }

        private Entity CreateZone(CaravanStopZoneKind kind, float3 zonePosition, params float3[] bayPositions)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity zone = entityManager.CreateEntity(typeof(CaravanStopZone), typeof(LocalTransform), typeof(CaravanStopBay));
            entityManager.SetComponentData(zone, new CaravanStopZone { kind = kind, minimumStayHours = 1f, maximumStayHours = 2f });
            entityManager.SetComponentData(zone, LocalTransform.FromPosition(zonePosition));
            DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zone);
            for (int bayIndex = 0; bayIndex < bayPositions.Length; bayIndex++)
            {
                bays.Add(new CaravanStopBay { position = bayPositions[bayIndex], headingDegrees = 0f, occupant = Entity.Null });
            }
            return zone;
        }

        private Entity CreateWagon(CaravanCrewKind crewKind, TravellingCaravanPhase phase, float3 position, out Entity crewDummy)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity wagon = entityManager.CreateEntity(
                typeof(TravellingCaravan), typeof(LocalTransform), typeof(CaravanCrewSlot), typeof(TradeGoods), typeof(Health),
                typeof(CaravanRouteWaypoint), typeof(CaravanRouteProgress), typeof(CaravanAutoSteer), typeof(CaravanDriveState),
                typeof(CaravanParked), typeof(CaravanDriving), typeof(CaravanSlidingUnseen));
            entityManager.SetComponentData(wagon, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(wagon, new TravellingCaravan
            {
                phase = phase,
                crewKind = crewKind,
                random = Random.CreateFromIndex(1u)
            });
            entityManager.SetComponentData(wagon, new Health { healthAmount = 100, healthAmountMax = 100 });

            crewDummy = entityManager.CreateEntity(typeof(LocalTransform), typeof(LeftBehindAfterDestroy));
            DynamicBuffer<CaravanCrewSlot> slots = entityManager.GetBuffer<CaravanCrewSlot>(wagon);
            slots.Add(new CaravanCrewSlot { unit = crewDummy, isDriver = true, isDead = false, isAboard = false, isWalkingToBoard = false });
            return wagon;
        }

        private void SetCargo(Entity wagon, params TradeGoods[] rows)
        {
            DynamicBuffer<TradeGoods> cargoRows = testWorld.EntityManager.GetBuffer<TradeGoods>(wagon);
            cargoRows.Clear();
            for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
            {
                cargoRows.Add(rows[rowIndex]);
            }
        }

        private void SetBayOccupant(Entity zone, int bayIndex, Entity occupant)
        {
            DynamicBuffer<CaravanStopBay> bays = testWorld.EntityManager.GetBuffer<CaravanStopBay>(zone);
            CaravanStopBay bay = bays[bayIndex];
            bay.occupant = occupant;
            bays[bayIndex] = bay;
        }

        private void ScrambleLiveState()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity[] wagons = { wagonA, wagonB, wagonC };
            for (int wagonIndex = 0; wagonIndex < wagons.Length; wagonIndex++)
            {
                Entity wagon = wagons[wagonIndex];
                entityManager.SetComponentData(wagon, LocalTransform.FromPosition(new float3(999f, 0f, 999f)));
                entityManager.GetBuffer<TradeGoods>(wagon).Clear();
                entityManager.SetComponentData(wagon, new Health { healthAmount = 10, healthAmountMax = 200 });

                TravellingCaravan caravan = entityManager.GetComponentData<TravellingCaravan>(wagon);
                caravan.phase = TravellingCaravanPhase.Parked;
                caravan.occupiedZone = Entity.Null;
                caravan.destinationZone = Entity.Null;
                entityManager.SetComponentData(wagon, caravan);
            }

            Entity[] zones = { townZone, campZone };
            for (int zoneIndex = 0; zoneIndex < zones.Length; zoneIndex++)
            {
                DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zones[zoneIndex]);
                for (int bayIndex = 0; bayIndex < bays.Length; bayIndex++)
                {
                    CaravanStopBay bay = bays[bayIndex];
                    bay.occupant = Entity.Null;
                    bays[bayIndex] = bay;
                }
            }
        }

        private int CountWagons()
        {
            EntityQuery wagonQuery = testWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<TravellingCaravan>());
            int count = wagonQuery.CalculateEntityCount();
            wagonQuery.Dispose();
            return count;
        }

        private int GetAmount(Entity wagon, ResourceType resourceType)
        {
            DynamicBuffer<TradeGoods> cargoRows = testWorld.EntityManager.GetBuffer<TradeGoods>(wagon);
            for (int cargoIndex = 0; cargoIndex < cargoRows.Length; cargoIndex++)
            {
                if (cargoRows[cargoIndex].resourceType == resourceType)
                {
                    return cargoRows[cargoIndex].amount;
                }
            }
            return -1;
        }

        private void RunSaveSync()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<TravellingCaravanSaveSyncSystem>();
            systemHandle.Update(testWorld.Unmanaged);
        }

        private void RunLoadSync()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<TravellingCaravanLoadSyncSystem>();
            systemHandle.Update(testWorld.Unmanaged);
        }
    }
}
