using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // Runs the real SpawnInitSystemGroup ordering. PopulationSpawnResetSystem schedules a job writing UtilityBrain;
    // PlayerMinionSpawnInitSystem must complete it before touching the lookups, or it throws and leaves the bits unset.
    public sealed class SpawnBrainBitsTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SpawnBrainBitsTests");
            testWorld.EntityManager.CreateEntity(typeof(GameSceneTag));
            testWorld.SetTime(new TimeData(1.0, 0.016f));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void RaisedUnit_ThroughFullSpawnInitGroup_EndsWithUtilityBrainOff_PlayerUnitBrainOn_TagRemoved()
        {
            Entity unit = CreateUnit(true, false);

            RunSpawnInitGroup();

            AssertRaisedBits(unit);
        }

        [Test]
        public void NonMinionSpawn_ThroughGroup_KeepsUtilityBrainOn_AndPlayerUnitBrainOff()
        {
            EntityManager entityManager = testWorld.EntityManager;
            // A pool-reclaimed ex-minion arrives with PlayerUnitBrain still enabled.
            Entity unit = CreateUnit(false, true);

            RunSpawnInitGroup();

            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerUnitBrain>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<UtilityBrain>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<Minion>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<NewlySpawned>(unit));
        }

        [Test]
        public void TwoRaisedUnits_SameFrame_BothEndWithUtilityBrainOff()
        {
            Entity firstUnit = CreateUnit(true, false);
            Entity secondUnit = CreateUnit(true, false);

            RunSpawnInitGroup();

            AssertRaisedBits(firstUnit);
            AssertRaisedBits(secondUnit);
        }

        [Test]
        public void DirectSummon_ThenSpawnInitGroup_SpawnedBodyIsPlayerBrained()
        {
            CreateSummonScenario(false);
            RunSummonSpawnSystem();

            Entity body = FindSpawnedBody();
            Assert.IsFalse(testWorld.EntityManager.HasComponent<CaravanExitWalker>(body));
            RunSpawnInitGroup();

            AssertRaisedBits(body);
        }

        [Test]
        public void WalkOutSummon_ThenSpawnInitGroup_SpawnedBodyIsPlayerBrained()
        {
            CreateSummonScenario(true);
            RunSummonSpawnSystem();

            Entity body = FindSpawnedBody();
            Assert.IsTrue(testWorld.EntityManager.HasComponent<CaravanExitWalker>(body));
            RunSpawnInitGroup();

            AssertRaisedBits(body);
        }

        private void AssertRaisedBits(Entity unit)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Assert.IsFalse(entityManager.IsComponentEnabled<UtilityBrain>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<PlayerUnitBrain>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<Minion>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<Undead>(unit));
            Assert.IsFalse(entityManager.HasComponent<SpawnAsPlayerMinion>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<NewlySpawned>(unit));
        }

        private void RunSpawnInitGroup()
        {
            SpawnInitSystemGroup group = testWorld.GetOrCreateSystemManaged<SpawnInitSystemGroup>();
            group.AddSystemToUpdateList(testWorld.GetOrCreateSystem<SpawnStateInitSystem>());
            group.AddSystemToUpdateList(testWorld.GetOrCreateSystem<PopulationSpawnResetSystem>());
            group.AddSystemToUpdateList(testWorld.GetOrCreateSystem<PlayerMinionSpawnInitSystem>());
            group.AddSystemToUpdateList(testWorld.GetOrCreateSystem<SpawnInitCleanupSystem>());
            group.SortSystems();
            group.Update();
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private void RunSummonSpawnSystem()
        {
            SystemHandle spawnHandle = testWorld.GetOrCreateSystem<WorkstationSummonSpawnSystem>();
            spawnHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        // Every component PopulationSpawnResetJob matches on, so its job really runs over the unit.
        private static ComponentType[] BodyTypes()
        {
            return new ComponentType[]
            {
                typeof(UnitSimulationTier), typeof(ThinkRate), typeof(UtilityBrain), typeof(MobMember),
                typeof(CrowdAgent), typeof(TierPromotionRequest), typeof(HouseholdGrudge), typeof(Indoors),
                typeof(MobJoinRequest), typeof(Citizen), typeof(Resident), typeof(HouseholdMember),
                typeof(NewlySpawned), typeof(StateMachine), typeof(Minion), typeof(Undead), typeof(PlayerUnitBrain)
            };
        }

        private void ApplyBodyBits(Entity unit, bool playerUnitBrainEnabled)
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.SetComponentEnabled<NewlySpawned>(unit, true);
            entityManager.SetComponentEnabled<Minion>(unit, false);
            entityManager.SetComponentEnabled<Undead>(unit, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(unit, playerUnitBrainEnabled);
            entityManager.SetComponentEnabled<UtilityBrain>(unit, true);
        }

        private Entity CreateUnit(bool asPlayerMinion, bool playerUnitBrainEnabled)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = entityManager.CreateEntity(BodyTypes());
            if (asPlayerMinion) entityManager.AddComponent<SpawnAsPlayerMinion>(unit);
            ApplyBodyBits(unit, playerUnitBrainEnabled);
            return unit;
        }

        private void CreateSummonScenario(bool walksOut)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity libraryEntity = entityManager.CreateEntity(typeof(UnitDataLibrary));
            DynamicBuffer<UnitPrefabEntry> prefabs = entityManager.AddBuffer<UnitPrefabEntry>(libraryEntity);

            ComponentType[] bodyTypes = BodyTypes();
            ComponentType[] prefabTypes = new ComponentType[bodyTypes.Length + 5];
            bodyTypes.CopyTo(prefabTypes, 0);
            prefabTypes[bodyTypes.Length] = typeof(Prefab);
            prefabTypes[bodyTypes.Length + 1] = typeof(LocalTransform);
            prefabTypes[bodyTypes.Length + 2] = typeof(SquadMember);
            prefabTypes[bodyTypes.Length + 3] = typeof(OnMinionMoveCommand);
            prefabTypes[bodyTypes.Length + 4] = typeof(ActionRequest);
            Entity bodyPrefab = entityManager.CreateEntity(prefabTypes);
            ApplyBodyBits(bodyPrefab, false);
            entityManager.SetComponentEnabled<OnMinionMoveCommand>(bodyPrefab, false);
            prefabs.Add(new UnitPrefabEntry { unitType = UnitType.PlayerZombie, bodyPrefab = bodyPrefab });

            Entity station = entityManager.CreateEntity(
                typeof(Workstation), typeof(LocalTransform), typeof(PendingMinionSpawn), typeof(WorkstationRallyClaim));
            entityManager.SetComponentData(station, LocalTransform.Identity);
            entityManager.GetBuffer<PendingMinionSpawn>(station).Add(new PendingMinionSpawn
            {
                unitType = UnitType.PlayerZombie,
                position = new float3(0f, 0f, 10f),
                walksOutOfCaravan = walksOut,
                caravanExitWalker = default
            });
        }

        // The instantiated body is the only non-prefab entity carrying SpawnAsPlayerMinion.
        private Entity FindSpawnedBody()
        {
            using EntityQuery bodyQuery = testWorld.EntityManager.CreateEntityQuery(typeof(SpawnAsPlayerMinion));
            Assert.AreEqual(1, bodyQuery.CalculateEntityCount());
            return bodyQuery.GetSingletonEntity();
        }
    }
}
