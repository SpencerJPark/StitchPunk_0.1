using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

[BurstCompile]
[UpdateInGroup(typeof(WeatherSystemGroup))]
[UpdateBefore(typeof(WeatherBlendSystem))]
public partial struct WeatherScheduleSystem : ISystem
{
    public const uint FallbackWorldSeed = 0x5EED5EEDu;
    const uint FirstCountdownPurpose = 1u;
    const uint ChangePurpose = 2u;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WeatherSchedule>();
        state.RequireForUpdate<WeatherLibrary>();
        state.RequireForUpdate<WorldClock>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        WeatherLibrary weatherLibrary = SystemAPI.GetSingleton<WeatherLibrary>();
        if (!weatherLibrary.library.IsCreated)
            return;
        ref WeatherLibraryBlob library = ref weatherLibrary.library.Value;

        // The trade board's seed is saved and restored, so every roll after a reload replays. It is still 0 until the first week's
        // orders are rolled (and stays 0 if the client library never loads), so fall back rather than freeze the weather.
        uint worldSeed = FallbackWorldSeed;
        if (SystemAPI.TryGetSingleton<TradeBoard>(out TradeBoard tradeBoard) && tradeBoard.worldSeed != 0u)
            worldSeed = tradeBoard.worldSeed;

        Entity weatherEntity = SystemAPI.GetSingletonEntity<WeatherSchedule>();
        RefRW<WeatherSchedule> schedule = SystemAPI.GetComponentRW<WeatherSchedule>(weatherEntity);
        double totalWorldSeconds = SystemAPI.GetSingleton<WorldClock>().totalWorldSeconds;

        if (schedule.ValueRO.countdownStarted == 0)
        {
            Random firstRandom = RandomFor(worldSeed, schedule.ValueRO.changeCounter, FirstCountdownPurpose);
            schedule.ValueRW.secondsUntilNextChange = RollCountdownSeconds(ref library, ref firstRandom);
            schedule.ValueRW.countdownStarted = 1;
            schedule.ValueRW.lastSeenTotalWorldSeconds = totalWorldSeconds;
            return;
        }

        // Negative means resync after bake; a smaller clock means a load rewound it. Either way skip this frame's delta.
        if (schedule.ValueRO.lastSeenTotalWorldSeconds < 0.0 || totalWorldSeconds < schedule.ValueRO.lastSeenTotalWorldSeconds)
        {
            schedule.ValueRW.lastSeenTotalWorldSeconds = totalWorldSeconds;
            return;
        }

        // Counts game seconds, not frame time: the countdown pauses with the clock and a day skip ends it.
        float elapsedGameSeconds = (float)(totalWorldSeconds - schedule.ValueRO.lastSeenTotalWorldSeconds);
        schedule.ValueRW.lastSeenTotalWorldSeconds = totalWorldSeconds;
        schedule.ValueRW.secondsUntilNextChange -= elapsedGameSeconds;
        if (schedule.ValueRO.secondsUntilNextChange > 0f)
            return;

        Random random = RandomFor(worldSeed, schedule.ValueRO.changeCounter, ChangePurpose);
        int nextPresetIndex = RollNextPresetIndex(ref library, (int)schedule.ValueRO.currentPreset, ref random);
        if (nextPresetIndex >= 0)
        {
            EntityCommandBuffer commandBuffer =
                SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            Entity requestEntity = commandBuffer.CreateEntity();
            commandBuffer.AddComponent(requestEntity, new WeatherChangeRequest
            {
                preset = (WeatherPresetType)nextPresetIndex,
                blendSeconds = library.blendSeconds
            });
            schedule.ValueRW.currentPreset = (WeatherPresetType)nextPresetIndex;
        }

        schedule.ValueRW.changeCounter++;
        schedule.ValueRW.secondsUntilNextChange = RollCountdownSeconds(ref library, ref random);
    }

    public static Random RandomFor(uint worldSeed, int changeCounter, uint purpose)
    {
        return Random.CreateFromIndex(math.hash(new uint3(worldSeed, (uint)changeCounter, purpose)));
    }

    public static float RollCountdownSeconds(ref WeatherLibraryBlob library, ref Random random)
    {
        return random.NextFloat(library.minMinutesBetweenChanges, library.maxMinutesBetweenChanges) * 60f;
    }

    public static int RollNextPresetIndex(ref WeatherLibraryBlob library, int currentPresetIndex, ref Random random)
    {
        int presetCount = math.min(library.presets.Length, library.presetWeights.Length);

        float totalWeight = 0f;
        int lastEligibleIndex = -1;
        for (int presetIndex = 0; presetIndex < presetCount; presetIndex++)
        {
            if (presetIndex == currentPresetIndex || library.presetWeights[presetIndex] <= 0f)
                continue;
            totalWeight += library.presetWeights[presetIndex];
            lastEligibleIndex = presetIndex;
        }

        // A library with a single weighted preset has nothing to change to, so it never changes.
        if (totalWeight <= 0f)
            return -1;

        float roll = random.NextFloat(0f, totalWeight);
        for (int presetIndex = 0; presetIndex < presetCount; presetIndex++)
        {
            if (presetIndex == currentPresetIndex || library.presetWeights[presetIndex] <= 0f)
                continue;
            if (roll < library.presetWeights[presetIndex])
                return presetIndex;
            roll -= library.presetWeights[presetIndex];
        }

        return lastEligibleIndex;
    }
}
