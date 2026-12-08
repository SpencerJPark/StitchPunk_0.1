using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class FillerRecycleTests
    {
        private World testWorld;
        private EntityManager entityManager;
        private Entity cameraEntity;
        private Entity doorSpot;
        private Entity stallSpot;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("FillerRecycleTests");
            entityManager = testWorld.EntityManager;

            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings
            {
                puppetRadiusMetres = 90f,
                fillerRecycleDelaySeconds = 20f,
            });
            cameraEntity = entityManager.CreateEntity(typeof(CameraView));
            entityManager.SetComponentData(cameraEntity, new CameraView { center = float3.zero, viewRadius = 30f });
            Entity playerEntity = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            entityManager.SetComponentData(playerEntity, LocalTransform.FromPosition(float3.zero));

            doorSpot = entityManager.CreateEntity(typeof(InteractionSpot));
            entityManager.SetComponentData(doorSpot, new InteractionSpot { hidesOccupant = true });
            stallSpot = entityManager.CreateEntity(typeof(InteractionSpot));
            entityManager.SetComponentData(stallSpot, new InteractionSpot { hidesOccupant = false });

            testWorld.GetOrCreateSystem<FillerRecycleSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
                testWorld.Dispose();
            testWorld = null;
        }

        private Entity AddUnit(PopulationKind kind, int districtId, float3 position, CrowdActivity activity, Entity spotEntity)
        {
            Entity unit = entityManager.CreateEntity(
                typeof(Citizen), typeof(LocalTransform), typeof(CrowdAgent), typeof(Despawn),
                typeof(Dead), typeof(PlayerUnitBrain), typeof(AbstractSimulation));
            entityManager.SetComponentData(unit, new Citizen { kind = kind, districtId = districtId });
            entityManager.SetComponentData(unit, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(unit, new CrowdAgent { activity = activity, spotEntity = spotEntity });
            entityManager.SetComponentEnabled<Despawn>(unit, false);
            entityManager.SetComponentEnabled<Dead>(unit, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(unit, false);
            entityManager.SetComponentEnabled<AbstractSimulation>(unit, false);
            return unit;
        }

        private Entity AddFillerAt(float3 position)
        {
            return AddUnit(PopulationKind.Filler, 1, position, CrowdActivity.StandAtSpot, stallSpot);
        }

        private void UpdateSeconds(int seconds)
        {
            for (int secondIndex = 0; secondIndex < seconds; secondIndex++)
            {
                testWorld.SetTime(new Unity.Core.TimeData(secondIndex + 1.0, 1f));
                testWorld.GetOrCreateSystem<FillerRecycleSystem>().Update(testWorld.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
            }
        }

        private void SetCameraCenter(float3 center)
        {
            entityManager.SetComponentData(cameraEntity, new CameraView { center = center, viewRadius = 30f });
        }

        [Test]
        public void FillerStandingAtDoor_IsRecycled_ButNotAtStall()
        {
            Entity atDoor = AddUnit(PopulationKind.Filler, 1, new float3(10f, 0f, 0f), CrowdActivity.StandAtSpot, doorSpot);
            Entity atStall = AddUnit(PopulationKind.Filler, 1, new float3(10f, 0f, 0f), CrowdActivity.StandAtSpot, stallSpot);

            UpdateSeconds(1);

            Assert.IsTrue(entityManager.IsComponentEnabled<Despawn>(atDoor));
            Assert.AreEqual(DespawnMode.ReturnToPool, entityManager.GetComponentData<Despawn>(atDoor).mode);
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(atStall));
        }

        private Entity AddThinkingFillerTargeting(float3 position, Entity targetSpot)
        {
            Entity unit = AddFillerAt(position);
            entityManager.SetComponentEnabled<CrowdAgent>(unit, false);
            entityManager.AddComponentData(unit, new StateMachine { targetEntity = targetSpot });
            return unit;
        }

        private void PlaceSpotAt(Entity spotEntity, float3 position)
        {
            entityManager.AddComponentData(spotEntity, new LocalToWorld { Value = float4x4.Translate(position) });
        }

        [Test]
        public void ThinkingFillerTargetingDoor_IsRecycledOnlyWithinDoorReach()
        {
            float3 doorPosition = new float3(10f, 0f, 0f);
            PlaceSpotAt(doorSpot, doorPosition);
            Entity nearDoor = AddThinkingFillerTargeting(doorPosition + new float3(1f, 0f, 0f), doorSpot);
            Entity farFromDoor = AddThinkingFillerTargeting(doorPosition + new float3(10f, 0f, 0f), doorSpot);

            UpdateSeconds(1);

            Assert.IsTrue(entityManager.IsComponentEnabled<Despawn>(nearDoor));
            Assert.AreEqual(DespawnMode.ReturnToPool, entityManager.GetComponentData<Despawn>(nearDoor).mode);
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(farFromDoor));
        }


        [Test]
        public void FillerFarOutOfSight_IsRecycledOnlyAfterTheDelay()
        {
            Entity filler = AddFillerAt(new float3(200f, 0f, 0f));

            UpdateSeconds(19);
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(filler));

            UpdateSeconds(2);
            Assert.IsTrue(entityManager.IsComponentEnabled<Despawn>(filler));
        }

        [Test]
        public void FillerThatComesBackIntoView_HasItsTimerReset()
        {
            Entity filler = AddFillerAt(new float3(200f, 0f, 0f));

            UpdateSeconds(10);
            SetCameraCenter(new float3(200f, 0f, 0f));
            UpdateSeconds(1);
            SetCameraCenter(float3.zero);
            UpdateSeconds(15);

            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(filler));
        }

        [Test]
        public void FillerInView_IsNeverRecycled()
        {
            Entity filler = AddFillerAt(new float3(10f, 0f, 0f));

            UpdateSeconds(60);

            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(filler));
        }

        [Test]
        public void HeroDeadMinionAndDistrictlessFillers_AreNeverRecycled()
        {
            float3 doorPosition = new float3(10f, 0f, 0f);
            Entity hero = AddUnit(PopulationKind.Hero, 1, doorPosition, CrowdActivity.StandAtSpot, doorSpot);
            Entity deadFiller = AddUnit(PopulationKind.Filler, 1, doorPosition, CrowdActivity.StandAtSpot, doorSpot);
            entityManager.SetComponentEnabled<Dead>(deadFiller, true);
            Entity minion = AddUnit(PopulationKind.Filler, 1, doorPosition, CrowdActivity.StandAtSpot, doorSpot);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minion, true);
            Entity districtless = AddUnit(PopulationKind.Filler, 0, doorPosition, CrowdActivity.StandAtSpot, doorSpot);

            UpdateSeconds(1);

            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(hero));
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(deadFiller));
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(minion));
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(districtless));
        }
    }
}
