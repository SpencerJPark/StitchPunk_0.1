using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class PlayerDeathSystemTests
    {
        private const int MaxHealth = 6;

        private World testWorld;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PlayerDeathSystemTests");
            elapsedSeconds = 10.0;
            // The system queues the death sound through this ECB singleton.
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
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

        private void RunDeathSystem(float deltaTime)
        {
            elapsedSeconds += deltaTime;
            testWorld.SetTime(new TimeData(elapsedSeconds, deltaTime));
            SystemHandle handle = testWorld.GetOrCreateSystem<PlayerDeathSystem>();
            handle.Update(testWorld.Unmanaged);
        }

        private Entity CreateGameOverSingleton()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity gameOver = entityManager.CreateEntity(typeof(CampLoopGameOver));
            entityManager.SetComponentEnabled<CampLoopGameOver>(gameOver, false);
            return gameOver;
        }

        private Entity CreatePlayer(int healthAmount)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = entityManager.CreateEntity(
                typeof(Player), typeof(LocalTransform), typeof(Health), typeof(Dead),
                typeof(PlayerDeath), typeof(WorkstationMounted), typeof(MovePlayerInput));
            entityManager.SetComponentData(player, new Health { healthAmount = healthAmount, healthAmountMax = MaxHealth });
            entityManager.SetComponentEnabled<Dead>(player, healthAmount <= 0);
            entityManager.SetComponentEnabled<PlayerDeath>(player, false);
            entityManager.SetComponentEnabled<WorkstationMounted>(player, true);
            entityManager.SetComponentEnabled<MovePlayerInput>(player, true);
            return player;
        }

        [Test]
        public void ZeroHealth_BeginsDeath_ClearsDeadAndSwitchesOffControl()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity gameOver = CreateGameOverSingleton();
            Entity player = CreatePlayer(0);

            RunDeathSystem(0.1f);

            Assert.IsTrue(entityManager.IsComponentEnabled<PlayerDeath>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<Dead>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<MovePlayerInput>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<WorkstationMounted>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<CampLoopGameOver>(gameOver));
        }

        [Test]
        public void DeathTimerElapsed_RaisesGameOverWithPlayerDied()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity gameOver = CreateGameOverSingleton();
            CreatePlayer(0);

            RunDeathSystem(0.1f);
            RunDeathSystem(1.0f);
            Assert.IsFalse(entityManager.IsComponentEnabled<CampLoopGameOver>(gameOver));

            RunDeathSystem(1.0f);
            Assert.IsTrue(entityManager.IsComponentEnabled<CampLoopGameOver>(gameOver));
            Assert.AreEqual(GameOverReason.PlayerDied, entityManager.GetComponentData<CampLoopGameOver>(gameOver).reason);
        }

        [Test]
        public void AuthoredDeathDelay_IsUsedInsteadOfFallback()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity gameOver = CreateGameOverSingleton();
            Entity player = CreatePlayer(0);
            entityManager.AddComponentData(player, new PlayerCombatSettings { deathToGameOverSeconds = 4f });

            RunDeathSystem(0.1f);
            RunDeathSystem(1.0f);
            RunDeathSystem(1.0f);
            Assert.IsFalse(entityManager.IsComponentEnabled<CampLoopGameOver>(gameOver));

            RunDeathSystem(1.0f);
            RunDeathSystem(1.0f);
            Assert.IsTrue(entityManager.IsComponentEnabled<CampLoopGameOver>(gameOver));
        }

        [Test]
        public void HealWhileDead_IsPinnedBackToZero()
        {
            EntityManager entityManager = testWorld.EntityManager;
            CreateGameOverSingleton();
            Entity player = CreatePlayer(0);

            RunDeathSystem(0.1f);
            entityManager.SetComponentData(player, new Health { healthAmount = 4, healthAmountMax = MaxHealth });
            RunDeathSystem(0.1f);

            Assert.AreEqual(0, entityManager.GetComponentData<Health>(player).healthAmount);
        }

        [Test]
        public void PositiveHealth_ChangesNothing()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity gameOver = CreateGameOverSingleton();
            Entity player = CreatePlayer(4);

            RunDeathSystem(0.1f);

            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerDeath>(player));
            Assert.IsTrue(entityManager.IsComponentEnabled<MovePlayerInput>(player));
            Assert.IsTrue(entityManager.IsComponentEnabled<WorkstationMounted>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<CampLoopGameOver>(gameOver));
            Assert.AreEqual(4, entityManager.GetComponentData<Health>(player).healthAmount);
        }
    }
}
