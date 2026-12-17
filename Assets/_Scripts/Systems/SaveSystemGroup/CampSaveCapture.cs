using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

// Writes the player's caravan, buildings, wires, ruins, the zombies' jobs and what lies on the ground (GroundSave) into the progress layer. Buildings are not MomentPersist: that layer is
// dropped whole when any component changes, and a camp must outlive an update. CampRestoreSystem reads it back.
public static class CampSaveCapture
{
    public static CampRecord Capture(EntityManager entityManager, Entity playerEntity)
    {
        entityManager.CompleteAllTrackedJobs();
        Entity caravan = CampSaveQueries.FindPlayerCaravan(entityManager);
        Dictionary<Entity, int> indexOfBuilding = new Dictionary<Entity, int>();
        if (caravan != Entity.Null) indexOfBuilding[caravan] = CampIndex.Caravan;

        return new CampRecord
        {
            hasData = true,
            caravan = CaptureCaravan(entityManager, playerEntity, caravan),
            buildings = CaptureBuildings(entityManager, indexOfBuilding),
            wires = CaptureWires(entityManager, indexOfBuilding),
            ruins = CaptureRuins(entityManager),
            zombieJobs = CaptureZombieJobs(entityManager, indexOfBuilding),
            ground = GroundSave.Capture(entityManager),
        };
    }

    private static CaravanRecord CaptureCaravan(EntityManager entityManager, Entity playerEntity, Entity caravan)
    {
        CaravanRecord record = new CaravanRecord { paidSummons = Array.Empty<SummonRecord>() };
        if (caravan == Entity.Null) return record;

        record.exists = true;
        record.playerWasDriving = CampSaveQueries.IsDriving(entityManager, playerEntity)
            && entityManager.GetComponentData<DrivingCaravan>(playerEntity).caravan == caravan;
        record.playerWasAboard = record.playerWasDriving || CampSaveQueries.IsSeatedInside(entityManager, playerEntity);

        LocalTransform transform = entityManager.GetComponentData<LocalTransform>(caravan);
        record.position = transform.Position;
        record.rotation = transform.Rotation;
        CaravanDriveState driveState = entityManager.GetComponentData<CaravanDriveState>(caravan);
        record.headingDegrees = driveState.headingDegrees;
        record.wheelSpinRadians = driveState.wheelSpinRadians;
        record.pitchRadians = driveState.pitchRadians;
        record.rollRadians = driveState.rollRadians;
        record.facing = (int)driveState.facing;

        record.health = entityManager.GetComponentData<Health>(caravan).healthAmount;
        if (entityManager.HasComponent<PowerStorage>(caravan)) record.partialCharge = entityManager.GetComponentData<PowerStorage>(caravan).partialCharge;
        if (entityManager.HasComponent<WorkstationFurnace>(caravan))
        {
            WorkstationFurnace furnace = entityManager.GetComponentData<WorkstationFurnace>(caravan);
            record.furnaceIsBurning = furnace.isBurning;
            record.furnaceBurnRate = (int)furnace.burnRate;
            record.furnaceBurnTimer = furnace.burnTimer;
        }
        if (entityManager.HasBuffer<CaravanExitLineEntry>(caravan))
        {
            DynamicBuffer<CaravanExitLineEntry> exitLine = entityManager.GetBuffer<CaravanExitLineEntry>(caravan, true);
            record.paidSummons = new SummonRecord[exitLine.Length];
            for (int entryIndex = 0; entryIndex < exitLine.Length; entryIndex++)
                record.paidSummons[entryIndex] = new SummonRecord { unitType = (int)exitLine[entryIndex].unitType, exitStyle = (int)exitLine[entryIndex].style };
        }
        return record;
    }

