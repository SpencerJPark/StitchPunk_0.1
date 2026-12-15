using Unity.Entities;

// Weather_System.md DECISION 3 (recommended): copies the weather schedule and wetness into the GameData WeatherSnapshot just before
// PersistentSaveSystem serializes it. Not Burst-compiled: it adds a component to GameData, like RaidAndRivalSaveSyncSystem.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct WeatherSaveSyncSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        // No weather requirement: load can only restore into components GameData already has, so the snapshot must exist everywhere.
        state.RequireForUpdate<GameDataTag>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();

        if (!entityManager.HasComponent<WeatherSnapshot>(gameDataEntity))
            entityManager.AddComponent<WeatherSnapshot>(gameDataEntity);

        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;

        // No weather yet: leave the snapshot alone so a loaded one still waiting for the weather subscene is re-saved intact.
        if (!SystemAPI.TryGetSingletonEntity<WeatherSchedule>(out Entity weatherEntity))
            return;

        WeatherSchedule schedule = entityManager.GetComponentData<WeatherSchedule>(weatherEntity);
        WeatherState weatherState = entityManager.GetComponentData<WeatherState>(weatherEntity);

        entityManager.SetComponentData(gameDataEntity, new WeatherSnapshot
        {
            hasData = 1,
            currentPreset = (byte)schedule.currentPreset,
            secondsUntilNextChange = schedule.secondsUntilNextChange,
            changeCounter = schedule.changeCounter,
            wetness01 = weatherState.wetness01
        });
    }
}
