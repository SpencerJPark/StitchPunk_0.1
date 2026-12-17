using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class DamageEventTierHookTests
    {
        private World testWorld;
        private DamageBus damageBus;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("DamageEventTierHookTests");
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

        private Entity CreateUnit(EntityManager entityManager, bool isImmortal)
        {
            Entity unitEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(unitEntity, new Health { healthAmount = 100, healthAmountMax = 100 });
            entityManager.AddComponent<Dead>(unitEntity);
            entityManager.SetComponentEnabled<Dead>(unitEntity, false);
            entityManager.AddComponent<TierPromotionRequest>(unitEntity);
            entityManager.SetComponentEnabled<TierPromotionRequest>(unitEntity, false);
            if (isImmortal)
                entityManager.AddComponent<Immortal>(unitEntity);
            return unitEntity;
        }

        private void DeliverHit(Entity targetEntity, Entity sourceEntity, int damageAmount)
        {
            damageBus.resolved.Enqueue(new DamageEvent
            {
                targetEntity = targetEntity,
                sourceEntity = sourceEntity,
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

        private NativeList<WitnessEvent> ReadWitnessEvents()
        {
            return testWorld.EntityManager.CreateEntityQuery(typeof(WitnessEvents)).GetSingleton<WitnessEvents>().events;
        }

        [Test]
        public void LandedHit_PromotesTargetAsTookDamage_AndAttackerAsDealtDamage()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity targetEntity = CreateUnit(entityManager, isImmortal: false);
            Entity attackerEntity = CreateUnit(entityManager, isImmortal: false);

            DeliverHit(targetEntity, attackerEntity, 10);

            Assert.IsTrue(entityManager.IsComponentEnabled<TierPromotionRequest>(targetEntity));
            Assert.AreEqual(TierPromotionReason.TookDamage,
                entityManager.GetComponentData<TierPromotionRequest>(targetEntity).reason);
            Assert.IsTrue(entityManager.IsComponentEnabled<TierPromotionRequest>(attackerEntity));
            Assert.AreEqual(TierPromotionReason.DealtDamage,
                entityManager.GetComponentData<TierPromotionRequest>(attackerEntity).reason);
        }

        // A raid used to wreck the caravan in ten seconds.
        [TestCase(true)]
        [TestCase(false)]
        public void RaidersTakeOnlyAShareFromThePlayersCaravan(bool attackerIsRaider)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity caravanEntity = entityManager.CreateEntity(typeof(Workstation));
            entityManager.AddComponentData(caravanEntity, new Health { healthAmount = 200, healthAmountMax = 200 });
            Entity attackerEntity = CreateUnit(entityManager, isImmortal: false);
            if (attackerIsRaider) entityManager.AddComponent<RaidAttacker>(attackerEntity);

            const int hitCount = 20;
            for (int hitIndex = 0; hitIndex < hitCount; hitIndex++) DeliverHit(caravanEntity, attackerEntity, 8);

            float share = attackerIsRaider ? ConstGameData.Combat.RAID_DAMAGE_SHARE_TO_WORKSTATION : 1f;
            Assert.AreEqual(hitCount * 8 * share, 200 - entityManager.GetComponentData<Health>(caravanEntity).healthAmount, 1f);
        }

        [Test]
        public void ImmortalTarget_KeepsItsHealth_AndIsNotPromoted()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity targetEntity = CreateUnit(entityManager, isImmortal: true);
            Entity attackerEntity = CreateUnit(entityManager, isImmortal: false);

            DeliverHit(targetEntity, attackerEntity, 100);

            Assert.AreEqual(100, entityManager.GetComponentData<Health>(targetEntity).healthAmount);
            Assert.IsFalse(entityManager.IsComponentEnabled<TierPromotionRequest>(targetEntity));
            Assert.AreEqual(0, ReadWitnessEvents().Length);
        }

        [Test]
        public void LandedHit_AppendsOneWitnessEvent_AndTheListIsEmptyNextFrame()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity targetEntity = CreateUnit(entityManager, isImmortal: false);
            Entity attackerEntity = CreateUnit(entityManager, isImmortal: false);

            DeliverHit(targetEntity, attackerEntity, 100);

            NativeList<WitnessEvent> witnessEvents = ReadWitnessEvents();
            Assert.AreEqual(1, witnessEvents.Length);
            Assert.AreEqual(targetEntity, witnessEvents[0].victim);
            Assert.AreEqual(attackerEntity, witnessEvents[0].attacker);
            Assert.AreEqual(100, witnessEvents[0].damageAmount);
            Assert.IsTrue(witnessEvents[0].wasLethal);

            RunDamageEventSystem();

            Assert.AreEqual(0, ReadWitnessEvents().Length);
        }
    }
}
