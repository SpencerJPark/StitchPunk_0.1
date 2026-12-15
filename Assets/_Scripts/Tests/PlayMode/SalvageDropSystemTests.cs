using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class SalvageDropSystemTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SalvageDropSystemTests");
            testWorld.SetTime(new TimeData(10.0, 0.1f));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void DeadRaider_DropsSalvageExactlyOnce()
        {
            CreatePrefabSingleton();
            Entity raider = CreateRaider(true);

            RunSystem();
            RunSystem();
            RunSystem();

            EntityManager entityManager = testWorld.EntityManager;
            using (EntityQuery query = entityManager.CreateEntityQuery(ComponentType.ReadOnly<ResourceNode>()))
            {
                Assert.AreEqual(1, query.CalculateEntityCount());
                using (NativeArray<Entity> piles = query.ToEntityArray(Allocator.Temp))
                {
                    Entity pile = piles[0];
                    Assert.AreEqual(ConstGameData.Gathering.SALVAGE_SCRAP_PER_RAIDER,
                        entityManager.GetComponentData<ResourceNode>(pile).remaining);
                    Assert.AreEqual(new float3(5f, 0f, 7f), entityManager.GetComponentData<LocalTransform>(pile).Position);
                }
            }
            Assert.IsTrue(entityManager.HasComponent<SalvageDropped>(raider));
        }

        [Test]
        public void LivingRaider_DropsNothing()
        {
            CreatePrefabSingleton();
            CreateRaider(false);

            RunSystem();

            Assert.AreEqual(0, CountInstances());
        }

        [Test]
        public void NoSingleton_DropsNothing_NoError()
        {
            CreateRaider(true);

            Assert.DoesNotThrow(RunSystem);

            Assert.AreEqual(0, CountInstances());
        }

        private void CreatePrefabSingleton()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity prefab = entityManager.CreateEntity();
            entityManager.AddComponent<Prefab>(prefab);
            entityManager.AddComponentData(prefab, LocalTransform.Identity);
            entityManager.AddComponentData(prefab, new ResourceNode { resourceType = ResourceType.ScrapMetal, remaining = 99 });
            Entity singleton = entityManager.CreateEntity();
            entityManager.AddComponentData(singleton, new GatheringPrefabs { salvagePilePrefab = prefab });
        }

        private Entity CreateRaider(bool isDead)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity raider = entityManager.CreateEntity();
            entityManager.AddComponentData(raider, new RaidAttacker());
            entityManager.AddComponentData(raider, LocalTransform.FromPosition(new float3(5f, 0f, 7f)));
            entityManager.AddComponent<Dead>(raider);
            entityManager.SetComponentEnabled<Dead>(raider, isDead);
            return raider;
        }

        private void RunSystem()
        {
            SystemHandle handle = testWorld.GetOrCreateSystem<SalvageDropSystem>();
            handle.Update(testWorld.Unmanaged);
        }

        private int CountInstances()
        {
            using (EntityQuery query = testWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<ResourceNode>()))
            {
                return query.CalculateEntityCount();
            }
        }
    }
}
