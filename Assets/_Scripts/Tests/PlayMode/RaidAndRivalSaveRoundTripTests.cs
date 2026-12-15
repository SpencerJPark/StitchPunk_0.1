using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class RaidAndRivalSaveRoundTripTests
    {
        private const float TOLERANCE = 0.001f;

        private World testWorld;
        private Entity gameData;
        private Entity player;
        private Entity ruinPrefab;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("RaidAndRivalSaveRoundTripTests");
            EntityManager entityManager = testWorld.EntityManager;

            gameData = entityManager.CreateEntity(typeof(GameDataTag), typeof(SaveRequest));

            player = entityManager.CreateEntity(typeof(Player));
            entityManager.AddBuffer<ResourceChangeRequest>(player);

            ruinPrefab = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(RivalRuinTestMarker));
            entityManager.SetComponentData(ruinPrefab, new LocalTransform { Position = float3.zero, Rotation = quaternion.identity, Scale = 2f });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        private void Save()
        {
            testWorld.EntityManager.SetComponentEnabled<SaveRequest>(gameData, true);
            testWorld.GetOrCreateSystem<RaidAndRivalSaveSyncSystem>().Update(testWorld.Unmanaged);
            // PersistentSaveSystem would consume the request in the real game.
            testWorld.EntityManager.SetComponentEnabled<SaveRequest>(gameData, false);
        }

        private void Load()
        {
            testWorld.GetOrCreateSystem<RaidAndRivalLoadSyncSystem>().Update(testWorld.Unmanaged);
        }

        private void RunPayoff(int tickCount)
        {
            for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
                testWorld.GetOrCreateSystem<RivalStationPayoffSystem>().Update(testWorld.Unmanaged);
        }

        private RaidAndRivalSnapshot ReadSnapshot()
        {
            return testWorld.EntityManager.GetComponentData<RaidAndRivalSnapshot>(gameData);
        }

        private Entity CreateStation(float3 position, float budget, float secondsUntilNextWave, int wavesLaunched, int healthAmount)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity station = entityManager.CreateEntity(typeof(RivalWorkstation), typeof(RivalStationPayoff), typeof(Health), typeof(LocalTransform));
            entityManager.SetComponentData(station, new RivalWorkstation
            {
                budget = budget,
                secondsUntilNextWave = secondsUntilNextWave,
                wavesLaunched = wavesLaunched,
            });
            entityManager.SetComponentData(station, new RivalStationPayoff { ruinPrefab = ruinPrefab, corpseReward = 2 });
            entityManager.SetComponentData(station, new Health { healthAmount = healthAmount, healthAmountMax = 200 });
            entityManager.SetComponentData(station, LocalTransform.FromPosition(position));
            return station;
        }

        private Entity CreateEngineer(Entity station)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity engineer = entityManager.CreateEntity(typeof(RivalEngineer), typeof(GuardPost));
            entityManager.SetComponentData(engineer, new RivalEngineer { rivalStation = station, resolve = RivalEngineerResolve.Undecided });
            entityManager.SetComponentData(engineer, new GuardPost { camp = station });
            return engineer;
        }

        private Entity CreateRaid()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity raid = entityManager.CreateEntity(typeof(RaidSchedule));
            entityManager.SetComponentData(raid, new RaidSchedule
            {
                raiderUnitType = UnitType.Bandit,
                raidersPerWave = 4,
                secondsBetweenRaids = 240f,
                secondsUntilNextRaid = 40f,
                wavesLaunched = 2,
            });
            return raid;
        }

        private void FreshBakeRaid(Entity raid)
        {
            EntityManager entityManager = testWorld.EntityManager;
            RaidSchedule schedule = entityManager.GetComponentData<RaidSchedule>(raid);
            schedule.secondsUntilNextRaid = 180f;
            schedule.wavesLaunched = 0;
            entityManager.SetComponentData(raid, schedule);
        }

        private void FreshBakeStation(Entity station)
        {
            EntityManager entityManager = testWorld.EntityManager;
            RivalWorkstation workstation = entityManager.GetComponentData<RivalWorkstation>(station);
            workstation.budget = 3f;
            workstation.secondsUntilNextWave = 120f;
            workstation.wavesLaunched = 0;
            entityManager.SetComponentData(station, workstation);
            entityManager.SetComponentData(station, new Health { healthAmount = 200, healthAmountMax = 200 });
            entityManager.SetComponentData(station, new RivalStationPayoff { ruinPrefab = ruinPrefab, corpseReward = 2 });
        }

        private void FreshBakeEngineer(Entity engineer, Entity station)
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.SetComponentData(engineer, new RivalEngineer { rivalStation = station, resolve = RivalEngineerResolve.Undecided });
            if (!entityManager.HasComponent<GuardPost>(engineer))
                entityManager.AddComponentData(engineer, new GuardPost { camp = station });
        }

        private int CountRuins()
        {
            using EntityQuery ruinQuery = testWorld.EntityManager.CreateEntityQuery(typeof(RivalRuinTestMarker));
            return ruinQuery.CalculateEntityCount();
        }

        private Entity FirstRuin()
        {
            using EntityQuery ruinQuery = testWorld.EntityManager.CreateEntityQuery(typeof(RivalRuinTestMarker));
            using NativeArray<Entity> ruins = ruinQuery.ToEntityArray(Allocator.Temp);
            return ruins[0];
        }

        private Entity FindStationAt(float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            using EntityQuery stationQuery = entityManager.CreateEntityQuery(typeof(RivalWorkstation), typeof(LocalTransform));
            using NativeArray<Entity> stations = stationQuery.ToEntityArray(Allocator.Temp);
            for (int stationIndex = 0; stationIndex < stations.Length; stationIndex++)
            {
                if (math.distance(entityManager.GetComponentData<LocalTransform>(stations[stationIndex]).Position, position) < TOLERANCE)
                    return stations[stationIndex];
            }
            Assert.Fail($"No station at {position}");
            return Entity.Null;
        }

        private int PlayerRequestCount()
        {
            return testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length;
        }

        [Test]
        public void SaveThenLoad_RestoresRaidAndRivalStateOntoFreshBake()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity station = CreateStation(new float3(10f, 0f, 0f), 5.5f, 12f, 3, 120);
            Entity engineer = CreateEngineer(station);
            Entity raid = CreateRaid();

            Save();
            RaidAndRivalSnapshot snapshot = ReadSnapshot();
            Assert.AreEqual(1, snapshot.hasData);
            Assert.AreEqual(1, snapshot.hasRaid);
            Assert.AreEqual(1, snapshot.rivalStations.Length);

            FreshBakeRaid(raid);
            FreshBakeStation(station);
            FreshBakeEngineer(engineer, station);
            Load();

            RaidSchedule schedule = entityManager.GetComponentData<RaidSchedule>(raid);
            Assert.AreEqual(40f, schedule.secondsUntilNextRaid, TOLERANCE);
            Assert.AreEqual(2, schedule.wavesLaunched);

            RivalWorkstation workstation = entityManager.GetComponentData<RivalWorkstation>(station);
            Assert.AreEqual(5.5f, workstation.budget, TOLERANCE);
            Assert.AreEqual(12f, workstation.secondsUntilNextWave, TOLERANCE);
            Assert.AreEqual(3, workstation.wavesLaunched);
            Assert.AreEqual(120, entityManager.GetComponentData<Health>(station).healthAmount);

            Assert.AreEqual(RivalEngineerResolve.Undecided, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);
            Assert.IsTrue(entityManager.HasComponent<GuardPost>(engineer));
            Assert.AreEqual(0, ReadSnapshot().hasData);
        }

        [Test]
        public void FallenStation_LoadedOntoFreshBake_LaysOneRuinAndPaysNothing()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity station = CreateStation(new float3(10f, 0f, 0f), 5.5f, 12f, 3, 0);
            entityManager.SetComponentData(station, new RivalStationPayoff { ruinPrefab = ruinPrefab, corpseReward = 2, rewardPaid = 1, ruinSpawned = 1 });
            Entity engineer = CreateEngineer(station);
            entityManager.SetComponentData(engineer, new RivalEngineer { rivalStation = station, resolve = RivalEngineerResolve.Flee });
            entityManager.RemoveComponent<GuardPost>(engineer);

            Save();
            FreshBakeStation(station);
            FreshBakeEngineer(engineer, station);
            Load();

            Assert.AreEqual(0, entityManager.GetComponentData<Health>(station).healthAmount);
            RivalStationPayoff payoff = entityManager.GetComponentData<RivalStationPayoff>(station);
            Assert.AreEqual(1, payoff.rewardPaid);
            Assert.AreEqual(0, payoff.ruinSpawned);
            Assert.AreEqual(RivalEngineerResolve.Flee, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);
            Assert.IsFalse(entityManager.HasComponent<GuardPost>(engineer));

            RunPayoff(3);

            Assert.AreEqual(1, CountRuins());
            Assert.AreEqual(0, PlayerRequestCount());
        }

        [Test]
        public void StationsMatchedByPosition_NotByQueryOrder()
        {
            EntityManager entityManager = testWorld.EntityManager;
            float3 positionA = new float3(10f, 0f, 0f);
            float3 positionB = new float3(-50f, 0f, 20f);
            Entity stationA = CreateStation(positionA, 1f, 12f, 1, 200);
            Entity stationB = CreateStation(positionB, 9f, 12f, 1, 200);

            Save();
            entityManager.DestroyEntity(stationA);
            entityManager.DestroyEntity(stationB);
            CreateStation(positionB, 3f, 120f, 0, 200);
            CreateStation(positionA, 3f, 120f, 0, 200);
            Load();

            Assert.AreEqual(1f, entityManager.GetComponentData<RivalWorkstation>(FindStationAt(positionA)).budget, TOLERANCE);
            Assert.AreEqual(9f, entityManager.GetComponentData<RivalWorkstation>(FindStationAt(positionB)).budget, TOLERANCE);
        }

        [Test]
        public void SavePass_LeavesFallenStation_WithoutASecondRuin()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity station = CreateStation(new float3(10f, 0f, 0f), 5.5f, 12f, 3, 0);

            RunPayoff(1);
            Assert.AreEqual(1, CountRuins());
            Assert.AreEqual(1, entityManager.GetComponentData<RivalStationPayoff>(station).rewardPaid);
            entityManager.GetBuffer<ResourceChangeRequest>(player).Clear();
            Entity firstRuin = FirstRuin();

            Save();
            Load();
            RunPayoff(3);

            Assert.AreEqual(1, CountRuins());
            RivalStationPayoff payoff = entityManager.GetComponentData<RivalStationPayoff>(station);
            Assert.AreEqual(1, payoff.ruinSpawned);
            Assert.AreEqual(firstRuin, payoff.spawnedRuin);
            Assert.AreEqual(0, PlayerRequestCount());
        }

        [Test]
        public void LoadBackToBeforeTheFall_RemovesRuinAndStandsStation()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity station = CreateStation(new float3(10f, 0f, 0f), 5.5f, 12f, 3, 150);
            entityManager.AddComponent<MaterialMeshInfo>(station);

            Save();
            entityManager.SetComponentData(station, new Health { healthAmount = 0, healthAmountMax = 200 });
            RunPayoff(1);
            Assert.AreEqual(1, CountRuins());
            Assert.IsFalse(entityManager.IsComponentEnabled<MaterialMeshInfo>(station));
            Assert.AreEqual(1, entityManager.GetComponentData<RivalStationPayoff>(station).rewardPaid);

            Load();

            Assert.AreEqual(150, entityManager.GetComponentData<Health>(station).healthAmount);
            Assert.AreEqual(0, CountRuins());
            RivalStationPayoff payoff = entityManager.GetComponentData<RivalStationPayoff>(station);
            Assert.AreEqual(0, payoff.rewardPaid);
            Assert.AreEqual(0, payoff.ruinSpawned);
            Assert.AreEqual(Entity.Null, payoff.spawnedRuin);
            Assert.IsTrue(entityManager.IsComponentEnabled<MaterialMeshInfo>(station));
        }

        [Test]
        public void Snapshot_StaysUnderTheGameDataBudget()
        {
            Assert.LessOrEqual(UnsafeUtility.SizeOf<RaidAndRivalSnapshot>(), 2048);
            RaidAndRivalSnapshot emptySnapshot = default;
            Assert.GreaterOrEqual(emptySnapshot.rivalStations.Capacity, 8);
        }
    }
}
