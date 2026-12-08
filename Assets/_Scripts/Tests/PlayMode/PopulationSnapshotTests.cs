using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class PopulationSnapshotTests
    {
        private const float SecondsPerDay = 100f;
        private const int WorkSpotId = 500;

        private World testWorld;
        private EntityManager entityManager;
        private Entity savedCopyEntity;
        private Entity liveSnapshotEntity;
        private Entity doorEntity;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PopulationSnapshotTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0d;

            savedCopyEntity = entityManager.CreateEntity(typeof(GameDataTag), typeof(PopulationSnapshot));
            liveSnapshotEntity = entityManager.CreateEntity(typeof(PopulationSnapshot));
            entityManager.SetComponentData(liveSnapshotEntity, new PopulationSnapshot { hasData = 1, nextHouseholdId = 1 });

            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings { heroReplacementDelayDays = 2f });
            Entity clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { secondsPerDay = SecondsPerDay, totalWorldSeconds = 1000d });

            doorEntity = entityManager.CreateEntity(typeof(UnitSpawner));
            entityManager.SetComponentData(doorEntity, new UnitSpawner { unitType = UnitType.MaleCitizen });
            entityManager.SetComponentEnabled<UnitSpawner>(doorEntity, false);

            Entity postEntity = entityManager.CreateEntity(typeof(HeroPost), typeof(InteractionSpot));
            entityManager.SetComponentData(postEntity, new HeroPost { homeDoorEntity = doorEntity, minimumFamilySize = 3, maximumFamilySize = 3, districtId = 3 });
            entityManager.SetComponentData(postEntity, new InteractionSpot { spotId = WorkSpotId });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
                testWorld.Dispose();
            testWorld = null;
        }

        private static PopulationSnapshot SnapshotWithOccupiedHousehold()
        {
            PopulationSnapshot snapshot = new PopulationSnapshot { hasData = 1, nextHouseholdId = 9 };
            snapshot.heroSlots.Add(new HeroSlotRecord { workSpotId = WorkSpotId, householdId = 7, state = HeroSlotState.Occupied, designSeed = 12345u });
            return snapshot;
        }

        private void RunLoadSync()
        {
            testWorld.GetOrCreateSystem<PopulationLoadSyncSystem>().Update(testWorld.Unmanaged);
        }

        private void RunHeroPass()
        {
            elapsedSeconds += 1.1d;
            testWorld.SetTime(new TimeData(elapsedSeconds, 1.1f));
            testWorld.GetOrCreateSystem<HeroHouseholdSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void TheSnapshotSurvivesTheGenericSaveEncoder()
        {
            PopulationSnapshot snapshot = new PopulationSnapshot { hasData = 1, nextHouseholdId = 9 };
            snapshot.heroSlots.Add(new HeroSlotRecord { workSpotId = 500, householdId = 7, state = HeroSlotState.Occupied, designSeed = 4242u });
            snapshot.heroSlots.Add(new HeroSlotRecord { workSpotId = 501, state = HeroSlotState.WaitingForNewHousehold, refillAtWorldDay = 14.5f });
            entityManager.SetComponentData(savedCopyEntity, snapshot);

            EntityRecord record = SaveSerialization.WriteEntity(entityManager, savedCopyEntity, SaveRoles.GameData);
            Entity freshGameData = entityManager.CreateEntity(typeof(PopulationSnapshot));
            SaveSerialization.ApplyEntity(entityManager, freshGameData, record);

            PopulationSnapshot restored = entityManager.GetComponentData<PopulationSnapshot>(freshGameData);
            Assert.AreEqual(9, restored.nextHouseholdId);
            Assert.AreEqual(2, restored.heroSlots.Length);
            Assert.AreEqual(7, restored.heroSlots[0].householdId);
            Assert.AreEqual(HeroSlotState.Occupied, restored.heroSlots[0].state);
            Assert.AreEqual(4242u, restored.heroSlots[0].designSeed);
            Assert.AreEqual(501, restored.heroSlots[1].workSpotId);
            Assert.AreEqual(HeroSlotState.WaitingForNewHousehold, restored.heroSlots[1].state);
            Assert.AreEqual(14.5f, restored.heroSlots[1].refillAtWorldDay, 0.0001f);
        }

        [Test]
        public void ALoadRestoresTheSlotsAndFlagsOccupiedOnesForRespawn()
        {
            entityManager.SetComponentData(savedCopyEntity, SnapshotWithOccupiedHousehold());

            RunLoadSync();

            PopulationSnapshot live = entityManager.GetComponentData<PopulationSnapshot>(liveSnapshotEntity);
            Assert.AreEqual(1, live.heroSlots.Length);
            Assert.AreEqual(500, live.heroSlots[0].workSpotId);
            Assert.AreEqual(7, live.heroSlots[0].householdId);
            Assert.IsTrue(live.heroSlots[0].respawnHouseholdAfterLoad);
            Assert.AreEqual(9, live.nextHouseholdId);
            Assert.AreEqual(0, entityManager.GetComponentData<PopulationSnapshot>(savedCopyEntity).hasData);

            live.heroSlots.Clear();
            entityManager.SetComponentData(liveSnapshotEntity, live);
            RunLoadSync();
            Assert.AreEqual(0, entityManager.GetComponentData<PopulationSnapshot>(liveSnapshotEntity).heroSlots.Length, "The snapshot is applied once.");
        }

        [Test]
        public void ASaveFrameRestoresNothing()
        {
            PopulationSnapshot snapshot = SnapshotWithOccupiedHousehold();
            entityManager.SetComponentData(liveSnapshotEntity, snapshot);
            entityManager.SetComponentData(savedCopyEntity, snapshot);

            RunLoadSync();

            Assert.IsFalse(entityManager.GetComponentData<PopulationSnapshot>(liveSnapshotEntity).heroSlots[0].respawnHouseholdAfterLoad);
        }

        private void SetLiveRecordToRespawnPending()
        {
            PopulationSnapshot live = SnapshotWithOccupiedHousehold();
            HeroSlotRecord record = live.heroSlots[0];
            record.respawnHouseholdAfterLoad = true;
            live.heroSlots[0] = record;
            entityManager.SetComponentData(liveSnapshotEntity, live);
        }

        [Test]
        public void ARespawnFlagWithNoMembersWalksTheSameHouseholdOutOfTheDoor()
        {
            SetLiveRecordToRespawnPending();

            RunHeroPass();

            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
            Assert.AreEqual(WorkSpotId, entityManager.GetComponentData<UnitSpawner>(doorEntity).populationSlotKey);
            HeroSlotRecord record = entityManager.GetComponentData<PopulationSnapshot>(liveSnapshotEntity).heroSlots[0];
            Assert.AreEqual(HeroSlotState.Occupied, record.state);
            Assert.AreEqual(7, record.householdId);
            Assert.IsFalse(record.respawnHouseholdAfterLoad);
        }

        [Test]
        public void ARespawnFlagWithALivingMemberOnlyClearsTheFlag()
        {
            SetLiveRecordToRespawnPending();
            Entity member = entityManager.CreateEntity(typeof(HouseholdMember), typeof(Dead), typeof(PlayerUnitBrain), typeof(Despawn));
            entityManager.SetComponentData(member, new HouseholdMember { householdId = 7, isPostHolder = true });
            entityManager.SetComponentEnabled<Dead>(member, false);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(member, false);
            entityManager.SetComponentEnabled<Despawn>(member, false);

            RunHeroPass();

            Assert.IsFalse(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
            HeroSlotRecord record = entityManager.GetComponentData<PopulationSnapshot>(liveSnapshotEntity).heroSlots[0];
            Assert.IsFalse(record.respawnHouseholdAfterLoad);
            Assert.AreEqual(HeroSlotState.Occupied, record.state);
        }
    }
}
