using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class SmelterFeedingTests
    {
        private const int HopperCap = ConstGameData.Gathering.SMELTER_HOPPER_CAP;
        private const int OutputCap = ConstGameData.Gathering.SMELTER_OUTPUT_CAP;
        private const int HaulThreshold = ConstGameData.Gathering.SMELTER_HAUL_SCRAP_THRESHOLD;
        private const int HaulLoad = ConstGameData.Gathering.SMELTER_HAUL_SCRAP_PER_LOAD;

        private static readonly float3 SmelterPosition = new float3(10f, 0f, 0f);
        private static readonly float3 BesideTheSmelter = new float3(11.5f, 0f, 0f);
        private static readonly float3 FarFromEverything = new float3(20f, 0f, 0f);

        private World testWorld;
        private Entity player;
        private Entity station;
        private Entity oreRock;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SmelterFeedingTests");
            brainLibraryBlob = BuildBrainLibrary();
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            // Creating the ECB system registers the singleton the gather system asks for.
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            testWorld.SetTime(new TimeData(10.0, 3.5f));
            player = CreatePlayer();
            station = CreateStation(player, float3.zero);
            oreRock = CreateNode(ResourceType.Ore, new float3(25f, 0f, 0f), 10);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (brainLibraryBlob.IsCreated) brainLibraryBlob.Dispose();
        }

        [Test]
        public void OreLoad_WalksToTheSmelter_WhenTheHopperHasRoom()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, 0, 0);
            Entity minion = CreateCarrier(FarFromEverything, ResourceType.Ore, 1);

            RunGatherSystem();

            Assert.AreEqual(smelter, OrderOf(minion).deliveryTarget);
            AssertWalksTo(minion, SmelterPosition);
        }

        [Test]
        public void OreLoad_AtTheSmelter_GoesIntoTheHopper_NotTheLedger()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 4, 0, 0);
            Entity minion = CreateCarrier(BesideTheSmelter, ResourceType.Ore, 1);

            RunGatherSystem();

            Assert.AreEqual(5, SmelterOf(smelter).oreInHopper);
            Assert.AreEqual(0, LedgerRequests().Length);
            Assert.AreEqual(0, OrderOf(minion).carriedAmount);
            Assert.AreEqual(GatherPhase.ToNode, OrderOf(minion).phase);
        }

        [Test]
        public void OreLoad_GoesToTheCaravan_WhenTheOreHopperIsFull()
        {
            CreateSmelter(SmelterPosition, HopperCap, 0, 0);
            Entity minion = CreateCarrier(FarFromEverything, ResourceType.Ore, 1);

            RunGatherSystem();

            Assert.AreEqual(station, OrderOf(minion).deliveryTarget);
            AssertWalksTo(minion, float3.zero);

            MoveTo(minion, float3.zero);
            RunGatherSystem();

            Assert.AreEqual(1, LedgerRequests().Length);
            Assert.AreEqual(ResourceType.Ore, LedgerRequests()[0].resourceType);
            Assert.AreEqual(GatherPhase.ToNode, OrderOf(minion).phase);
        }

        [Test]
        public void HopperFillsMidTrip_TheZombieTurnsToTheCaravan_AndStaysOnItWhenRoomOpensAgain()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, 0, 0);
            Entity minion = CreateCarrier(FarFromEverything, ResourceType.Ore, 1);
            RunGatherSystem();
            Assert.AreEqual(smelter, OrderOf(minion).deliveryTarget);

            testWorld.EntityManager.SetComponentData(smelter, new Smelter { oreInHopper = HopperCap });
            RunGatherSystem();
            Assert.AreEqual(station, OrderOf(minion).deliveryTarget);

            testWorld.EntityManager.SetComponentData(smelter, new Smelter { oreInHopper = HopperCap - 1 });
            RunGatherSystem();
            Assert.AreEqual(station, OrderOf(minion).deliveryTarget);
        }

        [Test]
        public void Log_LargerThanTheRoomLeft_FillsTheHopper_AndCarriesTheSurplusToTheCaravan()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, HopperCap - 1, 0);
            Entity minion = CreateCarrier(BesideTheSmelter, ResourceType.Wood, 4);
            Entity log = CreateNode(ResourceType.Wood, BesideTheSmelter, 0);
            testWorld.EntityManager.AddComponentData(log, new LogPiece { woodAmount = 4, carrier = minion });
            MinionGatherOrder seededOrder = OrderOf(minion);
            seededOrder.carriedLog = log;
            testWorld.EntityManager.SetComponentData(minion, seededOrder);

            RunGatherSystem();
            PlayBackEndSimulationCommandBuffers();

            Assert.AreEqual(HopperCap, SmelterOf(smelter).woodInHopper);
            Assert.AreEqual(3, OrderOf(minion).carriedAmount);
            Assert.AreEqual(station, OrderOf(minion).deliveryTarget);
            Assert.AreEqual(GatherPhase.ToStation, OrderOf(minion).phase);
            // A drop from here on must give back 3, not 4.
            Assert.AreEqual(3, testWorld.EntityManager.GetComponentData<LogPiece>(log).woodAmount);
            Assert.AreEqual(minion, testWorld.EntityManager.GetComponentData<LogPiece>(log).carrier);

            MoveTo(minion, float3.zero);
            RunGatherSystem();
            PlayBackEndSimulationCommandBuffers();

            Assert.AreEqual(1, LedgerRequests().Length);
            Assert.AreEqual(3, LedgerRequests()[0].value);
            Assert.IsFalse(testWorld.EntityManager.Exists(log));
        }

        [Test]
        public void DeliveryPastTheThreshold_HaulsScrapToTheCaravan_ThenGoesBackToTheSameNode()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, 0, HaulThreshold);
            Entity minion = CreateCarrier(BesideTheSmelter, ResourceType.Ore, 1);

            RunGatherSystem();

            Assert.AreEqual(1, SmelterOf(smelter).oreInHopper);
            Assert.AreEqual(GatherPhase.HaulingScrap, OrderOf(minion).phase);
            Assert.AreEqual(HaulLoad, OrderOf(minion).carriedAmount);
            Assert.AreEqual(HaulThreshold - HaulLoad, PileOf(smelter));
            Assert.AreEqual(minion, SmelterOf(smelter).hauler);

            RunGatherSystem();
            AssertWalksTo(minion, float3.zero);

            MoveTo(minion, float3.zero);
            RunGatherSystem();

            Assert.AreEqual(1, LedgerRequests().Length);
            Assert.AreEqual(ResourceType.ScrapMetal, LedgerRequests()[0].resourceType);
            Assert.AreEqual(HaulLoad, LedgerRequests()[0].value);
            Assert.AreEqual(GatherPhase.ToNode, OrderOf(minion).phase);
            Assert.AreEqual(oreRock, OrderOf(minion).node);
            Assert.AreEqual(ResourceType.Ore, OrderOf(minion).resourceType);
            Assert.AreEqual(Entity.Null, SmelterOf(smelter).hauler);
        }

        [Test]
        public void DeliveryBelowTheThreshold_DoesNotHaul()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, 0, HaulThreshold - 1);
            Entity minion = CreateCarrier(BesideTheSmelter, ResourceType.Ore, 1);

            RunGatherSystem();

            Assert.AreEqual(1, SmelterOf(smelter).oreInHopper);
            Assert.AreEqual(GatherPhase.ToNode, OrderOf(minion).phase);
            Assert.AreEqual(HaulThreshold - 1, PileOf(smelter));
        }

        [Test]
        public void TwoDeliveriesInOneFrame_OnlyOneZombieHauls()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, 0, HaulThreshold + HaulLoad);
            Entity firstMinion = CreateCarrier(BesideTheSmelter, ResourceType.Ore, 1);
            Entity secondMinion = CreateCarrier(BesideTheSmelter, ResourceType.Ore, 1);

            RunGatherSystem();

            Assert.AreEqual(2, SmelterOf(smelter).oreInHopper);
            int haulerCount = (OrderOf(firstMinion).phase == GatherPhase.HaulingScrap ? 1 : 0)
                              + (OrderOf(secondMinion).phase == GatherPhase.HaulingScrap ? 1 : 0);
            Assert.AreEqual(1, haulerCount);
            // Still at the threshold after the first load, so only the hauler claim holds the second zombie back.
            Assert.AreEqual(HaulThreshold, PileOf(smelter));
        }

        [Test]
        public void HaulerReordered_FreesTheSmelter_AndPutsItsScrapBack()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, 0, HaulThreshold);
            Entity minion = CreateCarrier(BesideTheSmelter, ResourceType.Ore, 1);
            RunGatherSystem();
            Assert.AreEqual(minion, SmelterOf(smelter).hauler);

            MinionGatherOrder cancelledOrder = OrderOf(minion);
            cancelledOrder.phase = GatherPhase.None;
            cancelledOrder.carriedAmount = 0;
            testWorld.EntityManager.SetComponentData(minion, cancelledOrder);
            RunGatherSystem();

            Assert.AreEqual(Entity.Null, SmelterOf(smelter).hauler);
            Assert.AreEqual(HaulThreshold, PileOf(smelter));
        }

        [Test]
        public void StalledSmelterWithAFullHopper_IsUnblockedByAZombieDeliveringToTheCaravan()
        {
            Entity smelter = CreateSmelter(SmelterPosition, HopperCap, HopperCap, OutputCap);
            Entity minion = CreateCarrier(float3.zero, ResourceType.Ore, 1);

            RunGatherSystem();

            Assert.AreEqual(1, LedgerRequests().Length);
            Assert.AreEqual(GatherPhase.ToStalledSmelter, OrderOf(minion).phase);
            Assert.AreEqual(minion, SmelterOf(smelter).hauler);

            MoveTo(minion, BesideTheSmelter);
            RunGatherSystem();

            Assert.AreEqual(GatherPhase.HaulingScrap, OrderOf(minion).phase);
            Assert.AreEqual(OutputCap - HaulLoad, PileOf(smelter));
        }

        // Right-clicking the smelter itself: a plain scrap gatherer, whose load must never loop back into the hopper.
        [Test]
        public void GatheringTheSmeltersOwnScrap_TakesOneLoadToTheCaravan()
        {
            Entity smelter = CreateSmelter(SmelterPosition, 0, 0, 3);
            Entity minion = CreateMinion(BesideTheSmelter, station, smelter, GatherPhase.Harvesting);
            MinionGatherOrder scrapOrder = OrderOf(minion);
            scrapOrder.resourceType = ResourceType.ScrapMetal;
            testWorld.EntityManager.SetComponentData(minion, scrapOrder);

            RunGatherSystem();
            Assert.AreEqual(2, PileOf(smelter));
            Assert.AreEqual(1, OrderOf(minion).carriedAmount);

            RunGatherSystem();
            Assert.AreEqual(station, OrderOf(minion).deliveryTarget);
            AssertWalksTo(minion, float3.zero);
        }

        private Entity CreateSmelter(float3 position, int oreInHopper, int woodInHopper, int scrapInPile)
        {
            Entity smelter = CreateNode(ResourceType.ScrapMetal, position, scrapInPile);
            testWorld.EntityManager.AddComponentData(smelter, new Smelter { oreInHopper = oreInHopper, woodInHopper = woodInHopper });
            testWorld.EntityManager.AddComponent<KeepWhenEmptied>(smelter);
            return smelter;
        }

        // Already holding a load from the rock and ready to deliver it.
        private Entity CreateCarrier(float3 position, ResourceType loadType, int loadAmount)
        {
            Entity minion = CreateMinion(position, station, oreRock, GatherPhase.ToStation);
            MinionGatherOrder order = OrderOf(minion);
            order.resourceType = loadType;
            order.carriedAmount = loadAmount;
            testWorld.EntityManager.SetComponentData(minion, order);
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

        private DynamicBuffer<ResourceChangeRequest> LedgerRequests()
        {
            return testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player);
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
