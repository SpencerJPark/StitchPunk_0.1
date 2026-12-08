using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CrowdPromotionScanTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CrowdPromotionScanTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        private void CreateSettingsAndFocus(float talkApproachChancePerScan)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity settingsEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(settingsEntity, new SimulationTierSettings
            {
                crowdPromotionScanIntervalSeconds = 0.5f,
                hostilePromotionRadiusMetres = 25f,
                talkApproachRadiusMetres = 12f,
                talkApproachChancePerScan = talkApproachChancePerScan,
            });

            Entity focusEntity = entityManager.CreateEntity();
            entityManager.AddComponent<TerrainNavFocus>(focusEntity);
            entityManager.AddComponentData(focusEntity, LocalTransform.FromPosition(float3.zero));
        }

        private Entity CreateCrowdUnit(float distanceFromFocus, bool hostileToPlayer)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unitEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(unitEntity, LocalTransform.FromPosition(new float3(distanceFromFocus, 0f, 0f)));
            entityManager.AddComponent<CrowdAgent>(unitEntity);
            entityManager.AddComponent<TierPromotionRequest>(unitEntity);
            entityManager.SetComponentEnabled<TierPromotionRequest>(unitEntity, false);
            entityManager.AddComponentData(unitEntity, new UnitSimulationTier());
            if (hostileToPlayer)
            {
                DynamicBuffer<AttackFaction> attackFactions = entityManager.AddBuffer<AttackFaction>(unitEntity);
                attackFactions.Add(new AttackFaction { faction = FactionType.Player });
            }
            return unitEntity;
        }

        private void UpdateScanOnce(double elapsedSeconds)
        {
            testWorld.SetTime(new TimeData(elapsedSeconds, 0.6f));
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<CrowdPromotionScanSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void HostileUnitNearPlayerRequestsPromotion()
        {
            CreateSettingsAndFocus(0f);
            Entity unitEntity = CreateCrowdUnit(10f, true);

            UpdateScanOnce(0.6);

            EntityManager entityManager = testWorld.EntityManager;
            Assert.IsTrue(entityManager.IsComponentEnabled<TierPromotionRequest>(unitEntity));
            Assert.AreEqual(TierPromotionReason.HostileNearPlayer,
                entityManager.GetComponentData<TierPromotionRequest>(unitEntity).reason);
        }

        [Test]
        public void HostileUnitFarFromPlayerIsNotPromoted()
        {
            CreateSettingsAndFocus(0f);
            Entity unitEntity = CreateCrowdUnit(60f, true);

            for (int updateIndex = 0; updateIndex < 5; updateIndex++)
                UpdateScanOnce(0.6 * (updateIndex + 1));

            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<TierPromotionRequest>(unitEntity));
        }

        [Test]
        public void FriendlyUnitNeverApproachesWhenChanceIsZero()
        {
            CreateSettingsAndFocus(0f);
            Entity unitEntity = CreateCrowdUnit(5f, false);

            for (int updateIndex = 0; updateIndex < 50; updateIndex++)
                UpdateScanOnce(0.6 * (updateIndex + 1));

            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<TierPromotionRequest>(unitEntity));
        }

        [Test]
        public void FriendlyUnitApproachesWhenChanceIsOne()
        {
            CreateSettingsAndFocus(1f);
            Entity unitEntity = CreateCrowdUnit(5f, false);

            UpdateScanOnce(0.6);

            EntityManager entityManager = testWorld.EntityManager;
            Assert.IsTrue(entityManager.IsComponentEnabled<TierPromotionRequest>(unitEntity));
            Assert.AreEqual(TierPromotionReason.ApproachingPlayerToTalk,
                entityManager.GetComponentData<TierPromotionRequest>(unitEntity).reason);
        }
    }
}
