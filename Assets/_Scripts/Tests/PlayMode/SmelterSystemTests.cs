using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class SmelterSystemTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SmelterSystemTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void Cycle_ConvertsOneOreAndOneWoodIntoOneScrap()
        {
            Entity smelterEntity = CreateSmelter(2, 2, 0);

            RunSmelter(3f);
            Assert.AreEqual(2, GetSmelter(smelterEntity).oreInHopper);
            Assert.AreEqual(0, GetPile(smelterEntity).remaining);

            RunSmelter(3f);
            Smelter smelter = GetSmelter(smelterEntity);
            Assert.AreEqual(1, smelter.oreInHopper);
            Assert.AreEqual(1, smelter.woodInHopper);
            Assert.AreEqual(1, GetPile(smelterEntity).remaining);
        }

        [Test]
        public void EmptyHopper_Idles()
        {
            Entity smelterEntity = CreateSmelter(0, 3, 0);

            RunSmelter(6f);
            RunSmelter(6f);

            Smelter smelter = GetSmelter(smelterEntity);
            Assert.AreEqual(0, smelter.oreInHopper);
            Assert.AreEqual(3, smelter.woodInHopper);
            Assert.AreEqual(0f, smelter.cycleTimer);
            Assert.AreEqual(0, GetPile(smelterEntity).remaining);
        }

        [Test]
        public void OutputAtCap_Idles()
        {
            Entity smelterEntity = CreateSmelter(3, 3, ConstGameData.Gathering.SMELTER_OUTPUT_CAP);

            RunSmelter(6f);
            RunSmelter(6f);

            Smelter smelter = GetSmelter(smelterEntity);
            Assert.AreEqual(3, smelter.oreInHopper);
            Assert.AreEqual(3, smelter.woodInHopper);
            Assert.AreEqual(ConstGameData.Gathering.SMELTER_OUTPUT_CAP, GetPile(smelterEntity).remaining);
        }

        private Entity CreateSmelter(int ore, int wood, int remaining)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity smelterEntity = entityManager.CreateEntity();
            entityManager.AddComponentData(smelterEntity, new Smelter { oreInHopper = ore, woodInHopper = wood });
            entityManager.AddComponentData(smelterEntity, new ResourceNode
            {
                resourceType = ResourceType.ScrapMetal,
                remaining = remaining
            });
            return smelterEntity;
        }

        private void RunSmelter(float deltaTime)
        {
            testWorld.SetTime(new TimeData(10.0, deltaTime));
            SystemHandle handle = testWorld.GetOrCreateSystem<SmelterSystem>();
            handle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private Smelter GetSmelter(Entity smelterEntity)
        {
            return testWorld.EntityManager.GetComponentData<Smelter>(smelterEntity);
        }

        private ResourceNode GetPile(Entity smelterEntity)
        {
            return testWorld.EntityManager.GetComponentData<ResourceNode>(smelterEntity);
        }
    }
}
