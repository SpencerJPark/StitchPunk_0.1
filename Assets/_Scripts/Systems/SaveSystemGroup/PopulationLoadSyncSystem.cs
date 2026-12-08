using Unity.Entities;

// After PersistentLoadSystem has patched the GameData entity's snapshot from the file, writes it back into the live hero slots.
// hasData is the "something to apply" flag: a save sets it too, but then the copy equals live and nothing changes.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(PersistentLoadSystem))]
public partial struct PopulationLoadSyncSystem : ISystem
{
    private EntityQuery liveSnapshotQuery;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameDataTag>();
        liveSnapshotQuery = SystemAPI.QueryBuilder().WithAll<PopulationSnapshot>().WithNone<GameDataTag>().Build();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity savedCopyEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        if (!entityManager.HasComponent<PopulationSnapshot>(savedCopyEntity))
            return;

        PopulationSnapshot savedSnapshot = entityManager.GetComponentData<PopulationSnapshot>(savedCopyEntity);
        if (savedSnapshot.hasData == 0)
            return;

        savedSnapshot.hasData = 0;
        entityManager.SetComponentData(savedCopyEntity, savedSnapshot);
        if (liveSnapshotQuery.IsEmptyIgnoreFilter)
            return;

        Entity liveEntity = liveSnapshotQuery.GetSingletonEntity();
        PopulationSnapshot liveSnapshot = entityManager.GetComponentData<PopulationSnapshot>(liveEntity);
        if (SnapshotMatchesLive(in savedSnapshot, in liveSnapshot))
            return;

        liveSnapshot.nextHouseholdId = savedSnapshot.nextHouseholdId;
        liveSnapshot.heroSlots = savedSnapshot.heroSlots;
        // Household bodies are not saved, so every occupied slot walks its household out of the door again.
        for (int slotIndex = 0; slotIndex < liveSnapshot.heroSlots.Length; slotIndex++)
        {
            HeroSlotRecord record = liveSnapshot.heroSlots[slotIndex];
            if (record.state == HeroSlotState.Occupied)
            {
                record.respawnHouseholdAfterLoad = true;
                liveSnapshot.heroSlots[slotIndex] = record;
            }
        }
        entityManager.SetComponentData(liveEntity, liveSnapshot);
    }

    private static bool SnapshotMatchesLive(in PopulationSnapshot savedSnapshot, in PopulationSnapshot liveSnapshot)
    {
        if (savedSnapshot.nextHouseholdId != liveSnapshot.nextHouseholdId || savedSnapshot.heroSlots.Length != liveSnapshot.heroSlots.Length)
            return false;

        for (int slotIndex = 0; slotIndex < liveSnapshot.heroSlots.Length; slotIndex++)
        {
            HeroSlotRecord saved = savedSnapshot.heroSlots[slotIndex];
            HeroSlotRecord live = liveSnapshot.heroSlots[slotIndex];
            if (saved.workSpotId != live.workSpotId || saved.householdId != live.householdId || saved.state != live.state
                || saved.vacantSinceWorldDay != live.vacantSinceWorldDay || saved.refillAtWorldDay != live.refillAtWorldDay
                || saved.designSeed != live.designSeed)
                return false;
        }
        return true;
    }
}
