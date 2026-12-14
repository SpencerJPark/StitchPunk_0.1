using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class StructureDamageIntakeTests
    {
        private World testWorld;
        private DamageBus damageBus;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("StructureDamageIntakeTests");
            EntityManager entityManager = testWorld.EntityManager;

            Entity sceneTagEntity = entityManager.CreateEntity();
            entityManager.AddComponent<GameSceneTag>(sceneTagEntity);

            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();

            damageBus = new DamageBus
            {
                raw      = new NativeQueue<DamageEvent>(Allocator.Persistent),
                resolved = new NativeQueue<DamageEvent>(Allocator.Persistent),
            };
            Entity busEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(busEntity, damageBus);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;

            if (damageBus.raw.IsCreated) damageBus.raw.Dispose();
            if (damageBus.resolved.IsCreated) damageBus.resolved.Dispose();
        }

        private Entity CreateStation(EntityManager entityManager)
        {
            Entity stationEntity = entityManager.CreateEntity(
                typeof(Health), typeof(StructureHitRadius), typeof(Faction), typeof(LocalTransform));
            entityManager.SetComponentData(stationEntity, new Health { healthAmount = 30, healthAmountMax = 200 });
            entityManager.SetComponentData(stationEntity, new StructureHitRadius { metres = 3.5f });
            entityManager.SetComponentData(stationEntity, new Faction { factionType = FactionType.Player });
            entityManager.SetComponentData(stationEntity, LocalTransform.Identity);
            return stationEntity;
        }

        private void DeliverHit(Entity targetEntity, int damageAmount)
        {
            damageBus.resolved.Enqueue(new DamageEvent
            {
                targetEntity = targetEntity,
                sourceEntity = Entity.Null,
                damageAmount = damageAmount,
                damageSource = default,
            });
            RunDamageEventSystem();
        }

        private void RunDamageEventSystem()
        {
            testWorld.GetOrCreateSystem<DamageEventSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void HitOnStructureLowersHealth()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity stationEntity = CreateStation(entityManager);

            DeliverHit(stationEntity, 10);

            Assert.AreEqual(20, entityManager.GetComponentData<Health>(stationEntity).healthAmount);
        }

        [Test]
        public void LethalHitLeavesStructureAtZeroWithoutThrowing()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity stationEntity = CreateStation(entityManager);

            Assert.DoesNotThrow(() => DeliverHit(stationEntity, 50));

            Assert.AreEqual(0, entityManager.GetComponentData<Health>(stationEntity).healthAmount);
            Assert.IsFalse(entityManager.HasComponent<Dead>(stationEntity));
        }

        [Test]
        public void UnitWithDeadStillDies()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unitEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(unitEntity, new Health { healthAmount = 10, healthAmountMax = 10 });
            entityManager.AddComponent<Dead>(unitEntity);
            entityManager.SetComponentEnabled<Dead>(unitEntity, false);

            DeliverHit(unitEntity, 50);

            Assert.IsTrue(entityManager.IsComponentEnabled<Dead>(unitEntity));
        }
    }
}
