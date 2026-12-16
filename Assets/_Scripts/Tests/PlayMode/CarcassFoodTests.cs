using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CarcassFoodTests
    {
        private const float SECONDS_PER_UPDATE = 0.5f;

        private World testWorld;
        private EntityManager entityManager;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CarcassFoodTests");
            entityManager = testWorld.EntityManager;
            testWorld.SetTime(new TimeData(10.0, SECONDS_PER_UPDATE));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void OnlyTheDeadAnimalBecomesFood()
        {
            Entity deadDeer = CreateAnimal(AnimalKind.Deer, true);
            Entity livingDeer = CreateAnimal(AnimalKind.Deer, false);

            testWorld.GetOrCreateSystem<CarcassFoodSystem>().Update(testWorld.Unmanaged);

            ResourceNode carcassNode = entityManager.GetComponentData<ResourceNode>(deadDeer);
            Assert.AreEqual(ResourceType.Food, carcassNode.resourceType);
            Assert.AreEqual(ConstGameData.Wildlife.TraitsOf(AnimalKind.Deer).foodAmount, carcassNode.remaining);
            Assert.IsTrue(entityManager.HasComponent<PlayerInteractable>(deadDeer));
            Assert.IsFalse(entityManager.HasComponent<ResourceNode>(livingDeer));
            Assert.IsFalse(entityManager.HasComponent<PlayerInteractable>(livingDeer));
        }

        [TestCase(1, 2, 2, ResourceType.Food)]      // half a heart gone: a whole bandage would be wasted
        [TestCase(2, 2, 2, ResourceType.Bandage)]
        [TestCase(1, 2, 0, ResourceType.Bandage)]
        [TestCase(4, 0, 2, ResourceType.Food)]
        [TestCase(4, 0, 0, ResourceType.None)]
        public void HealingUsesWhatIsWastedLeast(int missingHalfHearts, int bandageCount, int foodCount, ResourceType expected)
        {
            Assert.AreEqual(expected, HealingSupplyRules.ChooseFor(missingHalfHearts, bandageCount, foodCount, 2));
        }

        [Test]
        public void HoldingTheHealButton_EatsOneFoodForHalfAHeart()
        {
            Entity player = CreateHurtPlayerWithFood();

            for (int updateIndex = 0; updateIndex < 4; updateIndex++)
                testWorld.GetOrCreateSystem<PlayerBandageSystem>().Update(testWorld.Unmanaged);

            DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(player);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.Food, requests[0].resourceType);
            Assert.AreEqual(-1, requests[0].value);
            Assert.IsTrue(entityManager.IsComponentEnabled<HealRequest>(player));
            Assert.AreEqual(ConstGameData.Player.FOOD_HEALS_HALF_HEARTS, entityManager.GetComponentData<HealRequest>(player).healAmount);
        }

        private Entity CreateAnimal(AnimalKind kind, bool isDead)
        {
            Entity animal = entityManager.CreateEntity(typeof(Animal), typeof(Dead), typeof(LocalTransform));
            entityManager.SetComponentData(animal, new Animal { kind = kind });
            entityManager.SetComponentEnabled<Dead>(animal, isDead);
            return animal;
        }

        private Entity CreateHurtPlayerWithFood()
        {
            Entity player = entityManager.CreateEntity(
                typeof(Player), typeof(PlayerCombatSettings), typeof(PlayerBandageChannel), typeof(BandageHeldPlayerInput), typeof(Health),
                typeof(HealRequest), typeof(Movement), typeof(ResourceShortfall), typeof(ResourceStack), typeof(ResourceChangeRequest));
            ComponentType[] switchedOff =
            {
                typeof(PlayerRoll), typeof(PlayerDeath), typeof(HurtInvulnerable), typeof(PlayerMeleeArcSwing), typeof(PlayerLunge),
            };
            foreach (ComponentType componentType in switchedOff)
            {
                entityManager.AddComponent(player, componentType);
                entityManager.SetComponentEnabled(player, componentType, false);
            }
            entityManager.SetComponentEnabled<PlayerBandageChannel>(player, false);
            entityManager.SetComponentEnabled<HealRequest>(player, false);
            entityManager.SetComponentEnabled<ResourceShortfall>(player, false);
            entityManager.SetComponentData(player, new PlayerCombatSettings { halfHeartsPerHeal = 2, bandageChannelSeconds = 1f });
            entityManager.SetComponentData(player, new Health { healthAmount = 3, healthAmountMax = 6 });
            entityManager.SetComponentData(player, new Movement { moveSpeed = 5f });
            DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(player);
            stack.Add(new ResourceStack { resourceType = ResourceType.Bandage, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.Food, amount = 3 });
            return player;
        }
    }
}
