using Unity.Entities;
using Unity.Mathematics;

// cloudCover and cloudSpeed are multipliers on the terrain grade's cloud values; 1 = unchanged.
public struct WeatherState : IComponentData
{
    public float2 windDirection;
    public float windStrength;
    public float gustiness;
    public float cloudCover;
    public float cloudSpeed;
}

// One-frame signal entity, consumed and destroyed by WeatherBlendSystem.
public struct WeatherChangeRequest : IComponentData
{
    public WeatherPresetType preset;
    public float blendSeconds;
}

// Lives on the WeatherState singleton entity. durationSeconds 0 = idle.
public struct WeatherBlend : IComponentData
{
    public WeatherState from;
    public WeatherState target;
    public float elapsedSeconds;
    public float durationSeconds;
}
