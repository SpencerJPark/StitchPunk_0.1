using Unity.Burst;
using Unity.Entities;

[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct LightningRodSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WeatherLibrary>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        ref WeatherLibraryBlob weatherLibrary = ref SystemAPI.GetSingleton<WeatherLibrary>().library.Value;
        int scrapCost = weatherLibrary.lightningRodScrapCost;
        int electricityPerStrike = weatherLibrary.electricityPerRodStrike;
        double elapsedTime = SystemAPI.Time.ElapsedTime;

        ComponentLookup<ResourceShortfall> resourceShortfallLookup = SystemAPI.GetComponentLookup<ResourceShortfall>();
        ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup = SystemAPI.GetComponentLookup<ResourceLedgerLink>(true);

        // Both toggles are usually disabled, so the query ignores enabled state and checks the bits by hand.
        foreach ((RefRO<Workstation> workstation,
                  EnabledRefRW<InstallLightningRodRequest> installLightningRodRequestEnabled,
                  EnabledRefRW<LightningRod> lightningRodEnabled)
                 in SystemAPI.Query<RefRO<Workstation>, EnabledRefRW<InstallLightningRodRequest>, EnabledRefRW<LightningRod>>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            if (!installLightningRodRequestEnabled.ValueRO) continue;
            installLightningRodRequestEnabled.ValueRW = false;
            if (lightningRodEnabled.ValueRO) continue;

            Entity ownerPlayer = workstation.ValueRO.ownerPlayer;
            if (ownerPlayer == Entity.Null) continue;
            Entity ledgerHolder = ResourceLedger.HolderOf(ownerPlayer, in resourceLedgerLinkLookup);
            if (!SystemAPI.HasBuffer<ResourceStack>(ledgerHolder)
                || !SystemAPI.HasBuffer<ResourceChangeRequest>(ledgerHolder)
                || !SystemAPI.HasComponent<ResourceShortfall>(ledgerHolder)) continue;

            DynamicBuffer<ResourceStack> resourceStack = SystemAPI.GetBuffer<ResourceStack>(ledgerHolder);
            DynamicBuffer<ResourceChangeRequest> resourceChangeRequests = SystemAPI.GetBuffer<ResourceChangeRequest>(ledgerHolder);
            RefRW<ResourceShortfall> resourceShortfall = resourceShortfallLookup.GetRefRW(ledgerHolder);
            EnabledRefRW<ResourceShortfall> resourceShortfallEnabled = resourceShortfallLookup.GetEnabledRefRW<ResourceShortfall>(ledgerHolder);

            // A failed spend stamps the shortfall; the rod simply is not installed.
            bool paid = ResourceLedger.TrySpendSingle(
                in resourceStack, ref resourceChangeRequests, ResourceType.ScrapMetal, scrapCost,
                elapsedTime, ref resourceShortfall.ValueRW, resourceShortfallEnabled);
            if (paid) lightningRodEnabled.ValueRW = true;
        }

        // Strikes are created by EntityManager in WeatherSystemGroup earlier this frame, so a plain query sees them.
        foreach (RefRO<LightningStrike> lightningStrike in SystemAPI.Query<RefRO<LightningStrike>>())
        {
            if (lightningStrike.ValueRO.wasRodCatch != 1) continue;
            Entity struckEntity = lightningStrike.ValueRO.struckEntity;
            if (struckEntity == Entity.Null
                || !SystemAPI.HasComponent<Workstation>(struckEntity)
                || !SystemAPI.HasComponent<LightningRod>(struckEntity)
                || !SystemAPI.IsComponentEnabled<LightningRod>(struckEntity)) continue;

            Entity ownerPlayer = SystemAPI.GetComponent<Workstation>(struckEntity).ownerPlayer;
            if (ownerPlayer == Entity.Null) continue;
            Entity ledgerHolder = ResourceLedger.HolderOf(ownerPlayer, in resourceLedgerLinkLookup);
            if (!SystemAPI.HasBuffer<ResourceChangeRequest>(ledgerHolder)) continue;

            DynamicBuffer<ResourceChangeRequest> resourceChangeRequests = SystemAPI.GetBuffer<ResourceChangeRequest>(ledgerHolder);
            // Owner 2026-12-15: a catch fills Electricity to the ledger's cap; the per-catch amount is only the uncapped fallback.
            if (TryGetElectricityCap(ledgerHolder, ref state, out int electricityCap))
                resourceChangeRequests.Add(new ResourceChangeRequest { resourceType = ResourceType.Electricity, changeType = ResourceChangeType.Set, value = electricityCap });
            else
                ResourceLedger.QueueAdd(ref resourceChangeRequests, ResourceType.Electricity, electricityPerStrike);
        }
    }

    private bool TryGetElectricityCap(Entity ledgerHolder, ref SystemState state, out int electricityCap)
    {
        electricityCap = 0;
        if (!SystemAPI.HasBuffer<StorageCapacity>(ledgerHolder)) return false;
        DynamicBuffer<StorageCapacity> storageCapacities = SystemAPI.GetBuffer<StorageCapacity>(ledgerHolder);
        for (int rowIndex = 0; rowIndex < storageCapacities.Length; rowIndex++)
        {
            if (storageCapacities[rowIndex].resourceType != ResourceType.Electricity) continue;
            electricityCap = storageCapacities[rowIndex].cap;
            return true;
        }
        return false;
    }
}
