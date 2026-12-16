using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Takes what was spent at camp out of the stores there, then tells each ledger what those stores still hold, so every spender
// and the HUD count them without knowing they exist (OS-D35). A caravan that drives off stops counting them.
[BurstCompile]
[UpdateInGroup(typeof(PlayerResourceSystemGroup))]
[UpdateAfter(typeof(ResourceChangeSystem))]
public partial struct CampStoreSettleSystem : ISystem
{
    private EntityQuery                          _ledgerQuery;
    private EntityQuery                          _storeQuery;
    private BufferLookup<ResourceStack>          _stackLookup;
    private ComponentLookup<LocalTransform>      _transformLookup;
    private ComponentLookup<ResourceLedgerLink>  _resourceLedgerLinkLookup;
    private ComponentLookup<CampStore>           _campStoreLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        _ledgerQuery              = SystemAPI.QueryBuilder().WithAll<ResourceStack, LocalTransform>().WithNone<CampStore>().Build();
        _storeQuery               = SystemAPI.QueryBuilder().WithAll<CampStore, ResourceStack, LocalTransform>().Build();
        _stackLookup              = state.GetBufferLookup<ResourceStack>(false);
        _transformLookup          = state.GetComponentLookup<LocalTransform>(true);
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        _campStoreLookup          = state.GetComponentLookup<CampStore>(true);
        state.RequireForUpdate(_ledgerQuery);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _stackLookup.Update(ref state);
        _transformLookup.Update(ref state);
        _resourceLedgerLinkLookup.Update(ref state);
        _campStoreLookup.Update(ref state);

        state.Dependency = new CampStoreSettleJob
        {
            ledgerEntities           = _ledgerQuery.ToEntityArray(state.WorldUpdateAllocator),
            storeEntities            = _storeQuery.ToEntityArray(state.WorldUpdateAllocator),
            stackLookup              = _stackLookup,
            transformLookup          = _transformLookup,
            resourceLedgerLinkLookup = _resourceLedgerLinkLookup,
            campStoreLookup          = _campStoreLookup,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
public struct CampStoreSettleJob : IJob
{
    [ReadOnly] public NativeArray<Entity>                 ledgerEntities;
    [ReadOnly] public NativeArray<Entity>                 storeEntities;
    public BufferLookup<ResourceStack>                    stackLookup;
    [ReadOnly] public ComponentLookup<LocalTransform>     transformLookup;
    [ReadOnly] public ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup;
    [ReadOnly] public ComponentLookup<CampStore>          campStoreLookup;

    public void Execute()
    {
        for (int ledgerIndex = 0; ledgerIndex < ledgerEntities.Length; ledgerIndex++)
        {
            Entity ledgerEntity = ledgerEntities[ledgerIndex];
            // The player's own rows are spare once the caravan holds the ledger.
            bool ledgerIsElsewhere = resourceLedgerLinkLookup.TryGetComponent(ledgerEntity, out ResourceLedgerLink ledgerLink)
                && ledgerLink.ledgerHolder != Entity.Null;
            float3 campCentre = transformLookup[ledgerEntity].Position;

            DynamicBuffer<ResourceStack> ledgerRows = stackLookup[ledgerEntity];
            for (int rowIndex = 0; rowIndex < ledgerRows.Length; rowIndex++)
            {
                ResourceStack ledgerRow = ledgerRows[rowIndex];
                ledgerRow.inCampStores = 0;
                if (!ledgerIsElsewhere)
                {
                    ledgerRow.inCampStores = PayFromStoresAndCountWhatIsLeft(ledgerRow.resourceType, campCentre, ref ledgerRow.owedByCampStores);
                }
                ledgerRow.owedByCampStores = 0;
                ledgerRows[rowIndex] = ledgerRow;
            }
        }
    }

    private int PayFromStoresAndCountWhatIsLeft(ResourceType resourceType, float3 campCentre, ref int owed)
    {
        int leftInStores = 0;
        for (int storeIndex = 0; storeIndex < storeEntities.Length; storeIndex++)
        {
            Entity storeEntity = storeEntities[storeIndex];
            if (campStoreLookup[storeEntity].resourceType != resourceType) continue;
            if (!CampStorage.IsInCamp(campCentre, transformLookup[storeEntity].Position)) continue;

            DynamicBuffer<ResourceStack> storeRows = stackLookup[storeEntity];
            for (int rowIndex = 0; rowIndex < storeRows.Length; rowIndex++)
            {
                ResourceStack storeRow = storeRows[rowIndex];
                if (storeRow.resourceType != resourceType) continue;
                int paid = math.min(storeRow.amount, owed);
                storeRow.amount -= paid;
                owed            -= paid;
                leftInStores    += storeRow.amount;
                storeRows[rowIndex] = storeRow;
            }
        }
        return leftInStores;
    }
}
