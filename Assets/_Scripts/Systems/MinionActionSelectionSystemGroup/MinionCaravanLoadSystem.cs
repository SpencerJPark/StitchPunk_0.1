using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Drives a zombie told to load the caravan from a store (OS-D37): walk to the store, carry a load to the caravan, repeat until the store
// is empty or the caravan is full, then stand down. GatherOrderWriter.OrderToStore assigns it.
// The goods stay on the store's books until they land in the caravan, so a zombie that is killed, re-ordered or left behind loses nothing.
// Single-threaded on purpose: the stores and the player ledger are shared.
[BurstCompile]
[UpdateInGroup(typeof(MinionActionSelectionSystemGroup))]
[UpdateAfter(typeof(MinionSmelterWorkSystem))]
public partial struct MinionCaravanLoadSystem : ISystem
{
    private ComponentLookup<LocalTransform>     _transformLookup;
    private ComponentLookup<ResourceLedgerLink> _resourceLedgerLinkLookup;
    private ComponentLookup<Workstation>        _workstationLookup;
    private CampStorage                         _campStorage;
    private EntityQuery                         _campStoreQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<BrainLibrary>();
        _transformLookup          = state.GetComponentLookup<LocalTransform>(true);
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        _workstationLookup        = state.GetComponentLookup<Workstation>(true);
        _campStorage.CreateLookups(ref state);
        _campStoreQuery           = CampStorage.BuildStoreQuery(ref state);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _transformLookup.Update(ref state);
        _resourceLedgerLinkLookup.Update(ref state);
        _workstationLookup.Update(ref state);
        _campStorage.Refresh(ref state, _campStoreQuery);

        state.Dependency = new MinionCaravanLoadJob
        {
            transformLookup          = _transformLookup,
            resourceLedgerLinkLookup = _resourceLedgerLinkLookup,
            workstationLookup        = _workstationLookup,
            campStorage              = _campStorage,
            aiConfig                 = SystemAPI.GetSingleton<BrainLibrary>().blob,
            elapsedTime              = SystemAPI.Time.ElapsedTime,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(PlayerUnitBrain))]
[WithPresent(typeof(Dead))]
public partial struct MinionCaravanLoadJob : IJobEntity
{
    public CampStorage                                     campStorage;
    [ReadOnly] public ComponentLookup<LocalTransform>      transformLookup;
    [ReadOnly] public ComponentLookup<ResourceLedgerLink>  resourceLedgerLinkLookup;
    [ReadOnly] public ComponentLookup<Workstation>         workstationLookup;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob> aiConfig;
    public double elapsedTime;

    public void Execute(
        ref MinionGatherOrder             gatherOrder,
        EnabledRefRO<Dead>                deadEnabled,
        in LocalTransform                 transform,
        in UnitData                       unitData,
        ref DynamicBuffer<UtilityActions> actions)
    {
        if (gatherOrder.phase != GatherPhase.LoadingAtStore && gatherOrder.phase != GatherPhase.CarryingToCaravan) return;

        if (deadEnabled.ValueRO
            || !workstationLookup.TryGetComponent(gatherOrder.station, out Workstation workstation)
            || !transformLookup.TryGetComponent(gatherOrder.station, out LocalTransform stationTransform))
        {
            StandDown(ref gatherOrder);
            return;
        }

        CampStorage.Home home = new CampStorage.Home
        {
            ledger        = ResourceLedger.HolderOf(workstation.ownerPlayer, in resourceLedgerLinkLookup),
            campCentre    = stationTransform.Position,
            handOverPoint = stationTransform.Position + math.rotate(stationTransform.Rotation, workstation.summonSpawnLocalOffset),
        };
        // False once the store is gone or the caravan has driven off without it.
        if (!campStorage.TryGetStoreAtCamp(in home, gatherOrder.node, gatherOrder.resourceType, transform.Position, out CampStorage.Place store))
        {
            StandDown(ref gatherOrder);
            return;
        }

        if (gatherOrder.phase == GatherPhase.LoadingAtStore)
        {
            int loadAmount = math.min(ConstGameData.Gathering.CARAVAN_LOADER_LOAD, campStorage.AmountLoadable(in store, in home, gatherOrder.resourceType));
            if (loadAmount <= 0)
            {
                StandDown(ref gatherOrder);
                return;
            }
            if (!store.IsReachedFrom(transform.Position))
            {
                GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime, store.standPosition);
                return;
            }
            gatherOrder.carriedAmount = loadAmount;
            gatherOrder.phase = GatherPhase.CarryingToCaravan;
            return;
        }

        CampStorage.Place caravan = CampStorage.CaravanPlace(in home);
        if (!caravan.IsReachedFrom(transform.Position))
        {
            GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime, caravan.standPosition);
            return;
        }
        campStorage.MoveToCaravan(in store, in home, gatherOrder.resourceType, gatherOrder.carriedAmount);
        gatherOrder.carriedAmount = 0;
        gatherOrder.phase = GatherPhase.LoadingAtStore;
    }

    private static void StandDown(ref MinionGatherOrder gatherOrder)
    {
        gatherOrder.phase = GatherPhase.None;
        gatherOrder.carriedAmount = 0;
    }
}
