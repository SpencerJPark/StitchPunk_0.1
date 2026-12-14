using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class RivalSummonSystemTests
    {
        private const float TICK_SECONDS = 0.5f;
        private const float TOLERANCE = 0.001f;
        private const float SECONDS_BETWEEN_WAVES = 30f;
        private const float DEFEND_RADIUS = 4f;

        private World testWorld;
        private Entity playerStation;
        private Entity rivalStation;
        private double elapsedSeconds;
        private float3 rivalPosition;
        private quaternion rivalRotation;
        private float3 summonOffset;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("RivalSummonSystemTests");
            EntityManager entityManager = testWorld.EntityManager;
            elapsedSeconds = 0.0;
            rivalPosition = new float3(-30f, 0f, 0f);
            rivalRotation = quaternion.RotateY(math.PI * 0.5f);
            summonOffset = new float3(0f, 0f, 2f);

            Entity player = entityManager.CreateEntity();

            playerStation = entityManager.CreateEntity(typeof(Workstation), typeof(Health), typeof(LocalTransform));
            entityManager.SetComponentData(playerStation, new Workstation { ownerPlayer = player });
            entityManager.SetComponentData(playerStation, new Health { healthAmount = 200, healthAmountMax = 200 });
            entityManager.SetComponentData(playerStation, LocalTransform.FromPosition(new float3(10f, 0f, 5f)));

            rivalStation = entityManager.CreateEntity(typeof(RivalWorkstation), typeof(Health), typeof(LocalTransform));
            entityManager.SetComponentData(rivalStation, new Health { healthAmount = 300, healthAmountMax = 300 });
            entityManager.SetComponentData(rivalStation, LocalTransform.FromPositionRotation(rivalPosition, rivalRotation));
            entityManager.AddBuffer<PendingRaiderSpawn>(rivalStation);
            SetRival(0f, 0f, 12f, 1f);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        private void SetRival(float budget, float budgetPerSecond, float budgetCap, float secondsUntilNextWave)
        {
            testWorld.EntityManager.SetComponentData(rivalStation, new RivalWorkstation
            {
                zombieUnitType = UnitType.MaleRotter,
                zombiesPerWave = 3,
                zombieCost = 1,
                budget = budget,
                budgetPerSecond = budgetPerSecond,
                budgetCap = budgetCap,
                secondsBetweenWaves = SECONDS_BETWEEN_WAVES,
                secondsUntilNextWave = secondsUntilNextWave,
                summonSpawnLocalOffset = summonOffset,
                zombieDefendWithinMetres = DEFEND_RADIUS,
            });
        }

        private void Tick(int tickCount)
        {
            for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
            {
                elapsedSeconds += TICK_SECONDS;
                testWorld.SetTime(new TimeData(elapsedSeconds, TICK_SECONDS));
                testWorld.GetOrCreateSystem<RivalSummonSystem>().Update(testWorld.Unmanaged);
            }
        }

        private RivalWorkstation GetRival()
        {
            return testWorld.EntityManager.GetComponentData<RivalWorkstation>(rivalStation);
        }

        private DynamicBuffer<PendingRaiderSpawn> GetPending()
        {
            return testWorld.EntityManager.GetBuffer<PendingRaiderSpawn>(rivalStation);
        }

        [Test]
        public void BudgetRefillsToCap_AndCountdownHolds_WithoutPlayerStation()
        {
            testWorld.EntityManager.SetComponentData(playerStation, new Workstation { ownerPlayer = Entity.Null });
            SetRival(0f, 1f, 2f, 1f);

            Tick(6);

            RivalWorkstation rival = GetRival();
            Assert.AreEqual(2f, rival.budget, TOLERANCE);
            Assert.AreEqual(1f, rival.secondsUntilNextWave, TOLERANCE);
            Assert.AreEqual(0, GetPending().Length);
        }

        [Test]
        public void CountdownEnd_QueuesAffordableZombies_AimedAtPlayerStation()
        {
            SetRival(2.5f, 0f, 12f, 0.5f);

            Tick(1);

            DynamicBuffer<PendingRaiderSpawn> pending = GetPending();
            Assert.AreEqual(2, pending.Length);
            for (int zombieIndex = 0; zombieIndex < pending.Length; zombieIndex++)
            {
                PendingRaiderSpawn zombie = pending[zombieIndex];
                float3 expectedPosition = RivalSummonSystem.ZombieSpawnPosition(rivalPosition, rivalRotation, summonOffset, zombieIndex, 2);
                Assert.AreEqual(UnitType.MaleRotter, zombie.unitType);
                Assert.AreEqual(playerStation, zombie.targetWorkstation);
                Assert.AreEqual(DEFEND_RADIUS, zombie.defendWithinMetres, TOLERANCE);
                Assert.AreEqual(expectedPosition.x, zombie.position.x, TOLERANCE);
                Assert.AreEqual(expectedPosition.y, zombie.position.y, TOLERANCE);
                Assert.AreEqual(expectedPosition.z, zombie.position.z, TOLERANCE);
            }
            Assert.Greater(math.distance(pending[0].position, pending[1].position), TOLERANCE);

            RivalWorkstation rival = GetRival();
            Assert.AreEqual(0.5f, rival.budget, TOLERANCE);
            Assert.AreEqual(SECONDS_BETWEEN_WAVES, rival.secondsUntilNextWave, TOLERANCE);
            Assert.AreEqual(1, rival.wavesLaunched);
        }

        [Test]
        public void FullBudget_QueuesWholeWave()
        {
            SetRival(10f, 0f, 12f, 0.5f);

            Tick(1);

            Assert.AreEqual(3, GetPending().Length);
            Assert.AreEqual(7f, GetRival().budget, TOLERANCE);
        }

        [Test]
        public void UnaffordableWave_WaitsAtZero_ThenGoesWhenAffordable()
        {
            SetRival(0f, 1f, 12f, 0.5f);

            Tick(1);

            Assert.AreEqual(0, GetPending().Length);
            Assert.AreEqual(0f, GetRival().secondsUntilNextWave, TOLERANCE);
            Assert.AreEqual(0.5f, GetRival().budget, TOLERANCE);

            Tick(1);

            Assert.AreEqual(1, GetPending().Length);
            Assert.AreEqual(0f, GetRival().budget, TOLERANCE);
        }

        [Test]
        public void FallenRival_QueuesNothing_AndDoesNotRefill()
        {
            testWorld.EntityManager.SetComponentData(rivalStation, new Health { healthAmount = 0, healthAmountMax = 300 });
            SetRival(5f, 1f, 12f, 0.5f);

            Tick(2);

            Assert.AreEqual(0, GetPending().Length);
            Assert.AreEqual(5f, GetRival().budget, TOLERANCE);
        }

        [Test]
        public void AffordableZombieCount_CapsAtWaveSizeAndBudget()
        {
            Assert.AreEqual(2, RivalSummonSystem.AffordableZombieCount(2.5f, 1, 3));
            Assert.AreEqual(3, RivalSummonSystem.AffordableZombieCount(10f, 1, 3));
            Assert.AreEqual(0, RivalSummonSystem.AffordableZombieCount(0.5f, 1, 3));
            Assert.AreEqual(3, RivalSummonSystem.AffordableZombieCount(5f, 0, 3));
            Assert.AreEqual(2, RivalSummonSystem.AffordableZombieCount(5f, 2, 3));
        }
    }
}
