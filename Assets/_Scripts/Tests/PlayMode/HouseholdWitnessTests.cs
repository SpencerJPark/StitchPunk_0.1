using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class HouseholdWitnessTests
    {
        private World testWorld;
        private NativeList<WitnessEvent> witnessEventList;
        private Entity playerEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("HouseholdWitnessTests");
            EntityManager entityManager = testWorld.EntityManager;

            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings { householdWitnessRadiusMetres = 8f });

            witnessEventList = new NativeList<WitnessEvent>(Allocator.Persistent);
            Entity eventsEntity = entityManager.CreateEntity(typeof(WitnessEvents));
            entityManager.SetComponentData(eventsEntity, new WitnessEvents { events = witnessEventList });

            playerEntity = entityManager.CreateEntity(typeof(Player));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
            if (witnessEventList.IsCreated)
            {
                witnessEventList.Dispose();
            }
        }

        private Entity CreateCitizen(int householdId, float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity citizen = entityManager.CreateEntity(
                typeof(LocalTransform), typeof(HouseholdMember), typeof(HouseholdGrudge),
                typeof(TierPromotionRequest), typeof(Dead), typeof(PlayerUnitBrain), typeof(AttackFaction));
            entityManager.SetComponentData(citizen, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(citizen, new HouseholdMember { householdId = householdId });
            entityManager.SetComponentEnabled<HouseholdGrudge>(citizen, false);
            entityManager.SetComponentEnabled<TierPromotionRequest>(citizen, false);
            entityManager.SetComponentEnabled<Dead>(citizen, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(citizen, false);
            return citizen;
        }

        private void AddEvent(Entity victim, Entity attacker, float3 position, bool wasLethal)
        {
            witnessEventList.Add(new WitnessEvent
            {
                victim = victim,
                attacker = attacker,
                position = position,
                damageAmount = 10,
                wasLethal = wasLethal
            });
        }

        private void RunSystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<HouseholdWitnessSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private bool HasGrudge(Entity citizen)
        {
            return testWorld.EntityManager.IsComponentEnabled<HouseholdGrudge>(citizen);
        }

        [Test]
        public void PlayerKill_GivesNearbyFamilyMemberGrudge_AndDoesNotDuplicateAttackFaction()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity victim = CreateCitizen(5, float3.zero);
            Entity witness = CreateCitizen(5, new float3(4f, 0f, 0f));
            AddEvent(victim, playerEntity, float3.zero, true);

            RunSystem();

            Assert.IsTrue(HasGrudge(witness));
            Assert.IsTrue(entityManager.IsComponentEnabled<TierPromotionRequest>(witness));
            DynamicBuffer<AttackFaction> attackFactions = entityManager.GetBuffer<AttackFaction>(witness);
            Assert.AreEqual(1, attackFactions.Length);
            Assert.AreEqual(FactionType.Player, attackFactions[0].faction);

            RunSystem();

            Assert.AreEqual(1, entityManager.GetBuffer<AttackFaction>(witness).Length);
        }

        [Test]
        public void PlayerKill_SkipsFarMembers_OtherHouseholds_AndTheVictim()
        {
            Entity victim = CreateCitizen(5, float3.zero);
            Entity farMember = CreateCitizen(5, new float3(30f, 0f, 0f));
            Entity otherHousehold = CreateCitizen(6, new float3(2f, 0f, 0f));
            AddEvent(victim, playerEntity, float3.zero, true);

            RunSystem();

            Assert.IsFalse(HasGrudge(farMember));
            Assert.IsFalse(HasGrudge(otherHousehold));
            Assert.IsFalse(HasGrudge(victim));
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<AttackFaction>(farMember).Length);
        }

        [Test]
        public void OnlyLethalKillsByPlayerSideCount()
        {
            Entity victim = CreateCitizen(5, float3.zero);
            Entity witness = CreateCitizen(5, new float3(3f, 0f, 0f));
            Entity ordinaryCitizenAttacker = CreateCitizen(9, new float3(50f, 0f, 0f));
            AddEvent(victim, ordinaryCitizenAttacker, float3.zero, true);
            AddEvent(victim, playerEntity, float3.zero, false);

            RunSystem();

            Assert.IsFalse(HasGrudge(witness));

            witnessEventList.Clear();
            Entity minion = CreateCitizen(9, new float3(50f, 0f, 0f));
            testWorld.EntityManager.SetComponentEnabled<PlayerUnitBrain>(minion, true);
            AddEvent(victim, minion, float3.zero, true);

            RunSystem();

            Assert.IsTrue(HasGrudge(witness));
        }
    }
}
