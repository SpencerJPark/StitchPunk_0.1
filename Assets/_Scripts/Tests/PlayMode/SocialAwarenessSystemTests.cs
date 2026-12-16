using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class SocialAwarenessSystemTests
    {
        private World testWorld;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
        private BlobAssetReference<UnitLibraryBlob> unitLibraryBlob;
        private Entity talker;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SocialAwarenessSystemTests");
            testWorld.SetTime(new TimeData(10.0, 0.05f));
            EntityManager entityManager = testWorld.EntityManager;

            int brainCount = (int)UnitType.Bandit + 1;
            BlobBuilder brainBuilder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob brainRoot = ref brainBuilder.ConstructRoot<BrainLibraryBlob>();
            BlobBuilderArray<BrainBlob> brains = brainBuilder.Allocate(ref brainRoot.brains, brainCount);
            for (int index = 0; index < brainCount - 1; index++)
                brainBuilder.Allocate(ref brains[index].actionDefIndices, 0);
            BlobBuilderArray<int> talkerDefIndices = brainBuilder.Allocate(ref brains[(int)UnitType.Bandit].actionDefIndices, 1);
            talkerDefIndices[0] = 0;
            BlobBuilderArray<ActionDefBlob> actionDefs = brainBuilder.Allocate(ref brainRoot.actionDefs, 1);
            actionDefs[0].actionType = ActionType.Talk;
            actionDefs[0].behavior = BehaviorType.Talk;
            brainBuilder.Allocate(ref actionDefs[0].considerations, 0);
            brainLibraryBlob = brainBuilder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            brainBuilder.Dispose();

            BlobBuilder unitBuilder = new BlobBuilder(Allocator.Temp);
            ref UnitLibraryBlob unitRoot = ref unitBuilder.ConstructRoot<UnitLibraryBlob>();
            BlobBuilderArray<UnitDataBlob> units = unitBuilder.Allocate(ref unitRoot.units, 1);
            units[0].unitType = UnitType.Bandit;
            BlobBuilderArray<FactionType> socialFactions = unitBuilder.Allocate(ref units[0].socialFactions, 1);
            socialFactions[0] = FactionType.Citizens;
            unitLibraryBlob = unitBuilder.CreateBlobAssetReference<UnitLibraryBlob>(Allocator.Persistent);
            unitBuilder.Dispose();

            entityManager.CreateEntity(typeof(GameSceneTag));
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            entityManager.AddComponentData(entityManager.CreateEntity(), new UnitDataLibrary { library = unitLibraryBlob });

            talker = entityManager.CreateEntity(
                typeof(UtilityBrain), typeof(ActionRequest), typeof(Awareness), typeof(LocalTransform), typeof(StateMachine),
                typeof(Dead), typeof(CutsceneActor));
            entityManager.AddBuffer<RecentInteraction>(talker);
            entityManager.AddBuffer<UtilityActions>(talker);
            entityManager.SetComponentEnabled<Dead>(talker, false);
            entityManager.SetComponentEnabled<CutsceneActor>(talker, false);
            entityManager.SetComponentData(talker, new UtilityBrain { unitType = UnitType.Bandit });
            entityManager.SetComponentData(talker, new Awareness { range = 20f });
            entityManager.SetComponentData(talker, LocalTransform.FromPosition(float3.zero));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
            if (unitLibraryBlob.IsCreated) unitLibraryBlob.Dispose();
        }

        [Test]
        public void ANearerWagonIsPassedOverForAPersonFartherAway()
        {
            CreateCitizenAt(new float3(2f, 0f, 0f));
            Entity person = CreateCitizenAt(new float3(6f, 0f, 0f));
            testWorld.EntityManager.AddComponentData(person, new StateMachine());

            RunOneFrame();

            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(talker);
            Assert.AreEqual(1, actions.Length);
            Assert.AreEqual(person, actions[0].targetEntity);
        }

        [Test]
        public void AWagonAloneGivesNobodyToTalkTo()
        {
            CreateCitizenAt(new float3(2f, 0f, 0f));

            RunOneFrame();

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<UtilityActions>(talker).Length);
        }

        [Test]
        public void ThePlayerCanBeTalkedToWithoutAStateMachine()
        {
            Entity player = CreateCitizenAt(new float3(2f, 0f, 0f));
            testWorld.EntityManager.AddComponentData(player, new Player());

            RunOneFrame();

            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(talker);
            Assert.AreEqual(1, actions.Length);
            Assert.AreEqual(player, actions[0].targetEntity);
        }

        private Entity CreateCitizenAt(float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity citizen = entityManager.CreateEntity(typeof(Faction), typeof(LocalTransform));
            entityManager.SetComponentData(citizen, new Faction { factionType = FactionType.Citizens });
            entityManager.SetComponentData(citizen, LocalTransform.FromPosition(position));
            return citizen;
        }

        private void RunOneFrame()
        {
            testWorld.GetOrCreateSystem<FactionSpatialIndexSystem>().Update(testWorld.Unmanaged);
            testWorld.GetOrCreateSystem<SocialAwarenessSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
