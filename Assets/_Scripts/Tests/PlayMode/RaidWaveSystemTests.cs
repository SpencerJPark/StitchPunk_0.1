using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class RaidWaveSystemTests
    {
        private const float TICK_SECONDS = 0.5f;
        private const float SPAWN_DISTANCE = 40f;
        private const float DEFEND_RADIUS = 4f;
        private const float SECONDS_BETWEEN_RAIDS = 30f;

        private World testWorld;
        private Entity station;
        private Entity schedule;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("RaidWaveSystemTests");
            EntityManager entityManager = testWorld.EntityManager;
            elapsedSeconds = 0.0;

            Entity player = entityManager.CreateEntity();

            station = entityManager.CreateEntity(typeof(Workstation), typeof(Health), typeof(LocalTransform));
            entityManager.SetComponentData(station, new Workstation { ownerPlayer = player });
            entityManager.SetComponentData(station, new Health { healthAmount = 200, healthAmountMax = 200 });
            entityManager.SetComponentData(station, LocalTransform.FromPosition(new float3(10f, 0f, 5f)));

            schedule = entityManager.CreateEntity(typeof(RaidSchedule));
            entityManager.SetComponentData(schedule, new RaidSchedule
            {
                raiderUnitType = UnitType.Bandit,
                raidersPerWave = 3,
                secondsBetweenRaids = SECONDS_BETWEEN_RAIDS,
                spawnDistanceMetres = SPAWN_DISTANCE,
                raiderDefendWithinMetres = DEFEND_RADIUS,
                secondsUntilNextRaid = 1f,
            });
            entityManager.AddBuffer<PendingRaiderSpawn>(schedule);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        private void Tick(int tickCount)
        {
            for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
            {
                elapsedSeconds += TICK_SECONDS;
                testWorld.SetTime(new TimeData(elapsedSeconds, TICK_SECONDS));
                testWorld.GetOrCreateSystem<RaidWaveSystem>().Update(testWorld.Unmanaged);
            }
        }

        [Test]
        public void NoRaidersBeforeCountdownEnds()
        {
            EntityManager entityManager = testWorld.EntityManager;

            Tick(1);

            Assert.AreEqual(0, entityManager.GetBuffer<PendingRaiderSpawn>(schedule).Length);
            Assert.AreEqual(0.5f, entityManager.GetComponentData<RaidSchedule>(schedule).secondsUntilNextRaid, 0.01f);
        }

        [Test]
        public void RaidsGrowUpToALimit()
        {
            Assert.AreEqual(4, RaidWaveSystem.RaidersInWave(4, 0));
            Assert.AreEqual(5, RaidWaveSystem.RaidersInWave(4, ConstGameData.World.RAIDS_PER_EXTRA_RAIDER));
            Assert.AreEqual(ConstGameData.World.MOST_RAIDERS_PER_WAVE, RaidWaveSystem.RaidersInWave(4, 1000));
            Assert.AreEqual(20, RaidWaveSystem.RaidersInWave(20, 1000), "A scene that starts above the limit keeps its own size");
        }

        [Test]
        public void RaidsEndOnceTheRivalStationFalls()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity rivalStation = entityManager.CreateEntity(typeof(RivalWorkstation), typeof(Health));
            Tick(4);
            Assert.AreEqual(0, entityManager.GetBuffer<PendingRaiderSpawn>(schedule).Length);

            entityManager.SetComponentData(rivalStation, new Health { healthAmount = 10, healthAmountMax = 200 });
            Tick(2);
            Assert.AreEqual(3, entityManager.GetBuffer<PendingRaiderSpawn>(schedule).Length, "A standing rival keeps the raids coming");
        }

        [Test]
        public void CountdownEndQueuesWaveAtStation()
        {
            EntityManager entityManager = testWorld.EntityManager;

            Tick(2);

            DynamicBuffer<PendingRaiderSpawn> pendingRaiders = entityManager.GetBuffer<PendingRaiderSpawn>(schedule);
            Assert.AreEqual(3, pendingRaiders.Length);
            for (int raiderIndex = 0; raiderIndex < pendingRaiders.Length; raiderIndex++)
            {
                PendingRaiderSpawn raider = pendingRaiders[raiderIndex];
                Assert.AreEqual(station, raider.targetWorkstation);
                Assert.AreEqual(UnitType.Bandit, raider.unitType);
                Assert.AreEqual(DEFEND_RADIUS, raider.defendWithinMetres);
                float2 offsetFromStation = new float2(raider.position.x - 10f, raider.position.z - 5f);
                Assert.AreEqual(SPAWN_DISTANCE, math.length(offsetFromStation), 0.01f);
            }
            RaidSchedule updatedSchedule = entityManager.GetComponentData<RaidSchedule>(schedule);
            Assert.AreEqual(1, updatedSchedule.wavesLaunched);
            Assert.AreEqual(SECONDS_BETWEEN_RAIDS, updatedSchedule.secondsUntilNextRaid, 0.01f);
        }

        [Test]
        public void CountdownHoldsWithoutStandingStation()
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.SetComponentData(station, new Health { healthAmount = 0, healthAmountMax = 200 });

            Tick(4);

            Assert.AreEqual(0, entityManager.GetBuffer<PendingRaiderSpawn>(schedule).Length);
            Assert.AreEqual(1f, entityManager.GetComponentData<RaidSchedule>(schedule).secondsUntilNextRaid, 0.01f);
        }

        [Test]
        public void CountdownHoldsWithNoOwnedStation()
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.SetComponentData(station, new Workstation { ownerPlayer = Entity.Null });

            Tick(4);

            Assert.AreEqual(0, entityManager.GetBuffer<PendingRaiderSpawn>(schedule).Length);
        }
    }
}
