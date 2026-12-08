using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CrowdActivityTests
    {
        private const float DeltaSeconds = 0.1f;

        private World testWorld;
        private EntityManager entityManager;
        private SpatialHashRegistry registry;
        private double elapsedSeconds;
        private float3 waypointAPosition;
        private float3 waypointBPosition;
        private float3 waypointCPosition;

        [SetUp]
        public void SetUp()
        {
            testWorld     = new World("CrowdActivityTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0.0;

            entityManager.CreateSingleton(new SimulationTierSettings { crowdDecisionIntervalSeconds = 1f });

            registry = new SpatialHashRegistry
            {
                waypointCells    = new NativeParallelMultiHashMap<int2, Entity>(16, Allocator.Persistent),
                interactionCells = new NativeParallelMultiHashMap<SpatialInteractionKey, Entity>(16, Allocator.Persistent),
                itemCells        = new NativeParallelMultiHashMap<int2, Entity>(16, Allocator.Persistent),
            };
            entityManager.CreateSingleton(registry);

            waypointAPosition = new float3(0f, 0f, 0f);
            waypointBPosition = new float3(15f, 0f, 0f);
            waypointCPosition = new float3(-10f, 0f, 12f);
            AddWaypoint(waypointAPosition);
            AddWaypoint(waypointBPosition);
            AddWaypoint(waypointCPosition);
        }

        [TearDown]
        public void TearDown()
        {
            registry.waypointCells.Dispose();
            registry.interactionCells.Dispose();
            registry.itemCells.Dispose();
            testWorld.Dispose();
        }

        [Test]
        public void StandingUnitNeverAsksForAPath()
        {
            Entity unit = CreateUnit(new float3(20f, 0f, 0f), CrowdActivity.StandStill, 1000f, float3.zero);

            int requestCount = 0;
            for (int updateIndex = 0; updateIndex < 100; updateIndex++)
                requestCount += UpdateAndPlayRouter(unit, out float3 unusedTarget) ? 1 : 0;

            Assert.AreEqual(0, requestCount);
        }

        [Test]
        public void WalkingUnitAsksOncePerLegAndPicksANewWaypointAfterArriving()
        {
            Entity unit = CreateUnit(new float3(20f, 0f, 0f), CrowdActivity.WalkToDestination, 60f, waypointAPosition);

            int requestCount = 0;
            for (int updateIndex = 0; updateIndex < 100; updateIndex++)
            {
                if (UpdateAndPlayRouter(unit, out float3 requestedTarget))
                {
                    requestCount++;
                    Assert.AreEqual(waypointAPosition, requestedTarget);
                }
            }
            Assert.AreEqual(1, requestCount);

            entityManager.SetComponentData(unit, LocalTransform.FromPosition(waypointAPosition));

            int secondLegRequestCount = 0;
            for (int updateIndex = 0; updateIndex < 100 && secondLegRequestCount == 0; updateIndex++)
            {
                if (UpdateAndPlayRouter(unit, out float3 requestedTarget))
                {
                    secondLegRequestCount++;
                    Assert.AreNotEqual(waypointAPosition, requestedTarget);
                    Assert.AreEqual(requestedTarget, entityManager.GetComponentData<CrowdAgent>(unit).destination);
                }
            }
            Assert.AreEqual(1, secondLegRequestCount);
        }

        private void AddWaypoint(float3 position)
        {
            Entity waypoint = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(waypoint, LocalTransform.FromPosition(position));
            registry.waypointCells.Add(InteractionSpatialHashSystem.GetCell(position), waypoint);
        }

        private Entity CreateUnit(float3 position, CrowdActivity activity, float secondsUntilNextDecision, float3 destination)
        {
            Entity unit = entityManager.CreateEntity(typeof(LocalTransform), typeof(CrowdAgent), typeof(PathRequest));
            entityManager.SetComponentData(unit, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(unit, new CrowdAgent
            {
                activity                 = activity,
                destination              = destination,
                secondsUntilNextDecision = secondsUntilNextDecision,
            });
            entityManager.SetComponentEnabled<PathRequest>(unit, false);
            return unit;
        }

        private bool UpdateAndPlayRouter(Entity unit, out float3 requestedTarget)
        {
            elapsedSeconds += DeltaSeconds;
            testWorld.SetTime(new TimeData(elapsedSeconds, DeltaSeconds));
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<CrowdActivitySystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            requestedTarget = float3.zero;
            if (!entityManager.IsComponentEnabled<PathRequest>(unit)) return false;

            requestedTarget = entityManager.GetComponentData<PathRequest>(unit).targetPosition;
            entityManager.SetComponentEnabled<PathRequest>(unit, false);
            return true;
        }
    }
}
