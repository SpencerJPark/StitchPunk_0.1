using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Drives the zombie assigned to a wood generator (CampPower_System.md CP-D2): fetch wood from storage when the hopper runs low, otherwise wait
// beside it. GatherOrderWriter.AssignGeneratorWorker assigns it. Single-threaded on purpose: the stores and the player ledger are shared.
[BurstCompile]
[UpdateInGroup(typeof(MinionActionSelectionSystemGroup))]
[UpdateAfter(typeof(MinionSmelterWorkSystem))]
public partial struct MinionGeneratorWorkSystem : ISystem
{
    private ComponentLookup<Dead>               _deadLookup;
    private ComponentLookup<LocalTransform>     _transformLookup;
    private ComponentLookup<MinionGatherOrder>  _gatherOrderLookup;
    private ComponentLookup<ResourceLedgerLink> _resourceLedgerLinkLookup;
    private ComponentLookup<GeneratorFuel>      _fuelLookup;
    private ComponentLookup<Workstation>        _workstationLookup;
    private CampStorage                         _campStorage;
    private EntityQuery                         _campStoreQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<BrainLibrary>();
        state.RequireForUpdate<GeneratorFuel>();
        _deadLookup               = state.GetComponentLookup<Dead>(true);
        _transformLookup          = state.GetComponentLookup<LocalTransform>(true);
        _gatherOrderLookup        = state.GetComponentLookup<MinionGatherOrder>(true);
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        _fuelLookup               = state.GetComponentLookup<GeneratorFuel>(false);
        _workstationLookup        = state.GetComponentLookup<Workstation>(true);
        _campStorage.CreateLookups(ref state);
        _campStoreQuery           = CampStorage.BuildStoreQuery(ref state);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _deadLookup.Update(ref state);
        _transformLookup.Update(ref state);
        _gatherOrderLookup.Update(ref state);
        _resourceLedgerLinkLookup.Update(ref state);
        _fuelLookup.Update(ref state);
        _workstationLookup.Update(ref state);
        _campStorage.Refresh(ref state, _campStoreQuery);

        // A job of its own: the work job writes MinionGatherOrder, so it cannot also look up another zombie's.
        JobHandle releaseHandle = new ReleaseLostGeneratorWorkersJob
        {
            gatherOrderLookup = _gatherOrderLookup,
            deadLookup        = _deadLookup,
        }.Schedule(state.Dependency);

        state.Dependency = new MinionGeneratorWorkJob
        {
            transformLookup          = _transformLookup,
            resourceLedgerLinkLookup = _resourceLedgerLinkLookup,
            fuelLookup               = _fuelLookup,
            workstationLookup        = _workstationLookup,
            campStorage              = _campStorage,
            aiConfig                 = SystemAPI.GetSingleton<BrainLibrary>().blob,
            elapsedTime              = SystemAPI.Time.ElapsedTime,
        }.Schedule(releaseHandle);
    }
}

// Frees a generator whose worker died, was given another order or is gone, and puts its load in the hopper.
[BurstCompile]
public partial struct ReleaseLostGeneratorWorkersJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<MinionGatherOrder> gatherOrderLookup;
    [ReadOnly] public ComponentLookup<Dead>              deadLookup;

    public void Execute(Entity generatorEntity, ref GeneratorFuel fuel)
    {
        if (fuel.worker == Entity.Null || IsStillWorkingHere(fuel.worker, generatorEntity)) return;
        PowerRules.ReleaseGeneratorWorker(ref fuel);
    }

    private bool IsStillWorkingHere(Entity worker, Entity generatorEntity)
    {
        if (!gatherOrderLookup.TryGetComponent(worker, out MinionGatherOrder gatherOrder)) return false;
        if (deadLookup.HasComponent(worker) && deadLookup.IsComponentEnabled(worker)) return false;
        return gatherOrder.node == generatorEntity
            && (gatherOrder.phase == GatherPhase.TendingGenerator || gatherOrder.phase == GatherPhase.GeneratorStorageTrip);
    }
}

