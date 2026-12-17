using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// Set by PersistentLoadSystem, used up by CampRestoreSystem in the same frame.
public static class PendingCampRestore
{
    private static CampRecord pendingCamp;
    private static bool hasPending;

    public static void Set(CampRecord camp)
    {
        pendingCamp = camp;
        hasPending = true;
    }

    public static bool TryTake(out CampRecord camp)
    {
        camp = pendingCamp;
        bool wasPending = hasPending;
        Discard();
        return wasPending;
    }

    public static void Discard()
    {
        pendingCamp = null;
        hasPending = false;
    }
}

// Rebuilds the camp CampSaveCapture wrote and joins the loaded player and zombies to it. After the moment commit, because that replaces the bodies.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(MomentSnapshotCommitSystem))]
[UpdateAfter(typeof(HarvestedNodeLoadSyncSystem))]
public partial class CampRestoreSystem : SystemBase
{
    private const float SameWorldNodeMetres = 0.5f;

    protected override void OnCreate()
    {
        RequireForUpdate<Player>();
    }

    protected override void OnDestroy()
    {
        PendingCampRestore.Discard();
    }

    protected override void OnUpdate()
    {
        if (!PendingCampRestore.TryTake(out CampRecord camp)) return;

        // Changes queued this frame for the buildings about to be replaced must land first (Gotchas: "Changes queued in the frame of a load").
        EntityManager.CompleteAllTrackedJobs();
        World.GetExistingSystemManaged<EndSimulationEntityCommandBufferSystem>()?.Update();

        bool hasCampData = camp != null && camp.hasData;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        Entity caravan = CampSaveQueries.FindPlayerCaravan(EntityManager);
        if (caravan != Entity.Null)
        {
            bool hasCaravanData = hasCampData && camp.caravan != null && camp.caravan.exists;
            if (hasCaravanData) RestoreCaravan(caravan, camp.caravan);
            RejoinPlayerToCaravan(playerEntity, caravan,
                hasCaravanData && camp.caravan.playerWasAboard, hasCaravanData && camp.caravan.playerWasDriving);
            SendRaidersBackToCaravan(caravan);
        }
        // A save from before camps were saved says nothing about the buildings, so those standing stay.
        if (!hasCampData) return;

        RemoveCampThatStands();
        Entity[] buildings = RestoreBuildings(camp);
        RestoreWires(camp, buildings, caravan);
        // Before the jobs: a zombie on its way to a log looks for it where it lay.
        Entity[] looseItems = GroundSave.Restore(EntityManager, camp.ground);
        RestoreZombieJobs(camp, buildings, caravan);
        GroundSave.GiveCarriedLogsBack(EntityManager, camp.ground, looseItems);
        GiveBackLoadsOfLostWorkers(buildings);
    }

    private void RestoreCaravan(Entity caravan, CaravanRecord record)
    {
        LocalTransform transform = EntityManager.GetComponentData<LocalTransform>(caravan);
        transform.Position = record.position;
        transform.Rotation = record.rotation;
        EntityManager.SetComponentData(caravan, transform);
        EntityManager.SetComponentData(caravan, new CaravanDriveState
        {
            headingDegrees = record.headingDegrees,
            wheelSpinRadians = record.wheelSpinRadians,
            pitchRadians = record.pitchRadians,
            rollRadians = record.rollRadians,
            facing = (DotsAnimationToolkit.Direction)record.facing,
        });
        EntityManager.SetComponentData(caravan, new CaravanDriving { driver = Entity.Null });
        EntityManager.SetComponentEnabled<CaravanDriving>(caravan, false);
        EntityManager.SetComponentEnabled<CaravanParked>(caravan, true);

        Health health = EntityManager.GetComponentData<Health>(caravan);
        health.healthAmount = math.min(record.health, health.healthAmountMax);
        EntityManager.SetComponentData(caravan, health);
        if (EntityManager.HasComponent<PowerStorage>(caravan)) SetPartialCharge(caravan, record.partialCharge);
        if (EntityManager.HasComponent<WorkstationFurnace>(caravan))
        {
            WorkstationFurnace furnace = EntityManager.GetComponentData<WorkstationFurnace>(caravan);
            furnace.isBurning = record.furnaceIsBurning;
            furnace.burnRate = (FurnaceBurnRate)record.furnaceBurnRate;
            furnace.burnTimer = record.furnaceBurnTimer;
            EntityManager.SetComponentData(caravan, furnace);
        }
        if (!EntityManager.HasBuffer<CaravanExitLineEntry>(caravan)) return;
        DynamicBuffer<CaravanExitLineEntry> exitLine = EntityManager.GetBuffer<CaravanExitLineEntry>(caravan);
        exitLine.Clear();
        for (int summonIndex = 0; record.paidSummons != null && summonIndex < record.paidSummons.Length; summonIndex++)
        {
            exitLine.Add(new CaravanExitLineEntry
            {
                unitType = (UnitType)record.paidSummons[summonIndex].unitType,
                style = (CaravanExitStyle)record.paidSummons[summonIndex].exitStyle,
            });
        }
    }