    private static BuildingRecord[] CaptureBuildings(EntityManager entityManager, Dictionary<Entity, int> indexOfBuilding)
    {
        List<BuildingRecord> records = new List<BuildingRecord>();
        using (EntityQuery placedQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlacedBuilding>(), ComponentType.ReadOnly<LocalTransform>()))
        using (NativeArray<Entity> placedEntities = placedQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity building in placedEntities)
            {
                PlacedBuilding placed = entityManager.GetComponentData<PlacedBuilding>(building);
                string buildingId = CampSaveQueries.BuildingIdOf(entityManager, placed.definitionIndex);
                if (buildingId.Length == 0) continue;
                indexOfBuilding[building] = records.Count;
                records.Add(CaptureBuilding(entityManager, building, in placed, buildingId));
            }
        }
        return records.ToArray();
    }

    private static BuildingRecord CaptureBuilding(EntityManager entityManager, Entity building, in PlacedBuilding placed, string buildingId)
    {
        LocalTransform transform = entityManager.GetComponentData<LocalTransform>(building);
        BuildingRecord record = new BuildingRecord
        {
            buildingId = buildingId,
            position = transform.Position,
            rotation = transform.Rotation,
            originCellX = placed.originCell.x,
            originCellZ = placed.originCell.y,
            rotationQuarterTurns = placed.rotationQuarterTurns,
            stock = Array.Empty<StockRecord>(),
        };

        if (entityManager.HasComponent<BuildingNeglect>(building))
        {
            BuildingNeglect neglect = entityManager.GetComponentData<BuildingNeglect>(building);
            record.lastCheckedWorldSeconds = neglect.lastCheckedWorldSeconds;
            record.neglect01 = neglect.neglect01;
            record.timesRobbed = neglect.timesRobbed;
            record.news = (int)neglect.news;
            record.newsWorldSecondsLeft = neglect.newsWorldSecondsLeft;
        }
        if (entityManager.HasBuffer<ResourceStack>(building))
        {
            DynamicBuffer<ResourceStack> stockRows = entityManager.GetBuffer<ResourceStack>(building, true);
            record.stock = new StockRecord[stockRows.Length];
            for (int rowIndex = 0; rowIndex < stockRows.Length; rowIndex++)
                record.stock[rowIndex] = new StockRecord { resourceType = (int)stockRows[rowIndex].resourceType, amount = stockRows[rowIndex].amount };
        }
        if (entityManager.HasComponent<PowerStorage>(building)) record.partialCharge = entityManager.GetComponentData<PowerStorage>(building).partialCharge;
        if (entityManager.HasComponent<BodyCooler>(building)) record.coolerWarmSeconds = entityManager.GetComponentData<BodyCooler>(building).warmSeconds;
        if (entityManager.HasComponent<GeneratorFuel>(building))
        {
            GeneratorFuel fuel = entityManager.GetComponentData<GeneratorFuel>(building);
            record.woodInHopper = fuel.woodInHopper;
            record.burnSecondsLeft = fuel.burnSecondsLeft;
            record.isSwitchedOff = fuel.isSwitchedOff;
            record.woodWithWorker = fuel.woodWithWorker;
        }
        if (entityManager.HasComponent<Smelter>(building))
        {
            Smelter smelter = entityManager.GetComponentData<Smelter>(building);
            record.oreInHopper = smelter.oreInHopper;
            record.woodInHopper = smelter.woodInHopper;
            record.smeltTimer = smelter.cycleTimer;
            record.oreWithWorker = smelter.oreWithWorker;
            record.woodWithWorker = smelter.woodWithWorker;
            record.scrapWithWorker = smelter.scrapWithWorker;
            record.finishedScrap = entityManager.GetComponentData<ResourceNode>(building).remaining;
        }
        return record;
    }

    private static WireRecord[] CaptureWires(EntityManager entityManager, Dictionary<Entity, int> indexOfBuilding)
    {
        List<WireRecord> records = new List<WireRecord>();
        using (EntityQuery wireQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PowerWire>()))
        using (NativeArray<PowerWire> wires = wireQuery.ToComponentDataArray<PowerWire>(Allocator.Temp))
        {
            foreach (PowerWire wire in wires)
                if (indexOfBuilding.TryGetValue(wire.firstNode, out int firstIndex) && indexOfBuilding.TryGetValue(wire.secondNode, out int secondIndex))
                    records.Add(new WireRecord { firstBuilding = firstIndex, secondBuilding = secondIndex });
        }
        return records.ToArray();
    }

    private static RuinRecord[] CaptureRuins(EntityManager entityManager)
    {
        List<RuinRecord> records = new List<RuinRecord>();
        using (EntityQuery ruinQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<BuildingRuin>(), ComponentType.ReadOnly<LocalTransform>()))
        using (NativeArray<Entity> ruinEntities = ruinQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity ruinEntity in ruinEntities)
            {
                BuildingRuin ruin = entityManager.GetComponentData<BuildingRuin>(ruinEntity);
                LocalTransform transform = entityManager.GetComponentData<LocalTransform>(ruinEntity);
                records.Add(new RuinRecord
                {
                    buildingId = CampSaveQueries.BuildingIdOf(entityManager, ruin.definitionIndex),
                    position = transform.Position,
                    rotation = transform.Rotation,
                    fate = (int)ruin.fate,
                    happenedWorldSeconds = ruin.happenedWorldSeconds,
                });
            }
        }
        return records.ToArray();
    }

    // The moment layer keeps the zombie but not what its order points at: a load breaks every link to a building, a tree or the caravan.
    private static ZombieJobRecord[] CaptureZombieJobs(EntityManager entityManager, Dictionary<Entity, int> indexOfBuilding)
    {
        List<ZombieJobRecord> records = new List<ZombieJobRecord>();
        using (EntityQuery workerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PersistId>(), ComponentType.ReadOnly<MinionGatherOrder>()))
        using (NativeArray<Entity> workers = workerQuery.ToEntityArray(Allocator.Temp))
        {
            foreach (Entity worker in workers)
            {
                MinionGatherOrder order = entityManager.GetComponentData<MinionGatherOrder>(worker);
                // A shop's minder finds its counter by spot id (ShopMinder).
                if (order.phase == GatherPhase.None || order.phase == GatherPhase.MindingShop) continue;

                ZombieJobRecord record = new ZombieJobRecord
                {
                    persistId = entityManager.GetComponentData<PersistId>(worker).value.ToString(),
                    phase = (int)order.phase,
                    resourceType = (int)order.resourceType,
                    workBuilding = IndexOf(order.node, indexOfBuilding),
                    preferredStore = IndexOf(order.preferredStore, indexOfBuilding),
                    harvestTimer = order.harvestTimer,
                    carriedAmount = order.carriedAmount,
                    lastDestination = order.lastIssuedDestination,
                };
                if (record.workBuilding == CampIndex.None && entityManager.HasComponent<ResourceNode>(order.node) && entityManager.HasComponent<LocalTransform>(order.node))
                {
                    record.hasWorldNode = true;
                    record.worldNodePosition = entityManager.GetComponentData<LocalTransform>(order.node).Position;
                }
                records.Add(record);
            }
        }
        return records.ToArray();
    }

    private static int IndexOf(Entity building, Dictionary<Entity, int> indexOfBuilding)
    {
        return indexOfBuilding.TryGetValue(building, out int buildingIndex) ? buildingIndex : CampIndex.None;
    }
}

