using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MobFormationTests
    {
        private World testWorld;
        private EntityManager entityManager;
        private NativeList<WitnessEvent> witnessEventList;
        private Entity settingsEntity;
        private Entity districtEntity;
        private Entity playerEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MobFormationTests");
            entityManager = testWorld.EntityManager;
            testWorld.GetOrCreateSystem<HordeSystem>();

            settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings), typeof(MobImprovisedWeapon));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings
            {
                mobFormsAtOutrage = 3f,
                outragePerKill = 1f,
                outragePerHit = 0.1f,
                mobRecruitRadiusMetres = 30f,
                maximumMobSize = 30,
                mobJoinFactionMask = 1u << (int)FactionType.Citizens
            });

            districtEntity = entityManager.CreateEntity(typeof(District), typeof(DistrictOutrage), typeof(LocalTransform));
            entityManager.SetComponentData(districtEntity, new District { districtId = 1, radiusMetres = 60f, mobFullSize = 40 });
            entityManager.SetComponentData(districtEntity, LocalTransform.FromPosition(float3.zero));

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

        private Entity CreateCitizen(float3 position, FactionType factionType = FactionType.Citizens)
        {
            Entity citizen = entityManager.CreateEntity(
                typeof(LocalTransform), typeof(Faction), typeof(UnitData), typeof(MobJoinRequest), typeof(MobMember),
                typeof(TierPromotionRequest), typeof(SwapBrainRequest), typeof(Dead), typeof(PlayerUnitBrain),
                typeof(AttackFaction), typeof(HordeMembership), typeof(ActionInterruptRequest));
            entityManager.SetComponentData(citizen, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(citizen, new Faction { factionType = factionType });
            entityManager.SetComponentData(citizen, new UnitData { unitType = UnitType.MaleCitizen });
            entityManager.SetComponentEnabled<MobJoinRequest>(citizen, false);
            entityManager.SetComponentEnabled<MobMember>(citizen, false);
            entityManager.SetComponentEnabled<TierPromotionRequest>(citizen, false);
            entityManager.SetComponentEnabled<SwapBrainRequest>(citizen, false);
            entityManager.SetComponentEnabled<ActionInterruptRequest>(citizen, false);
            entityManager.SetComponentEnabled<Dead>(citizen, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(citizen, false);
            entityManager.SetComponentEnabled<HordeMembership>(citizen, false);
            return citizen;
        }

        private void PlayerKillsSomeoneAt(float3 position)
        {
            witnessEventList.Clear();
            witnessEventList.Add(new WitnessEvent
            {
                victim = Entity.Null,
                attacker = playerEntity,
                position = position,
                damageAmount = 10,
                wasLethal = true
            });
        }

        private void RunSystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<MobFormationSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private void FormTheMob()
        {
            for (int killIndex = 0; killIndex < 3; killIndex++)
            {
                PlayerKillsSomeoneAt(float3.zero);
                RunSystem();
            }
        }

        private bool IsMember(Entity unit)
        {
            return entityManager.IsComponentEnabled<MobMember>(unit);
        }

        [Test]
        public void ThirdKillFormsMob_AndEveryCitizenInReachJoinsIt()
        {
            Entity nearOne = CreateCitizen(new float3(5f, 0f, 0f));
            Entity nearTwo = CreateCitizen(new float3(0f, 0f, 20f));
            Entity nearThree = CreateCitizen(new float3(-25f, 0f, 0f));

            PlayerKillsSomeoneAt(float3.zero);
            RunSystem();
            PlayerKillsSomeoneAt(float3.zero);
            RunSystem();
            Assert.IsFalse(IsMember(nearOne));
            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<DistrictOutrage>(districtEntity).mobHordeEntity);

            PlayerKillsSomeoneAt(float3.zero);
            RunSystem();

            DistrictOutrage districtOutrage = entityManager.GetComponentData<DistrictOutrage>(districtEntity);
            Assert.AreNotEqual(Entity.Null, districtOutrage.mobHordeEntity);
            Assert.IsTrue(entityManager.Exists(districtOutrage.mobHordeEntity));
            Assert.AreEqual(3, districtOutrage.largestMemberCount);

            DynamicBuffer<HordeMemberBuffer> hordeMembers = entityManager.GetBuffer<HordeMemberBuffer>(districtOutrage.mobHordeEntity);
            Assert.AreEqual(3, hordeMembers.Length);

            Entity[] citizens = { nearOne, nearTwo, nearThree };
            foreach (Entity citizen in citizens)
            {
                MobMember mobMember = entityManager.GetComponentData<MobMember>(citizen);
                Assert.IsTrue(IsMember(citizen));
                Assert.AreEqual(UnitType.MaleCitizen, mobMember.unitTypeBeforeMob);
                Assert.AreEqual(districtEntity, mobMember.districtEntity);
                Assert.IsTrue(entityManager.IsComponentEnabled<SwapBrainRequest>(citizen));
                Assert.IsTrue(entityManager.IsComponentEnabled<ActionInterruptRequest>(citizen),
                    "SwapBrainJob only runs on a unit whose ActionInterruptRequest is enabled as well");
                Assert.AreEqual(UnitType.MobMember, entityManager.GetComponentData<SwapBrainRequest>(citizen).newUnit);
                Assert.IsTrue(entityManager.IsComponentEnabled<TierPromotionRequest>(citizen));
                Assert.IsFalse(entityManager.IsComponentEnabled<MobJoinRequest>(citizen));
                Assert.IsTrue(entityManager.IsComponentEnabled<HordeMembership>(citizen));
                DynamicBuffer<AttackFaction> attackFactions = entityManager.GetBuffer<AttackFaction>(citizen);
                Assert.AreEqual(1, attackFactions.Length);
                Assert.AreEqual(FactionType.Player, attackFactions[0].faction);
                bool listedInHorde = false;
                for (int memberIndex = 0; memberIndex < hordeMembers.Length; memberIndex++)
                {
                    if (hordeMembers[memberIndex].memberEntity == citizen) listedInHorde = true;
                }
                Assert.IsTrue(listedInHorde);
            }
        }

        [Test]
        public void FarImmortalDeadMinionAndOtherFactionAreNotRecruited()
        {
            Entity recruited = CreateCitizen(new float3(3f, 0f, 0f));
            Entity farAway = CreateCitizen(new float3(100f, 0f, 0f));
            Entity immortal = CreateCitizen(new float3(4f, 0f, 0f));
            entityManager.AddComponent<Immortal>(immortal);
            Entity dead = CreateCitizen(new float3(5f, 0f, 0f));
            entityManager.SetComponentEnabled<Dead>(dead, true);
            Entity minion = CreateCitizen(new float3(6f, 0f, 0f));
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minion, true);
            Entity bandit = CreateCitizen(new float3(7f, 0f, 0f), FactionType.Bandits);

            FormTheMob();

            Assert.IsTrue(IsMember(recruited));
            Assert.IsFalse(IsMember(farAway));
            Assert.IsFalse(IsMember(immortal));
            Assert.IsFalse(IsMember(dead));
            Assert.IsFalse(IsMember(minion));
            Assert.IsFalse(IsMember(bandit));
        }

        [Test]
        public void MaximumMobSizeCapsRecruits()
        {
            SimulationTierSettings settings = entityManager.GetComponentData<SimulationTierSettings>(settingsEntity);
            settings.maximumMobSize = 3;
            entityManager.SetComponentData(settingsEntity, settings);
            Entity[] citizens = new Entity[5];
            for (int citizenIndex = 0; citizenIndex < citizens.Length; citizenIndex++)
            {
                citizens[citizenIndex] = CreateCitizen(new float3(2f + citizenIndex, 0f, 0f));
            }

            FormTheMob();

            int memberCount = 0;
            foreach (Entity citizen in citizens)
            {
                if (IsMember(citizen)) memberCount++;
            }
            Assert.AreEqual(3, memberCount);
        }

        [Test]
        public void JoinRequestIsDroppedWithoutAMob_AndJoinsWhenTheMobExists()
        {
            Entity lateUnit = CreateCitizen(new float3(90f, 0f, 0f));
            entityManager.SetComponentData(lateUnit, new MobJoinRequest { districtEntity = districtEntity });
            entityManager.SetComponentEnabled<MobJoinRequest>(lateUnit, true);

            RunSystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<MobJoinRequest>(lateUnit));
            Assert.IsFalse(IsMember(lateUnit));

            FormTheMob();
            Assert.IsFalse(IsMember(lateUnit));

            entityManager.SetComponentData(lateUnit, new MobJoinRequest { districtEntity = districtEntity });
            entityManager.SetComponentEnabled<MobJoinRequest>(lateUnit, true);
            RunSystem();

            Assert.IsTrue(IsMember(lateUnit));
            Assert.IsFalse(entityManager.IsComponentEnabled<MobJoinRequest>(lateUnit));
        }

        [Test]
        public void OrdinaryAttackersAndFarIncidentsRaiseNoOutrage()
        {
            Entity ordinaryCitizen = CreateCitizen(new float3(50f, 0f, 0f));
            for (int hitIndex = 0; hitIndex < 5; hitIndex++)
            {
                witnessEventList.Add(new WitnessEvent { attacker = ordinaryCitizen, position = float3.zero, wasLethal = true });
            }
            RunSystem();
            Assert.AreEqual(0f, entityManager.GetComponentData<DistrictOutrage>(districtEntity).outrage, 0.0001f);

            witnessEventList.Clear();
            for (int killIndex = 0; killIndex < 5; killIndex++)
            {
                witnessEventList.Add(new WitnessEvent { attacker = playerEntity, position = new float3(500f, 0f, 0f), wasLethal = true });
            }
            RunSystem();
            Assert.AreEqual(0f, entityManager.GetComponentData<DistrictOutrage>(districtEntity).outrage, 0.0001f);
        }
    }
}
