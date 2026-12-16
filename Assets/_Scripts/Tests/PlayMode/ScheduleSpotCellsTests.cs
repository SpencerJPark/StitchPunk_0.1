using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class ScheduleSpotCellsTests
    {
        private World testWorld;
        private BlobAssetReference<InteractionLibraryBlob> libraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("ScheduleSpotCellsTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (libraryBlob.IsCreated)
            {
                libraryBlob.Dispose();
            }
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
        }

        [Test]
        public void ScheduledSpot_IsFoundUnderItsCellAndBlock_AndUnscheduledSpotAndHeldPostAreNot()
        {
            EntityManager entityManager = testWorld.EntityManager;

            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref InteractionLibraryBlob root = ref builder.ConstructRoot<InteractionLibraryBlob>();
            BlobBuilderArray<InteractionBlob> interactions = builder.Allocate(ref root.interactions, (int)ActionType.RestAtCampfire + 1);
            interactions[(int)ActionType.WorkAtPost].actionType = ActionType.WorkAtPost;
            interactions[(int)ActionType.WorkAtPost].scheduleBlock = ScheduleBlock.Work;
            libraryBlob = builder.CreateBlobAssetReference<InteractionLibraryBlob>(Allocator.Persistent);
            builder.Dispose();

            entityManager.CreateEntity(typeof(GameSceneTag));
            Entity libraryEntity = entityManager.CreateEntity(typeof(InteractionLibrary));
            entityManager.SetComponentData(libraryEntity, new InteractionLibrary { library = libraryBlob });

            float3 stallPosition = new float3(30f, 0f, 50f);
            Entity stall = entityManager.CreateEntity(typeof(LocalTransform), typeof(Interaction));
            entityManager.SetComponentData(stall, LocalTransform.FromPosition(stallPosition));
            entityManager.SetComponentData(stall, new Interaction { action = ActionType.WorkAtPost });

            Entity chair = entityManager.CreateEntity(typeof(LocalTransform), typeof(Interaction));
            entityManager.SetComponentData(chair, LocalTransform.FromPosition(stallPosition));
            entityManager.SetComponentData(chair, new Interaction { action = ActionType.Sit });

            Entity heldPost = entityManager.CreateEntity(typeof(LocalTransform), typeof(Interaction), typeof(HeroPost));
            entityManager.SetComponentData(heldPost, LocalTransform.FromPosition(stallPosition));
            entityManager.SetComponentData(heldPost, new Interaction { action = ActionType.WorkAtPost });

            SystemHandle systemHandle = testWorld.GetOrCreateSystem<InteractionSpatialHashSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            EntityQuery registryQuery = entityManager.CreateEntityQuery(typeof(SpatialHashRegistry));
            SpatialHashRegistry registry = registryQuery.GetSingleton<SpatialHashRegistry>();
            int2 cell = InteractionSpatialHashSystem.GetCell(stallPosition);

            bool stallFound = false;
            bool chairFound = false;
            bool heldPostFound = false;
            foreach (Entity found in registry.scheduleSpotCells.GetValuesForKey(new SpatialScheduleKey(cell, ScheduleBlock.Work)))
            {
                if (found == stall) stallFound = true;
                if (found == chair) chairFound = true;
                if (found == heldPost) heldPostFound = true;
            }

            Assert.IsTrue(stallFound, "the Work stall must be registered under (cell, Work)");
            Assert.IsFalse(chairFound, "a spot with no schedule block must not be registered");
            Assert.IsFalse(heldPostFound, "a post with a holder must not be offered to anyone else");
            Assert.AreEqual(0, registry.scheduleSpotCells.CountValuesForKey(new SpatialScheduleKey(cell, ScheduleBlock.Eat)));
            Assert.AreEqual(1, registry.scheduleSpotCells.Count());
        }
    }
}
