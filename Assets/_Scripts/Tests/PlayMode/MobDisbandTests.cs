using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MobDisbandTests
    {
        private const int MemberCount = 4;
        private const int GrudgeHolderIndex = 1;
        private const int BanditsEntryMemberIndex = 2;

        private World testWorld;
        private EntityManager entityManager;
        private SystemHandle mobDisbandSystemHandle;
        private double elapsedSeconds;
        private Entity playerEntity;
        private Entity districtEntity;
        private Entity hordeEntity;
        private Entity[] memberEntities;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MobDisbandTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0d;

            // HordeSystem.OnCreate builds the HordeRegistry singleton that HordeUtils.CreateHorde reads; the horde is real, not hand-made.
            testWorld.GetOrCreateSystem<HordeSystem>();
            mobDisbandSystemHandle = testWorld.GetOrCreateSystem<MobDisbandSystem>();

            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings
            {
                mobDisbandAfterPlayerOutsideSeconds = 20f,
                mobBreakWhenFractionDead = 0.5f
            });

            playerEntity = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            entityManager.SetComponentData(playerEntity, LocalTransform.FromPosition(float3.zero));

            hordeEntity = HordeUtils.CreateHorde(entityManager, float3.zero);

            districtEntity = entityManager.CreateEntity(typeof(District), typeof(DistrictOutrage), typeof(LocalTransform));
            entityManager.SetComponentData(districtEntity, new District { districtId = 1, radiusMetres = 60f, mobFullSize = 40 });
            entityManager.SetComponentData(districtEntity, LocalTransform.FromPosition(float3.zero));
            entityManager.SetComponentData(districtEntity, new DistrictOutrage
            {
                outrage = 3f,
                mobHordeEntity = hordeEntity,
                largestMemberCount = MemberCount
            });

            memberEntities = new Entity[MemberCount];
            for (int memberIndex = 0; memberIndex < MemberCount; memberIndex++)
            {
                Entity memberEntity = entityManager.CreateEntity(
                    typeof(MobMember), typeof(SwapBrainRequest), typeof(AttackFaction), typeof(HouseholdGrudge),
                    typeof(Dead), typeof(LocalTransform), typeof(HordeMembership));
                entityManager.SetComponentData(memberEntity, new MobMember
                {
                    districtEntity = districtEntity,
                    unitTypeBeforeMob = UnitType.MaleCitizen
                });
                entityManager.SetComponentEnabled<SwapBrainRequest>(memberEntity, false);
                entityManager.SetComponentEnabled<Dead>(memberEntity, false);
                entityManager.SetComponentEnabled<HouseholdGrudge>(memberEntity, memberIndex == GrudgeHolderIndex);
                entityManager.SetComponentEnabled<HordeMembership>(memberEntity, false);

                DynamicBuffer<AttackFaction> attackFactions = entityManager.GetBuffer<AttackFaction>(memberEntity);
                attackFactions.Add(new AttackFaction { faction = FactionType.Player });
                if (memberIndex == BanditsEntryMemberIndex)
                {
                    attackFactions.Add(new AttackFaction { faction = FactionType.Bandits });
                }

                HordeUtils.JoinHorde(entityManager, memberEntity, hordeEntity);
                memberEntities[memberIndex] = memberEntity;
            }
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

        private void RunSeconds(int wholeSeconds)
        {
            for (int secondIndex = 0; secondIndex < wholeSeconds; secondIndex++)
            {
                elapsedSeconds += 1d;
                testWorld.SetTime(new TimeData(elapsedSeconds, 1f));
                mobDisbandSystemHandle.Update(testWorld.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
            }
        }

        private void MovePlayer(float3 position)
        {
            entityManager.SetComponentData(playerEntity, LocalTransform.FromPosition(position));
        }

        private bool MobStillStands()
        {
            return entityManager.GetComponentData<DistrictOutrage>(districtEntity).mobHordeEntity != Entity.Null;
        }

        [Test]
        public void PlayerInsideDistrict_MobStandsAfterThirtySeconds()
        {
            RunSeconds(30);

            Assert.IsTrue(MobStillStands());
            Assert.IsTrue(entityManager.IsComponentEnabled<MobMember>(memberEntities[0]));
        }

        [Test]
        public void PlayerOutsideTwentySeconds_DisbandsAndRestoresMembers()
        {
            MovePlayer(new float3(200f, 0f, 0f));

            RunSeconds(19);
            Assert.IsTrue(MobStillStands(), "19 s outside is not yet enough.");

            RunSeconds(2);
            Assert.IsFalse(MobStillStands());

            for (int memberIndex = 0; memberIndex < MemberCount; memberIndex++)
            {
                Entity memberEntity = memberEntities[memberIndex];
                Assert.IsFalse(entityManager.IsComponentEnabled<MobMember>(memberEntity));
                Assert.IsTrue(entityManager.IsComponentEnabled<SwapBrainRequest>(memberEntity));
                Assert.AreEqual(UnitType.MaleCitizen, entityManager.GetComponentData<SwapBrainRequest>(memberEntity).newUnit);
                Assert.IsFalse(entityManager.IsComponentEnabled<HordeMembership>(memberEntity));

                DynamicBuffer<AttackFaction> attackFactions = entityManager.GetBuffer<AttackFaction>(memberEntity);
                bool hasPlayerEntry = false;
                bool hasBanditsEntry = false;
                for (int factionIndex = 0; factionIndex < attackFactions.Length; factionIndex++)
                {
                    hasPlayerEntry |= attackFactions[factionIndex].faction == FactionType.Player;
                    hasBanditsEntry |= attackFactions[factionIndex].faction == FactionType.Bandits;
                }
                Assert.AreEqual(memberIndex == GrudgeHolderIndex, hasPlayerEntry, "Only the grudge holder keeps its Player entry.");
                Assert.AreEqual(memberIndex == BanditsEntryMemberIndex, hasBanditsEntry, "The Bandits entry must survive.");
            }

            DistrictOutrage outrage = entityManager.GetComponentData<DistrictOutrage>(districtEntity);
            Assert.AreEqual(0f, outrage.outrage);
            Assert.AreEqual(Entity.Null, outrage.mobHordeEntity);
            Assert.AreEqual(0, outrage.largestMemberCount);
        }

        [Test]
        public void HalfTheMobDead_DisbandsAndOnlyLivingGetTheirBrainBack()
        {
            entityManager.SetComponentEnabled<Dead>(memberEntities[0], true);
            entityManager.SetComponentEnabled<Dead>(memberEntities[1], true);

            RunSeconds(1);

            Assert.IsFalse(MobStillStands());
            for (int memberIndex = 0; memberIndex < MemberCount; memberIndex++)
            {
                Entity memberEntity = memberEntities[memberIndex];
                Assert.IsFalse(entityManager.IsComponentEnabled<MobMember>(memberEntity));
                bool isDeadMember = memberIndex < 2;
                Assert.AreEqual(!isDeadMember, entityManager.IsComponentEnabled<SwapBrainRequest>(memberEntity));
            }
        }

        [Test]
        public void ReturningInsideResetsTheOutsideTimer()
        {
            MovePlayer(new float3(200f, 0f, 0f));
            RunSeconds(15);
            MovePlayer(float3.zero);
            RunSeconds(1);
            MovePlayer(new float3(200f, 0f, 0f));
            RunSeconds(15);

            Assert.IsTrue(MobStillStands());
        }
    }
}
