using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace StitchPunk.Tests.PlayMode
{
    // A camp goes through the save file's JSON and comes back: caravan, buildings, stock, wires and the zombies at work.
    public sealed class CampSaveRoundTripTests
    {
        private const string StoreId = "wood_store";
        private const string SmelterId = "smelter";
        private const string GeneratorId = "wood_generator";
        private static readonly Unity.Entities.Hash128 ZombieId = new Unity.Entities.Hash128(1, 2, 3, 4);

        private World testWorld;
        private EntityManager entityManager;
        private BlobAssetReference<BuildingLibraryBlob> libraryBlob;
        private Entity library;
        private Entity player;
        private Entity caravan;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CampSaveRoundTripTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            entityManager = testWorld.EntityManager;
            library = entityManager.CreateEntity(typeof(BuildingLibrary));
            BuildLibrary(StoreId, SmelterId, GeneratorId);
            player = CreatePlayer();
            caravan = CreateCaravan();
        }

        [TearDown]
        public void TearDown()
        {
            PendingCampRestore.Discard();
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (libraryBlob.IsCreated) libraryBlob.Dispose();
        }

        [Test]
        public void ACampComesBack_EvenAfterTheBuildingListIsReordered()
        {
            Entity store = Place(StoreId, new float3(4f, 0f, 2f));
            Entity generator = Place(GeneratorId, new float3(8f, 0f, 2f));
            SetStock(store, 37);
            entityManager.SetComponentData(generator, new GeneratorFuel { woodInHopper = 5, burnSecondsLeft = 3f, isSwitchedOff = true });
            AddWire(store, generator);
            AddWire(generator, caravan);
            entityManager.SetComponentData(caravan, LocalTransform.FromPosition(new float3(1f, 0f, 1f)));
            string save = Save();

            // Everything is different by the time it is loaded.
            SetStock(store, 1);
            Place(SmelterId, new float3(20f, 0f, 2f));
            entityManager.SetComponentData(caravan, LocalTransform.FromPosition(new float3(90f, 0f, 90f)));
            BuildLibrary(GeneratorId, SmelterId, StoreId);
            Load(save);

            Assert.AreEqual(2, Count<PlacedBuilding>());
            Entity loadedStore = Find<CampStore>();
            Entity loadedGenerator = Find<GeneratorFuel>();
            Assert.AreEqual(37, StockOf(loadedStore));
            Assert.AreEqual(2, entityManager.GetComponentData<PlacedBuilding>(loadedStore).definitionIndex);
            Assert.AreEqual(4f, entityManager.GetComponentData<LocalTransform>(loadedStore).Position.x, 0.001f);
            Assert.AreEqual(5, entityManager.GetComponentData<GeneratorFuel>(loadedGenerator).woodInHopper);
            Assert.IsTrue(entityManager.GetComponentData<GeneratorFuel>(loadedGenerator).isSwitchedOff);
            Assert.AreEqual(2, Count<PowerWire>());
            Assert.IsTrue(IsWired(loadedStore, loadedGenerator));
            Assert.IsTrue(IsWired(loadedGenerator, caravan));
            Assert.AreEqual(1f, entityManager.GetComponentData<LocalTransform>(caravan).Position.x, 0.001f);
        }

        [Test]
        public void AZombieAtTheSmelter_KeepsItsJobAndItsLoad()
        {
            Entity smelter = Place(SmelterId, new float3(4f, 0f, 2f));
            Entity zombie = CreateZombie(new MinionGatherOrder { phase = GatherPhase.SmelterStorageTrip, node = smelter, station = caravan });
            entityManager.SetComponentData(smelter, new Smelter { worker = zombie, oreWithWorker = 3, oreInHopper = 1 });
            string save = Save();

            // What a load does to a zombie: another body with the same id, its links gone.
            entityManager.DestroyEntity(zombie);
            Entity loadedZombie = CreateZombie(new MinionGatherOrder { phase = GatherPhase.SmelterStorageTrip });
            Load(save);

            Entity loadedSmelter = Find<Smelter>();
            Assert.AreEqual(loadedZombie, entityManager.GetComponentData<Smelter>(loadedSmelter).worker);
            Assert.AreEqual(3, entityManager.GetComponentData<Smelter>(loadedSmelter).oreWithWorker);
            MinionGatherOrder loadedOrder = entityManager.GetComponentData<MinionGatherOrder>(loadedZombie);
            Assert.AreEqual(loadedSmelter, loadedOrder.node);
            Assert.AreEqual(caravan, loadedOrder.station);
        }

        [Test]
        public void ALoadWhoseZombieIsGone_GoesBackIntoTheSmelter()
        {
            Entity smelter = Place(SmelterId, new float3(4f, 0f, 2f));
            Entity zombie = CreateZombie(new MinionGatherOrder { phase = GatherPhase.TendingSmelter, node = smelter, station = caravan });
            entityManager.SetComponentData(smelter, new Smelter { worker = zombie, oreWithWorker = 3, oreInHopper = 1, scrapWithWorker = 2 });
            string save = Save();
            entityManager.DestroyEntity(zombie);

            Load(save);

            Entity loadedSmelter = Find<Smelter>();
            Assert.AreEqual(4, entityManager.GetComponentData<Smelter>(loadedSmelter).oreInHopper);
            Assert.AreEqual(2, entityManager.GetComponentData<ResourceNode>(loadedSmelter).remaining);
        }

        // A quickload gave the player a new body the caravan did not know: it could not be boarded, and the stock split in two.
        [TestCase(true)]
        [TestCase(false, Description = "A save from before camps were saved")]
        public void ThePlayersNewBody_GetsTheCaravanAndTheLoadedStock(bool saveHasCamp)
        {
            SetStock(caravan, 50);
            string save = saveHasCamp ? Save() : JsonUtility.ToJson(new SaveFile());
            SetStock(caravan, 3);
            entityManager.DestroyEntity(player);
            player = CreatePlayer();
            SetStock(player, 50);

            Load(save);
            testWorld.GetOrCreateSystem<CaravanLinkSystem>().Update(testWorld.Unmanaged);

            Assert.AreEqual(player, entityManager.GetComponentData<Workstation>(caravan).ownerPlayer);
            Assert.AreEqual(caravan, entityManager.GetComponentData<PlayerWorkstationLink>(player).workstation);
            Assert.AreEqual(caravan, entityManager.GetComponentData<ResourceLedgerLink>(player).ledgerHolder);
            Assert.AreEqual(50, StockOf(caravan));
        }

        [Test]
        public void ASaveMadeAtTheReins_LeavesThePlayerDriving()
        {
            entityManager.SetComponentData(player, new DrivingCaravan { caravan = caravan });
            entityManager.SetComponentEnabled<DrivingCaravan>(player, true);
            entityManager.SetComponentEnabled<CaravanDriving>(caravan, true);
            entityManager.SetComponentEnabled<CaravanParked>(caravan, false);
            string save = Save();
            entityManager.DestroyEntity(player);
            player = CreatePlayer();
            entityManager.SetComponentEnabled<CaravanDriving>(caravan, false);
            entityManager.SetComponentEnabled<CaravanParked>(caravan, true);

            Load(save);
            testWorld.GetOrCreateSystem<CaravanLinkSystem>().Update(testWorld.Unmanaged);

            Assert.IsTrue(entityManager.IsComponentEnabled<DrivingCaravan>(player));
            Assert.AreEqual(caravan, entityManager.GetComponentData<DrivingCaravan>(player).caravan);
            Assert.IsTrue(entityManager.IsComponentEnabled<CaravanDriving>(caravan));
            Assert.AreEqual(player, entityManager.GetComponentData<CaravanDriving>(caravan).driver);
            Assert.IsFalse(entityManager.IsComponentEnabled<CaravanParked>(caravan));
        }

        [Test]
        public void ASaveMadeOnFoot_StopsTheCaravanThePlayerIsDriving()
        {
            string save = Save();
            entityManager.SetComponentData(player, new DrivingCaravan { caravan = caravan });
            entityManager.SetComponentEnabled<DrivingCaravan>(player, true);
            entityManager.SetComponentEnabled<CaravanDriving>(caravan, true);
            entityManager.SetComponentEnabled<CaravanParked>(caravan, false);

            Load(save);

            Assert.IsFalse(entityManager.IsComponentEnabled<DrivingCaravan>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<CaravanDriving>(caravan));
            Assert.IsTrue(entityManager.IsComponentEnabled<CaravanParked>(caravan));
        }

        [Test]
        public void ASaveFromBeforeCampsWereSaved_LeavesTheBuildingsStanding()
        {
            SetStock(Place(StoreId, new float3(4f, 0f, 2f)), 9);

            Load(JsonUtility.ToJson(new SaveFile()));

            Assert.AreEqual(1, Count<PlacedBuilding>());
            Assert.AreEqual(9, StockOf(Find<CampStore>()));
        }

        [Test]
        public void RaidersWhoseLinkTheLoadBroke_GoOnForTheCaravan()
        {
            Entity raider = entityManager.CreateEntity(typeof(RaidAttacker));

            Load(Save());

            Assert.AreEqual(caravan, entityManager.GetComponentData<RaidAttacker>(raider).targetWorkstation);
        }

        // From the title screen the load lands before the caravan has an owner; the saved rod used to be thrown away there.
        [Test]
        public void TheLightningRod_WaitsForTheCaravanToBeLinked()
        {
            entityManager.AddComponent<LightningRod>(caravan);
            entityManager.SetComponentEnabled<LightningRod>(caravan, false);
            entityManager.SetComponentData(caravan, new Workstation());
            Entity gameData = entityManager.CreateEntity(typeof(GameDataTag), typeof(CaravanUpgradeSnapshot));
            entityManager.SetComponentData(gameData, new CaravanUpgradeSnapshot { hasData = 1, hasLightningRod = 1 });
            SystemHandle upgradeLoadSystem = testWorld.GetOrCreateSystem<CaravanUpgradeLoadSyncSystem>();

            upgradeLoadSystem.Update(testWorld.Unmanaged);
            entityManager.SetComponentData(caravan, new Workstation { ownerPlayer = player });
            upgradeLoadSystem.Update(testWorld.Unmanaged);

            Assert.IsTrue(entityManager.IsComponentEnabled<LightningRod>(caravan));
        }

        private string Save()
        {
            return JsonUtility.ToJson(new SaveFile { camp = CampSaveCapture.Capture(entityManager, player) });
        }

        private void Load(string save)
        {
            PendingCampRestore.Set(JsonUtility.FromJson<SaveFile>(save).camp);
            testWorld.GetOrCreateSystemManaged<CampRestoreSystem>().Update();
        }

        private void BuildLibrary(params string[] buildingIds)
        {
            if (libraryBlob.IsCreated) libraryBlob.Dispose();
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref BuildingLibraryBlob root = ref blobBuilder.ConstructRoot<BuildingLibraryBlob>();
            BlobBuilderArray<BuildingDefinitionBlob> definitions = blobBuilder.Allocate(ref root.definitions, buildingIds.Length);
            for (int definitionIndex = 0; definitionIndex < buildingIds.Length; definitionIndex++)
            {
                definitions[definitionIndex].buildingId = buildingIds[definitionIndex];
                blobBuilder.Allocate(ref definitions[definitionIndex].cost, 0);
            }
            libraryBlob = blobBuilder.CreateBlobAssetReference<BuildingLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            entityManager.SetComponentData(library, new BuildingLibrary { library = libraryBlob });

            Entity[] prefabs = new Entity[buildingIds.Length];
            for (int definitionIndex = 0; definitionIndex < buildingIds.Length; definitionIndex++) prefabs[definitionIndex] = CreatePrefab(buildingIds[definitionIndex]);
            DynamicBuffer<BuildingPrefabEntry> prefabEntries = entityManager.AddBuffer<BuildingPrefabEntry>(library);
            prefabEntries.Clear();
            foreach (Entity prefab in prefabs) prefabEntries.Add(new BuildingPrefabEntry { prefab = prefab });
        }

        private Entity CreatePrefab(string buildingId)
        {
            Entity prefab = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(PowerNode));
            if (buildingId == StoreId)
            {
                entityManager.AddComponentData(prefab, new CampStore { resourceType = ResourceType.Wood });
                entityManager.AddBuffer<ResourceStack>(prefab).Add(new ResourceStack { resourceType = ResourceType.Wood });
            }
            if (buildingId == SmelterId)
            {
                entityManager.AddComponent<Smelter>(prefab);
                entityManager.AddComponentData(prefab, new ResourceNode { resourceType = ResourceType.ScrapMetal });
            }
            if (buildingId == GeneratorId) entityManager.AddComponent<GeneratorFuel>(prefab);
            return prefab;
        }

        private Entity Place(string buildingId, float3 position)
        {
            int definitionIndex = CampSaveQueries.DefinitionIndexOf(ref libraryBlob.Value, buildingId);
            Entity building = entityManager.Instantiate(entityManager.GetBuffer<BuildingPrefabEntry>(library)[definitionIndex].prefab);
            entityManager.SetComponentData(building, LocalTransform.FromPosition(position));
            entityManager.AddComponentData(building, new PlacedBuilding { definitionIndex = definitionIndex });
            return building;
        }

        private Entity CreatePlayer()
        {
            Entity newPlayer = entityManager.CreateEntity(
                typeof(Player), typeof(LocalTransform), typeof(PlayerWorkstationLink), typeof(ResourceLedgerLink), typeof(DrivingCaravan), typeof(WorkstationMounted),
                typeof(StorageCapacity), typeof(ResourceChangeRequest));
            entityManager.SetComponentEnabled<DrivingCaravan>(newPlayer, false);
            entityManager.SetComponentEnabled<WorkstationMounted>(newPlayer, false);
            entityManager.AddBuffer<ResourceStack>(newPlayer).Add(new ResourceStack { resourceType = ResourceType.Wood });
            return newPlayer;
        }

        private Entity CreateCaravan()
        {
            Entity newCaravan = entityManager.CreateEntity(
                typeof(Caravan), typeof(Workstation), typeof(LocalTransform), typeof(CaravanDriveState), typeof(CaravanDriving), typeof(CaravanParked),
                typeof(Health), typeof(PowerNode), typeof(StorageCapacity), typeof(ResourceChangeRequest));
            entityManager.SetComponentEnabled<CaravanDriving>(newCaravan, false);
            entityManager.SetComponentData(newCaravan, LocalTransform.Identity);
            entityManager.SetComponentData(newCaravan, new Caravan { boardPointLocalOffset = new float3(2f, 0f, 0f) });
            entityManager.SetComponentData(newCaravan, new Workstation { ownerPlayer = player });
            entityManager.AddBuffer<ResourceStack>(newCaravan).Add(new ResourceStack { resourceType = ResourceType.Wood });
            return newCaravan;
        }

        private Entity CreateZombie(MinionGatherOrder order)
        {
            Entity zombie = entityManager.CreateEntity(typeof(PersistId), typeof(MinionGatherOrder), typeof(LocalTransform));
            entityManager.SetComponentData(zombie, new PersistId { value = ZombieId });
            entityManager.SetComponentData(zombie, order);
            return zombie;
        }

        private void AddWire(Entity firstNode, Entity secondNode)
        {
            entityManager.AddComponentData(entityManager.CreateEntity(), new PowerWire { firstNode = firstNode, secondNode = secondNode });
        }

        private bool IsWired(Entity firstNode, Entity secondNode)
        {
            using (EntityQuery wireQuery = entityManager.CreateEntityQuery(typeof(PowerWire)))
            {
                foreach (PowerWire wire in wireQuery.ToComponentDataArray<PowerWire>(Allocator.Temp))
                    if (wire.firstNode == firstNode && wire.secondNode == secondNode) return true;
            }
            return false;
        }

        private void SetStock(Entity ledger, int wood)
        {
            DynamicBuffer<ResourceStack> stockRows = entityManager.GetBuffer<ResourceStack>(ledger);
            stockRows[0] = new ResourceStack { resourceType = ResourceType.Wood, amount = wood };
        }

        private int StockOf(Entity ledger)
        {
            DynamicBuffer<ResourceStack> stockRows = entityManager.GetBuffer<ResourceStack>(ledger);
            return stockRows.Length > 0 ? stockRows[0].amount : -1;
        }

        private int Count<TComponent>() where TComponent : unmanaged, IComponentData
        {
            using (EntityQuery query = entityManager.CreateEntityQuery(typeof(TComponent))) return query.CalculateEntityCount();
        }

        private Entity Find<TComponent>() where TComponent : unmanaged, IComponentData
        {
            using (EntityQuery query = entityManager.CreateEntityQuery(typeof(TComponent))) return query.GetSingletonEntity();
        }
    }
}
