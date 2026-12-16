using DotsAnimationToolkit;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class BuildingArtSystemTests
    {
        private const int EmptyShape = 4;
        private const int PartFullShape = 5;
        private const int FullShape = 6;

        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("BuildingArtSystemTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [TestCase(0, EmptyShape)]
        [TestCase(1, PartFullShape)]
        [TestCase(35, PartFullShape)]
        [TestCase(36, FullShape)]
        [TestCase(60, FullShape)]
        public void Store_ShowsTheShapeForHowFullItIs(int storedAmount, int expectedShape)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity artEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(artEntity, new ShapeIndexProperty { Value = -1f });
            Entity storeEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(storeEntity, new CampStore { resourceType = ResourceType.Wood });
            entityManager.AddComponentData(storeEntity, new CampStoreArt
            {
                artEntity = artEntity, emptyShapeIndex = EmptyShape, partFullShapeIndex = PartFullShape, fullShapeIndex = FullShape,
            });
            entityManager.AddBuffer<ResourceStack>(storeEntity).Add(new ResourceStack { resourceType = ResourceType.Wood, amount = storedAmount });
            entityManager.AddBuffer<StorageCapacity>(storeEntity).Add(new StorageCapacity { resourceType = ResourceType.Wood, cap = 60 });

            testWorld.GetOrCreateSystem<CampStoreArtSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            Assert.AreEqual((float)expectedShape, entityManager.GetComponentData<ShapeIndexProperty>(artEntity).Value);
        }

        [Test]
        public void Smelter_GlowsOnlyWhileACycleRuns()
        {
            EntityManager entityManager = testWorld.EntityManager;
            float4 litColour = new float4(1f, 0.5f, 0.1f, 1f);
            float4 coldColour = new float4(0.1f, 0.1f, 0.1f, 1f);
            Entity artEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(artEntity, new ShapeThirdColourProperty { Value = litColour });
            Entity smelterEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(smelterEntity, new SmelterArt
            {
                artEntity = artEntity, litFireColour = litColour, coldFireColour = coldColour,
            });
            entityManager.AddComponentData(smelterEntity, new Smelter());

            testWorld.GetOrCreateSystem<SmelterArtSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            Assert.AreEqual(coldColour, entityManager.GetComponentData<ShapeThirdColourProperty>(artEntity).Value);

            entityManager.SetComponentData(smelterEntity, new Smelter { cycleTimer = 1f });
            testWorld.GetOrCreateSystem<SmelterArtSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            Assert.AreEqual(litColour, entityManager.GetComponentData<ShapeThirdColourProperty>(artEntity).Value);
        }
    }
}
