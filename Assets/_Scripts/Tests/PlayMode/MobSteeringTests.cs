using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MobSteeringTests
    {
        private World testWorld;
        private EntityManager entityManager;
        private SystemHandle mobSteeringHandle;
        private Entity playerEntity;
        private Entity hordeEntity;
        private Entity districtWithMob;
        private Entity districtWithoutMob;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MobSteeringTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0d;

            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings
            {
                mobTargetRefreshSeconds = 2f,
                outrageDecayPerSecond = 0.5f,
            });

            playerEntity = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            entityManager.SetComponentData(playerEntity, LocalTransform.FromPosition(new float3(5f, 0f, 7f)));

            hordeEntity = entityManager.CreateEntity(typeof(Horde));
            entityManager.SetComponentData(hordeEntity, new Horde { needsPathUpdate = false });

            districtWithMob = CreateDistrict(hordeEntity);
            districtWithoutMob = CreateDistrict(Entity.Null);

            mobSteeringHandle = testWorld.GetOrCreateSystem<MobSteeringSystem>();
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

        private Entity CreateDistrict(Entity mobHordeEntity)
        {
            Entity districtEntity = entityManager.CreateEntity(typeof(District), typeof(DistrictOutrage));
            entityManager.SetComponentData(districtEntity, new DistrictOutrage { outrage = 3f, mobHordeEntity = mobHordeEntity });
            return districtEntity;
        }

        private void RunUpdates(int updateCount, float deltaSeconds)
        {
            for (int updateIndex = 0; updateIndex < updateCount; updateIndex++)
            {
                elapsedSeconds += deltaSeconds;
                testWorld.SetTime(new TimeData(elapsedSeconds, deltaSeconds));
                mobSteeringHandle.Update(testWorld.Unmanaged);
            }
        }

        [Test]
        public void HordeTarget_IsWrittenOnlyOnceTheRefreshIntervalPassed_AndFollowsThePlayer()
        {
            RunUpdates(3, 0.5f);
            Horde hordeBefore = entityManager.GetComponentData<Horde>(hordeEntity);
            Assert.IsFalse(hordeBefore.needsPathUpdate);
            Assert.AreEqual(float3.zero, hordeBefore.targetPosition);

            RunUpdates(1, 0.5f);
            Horde hordeAfter = entityManager.GetComponentData<Horde>(hordeEntity);
            Assert.IsTrue(hordeAfter.needsPathUpdate);
            Assert.AreEqual(new float3(5f, 0f, 7f), hordeAfter.targetPosition);

            entityManager.SetComponentData(playerEntity, LocalTransform.FromPosition(new float3(-4f, 0f, 9f)));
            hordeAfter.needsPathUpdate = false;
            entityManager.SetComponentData(hordeEntity, hordeAfter);

            RunUpdates(4, 0.5f);
            Horde hordeFollowed = entityManager.GetComponentData<Horde>(hordeEntity);
            Assert.IsTrue(hordeFollowed.needsPathUpdate);
            Assert.AreEqual(new float3(-4f, 0f, 9f), hordeFollowed.targetPosition);
        }

        [Test]
        public void Outrage_DrainsOnlyForADistrictWithoutAMob_AndNeverGoesNegative()
        {
            RunUpdates(4, 0.5f);
            Assert.AreEqual(2f, entityManager.GetComponentData<DistrictOutrage>(districtWithoutMob).outrage, 0.0001f);
            Assert.AreEqual(3f, entityManager.GetComponentData<DistrictOutrage>(districtWithMob).outrage, 0.0001f);

            RunUpdates(16, 0.5f);
            Assert.AreEqual(0f, entityManager.GetComponentData<DistrictOutrage>(districtWithoutMob).outrage);
        }

        [Test]
        public void DestroyedMobHorde_CountsAsNoMob()
        {
            entityManager.DestroyEntity(hordeEntity);

            Assert.DoesNotThrow(() => RunUpdates(4, 0.5f));
            Assert.AreEqual(2f, entityManager.GetComponentData<DistrictOutrage>(districtWithMob).outrage, 0.0001f);
        }
    }
}
