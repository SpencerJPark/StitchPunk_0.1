using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MobReinforcementTests
    {
        private const int DistrictId = 3;

        private World testWorld;
        private EntityManager entityManager;
        private Entity settingsEntity;
        private Entity districtEntity;
        private Entity mobHordeEntity;
        private Entity nearDoor;
        private Entity farDoor;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MobReinforcementTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0d;

            settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings { mobFullSizeCeiling = 100, mobReinforcementsPerSecond = 2f });

            mobHordeEntity = entityManager.CreateEntity();
            districtEntity = entityManager.CreateEntity(typeof(District), typeof(DistrictOutrage));
            entityManager.SetComponentData(districtEntity, new District { districtId = DistrictId, mobFullSize = 10 });
            entityManager.SetComponentData(districtEntity, new DistrictOutrage { mobHordeEntity = mobHordeEntity, lastIncidentPosition = float3.zero });

            farDoor = CreateDoor(new float3(50f, 0f, 0f));
            nearDoor = CreateDoor(new float3(10f, 0f, 0f));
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

        [Test]
        public void MobBelowFullSize_OpensNearestDoorWithAllowanceSizedBatch()
        {
            AddLivingMembers(4);

            RunOneUpdate();

            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(nearDoor));
            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(farDoor));
            UnitSpawner spawner = entityManager.GetComponentData<UnitSpawner>(nearDoor);
            Assert.AreEqual(2, spawner.spawnCount);
            Assert.AreEqual(MobRules.MobReinforcementSlotKey, spawner.populationSlotKey);
            Assert.AreEqual(DistrictId, spawner.districtId);
        }

        [Test]
        public void PendingReinforcements_CountTowardFullSize()
        {
            AddLivingMembers(4);
            entityManager.SetComponentData(farDoor, new UnitSpawner
            {
                spawnCount = 6,
                populationSlotKey = MobRules.MobReinforcementSlotKey,
                districtId = DistrictId
            });
            entityManager.SetComponentEnabled<UnitSpawner>(farDoor, true);

            RunOneUpdate();

            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(nearDoor));
        }

        [Test]
        public void AtFullSize_NothingOpens_AndDeadMembersDoNotCount()
        {
            AddLivingMembers(10);

            RunOneUpdate();

            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(nearDoor));
            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(farDoor));
        }

        [Test]
        public void DeadMemberDoesNotCount()
        {
            AddLivingMembers(9);
            Entity deadMember = AddLivingMembers(1);
            entityManager.SetComponentEnabled<Dead>(deadMember, true);

            RunOneUpdate();

            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(nearDoor));
            Assert.AreEqual(1, entityManager.GetComponentData<UnitSpawner>(nearDoor).spawnCount);
        }

        [Test]
        public void NoMob_NothingOpens()
        {
            entityManager.SetComponentData(districtEntity, new DistrictOutrage { mobHordeEntity = Entity.Null });

            for (int updateIndex = 0; updateIndex < 5; updateIndex++)
            {
                RunOneUpdate();
            }

            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(nearDoor));
            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(farDoor));
        }

        [Test]
        public void CeilingBeatsDistrictFullSize()
        {
            entityManager.SetComponentData(districtEntity, new District { districtId = DistrictId, mobFullSize = 500 });
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings { mobFullSizeCeiling = 5, mobReinforcementsPerSecond = 2f });
            AddLivingMembers(5);

            RunOneUpdate();

            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(nearDoor));
            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(farDoor));
        }

        private Entity CreateDoor(float3 position)
        {
            Entity door = entityManager.CreateEntity(typeof(PopulationDoor), typeof(LocalTransform), typeof(UnitSpawner));
            entityManager.SetComponentData(door, new PopulationDoor { districtId = DistrictId });
            entityManager.SetComponentData(door, LocalTransform.FromPosition(position));
            entityManager.SetComponentEnabled<UnitSpawner>(door, false);
            return door;
        }

        private Entity AddLivingMembers(int count)
        {
            Entity lastMember = Entity.Null;
            for (int memberIndex = 0; memberIndex < count; memberIndex++)
            {
                lastMember = entityManager.CreateEntity(typeof(MobMember), typeof(MobJoinRequest), typeof(Dead));
                entityManager.SetComponentData(lastMember, new MobMember { districtEntity = districtEntity });
                entityManager.SetComponentEnabled<MobJoinRequest>(lastMember, false);
                entityManager.SetComponentEnabled<Dead>(lastMember, false);
            }
            return lastMember;
        }

        private void RunOneUpdate()
        {
            elapsedSeconds += 1d;
            testWorld.SetTime(new TimeData(elapsedSeconds, 1f));
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<MobReinforcementSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
