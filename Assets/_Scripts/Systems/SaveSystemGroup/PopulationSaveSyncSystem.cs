using Unity.Entities;

// Copies the live hero slots into the GameData entity's PopulationSnapshot just before PersistentSaveSystem serializes it
// (the TradeSaveSyncSystem pattern). On GameData, not the Player: the Player has no room left for 4 KB (16 KB chunk limit).
// Not Burst-compiled: it adds a component.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct PopulationSaveSyncSystem : ISystem
{
    private EntityQuery liveSnapshotQuery;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameDataTag>();
        // The saved copy also carries PopulationSnapshot, so the live one is found by excluding GameDataTag.
        liveSnapshotQuery = SystemAPI.QueryBuilder().WithAll<PopulationSnapshot>().WithNone<GameDataTag>().Build();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();

        // The load side can only restore into a component the entity already has, so it must exist from the first frame.
        if (!entityManager.HasComponent<PopulationSnapshot>(gameDataEntity))
            entityManager.AddComponent<PopulationSnapshot>(gameDataEntity);

        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;
        if (liveSnapshotQuery.IsEmptyIgnoreFilter)
            return;

        PopulationSnapshot liveSnapshot = entityManager.GetComponentData<PopulationSnapshot>(liveSnapshotQuery.GetSingletonEntity());
        liveSnapshot.hasData = 1;
        entityManager.SetComponentData(gameDataEntity, liveSnapshot);
    }
}
