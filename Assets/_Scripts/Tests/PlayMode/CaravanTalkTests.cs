using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CaravanTalkTests
    {
        private World testWorld;
        private EntityManager entityManager;
        private Entity player;
        private Entity trader;
        private Entity wagon;

        // The trader has wandered well away from the wagon, as crew do while it is parked.
        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CaravanTalkTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            entityManager = testWorld.EntityManager;
            entityManager.CreateEntity(typeof(WorldClock));

            player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform), typeof(Target), typeof(PlayerTalkTarget),
                typeof(OnInteractPlayerInput), typeof(DrivingCaravan), typeof(WorkstationMounted));
            entityManager.SetComponentData(player, LocalTransform.Identity);
            entityManager.SetComponentEnabled<Target>(player, false);
            entityManager.SetComponentEnabled<DrivingCaravan>(player, false);
            entityManager.SetComponentEnabled<WorkstationMounted>(player, false);

            trader = CreateAt(new float3(1.5f, 0f, 0f));
            wagon = CreateAt(new float3(20f, 0f, 0f));
            entityManager.AddComponentData(wagon, new TravellingCaravan
            {
                phase = TravellingCaravanPhase.Parked, crewKind = CaravanCrewKind.Trader,
            });
            entityManager.AddComponent<CaravanShopOpen>(wagon);
            entityManager.SetComponentEnabled<CaravanShopOpen>(wagon, false);
            entityManager.AddBuffer<CaravanShopRequest>(wagon);
            entityManager.AddBuffer<CaravanCargo>(wagon);
            entityManager.AddBuffer<CaravanCrewSlot>(wagon).Add(new CaravanCrewSlot { unit = trader });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void PressingInteractBesideATrader_StartsAConversationWithThem()
        {
            UpdateTalkSystem();

            Assert.IsTrue(entityManager.IsComponentEnabled<CaravanShopOpen>(wagon));
            Assert.AreEqual(trader, entityManager.GetComponentData<CaravanShopOpen>(wagon).speaker);
            Assert.IsFalse(entityManager.IsComponentEnabled<OnInteractPlayerInput>(player), "the press must not also open the wagon");
        }

        [Test]
        public void SomethingToWorkNearerThanTheTrader_KeepsThePress()
        {
            Entity oreNode = CreateAt(new float3(-1f, 0f, 0f));
            entityManager.SetComponentData(player, new Target { entity = oreNode });
            entityManager.SetComponentEnabled<Target>(player, true);

            UpdateTalkSystem();

            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<PlayerTalkTarget>(player).person);
            Assert.IsTrue(entityManager.IsComponentEnabled<OnInteractPlayerInput>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<CaravanShopOpen>(wagon));
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void SomeoneNearerThanTheTrader_KeepsThePressOnlyWhenDead(bool isDead, bool talks)
        {
            Entity bystander = CreateAt(new float3(-1f, 0f, 0f));
            entityManager.AddComponent<Dead>(bystander);
            entityManager.SetComponentEnabled<Dead>(bystander, isDead);
            entityManager.SetComponentData(player, new Target { entity = bystander });
            entityManager.SetComponentEnabled<Target>(player, true);

            UpdateTalkSystem();

            Assert.AreEqual(talks, entityManager.IsComponentEnabled<CaravanShopOpen>(wagon));
        }

        [Test]
        public void TraderThePlayerHasRobbed_DoesNotTalk()
        {
            entityManager.AddBuffer<ThreatEntry>(trader).Add(new ThreatEntry { attackerEntity = player });

            UpdateTalkSystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<CaravanShopOpen>(wagon));
        }

        [Test]
        public void Conversation_LastsWhileThePersonIsNear_AndForgetsThemWhenItEnds()
        {
            UpdateTalkSystem();
            UpdateShopSystem();
            Assert.IsTrue(entityManager.IsComponentEnabled<CaravanShopOpen>(wagon), "the far-off wagon must not end it");

            entityManager.SetComponentData(player, LocalTransform.FromPosition(-10f, 0f, 0f));
            UpdateShopSystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<CaravanShopOpen>(wagon));
            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<CaravanShopOpen>(wagon).speaker);
        }

        private Entity CreateAt(float3 position)
        {
            Entity entity = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(entity, LocalTransform.FromPosition(position));
            return entity;
        }

        private void UpdateTalkSystem()
        {
            testWorld.GetOrCreateSystem<CaravanTalkSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private void UpdateShopSystem()
        {
            testWorld.GetOrCreateSystem<CaravanShopSystem>().Update(testWorld.Unmanaged);
        }
    }
}
