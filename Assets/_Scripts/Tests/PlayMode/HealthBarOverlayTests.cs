using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class HealthBarOverlayTests
    {
        private const float HeightAboveUnit = 2.6f;

        private World testWorld;
        private EntityManager entityManager;
        private EntityQuery barQuery;
        private Entity barPrefab;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("HealthBarOverlayTests");
            entityManager = testWorld.EntityManager;
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();

            barPrefab = entityManager.CreateEntity();
            entityManager.AddComponent<Prefab>(barPrefab);
            entityManager.AddComponentData(barPrefab, LocalTransform.Identity);
            entityManager.AddComponentData(barPrefab, new LocalToWorld { Value = float4x4.identity });
            entityManager.AddComponentData(barPrefab, new HealthBarOverlayVisual());
            entityManager.AddComponentData(barPrefab, new HealthBarFill { Value = 1f });

            barQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<HealthBarOverlayVisual>());
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        private Entity CreateUnit(int healthAmount, bool withSelected, float3 position)
        {
            Entity unitEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(unitEntity, LocalTransform.FromPosition(position));
            entityManager.AddComponentData(unitEntity, new Health { healthAmount = healthAmount, healthAmountMax = 100 });
            entityManager.AddComponentData(unitEntity, new HealthBarOverlay { overlayPrefab = barPrefab, heightAboveUnit = HeightAboveUnit });
            entityManager.AddComponentData(unitEntity, new Dead());
            entityManager.SetComponentEnabled<Dead>(unitEntity, false);
            if (withSelected)
            {
                entityManager.AddComponentData(unitEntity, new Selected());
                entityManager.SetComponentEnabled<Selected>(unitEntity, false);
            }
            return unitEntity;
        }

        private void UpdateFrames(int frameCount)
        {
            for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
            {
                testWorld.GetOrCreateSystem<HealthBarSystem>().Update(testWorld.Unmanaged);
                testWorld.GetExistingSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
            }
        }

        private Entity GetOnlyBar()
        {
            Assert.AreEqual(1, barQuery.CalculateEntityCount());
            return barQuery.GetSingletonEntity();
        }

        private void SetHealth(Entity unitEntity, int healthAmount)
        {
            entityManager.SetComponentData(unitEntity, new Health { healthAmount = healthAmount, healthAmountMax = 100 });
        }

        [Test]
        public void FullHealthUnselected_HasNoBar()
        {
            CreateUnit(100, false, float3.zero);
            UpdateFrames(3);
            Assert.AreEqual(0, barQuery.CalculateEntityCount());
        }

        [Test]
        public void Damaged_SpawnsExactlyOneBarAndNeverASecond()
        {
            CreateUnit(60, false, float3.zero);
            UpdateFrames(2);
            Assert.AreEqual(1, barQuery.CalculateEntityCount());
            UpdateFrames(5);
            Assert.AreEqual(1, barQuery.CalculateEntityCount());
        }

        [Test]
        public void Bar_FillMatchesHealthFraction()
        {
            CreateUnit(60, false, float3.zero);
            UpdateFrames(3);
            Entity barEntity = GetOnlyBar();
            Assert.AreEqual(0.6f, entityManager.GetComponentData<HealthBarFill>(barEntity).Value, 1e-5f);
        }

        [Test]
        public void HealedToFull_DestroysBar()
        {
            Entity unitEntity = CreateUnit(60, false, float3.zero);
            UpdateFrames(3);
            SetHealth(unitEntity, 100);
            UpdateFrames(2);
            Assert.AreEqual(0, barQuery.CalculateEntityCount());
        }

        [Test]
        public void Dead_DestroysBar()
        {
            Entity unitEntity = CreateUnit(60, false, float3.zero);
            UpdateFrames(3);
            entityManager.SetComponentEnabled<Dead>(unitEntity, true);
            UpdateFrames(2);
            Assert.AreEqual(0, barQuery.CalculateEntityCount());
        }

        [Test]
        public void UnitDestroyed_DestroysBar()
        {
            Entity unitEntity = CreateUnit(60, false, float3.zero);
            UpdateFrames(3);
            entityManager.DestroyEntity(unitEntity);
            UpdateFrames(2);
            Assert.AreEqual(0, barQuery.CalculateEntityCount());
        }

        [Test]
        public void SelectedAtFullHealth_ShowsOneFullBar()
        {
            Entity unitEntity = CreateUnit(100, true, float3.zero);
            entityManager.SetComponentEnabled<Selected>(unitEntity, true);
            UpdateFrames(4);
            Entity barEntity = GetOnlyBar();
            Assert.AreEqual(1f, entityManager.GetComponentData<HealthBarFill>(barEntity).Value, 1e-5f);
        }

        [Test]
        public void Bar_SitsAboveUnit()
        {
            float3 unitPosition = new float3(4f, 0.5f, -3f);
            CreateUnit(60, false, unitPosition);
            UpdateFrames(3);
            Entity barEntity = GetOnlyBar();
            float3 expectedPosition = unitPosition + new float3(0f, HeightAboveUnit, 0f);
            float3 actualPosition = entityManager.GetComponentData<LocalTransform>(barEntity).Position;
            Assert.AreEqual(0f, math.distance(expectedPosition, actualPosition), 1e-4f);
        }
    }
}
