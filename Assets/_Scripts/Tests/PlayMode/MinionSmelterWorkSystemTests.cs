using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MinionSmelterWorkSystemTests
    {
        private const int WorkerLoad = ConstGameData.Gathering.SMELTER_WORKER_LOAD;

        private static readonly float3 SmelterPosition = new float3(10f, 0f, 0f);
        private static readonly float3 BesideTheSmelter = new float3(11.5f, 0f, 0f);

        private World testWorld;
        private Entity player;
        private Entity station;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MinionSmelterWorkSystemTests");
            brainLibraryBlob = BuildBrainLibrary();
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            testWorld.SetTime(new TimeData(10.0, 0.1f));

            player = entityManager.CreateEntity(
                typeof(Player), typeof(LocalTransform), typeof(ResourceChangeRequest), typeof(ResourceStack), typeof(PlayerWorkstationLink));
            station = entityManager.CreateEntity(typeof(Workstation), typeof(LocalTransform));
            entityManager.SetComponentData(station, LocalTransform.Identity);
            entityManager.SetComponentData(station, new Workstation { ownerPlayer = player });
            entityManager.SetComponentData(player, new PlayerWorkstationLink { workstation = station });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
        }

        [Test]
        public void AssignedZombie_FetchesFromStorage_FeedsTheHopper_AndBringsTheScrapBack()
        {
            SetStorage(4, 20);
            Entity smelter = CreateSmelter(0, 0, 2);
            Entity minion = CreateMinion(BesideTheSmelter);
            Assign(minion, smelter);

            RunWorkSystem();
            Assert.AreEqual(GatherPhase.SmelterStorageTrip, OrderOf(minion).phase);
            Assert.AreEqual(0, PileOf(smelter));

            RunWorkSystem();
            AssertWalksTo(minion, float3.zero);

            MoveTo(minion, float3.zero);
            RunWorkSystem();
            Assert.AreEqual(2, QueuedChange(ResourceType.ScrapMetal));
            Assert.AreEqual(-4, QueuedChange(ResourceType.Ore));
            Assert.AreEqual(-4, QueuedChange(ResourceType.Wood), "Only the wood the ore needs");
            SetStorage(0, 16);

            RunWorkSystem();
            AssertWalksTo(minion, SmelterPosition - new float3(ConstGameData.Minions.SMELTER_WORK_SPOT_DISTANCE_METRES, 0f, 0f)); // storage side, not inside it

            MoveTo(minion, BesideTheSmelter);
            RunWorkSystem();
            Assert.AreEqual(4, SmelterOf(smelter).oreInHopper);
            Assert.AreEqual(4, SmelterOf(smelter).woodInHopper);
            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(minion).phase);
        }

        [Test]
        public void NothingToSmelt_WaitsAtTheSmelter_UntilOreArrives()
        {
            SetStorage(0, 20);
            Entity smelter = CreateSmelter(0, 0, 0);
            Entity minion = CreateMinion(BesideTheSmelter);
            Assign(minion, smelter);

            RunWorkSystem();
            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(minion).phase);
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<UtilityActions>(minion).Length);

            SetStorage(1, 20);
            RunWorkSystem();
            Assert.AreEqual(GatherPhase.SmelterStorageTrip, OrderOf(minion).phase);
        }

        [TestCase(false, Description = "Re-ordered")]
        [TestCase(true, Description = "Killed")]
        public void LosingTheWorkerMidTrip_PutsItsLoadBack(bool killed)
        {
            SetStorage(0, 0);
            Entity smelter = CreateSmelter(1, 1, 0);
            Entity minion = CreateMinion(new float3(5f, 0f, 0f));
            Assign(minion, smelter);
            Smelter loadedSmelter = SmelterOf(smelter);
            loadedSmelter.oreWithWorker = 2;
            loadedSmelter.woodWithWorker = 3;
            loadedSmelter.scrapWithWorker = 4;
            testWorld.EntityManager.SetComponentData(smelter, loadedSmelter);

            if (killed) testWorld.EntityManager.SetComponentEnabled<Dead>(minion, true);
            else GatherOrderWriter.EndGather(testWorld.EntityManager, minion);
            RunWorkSystem();

            Assert.AreEqual(Entity.Null, SmelterOf(smelter).worker);
            Assert.AreEqual(3, SmelterOf(smelter).oreInHopper);
            Assert.AreEqual(4, SmelterOf(smelter).woodInHopper);
            Assert.AreEqual(4, PileOf(smelter));
            Assert.AreEqual(0, SmelterOf(smelter).scrapWithWorker);
            Assert.AreEqual(GatherPhase.None, OrderOf(minion).phase);
        }

        [Test]
        public void AssigningAGroup_TakesOnlyTheNearest_AndReplacesTheOldWorker()
        {
            Entity smelter = CreateSmelter(0, 0, 0);
            Entity oldWorker = CreateMinion(BesideTheSmelter);
            Assign(oldWorker, smelter);
            Entity farMinion = CreateMinion(new float3(30f, 0f, 0f));
            Entity nearMinion = CreateMinion(new float3(13f, 0f, 0f));

            NativeArray<Entity> group = new NativeArray<Entity>(new[] { farMinion, nearMinion }, Allocator.Temp);
            Assert.IsTrue(GatherOrderWriter.AssignSmelterWorker(testWorld.EntityManager, group, player, smelter));
            group.Dispose();

            Assert.AreEqual(nearMinion, SmelterOf(smelter).worker);
            Assert.AreEqual(GatherPhase.TendingSmelter, OrderOf(nearMinion).phase);
            Assert.AreEqual(GatherPhase.None, OrderOf(farMinion).phase);
            Assert.AreEqual(GatherPhase.None, OrderOf(oldWorker).phase);
        }

        [Test]
        public void TwoWorkersAtStorageTogether_NeverTakeTheSameOre()
        {
            SetStorage(WorkerLoad, 50);
            Entity firstSmelter = CreateSmelter(0, 0, 0);
            Entity secondSmelter = CreateSmelter(0, 0, 0);
            Entity firstMinion = CreateMinion(BesideTheSmelter);
            Entity secondMinion = CreateMinion(BesideTheSmelter);
            Assign(firstMinion, firstSmelter);
            Assign(secondMinion, secondSmelter);
            RunWorkSystem();
            Assert.AreEqual(GatherPhase.SmelterStorageTrip, OrderOf(secondMinion).phase);

            MoveTo(firstMinion, float3.zero);
            MoveTo(secondMinion, float3.zero);
            RunWorkSystem();

            Assert.AreEqual(-WorkerLoad, QueuedChange(ResourceType.Ore));
        }

        private void Assign(Entity minion, Entity smelter)
        {
            NativeArray<Entity> single = new NativeArray<Entity>(new[] { minion }, Allocator.Temp);
            Assert.IsTrue(GatherOrderWriter.AssignSmelterWorker(testWorld.EntityManager, single, player, smelter));
            single.Dispose();
        }

        // Also clears the queue, standing in for ResourceChangeSystem having applied it.
        private void SetStorage(int ore, int wood)
        {
            DynamicBuffer<ResourceStack> stack = testWorld.EntityManager.GetBuffer<ResourceStack>(player);
            stack.Clear();
            stack.Add(new ResourceStack { resourceType = ResourceType.Ore, amount = ore });
            stack.Add(new ResourceStack { resourceType = ResourceType.Wood, amount = wood });
            testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Clear();
        }

        private int QueuedChange(ResourceType resourceType)
        {
            DynamicBuffer<ResourceChangeRequest> requests = testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player);
            int total = 0;
            for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
                if (requests[requestIndex].resourceType == resourceType) total += requests[requestIndex].value;
            return total;
        }

        private Entity CreateSmelter(int oreInHopper, int woodInHopper, int scrapInPile)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity smelter = entityManager.CreateEntity(typeof(Smelter), typeof(ResourceNode), typeof(KeepWhenEmptied), typeof(LocalTransform));
            entityManager.SetComponentData(smelter, LocalTransform.FromPosition(SmelterPosition));
            entityManager.SetComponentData(smelter, new Smelter { oreInHopper = oreInHopper, woodInHopper = woodInHopper });
            entityManager.SetComponentData(smelter, new ResourceNode
            {
                resourceType = ResourceType.ScrapMetal, remaining = scrapInPile, harvestSeconds = 3f, loadPerTrip = 1,
            });
            return smelter;
        }

        private Entity CreateMinion(float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity minion = entityManager.CreateEntity(
                typeof(PlayerUnitBrain), typeof(Dead), typeof(MinionGatherOrder), typeof(LocalTransform), typeof(UnitData), typeof(UtilityActions));
            entityManager.SetComponentEnabled<Dead>(minion, false);
            entityManager.SetComponentData(minion, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(minion, new UnitData { unitType = UnitType.MaleCitizen });
            return minion;
        }

        private void MoveTo(Entity minion, float3 position)
        {
            testWorld.EntityManager.SetComponentData(minion, LocalTransform.FromPosition(position));
        }

        private void AssertWalksTo(Entity minion, float3 expectedDestination)
        {
            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(minion);
            Assert.Greater(actions.Length, 0);
            Assert.Less(math.distance(expectedDestination, actions[actions.Length - 1].targetPosition), 0.001f);
        }

        private MinionGatherOrder OrderOf(Entity minion)
        {
            return testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
        }

        private Smelter SmelterOf(Entity smelter)
        {
            return testWorld.EntityManager.GetComponentData<Smelter>(smelter);
        }

        private int PileOf(Entity smelter)
        {
            return testWorld.EntityManager.GetComponentData<ResourceNode>(smelter).remaining;
        }

        private void RunWorkSystem()
        {
            testWorld.GetOrCreateSystem<MinionSmelterWorkSystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private static BlobAssetReference<BrainLibraryBlob> BuildBrainLibrary()
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob root = ref builder.ConstructRoot<BrainLibraryBlob>();

            int brainCount = BlobLibraryUtils.EnumCount<UnitType>();
            BlobBuilderArray<BrainBlob> brainsBuilder = builder.Allocate(ref root.brains, brainCount);
            for (int brainIndex = 0; brainIndex < brainCount; brainIndex++)
            {
                brainsBuilder[brainIndex].unitType = (UnitType)brainIndex;
                if ((UnitType)brainIndex == UnitType.MaleCitizen)
                {
                    BlobBuilderArray<int> actionDefIndices =
                        builder.Allocate(ref brainsBuilder[brainIndex].actionDefIndices, 1);
                    actionDefIndices[0] = 0;
                }
                else
                {
                    builder.Allocate(ref brainsBuilder[brainIndex].actionDefIndices, 0);
                }
            }

            BlobBuilderArray<ActionDefBlob> actionDefsBuilder = builder.Allocate(ref root.actionDefs, 1);
            actionDefsBuilder[0].actionType = ActionType.Wander;
            builder.Allocate(ref actionDefsBuilder[0].considerations, 0);

            BlobAssetReference<BrainLibraryBlob> blob =
                builder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            builder.Dispose();
            return blob;
        }
    }
}