    private void RejoinPlayerToCaravan(Entity playerEntity, Entity caravan, bool playerWasAboard, bool playerWasDriving)
    {
        Workstation workstation = EntityManager.GetComponentData<Workstation>(caravan);
        bool isNewBody = workstation.ownerPlayer != playerEntity;
        if (isNewBody)
        {
            // CaravanLinkSystem takes an unowned caravan next frame. It only fills an empty ledger, so the stock from before the load has to go.
            workstation.ownerPlayer = Entity.Null;
            EntityManager.SetComponentData(caravan, workstation);
            EntityManager.GetBuffer<ResourceStack>(caravan).Clear();
            EntityManager.GetBuffer<ResourceChangeRequest>(caravan).Clear();
        }

        bool isSeatedInside = CampSaveQueries.IsSeatedInside(EntityManager, playerEntity);
        if (isSeatedInside && !playerWasDriving && (isNewBody || playerWasAboard))
        {
            WorkstationMounted mounted = EntityManager.GetComponentData<WorkstationMounted>(playerEntity);
            mounted.workstation = caravan;
            EntityManager.SetComponentData(playerEntity, mounted);
        }
        else if (isSeatedInside)
        {
            EntityManager.SetComponentEnabled<WorkstationMounted>(playerEntity, false);
            isSeatedInside = false;
        }

        if (EntityManager.HasComponent<PlayerBuildMode>(playerEntity) && EntityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity))
        {
            PlayerBuildMode buildMode = EntityManager.GetComponentData<PlayerBuildMode>(playerEntity);
            buildMode.campCaravan = caravan;
            buildMode.campCentre = EntityManager.GetComponentData<LocalTransform>(caravan).Position;
            buildMode.enteredFromSeat = isSeatedInside ? caravan : Entity.Null;
            EntityManager.SetComponentData(playerEntity, buildMode);
        }

