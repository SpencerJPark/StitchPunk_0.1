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
        private BlobAssetReference<CitizenRoleLibraryBlob> roleLibraryBlob;
        private NativeHashMap<int, Entity> spotEntityById;
        private Entity clockEntity;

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
            if (roleLibraryBlob.IsCreated) roleLibraryBlob.Dispose();
            if (spotEntityById.IsCreated) spotEntityById.Dispose();
            if (registry.scheduleSpotCells.IsCreated) registry.scheduleSpotCells.Dispose();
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

        [Test]
        public void HeroWalksToItsWorkSpotStaysWhileWorkLastsAndLeavesWhenSleepStarts()
        {
            CreateScheduleSingletons(0.5f);
            float3 workSpotPosition = new float3(20f, 0f, 0f);
            AddScheduleSpot(500, ScheduleBlock.Work, true, workSpotPosition);
            Entity unit = CreateUnit(float3.zero, CrowdActivity.StandStill, 0f, float3.zero);
            entityManager.SetComponentData(unit, new Citizen { kind = PopulationKind.Hero, roleIndex = 0 });
            entityManager.SetComponentData(unit, new Resident { workSpotId = 500 });

            int requestCount = 0;
            for (int updateIndex = 0; updateIndex < 100; updateIndex++)
            {
                if (UpdateAndPlayRouter(unit, out float3 requestedTarget))
                {
                    requestCount++;
                    Assert.AreEqual(workSpotPosition, requestedTarget);
                }
            }
            Assert.AreEqual(1, requestCount);

            entityManager.SetComponentData(unit, LocalTransform.FromPosition(workSpotPosition));
            for (int updateIndex = 0; updateIndex < 5; updateIndex++) UpdateAndPlayRouter(unit, out float3 unusedTarget);
            Assert.AreEqual(CrowdActivity.StandAtSpot, entityManager.GetComponentData<CrowdAgent>(unit).activity);
            Assert.AreEqual(500, entityManager.GetComponentData<CrowdAgent>(unit).spotId);

            for (int updateIndex = 0; updateIndex < 100; updateIndex++)
            {
                UpdateAndPlayRouter(unit, out float3 unusedTarget);
                Assert.AreEqual(CrowdActivity.StandAtSpot, entityManager.GetComponentData<CrowdAgent>(unit).activity);
            }

            entityManager.SetComponentData(clockEntity, new WorldClock { timeOfDay01 = 0.95f });
            bool hasLeft = false;
            for (int updateIndex = 0; updateIndex < 100 && !hasLeft; updateIndex++)
            {
                UpdateAndPlayRouter(unit, out float3 unusedTarget);
                hasLeft = entityManager.GetComponentData<CrowdAgent>(unit).activity != CrowdActivity.StandAtSpot;
            }
            Assert.IsTrue(hasLeft);
        }

        [Test]
        public void FillerPrefersANearbyScheduledSpotOverAWaypoint()
        {
            CreateScheduleSingletons(0.5f);
            float3 firstSpotPosition  = new float3(6f, 0f, 0f);
            float3 secondSpotPosition = new float3(-4f, 0f, 4f);
            AddScheduleSpot(701, ScheduleBlock.Work, false, firstSpotPosition);
            AddScheduleSpot(702, ScheduleBlock.Work, false, secondSpotPosition);
            Entity unit = CreateUnit(new float3(2f, 0f, 2f), CrowdActivity.StandStill, 0f, float3.zero);
            entityManager.SetComponentData(unit, new Citizen { kind = PopulationKind.Filler, roleIndex = 0 });

            UpdateAndPlayRouter(unit, out float3 unusedTarget);
            CrowdAgent crowdAgent = entityManager.GetComponentData<CrowdAgent>(unit);
            Assert.AreEqual(CrowdActivity.WalkToDestination, crowdAgent.activity);
            bool aimsAtFirst  = crowdAgent.spotId == 701 && crowdAgent.destination.Equals(firstSpotPosition);
            bool aimsAtSecond = crowdAgent.spotId == 702 && crowdAgent.destination.Equals(secondSpotPosition);
            Assert.IsTrue(aimsAtFirst || aimsAtSecond);
        }

        [Test]
        public void ShepherdSendsItsLegToTheHordeInsteadOfPathingAlone()
        {
            Entity horde = entityManager.CreateEntity(typeof(Horde));
            Entity shepherd = CreateHordeMemberUnit(new float3(20f, 0f, 0f), CrowdActivity.WalkToDestination, 60f, waypointAPosition, horde, 1, true);

            int requestCount = 0;
            for (int updateIndex = 0; updateIndex < 100; updateIndex++)
                requestCount += UpdateAndPlayRouter(shepherd, out float3 unusedTarget) ? 1 : 0;

            Assert.AreEqual(0, requestCount);
            Horde hordeData = entityManager.GetComponentData<Horde>(horde);
            Assert.AreEqual(waypointAPosition, hordeData.targetPosition);
            Assert.IsTrue(hordeData.needsPathUpdate);
        }

        [Test]
        public void FollowerNeverPathsOrDecidesAndLeavesTheHordeTargetAlone()
        {
            float3 sentinelTarget = new float3(77f, 0f, 88f);
            Entity horde = entityManager.CreateEntity(typeof(Horde));
            entityManager.SetComponentData(horde, new Horde { targetPosition = sentinelTarget });
            Entity follower = CreateHordeMemberUnit(new float3(5f, 0f, 0f), CrowdActivity.StandStill, 0f, float3.zero, horde, 0, true);

            int requestCount = 0;
            for (int updateIndex = 0; updateIndex < 100; updateIndex++)
                requestCount += UpdateAndPlayRouter(follower, out float3 unusedTarget) ? 1 : 0;

            Assert.AreEqual(0, requestCount);
            Assert.AreEqual(CrowdActivity.FollowShepherd, entityManager.GetComponentData<CrowdAgent>(follower).activity);
            Horde hordeData = entityManager.GetComponentData<Horde>(horde);
            Assert.AreEqual(sentinelTarget, hordeData.targetPosition);
            Assert.IsFalse(hordeData.needsPathUpdate);
        }

        [Test]
        public void UnitWithDisabledHordeMembershipPathsLikeAnOrdinaryCrowdUnit()
        {
            Entity horde = entityManager.CreateEntity(typeof(Horde));
            Entity unit = CreateHordeMemberUnit(new float3(20f, 0f, 0f), CrowdActivity.WalkToDestination, 60f, waypointAPosition, horde, 1, false);

            int requestCount = 0;
            for (int updateIndex = 0; updateIndex < 100; updateIndex++)
                requestCount += UpdateAndPlayRouter(unit, out float3 unusedTarget) ? 1 : 0;

            Assert.AreEqual(1, requestCount);
            Assert.IsFalse(entityManager.GetComponentData<Horde>(horde).needsPathUpdate);
        }

        private Entity CreateHordeMemberUnit(float3 position, CrowdActivity activity, float secondsUntilNextDecision, float3 destination,
            Entity hordeEntity, int priority, bool membershipEnabled)
        {
            Entity unit = CreateUnit(position, activity, secondsUntilNextDecision, destination);
            entityManager.AddComponentData(unit, new HordeMembership { hordeEntity = hordeEntity, priority = priority });
            entityManager.SetComponentEnabled<HordeMembership>(unit, membershipEnabled);
            return unit;
        }

        private void CreateScheduleSingletons(float timeOfDay01)
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref CitizenRoleLibraryBlob root = ref builder.ConstructRoot<CitizenRoleLibraryBlob>();
            BlobBuilderArray<CitizenRoleBlob> roles = builder.Allocate(ref root.roles, 1);
            BlobBuilderArray<ScheduleEntryBlob> schedule = builder.Allocate(ref roles[0].schedule, 2);
            schedule[0] = new ScheduleEntryBlob { startTimeOfDay01 = 0.25f, block = ScheduleBlock.Work };
            schedule[1] = new ScheduleEntryBlob { startTimeOfDay01 = 0.9f, block = ScheduleBlock.Sleep };
            roleLibraryBlob = builder.CreateBlobAssetReference<CitizenRoleLibraryBlob>(Allocator.Persistent);
            builder.Dispose();

            entityManager.CreateSingleton(new CitizenRoleLibrary { library = roleLibraryBlob });
            clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { timeOfDay01 = timeOfDay01 });

            spotEntityById = new NativeHashMap<int, Entity>(16, Allocator.Persistent);
            entityManager.CreateSingleton(new InteractionSpotRegistry { spotEntityById = spotEntityById });

            registry.scheduleSpotCells = new NativeParallelMultiHashMap<SpatialScheduleKey, Entity>(16, Allocator.Persistent);
            EntityQuery registryQuery = entityManager.CreateEntityQuery(typeof(SpatialHashRegistry));
            registryQuery.SetSingleton(registry);
        }

        private void AddScheduleSpot(int spotId, ScheduleBlock block, bool isLongStay, float3 position)
        {
            Entity spot = entityManager.CreateEntity(typeof(LocalTransform), typeof(InteractionSpot));
            entityManager.SetComponentData(spot, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(spot, new InteractionSpot { spotId = spotId, scheduleBlock = block, isLongStay = isLongStay });
            spotEntityById.Add(spotId, spot);
            registry.scheduleSpotCells.Add(new SpatialScheduleKey(InteractionSpatialHashSystem.GetCell(position), block), spot);
        }

        private void AddWaypoint(float3 position)
        {
            Entity waypoint = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(waypoint, LocalTransform.FromPosition(position));
            registry.waypointCells.Add(InteractionSpatialHashSystem.GetCell(position), waypoint);
        }

        private Entity CreateUnit(float3 position, CrowdActivity activity, float secondsUntilNextDecision, float3 destination)
        {
            Entity unit = entityManager.CreateEntity(typeof(LocalTransform), typeof(CrowdAgent), typeof(PathRequest), typeof(Citizen), typeof(Resident));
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
