using System.Collections.Generic;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class HeroHouseholdTests
    {
        private const float SecondsPerDay = 100f;
        private const int WorkSpotId = 500;
        private const int DistrictId = 3;

        private World testWorld;
        private EntityManager entityManager;
        private SystemHandle systemHandle;
        private EntityQuery snapshotQuery;
        private Entity clockEntity;
        private Entity doorEntity;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("HeroHouseholdTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0d;

            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings
            {
                heroReplacementDelayDays = 2f,
                heroReplacementRandomExtraDays = 1f,
            });

            clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { secondsPerDay = SecondsPerDay });
            SetDay(10f);

            doorEntity = entityManager.CreateEntity(typeof(UnitSpawner));
            entityManager.SetComponentData(doorEntity, new UnitSpawner { unitType = UnitType.MaleCitizen });
            entityManager.SetComponentEnabled<UnitSpawner>(doorEntity, false);

            Entity postEntity = entityManager.CreateEntity(typeof(HeroPost), typeof(InteractionSpot));
            entityManager.SetComponentData(postEntity, new HeroPost
            {
                homeDoorEntity = doorEntity,
                minimumFamilySize = 3,
                maximumFamilySize = 3,
                districtId = DistrictId,
            });
            entityManager.SetComponentData(postEntity, new InteractionSpot { spotId = WorkSpotId });

            systemHandle = testWorld.GetOrCreateSystem<HeroHouseholdSystem>();
            snapshotQuery = entityManager.CreateEntityQuery(typeof(PopulationSnapshot));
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

        private void SetDay(float day)
        {
            entityManager.SetComponentData(clockEntity, new WorldClock
            {
                secondsPerDay = SecondsPerDay,
                totalWorldSeconds = day * SecondsPerDay,
            });
        }

        private void RunOnePass()
        {
            elapsedSeconds += 1.1d;
            testWorld.SetTime(new TimeData(elapsedSeconds, 1.1f));
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private HeroSlotRecord ReadRecord()
        {
            PopulationSnapshot snapshot = snapshotQuery.GetSingleton<PopulationSnapshot>();
            Assert.AreEqual(1, snapshot.heroSlots.Length);
            return snapshot.heroSlots[0];
        }

        // Plays UnitSpawnerSystem and the stamping system: members for the household, then the spawner goes off.
        private List<Entity> SpawnHouseholdLikeTheGameDoes()
        {
            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity), "The pass should have enabled the door spawner.");
            int spawnCount = entityManager.GetComponentData<UnitSpawner>(doorEntity).spawnCount;
            int householdId = ReadRecord().householdId;
            List<Entity> members = new List<Entity>();
            for (int memberIndex = 0; memberIndex < spawnCount; memberIndex++)
            {
                Entity member = entityManager.CreateEntity(typeof(HouseholdMember), typeof(Dead), typeof(PlayerUnitBrain), typeof(Despawn));
                entityManager.SetComponentData(member, new HouseholdMember { householdId = householdId, isPostHolder = memberIndex == 0 });
                entityManager.SetComponentEnabled<Dead>(member, false);
                entityManager.SetComponentEnabled<PlayerUnitBrain>(member, false);
                entityManager.SetComponentEnabled<Despawn>(member, false);
                members.Add(member);
            }
            entityManager.SetComponentEnabled<UnitSpawner>(doorEntity, false);
            return members;
        }

        private List<Entity> MoveHouseholdInAndSettle()
        {
            RunOnePass();
            List<Entity> members = SpawnHouseholdLikeTheGameDoes();
            RunOnePass();
            return members;
        }

        [Test]
        public void EmptySlot_MovesHouseholdInOnFirstPass()
        {
            RunOnePass();

            UnitSpawner spawner = entityManager.GetComponentData<UnitSpawner>(doorEntity);
            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
            Assert.AreEqual(3, spawner.spawnCount);
            Assert.AreEqual(WorkSpotId, spawner.populationSlotKey);
            Assert.AreEqual(DistrictId, spawner.districtId);
            HeroSlotRecord record = ReadRecord();
            Assert.AreEqual(HeroSlotState.Occupied, record.state);
            Assert.GreaterOrEqual(record.householdId, 1);
        }

        [Test]
        public void LivingHousehold_AndDeadNonPostHolder_ChangeNothing()
        {
            List<Entity> members = MoveHouseholdInAndSettle();
            RunOnePass();
            RunOnePass();
            Assert.AreEqual(HeroSlotState.Occupied, ReadRecord().state);

            entityManager.SetComponentEnabled<Dead>(members[2], true);
            RunOnePass();
            RunOnePass();

            Assert.AreEqual(HeroSlotState.Occupied, ReadRecord().state);
            Assert.AreEqual(0f, entityManager.GetComponentData<HouseholdMember>(members[1]).moveOutAtWorldDay);
            Assert.AreEqual(0f, entityManager.GetComponentData<HouseholdMember>(members[2]).moveOutAtWorldDay);
        }

        [Test]
        public void DeadPostHolder_StartsStaggeredMoveOut()
        {
            List<Entity> members = MoveHouseholdInAndSettle();
            entityManager.SetComponentEnabled<Dead>(members[0], true);
            RunOnePass();

            AssertStaggeredMoveOut(members);
        }

        [Test]
        public void ZombifiedPostHolder_StartsStaggeredMoveOut()
        {
            List<Entity> members = MoveHouseholdInAndSettle();
            entityManager.SetComponentEnabled<PlayerUnitBrain>(members[0], true);
            RunOnePass();

            AssertStaggeredMoveOut(members);
        }

        private void AssertStaggeredMoveOut(List<Entity> members)
        {
            HeroSlotRecord record = ReadRecord();
            Assert.AreEqual(HeroSlotState.MovingOut, record.state);
            Assert.GreaterOrEqual(record.refillAtWorldDay, 12f);
            float firstDay = entityManager.GetComponentData<HouseholdMember>(members[1]).moveOutAtWorldDay;
            float secondDay = entityManager.GetComponentData<HouseholdMember>(members[2]).moveOutAtWorldDay;
            Assert.AreNotEqual(firstDay, secondDay);
            Assert.Greater(firstDay, 10f);
            Assert.Greater(secondDay, 10f);
            Assert.Less(firstDay, record.refillAtWorldDay);
            Assert.Less(secondDay, record.refillAtWorldDay);
        }

        [Test]
        public void SurvivorsLeaveOneByOne_ThenANewHouseholdMovesIn()
        {
            List<Entity> members = MoveHouseholdInAndSettle();
            int firstHouseholdId = ReadRecord().householdId;
            entityManager.SetComponentEnabled<Dead>(members[0], true);
            RunOnePass();

            float firstDay = entityManager.GetComponentData<HouseholdMember>(members[1]).moveOutAtWorldDay;
            float secondDay = entityManager.GetComponentData<HouseholdMember>(members[2]).moveOutAtWorldDay;
            float firstMoveOutDay = firstDay < secondDay ? firstDay : secondDay;
            float secondMoveOutDay = firstDay < secondDay ? secondDay : firstDay;
            Entity firstToLeave = firstDay < secondDay ? members[1] : members[2];
            Entity secondToLeave = firstDay < secondDay ? members[2] : members[1];

            SetDay(firstMoveOutDay + 0.01f);
            RunOnePass();
            Assert.IsTrue(entityManager.IsComponentEnabled<Despawn>(firstToLeave));
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(secondToLeave));
            Assert.AreEqual(DespawnMode.ReturnToPool, entityManager.GetComponentData<Despawn>(firstToLeave).mode);

            SetDay(secondMoveOutDay + 0.01f);
            RunOnePass();
            Assert.IsTrue(entityManager.IsComponentEnabled<Despawn>(secondToLeave));

            entityManager.SetComponentEnabled<Dead>(firstToLeave, true);
            entityManager.SetComponentEnabled<Dead>(secondToLeave, true);
            RunOnePass();
            HeroSlotRecord record = ReadRecord();
            Assert.AreEqual(HeroSlotState.WaitingForNewHousehold, record.state);

            SetDay(record.refillAtWorldDay);
            RunOnePass();
            Assert.AreEqual(HeroSlotState.Empty, ReadRecord().state);

            RunOnePass();
            Assert.IsTrue(entityManager.IsComponentEnabled<UnitSpawner>(doorEntity));
            HeroSlotRecord refilled = ReadRecord();
            Assert.AreEqual(HeroSlotState.Occupied, refilled.state);
            Assert.AreNotEqual(firstHouseholdId, refilled.householdId);
        }
    }
}
