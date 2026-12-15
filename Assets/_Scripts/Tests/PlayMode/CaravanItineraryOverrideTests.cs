using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CaravanItineraryOverrideTests
    {
        private World testWorld;
        private Entity zoneA;
        private Entity zoneB;
        private Entity zoneC;
        private Entity wagon;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CaravanItineraryOverrideTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            EntityManager entityManager = testWorld.EntityManager;

            Entity clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock
            {
                timeOfDay01 = 0.5f,
                secondsPerDay = 1440f,
                weekNumber = 1,
                totalWorldSeconds = 1000.0
            });
            Entity settingsEntity = entityManager.CreateEntity(typeof(TravellingCaravanSettings));
            entityManager.SetComponentData(settingsEntity, new TravellingCaravanSettings { campHourStart01 = 0.79f, campHourEnd01 = 0.25f });

            zoneA = CreateZone(CaravanStopZoneKind.TownParking, new float3(0f, 0f, 0f));
            zoneB = CreateZone(CaravanStopZoneKind.Camp, new float3(100f, 0f, 0f));
            zoneC = CreateZone(CaravanStopZoneKind.TownParking, new float3(-100f, 0f, 0f));
            wagon = CreateWagon();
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
        public void EnabledOverride_SendsTheWagonToItsZone_ThenDisablesItself()
        {
            SetOverride(zoneB, true);

            RunItinerarySystem();

            TravellingCaravan travellingCaravan = testWorld.EntityManager.GetComponentData<TravellingCaravan>(wagon);
            Assert.AreEqual(TravellingCaravanPhase.Boarding, travellingCaravan.phase);
            Assert.AreEqual(zoneB, travellingCaravan.destinationZone);
            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<CaravanItineraryOverride>(wagon));
            Assert.AreEqual(wagon, testWorld.EntityManager.GetBuffer<CaravanStopBay>(zoneB)[travellingCaravan.destinationBayIndex].occupant);
        }

        [Test]
        public void OverrideToFullZone_WaitsWithTheOverrideStillEnabled()
        {
            Entity dummy = testWorld.EntityManager.CreateEntity();
            DynamicBuffer<CaravanStopBay> bays = testWorld.EntityManager.GetBuffer<CaravanStopBay>(zoneB);
            for (int bayIndex = 0; bayIndex < bays.Length; bayIndex++)
            {
                CaravanStopBay bay = bays[bayIndex];
                bay.occupant = dummy;
                bays[bayIndex] = bay;
            }
            SetOverride(zoneB, true);

            RunItinerarySystem();

            TravellingCaravan travellingCaravan = testWorld.EntityManager.GetComponentData<TravellingCaravan>(wagon);
            Assert.AreEqual(TravellingCaravanPhase.Parked, travellingCaravan.phase);
            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<CaravanItineraryOverride>(wagon));
            Assert.Greater(travellingCaravan.stayUntilWorldSeconds, 1000.0);
        }

        [Test]
        public void OverrideToAnEntityThatIsNotAStop_IsDroppedAndTheWagonPicksAsUsual()
        {
            Entity notAStop = testWorld.EntityManager.CreateEntity();
            SetOverride(notAStop, true);

            RunItinerarySystem();

            TravellingCaravan travellingCaravan = testWorld.EntityManager.GetComponentData<TravellingCaravan>(wagon);
            Assert.AreEqual(TravellingCaravanPhase.Boarding, travellingCaravan.phase);
            Assert.AreEqual(zoneC, travellingCaravan.destinationZone);
            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<CaravanItineraryOverride>(wagon));
        }

        private Entity CreateZone(CaravanStopZoneKind zoneKind, float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity zone = entityManager.CreateEntity(typeof(CaravanStopZone), typeof(LocalTransform), typeof(CaravanStopBay));
            entityManager.SetComponentData(zone, new CaravanStopZone { kind = zoneKind, minimumStayHours = 1f, maximumStayHours = 2f });
            entityManager.SetComponentData(zone, LocalTransform.FromPosition(position));
            DynamicBuffer<CaravanStopBay> bays = entityManager.GetBuffer<CaravanStopBay>(zone);
            bays.Add(new CaravanStopBay { position = position + new float3(0f, 0f, 3f) });
            bays.Add(new CaravanStopBay { position = position + new float3(0f, 0f, 9f) });
            return zone;
        }

        private Entity CreateWagon()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity newWagon = entityManager.CreateEntity(typeof(TravellingCaravan), typeof(CaravanRouteProgress),
                typeof(CaravanRouteWaypoint), typeof(CaravanCrewSlot), typeof(LocalTransform), typeof(CaravanDriveState),
                typeof(CaravanItineraryOverride));
            entityManager.SetComponentData(newWagon, new TravellingCaravan
            {
                phase = TravellingCaravanPhase.Parked,
                occupiedZone = zoneA,
                occupiedBayIndex = 0,
                stayUntilWorldSeconds = 0.0,
                random = Random.CreateFromIndex(7)
            });
            DynamicBuffer<CaravanStopBay> zoneABays = entityManager.GetBuffer<CaravanStopBay>(zoneA);
            CaravanStopBay ownBay = zoneABays[0];
            ownBay.occupant = newWagon;
            zoneABays[0] = ownBay;
            entityManager.SetComponentData(newWagon, LocalTransform.FromPosition(ownBay.position));
            entityManager.GetBuffer<CaravanCrewSlot>(newWagon).Add(new CaravanCrewSlot { isDriver = true, isDead = false, isAboard = false });
            entityManager.SetComponentEnabled<CaravanItineraryOverride>(newWagon, false);
            return newWagon;
        }

        private void SetOverride(Entity destinationZone, bool isEnabled)
        {
            testWorld.EntityManager.SetComponentData(wagon, new CaravanItineraryOverride { destinationZone = destinationZone });
            testWorld.EntityManager.SetComponentEnabled<CaravanItineraryOverride>(wagon, isEnabled);
        }

        private void RunItinerarySystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<CaravanItinerarySystem>();
            systemHandle.Update(testWorld.Unmanaged);
        }
    }
}
