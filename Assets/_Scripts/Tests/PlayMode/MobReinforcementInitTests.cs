using NUnit.Framework;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MobReinforcementInitTests
    {
        private World testWorld;
        private Entity districtEntity;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MobReinforcementInitTests");
            EntityManager entityManager = testWorld.EntityManager;
            districtEntity = entityManager.CreateEntity(typeof(District));
            entityManager.SetComponentData(districtEntity, new District { districtId = 3 });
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
                typeof(NewlySpawned), typeof(SpawnedForPopulationSlot), typeof(Citizen),
                typeof(RandomizeDesign), typeof(MobJoinRequest));
            entityManager.SetComponentEnabled<NewlySpawned>(unit, newlySpawned);
            entityManager.SetComponentData(unit, new SpawnedForPopulationSlot { slotKey = slotKey, districtId = districtId });
            entityManager.SetComponentEnabled<RandomizeDesign>(unit, false);
            entityManager.SetComponentEnabled<MobJoinRequest>(unit, false);
            return unit;
        }

        private void RunInitSystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<MobReinforcementInitSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void ReinforcementArrival_BecomesFillerAndRequestsToJoinItsDistrictMob()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateArrival(PopulationSlotKeys.MobReinforcement, 3, true);

            RunInitSystem();

            Citizen citizen = entityManager.GetComponentData<Citizen>(unit);
            Assert.AreEqual(PopulationKind.Filler, citizen.kind);
            Assert.AreEqual(PopulationSlotKeys.NoRoleIndex, citizen.roleIndex);
            Assert.AreEqual(3, citizen.districtId);
            Assert.IsTrue(entityManager.IsComponentEnabled<RandomizeDesign>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<MobJoinRequest>(unit));
            Assert.AreEqual(districtEntity, entityManager.GetComponentData<MobJoinRequest>(unit).districtEntity);
        }

        [Test]
        public void FillerHouseholdAndNotNewlySpawned_AreLeftUntouched()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity[] units = new Entity[]
            {
                CreateArrival(0, 3, true),
                CreateArrival(500, 3, true),
                CreateArrival(PopulationSlotKeys.MobReinforcement, 3, false),
            };

            RunInitSystem();

            for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
            {
                Assert.AreEqual(default(Citizen), entityManager.GetComponentData<Citizen>(units[unitIndex]));
                Assert.IsFalse(entityManager.IsComponentEnabled<MobJoinRequest>(units[unitIndex]));
            }
        }

        [Test]
        public void ReinforcementForUnknownDistrict_IsAFillerWithoutAJoinRequest()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateArrival(PopulationSlotKeys.MobReinforcement, 9, true);

            RunInitSystem();

            Citizen citizen = entityManager.GetComponentData<Citizen>(unit);
            Assert.AreEqual(PopulationKind.Filler, citizen.kind);
            Assert.AreEqual(PopulationSlotKeys.NoRoleIndex, citizen.roleIndex);
            Assert.IsTrue(entityManager.IsComponentEnabled<RandomizeDesign>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<MobJoinRequest>(unit));
        }
    }
}
