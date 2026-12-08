using Unity.Entities;

// Copies the live hero slots into the Player's PopulationSnapshot just before PersistentSaveSystem serializes it
// (the TradeSaveSyncSystem pattern). Not Burst-compiled: it adds a component to the Player.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct PopulationSaveSyncSystem : ISystem
{
    private EntityQuery liveSnapshotQuery;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<GameDataTag>();
        // The Player's copy also carries PopulationSnapshot, so the live one is found by excluding Player.
        liveSnapshotQuery = SystemAPI.QueryBuilder().WithAll<PopulationSnapshot>().WithNone<Player>().Build();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();

        // The load side can only restore into a component the Player already has, so it must exist from the first frame.
        if (!entityManager.HasComponent<PopulationSnapshot>(playerEntity))
            entityManager.AddComponent<PopulationSnapshot>(playerEntity);

        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;
        if (liveSnapshotQuery.IsEmptyIgnoreFilter)
            return;

        PopulationSnapshot liveSnapshot = entityManager.GetComponentData<PopulationSnapshot>(liveSnapshotQuery.GetSingletonEntity());
        liveSnapshot.hasData = 1;
        entityManager.SetComponentData(playerEntity, liveSnapshot);
    }
}
