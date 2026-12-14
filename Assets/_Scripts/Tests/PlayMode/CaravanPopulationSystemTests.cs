using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CaravanPopulationSystemTests
    {
        private const int BayCount = 14;

        private World testWorld;
        private Entity zone;
        private int nextBayIndex;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CaravanPopulationSystemTests");
            // The delta time is above the system's 2 s check throttle, so every update runs a full check.
            testWorld.SetTime(new TimeData(10.0, 5f));
            nextBayIndex = 0;

            EntityManager entityManager = testWorld.EntityManager;
            Entity settingsEntity = entityManager.CreateEntity(typeof(TravellingCaravanSettings));
            entityManager.SetComponentData(settingsEntity, new TravellingCaravanSettings { minimumWagonCount = 5, maximumWagonCount = 10 });

            Entity clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { secondsPerDay = 1440f, totalWorldSeconds = 1000.0, weekNumber = 1 });

            zone = entityManager.CreateEntity(typeof(CaravanStopZone), typeof(LocalTransform), typeof(CaravanStopBay));
            entityManager.SetComponentData(zone, new CaravanStopZone { kind = CaravanStopZoneKind.TownParking });
            entityManager.SetComponentData(zone, LocalTransform.FromPosition(new float3(200f, 0f, 0f)));
            DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zone);
            for (int bayIndex = 0; bayIndex < BayCount; bayIndex++)
            {
                bays.Add(new CaravanStopBay
                {
                    position = new float3(200f + bayIndex * 10f, 0f, 0f),
                    headingDegrees = 90f,
                    occupant = Entity.Null
                });
            }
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
        public void DestroyedWagons_AreReplacedUpToTheMinimum()
        {
            Entity[] wagons = new Entity[5];
            wagons[0] = CreateWagon(CaravanCrewKind.Trader);
            wagons[1] = CreateWagon(CaravanCrewKind.Trader);
            wagons[2] = CreateWagon(CaravanCrewKind.Trader);
            wagons[3] = CreateWagon(CaravanCrewKind.Traveller);
            wagons[4] = CreateWagon(CaravanCrewKind.Traveller);
            RunPopulation();

            EntityManager entityManager = testWorld.EntityManager;
            entityManager.DestroyEntity(wagons[0]);
            entityManager.DestroyEntity(wagons[1]);
            entityManager.DestroyEntity(wagons[3]);
            Assert.AreEqual(2, CountLiving(null), "Precondition: three of the five wagons are gone.");

            RunPopulation();

            Assert.AreEqual(5, CountLiving(null), "The population should be refilled to the minimum.");
            Assert.AreEqual(3, CountLiving(CaravanCrewKind.Trader), "The kind mix should be refilled to the starting traders.");
            Assert.AreEqual(2, CountLiving(CaravanCrewKind.Traveller), "The kind mix should be refilled to the starting travellers.");

            DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zone);
            for (int bayIndex = 0; bayIndex < bays.Length; bayIndex++)
            {
                Entity occupant = bays[bayIndex].occupant;
                Assert.IsTrue(occupant == Entity.Null || entityManager.Exists(occupant),
                    "Bay " + bayIndex + " still points at a destroyed wagon.");
            }
        }

        [Test]
        public void TooManyWagons_AreRetiredDownToTheMaximum()
        {
            for (int wagonIndex = 0; wagonIndex < 12; wagonIndex++)
            {
                CreateWagon(CaravanCrewKind.Traveller);
            }

            RunPopulation();
            RunPopulation();
            RunPopulation();

            Assert.AreEqual(10, CountLiving(null), "Surplus wagons should be retired, one per check, down to the maximum and no further.");
        }

        [Test]
        public void TemplatesAreNotCountedAsWagons()
        {
            for (int wagonIndex = 0; wagonIndex < 5; wagonIndex++)
            {
                CreateWagon(CaravanCrewKind.Traveller);
            }

            RunPopulation();

            Assert.AreEqual(5, CountLiving(null), "The template copies must not count as wagons, so nothing is spawned or retired.");
        }

        private Entity CreateWagon(CaravanCrewKind crewKind)
        {
            EntityManager entityManager = testWorld.EntityManager;
            int bayIndex = nextBayIndex;
            nextBayIndex++;

            DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zone);
            float3 bayPosition = bays[bayIndex].position;

            Entity wagon = entityManager.CreateEntity(typeof(TravellingCaravan), typeof(LocalTransform), typeof(CaravanDriveState),
                typeof(CaravanCrewSlot), typeof(CaravanCargo));
            entityManager.SetComponentData(wagon, new TravellingCaravan
            {
                phase = TravellingCaravanPhase.Parked,
                crewKind = crewKind,
                occupiedZone = zone,
                occupiedBayIndex = bayIndex
            });
            entityManager.SetComponentData(wagon, LocalTransform.FromPosition(bayPosition));
            entityManager.GetBuffer<CaravanCrewSlot>(wagon).Add(new CaravanCrewSlot { isDriver = true });

            bays = entityManager.GetBuffer<CaravanStopBay>(zone);
            CaravanStopBay bay = bays[bayIndex];
            bay.occupant = wagon;
            bays[bayIndex] = bay;
            return wagon;
        }

        // Prefab entities are excluded by the query's default options. A null kind counts every kind.
        private int CountLiving(CaravanCrewKind? crewKind)
        {
            EntityQuery query = testWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<TravellingCaravan>());
            NativeArray<TravellingCaravan> caravans = query.ToComponentDataArray<TravellingCaravan>(Allocator.Temp);
            query.Dispose();

            int livingCount = 0;
            for (int caravanIndex = 0; caravanIndex < caravans.Length; caravanIndex++)
            {
                if (caravans[caravanIndex].phase == TravellingCaravanPhase.Abandoned)
                {
                    continue;
                }
                if (crewKind.HasValue && caravans[caravanIndex].crewKind != crewKind.Value)
                {
                    continue;
                }
                livingCount++;
            }
            caravans.Dispose();
            return livingCount;
        }

        private void RunPopulation()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<CaravanPopulationSystem>();
            systemHandle.Update(testWorld.Unmanaged);
        }
    }
}
