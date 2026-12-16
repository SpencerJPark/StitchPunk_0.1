using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public struct RivalRuinTestMarker : IComponentData
    {
    }

    public sealed class RivalStationPayoffSystemTests
    {
        private const float TOLERANCE = 0.001f;

        private World testWorld;
        private Entity player;
        private Entity ruinPrefab;
        private Entity rivalStation;
        private float3 stationPosition;
        private quaternion stationRotation;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("RivalStationPayoffSystemTests");
            EntityManager entityManager = testWorld.EntityManager;
            stationPosition = new float3(-30f, 0f, 5f);
            stationRotation = quaternion.RotateY(1f);

            player = entityManager.CreateEntity(typeof(Player));
            entityManager.AddBuffer<ResourceChangeRequest>(player);

            ruinPrefab = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(RivalRuinTestMarker));
            entityManager.SetComponentData(ruinPrefab, new LocalTransform { Position = float3.zero, Rotation = quaternion.identity, Scale = 2f });

            rivalStation = entityManager.CreateEntity(typeof(RivalWorkstation), typeof(RivalStationPayoff), typeof(Health), typeof(LocalTransform));
            entityManager.SetComponentData(rivalStation, new RivalWorkstation { budget = 4.7f });
            entityManager.SetComponentData(rivalStation, new RivalStationPayoff { ruinPrefab = ruinPrefab, corpseReward = 2 });
            entityManager.SetComponentData(rivalStation, LocalTransform.FromPositionRotation(stationPosition, stationRotation));
            SetStationHealth(0);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        private void SetStationHealth(int healthAmount)
        {
            testWorld.EntityManager.SetComponentData(rivalStation, new Health { healthAmount = healthAmount, healthAmountMax = 200 });
        }

        private void Tick(int tickCount)
        {
            for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
                testWorld.GetOrCreateSystem<RivalStationPayoffSystem>().Update(testWorld.Unmanaged);
        }

        private int CountRuins()
        {
            using EntityQuery ruinQuery = testWorld.EntityManager.CreateEntityQuery(typeof(RivalRuinTestMarker));
            return ruinQuery.CalculateEntityCount();
        }

        private Entity FirstRuin()
        {
            using EntityQuery ruinQuery = testWorld.EntityManager.CreateEntityQuery(typeof(RivalRuinTestMarker));
            using NativeArray<Entity> ruins = ruinQuery.ToEntityArray(Allocator.Temp);
            return ruins[0];
        }

        private RivalStationPayoff ReadPayoff()
        {
            return testWorld.EntityManager.GetComponentData<RivalStationPayoff>(rivalStation);
        }

        private void AssertScrapAndCorpseRequests(DynamicBuffer<ResourceChangeRequest> requests)
        {
            Assert.AreEqual(2, requests.Length);
            Assert.AreEqual(ResourceType.ScrapMetal, requests[0].resourceType);
            Assert.AreEqual(ResourceChangeType.Add, requests[0].changeType);
            Assert.AreEqual(4, requests[0].value);
            Assert.AreEqual(ResourceType.Corpse, requests[1].resourceType);
            Assert.AreEqual(ResourceChangeType.Add, requests[1].changeType);
            Assert.AreEqual(2, requests[1].value);
        }

        [Test]
        public void DestroyedStation_PaysFlooredBudgetScrapAndCorpses()
        {
            Tick(1);

            AssertScrapAndCorpseRequests(testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player));
            Assert.AreEqual(1, ReadPayoff().rewardPaid);
        }

        [Test]
        public void DestroyedStation_PaysOnlyOnce_AcrossFrames()
        {
            Tick(1);
            testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Clear();
            Tick(2);

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length);
        }

        [Test]
        public void StandingStation_PaysNothingAndSpawnsNoRuin()
        {
            SetStationHealth(50);
            Tick(3);

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length);
            Assert.AreEqual(0, CountRuins());
            RivalStationPayoff payoff = ReadPayoff();
            Assert.AreEqual(0, payoff.rewardPaid);
            Assert.AreEqual(0, payoff.ruinSpawned);
        }

        [Test]
        public void DestroyedStation_SpawnsOneRuinAtStationTransform()
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponent<MaterialMeshInfo>(rivalStation);
            Entity stationMeshChild = entityManager.CreateEntity(typeof(MaterialMeshInfo));
            entityManager.AddBuffer<Child>(rivalStation).Add(new Child { Value = stationMeshChild });

            Tick(3);

            Assert.AreEqual(1, CountRuins());
            Entity ruin = FirstRuin();
            LocalTransform ruinTransform = testWorld.EntityManager.GetComponentData<LocalTransform>(ruin);
            Assert.Less(math.distance(stationPosition, ruinTransform.Position), TOLERANCE);
            Assert.Less(math.length(stationRotation.value - ruinTransform.Rotation.value), TOLERANCE);
            Assert.AreEqual(2f, ruinTransform.Scale, TOLERANCE);
            Assert.AreEqual(ruin, ReadPayoff().spawnedRuin);
            // Placeholder for the break animation: the station's own meshes are hidden while the ruin stands.
            Assert.IsFalse(entityManager.IsComponentEnabled<MaterialMeshInfo>(rivalStation));
            Assert.IsFalse(entityManager.IsComponentEnabled<MaterialMeshInfo>(stationMeshChild));
        }

        [Test]
        public void NullRuinPrefab_SpawnsNothing_ButStillPays()
        {
            testWorld.EntityManager.SetComponentData(rivalStation, new RivalStationPayoff { ruinPrefab = Entity.Null, corpseReward = 2 });
            Tick(2);

            Assert.AreEqual(0, CountRuins());
            Assert.AreEqual(1, ReadPayoff().ruinSpawned);
            AssertScrapAndCorpseRequests(testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player));
        }

        [Test]
        public void RewardAlreadyPaid_AsAfterLoad_PaysNothingButSpawnsRuin()
        {
            testWorld.EntityManager.SetComponentData(rivalStation, new RivalStationPayoff
            {
                ruinPrefab = ruinPrefab,
                corpseReward = 2,
                rewardPaid = 1,
                ruinSpawned = 0,
            });
            Tick(2);

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length);
            Assert.AreEqual(1, CountRuins());
        }

        [Test]
        public void DestroyedStation_DropsItsScrapAsPilesOnce()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity pilePrefab = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(ResourceNode));
            entityManager.SetComponentData(pilePrefab, LocalTransform.Identity);
            entityManager.AddComponentData(entityManager.CreateEntity(), new GatheringPrefabs { salvagePilePrefab = pilePrefab });
            Tick(3);

            using EntityQuery pileQuery = entityManager.CreateEntityQuery(typeof(ResourceNode), typeof(LocalTransform));
            using NativeArray<ResourceNode> piles = pileQuery.ToComponentDataArray<ResourceNode>(Allocator.Temp);
            using NativeArray<LocalTransform> pileTransforms = pileQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            int totalScrap = 0;
            for (int pileIndex = 0; pileIndex < piles.Length; pileIndex++)
            {
                Assert.AreEqual(ResourceType.ScrapMetal, piles[pileIndex].resourceType);
                Assert.Greater(piles[pileIndex].remaining, 0);
                Assert.AreEqual(ConstGameData.World.RIVAL_LOOT_RING_METRES, math.distance(stationPosition, pileTransforms[pileIndex].Position), TOLERANCE);
                totalScrap += piles[pileIndex].remaining;
            }
            Assert.AreEqual(4 + ConstGameData.World.RIVAL_WRECK_SCRAP, totalScrap);

            DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(player);
            Assert.AreEqual(1, requests.Length, "Only the bodies are paid straight to the ledger");
            Assert.AreEqual(ResourceType.Corpse, requests[0].resourceType);
        }

        [Test]
        public void RewardPaidToLinkedCaravanLedger()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity caravan = entityManager.CreateEntity();
            entityManager.AddBuffer<ResourceChangeRequest>(caravan);
            entityManager.AddComponentData(player, new ResourceLedgerLink { ledgerHolder = caravan });
            Tick(1);

            AssertScrapAndCorpseRequests(entityManager.GetBuffer<ResourceChangeRequest>(caravan));
            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(player).Length);
        }
    }
}
