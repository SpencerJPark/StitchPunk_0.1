using NUnit.Framework;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CitizenRoleInitTests
    {
        private World testWorld;
        private Entity districtEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CitizenRoleInitTests");
            EntityManager entityManager = testWorld.EntityManager;
            districtEntity = entityManager.CreateEntity(typeof(District), typeof(DistrictRoleQuota));
            entityManager.SetComponentData(districtEntity, new District { districtId = 3 });
            DynamicBuffer<DistrictRoleQuota> quotas = entityManager.GetBuffer<DistrictRoleQuota>(districtEntity);
            quotas.Add(new DistrictRoleQuota { roleIndex = 1, authoredCount = 5, wantedCount = 5, liveCount = 5 });
            quotas.Add(new DistrictRoleQuota { roleIndex = 2, authoredCount = 6, wantedCount = 6, liveCount = 1 });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
                testWorld.Dispose();
            testWorld = null;
        }

        private Entity CreateArrival(int slotKey, int districtId, bool newlySpawned)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = entityManager.CreateEntity(
                typeof(NewlySpawned), typeof(SpawnedForPopulationSlot), typeof(Citizen), typeof(RandomizeDesign));
            entityManager.SetComponentEnabled<NewlySpawned>(unit, newlySpawned);
            entityManager.SetComponentData(unit, new SpawnedForPopulationSlot { slotKey = slotKey, districtId = districtId });
            entityManager.SetComponentEnabled<RandomizeDesign>(unit, false);
            return unit;
        }

        private void RunRoleInitSystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<CitizenRoleInitSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private int ReadLiveCount(byte roleIndex)
        {
            DynamicBuffer<DistrictRoleQuota> quotas = testWorld.EntityManager.GetBuffer<DistrictRoleQuota>(districtEntity);
            for (int quotaIndex = 0; quotaIndex < quotas.Length; quotaIndex++)
            {
                if (quotas[quotaIndex].roleIndex == roleIndex)
                    return quotas[quotaIndex].liveCount;
            }
            return -1;
        }

        [Test]
        public void OneArrival_TakesMostUnderFilledRole()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateArrival(0, 3, true);

            RunRoleInitSystem();

            Citizen citizen = entityManager.GetComponentData<Citizen>(unit);
            Assert.AreEqual(PopulationKind.Filler, citizen.kind);
            Assert.AreEqual(2, citizen.roleIndex);
            Assert.AreEqual(3, citizen.districtId);
            Assert.IsTrue(entityManager.IsComponentEnabled<RandomizeDesign>(unit));
            Assert.AreEqual(2, ReadLiveCount(2));
        }

        [Test]
        public void SixArrivalsInOneUpdate_SpreadOverRolesWithoutMiscounting()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity[] units = new Entity[6];
            for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
                units[unitIndex] = CreateArrival(0, 3, true);

            RunRoleInitSystem();

            int roleTwoCount = 0;
            int roleOneCount = 0;
            for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
            {
                byte roleIndex = entityManager.GetComponentData<Citizen>(units[unitIndex]).roleIndex;
                if (roleIndex == 2) roleTwoCount++;
                if (roleIndex == 1) roleOneCount++;
            }
            Assert.AreEqual(5, roleTwoCount);
            Assert.AreEqual(1, roleOneCount);
            Assert.AreEqual(6, ReadLiveCount(2));
            Assert.AreEqual(6, ReadLiveCount(1));
        }

        [Test]
        public void HouseholdMemberNoDistrictAndNotNewlySpawned_AreLeftUntouched()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity[] units = new Entity[]
            {
                CreateArrival(77, 3, true),
                CreateArrival(0, 0, true),
                CreateArrival(0, 3, false),
            };

            RunRoleInitSystem();

            for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
            {
                Assert.AreEqual(default(Citizen), entityManager.GetComponentData<Citizen>(units[unitIndex]));
                Assert.IsFalse(entityManager.IsComponentEnabled<RandomizeDesign>(units[unitIndex]));
            }
            Assert.AreEqual(1, ReadLiveCount(2));
            Assert.AreEqual(5, ReadLiveCount(1));
        }
    }
}
