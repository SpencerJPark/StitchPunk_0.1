using Unity.Entities;
using Unity.Mathematics;

public struct WeatherPresetBlob
{
    public float2 windDirection;
    public float windStrength;
    public float gustiness;
    public float cloudCover;
    public float cloudSpeed;
}

public struct WeatherLibraryBlob
{
    public BlobArray<WeatherPresetBlob> presets;
}
