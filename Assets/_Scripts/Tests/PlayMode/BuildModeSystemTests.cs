using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class BuildModeSystemTests
    {
        private World testWorld;
        private BlobAssetReference<BuildingLibraryBlob> libraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("BuildModeSystemTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            CreateLibrary();
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (libraryBlob.IsCreated) libraryBlob.Dispose();
            while (CommandFeedback.TryDequeue(out string ignoredMessage)) { }
        }

        [Test]
        public void CellUnderPlacedBuilding_IsBlocked()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            OpenBuildMode(player, caravan, new int2(2, 3));
            Entity placed = testWorld.EntityManager.CreateEntity(typeof(PlacedBuilding));
            testWorld.EntityManager.SetComponentData(placed, new PlacedBuilding { definitionIndex = 0, originCell = new int2(2, 3), rotationQuarterTurns = 0 });

            RunSystem<BuildPreviewSystem>();

            BuildPreview preview = testWorld.EntityManager.GetComponentData<BuildPreview>(player);
            Assert.IsTrue(preview.hasPreview);
            Assert.IsFalse(preview.isValid);
            DynamicBuffer<BuildPreviewFootprintCell> footprint = testWorld.EntityManager.GetBuffer<BuildPreviewFootprintCell>(player);
            Assert.AreEqual(1, footprint.Length);
            Assert.IsFalse(footprint[0].isValid);
        }

        [Test]
        public void CellOutsideCampZone_IsBlocked()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            OpenBuildMode(player, caravan, new int2(0, 0));
            RunSystem<BuildPreviewSystem>();
            Assert.IsTrue(testWorld.EntityManager.GetComponentData<BuildPreview>(player).isValid, "Centre cell should be buildable");

            int outsideX = ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS + 1;
            SetCursorOverCell(player, new int2(outsideX, 0));
            RunSystem<BuildPreviewSystem>();

            BuildPreview preview = testWorld.EntityManager.GetComponentData<BuildPreview>(player);
            Assert.IsTrue(preview.hasPreview);
            Assert.IsFalse(preview.isValid, "Cell outside the camp zone should be blocked");
        }

        [Test]
        public void ShiftPlacing_ChargesCostOnce_AddsPlacedBuilding_AndKeepsBuildModeOpen()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            OpenBuildMode(player, caravan, new int2(2, 3));

            RunSystem<BuildPreviewSystem>();
            testWorld.EntityManager.SetComponentData(player, new OnBuildPlaceInput { keepPlacing = true });
            testWorld.EntityManager.SetComponentEnabled<OnBuildPlaceInput>(player, true);
            RunSystem<BuildPlacementSystem>();

            DynamicBuffer<ResourceChangeRequest> requests = testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.Wood, requests[0].resourceType);
            Assert.AreEqual(ResourceChangeType.Add, requests[0].changeType);
            Assert.AreEqual(-1, requests[0].value);

            EntityQuery placedQuery = testWorld.EntityManager.CreateEntityQuery(typeof(PlacedBuilding));
            Assert.AreEqual(1, placedQuery.CalculateEntityCount());
            NativeArray<PlacedBuilding> placedBuildings = placedQuery.ToComponentDataArray<PlacedBuilding>(Allocator.Temp);
            Assert.AreEqual(new int2(2, 3), placedBuildings[0].originCell);
            placedBuildings.Dispose();

            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<OnBuildPlaceInput>(player));
            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
        }

        [Test]
        public void PlainPlace_ClosesBuildMode()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            OpenBuildMode(player, caravan, new int2(2, 3));

            RunSystem<BuildPreviewSystem>();
            testWorld.EntityManager.SetComponentData(player, new OnBuildPlaceInput { keepPlacing = false });
            testWorld.EntityManager.SetComponentEnabled<OnBuildPlaceInput>(player, true);
            RunSystem<BuildPlacementSystem>();

            EntityQuery placedQuery = testWorld.EntityManager.CreateEntityQuery(typeof(PlacedBuilding));
            Assert.AreEqual(1, placedQuery.CalculateEntityCount());
            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
        }

        [Test]
        public void PlacingWithoutEnoughWood_IsRefused_AndChargesNothing()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 0);
            OpenBuildMode(player, caravan, new int2(2, 3));

            RunSystem<BuildPreviewSystem>();
            testWorld.EntityManager.SetComponentEnabled<OnBuildPlaceInput>(player, true);
            RunSystem<BuildPlacementSystem>();

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<ResourceChangeRequest>(player).Length);
            EntityQuery placedQuery = testWorld.EntityManager.CreateEntityQuery(typeof(PlacedBuilding));
            Assert.AreEqual(0, placedQuery.CalculateEntityCount());
            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player), "A refused place must not close build mode");
        }

        [Test]
        public void EntryRefused_WhileCaravanNotParked()
        {
            Entity caravan = CreateCaravan(false);
            Entity player = CreatePlayer(caravan, 5);
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);

            RunSystem<BuildModeControlSystem>();

            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
        }

        [Test]
        public void EntryOpens_WhenParkedInsideZone()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);

            RunSystem<BuildModeControlSystem>();

            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
            PlayerBuildMode buildMode = testWorld.EntityManager.GetComponentData<PlayerBuildMode>(player);
            Assert.AreEqual(caravan, buildMode.campCaravan);
            Assert.AreEqual(testWorld.EntityManager.GetComponentData<LocalTransform>(caravan).Position, buildMode.campCentre);
        }

        [Test]
        public void EntryFromSeat_RecordsSeat_AndExitLeavesPlayerMounted()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            MountPlayer(player, caravan);
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);

            RunSystem<BuildModeControlSystem>();

            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
            Assert.AreEqual(caravan, testWorld.EntityManager.GetComponentData<PlayerBuildMode>(player).enteredFromSeat);
            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<WorkstationMounted>(player), "Opening build mode must not dismount");

            testWorld.EntityManager.SetComponentEnabled<OnBuildExitInput>(player, true);
            RunSystem<BuildModeControlSystem>();

            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<WorkstationMounted>(player));
        }

        [Test]
        public void EntryOnFoot_RecordsNoSeat()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);

            RunSystem<BuildModeControlSystem>();

            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
            Assert.AreEqual(Entity.Null, testWorld.EntityManager.GetComponentData<PlayerBuildMode>(player).enteredFromSeat);
        }

        [Test]
        public void LosingTheSeat_ClosesBuildMode()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            MountPlayer(player, caravan);
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);
            RunSystem<BuildModeControlSystem>();
            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));

            testWorld.EntityManager.SetComponentEnabled<WorkstationMounted>(player, false);
            RunSystem<BuildModeControlSystem>();

            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
        }

        [Test]
        public void CornerCellOfSquareZone_IsBuildable()
        {
            int half = ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS;
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            OpenBuildMode(player, caravan, new int2(half, half));

            RunSystem<BuildPreviewSystem>();

            BuildPreview preview = testWorld.EntityManager.GetComponentData<BuildPreview>(player);
            Assert.IsTrue(preview.hasPreview);
            Assert.IsTrue(preview.isValid, "The corner cell of the square zone lies outside the old circle but must be buildable");
        }

        [Test]
        public void EntryOpens_AtSquareZoneCorner()
        {
            int half = ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS;
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            float3 cornerCellCentre = BuildGridMath.CellCentre(new int2(half, half), ConstGameData.Building.CELL_SIZE_METRES, 0f);
            testWorld.EntityManager.SetComponentData(player, LocalTransform.FromPosition(cornerCellCentre));
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);

            RunSystem<BuildModeControlSystem>();

            Assert.IsTrue(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
        }

        [Test]
        public void EntryRefused_OneCellOutsideSquare()
        {
            int half = ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS;
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            float3 outsideCellCentre = BuildGridMath.CellCentre(new int2(half + 1, 0), ConstGameData.Building.CELL_SIZE_METRES, 0f);
            testWorld.EntityManager.SetComponentData(player, LocalTransform.FromPosition(outsideCellCentre));
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);

            RunSystem<BuildModeControlSystem>();

            Assert.IsFalse(testWorld.EntityManager.IsComponentEnabled<PlayerBuildMode>(player));
        }

        [Test]
        public void CornerHeights_SampledOnce_ResampledWhenCampCentreMoves()
        {
            int half = ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS;
            int expectedCornerCount = BuildGridMath.ZoneCornersPerSide(half) * BuildGridMath.ZoneCornersPerSide(half);
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            OpenBuildMode(player, caravan, new int2(2, 3));

            RunSystem<BuildPreviewSystem>();
            RunSystem<BuildPreviewSystem>();

            BuildPreview preview = testWorld.EntityManager.GetComponentData<BuildPreview>(player);
            DynamicBuffer<BuildGridCornerHeight> cornerHeights = testWorld.EntityManager.GetBuffer<BuildGridCornerHeight>(player);
            Assert.AreEqual(expectedCornerCount, cornerHeights.Length);
            Assert.IsTrue(preview.hasCornerHeights);
            Assert.AreEqual(1, preview.cornerHeightsVersion, "The second update must not re-sample");
            Assert.AreEqual(new int2(0, 0), preview.zoneCentreCell);
            AssertEveryCornerHeight(cornerHeights, 0f);

            PlayerBuildMode buildMode = testWorld.EntityManager.GetComponentData<PlayerBuildMode>(player);
            buildMode.campCentre = new float3(5f, 2f, 0f);
            testWorld.EntityManager.SetComponentData(player, buildMode);

            RunSystem<BuildPreviewSystem>();

            preview = testWorld.EntityManager.GetComponentData<BuildPreview>(player);
            cornerHeights = testWorld.EntityManager.GetBuffer<BuildGridCornerHeight>(player);
            Assert.AreEqual(2, preview.cornerHeightsVersion);
            Assert.AreEqual(new int2(5, 0), preview.zoneCentreCell);
            Assert.AreEqual(expectedCornerCount, cornerHeights.Length);
            AssertEveryCornerHeight(cornerHeights, 2f);
            DynamicBuffer<BuildPreviewFootprintCell> footprint = testWorld.EntityManager.GetBuffer<BuildPreviewFootprintCell>(player);
            Assert.AreEqual(1, footprint.Length);
            Assert.AreEqual(2f, footprint[0].groundHeight, 0.0001f);
        }

        [Test]
        public void CornerHeights_ResampledWhenBuildModeReopensAtTheSameCamp()
        {
            Entity caravan = CreateCaravan(true);
            Entity player = CreatePlayer(caravan, 5);
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);
            RunSystem<BuildModeControlSystem>();
            RunSystem<BuildPreviewSystem>();
            Assert.AreEqual(1, testWorld.EntityManager.GetComponentData<BuildPreview>(player).cornerHeightsVersion);

            testWorld.EntityManager.SetComponentEnabled<PlayerBuildMode>(player, false);
            testWorld.EntityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, true);
            RunSystem<BuildModeControlSystem>();
            RunSystem<BuildPreviewSystem>();

            Assert.AreEqual(2, testWorld.EntityManager.GetComponentData<BuildPreview>(player).cornerHeightsVersion);
        }

        private static void AssertEveryCornerHeight(DynamicBuffer<BuildGridCornerHeight> cornerHeights, float expectedHeight)
        {
            for (int cornerIndex = 0; cornerIndex < cornerHeights.Length; cornerIndex++)
            {
                Assert.AreEqual(expectedHeight, cornerHeights[cornerIndex].height, 0.0001f, "Corner " + cornerIndex);
            }
        }

        private void MountPlayer(Entity player, Entity workstation)
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.AddComponentData(player, new WorkstationMounted { workstation = workstation, healthWhenMounted = 10 });
            entityManager.SetComponentEnabled<WorkstationMounted>(player, true);
        }

        private void RunSystem<TSystem>() where TSystem : unmanaged, ISystem
        {
            SystemHandle handle = testWorld.GetOrCreateSystem<TSystem>();
            handle.Update(testWorld.Unmanaged);
        }

        private void CreateLibrary()
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref BuildingLibraryBlob root = ref builder.ConstructRoot<BuildingLibraryBlob>();
            BlobBuilderArray<BuildingDefinitionBlob> definitions = builder.Allocate(ref root.definitions, 2);
            for (int definitionIndex = 0; definitionIndex < 2; definitionIndex++)
            {
                ref BuildingDefinitionBlob definition = ref definitions[definitionIndex];
                definition.buildingId = definitionIndex == 0 ? "crate" : "bench";
                definition.displayName = definition.buildingId;
                definition.footprintCells = definitionIndex == 0 ? new int2(1, 1) : new int2(2, 1);
                BlobBuilderArray<BuildingCostBlob> costLines = builder.Allocate(ref definition.cost, 1);
                costLines[0] = new BuildingCostBlob { resourceType = ResourceType.Wood, amount = 1 };
            }
            libraryBlob = builder.CreateBlobAssetReference<BuildingLibraryBlob>(Allocator.Persistent);
            builder.Dispose();

            EntityManager entityManager = testWorld.EntityManager;
            Entity prefab = entityManager.CreateEntity(typeof(LocalTransform), typeof(Prefab));
            entityManager.SetComponentData(prefab, LocalTransform.Identity);

            Entity libraryEntity = entityManager.CreateEntity(typeof(BuildingLibrary));
            entityManager.SetComponentData(libraryEntity, new BuildingLibrary { library = libraryBlob });
            DynamicBuffer<BuildingPrefabEntry> prefabEntries = entityManager.AddBuffer<BuildingPrefabEntry>(libraryEntity);
            prefabEntries.Add(new BuildingPrefabEntry { prefab = prefab });
            prefabEntries.Add(new BuildingPrefabEntry { prefab = prefab });
        }

        private Entity CreateCaravan(bool parked)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity caravan = entityManager.CreateEntity(typeof(Caravan), typeof(LocalTransform), typeof(CaravanParked));
            entityManager.SetComponentData(caravan, LocalTransform.Identity);
            entityManager.SetComponentEnabled<CaravanParked>(caravan, parked);
            return caravan;
        }

        private Entity CreatePlayer(Entity caravan, int woodAmount)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = entityManager.CreateEntity(
                typeof(Player),
                typeof(LocalTransform),
                typeof(PlayerWorkstationLink),
                typeof(PlayerBuildMode),
                typeof(OnBuildModeEntryRequest),
                typeof(BuildCursorInput),
                typeof(OnBuildPlaceInput),
                typeof(OnBuildRotateInput),
                typeof(OnBuildCycleInput),
                typeof(OnBuildExitInput),
                typeof(BuildPreview));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(1f, 0f, 1f)));
            entityManager.SetComponentData(player, new PlayerWorkstationLink { workstation = caravan });
            entityManager.SetComponentEnabled<PlayerBuildMode>(player, false);
            entityManager.SetComponentEnabled<OnBuildModeEntryRequest>(player, false);
            entityManager.SetComponentEnabled<OnBuildPlaceInput>(player, false);
            entityManager.SetComponentEnabled<OnBuildRotateInput>(player, false);
            entityManager.SetComponentEnabled<OnBuildCycleInput>(player, false);
            entityManager.SetComponentEnabled<OnBuildExitInput>(player, false);
            entityManager.AddBuffer<BuildPreviewFootprintCell>(player);
            entityManager.AddBuffer<BuildGridCornerHeight>(player);
            entityManager.AddBuffer<ResourceChangeRequest>(player);
            DynamicBuffer<ResourceStack> stacks = entityManager.AddBuffer<ResourceStack>(player);
            stacks.Add(new ResourceStack { resourceType = ResourceType.Wood, amount = woodAmount });
            return player;
        }

        private void OpenBuildMode(Entity player, Entity caravan, int2 hoveredCell)
        {
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.SetComponentData(player, new PlayerBuildMode
            {
                selectedDefinitionIndex = 0,
                rotationQuarterTurns = 0,
                campCaravan = caravan,
                campCentre = entityManager.GetComponentData<LocalTransform>(caravan).Position
            });
            entityManager.SetComponentEnabled<PlayerBuildMode>(player, true);
            SetCursorOverCell(player, hoveredCell);
        }

        private void SetCursorOverCell(Entity player, int2 cell)
        {
            float3 cellCentre = BuildGridMath.CellCentre(cell, ConstGameData.Building.CELL_SIZE_METRES, 0f);
            testWorld.EntityManager.SetComponentData(player, new BuildCursorInput
            {
                rayOrigin = cellCentre + new float3(0f, 10f, 0f),
                rayDirection = new float3(0f, -1f, 0f),
                hasRay = true
            });
        }
    }
}
