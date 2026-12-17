using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace StitchPunk.Tests.PlayMode
{
    // Logs, dropped scrap and the scene's own nodes go through the save file's JSON and come back: nothing lost, nothing doubled.
    public sealed class GroundSaveTests
    {
        private const uint TreeKey = 77;
        private const int TreeWood = 10;
        private static readonly Unity.Entities.Hash128 ZombieId = new Unity.Entities.Hash128(1, 2, 3, 4);

        private World testWorld;
        private EntityManager entityManager;
        private Entity logPrefab;
        private Entity pilePrefab;
        private Entity ledger;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("GroundSaveTests");
            entityManager = testWorld.EntityManager;
            logPrefab = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(ResourceNode), typeof(LogPiece));
            pilePrefab = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(ResourceNode), typeof(SalvagePile));
            entityManager.SetComponentData(logPrefab, LocalTransform.Identity);
            entityManager.SetComponentData(pilePrefab, LocalTransform.Identity);
            entityManager.AddComponentData(entityManager.CreateEntity(), new GatheringPrefabs { logPrefab = logPrefab, salvagePilePrefab = pilePrefab });
            ledger = entityManager.CreateEntity(typeof(HarvestedNodeLedger), typeof(HarvestedNodeLedgerEntry));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void LogsAndScrap_ComeBackAsTheyWereSaved()
        {
            Entity savedLog = CreateLog(new float3(3f, 0f, 1f), 4);
            CreatePile(new float3(9f, 0f, 1f), 5);
            string save = Save();

            // One gathered since, one dropped since.
            entityManager.DestroyEntity(savedLog);
            CreatePile(new float3(20f, 0f, 1f), 2);
            Load(save);

            Entity log = Single<LogPiece>();
            Entity pile = Single<SalvagePile>();
            Assert.AreEqual(4, entityManager.GetComponentData<LogPiece>(log).woodAmount);
            Assert.AreEqual(4, entityManager.GetComponentData<ResourceNode>(log).remaining);
            Assert.AreEqual(3f, entityManager.GetComponentData<LocalTransform>(log).Position.x, 0.001f);
            Assert.AreEqual(5, entityManager.GetComponentData<ResourceNode>(pile).remaining);
            Assert.AreEqual(9f, entityManager.GetComponentData<LocalTransform>(pile).Position.x, 0.001f);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ACarriedLog_GoesBackToItsZombie_OrLiesWhereItWas(bool zombieIsThere)
        {
            Entity zombie = CreateZombie();
            Entity log = CreateLog(new float3(3f, ConstGameData.Gathering.LOG_CARRY_HEIGHT_METRES, 1f), 4);
            entityManager.SetComponentData(log, new LogPiece { woodAmount = 4, carrier = zombie });
            entityManager.SetComponentData(log, new ResourceNode { resourceType = ResourceType.Wood, remaining = 0 });
            string save = Save();

            // What a load does to a zombie: another body with the same id, its links gone.
            entityManager.DestroyEntity(zombie);
            Entity loadedZombie = zombieIsThere ? CreateZombie() : Entity.Null;
            Load(save);

            Entity loadedLog = Single<LogPiece>();
            Assert.AreEqual(loadedZombie, entityManager.GetComponentData<LogPiece>(loadedLog).carrier);
            Assert.AreEqual(zombieIsThere ? 0 : 4, entityManager.GetComponentData<ResourceNode>(loadedLog).remaining);
            if (zombieIsThere) Assert.AreEqual(loadedLog, entityManager.GetComponentData<MinionGatherOrder>(loadedZombie).carriedLog);
            else Assert.AreEqual(0f, entityManager.GetComponentData<LocalTransform>(loadedLog).Position.y, 0.001f);
        }

        [Test]
        public void ATreeFallingWhileSaving_ComesBackAsItsLogs()
        {
            Entity tree = CreateTree(0, new TreeFelling
            {
                phase = TreeFellingPhase.Toppling, woodForLogs = TreeWood, fallDirection = new float3(1f, 0f, 0f), fallenTrunkLengthMetres = 5f,
            });
            entityManager.GetBuffer<HarvestedNodeLedgerEntry>(ledger).Add(new HarvestedNodeLedgerEntry { nodeKey = TreeKey });

            Load(Save());

            Assert.AreEqual(TreeWood, WoodInLogs());
            Assert.AreEqual(TreeFellingPhase.Felled, entityManager.GetComponentData<TreeFelling>(tree).phase);
            Assert.AreEqual(0, entityManager.GetComponentData<TreeFelling>(tree).woodForLogs);
        }

        // Its logs go with the load, so a tree that stayed down would have taken its wood with it.
        [Test]
        public void ATreeFelledSinceTheSave_StandsAgain()
        {
            Entity tree = CreateTree(TreeWood, new TreeFelling());
            string save = Save();
            entityManager.SetComponentData(tree, new ResourceNode { resourceType = ResourceType.Wood });
            entityManager.SetComponentData(tree, new TreeFelling { phase = TreeFellingPhase.Felled });
            entityManager.SetComponentEnabled<HarvestedNodeStump>(tree, true);
            CreateLog(new float3(2f, 0f, 0f), TreeWood);

            Load(save);

            Assert.AreEqual(0, WoodInLogs());
            Assert.AreEqual(TreeWood, entityManager.GetComponentData<ResourceNode>(tree).remaining);
            Assert.AreEqual(TreeFellingPhase.Standing, entityManager.GetComponentData<TreeFelling>(tree).phase);
            Assert.IsFalse(entityManager.IsComponentEnabled<HarvestedNodeStump>(tree));
        }

        [Test]
        public void AScrapHeapUsedUpSinceTheSave_ComesBack_AndOneUsedUpBeforeItStaysGone()
        {
            Entity heap = CreatePlacedHeap(1, 8);
            Entity heapArt = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.AddBuffer<Child>(heap).Add(new Child { Value = heapArt });
            Entity emptiedHeap = CreatePlacedHeap(2, 0);
            RunPutAway();
            string save = Save();
            entityManager.SetComponentData(heap, new ResourceNode { resourceType = ResourceType.ScrapMetal });
            RunPutAway();
            Assert.IsTrue(entityManager.HasComponent<Disabled>(heap));
            Assert.IsTrue(entityManager.HasComponent<Disabled>(heapArt));

            Load(save);
            RunPutAway();

            Assert.AreEqual(8, entityManager.GetComponentData<ResourceNode>(heap).remaining);
            Assert.IsFalse(entityManager.HasComponent<Disabled>(heap));
            Assert.IsFalse(entityManager.HasComponent<Disabled>(heapArt));
            Assert.IsTrue(entityManager.HasComponent<Disabled>(emptiedHeap));
        }

        private string Save()
        {
            return JsonUtility.ToJson(new SaveFile { camp = new CampRecord { ground = GroundSave.Capture(entityManager) } });
        }

        private void Load(string save)
        {
            GroundRecord ground = JsonUtility.FromJson<SaveFile>(save).camp.ground;
            Entity[] looseItems = GroundSave.Restore(entityManager, ground);
            GroundSave.GiveCarriedLogsBack(entityManager, ground, looseItems);
        }

        private void RunPutAway()
        {
            testWorld.GetOrCreateSystem<PlacedNodePutAwaySystem>().Update(testWorld.Unmanaged);
        }

        private Entity CreateLog(float3 position, int wood)
        {
            Entity log = entityManager.Instantiate(logPrefab);
            entityManager.SetComponentData(log, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(log, new LogPiece { woodAmount = wood });
            entityManager.SetComponentData(log, new ResourceNode { resourceType = ResourceType.Wood, remaining = wood });
            return log;
        }

        private void CreatePile(float3 position, int scrap)
        {
            Entity pile = entityManager.Instantiate(pilePrefab);
            entityManager.SetComponentData(pile, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(pile, new ResourceNode { resourceType = ResourceType.ScrapMetal, remaining = scrap });
        }

        private Entity CreatePlacedHeap(uint nodeKey, int scrap)
        {
            Entity heap = entityManager.CreateEntity(typeof(LocalTransform));
            entityManager.AddComponentData(heap, new PlacedResourceNode { nodeKey = nodeKey });
            entityManager.AddComponentData(heap, new ResourceNode { resourceType = ResourceType.ScrapMetal, remaining = scrap });
            return heap;
        }

        private Entity CreateTree(int wood, TreeFelling felling)
        {
            Entity tree = entityManager.CreateEntity(typeof(LocalToWorld), typeof(HarvestedNodeStump));
            entityManager.SetComponentData(tree, new LocalToWorld { Value = float4x4.identity });
            entityManager.SetComponentEnabled<HarvestedNodeStump>(tree, wood <= 0);
            entityManager.AddComponentData(tree, new HarvestableNodeKey { nodeKey = TreeKey, fullAmount = TreeWood });
            entityManager.AddComponentData(tree, new ResourceNode { resourceType = ResourceType.Wood, remaining = wood });
            entityManager.AddComponentData(tree, felling);
            return tree;
        }

        private Entity CreateZombie()
        {
            Entity zombie = entityManager.CreateEntity(typeof(MinionGatherOrder), typeof(LocalTransform));
            entityManager.AddComponentData(zombie, new PersistId { value = ZombieId });
            return zombie;
        }

        private int WoodInLogs()
        {
            int wood = 0;
            using (EntityQuery logQuery = entityManager.CreateEntityQuery(typeof(LogPiece)))
            {
                foreach (LogPiece logPiece in logQuery.ToComponentDataArray<LogPiece>(Allocator.Temp)) wood += logPiece.woodAmount;
            }
            return wood;
        }

        private Entity Single<TComponent>() where TComponent : unmanaged, IComponentData
        {
            using (EntityQuery query = entityManager.CreateEntityQuery(typeof(TComponent)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                Assert.AreEqual(1, entities.Length);
                return entities[0];
            }
        }
    }
}
