using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class ScheduleAwarenessTests
    {
        private const int WorkSpotId = 500;

        private World testWorld;
        private BlobAssetReference<CitizenRoleLibraryBlob> roleLibraryBlob;
        private BlobAssetReference<InteractionLibraryBlob> interactionLibraryBlob;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
        private NativeHashMap<int, Entity> spotEntityById;
        private SpatialHashRegistry spatialHashRegistry;
        private NativeParallelMultiHashMap<Entity, Entity> occupantsByTarget;
        private Entity workSpot;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("ScheduleAwarenessTests");
            EntityManager entityManager = testWorld.EntityManager;

            roleLibraryBlob = BuildRoleLibraryBlob();
            interactionLibraryBlob = BuildInteractionLibraryBlob();
            brainLibraryBlob = BuildBrainLibraryBlob();

            Entity roleLibraryEntity = entityManager.CreateEntity(typeof(CitizenRoleLibrary));
            entityManager.SetComponentData(roleLibraryEntity, new CitizenRoleLibrary { library = roleLibraryBlob });
            Entity interactionLibraryEntity = entityManager.CreateEntity(typeof(InteractionLibrary));
            entityManager.SetComponentData(interactionLibraryEntity, new InteractionLibrary { library = interactionLibraryBlob });
            Entity brainLibraryEntity = entityManager.CreateEntity(typeof(BrainLibrary));
            entityManager.SetComponentData(brainLibraryEntity, new BrainLibrary { blob = brainLibraryBlob });

            entityManager.CreateEntity(typeof(WorldClock));

            workSpot = entityManager.CreateEntity(typeof(LocalTransform), typeof(Interaction));
            entityManager.SetComponentData(workSpot, LocalTransform.Identity);
            entityManager.SetComponentData(workSpot, new Interaction { action = ActionType.WorkAtPost });

            spotEntityById = new NativeHashMap<int, Entity>(4, Allocator.Persistent);
            spotEntityById[WorkSpotId] = workSpot;
            Entity spotRegistryEntity = entityManager.CreateEntity(typeof(InteractionSpotRegistry));
            entityManager.SetComponentData(spotRegistryEntity, new InteractionSpotRegistry { spotEntityById = spotEntityById });

            spatialHashRegistry = new SpatialHashRegistry
            {
                waypointCells = new NativeParallelMultiHashMap<Unity.Mathematics.int2, Entity>(4, Allocator.Persistent),
                interactionCells = new NativeParallelMultiHashMap<SpatialInteractionKey, Entity>(4, Allocator.Persistent),
                itemCells = new NativeParallelMultiHashMap<Unity.Mathematics.int2, Entity>(4, Allocator.Persistent),
                scheduleSpotCells = new NativeParallelMultiHashMap<SpatialScheduleKey, Entity>(4, Allocator.Persistent),
            };
            Entity spatialHashEntity = entityManager.CreateEntity(typeof(SpatialHashRegistry));
            entityManager.SetComponentData(spatialHashEntity, spatialHashRegistry);

            occupantsByTarget = new NativeParallelMultiHashMap<Entity, Entity>(4, Allocator.Persistent);
            Entity occupancyEntity = entityManager.CreateEntity(typeof(TargetOccupancy));
            entityManager.SetComponentData(occupancyEntity, new TargetOccupancy { occupantsByTarget = occupantsByTarget });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;

            if (roleLibraryBlob.IsCreated) roleLibraryBlob.Dispose();
            if (interactionLibraryBlob.IsCreated) interactionLibraryBlob.Dispose();
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
            if (spotEntityById.IsCreated) spotEntityById.Dispose();
            if (occupantsByTarget.IsCreated) occupantsByTarget.Dispose();
            if (spatialHashRegistry.waypointCells.IsCreated) spatialHashRegistry.waypointCells.Dispose();
            if (spatialHashRegistry.interactionCells.IsCreated) spatialHashRegistry.interactionCells.Dispose();
            if (spatialHashRegistry.itemCells.IsCreated) spatialHashRegistry.itemCells.Dispose();
            if (spatialHashRegistry.scheduleSpotCells.IsCreated) spatialHashRegistry.scheduleSpotCells.Dispose();
        }

        [Test]
        public void HeroInWorkBlock_IsOfferedItsWorkSpotAtAmbientPriority()
        {
            Entity hero = CreateHero(UnitType.MaleCitizen);
            RunSystemAtTimeOfDay(0.5f);

            DynamicBuffer<UtilityActions> options = testWorld.EntityManager.GetBuffer<UtilityActions>(hero);
            Assert.AreEqual(1, options.Length);
            Assert.AreEqual(workSpot, options[0].targetEntity);
            Assert.AreEqual(AIPriorityTier.Ambient, options[0].priority);
            Assert.GreaterOrEqual(options[0].actionDefIndex, 0);
        }

        [Test]
        public void HeroInSleepBlockWithNoHomeSpot_IsOfferedNothing()
        {
            Entity hero = CreateHero(UnitType.MaleCitizen);
            RunSystemAtTimeOfDay(0.95f);

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<UtilityActions>(hero).Length);
        }

        [Test]
        public void HeroWhoseBrainLacksTheSpotsAction_IsOfferedNothing()
        {
            Entity hero = CreateHero(UnitType.MaleRotter);
            RunSystemAtTimeOfDay(0.5f);

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<UtilityActions>(hero).Length);
        }

        private void RunSystemAtTimeOfDay(float timeOfDay01)
        {
            EntityManager entityManager = testWorld.EntityManager;
            EntityQuery clockQuery = entityManager.CreateEntityQuery(typeof(WorldClock));
            clockQuery.SetSingleton(new WorldClock { timeOfDay01 = timeOfDay01 });

            SystemHandle systemHandle = testWorld.GetOrCreateSystem<ScheduleAwarenessSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private Entity CreateHero(UnitType unitType)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity hero = entityManager.CreateEntity(
                typeof(UtilityBrain), typeof(ActionRequest), typeof(CutsceneActor),
                typeof(Citizen), typeof(Resident), typeof(LocalTransform), typeof(UtilityActions));
            entityManager.SetComponentData(hero, new UtilityBrain { unitType = unitType });
            entityManager.SetComponentEnabled<CutsceneActor>(hero, false);
            entityManager.SetComponentData(hero, new Citizen { kind = PopulationKind.Hero, roleIndex = 0 });
            entityManager.SetComponentData(hero, new Resident { workSpotId = WorkSpotId });
            entityManager.SetComponentData(hero, LocalTransform.Identity);
            return hero;
        }

        private static BlobAssetReference<CitizenRoleLibraryBlob> BuildRoleLibraryBlob()
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref CitizenRoleLibraryBlob root = ref blobBuilder.ConstructRoot<CitizenRoleLibraryBlob>();
            BlobBuilderArray<CitizenRoleBlob> roles = blobBuilder.Allocate(ref root.roles, 1);
            roles[0].isHeroRole = true;
            BlobBuilderArray<ScheduleEntryBlob> schedule = blobBuilder.Allocate(ref roles[0].schedule, 2);
            schedule[0] = new ScheduleEntryBlob { startTimeOfDay01 = 0.25f, block = ScheduleBlock.Work };
            schedule[1] = new ScheduleEntryBlob { startTimeOfDay01 = 0.9f, block = ScheduleBlock.Sleep };
            BlobAssetReference<CitizenRoleLibraryBlob> createdBlob = blobBuilder.CreateBlobAssetReference<CitizenRoleLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            return createdBlob;
        }

        private static BlobAssetReference<InteractionLibraryBlob> BuildInteractionLibraryBlob()
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref InteractionLibraryBlob root = ref blobBuilder.ConstructRoot<InteractionLibraryBlob>();
            BlobBuilderArray<InteractionBlob> interactions = blobBuilder.Allocate(ref root.interactions, (int)ActionType.RestAtCampfire + 1);
            for (int index = 0; index < interactions.Length; index++)
            {
                blobBuilder.Allocate(ref interactions[index].allowedFactions, 0);
            }
            interactions[(int)ActionType.WorkAtPost].actionType = ActionType.WorkAtPost;
            interactions[(int)ActionType.WorkAtPost].maxOccupants = 1;
            BlobAssetReference<InteractionLibraryBlob> createdBlob = blobBuilder.CreateBlobAssetReference<InteractionLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            return createdBlob;
        }

        private static BlobAssetReference<BrainLibraryBlob> BuildBrainLibraryBlob()
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob root = ref blobBuilder.ConstructRoot<BrainLibraryBlob>();
            int brainCount = (int)UnitType.MobMember + 1;
            BlobBuilderArray<BrainBlob> brains = blobBuilder.Allocate(ref root.brains, brainCount);
            for (int index = 0; index < brainCount; index++)
            {
                brains[index].unitType = (UnitType)index;
                int actionCount = index == (int)UnitType.MaleCitizen ? 1 : 0;
                BlobBuilderArray<int> actionDefIndices = blobBuilder.Allocate(ref brains[index].actionDefIndices, actionCount);
                if (actionCount == 1)
                {
                    actionDefIndices[0] = 0;
                }
            }
            BlobBuilderArray<ActionDefBlob> actionDefs = blobBuilder.Allocate(ref root.actionDefs, 1);
            actionDefs[0].actionType = ActionType.WorkAtPost;
            blobBuilder.Allocate(ref actionDefs[0].considerations, 0);
            BlobAssetReference<BrainLibraryBlob> createdBlob = blobBuilder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            return createdBlob;
        }
    }
}