[BurstCompile]
[WithAll(typeof(PlayerUnitBrain))]
[WithPresent(typeof(Dead))]
public partial struct MinionGeneratorWorkJob : IJobEntity
{
    public ComponentLookup<GeneratorFuel>                  fuelLookup;
    public CampStorage                                     campStorage;
    [ReadOnly] public ComponentLookup<LocalTransform>      transformLookup;
    [ReadOnly] public ComponentLookup<ResourceLedgerLink>  resourceLedgerLinkLookup;
    [ReadOnly] public ComponentLookup<Workstation>         workstationLookup;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob> aiConfig;
    public double elapsedTime;

    public void Execute(
        Entity                            minionEntity,
        ref MinionGatherOrder             gatherOrder,
        EnabledRefRO<Dead>                deadEnabled,
        in LocalTransform                 transform,
        in UnitData                       unitData,
        ref DynamicBuffer<UtilityActions> actions)
    {
        if (gatherOrder.phase != GatherPhase.TendingGenerator && gatherOrder.phase != GatherPhase.GeneratorStorageTrip) return;

        Entity generatorEntity = gatherOrder.node;
        if (deadEnabled.ValueRO
            || !fuelLookup.TryGetComponent(generatorEntity, out GeneratorFuel fuel)
            || fuel.worker != minionEntity
            || !transformLookup.TryGetComponent(generatorEntity, out LocalTransform generatorTransform)
            || !workstationLookup.TryGetComponent(gatherOrder.station, out Workstation workstation)
            || !transformLookup.TryGetComponent(gatherOrder.station, out LocalTransform stationTransform))
        {
            gatherOrder.phase = GatherPhase.None;
            return;
        }

        CampStorage.Home home = new CampStorage.Home
        {
            ledger        = ResourceLedger.HolderOf(workstation.ownerPlayer, in resourceLedgerLinkLookup),
            campCentre    = stationTransform.Position,
            handOverPoint = stationTransform.Position + math.rotate(stationTransform.Rotation, workstation.summonSpawnLocalOffset),
        };

        if (gatherOrder.phase == GatherPhase.GeneratorStorageTrip)
        {
            bool tripDone = FetchWoodHere(in home, transform.Position, ref fuel, out float3 nextStop);
            fuelLookup[generatorEntity] = fuel;
            if (tripDone) gatherOrder.phase = GatherPhase.TendingGenerator;
            else GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime, nextStop);
            return;
        }

        if (math.distance(transform.Position.xz, generatorTransform.Position.xz) > ConstGameData.Minions.BUILDING_REACH_METRES)
        {
            GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime,
                CampStorage.StandPositionBeside(generatorTransform.Position, transform.Position));
            return;
        }

        int deposited = math.clamp(ConstGameData.Power.WOOD_GENERATOR_HOPPER_CAP - fuel.woodInHopper, 0, fuel.woodWithWorker);
        fuel.woodInHopper   += deposited;
        fuel.woodWithWorker -= deposited;
        fuelLookup[generatorEntity] = fuel;

        if (!fuel.isSwitchedOff && fuel.woodInHopper <= ConstGameData.Power.GENERATOR_REFILL_AT_WOOD_LEFT
            && CampStorage.IsInCamp(home.campCentre, generatorTransform.Position)
            && campStorage.AmountAtCamp(in home, ResourceType.Wood) > 0)
            gatherOrder.phase = GatherPhase.GeneratorStorageTrip;
    }

    // Each store may hold only part of the load, so it takes what is within reach and returns the next place to walk to; true when done.
    private bool FetchWoodHere(in CampStorage.Home home, float3 workerPosition, ref GeneratorFuel fuel, out float3 nextStop)
    {
        nextStop = workerPosition;
        while (fuel.woodWithWorker < ConstGameData.Power.GENERATOR_WORKER_LOAD
            && campStorage.TryFindSource(in home, ResourceType.Wood, workerPosition, out CampStorage.Place source))
        {
            nextStop = source.standPosition;
            if (!source.IsReachedFrom(workerPosition)) return false;
            int taken = campStorage.Take(in source, ResourceType.Wood, ConstGameData.Power.GENERATOR_WORKER_LOAD - fuel.woodWithWorker);
            if (taken <= 0) return true;
            fuel.woodWithWorker += taken;
        }
        return true;
    }
}
