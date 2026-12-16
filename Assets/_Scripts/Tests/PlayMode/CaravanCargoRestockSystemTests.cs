using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CaravanCargoRestockSystemTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CaravanCargoRestockSystemTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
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
        public void EmptiedWagonAtTownStop_RefillsToItsStock()
        {
            Entity wagon = CreateWagon(CaravanStopZoneKind.TownParking);

            RunRestockSystem();

            Assert.AreEqual(10, GetAmount(wagon, ResourceType.Wood));
            Assert.AreEqual(40, GetAmount(wagon, ResourceType.Currency));
        }

        [Test]
        public void WagonAtCamp_IsNotRestocked()
        {
            Entity wagon = CreateWagon(CaravanStopZoneKind.Camp);

            RunRestockSystem();

            Assert.AreEqual(0, GetAmount(wagon, ResourceType.Wood));
        }

        [Test]
        public void WagonRobbedAfterRestock_StaysEmptyUntilItsNextStop()
        {
            Entity wagon = CreateWagon(CaravanStopZoneKind.TownParking);
            RunRestockSystem();
            Assert.AreEqual(10, GetAmount(wagon, ResourceType.Wood));

            SetAmount(wagon, ResourceType.Wood, 0);
            RunRestockSystem();
            Assert.AreEqual(0, GetAmount(wagon, ResourceType.Wood));

            TravellingCaravan travellingCaravan = testWorld.EntityManager.GetComponentData<TravellingCaravan>(wagon);
            travellingCaravan.phaseStartedWorldSeconds = 200.0;
            testWorld.EntityManager.SetComponentData(wagon, travellingCaravan);
            RunRestockSystem();
            Assert.AreEqual(10, GetAmount(wagon, ResourceType.Wood));
        }

        private Entity CreateWagon(CaravanStopZoneKind zoneKind)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity zone = entityManager.CreateEntity(typeof(CaravanStopZone));
            entityManager.SetComponentData(zone, new CaravanStopZone { kind = zoneKind });

            Entity wagon = entityManager.CreateEntity(typeof(TravellingCaravan), typeof(TradeGoods), typeof(TradeGoodsStock));
            entityManager.SetComponentData(wagon, new TravellingCaravan
            {
                phase = TravellingCaravanPhase.Parked,
                occupiedZone = zone,
                phaseStartedWorldSeconds = 100.0
            });

            DynamicBuffer<TradeGoods> cargoRows = entityManager.GetBuffer<TradeGoods>(wagon);
            cargoRows.Add(new TradeGoods { resourceType = ResourceType.Wood, amount = 0, priceToBuyOne = 4, pricePaidForOne = 2 });

            DynamicBuffer<TradeGoodsStock> stockRows = entityManager.GetBuffer<TradeGoodsStock>(wagon);
            stockRows.Add(new TradeGoodsStock { resourceType = ResourceType.Wood, amount = 10, priceToBuyOne = 4, pricePaidForOne = 2 });
            stockRows.Add(new TradeGoodsStock { resourceType = ResourceType.Currency, amount = 40 });
            return wagon;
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

        private void SetAmount(Entity wagon, ResourceType resourceType, int amount)
        {
            DynamicBuffer<TradeGoods> cargoRows = testWorld.EntityManager.GetBuffer<TradeGoods>(wagon);
            for (int cargoIndex = 0; cargoIndex < cargoRows.Length; cargoIndex++)
            {
                if (cargoRows[cargoIndex].resourceType == resourceType)
                {
                    TradeGoods cargoRow = cargoRows[cargoIndex];
                    cargoRow.amount = amount;
                    cargoRows[cargoIndex] = cargoRow;
                }
            }
        }

        private void RunRestockSystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<CaravanCargoRestockSystem>();
            systemHandle.Update(testWorld.Unmanaged);
        }
    }
}
