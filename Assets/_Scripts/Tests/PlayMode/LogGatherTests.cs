using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class LogGatherTests
    {
        private World testWorld;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("LogGatherTests");
            brainLibraryBlob = BuildBrainLibrary();
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            // Creating the ECB system registers the singleton the gather system asks for.
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            testWorld.SetTime(new TimeData(10.0, 3.5f));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
        }


        [Test]
        public void ZombieChop_ToFullProgress_TopplesTheTree_AndKeepsTheZombieWaiting()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity tree = CreateTree(new float3(20f, 0f, 0f), 2, TreeFellingPhase.Standing);
            SetHarvestSeconds(tree, 1f);
            Entity minion = CreateMinion(new float3(20.5f, 0f, 0f), station, tree, GatherPhase.Harvesting);

            RunGatherSystem();

            TreeFelling treeFelling = testWorld.EntityManager.GetComponentData<TreeFelling>(tree);
            Assert.AreEqual(TreeFellingPhase.Toppling, treeFelling.phase);
            Assert.AreEqual(0, testWorld.EntityManager.GetComponentData<ResourceNode>(tree).remaining);
            Assert.AreEqual(2, treeFelling.woodForLogs);
            MinionGatherOrder order = testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
            Assert.AreEqual(GatherPhase.Harvesting, order.phase);
            Assert.AreEqual(tree, order.node);
            Assert.AreEqual(0, order.carriedAmount);
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length);

            RunGatherSystem();

            order = testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
            Assert.AreEqual(GatherPhase.Harvesting, order.phase);
            Assert.AreEqual(tree, order.node);
            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length);
        }

        [Test]
        public void ZombieChop_BelowFullProgress_DoesNotTopple()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity tree = CreateTree(new float3(20f, 0f, 0f), 10, TreeFellingPhase.Standing);
            SetHarvestSeconds(tree, 3f);
            CreateMinion(new float3(20.5f, 0f, 0f), station, tree, GatherPhase.Harvesting);

            RunGatherSystem();

            TreeFelling treeFelling = testWorld.EntityManager.GetComponentData<TreeFelling>(tree);
            Assert.AreEqual(TreeFellingPhase.Standing, treeFelling.phase);
            Assert.AreEqual(3.5f / 3f, treeFelling.choppedWood, 0.001f);
            Assert.AreEqual(10, testWorld.EntityManager.GetComponentData<ResourceNode>(tree).remaining);
        }

        [Test]
        public void Harvesting_ALog_PicksItUpWhole_AndHeadsToStation()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity log = CreateLog(new float3(20f, 0f, 0f), 4);
            Entity minion = CreateMinion(new float3(20.5f, 0f, 0f), station, log, GatherPhase.Harvesting);

            RunGatherSystem();
            PlayBackEndSimulationCommandBuffers();

            MinionGatherOrder order = testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
            Assert.AreEqual(4, order.carriedAmount);
            Assert.AreEqual(log, order.carriedLog);
            Assert.AreEqual(GatherPhase.ToStation, order.phase);
            Assert.IsTrue(testWorld.EntityManager.Exists(log));
            Assert.AreEqual(0, testWorld.EntityManager.GetComponentData<ResourceNode>(log).remaining);
            Assert.AreEqual(minion, testWorld.EntityManager.GetComponentData<LogPiece>(log).carrier);
        }

        [Test]
        public void ToStation_WithALog_DeliversItsWood_AndDestroysTheLog()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity log = CreateLog(new float3(0.5f, 1.3f, 0f), 4);
            Entity minion = CreateMinion(new float3(0.5f, 0f, 0f), station, log, GatherPhase.ToStation);
            SetCarriedLog(minion, log, 4);
            testWorld.EntityManager.SetComponentData(log, new ResourceNode { resourceType = ResourceType.Wood, remaining = 0, harvestSeconds = 0.6f, loadPerTrip = 1 });
            testWorld.EntityManager.SetComponentData(log, new LogPiece { woodAmount = 4, carrier = minion });

            RunGatherSystem();
            PlayBackEndSimulationCommandBuffers();

            DynamicBuffer<ResourceChangeRequest> requests = testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.Wood, requests[0].resourceType);
            Assert.AreEqual(4, requests[0].value);
            Assert.AreEqual(Entity.Null, testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion).carriedLog);
            Assert.IsFalse(testWorld.EntityManager.Exists(log));
        }

        [Test]
        public void FelledTree_WithLogsNearby_RetargetsALogBeforeTheNextTree()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity felledTree = CreateTree(new float3(20f, 0f, 0f), 0, TreeFellingPhase.Felled);
            CreateTree(new float3(22f, 0f, 0f), 5, TreeFellingPhase.Standing);
            Entity log = CreateLog(new float3(24f, 0f, 0f), 3);
            Entity minion = CreateMinion(new float3(10f, 0f, 0f), station, felledTree, GatherPhase.ToNode);

            RunGatherSystem();

            Assert.AreEqual(log, testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion).node);
        }

        [Test]
        public void FelledTree_LogsGone_MovesOnToTheNextTree()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity felledTree = CreateTree(new float3(20f, 0f, 0f), 0, TreeFellingPhase.Felled);
            Entity nextTree = CreateTree(new float3(22f, 0f, 0f), 5, TreeFellingPhase.Standing);
            Entity minion = CreateMinion(new float3(10f, 0f, 0f), station, felledTree, GatherPhase.ToNode);

            RunGatherSystem();

            MinionGatherOrder order = testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
            Assert.AreEqual(nextTree, order.node);
            Assert.AreEqual(GatherPhase.ToNode, order.phase);
        }

        [Test]
        public void LogCarry_OrderCancelled_DropsTheLogWithItsWood()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity log = CreateLog(new float3(5f, 1.3f, 0f), 3);
            Entity minion = CreateMinion(new float3(5f, 0f, 0f), station, log, GatherPhase.None);
            SetCarriedLog(minion, log, 0);
            testWorld.EntityManager.SetComponentData(log, new ResourceNode { resourceType = ResourceType.Wood, remaining = 0, harvestSeconds = 0.6f, loadPerTrip = 1 });
            testWorld.EntityManager.SetComponentData(log, new LogPiece { woodAmount = 3, carrier = minion });

            RunLogCarrySystem();

            Assert.AreEqual(Entity.Null, testWorld.EntityManager.GetComponentData<LogPiece>(log).carrier);
            Assert.AreEqual(3, testWorld.EntityManager.GetComponentData<ResourceNode>(log).remaining);
            Assert.AreEqual(0f, testWorld.EntityManager.GetComponentData<LocalTransform>(log).Position.y, 0.001f);
        }

        [Test]
        public void LogCarry_WhileCarrying_FollowsTheZombie()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity log = CreateLog(new float3(0f, 0f, 0f), 3);
            Entity minion = CreateMinion(new float3(7f, 0f, 2f), station, log, GatherPhase.ToStation);
            SetCarriedLog(minion, log, 3);
            testWorld.EntityManager.SetComponentData(log, new ResourceNode { resourceType = ResourceType.Wood, remaining = 0, harvestSeconds = 0.6f, loadPerTrip = 1 });
            testWorld.EntityManager.SetComponentData(log, new LogPiece { woodAmount = 3, carrier = minion });

            RunLogCarrySystem();

            float3 logPosition = testWorld.EntityManager.GetComponentData<LocalTransform>(log).Position;
            Assert.Less(math.distance(new float3(7f, 1.3f, 2f), logPosition), 0.001f);
            Assert.AreEqual(minion, testWorld.EntityManager.GetComponentData<LogPiece>(log).carrier);
            Assert.AreEqual(0, testWorld.EntityManager.GetComponentData<ResourceNode>(log).remaining);
        }

        [Test]
        public void FullLoop_ChopTopplesTree_ThenZombieRetargetsToTheLandedLogs()
        {
            Entity player = CreatePlayer();
            Entity station = CreateStation(player, float3.zero);
            Entity tree = CreateTree(new float3(20f, 0f, 0f), 2, TreeFellingPhase.Standing);
            SetHarvestSeconds(tree, 1f);
            Entity minion = CreateMinion(new float3(20.5f, 0f, 0f), station, tree, GatherPhase.Harvesting);

            RunGatherSystem();
            Assert.AreEqual(TreeFellingPhase.Toppling, testWorld.EntityManager.GetComponentData<TreeFelling>(tree).phase);

            // The landing is another system's job; stand in for it.
            Entity firstLog = CreateLog(new float3(21f, 0f, 0f), 1);
            Entity secondLog = CreateLog(new float3(22f, 0f, 0f), 1);
            TreeFelling treeFelling = testWorld.EntityManager.GetComponentData<TreeFelling>(tree);
            treeFelling.phase = TreeFellingPhase.Felled;
            testWorld.EntityManager.SetComponentData(tree, treeFelling);

            RunGatherSystem();
            RunGatherSystem();

            Entity targetNode = testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion).node;
            Assert.IsTrue(targetNode == firstLog || targetNode == secondLog);
        }

        private Entity CreateTree(float3 position, int remaining, TreeFellingPhase phase)
        {
            Entity tree = CreateNode(ResourceType.Wood, position, remaining);
            testWorld.EntityManager.AddComponentData(tree, new TreeFelling { phase = phase });
            return tree;
        }

        private Entity CreateLog(float3 position, int woodAmount)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity log = CreateNode(ResourceType.Wood, position, woodAmount);
            ResourceNode logNode = entityManager.GetComponentData<ResourceNode>(log);
            logNode.harvestSeconds = 0.6f;
            entityManager.SetComponentData(log, logNode);
            entityManager.AddComponentData(log, new LogPiece { woodAmount = woodAmount, carrier = Entity.Null });
            return log;
        }

        private void SetCarriedLog(Entity minion, Entity log, int carriedAmount)
        {
            MinionGatherOrder order = testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
            order.carriedLog = log;
            order.carriedAmount = carriedAmount;
            testWorld.EntityManager.SetComponentData(minion, order);
        }

        private void RunLogCarrySystem()
        {
            testWorld.GetOrCreateSystem<LogCarrySystem>().Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private void SetHarvestSeconds(Entity node, float harvestSeconds)
        {
            ResourceNode resourceNode = testWorld.EntityManager.GetComponentData<ResourceNode>(node);
            resourceNode.harvestSeconds = harvestSeconds;
            testWorld.EntityManager.SetComponentData(node, resourceNode);
        }

        private void SetOrderResourceType(Entity minion, ResourceType resourceType)
        {
            MinionGatherOrder order = testWorld.EntityManager.GetComponentData<MinionGatherOrder>(minion);
            order.resourceType = resourceType;
            testWorld.EntityManager.SetComponentData(minion, order);
        }

        private void RunGatherSystem()
        {
            SystemHandle gatherHandle = testWorld.GetOrCreateSystem<MinionGatherSystem>();
            gatherHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        // The job destroys emptied nodes through the EndSimulation ECB; play it back to observe the destroy.
        private void PlayBackEndSimulationCommandBuffers()
        {
            testWorld.GetExistingSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
        }

        private Entity CreatePlayer()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform), typeof(ResourceChangeRequest));
            entityManager.SetComponentData(player, LocalTransform.Identity);
            return player;
        }

        private Entity CreateStation(Entity player, float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity station = entityManager.CreateEntity(typeof(Workstation), typeof(LocalTransform));
            entityManager.SetComponentData(station, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(station, new Workstation { ownerPlayer = player });
            return station;
        }

        private Entity CreateNode(ResourceType resourceType, float3 position, int remaining)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity node = entityManager.CreateEntity(typeof(ResourceNode), typeof(LocalTransform));
            entityManager.SetComponentData(node, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(node, new ResourceNode
            {
                resourceType = resourceType,
                remaining = remaining,
                harvestSeconds = 3f,
                loadPerTrip = 1,
            });
            return node;
        }

        private Entity CreateMinion(float3 position, Entity station, Entity node, GatherPhase phase)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity minion = entityManager.CreateEntity(
                typeof(PlayerUnitBrain), typeof(UtilityBrain), typeof(Dead), typeof(MinionGatherOrder),
                typeof(LocalTransform), typeof(UnitData), typeof(UtilityActions));
            entityManager.SetComponentEnabled<UtilityBrain>(minion, false);
            entityManager.SetComponentEnabled<Dead>(minion, false);
            entityManager.SetComponentData(minion, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(minion, new UnitData { unitType = UnitType.MaleCitizen });
            entityManager.SetComponentData(minion, new MinionGatherOrder
            {
                phase = phase,
                node = node,
                resourceType = ResourceType.Wood,
                station = station,
                lastIssuedDestination = new float3(1000f, 0f, 1000f),
            });
            if (phase == GatherPhase.ToNode && entityManager.HasComponent<ResourceNode>(node))
            {
                MinionGatherOrder order = entityManager.GetComponentData<MinionGatherOrder>(minion);
                order.lastIssuedDestination = entityManager.GetComponentData<LocalTransform>(node).Position;
                entityManager.SetComponentData(minion, order);
            }
            return minion;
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
