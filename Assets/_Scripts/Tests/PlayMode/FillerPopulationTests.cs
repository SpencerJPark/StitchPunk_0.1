using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class FillerPopulationTests
    {
        private const int DistrictId = 3;
        private const byte RoleIndex = 1;

        private World testWorld;
        private EntityManager entityManager;
        private Entity districtEntity;
        private Entity doorEntity;
        private BlobAssetReference<CitizenRoleLibraryBlob> roleLibraryBlob;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("FillerPopulationTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0d;

            entityManager.CreateSingleton(new SimulationTierSettings { puppetRadiusMetres = 90f });

            Entity playerEntity = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            entityManager.SetComponentData(playerEntity, LocalTransform.FromPosition(float3.zero));

            districtEntity = entityManager.CreateEntity(typeof(District));
            entityManager.SetComponentData(districtEntity, new District { districtId = DistrictId });
            DynamicBuffer<DistrictRoleQuota> quotas = entityManager.AddBuffer<DistrictRoleQuota>(districtEntity);
            quotas.Add(new DistrictRoleQuota { roleIndex = RoleIndex, authoredCount = 10, wantedCount = 10 });

            doorEntity = CreateDoor(new float3(20f, 0f, 0f));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
            if (roleLibraryBlob.IsCreated)
            {
                roleLibraryBlob.Dispose();
            }
        }

        [Test]
        public void ShortOfQuota_OpensDoorWithPerDoorCap_AndWritesLiveCount()
        {
            AddLivingFillers(4);

            RunOnePass();

            UnitSpawner spawner = entityManager.GetComponentData<UnitSpawner>(doorEntity);
            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
            Assert.AreEqual(3, spawner.spawnCount);
            Assert.AreEqual(DistrictId, spawner.districtId);
            Assert.AreEqual(0, spawner.populationSlotKey);
            Assert.AreEqual(4, entityManager.GetBuffer<DistrictRoleQuota>(districtEntity)[0].liveCount);
        }

        [Test]
        public void AtQuota_DoorStaysClosed()
        {
            AddLivingFillers(10);

            RunOnePass();

            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
        }

        [Test]
        public void DeadAndZombifiedFillers_DoNotCount()
        {
            AddLivingFillers(9);
            Entity deadFiller = AddLivingFillers(1);
            entityManager.SetComponentEnabled<Dead>(deadFiller, true);
            Entity zombifiedFiller = AddLivingFillers(1);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(zombifiedFiller, true);

            RunOnePass();

            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
            Assert.AreEqual(1, entityManager.GetComponentData<UnitSpawner>(doorEntity).spawnCount);
        }

        [Test]
        public void RoleAsleep_WantsNothing_ThenWantsAuthoredCountAgainWhenAwake()
        {
            CreateRoleLibraryAndClock(0.95f, out Entity clockEntity);

            RunOnePass();

            Assert.AreEqual(0, entityManager.GetBuffer<DistrictRoleQuota>(districtEntity)[0].wantedCount);
            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));

            entityManager.SetComponentData(clockEntity, new WorldClock { timeOfDay01 = 0.5f });
            RunOnePass();

            Assert.AreEqual(10, entityManager.GetBuffer<DistrictRoleQuota>(districtEntity)[0].wantedCount);
        }

        [Test]
        public void DoorBeyondPuppetRadius_IsNotOpened()
        {
            entityManager.DestroyEntity(doorEntity);
            doorEntity = CreateDoor(new float3(300f, 0f, 0f));

            RunOnePass();

            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
        }

        private Entity CreateDoor(float3 position)
        {
            Entity door = entityManager.CreateEntity(typeof(PopulationDoor), typeof(LocalTransform), typeof(UnitSpawner));
            entityManager.SetComponentData(door, new PopulationDoor { districtId = DistrictId });
            entityManager.SetComponentData(door, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(door, new UnitSpawner { unitType = UnitType.MaleCitizen });
            entityManager.SetComponentEnabled<UnitSpawner>(door, false);
            return door;
        }

        private Entity AddLivingFillers(int count)
        {
            Entity lastFiller = Entity.Null;
            for (int fillerIndex = 0; fillerIndex < count; fillerIndex++)
            {
                lastFiller = entityManager.CreateEntity(typeof(Citizen), typeof(Dead), typeof(PlayerUnitBrain));
                entityManager.SetComponentData(lastFiller, new Citizen { kind = PopulationKind.Filler, roleIndex = RoleIndex, districtId = DistrictId });
                entityManager.SetComponentEnabled<Dead>(lastFiller, false);
                entityManager.SetComponentEnabled<PlayerUnitBrain>(lastFiller, false);
            }
            return lastFiller;
        }

        private void CreateRoleLibraryAndClock(float timeOfDay01, out Entity clockEntity)
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref CitizenRoleLibraryBlob root = ref builder.ConstructRoot<CitizenRoleLibraryBlob>();
            BlobBuilderArray<CitizenRoleBlob> roles = builder.Allocate(ref root.roles, 2);
            builder.Allocate(ref roles[0].schedule, 0);
            BlobBuilderArray<ScheduleEntryBlob> schedule = builder.Allocate(ref roles[1].schedule, 2);
            schedule[0] = new ScheduleEntryBlob { startTimeOfDay01 = 0.25f, block = ScheduleBlock.Work };
            schedule[1] = new ScheduleEntryBlob { startTimeOfDay01 = 0.9f, block = ScheduleBlock.Sleep };
            roleLibraryBlob = builder.CreateBlobAssetReference<CitizenRoleLibraryBlob>(Allocator.Persistent);
            builder.Dispose();

            entityManager.CreateSingleton(new CitizenRoleLibrary { library = roleLibraryBlob });
            clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { timeOfDay01 = timeOfDay01 });
        }

        private void RunOnePass()
        {
            elapsedSeconds += 1.1d;
            testWorld.SetTime(new TimeData(elapsedSeconds, 1.1f));
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<FillerPopulationSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