public static class CampSaveQueries
{
    // The caravan with a work table. Travelling wagons have no Workstation.
    public static Entity FindPlayerCaravan(EntityManager entityManager)
    {
        using (EntityQuery caravanQuery = entityManager.CreateEntityQuery(
            ComponentType.ReadOnly<Caravan>(), ComponentType.ReadOnly<Workstation>(), ComponentType.ReadOnly<LocalTransform>(),
            ComponentType.Exclude<TravellingCaravan>()))
        using (NativeArray<Entity> caravans = caravanQuery.ToEntityArray(Allocator.Temp))
        {
            return caravans.Length > 0 ? caravans[0] : Entity.Null;
        }
    }

    public static bool IsSeatedInside(EntityManager entityManager, Entity playerEntity)
    {
        return entityManager.HasComponent<WorkstationMounted>(playerEntity) && entityManager.IsComponentEnabled<WorkstationMounted>(playerEntity);
    }

    public static bool IsDriving(EntityManager entityManager, Entity playerEntity)
    {
        return entityManager.HasComponent<DrivingCaravan>(playerEntity) && entityManager.IsComponentEnabled<DrivingCaravan>(playerEntity);
    }

    public static string BuildingIdOf(EntityManager entityManager, int definitionIndex)
    {
        if (!TryGetLibrary(entityManager, out BuildingLibrary buildingLibrary, out Entity libraryEntity)) return "";
        ref BuildingLibraryBlob library = ref buildingLibrary.library.Value;
        return definitionIndex >= 0 && definitionIndex < library.definitions.Length ? library.definitions[definitionIndex].buildingId.ToString() : "";
    }

    // -1 when the game no longer has the building.
    public static int DefinitionIndexOf(ref BuildingLibraryBlob library, string buildingId)
    {
        for (int definitionIndex = 0; definitionIndex < library.definitions.Length; definitionIndex++)
            if (library.definitions[definitionIndex].buildingId.ToString() == buildingId) return definitionIndex;
        return -1;
    }

    public static bool TryGetLibrary(EntityManager entityManager, out BuildingLibrary buildingLibrary, out Entity libraryEntity)
    {
        using (EntityQuery libraryQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<BuildingLibrary>()))
        {
            buildingLibrary = default;
            libraryEntity = Entity.Null;
            if (libraryQuery.CalculateEntityCount() != 1) return false;
            libraryEntity = libraryQuery.GetSingletonEntity();
            buildingLibrary = entityManager.GetComponentData<BuildingLibrary>(libraryEntity);
            return buildingLibrary.library.IsCreated;
        }
    }
}
