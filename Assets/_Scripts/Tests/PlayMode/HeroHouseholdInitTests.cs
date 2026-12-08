using NUnit.Framework;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class HeroHouseholdInitTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("HeroHouseholdInitTests");
            EntityManager entityManager = testWorld.EntityManager;

            Entity postEntity = entityManager.CreateEntity(typeof(HeroPost), typeof(InteractionSpot));
            entityManager.SetComponentData(postEntity, new HeroPost
            {
                roleIndex = 1,
                familyRoleIndex = 3,
                districtId = 4,
                homeSpotId = 900,
            });
            entityManager.SetComponentData(postEntity, new InteractionSpot { spotId = 500 });

            PopulationSnapshot populationSnapshot = default;
            populationSnapshot.heroSlots.Add(new HeroSlotRecord
            {
                workSpotId = 500,
                householdId = 7,
                state = HeroSlotState.Occupied,
            });
            Entity snapshotEntity = entityManager.CreateEntity(typeof(PopulationSnapshot));
            entityManager.SetComponentData(snapshotEntity, populationSnapshot);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
                testWorld.Dispose();
            testWorld = null;
        }

        private Entity CreateArrival(int slotKey, bool newlySpawned)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = entityManager.CreateEntity(
                typeof(NewlySpawned), typeof(SpawnedForPopulationSlot), typeof(Citizen),
                typeof(Resident), typeof(HouseholdMember), typeof(RandomizeDesign));
            entityManager.SetComponentEnabled<NewlySpawned>(unit, newlySpawned);
            entityManager.SetComponentData(unit, new SpawnedForPopulationSlot { slotKey = slotKey, districtId = 4 });
            entityManager.SetComponentEnabled<RandomizeDesign>(unit, false);
            return unit;
        }

        private void RunHouseholdInitSystem()
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<HeroHouseholdInitSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void ThreeArrivalsForOnePost_OnePostHolderAndTwoFamily()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity[] units = new Entity[3];
            for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
                units[unitIndex] = CreateArrival(500, true);

            RunHouseholdInitSystem();

            int postHolderCount = 0;
            for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
            {
                Citizen citizen = entityManager.GetComponentData<Citizen>(units[unitIndex]);
                Resident resident = entityManager.GetComponentData<Resident>(units[unitIndex]);
                HouseholdMember householdMember = entityManager.GetComponentData<HouseholdMember>(units[unitIndex]);

                Assert.AreEqual(PopulationKind.Hero, citizen.kind);
                Assert.AreEqual(4, citizen.districtId);
                Assert.AreEqual(900, resident.homeSpotId);
                Assert.AreEqual(7, householdMember.householdId);
                Assert.IsTrue(entityManager.IsComponentEnabled<RandomizeDesign>(units[unitIndex]));

                if (householdMember.isPostHolder)
                {
                    postHolderCount++;
                    Assert.AreEqual(1, citizen.roleIndex);
                    Assert.AreEqual(500, resident.workSpotId);
                }
                else
                {
                    Assert.AreEqual(3, citizen.roleIndex);
                    Assert.AreEqual(0, resident.workSpotId);
                }
            }
            Assert.AreEqual(1, postHolderCount);
        }

        [Test]
        public void FillerMobUnknownPostAndNotNewlySpawned_AreLeftUntouched()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity[] units = new Entity[]
            {
                CreateArrival(PopulationSlotKeys.Filler, true),
                CreateArrival(PopulationSlotKeys.MobReinforcement, true),
                CreateArrival(12345, true),
                CreateArrival(500, false),
            };

            RunHouseholdInitSystem();

            for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
            {
                Assert.AreEqual(default(Citizen), entityManager.GetComponentData<Citizen>(units[unitIndex]));
                Assert.AreEqual(default(Resident), entityManager.GetComponentData<Resident>(units[unitIndex]));
                Assert.AreEqual(default(HouseholdMember), entityManager.GetComponentData<HouseholdMember>(units[unitIndex]));
                Assert.IsFalse(entityManager.IsComponentEnabled<RandomizeDesign>(units[unitIndex]));
            }
        }
    }
}
