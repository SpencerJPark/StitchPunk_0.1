using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class InteractionSpotRegistryTests
    {
        // The test assembly does not reference StitchPunk.Authoring, so ids are fixed non-zero ints.
        private const int SpotIdA = 1111;
        private const int SpotIdB = 2222;

        private World testWorld;
        private BlobAssetReference<InteractionLibraryBlob> libraryBlob;
        private Entity spotA;
        private Entity spotB;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("InteractionSpotRegistryTests");
            EntityManager entityManager = testWorld.EntityManager;

            BlobBuilder blobBuilder = new BlobBuilder(Unity.Collections.Allocator.Temp);
            ref InteractionLibraryBlob root = ref blobBuilder.ConstructRoot<InteractionLibraryBlob>();
            BlobBuilderArray<InteractionBlob> interactions = blobBuilder.Allocate(ref root.interactions, (int)ActionType.RestAtCampfire + 1);
            interactions[(int)ActionType.WorkAtPost].scheduleBlock = ScheduleBlock.Work;
            interactions[(int)ActionType.WorkAtPost].isLongStay = true;
            libraryBlob = blobBuilder.CreateBlobAssetReference<InteractionLibraryBlob>(Unity.Collections.Allocator.Persistent);
            blobBuilder.Dispose();

            Entity libraryEntity = entityManager.CreateEntity(typeof(InteractionLibrary));
            entityManager.SetComponentData(libraryEntity, new InteractionLibrary { library = libraryBlob });

            spotA = CreateSpot(entityManager, SpotIdA);
            spotB = CreateSpot(entityManager, SpotIdB);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
            if (libraryBlob.IsCreated) libraryBlob.Dispose();
        }

        [Test]
        public void Update_RegistersEachSpotAndCopiesScheduleDataFromLibrary()
        {
            InteractionSpotRegistry registry = UpdateAndGetRegistry();

            Assert.IsTrue(InteractionSpotLookup.TryResolve(registry, SpotIdA, out Entity resolvedA));
            Assert.IsTrue(InteractionSpotLookup.TryResolve(registry, SpotIdB, out Entity resolvedB));
            Assert.AreEqual(spotA, resolvedA);
            Assert.AreEqual(spotB, resolvedB);
            Assert.AreNotEqual(resolvedA, resolvedB);

            InteractionSpot spotData = testWorld.EntityManager.GetComponentData<InteractionSpot>(spotA);
            Assert.AreEqual(ScheduleBlock.Work, spotData.scheduleBlock);
            Assert.IsTrue(spotData.isLongStay);
        }

        [Test]
        public void DestroyedSpot_NoLongerResolves_AndZeroNeverResolves()
        {
            UpdateAndGetRegistry();
            testWorld.EntityManager.DestroyEntity(spotA);
            InteractionSpotRegistry registry = UpdateAndGetRegistry();

            Assert.IsFalse(InteractionSpotLookup.TryResolve(registry, SpotIdA, out Entity _));
            Assert.IsTrue(InteractionSpotLookup.TryResolve(registry, SpotIdB, out Entity resolvedB));
            Assert.AreEqual(spotB, resolvedB);
            Assert.IsFalse(InteractionSpotLookup.TryResolve(registry, 0, out Entity _));
        }

        private InteractionSpotRegistry UpdateAndGetRegistry()
        {
            SystemHandle registrySystemHandle = testWorld.GetOrCreateSystem<InteractionSpotRegistrySystem>();
            registrySystemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
            EntityQuery registryQuery = testWorld.EntityManager.CreateEntityQuery(typeof(InteractionSpotRegistry));
            InteractionSpotRegistry registry = registryQuery.GetSingleton<InteractionSpotRegistry>();
            registryQuery.Dispose();
            return registry;
        }

        private static Entity CreateSpot(EntityManager entityManager, int spotId)
        {
            Entity spotEntity = entityManager.CreateEntity(typeof(Interaction), typeof(InteractionSpot));
            entityManager.SetComponentData(spotEntity, new Interaction { action = ActionType.WorkAtPost });
            entityManager.SetComponentData(spotEntity, new InteractionSpot { spotId = spotId });
            return spotEntity;
        }
    }
}
