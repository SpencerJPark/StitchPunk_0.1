using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

[BurstCompile]
[UpdateInGroup(typeof(WeatherSystemGroup))]
public partial struct WeatherBlendSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WeatherState>();
        state.RequireForUpdate<WeatherBlend>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        EntityCommandBuffer commandBuffer =
            SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);

        Entity weatherEntity = SystemAPI.GetSingletonEntity<WeatherState>();
        if (!SystemAPI.HasComponent<WeatherBlend>(weatherEntity))
            return;

        bool blendJustStarted = false;

        foreach ((RefRO<WeatherChangeRequest> request, Entity requestEntity)
                 in SystemAPI.Query<RefRO<WeatherChangeRequest>>().WithEntityAccess())
        {
            commandBuffer.DestroyEntity(requestEntity);

            if (!SystemAPI.TryGetSingleton<WeatherLibrary>(out WeatherLibrary weatherLibrary) || !weatherLibrary.library.IsCreated)
                continue;

            ref BlobArray<WeatherPresetBlob> presets = ref weatherLibrary.library.Value.presets;
            int presetIndex = (int)request.ValueRO.preset;
            if (presetIndex < 0 || presetIndex >= presets.Length)
                continue;

            ref WeatherPresetBlob preset = ref presets[presetIndex];
            WeatherState target = new WeatherState
            {
                windDirection = NormalizeOrDefault(preset.windDirection),
                windStrength = preset.windStrength,
                gustiness = preset.gustiness,
                cloudCover = preset.cloudCover,
                cloudSpeed = preset.cloudSpeed,
            };

            RefRW<WeatherBlend> startedBlend = SystemAPI.GetComponentRW<WeatherBlend>(weatherEntity);
            startedBlend.ValueRW.from = SystemAPI.GetComponent<WeatherState>(weatherEntity);
            startedBlend.ValueRW.target = target;
            startedBlend.ValueRW.elapsedSeconds = 0f;
            startedBlend.ValueRW.durationSeconds = math.max(request.ValueRO.blendSeconds, 0f);
            blendJustStarted = true;
        }

        RefRW<WeatherBlend> blend = SystemAPI.GetComponentRW<WeatherBlend>(weatherEntity);
        RefRW<WeatherState> weatherState = SystemAPI.GetComponentRW<WeatherState>(weatherEntity);

        if (blend.ValueRO.durationSeconds <= 0f)
        {
            if (blendJustStarted)
                weatherState.ValueRW = blend.ValueRO.target;
            return;
        }

        blend.ValueRW.elapsedSeconds += SystemAPI.Time.DeltaTime;
        float blendFraction = math.saturate(blend.ValueRO.elapsedSeconds / blend.ValueRO.durationSeconds);
        weatherState.ValueRW = LerpWeather(blend.ValueRO.from, blend.ValueRO.target, blendFraction);

        if (blendFraction >= 1f)
            blend.ValueRW.durationSeconds = 0f;
    }

    static float2 NormalizeOrDefault(float2 direction)
    {
        float lengthSquared = math.lengthsq(direction);
        return lengthSquared > 1e-8f ? direction * math.rsqrt(lengthSquared) : new float2(1f, 0f);
    }

    static WeatherState LerpWeather(in WeatherState from, in WeatherState target, float blendFraction)
    {
        return new WeatherState
        {
            windDirection = NormalizeOrDefault(math.lerp(from.windDirection, target.windDirection, blendFraction)),
            windStrength = math.lerp(from.windStrength, target.windStrength, blendFraction),
            gustiness = math.lerp(from.gustiness, target.gustiness, blendFraction),
            cloudCover = math.lerp(from.cloudCover, target.cloudCover, blendFraction),
            cloudSpeed = math.lerp(from.cloudSpeed, target.cloudSpeed, blendFraction),
        };
    }
}
