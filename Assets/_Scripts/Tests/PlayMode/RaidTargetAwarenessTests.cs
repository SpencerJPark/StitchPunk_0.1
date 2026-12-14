using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class RaidTargetAwarenessTests
    {
        private const float DEFEND_WITHIN_METRES = 4f;

        private World testWorld;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
        private BlobAssetReference<UnitLibraryBlob> unitLibraryBlob;
        private BlobAssetReference<AttackLibraryBlob> attackLibraryBlob;
        private Entity raider;
        private Entity station;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("RaidTargetAwarenessTests");
            testWorld.SetTime(new TimeData(10.0, 0.05f));
            EntityManager entityManager = testWorld.EntityManager;

            int brainCount = (int)UnitType.Bandit + 1;
            BlobBuilder brainBuilder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob brainRoot = ref brainBuilder.ConstructRoot<BrainLibraryBlob>();
            BlobBuilderArray<BrainBlob> brains = brainBuilder.Allocate(ref brainRoot.brains, brainCount);
            for (int index = 0; index < brainCount; index++)
                brainBuilder.Allocate(ref brains[index].actionDefIndices, 0);
            BlobBuilderArray<int> banditDefIndices = brainBuilder.Allocate(ref brains[(int)UnitType.Bandit].actionDefIndices, 1);
            banditDefIndices[0] = 0;
            BlobBuilderArray<ActionDefBlob> actionDefs = brainBuilder.Allocate(ref brainRoot.actionDefs, 1);
            actionDefs[0].actionType = ActionType.MeleeContinuous;
            actionDefs[0].behavior = BehaviorType.MeleeContinuous;
            brainBuilder.Allocate(ref actionDefs[0].considerations, 0);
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

            station = entityManager.CreateEntity(typeof(Health), typeof(LocalTransform));
            entityManager.SetComponentData(station, new Health { healthAmount = 100, healthAmountMax = 100 });
            entityManager.SetComponentData(station, LocalTransform.FromPosition(new float3(30f, 0f, 0f)));

            raider = entityManager.CreateEntity(
                typeof(RaidAttacker), typeof(UtilityBrain), typeof(UnitData), typeof(Dead), typeof(LocalTransform));
            entityManager.AddBuffer<UtilityActions>(raider);
            entityManager.AddBuffer<Motivation>(raider);
            entityManager.SetComponentEnabled<Dead>(raider, false);
            entityManager.SetComponentData(raider, new RaidAttacker
            {
                targetWorkstation = station,
                defendWithinMetres = DEFEND_WITHIN_METRES,
            });
            entityManager.SetComponentData(raider, new UtilityBrain { unitType = UnitType.Bandit });
            entityManager.SetComponentData(raider, new UnitData { unitType = UnitType.Bandit });
            entityManager.SetComponentData(raider, LocalTransform.FromPosition(float3.zero));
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
        public void RaiderGetsAttackOptionOnLivingStation()
        {
            RunRaidTargetAwareness();

            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(raider);
            Assert.AreEqual(1, actions.Length);
            Assert.AreEqual(ActionType.MeleeContinuous, actions[0].actionType);
            Assert.AreEqual(station, actions[0].targetEntity);
        }

        [Test]
        public void RaiderDropsFarHostileButKeepsNearOne()
        {
            Entity farHostile = AddHostileOption(20f);
            Entity nearHostile = AddHostileOption(2f);

            RunRaidTargetAwareness();

            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(raider);
            Assert.IsFalse(HasOptionTargeting(actions, farHostile), "far hostile must be dropped");
            Assert.IsTrue(HasOptionTargeting(actions, nearHostile), "near hostile must be kept");
            Assert.IsTrue(HasOptionTargeting(actions, station), "station option must be present");
        }

        [Test]
        public void RaiderIgnoresBrokenStation()
        {
            testWorld.EntityManager.SetComponentData(station, new Health { healthAmount = 0, healthAmountMax = 100 });
            Entity farHostile = AddHostileOption(20f);

            RunRaidTargetAwareness();

            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(raider);
            Assert.IsTrue(HasOptionTargeting(actions, farHostile), "far hostile must be kept");
            Assert.IsFalse(HasOptionTargeting(actions, station), "no option may target a broken station");
        }

        private Entity AddHostileOption(float distanceFromRaider)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity hostile = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.SetComponentData(hostile, LocalTransform.FromPosition(new float3(0f, 0f, distanceFromRaider)));
            entityManager.GetBuffer<UtilityActions>(raider).Add(new UtilityActions
            {
                actionType = ActionType.MeleeContinuous,
                targetEntity = hostile,
                actionDefIndex = 0,
            });
            return hostile;
        }

        private static bool HasOptionTargeting(DynamicBuffer<UtilityActions> actions, Entity target)
        {
            for (int index = 0; index < actions.Length; index++)
            {
                if (actions[index].targetEntity == target) return true;
            }
            return false;
        }

        private void RunRaidTargetAwareness()
        {
            SystemHandle handle = testWorld.GetOrCreateSystem<RaidTargetAwarenessSystem>();
            handle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