        if (playerWasDriving)
        {
            PutAtTheReins(playerEntity, caravan);
            return;
        }
        if (CampSaveQueries.IsDriving(EntityManager, playerEntity)) EntityManager.SetComponentEnabled<DrivingCaravan>(playerEntity, false);
        bool isStillRolling = EntityManager.IsComponentEnabled<CaravanDriving>(caravan);
        if (!isSeatedInside && (playerWasAboard || isStillRolling)) CaravanParking.ParkAndStepOut(EntityManager, playerEntity, caravan);
    }

    // Standing still: rolling on at the saved speed would run the caravan into something before the player's hands are back on the keys.
    private void PutAtTheReins(Entity playerEntity, Entity caravan)
    {
        EntityManager.SetComponentData(playerEntity, new DrivingCaravan { caravan = caravan });
        EntityManager.SetComponentEnabled<DrivingCaravan>(playerEntity, true);
        if (EntityManager.HasComponent<CaravanDriveInput>(playerEntity)) EntityManager.SetComponentData(playerEntity, new CaravanDriveInput());
        if (EntityManager.HasComponent<PlayerBuildMode>(playerEntity)) EntityManager.SetComponentEnabled<PlayerBuildMode>(playerEntity, false);
        EntityManager.SetComponentData(caravan, new CaravanDriving { driver = playerEntity });
        EntityManager.SetComponentEnabled<CaravanDriving>(caravan, true);
        EntityManager.SetComponentEnabled<CaravanParked>(caravan, false);
    }

    // The load broke their link to it; without a target they stand about.
    private void SendRaidersBackToCaravan(Entity caravan)
    {
        foreach (RefRW<RaidAttacker> raider in SystemAPI.Query<RefRW<RaidAttacker>>())
            if (raider.ValueRO.targetWorkstation == Entity.Null) raider.ValueRW.targetWorkstation = caravan;
    }

    private void RemoveCampThatStands()
    {
        EntityManager.DestroyEntity(SystemAPI.QueryBuilder().WithAll<PowerWire>().Build());
        // As an array: destroying by query refuses an entity whose linked children are not in the query too.
        using (NativeArray<Entity> standing = SystemAPI.QueryBuilder().WithAny<PlacedBuilding, BuildingRuin>().Build().ToEntityArray(Allocator.Temp))
        {
            EntityManager.DestroyEntity(standing);
        }
    }

    // Same order as the record; Entity.Null for a building the game no longer has.
    private Entity[] RestoreBuildings(CampRecord camp)
    {
        Entity[] buildings = new Entity[camp.buildings != null ? camp.buildings.Length : 0];
        if (!CampSaveQueries.TryGetLibrary(EntityManager, out BuildingLibrary buildingLibrary, out Entity libraryEntity))
        {
            if (buildings.Length > 0) Debug.LogWarning($"[CampRestore] No building library in this scene: {buildings.Length} buildings were left out.");
            return buildings;
        }

        ref BuildingLibraryBlob library = ref buildingLibrary.library.Value;
        for (int buildingIndex = 0; buildingIndex < buildings.Length; buildingIndex++)
        {
            BuildingRecord record = camp.buildings[buildingIndex];
            int definitionIndex = CampSaveQueries.DefinitionIndexOf(ref library, record.buildingId);
            Entity prefab = PrefabOf(libraryEntity, definitionIndex);
            if (prefab == Entity.Null)
            {
                Debug.LogWarning($"[CampRestore] '{record.buildingId}' is not in the building library: left out.");
                continue;
            }
            buildings[buildingIndex] = EntityManager.Instantiate(prefab);
            RestoreBuilding(buildings[buildingIndex], record, definitionIndex);
        }

        Entity ruinPrefab = EntityManager.HasComponent<BuildingRuinPrefab>(libraryEntity)
            ? EntityManager.GetComponentData<BuildingRuinPrefab>(libraryEntity).prefab
            : Entity.Null;
        for (int ruinIndex = 0; ruinPrefab != Entity.Null && camp.ruins != null && ruinIndex < camp.ruins.Length; ruinIndex++)
        {
            RuinRecord record = camp.ruins[ruinIndex];
            int definitionIndex = CampSaveQueries.DefinitionIndexOf(ref library, record.buildingId);
            if (definitionIndex < 0) continue;
            Entity ruin = EntityManager.Instantiate(ruinPrefab);
            EntityManager.SetComponentData(ruin, LocalTransform.FromPositionRotation(record.position, record.rotation));
            EntityManager.AddComponentData(ruin, new BuildingRuin
            {
                definitionIndex = definitionIndex,
                fate = (BuildingFate)record.fate,
                happenedWorldSeconds = record.happenedWorldSeconds,
            });
        }
        return buildings;
    }

    private Entity PrefabOf(Entity libraryEntity, int definitionIndex)
    {
        DynamicBuffer<BuildingPrefabEntry> prefabEntries = EntityManager.GetBuffer<BuildingPrefabEntry>(libraryEntity, true);
        return definitionIndex >= 0 && definitionIndex < prefabEntries.Length ? prefabEntries[definitionIndex].prefab : Entity.Null;
    }

    private void RestoreBuilding(Entity building, BuildingRecord record, int definitionIndex)
    {
        EntityManager.SetComponentData(building, LocalTransform.FromPositionRotation(record.position, record.rotation));
        EntityManager.AddComponentData(building, new PlacedBuilding
        {
            definitionIndex = definitionIndex,
            originCell = new int2(record.originCellX, record.originCellZ),
            rotationQuarterTurns = record.rotationQuarterTurns,
        });
        EntityManager.AddComponentData(building, new BuildingNeglect
        {
            lastCheckedWorldSeconds = record.lastCheckedWorldSeconds,
            neglect01 = record.neglect01,
            timesRobbed = record.timesRobbed,
            news = (BuildingFate)record.news,
            newsWorldSecondsLeft = record.newsWorldSecondsLeft,
        });

        if (EntityManager.HasBuffer<ResourceStack>(building) && record.stock != null) RestoreStock(building, record.stock);
        if (EntityManager.HasComponent<PowerStorage>(building)) SetPartialCharge(building, record.partialCharge);
        if (EntityManager.HasComponent<BodyCooler>(building)) EntityManager.SetComponentData(building, new BodyCooler { warmSeconds = record.coolerWarmSeconds });
        if (EntityManager.HasComponent<GeneratorFuel>(building))
        {
            EntityManager.SetComponentData(building, new GeneratorFuel
            {
                woodInHopper = record.woodInHopper,
                burnSecondsLeft = record.burnSecondsLeft,
                isSwitchedOff = record.isSwitchedOff,
                woodWithWorker = record.woodWithWorker,
            });
        }
        if (EntityManager.HasComponent<Smelter>(building))
        {
            EntityManager.SetComponentData(building, new Smelter
            {
                oreInHopper = record.oreInHopper,
                woodInHopper = record.woodInHopper,
                cycleTimer = record.smeltTimer,
                oreWithWorker = record.oreWithWorker,
                woodWithWorker = record.woodWithWorker,
                scrapWithWorker = record.scrapWithWorker,
            });
            ResourceNode finishedScrap = EntityManager.GetComponentData<ResourceNode>(building);
            finishedScrap.remaining = record.finishedScrap;
            EntityManager.SetComponentData(building, finishedScrap);
        }
    }

    private void RestoreStock(Entity building, StockRecord[] savedStock)
    {
        DynamicBuffer<ResourceStack> stockRows = EntityManager.GetBuffer<ResourceStack>(building);
        for (int rowIndex = 0; rowIndex < stockRows.Length; rowIndex++)
        {
            ResourceStack stockRow = stockRows[rowIndex];
            foreach (StockRecord saved in savedStock)
                if (saved.resourceType == (int)stockRow.resourceType) stockRow.amount = saved.amount;
            stockRows[rowIndex] = stockRow;
        }
    }

    private void SetPartialCharge(Entity storageEntity, float partialCharge)
    {
        PowerStorage storage = EntityManager.GetComponentData<PowerStorage>(storageEntity);
        storage.partialCharge = partialCharge;
        EntityManager.SetComponentData(storageEntity, storage);
    }

    private void RestoreWires(CampRecord camp, Entity[] buildings, Entity caravan)
    {
        for (int wireIndex = 0; camp.wires != null && wireIndex < camp.wires.Length; wireIndex++)
        {
            Entity firstNode = BuildingAt(camp.wires[wireIndex].firstBuilding, buildings, caravan);
            Entity secondNode = BuildingAt(camp.wires[wireIndex].secondBuilding, buildings, caravan);
            if (!EntityManager.HasComponent<PowerNode>(firstNode) || !EntityManager.HasComponent<PowerNode>(secondNode)) continue;
            EntityManager.AddComponentData(EntityManager.CreateEntity(), new PowerWire { firstNode = firstNode, secondNode = secondNode });
        }
    }

    private void RestoreZombieJobs(CampRecord camp, Entity[] buildings, Entity caravan)
    {
        if (camp.zombieJobs == null || camp.zombieJobs.Length == 0 || caravan == Entity.Null) return;

        NativeHashMap<Unity.Entities.Hash128, Entity> zombieOfId = new NativeHashMap<Unity.Entities.Hash128, Entity>(64, Allocator.Temp);
        foreach ((RefRO<PersistId> persistId, Entity zombie) in SystemAPI.Query<RefRO<PersistId>>().WithAll<MinionGatherOrder>().WithEntityAccess())
            zombieOfId.TryAdd(persistId.ValueRO.value, zombie);

        foreach (ZombieJobRecord record in camp.zombieJobs)
        {
            if (!zombieOfId.TryGetValue(new Unity.Entities.Hash128(record.persistId), out Entity zombie)) continue;
            Entity node = BuildingAt(record.workBuilding, buildings, caravan);
            if (node == Entity.Null && record.hasWorldNode) node = FindWorldNode((ResourceType)record.resourceType, record.worldNodePosition);
            // Hauling a body: the moment layer has already pointed the order at the loaded one.
            if (node == Entity.Null) node = EntityManager.GetComponentData<MinionGatherOrder>(zombie).node;

            EntityManager.SetComponentData(zombie, new MinionGatherOrder
            {
                phase = (GatherPhase)record.phase,
                node = node,
                resourceType = (ResourceType)record.resourceType,
                station = caravan,
                preferredStore = BuildingAt(record.preferredStore, buildings, caravan),
                harvestTimer = record.harvestTimer,
                carriedAmount = record.carriedAmount,
                lastIssuedDestination = record.lastDestination,
                lastIssuedTime = -1000,
            });
            PutToWork(zombie, (GatherPhase)record.phase, node);
        }
        zombieOfId.Dispose();
    }

    private void PutToWork(Entity zombie, GatherPhase phase, Entity building)
    {
        if ((phase == GatherPhase.TendingSmelter || phase == GatherPhase.SmelterStorageTrip) && EntityManager.HasComponent<Smelter>(building))
        {
            Smelter smelter = EntityManager.GetComponentData<Smelter>(building);
            smelter.worker = zombie;
            EntityManager.SetComponentData(building, smelter);
        }
        if ((phase == GatherPhase.TendingGenerator || phase == GatherPhase.GeneratorStorageTrip) && EntityManager.HasComponent<GeneratorFuel>(building))
        {
            GeneratorFuel fuel = EntityManager.GetComponentData<GeneratorFuel>(building);
            fuel.worker = zombie;
            EntityManager.SetComponentData(building, fuel);
        }
    }

    // The release jobs only look at buildings that have a worker, so a load with nobody to carry it would be lost.
    private void GiveBackLoadsOfLostWorkers(Entity[] buildings)
    {
        foreach (Entity building in buildings)
        {
            if (EntityManager.HasComponent<Smelter>(building))
            {
                Smelter smelter = EntityManager.GetComponentData<Smelter>(building);
                if (smelter.worker != Entity.Null) continue;
                ResourceNode finishedScrap = EntityManager.GetComponentData<ResourceNode>(building);
                SmelterWorkRules.ReleaseWorker(ref smelter, ref finishedScrap);
                EntityManager.SetComponentData(building, smelter);
                EntityManager.SetComponentData(building, finishedScrap);
            }
            else if (EntityManager.HasComponent<GeneratorFuel>(building))
            {
                GeneratorFuel fuel = EntityManager.GetComponentData<GeneratorFuel>(building);
                if (fuel.worker != Entity.Null) continue;
                PowerRules.ReleaseGeneratorWorker(ref fuel);
                EntityManager.SetComponentData(building, fuel);
            }
        }
    }

    private Entity FindWorldNode(ResourceType resourceType, float3 savedPosition)
    {
        Entity nearestNode = Entity.Null;
        float nearestMetres = SameWorldNodeMetres;
        foreach ((RefRO<ResourceNode> resourceNode, RefRO<LocalTransform> transform, Entity nodeEntity)
            in SystemAPI.Query<RefRO<ResourceNode>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            float metres = math.distance(transform.ValueRO.Position, savedPosition);
            if (resourceNode.ValueRO.resourceType != resourceType || metres > nearestMetres) continue;
            nearestMetres = metres;
            nearestNode = nodeEntity;
        }
        return nearestNode;
    }

    private static Entity BuildingAt(int savedIndex, Entity[] buildings, Entity caravan)
    {
        if (savedIndex == CampIndex.Caravan) return caravan;
        return savedIndex >= 0 && savedIndex < buildings.Length ? buildings[savedIndex] : Entity.Null;
    }
}
