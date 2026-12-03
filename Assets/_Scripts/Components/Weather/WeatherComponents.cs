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

public struct GrassTrampleStamp : IComponentData
{
    public float radiusMetres;
    public float2 previousPositionXZ;
    public float2 directionXZ;
    public byte hasPrevious;
    // A corpse presses while it is thrown and once more where it comes to rest, then stops so the grass can stand back up.
    public byte deadRestingPressDone;
}

// Written by the GrassTrampleFieldRenderer MonoBehaviour onto the singleton; sizeMetres 0 = no window, collect nothing.
public struct GrassTrampleWindowRequest : IComponentData
{
    public float2 originXZ;
    public float sizeMetres;
}

// The stamp buffer singleton's rows.
public struct GrassTrampleStampEntry : IBufferElementData
{
    public float2 positionXZ;
    public float2 directionXZ;
    public float radiusMetres;
}
