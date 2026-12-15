using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

[BurstCompile]
[UpdateInGroup(typeof(WeatherSystemGroup))]
[UpdateAfter(typeof(WeatherBlendSystem))]
public partial struct WeatherWetnessSystem : ISystem
{
    const float DefaultSecondsToSoakInFullRain = 90f;
    const float DefaultSecondsToDryOut = 300f;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WeatherState>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float soakSeconds = DefaultSecondsToSoakInFullRain;
        float drySeconds = DefaultSecondsToDryOut;
        if (SystemAPI.TryGetSingleton<WeatherLibrary>(out WeatherLibrary weatherLibrary) && weatherLibrary.library.IsCreated)
        {
            soakSeconds = weatherLibrary.library.Value.secondsToSoakInFullRain;
            drySeconds = weatherLibrary.library.Value.secondsToDryOut;
        }
        soakSeconds = math.max(soakSeconds, 0.01f);
        drySeconds = math.max(drySeconds, 0.01f);

        float deltaSeconds = SystemAPI.Time.DeltaTime;
        RefRW<WeatherState> weather = SystemAPI.GetSingletonRW<WeatherState>();

        float wetness01 = weather.ValueRO.wetness01;
        if (weather.ValueRO.rain01 > 0f)
            wetness01 += weather.ValueRO.rain01 / soakSeconds * deltaSeconds;
        else
            wetness01 -= deltaSeconds / drySeconds;

        weather.ValueRW.wetness01 = math.saturate(wetness01);
    }
}
