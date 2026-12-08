using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CrowdGroupInitTests
    {
        private const int GROUP_ID = 4;
        private const byte GROUP_ROLE_INDEX = 3;

        private World testWorld;
        private EntityManager entityManager;
        private Entity groupEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CrowdGroupInitTests");
            entityManager = testWorld.EntityManager;
            testWorld.GetOrCreateSystem<HordeSystem>();
            testWorld.GetOrCreateSystem<CrowdGroupInitSystem>();

            groupEntity = entityManager.CreateEntity(typeof(CrowdGroup));
            entityManager.SetComponentData(groupEntity, new CrowdGroup
            {
                groupId = GROUP_ID,
                memberCount = 6,
                roleIndex = GROUP_ROLE_INDEX,
            });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
        }

        private Entity CreateArrival(int slotKey, int districtId)
        {
            Entity arrival = entityManager.CreateEntity(
                typeof(NewlySpawned), typeof(SpawnedForPopulationSlot), typeof(LocalTransform),
                typeof(Citizen), typeof(HordeMembership), typeof(RandomizeDesign));
            entityManager.SetComponentData(arrival, new SpawnedForPopulationSlot { slotKey = slotKey, districtId = districtId });
            entityManager.SetComponentData(arrival, LocalTransform.FromPosition(new float3(1f, 0f, 2f)));
            entityManager.SetComponentEnabled<HordeMembership>(arrival, false);
            entityManager.SetComponentEnabled<RandomizeDesign>(arrival, false);
            return arrival;
        }

        private void RunInitSystemOnce()
        {
            SystemHandle systemHandle = testWorld.GetExistingSystem<CrowdGroupInitSystem>();
            systemHandle.Update(testWorld.Unmanaged);
        }

        [Test]
        public void SixArrivalsBecomeOneHordeWithOneShepherd()
        {
            Entity[] arrivals = new Entity[6];
            for (int arrivalIndex = 0; arrivalIndex < arrivals.Length; arrivalIndex++)
            {
                arrivals[arrivalIndex] = CreateArrival(PopulationSlotKeys.CrowdGroup, GROUP_ID);
            }

            RunInitSystemOnce();

            Entity hordeEntity = entityManager.GetComponentData<CrowdGroup>(groupEntity).hordeEntity;
            Assert.IsTrue(entityManager.Exists(hordeEntity));
            Assert.AreEqual(6, entityManager.GetBuffer<HordeMemberBuffer>(hordeEntity).Length);

            int shepherdCount = 0;
            for (int arrivalIndex = 0; arrivalIndex < arrivals.Length; arrivalIndex++)
            {
                Entity arrival = arrivals[arrivalIndex];
                Assert.IsTrue(entityManager.IsComponentEnabled<HordeMembership>(arrival));
                HordeMembership membership = entityManager.GetComponentData<HordeMembership>(arrival);
                Assert.AreEqual(hordeEntity, membership.hordeEntity);
                if (membership.priority == 1) shepherdCount++;
                Assert.AreEqual(GROUP_ROLE_INDEX, entityManager.GetComponentData<Citizen>(arrival).roleIndex);
                Assert.IsTrue(entityManager.IsComponentEnabled<RandomizeDesign>(arrival));
            }
            Assert.AreEqual(1, shepherdCount);
        }

        [Test]
        public void ArrivalsForUnknownGroupOrFillerSlotAreLeftUntouched()
        {
            Entity unknownGroupArrival = CreateArrival(PopulationSlotKeys.CrowdGroup, 99);
            Entity fillerArrival = CreateArrival(PopulationSlotKeys.Filler, GROUP_ID);

            RunInitSystemOnce();

            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<CrowdGroup>(groupEntity).hordeEntity);
            Entity[] untouchedArrivals = { unknownGroupArrival, fillerArrival };
            for (int arrivalIndex = 0; arrivalIndex < untouchedArrivals.Length; arrivalIndex++)
            {
                Entity arrival = untouchedArrivals[arrivalIndex];
                Assert.IsFalse(entityManager.IsComponentEnabled<HordeMembership>(arrival));
                Assert.IsFalse(entityManager.IsComponentEnabled<RandomizeDesign>(arrival));
            }
        }
    }
}
