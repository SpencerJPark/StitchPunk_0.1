using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class IndoorsSystemTests
    {
        private const int DoorSpotId = 700;
        private const double StartWorldSeconds = 1000.0;

        private World testWorld;
        private EntityManager entityManager;
        private BlobAssetReference<CitizenRoleLibraryBlob> roleLibraryBlob;
        private NativeHashMap<int, Entity> spotEntityById;
        private Entity clockEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("IndoorsSystemTests");
            entityManager = testWorld.EntityManager;

            clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            SetClock(0.95f, StartWorldSeconds);

            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref CitizenRoleLibraryBlob root = ref blobBuilder.ConstructRoot<CitizenRoleLibraryBlob>();
            BlobBuilderArray<CitizenRoleBlob> roles = blobBuilder.Allocate(ref root.roles, 1);
            BlobBuilderArray<ScheduleEntryBlob> schedule = blobBuilder.Allocate(ref roles[0].schedule, 2);
            schedule[0] = new ScheduleEntryBlob { startTimeOfDay01 = 0.25f, block = ScheduleBlock.Work };
            schedule[1] = new ScheduleEntryBlob { startTimeOfDay01 = 0.9f, block = ScheduleBlock.Sleep };
            roleLibraryBlob = blobBuilder.CreateBlobAssetReference<CitizenRoleLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            entityManager.CreateSingleton(new CitizenRoleLibrary { library = roleLibraryBlob });

            Entity doorEntity = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(doorEntity, LocalTransform.FromPosition(new float3(10f, 0f, 10f)));
            spotEntityById = new NativeHashMap<int, Entity>(4, Allocator.Persistent);
            spotEntityById[DoorSpotId] = doorEntity;
            entityManager.CreateSingleton(new InteractionSpotRegistry { spotEntityById = spotEntityById });
        }

        [TearDown]
        public void TearDown()
        {
            if (roleLibraryBlob.IsCreated) roleLibraryBlob.Dispose();
            if (spotEntityById.IsCreated) spotEntityById.Dispose();
            testWorld.Dispose();
        }

        [Test]
        public void SleepBlock_AtOwnDoor_GoesIndoors()
        {
            Entity unit = CreateUnit(PopulationKind.Hero, new float3(10f, 0f, 10f), out Entity renderChild);

            UpdateSystem();

            Assert.IsTrue(entityManager.IsComponentEnabled<Indoors>(unit));
            double expectedUntil = StartWorldSeconds + (0.25 + 1.0 - 0.95) * 240.0;
            Assert.AreEqual(expectedUntil, entityManager.GetComponentData<Indoors>(unit).untilWorldSeconds, 0.01);
            Assert.IsFalse(entityManager.IsComponentEnabled<MaterialMeshInfo>(renderChild));
            Assert.IsFalse(entityManager.IsComponentEnabled<UtilityBrain>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<CrowdAgent>(unit));
        }

        [Test]
        public void FarFromDoor_Filler_OrWorkBlock_StaysOutside()
        {
            Entity farUnit = CreateUnit(PopulationKind.Hero, new float3(30f, 0f, 10f), out Entity farChild);
            Entity fillerUnit = CreateUnit(PopulationKind.Filler, new float3(10f, 0f, 10f), out Entity fillerChild);

            UpdateSystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<Indoors>(farUnit));
            Assert.IsTrue(entityManager.IsComponentEnabled<MaterialMeshInfo>(farChild));
            Assert.IsFalse(entityManager.IsComponentEnabled<Indoors>(fillerUnit));
            Assert.IsTrue(entityManager.IsComponentEnabled<MaterialMeshInfo>(fillerChild));

            SetClock(0.5f, StartWorldSeconds);
            Entity workUnit = CreateUnit(PopulationKind.Hero, new float3(10f, 0f, 10f), out Entity workChild);

            UpdateSystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<Indoors>(workUnit));
            Assert.IsTrue(entityManager.IsComponentEnabled<MaterialMeshInfo>(workChild));
        }

        [Test]
        public void IndoorsUnit_StepsOut_WhenItsTimeIsUp()
        {
            Entity unit = CreateUnit(PopulationKind.Hero, new float3(10f, 0f, 10f), out Entity renderChild);
            UpdateSystem();
            Assert.IsTrue(entityManager.IsComponentEnabled<Indoors>(unit));

            double untilWorldSeconds = entityManager.GetComponentData<Indoors>(unit).untilWorldSeconds;
            SetClock(0.26f, untilWorldSeconds + 1.0);
            UpdateSystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<Indoors>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<MaterialMeshInfo>(renderChild));
            Assert.IsTrue(entityManager.IsComponentEnabled<CrowdAgent>(unit));
            Assert.AreEqual(SimulationTier.Crowd, entityManager.GetComponentData<UnitSimulationTier>(unit).current);
        }

        [Test]
        public void IndoorsUnit_StepsOut_WhenHit()
        {
            Entity unit = CreateUnit(PopulationKind.Hero, new float3(10f, 0f, 10f), out Entity renderChild);
            UpdateSystem();
            Assert.IsTrue(entityManager.IsComponentEnabled<Indoors>(unit));

            entityManager.SetComponentEnabled<TierPromotionRequest>(unit, true);
            UpdateSystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<Indoors>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<MaterialMeshInfo>(renderChild));
        }

        private void SetClock(float timeOfDay01, double totalWorldSeconds)
        {
            entityManager.SetComponentData(clockEntity, new WorldClock
            {
                timeOfDay01 = timeOfDay01,
                secondsPerDay = 240f,
                totalWorldSeconds = totalWorldSeconds,
            });
        }

        private void UpdateSystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<IndoorsSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private Entity CreateUnit(PopulationKind kind, float3 position, out Entity renderChild)
        {
            Entity unit = entityManager.CreateEntity(
                typeof(Citizen), typeof(Resident), typeof(LocalTransform), typeof(UnitSimulationTier),
                typeof(Indoors), typeof(UtilityBrain), typeof(CrowdAgent), typeof(TierPromotionRequest),
                typeof(Dead), typeof(PlayerUnitBrain), typeof(CutsceneActor), typeof(LinkedEntityGroup));
            entityManager.SetComponentData(unit, new Citizen { kind = kind, roleIndex = 0 });
            entityManager.SetComponentData(unit, new Resident { homeSpotId = DoorSpotId });
            entityManager.SetComponentData(unit, LocalTransform.FromPosition(position));
            entityManager.SetComponentEnabled<Indoors>(unit, false);
            entityManager.SetComponentEnabled<UtilityBrain>(unit, true);
            entityManager.SetComponentEnabled<CrowdAgent>(unit, false);
            entityManager.SetComponentEnabled<TierPromotionRequest>(unit, false);
            entityManager.SetComponentEnabled<Dead>(unit, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(unit, false);
            entityManager.SetComponentEnabled<CutsceneActor>(unit, false);

            renderChild = entityManager.CreateEntity(typeof(MaterialMeshInfo));
            DynamicBuffer<LinkedEntityGroup> linkedEntities = entityManager.GetBuffer<LinkedEntityGroup>(unit);
            linkedEntities.Add(new LinkedEntityGroup { Value = unit });
            linkedEntities.Add(new LinkedEntityGroup { Value = renderChild });
            return unit;
        }
    }
}
