using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class UnitSpawnerPopulationSlotTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("UnitSpawnerPopulationSlotTests");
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

        private Entity CreatePrefabEntity(EntityManager entityManager)
        {
            Entity prefabEntity = entityManager.CreateEntity(
                typeof(Prefab), typeof(LocalTransform), typeof(NewlySpawned), typeof(ActionRequest));
            return prefabEntity;
        }

        private void CreateSpawnerWorldSetup(EntityManager entityManager, Entity prefabEntity, int populationSlotKey, int districtId)
        {
            entityManager.CreateEntity(typeof(GameSceneTag));

            Entity libraryEntity = entityManager.CreateEntity(typeof(UnitDataLibrary));
            DynamicBuffer<UnitPrefabEntry> prefabBuffer = entityManager.AddBuffer<UnitPrefabEntry>(libraryEntity);
            prefabBuffer.Add(new UnitPrefabEntry { unitType = UnitType.MaleCitizen, bodyPrefab = prefabEntity });

            Entity spawnerEntity = entityManager.CreateEntity(typeof(LocalTransform), typeof(UnitSpawner));
            entityManager.SetComponentData(spawnerEntity, LocalTransform.Identity);
            entityManager.SetComponentData(spawnerEntity, new UnitSpawner
            {
                unitType = UnitType.MaleCitizen,
                spawnCount = 1,
                range = 1f,
                populationSlotKey = populationSlotKey,
                districtId = districtId
            });
        }

        private void RunSpawnerSystem(EntityManager entityManager)
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<UnitSpawnerSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void FreshlySpawnedUnit_CarriesSpawnerPopulationSlotAndDistrict()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity prefabEntity = CreatePrefabEntity(entityManager);
            CreateSpawnerWorldSetup(entityManager, prefabEntity, 7, 3);

            RunSpawnerSystem(entityManager);

            EntityQuery stampedQuery = entityManager.CreateEntityQuery(
                new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<SpawnedForPopulationSlot>()
                    .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState));
            NativeArray<SpawnedForPopulationSlot> stamps = stampedQuery.ToComponentDataArray<SpawnedForPopulationSlot>(Allocator.Temp);

            Assert.AreEqual(1, stamps.Length, "Exactly one spawned unit should carry the stamp.");
            Assert.AreEqual(7, stamps[0].slotKey);
            Assert.AreEqual(3, stamps[0].districtId);
            stamps.Dispose();
        }

        [Test]
        public void ReclaimedPooledBody_StaleStampIsOverwrittenWithZeros()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity prefabEntity = CreatePrefabEntity(entityManager);
            CreateSpawnerWorldSetup(entityManager, prefabEntity, 0, 0);

            Entity pooledEntity = entityManager.CreateEntity(
                typeof(PoolOwner), typeof(Disabled), typeof(LocalTransform), typeof(NewlySpawned), typeof(SpawnedForPopulationSlot));
            entityManager.SetComponentData(pooledEntity, new PoolOwner { unitType = UnitType.MaleCitizen });
            entityManager.SetComponentData(pooledEntity, new SpawnedForPopulationSlot { slotKey = 99, districtId = 5 });

            RunSpawnerSystem(entityManager);

            Assert.IsFalse(entityManager.HasComponent<Disabled>(pooledEntity), "The pooled body should have been reclaimed.");
            SpawnedForPopulationSlot stamp = entityManager.GetComponentData<SpawnedForPopulationSlot>(pooledEntity);
            Assert.AreEqual(0, stamp.slotKey);
            Assert.AreEqual(0, stamp.districtId);
        }
    }
}
