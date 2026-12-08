using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CameraAttentionTests
    {
        private World testWorld;
        private EntityManager entityManager;
        private NativeList<WitnessEvent> witnessEventList;
        private Entity playerEntity;
        private Entity caravanEntity;
        private Entity minionEntity;
        private Entity attackerEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CameraAttentionTests");
            entityManager = testWorld.EntityManager;

            Entity settingsEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(settingsEntity, new SimulationTierSettings
            {
                cameraPullInDamageFractionOfMaxHealth = 0.2f,
                cameraPullInDamageWindowSeconds = 8f,
                pullInOnAttack = true,
                pullInOnTalkApproach = true
            });

            witnessEventList = new NativeList<WitnessEvent>(Allocator.Persistent);
            Entity witnessEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(witnessEntity, new WitnessEvents { events = witnessEventList });

            playerEntity = entityManager.CreateEntity(typeof(Player), typeof(TerrainNavFocus), typeof(LocalTransform), typeof(Health));
            entityManager.SetComponentData(playerEntity, new Health { healthAmount = 100, healthAmountMax = 100 });
            caravanEntity = entityManager.CreateEntity(typeof(Caravan), typeof(Health));
            entityManager.SetComponentData(caravanEntity, new Health { healthAmount = 200, healthAmountMax = 200 });
            minionEntity = entityManager.CreateEntity(typeof(Health));
            entityManager.SetComponentData(minionEntity, new Health { healthAmount = 100, healthAmountMax = 100 });
            attackerEntity = entityManager.CreateEntity();
        }

        [TearDown]
        public void TearDown()
        {
            if (witnessEventList.IsCreated)
                witnessEventList.Dispose();
            testWorld.Dispose();
        }

        [Test]
        public void ThreeMeleeHitsInQuickSuccessionRequestOnTheThird()
        {
            HitAndUpdate(playerEntity, 8, 1.0);
            HitAndUpdate(playerEntity, 8, 1.2);
            Assert.AreEqual(0, CountRequests());

            HitAndUpdate(playerEntity, 8, 1.4);
            Assert.AreEqual(1, CountRequests());
            CameraAttentionRequest request = entityManager.CreateEntityQuery(typeof(CameraAttentionRequest)).GetSingleton<CameraAttentionRequest>();
            Assert.AreEqual(CameraAttentionReason.PlayerAttacked, request.reason);
            Assert.AreEqual(attackerEntity, request.focusUnit);
        }

        [Test]
        public void OneBulletOnThePlayerRequestsImmediately()
        {
            HitAndUpdate(playerEntity, 25, 1.0);
            Assert.AreEqual(1, CountRequests());
        }

        [Test]
        public void HitsSpreadOutsideTheWindowNeverRequest()
        {
            HitAndUpdate(playerEntity, 8, 1.0);
            HitAndUpdate(playerEntity, 8, 10.0);
            HitAndUpdate(playerEntity, 8, 19.0);
            Assert.AreEqual(0, CountRequests());
        }

        [Test]
        public void PlayerAndCaravanDamageAreCountedSeparately()
        {
            HitAndUpdate(playerEntity, 16, 1.0);
            HitAndUpdate(caravanEntity, 30, 1.2);
            Assert.AreEqual(0, CountRequests());

            HitAndUpdate(caravanEntity, 10, 1.4);
            Assert.AreEqual(1, CountRequests());
            CameraAttentionRequest request = entityManager.CreateEntityQuery(typeof(CameraAttentionRequest)).GetSingleton<CameraAttentionRequest>();
            Assert.AreEqual(CameraAttentionReason.CaravanAttacked, request.reason);
        }

        [Test]
        public void HitsOnAMinionNeverRequest()
        {
            HitAndUpdate(minionEntity, 500, 1.0);
            Assert.AreEqual(0, CountRequests());
        }

        private void HitAndUpdate(Entity victim, int damageAmount, double atElapsedSeconds)
        {
            witnessEventList.Clear();
            witnessEventList.Add(new WitnessEvent
            {
                victim = victim,
                attacker = attackerEntity,
                position = float3.zero,
                damageAmount = damageAmount,
                wasLethal = false
            });
            testWorld.SetTime(new TimeData(atElapsedSeconds, 0.1f));
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<CameraAttentionSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            witnessEventList.Clear();
        }

        private int CountRequests()
        {
            EntityQuery requestQuery = entityManager.CreateEntityQuery(typeof(CameraAttentionRequest));
            int requestCount = requestQuery.CalculateEntityCount();
            requestQuery.Dispose();
            return requestCount;
        }
    }
}
