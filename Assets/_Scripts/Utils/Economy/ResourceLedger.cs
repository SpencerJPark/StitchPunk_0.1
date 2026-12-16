using Unity.Entities;
using Unity.Mathematics;

// Burst-friendly reads and spends against the player ledger. Spends read the LIVE stack, not
// pending deltas: two spends in one frame can both pass (accepted, see Gotchas.md).
public static class ResourceLedger
{
    // The entity whose buffers ARE the player's ledger: the linked caravan, or the player itself.
    public static Entity HolderOf(Entity playerEntity, in ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup)
    {
        if (resourceLedgerLinkLookup.TryGetComponent(playerEntity, out ResourceLedgerLink ledgerLink)
            && ledgerLink.ledgerHolder != Entity.Null)
            return ledgerLink.ledgerHolder;
        return playerEntity;
    }

    // Main-thread twin for the HUD and debug menus.
    public static Entity HolderOf(EntityManager entityManager, Entity playerEntity)
    {
        if (entityManager.HasComponent<ResourceLedgerLink>(playerEntity))
        {
            Entity ledgerHolder = entityManager.GetComponentData<ResourceLedgerLink>(playerEntity).ledgerHolder;
            if (ledgerHolder != Entity.Null && entityManager.Exists(ledgerHolder))
                return ledgerHolder;
        }
        return playerEntity;
    }

    // Everything the player can spend: the caravan's own stock plus the stores at its camp (OS-D35).
    public static int Get(in DynamicBuffer<ResourceStack> stack, ResourceType resourceType)
    {
        for (int rowIndex = 0; rowIndex < stack.Length; rowIndex++)
            if (stack[rowIndex].resourceType == resourceType) return stack[rowIndex].amount + stack[rowIndex].inCampStores;
        return 0;
    }

    // Only what this one holder physically has, for a zombie that walks there to fetch it.
    public static int GetHeldHere(in DynamicBuffer<ResourceStack> stack, ResourceType resourceType)
    {
        for (int rowIndex = 0; rowIndex < stack.Length; rowIndex++)
            if (stack[rowIndex].resourceType == resourceType) return stack[rowIndex].amount;
        return 0;
    }

    // The ledger only changes when ResourceChangeSystem runs, so two spends in one frame must count each other.
    public static int AmountAfterPendingChanges(EntityManager entityManager, Entity ledgerHolder, ResourceType resourceType)
    {
        DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ledgerHolder, true);
        int amount = Get(in stack, resourceType);
        DynamicBuffer<ResourceChangeRequest> pendingChanges = entityManager.GetBuffer<ResourceChangeRequest>(ledgerHolder, true);
        for (int changeIndex = 0; changeIndex < pendingChanges.Length; changeIndex++)
        {
            ResourceChangeRequest change = pendingChanges[changeIndex];
            if (change.resourceType != resourceType) continue;
            amount = change.changeType == ResourceChangeType.Set ? change.value : amount + change.value;
        }
        return math.max(0, amount);
    }

    public static bool CanAfford(in DynamicBuffer<ResourceStack> stack, ResourceType resourceType, int amount)
    {
        return amount <= 0 || Get(in stack, resourceType) >= amount;
    }

    // Checks every line first, then queues all negative deltas — or stamps the first shortfall and queues nothing.
    public static bool TrySpend(
        in DynamicBuffer<ResourceStack> stack,
        ref DynamicBuffer<ResourceChangeRequest> requests,
        in SummonCostBlob cost,
        bool chargeCorpses,
        double elapsedTime,
        ref ResourceShortfall shortfall,
        EnabledRefRW<ResourceShortfall> resourceShortfallEnabled)
    {
        int corpseCost = chargeCorpses ? cost.corpses : 0;
        if (!CheckLine(in stack, ResourceType.Corpse, corpseCost, elapsedTime, ref shortfall, resourceShortfallEnabled)) return false;
        if (!CheckLine(in stack, ResourceType.ScrapMetal, cost.scrapMetal, elapsedTime, ref shortfall, resourceShortfallEnabled)) return false;
        if (!CheckLine(in stack, ResourceType.Electricity, cost.electricity, elapsedTime, ref shortfall, resourceShortfallEnabled)) return false;

        QueueSpend(ref requests, ResourceType.Corpse, corpseCost);
        QueueSpend(ref requests, ResourceType.ScrapMetal, cost.scrapMetal);
        QueueSpend(ref requests, ResourceType.Electricity, cost.electricity);
        return true;
    }

    public static bool TrySpendSingle(
        in DynamicBuffer<ResourceStack> stack,
        ref DynamicBuffer<ResourceChangeRequest> requests,
        ResourceType resourceType,
        int amount,
        double elapsedTime,
        ref ResourceShortfall shortfall,
        EnabledRefRW<ResourceShortfall> resourceShortfallEnabled)
    {
        if (!CheckLine(in stack, resourceType, amount, elapsedTime, ref shortfall, resourceShortfallEnabled)) return false;
        QueueSpend(ref requests, resourceType, amount);
        return true;
    }

    public static void QueueAdd(ref DynamicBuffer<ResourceChangeRequest> requests, ResourceType resourceType, int amount)
    {
        if (amount == 0) return;
        requests.Add(new ResourceChangeRequest { resourceType = resourceType, changeType = ResourceChangeType.Add, value = amount });
    }

    public static void QueueTakeFromHolderOnly(ref DynamicBuffer<ResourceChangeRequest> requests, ResourceType resourceType, int amount)
    {
        if (amount <= 0) return;
        requests.Add(new ResourceChangeRequest { resourceType = resourceType, changeType = ResourceChangeType.AddToHolderOnly, value = -amount });
    }

    private static void QueueSpend(ref DynamicBuffer<ResourceChangeRequest> requests, ResourceType resourceType, int amount)
    {
        if (amount <= 0) return;
        QueueAdd(ref requests, resourceType, -amount);
    }

    private static bool CheckLine(
        in DynamicBuffer<ResourceStack> stack,
        ResourceType resourceType,
        int amount,
        double elapsedTime,
        ref ResourceShortfall shortfall,
        EnabledRefRW<ResourceShortfall> resourceShortfallEnabled)
    {
        if (amount <= 0) return true;
        int available = Get(in stack, resourceType);
        if (available >= amount) return true;

        shortfall = new ResourceShortfall
        {
            resourceType = resourceType,
            missing      = amount - available,
            stampedTime  = elapsedTime,
        };
        resourceShortfallEnabled.ValueRW = true;
        return false;
    }
}
