using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class RivalEngineerAwarenessTests
    {
        private World testWorld;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
        private BlobAssetReference<UnitLibraryBlob> unitLibraryBlob;
        private BlobAssetReference<AttackLibraryBlob> attackLibraryBlob;
        private Entity player;
        private Entity station;
        private Entity engineer;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("RivalEngineerAwarenessTests");
            testWorld.SetTime(new TimeData(10.0, 0.05f));
            EntityManager entityManager = testWorld.EntityManager;

            int brainCount = (int)UnitType.Bandit + 1;
            BlobBuilder brainBuilder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob brainRoot = ref brainBuilder.ConstructRoot<BrainLibraryBlob>();
            BlobBuilderArray<BrainBlob> brains = brainBuilder.Allocate(ref brainRoot.brains, brainCount);
            for (int index = 0; index < brainCount; index++)
                brainBuilder.Allocate(ref brains[index].actionDefIndices, 0);
            BlobBuilderArray<int> banditDefIndices = brainBuilder.Allocate(ref brains[(int)UnitType.Bandit].actionDefIndices, 2);
            banditDefIndices[0] = 0;
            banditDefIndices[1] = 1;
            BlobBuilderArray<ActionDefBlob> actionDefs = brainBuilder.Allocate(ref brainRoot.actionDefs, 2);
            actionDefs[0].actionType = ActionType.MeleeContinuous;
            actionDefs[0].behavior = BehaviorType.MeleeContinuous;
            brainBuilder.Allocate(ref actionDefs[0].considerations, 0);
            actionDefs[1].actionType = ActionType.Flee;
            brainBuilder.Allocate(ref actionDefs[1].considerations, 0);
            brainLibraryBlob = brainBuilder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            brainBuilder.Dispose();

            BlobBuilder unitBuilder = new BlobBuilder(Allocator.Temp);
            ref UnitLibraryBlob unitRoot = ref unitBuilder.ConstructRoot<UnitLibraryBlob>();
            BlobBuilderArray<UnitDataBlob> units = unitBuilder.Allocate(ref unitRoot.units, 1);
            units[0].unitType = UnitType.Bandit;
            unitBuilder.Allocate(ref units[0].motivation, 0);
            unitBuilder.Allocate(ref units[0].randomMotivations, 0);
            unitBuilder.Allocate(ref units[0].attackFactions, 0);
            unitBuilder.Allocate(ref units[0].socialFactions, 0);
            BlobBuilderArray<AttackActionMappingBlob> attackMappings = unitBuilder.Allocate(ref units[0].attacks, 1);
            attackMappings[0].action = ActionType.MeleeContinuous;
            attackMappings[0].attack = DamageSource.Punch;
            unitBuilder.Allocate(ref units[0].actionAnimationKeys, 0);
            unitBuilder.Allocate(ref units[0].faceAnimationKeys, 0);
            unitBuilder.Allocate(ref units[0].stanceAnimationKeys, 0);
            unitLibraryBlob = unitBuilder.CreateBlobAssetReference<UnitLibraryBlob>(Allocator.Persistent);
            unitBuilder.Dispose();

            // Index 0 is reserved for "no attack", so the Punch slot has to sit at its enum value.
            BlobBuilder attackBuilder = new BlobBuilder(Allocator.Temp);
            ref AttackLibraryBlob attackRoot = ref attackBuilder.ConstructRoot<AttackLibraryBlob>();
            attackBuilder.Allocate(ref attackRoot.attacks, (int)DamageSource.Punch + 1);
            attackLibraryBlob = attackBuilder.CreateBlobAssetReference<AttackLibraryBlob>(Allocator.Persistent);
            attackBuilder.Dispose();

            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            entityManager.AddComponentData(entityManager.CreateEntity(), new UnitDataLibrary { library = unitLibraryBlob });
            entityManager.AddComponentData(entityManager.CreateEntity(), new AttackLibrary { library = attackLibraryBlob });
            // No categories enabled, so the job skips its log call.
            entityManager.AddComponentData(entityManager.CreateEntity(), new LoggingConfig { EnabledCategories = 0 });
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();

            player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(5f, 0f, 0f)));

            station = entityManager.CreateEntity(typeof(Health), typeof(LocalTransform));
            SetStationHealth(100);

            engineer = entityManager.CreateEntity(
                typeof(RivalEngineer), typeof(UtilityBrain), typeof(UnitData), typeof(Dead), typeof(StateMachine),
                typeof(GuardPost), typeof(LocalTransform));
            entityManager.AddBuffer<UtilityActions>(engineer);
            entityManager.AddBuffer<Motivation>(engineer);
            entityManager.AddBuffer<PersonalityAttributes>(engineer);
            entityManager.SetComponentEnabled<Dead>(engineer, false);
            entityManager.SetComponentData(engineer, new RivalEngineer { rivalStation = station });
            entityManager.SetComponentData(engineer, new UtilityBrain { unitType = UnitType.Bandit });
            entityManager.SetComponentData(engineer, new UnitData { unitType = UnitType.Bandit });
            entityManager.SetComponentData(engineer, LocalTransform.FromPosition(float3.zero));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
            if (unitLibraryBlob.IsCreated) unitLibraryBlob.Dispose();
            if (attackLibraryBlob.IsCreated) attackLibraryBlob.Dispose();
        }

        [Test]
        public void StationStanding_EngineerStaysUndecided()
        {
            SetStationHealth(100);

            RunOneFrame();

            EntityManager entityManager = testWorld.EntityManager;
            Assert.AreEqual(RivalEngineerResolve.Undecided, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);
            Assert.AreEqual(0, entityManager.GetBuffer<UtilityActions>(engineer).Length);
            Assert.IsTrue(entityManager.HasComponent<GuardPost>(engineer));
        }

        [Test]
        public void StationFallen_CowardFleesFromPlayer()
        {
            SetBravery(0.2f);
            SetStationHealth(0);

            RunOneFrame();

            EntityManager entityManager = testWorld.EntityManager;
            Assert.AreEqual(RivalEngineerResolve.Flee, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);
            DynamicBuffer<UtilityActions> actions = entityManager.GetBuffer<UtilityActions>(engineer);
            Assert.AreEqual(1, actions.Length);
            Assert.AreEqual(ActionType.Flee, actions[0].actionType);
            Assert.AreEqual(player, actions[0].targetEntity);
            Assert.AreEqual(FleeAwarenessSystem.FLEE_CRITICAL_PRIORITY, actions[0].priority);
            Assert.IsFalse(entityManager.HasComponent<GuardPost>(engineer));
        }

        [Test]
        public void StationFallen_BraveEngineerAttacksPlayer()
        {
            SetBravery(0.9f);
            SetStationHealth(0);

            RunOneFrame();

            EntityManager entityManager = testWorld.EntityManager;
            Assert.AreEqual(RivalEngineerResolve.Fight, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);
            DynamicBuffer<UtilityActions> actions = entityManager.GetBuffer<UtilityActions>(engineer);
            bool hasAttack = false;
            bool hasFlee = false;
            for (int index = 0; index < actions.Length; index++)
            {
                if (actions[index].actionType == ActionType.MeleeContinuous && actions[index].targetEntity == player) hasAttack = true;
                if (actions[index].actionType == ActionType.Flee) hasFlee = true;
            }
            Assert.IsTrue(hasAttack, "a brave engineer must get a melee option on the player");
            Assert.IsFalse(hasFlee, "a brave engineer must not flee");
            Assert.IsFalse(entityManager.HasComponent<GuardPost>(engineer));
        }

        [Test]
        public void StationEntityDestroyed_CountsAsFallen()
        {
            SetBravery(0.9f);
            testWorld.EntityManager.DestroyEntity(station);

            RunOneFrame();

            Assert.AreEqual(RivalEngineerResolve.Fight, testWorld.EntityManager.GetComponentData<RivalEngineer>(engineer).resolve);
        }

        [Test]
        public void EngineerWithoutStation_NeverDecides()
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.SetComponentData(engineer, new RivalEngineer { rivalStation = Entity.Null });
            SetBravery(0.2f);

            RunOneFrame();

            Assert.AreEqual(RivalEngineerResolve.Undecided, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);
            Assert.AreEqual(0, entityManager.GetBuffer<UtilityActions>(engineer).Length);
            Assert.IsTrue(entityManager.HasComponent<GuardPost>(engineer));
        }

        [Test]
        public void DecisionIsKept_AfterStationReturnsToHealth()
        {
            EntityManager entityManager = testWorld.EntityManager;
            SetBravery(0.2f);
            SetStationHealth(0);
            RunOneFrame();
            Assert.AreEqual(RivalEngineerResolve.Flee, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);

            entityManager.GetBuffer<UtilityActions>(engineer).Clear();
            SetStationHealth(100);
            RunOneFrame();

            Assert.AreEqual(RivalEngineerResolve.Flee, entityManager.GetComponentData<RivalEngineer>(engineer).resolve);
            DynamicBuffer<UtilityActions> actions = entityManager.GetBuffer<UtilityActions>(engineer);
            Assert.AreEqual(1, actions.Length);
            Assert.AreEqual(ActionType.Flee, actions[0].actionType);
        }

        [Test]
        public void ResolveWhenStationFalls_BraveryThreshold()
        {
            Assert.AreEqual(RivalEngineerResolve.Flee, RivalEngineerAwarenessSystem.ResolveWhenStationFalls(0.0f));
            Assert.AreEqual(RivalEngineerResolve.Flee, RivalEngineerAwarenessSystem.ResolveWhenStationFalls(0.6f));
            Assert.AreEqual(RivalEngineerResolve.Fight, RivalEngineerAwarenessSystem.ResolveWhenStationFalls(0.7f));
            Assert.AreEqual(RivalEngineerResolve.Fight, RivalEngineerAwarenessSystem.ResolveWhenStationFalls(1.0f));
        }

        private void SetStationHealth(int healthAmount)
        {
            testWorld.EntityManager.SetComponentData(station, new Health { healthAmount = healthAmount, healthAmountMax = 100 });
        }

        private void SetBravery(float bravery)
        {
            DynamicBuffer<PersonalityAttributes> personality = testWorld.EntityManager.GetBuffer<PersonalityAttributes>(engineer);
            personality.Clear();
            personality.Add(new PersonalityAttributes { personality = PersonalityTypes.Bravery, value = bravery });
        }

        private void RunOneFrame()
        {
            SystemHandle handle = testWorld.GetOrCreateSystem<RivalEngineerAwarenessSystem>();
            handle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
        }
    }
}
