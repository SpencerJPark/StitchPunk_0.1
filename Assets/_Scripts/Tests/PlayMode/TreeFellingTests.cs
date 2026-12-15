using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class TreeFellingTests
    {
        private const float Tolerance = 0.001f;

        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("TreeFellingTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            while (CommandFeedback.TryDequeue(out string message)) { }
        }

        [Test]
        public void ToppleLands_SpawnsTwoOrThreeLogs_WhoseWoodSumsToTheTree()
        {
            Entity tree = CreateTopplingTree(10, new float3(20f, 0f, 0f));

            RunSystem<TreeFellingSystem>(0.7f);

            EntityManager entityManager = testWorld.EntityManager;
            TreeFelling treeFelling = entityManager.GetComponentData<TreeFelling>(tree);
            Assert.AreEqual(TreeFellingPhase.Felled, treeFelling.phase);
            Assert.AreEqual(0, treeFelling.woodForLogs);

            EntityQuery logQuery = entityManager.CreateEntityQuery(typeof(LogPiece), typeof(ResourceNode), typeof(LocalTransform));
            NativeArray<LogPiece> logPieces = logQuery.ToComponentDataArray<LogPiece>(Allocator.Temp);
            NativeArray<ResourceNode> logNodes = logQuery.ToComponentDataArray<ResourceNode>(Allocator.Temp);
            NativeArray<LocalTransform> logTransforms = logQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            Assert.GreaterOrEqual(logPieces.Length, 2);
            Assert.LessOrEqual(logPieces.Length, 3);
            int totalWood = 0;
            for (int logIndex = 0; logIndex < logPieces.Length; logIndex++)
            {
                totalWood += logNodes[logIndex].remaining;
                Assert.AreEqual(logNodes[logIndex].remaining, logPieces[logIndex].woodAmount);
                Assert.Greater(logTransforms[logIndex].Position.x, 20f);
            }

            Assert.AreEqual(10, totalWood);
            logPieces.Dispose();
            logNodes.Dispose();
            logTransforms.Dispose();
        }

        [Test]
        public void ToppleNotYetLanded_SpawnsNothing()
        {
            Entity tree = CreateTopplingTree(10, new float3(20f, 0f, 0f));

            RunSystem<TreeFellingSystem>(0.3f);

            EntityManager entityManager = testWorld.EntityManager;
            TreeFelling treeFelling = entityManager.GetComponentData<TreeFelling>(tree);
            Assert.AreEqual(TreeFellingPhase.Toppling, treeFelling.phase);
            Assert.AreEqual(0.3f, treeFelling.toppleElapsedSeconds, Tolerance);
            EntityQuery logQuery = entityManager.CreateEntityQuery(typeof(LogPiece));
            Assert.AreEqual(0, logQuery.CalculateEntityCount());
        }

        [Test]
        public void PlayerChop_ToFullProgress_StartsTheTopple()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity tree = entityManager.CreateEntity();
            entityManager.AddComponentData(tree, new ResourceNode { resourceType = ResourceType.Wood, remaining = 2 });
            entityManager.AddComponentData(tree, new TreeFelling { phase = TreeFellingPhase.Standing });
            entityManager.AddComponentData(tree, LocalTransform.FromPosition(new float3(5f, 0f, 0f)));
            Entity player = CreatePlayer(tree);

            RunSystem<PlayerHarvestSystem>(0.5f, 7);

            Assert.AreEqual(TreeFellingPhase.Standing, entityManager.GetComponentData<TreeFelling>(tree).phase);
            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(player).Length);

            RunSystem<PlayerHarvestSystem>(0.5f, 1);

            TreeFelling treeFelling = entityManager.GetComponentData<TreeFelling>(tree);
            Assert.AreEqual(TreeFellingPhase.Toppling, treeFelling.phase);
            Assert.AreEqual(0, entityManager.GetComponentData<ResourceNode>(tree).remaining);
            Assert.AreEqual(2, treeFelling.woodForLogs);
            Assert.Greater(treeFelling.fallDirection.x, 0.99f);
            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(player).Length);
            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerHarvest>(player));
        }

        [Test]
        public void PlayerPressE_OnLog_TakesItsWoodAndRemovesIt()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity log = entityManager.CreateEntity();
            entityManager.AddComponentData(log, new ResourceNode { resourceType = ResourceType.Wood, remaining = 4 });
            entityManager.AddComponentData(log, new LogPiece { woodAmount = 4, carrier = Entity.Null });
            Entity player = CreatePlayer(log);

            RunSystem<PlayerHarvestSystem>(0.5f, 1);

            DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(player);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.Wood, requests[0].resourceType);
            Assert.AreEqual(4, requests[0].value);
            Assert.IsFalse(entityManager.Exists(log));
        }

        [Test]
        public void Presentation_TopplingTree_TipsTheWholeCardTowardTheFall_ThenHidesIt()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity node = entityManager.CreateEntity();
            entityManager.AddComponentData(node, new ResourceNode { resourceType = ResourceType.Wood, remaining = 0 });
            entityManager.AddComponentData(node, new TreeFelling
            {
                phase = TreeFellingPhase.Toppling,
                toppleElapsedSeconds = ConstGameData.Gathering.TREE_TOPPLE_SECONDS,
                fallDirection = new float3(0f, 0f, 1f),
            });
            Entity wholePart = CreateVisualPart(node, 0);
            Entity stumpPart = CreateVisualPart(node, 1);

            RunPresentation();

            Assert.AreEqual(0f, entityManager.GetComponentData<LocalToWorld>(wholePart).Value.c1.x, Tolerance);
            Assert.AreEqual(0f, entityManager.GetComponentData<LocalToWorld>(wholePart).Value.c1.y, Tolerance);
            Assert.AreEqual(1f, entityManager.GetComponentData<LocalToWorld>(wholePart).Value.c1.z, Tolerance);
            Assert.AreEqual(1f, entityManager.GetComponentData<LocalToWorld>(stumpPart).Value.c1.y, Tolerance);

            TreeFelling treeFelling = entityManager.GetComponentData<TreeFelling>(node);
            treeFelling.phase = TreeFellingPhase.Felled;
            entityManager.SetComponentData(node, treeFelling);
            RunPresentation();

            Assert.Less(math.length(entityManager.GetComponentData<LocalToWorld>(wholePart).Value.c1.xyz), 0.01f);
        }

        private void RunSystem<TSystem>(float secondsPerUpdate, int updateCount = 1) where TSystem : unmanaged, ISystem
        {
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<TSystem>();
            testWorld.SetTime(new TimeData(10.0, secondsPerUpdate));
            for (int updateIndex = 0; updateIndex < updateCount; updateIndex++)
                systemHandle.Update(testWorld.Unmanaged);
        }

        private void RunPresentation()
        {
            RunSystem<HarvestedNodeStumpPresentationSystem>(0.1f);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private Entity CreateVisualPart(Entity node, byte showWhenStump)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity part = entityManager.CreateEntity();
            entityManager.AddComponentData(part, new HarvestedNodeVisualPart { node = node, showWhenStump = showWhenStump });
            entityManager.AddComponentData(part, new LocalToWorld { Value = float4x4.Translate(new float3(3f, 0f, 0f)) });
            return part;
        }

        private Entity CreateTopplingTree(int woodForLogs, float3 position)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity logPrefab = entityManager.CreateEntity();
            entityManager.AddComponent<Prefab>(logPrefab);
            entityManager.AddComponentData(logPrefab, new ResourceNode { resourceType = ResourceType.Wood });
            entityManager.AddComponentData(logPrefab, new LogPiece());
            entityManager.AddComponentData(logPrefab, LocalTransform.Identity);

            Entity tree = entityManager.CreateEntity();
            entityManager.AddComponentData(tree, new ResourceNode { resourceType = ResourceType.Wood, remaining = 0 });
            entityManager.AddComponentData(tree, new TreeFelling
            {
                phase = TreeFellingPhase.Toppling,
                woodForLogs = woodForLogs,
                fallDirection = new float3(1f, 0f, 0f),
                fallenTrunkLengthMetres = 5f,
                logPrefab = logPrefab,
            });
            entityManager.AddComponentData(tree, new LocalToWorld { Value = float4x4.Translate(position) });
            return tree;
        }

        // Starts mid-press: E just pressed and still held, aimed at targetNode, standing at the origin.
        private Entity CreatePlayer(Entity targetNode)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = entityManager.CreateEntity();
            entityManager.AddComponent<Player>(player);
            entityManager.AddComponentData(player, new Target { entity = targetNode });
            entityManager.AddComponentData(player, LocalTransform.Identity);
            entityManager.AddComponent<OnInteractPlayerInput>(player);
            entityManager.AddComponent<InteractHeldPlayerInput>(player);
            entityManager.AddComponent<PlayerHarvest>(player);
            entityManager.SetComponentEnabled<PlayerHarvest>(player, false);
            DynamicBuffer<ResourceStack> stack = entityManager.AddBuffer<ResourceStack>(player);
            stack.Add(new ResourceStack { resourceType = ResourceType.Wood, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.Ore, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.Corpse, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.ScrapMetal, amount = 0 });
            entityManager.AddBuffer<ResourceChangeRequest>(player);
            return player;
        }
    }
}
