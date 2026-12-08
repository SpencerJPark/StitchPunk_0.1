using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class HouseholdKillChainTests
    {
        private const int VictimHealth = 100;

        private World testWorld;
        private DamageBus damageBus;
        private Entity playerEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("HouseholdKillChainTests");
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

            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings { householdWitnessRadiusMetres = 8f });

            playerEntity = entityManager.CreateEntity(typeof(Player));

            // DamageEventSystem creates the WitnessEvents singleton in OnCreate, so it must exist first.
            testWorld.GetOrCreateSystem<DamageEventSystem>();
            testWorld.GetOrCreateSystem<HouseholdWitnessSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;

            if (damageBus.raw.IsCreated) damageBus.raw.Dispose();
            if (damageBus.resolved.IsCreated) damageBus.resolved.Dispose();
        }

        private Entity CreateCitizen(int householdId, float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity citizen = entityManager.CreateEntity(
                typeof(Health), typeof(LocalTransform), typeof(HouseholdMember), typeof(HouseholdGrudge),
                typeof(TierPromotionRequest), typeof(Dead), typeof(PlayerUnitBrain), typeof(AttackFaction));
            entityManager.SetComponentData(citizen, new Health { healthAmount = VictimHealth, healthAmountMax = VictimHealth });
            entityManager.SetComponentData(citizen, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(citizen, new HouseholdMember { householdId = householdId });
            entityManager.SetComponentEnabled<HouseholdGrudge>(citizen, false);
            entityManager.SetComponentEnabled<TierPromotionRequest>(citizen, false);
            entityManager.SetComponentEnabled<Dead>(citizen, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(citizen, false);
            return citizen;
        }

        private void HitAndRunBothSystems(Entity victim, Entity attacker, int damageAmount)
        {
            damageBus.resolved.Enqueue(new DamageEvent
            {
                targetEntity = victim,
                sourceEntity = attacker,
                damageAmount = damageAmount,
                damageSource = default,
            });
            testWorld.GetOrCreateSystem<DamageEventSystem>().Update(testWorld.Unmanaged);
            testWorld.GetOrCreateSystem<HouseholdWitnessSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private bool HasGrudge(Entity citizen)
        {
            return testWorld.EntityManager.IsComponentEnabled<HouseholdGrudge>(citizen);
        }

        [Test]
        public void PlayerLethalHit_KillsVictim_AndTurnsOnlyTheRelativeHostile()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity victim = CreateCitizen(5, float3.zero);
            Entity relative = CreateCitizen(5, new float3(4f, 0f, 0f));
            Entity bystander = CreateCitizen(6, new float3(0f, 0f, 4f));

            HitAndRunBothSystems(victim, playerEntity, VictimHealth + 50);

            Assert.IsTrue(entityManager.IsComponentEnabled<Dead>(victim));
            Assert.IsTrue(HasGrudge(relative));
            DynamicBuffer<AttackFaction> relativeFactions = entityManager.GetBuffer<AttackFaction>(relative);
            Assert.AreEqual(1, relativeFactions.Length);
            Assert.AreEqual(FactionType.Player, relativeFactions[0].faction);
            Assert.IsFalse(HasGrudge(bystander));
            Assert.AreEqual(0, entityManager.GetBuffer<AttackFaction>(bystander).Length);
        }

        [Test]
        public void PlayerNonLethalHit_LeavesVictimAlive_AndNobodyGetsAGrudge()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity victim = CreateCitizen(5, float3.zero);
            Entity relative = CreateCitizen(5, new float3(4f, 0f, 0f));
            Entity bystander = CreateCitizen(6, new float3(0f, 0f, 4f));

            HitAndRunBothSystems(victim, playerEntity, 10);

            Assert.IsFalse(entityManager.IsComponentEnabled<Dead>(victim));
            Assert.IsFalse(HasGrudge(relative));
            Assert.IsFalse(HasGrudge(bystander));
        }

        [Test]
        public void OrdinaryCitizenLethalHit_KillsVictim_AndNobodyGetsAGrudge()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity victim = CreateCitizen(5, float3.zero);
            Entity relative = CreateCitizen(5, new float3(4f, 0f, 0f));
            Entity bystander = CreateCitizen(6, new float3(0f, 0f, 4f));
            Entity ordinaryCitizenAttacker = CreateCitizen(9, new float3(50f, 0f, 0f));

            HitAndRunBothSystems(victim, ordinaryCitizenAttacker, VictimHealth + 50);

            Assert.IsTrue(entityManager.IsComponentEnabled<Dead>(victim));
            Assert.IsFalse(HasGrudge(relative));
            Assert.IsFalse(HasGrudge(bystander));
        }
    }
}
