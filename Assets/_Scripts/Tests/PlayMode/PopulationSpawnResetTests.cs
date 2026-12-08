using NUnit.Framework;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class PopulationSpawnResetTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PopulationSpawnResetTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
                testWorld.Dispose();
            testWorld = null;
        }

        private Entity CreateRecycledHeroMobMember(EntityManager entityManager, bool newlySpawned)
        {
            Entity unit = entityManager.CreateEntity(
                typeof(NewlySpawned), typeof(UnitSimulationTier), typeof(ThinkRate), typeof(UtilityBrain),
                typeof(MobMember), typeof(CrowdAgent), typeof(TierPromotionRequest), typeof(HouseholdGrudge),
                typeof(Indoors), typeof(MobJoinRequest), typeof(Citizen), typeof(Resident), typeof(HouseholdMember));

            entityManager.SetComponentEnabled<NewlySpawned>(unit, newlySpawned);
            entityManager.SetComponentData(unit, new UnitSimulationTier
            {
                current = SimulationTier.Crowd,
                wanted = SimulationTier.Crowd,
                secondsWantedTierHasHeld = 3f,
                bakedThinkIntervalSeconds = 0.25f,
            });
            entityManager.SetComponentData(unit, new ThinkRate { interval = 1f });
            entityManager.SetComponentData(unit, new UtilityBrain { unitType = UnitType.MobMember });
            entityManager.SetComponentData(unit, new MobMember { unitTypeBeforeMob = UnitType.MaleCitizen });
            entityManager.SetComponentData(unit, new Citizen { kind = PopulationKind.Hero, roleIndex = 2, districtId = 7 });
            entityManager.SetComponentData(unit, new Resident { homeSpotId = 11, workSpotId = 12 });
            entityManager.SetComponentData(unit, new HouseholdMember { householdId = 5 });

            entityManager.SetComponentEnabled<CrowdAgent>(unit, true);
            entityManager.SetComponentEnabled<HouseholdGrudge>(unit, true);
            entityManager.SetComponentEnabled<MobMember>(unit, true);
            entityManager.SetComponentEnabled<TierPromotionRequest>(unit, true);
            entityManager.SetComponentEnabled<Indoors>(unit, true);
            entityManager.SetComponentEnabled<MobJoinRequest>(unit, true);
            return unit;
        }

        private void RunResetSystem(EntityManager entityManager)
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<PopulationSpawnResetSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void NewlySpawnedRecycledMobHero_ComesOutAsFullFiller()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateRecycledHeroMobMember(entityManager, true);

            RunResetSystem(entityManager);

            UnitSimulationTier tier = entityManager.GetComponentData<UnitSimulationTier>(unit);
            Assert.AreEqual(SimulationTier.Full, tier.current);
            Assert.AreEqual(SimulationTier.Full, tier.wanted);
            Assert.AreEqual(0.25f, tier.bakedThinkIntervalSeconds);
            Assert.AreEqual(0.25f, entityManager.GetComponentData<ThinkRate>(unit).interval);
            Assert.AreEqual(UnitType.MaleCitizen, entityManager.GetComponentData<UtilityBrain>(unit).unitType);
            Assert.AreEqual(PopulationKind.Filler, entityManager.GetComponentData<Citizen>(unit).kind);
            Assert.AreEqual(0, entityManager.GetComponentData<HouseholdMember>(unit).householdId);
            Assert.AreEqual(0, entityManager.GetComponentData<Resident>(unit).homeSpotId);
            Assert.IsFalse(entityManager.IsComponentEnabled<CrowdAgent>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<HouseholdGrudge>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<MobMember>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<TierPromotionRequest>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<Indoors>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<MobJoinRequest>(unit));
        }

        [Test]
        public void UnitThatIsNotNewlySpawned_IsLeftUntouched()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateRecycledHeroMobMember(entityManager, false);

            RunResetSystem(entityManager);

            Assert.AreEqual(SimulationTier.Crowd, entityManager.GetComponentData<UnitSimulationTier>(unit).current);
            Assert.AreEqual(UnitType.MobMember, entityManager.GetComponentData<UtilityBrain>(unit).unitType);
            Assert.AreEqual(PopulationKind.Hero, entityManager.GetComponentData<Citizen>(unit).kind);
            Assert.AreEqual(5, entityManager.GetComponentData<HouseholdMember>(unit).householdId);
            Assert.IsTrue(entityManager.IsComponentEnabled<CrowdAgent>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<MobMember>(unit));
        }

        [Test]
        public void BodyPooledMidBehaviour_ComesOutIdleWithNoTarget()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity recycledUnit = CreateRecycledHeroMobMember(entityManager, newlySpawned: true);
            Entity doorItWasWalkingInto = entityManager.CreateEntity();
            entityManager.AddComponentData(recycledUnit, new StateMachine
            {
                action = ActionType.GoHome,
                activeBehavior = BehaviorType.UseSpot,
                targetEntity = doorItWasWalkingInto,
                pendingBehavior = BehaviorType.Wander,
            });

            RunResetSystem(entityManager);

            StateMachine stateMachine = entityManager.GetComponentData<StateMachine>(recycledUnit);
            Assert.AreEqual(BehaviorType.None, stateMachine.activeBehavior);
            Assert.AreEqual(Entity.Null, stateMachine.targetEntity);
            Assert.AreEqual(BehaviorType.None, stateMachine.pendingBehavior);
        }
    }
}
