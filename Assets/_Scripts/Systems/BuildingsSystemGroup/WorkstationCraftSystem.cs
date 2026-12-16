using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct WorkstationCraftSystem : ISystem
{
    private BufferLookup<ResourceStack> resourceStackLookup;
    private BufferLookup<ResourceChangeRequest> resourceChangeRequestLookup;
    private ComponentLookup<ResourceShortfall> resourceShortfallLookup;
    private ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup;

    public void OnCreate(ref SystemState state)
    {
        resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        resourceStackLookup = state.GetBufferLookup<ResourceStack>(true);
        resourceChangeRequestLookup = state.GetBufferLookup<ResourceChangeRequest>();
        resourceShortfallLookup = state.GetComponentLookup<ResourceShortfall>();
    }

    private void CraftRequestedAmmo(ref SystemState state)
    {
        NativeList<Entity> ammoWorkstations = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<CraftAmmoRequest> _, Entity workstationEntity)
                 in SystemAPI.Query<RefRO<CraftAmmoRequest>>().WithEntityAccess())
        {
            ammoWorkstations.Add(workstationEntity);
        }
        if (ammoWorkstations.Length == 0) return;

        resourceStackLookup.Update(ref state);
        resourceChangeRequestLookup.Update(ref state);
        resourceLedgerLinkLookup.Update(ref state);

        for (int workstationIndex = 0; workstationIndex < ammoWorkstations.Length; workstationIndex++)
        {
            Entity workstationEntity = ammoWorkstations[workstationIndex];
            CraftAmmoRequest ammoRequest = SystemAPI.GetComponent<CraftAmmoRequest>(workstationEntity);
            SystemAPI.SetComponentEnabled<CraftAmmoRequest>(workstationEntity, false);

            Entity ownerPlayer = SystemAPI.GetComponent<Workstation>(workstationEntity).ownerPlayer;
            if (ownerPlayer == Entity.Null) continue;
            Entity owner = ResourceLedger.HolderOf(ownerPlayer, in resourceLedgerLinkLookup);
            if (!resourceStackLookup.TryGetBuffer(owner, out DynamicBuffer<ResourceStack> resourceStack)) continue;
            if (!resourceChangeRequestLookup.TryGetBuffer(owner, out DynamicBuffer<ResourceChangeRequest> resourceChangeRequests)) continue;

            WorkstationRecipes recipes = SystemAPI.GetComponent<WorkstationRecipes>(workstationEntity);
            int roundsPerBatch;
            switch (ammoRequest.ammo)
            {
                case ResourceType.PistolRounds: roundsPerBatch = recipes.pistolRoundsPerBatch; break;
                case ResourceType.BlunderbussShot: roundsPerBatch = recipes.blunderbussShotPerBatch; break;
                case ResourceType.RifleRounds: roundsPerBatch = recipes.rifleRoundsPerBatch; break;
                default: continue;
            }

            int scrapPerBatch = recipes.scrapPerAmmoBatch;
            int affordableBatches = math.max(1, ammoRequest.batches);
            if (scrapPerBatch > 0)
                affordableBatches = math.min(affordableBatches, ResourceLedger.Get(in resourceStack, ResourceType.ScrapMetal) / scrapPerBatch);
            if (affordableBatches <= 0) continue;

            ResourceLedger.QueueAdd(ref resourceChangeRequests, ResourceType.ScrapMetal, -scrapPerBatch * affordableBatches);
            ResourceLedger.QueueAdd(ref resourceChangeRequests, ammoRequest.ammo, roundsPerBatch * affordableBatches);
        }
    }

    public void OnUpdate(ref SystemState state)
    {
        // PowerGridJob writes these and may still be running; a main-thread lookup does not wait for it by itself.
        state.EntityManager.CompleteDependencyBeforeRW<ResourceChangeRequest>();
        CraftRequestedAmmo(ref state);

        NativeList<Entity> requestingWorkstations = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<CraftRevivalRoundRequest> _, Entity workstationEntity)
                 in SystemAPI.Query<RefRO<CraftRevivalRoundRequest>>().WithEntityAccess())
        {
            requestingWorkstations.Add(workstationEntity);
        }
        if (requestingWorkstations.Length == 0) return;

        resourceStackLookup.Update(ref state);
        resourceChangeRequestLookup.Update(ref state);
        resourceShortfallLookup.Update(ref state);
        resourceLedgerLinkLookup.Update(ref state);
        double elapsedTime = SystemAPI.Time.ElapsedTime;

        for (int workstationIndex = 0; workstationIndex < requestingWorkstations.Length; workstationIndex++)
        {
            Entity workstationEntity = requestingWorkstations[workstationIndex];
            // Disabled first so an early skip below can never leave the request re-firing every frame.
            int requestedCount = math.max(1, SystemAPI.GetComponent<CraftRevivalRoundRequest>(workstationEntity).count);
            SystemAPI.SetComponentEnabled<CraftRevivalRoundRequest>(workstationEntity, false);

            Entity ownerPlayer = SystemAPI.GetComponent<Workstation>(workstationEntity).ownerPlayer;
            if (ownerPlayer == Entity.Null) continue;
            Entity owner = ResourceLedger.HolderOf(ownerPlayer, in resourceLedgerLinkLookup);
            if (!resourceStackLookup.TryGetBuffer(owner, out DynamicBuffer<ResourceStack> resourceStack)) continue;
            if (!resourceChangeRequestLookup.TryGetBuffer(owner, out DynamicBuffer<ResourceChangeRequest> resourceChangeRequests)) continue;

            WorkstationRecipes recipes = SystemAPI.GetComponent<WorkstationRecipes>(workstationEntity);
            int scrapCost = recipes.revivalRoundScrapCost;
            int electricityCost = recipes.revivalRoundElectricityCost;
            int scrapStock = ResourceLedger.Get(in resourceStack, ResourceType.ScrapMetal);
            int electricityStock = ResourceLedger.Get(in resourceStack, ResourceType.Electricity);

            // TrySpend reads the live stack, which is unchanged until ResourceChangeSystem runs,
            // so the affordable count is worked out up front instead of spending one round at a time.
            int affordableCount = requestedCount;
            if (scrapCost > 0) affordableCount = math.min(affordableCount, scrapStock / scrapCost);
            if (electricityCost > 0) affordableCount = math.min(affordableCount, electricityStock / electricityCost);

            if (affordableCount > 0)
            {
                ResourceLedger.QueueAdd(ref resourceChangeRequests, ResourceType.ScrapMetal, -scrapCost * affordableCount);
                ResourceLedger.QueueAdd(ref resourceChangeRequests, ResourceType.Electricity, -electricityCost * affordableCount);
                ResourceLedger.QueueAdd(ref resourceChangeRequests, ResourceType.RevivalRound, affordableCount);
            }

            if (affordableCount >= requestedCount || !resourceShortfallLookup.HasComponent(owner)) continue;

            // Stamp what the next round would still be missing, measured against the stock left after the spends above.
            int scrapLeft = scrapStock - scrapCost * affordableCount;
            int electricityLeft = electricityStock - electricityCost * affordableCount;
            ResourceShortfall shortfall = default;
            shortfall.stampedTime = elapsedTime;
            if (scrapLeft < scrapCost)
            {
                shortfall.resourceType = ResourceType.ScrapMetal;
                shortfall.missing = scrapCost - scrapLeft;
            }
            else
            {
                shortfall.resourceType = ResourceType.Electricity;
                shortfall.missing = electricityCost - electricityLeft;
            }
            resourceShortfallLookup[owner] = shortfall;
            resourceShortfallLookup.SetComponentEnabled(owner, true);
        }
    }
}
