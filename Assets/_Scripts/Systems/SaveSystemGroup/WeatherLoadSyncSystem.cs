using Unity.Entities;

// After PersistentLoadSystem patches the GameData snapshot, applies it to the live weather entity. Waits (RequireForUpdate) until the
// weather entity exists. Not Burst-compiled (structural change on the main thread), like its raid twin.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(PersistentLoadSystem))]
public partial struct WeatherLoadSyncSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameDataTag>();
        state.RequireForUpdate<WeatherSchedule>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        if (!entityManager.HasComponent<WeatherSnapshot>(gameDataEntity))
            return;

        WeatherSnapshot snapshot = entityManager.GetComponentData<WeatherSnapshot>(gameDataEntity);
        if (snapshot.hasData == 0)
            return;

        snapshot.hasData = 0;
        entityManager.SetComponentData(gameDataEntity, snapshot);

        Entity weatherEntity = SystemAPI.GetSingletonEntity<WeatherSchedule>();
        WeatherSchedule schedule = entityManager.GetComponentData<WeatherSchedule>(weatherEntity);
        schedule.secondsUntilNextChange = snapshot.secondsUntilNextChange;
        schedule.changeCounter = snapshot.changeCounter;
        schedule.countdownStarted = 1;
        // The clock's totalWorldSeconds is restored by another load sync in this group (order unknown), so resync on the next update.
        schedule.lastSeenTotalWorldSeconds = -1d;

        WeatherState weatherState = entityManager.GetComponentData<WeatherState>(weatherEntity);
        weatherState.wetness01 = snapshot.wetness01;
        entityManager.SetComponentData(weatherEntity, weatherState);

        int presetCount = System.Enum.GetValues(typeof(WeatherPresetType)).Length;
        WeatherPresetType savedPreset = (WeatherPresetType)snapshot.currentPreset;
        // A save also leaves hasData set with snapshot == live, so an unchanged preset sends nothing and this stays harmless.
        if (snapshot.currentPreset < presetCount && savedPreset != schedule.currentPreset)
        {
            schedule.currentPreset = savedPreset;
            Entity requestEntity = entityManager.CreateEntity(typeof(WeatherChangeRequest));
            entityManager.SetComponentData(requestEntity, new WeatherChangeRequest { preset = savedPreset, blendSeconds = 0f });
        }

        entityManager.SetComponentData(weatherEntity, schedule);
    }
}
