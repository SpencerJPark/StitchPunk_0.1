using Unity.Mathematics;
using UnityEngine;

// Stored in saves and requests: append new values, never insert.
public enum WeatherPresetType
{
    Calm,
    Breezy,
    Overcast,
    Storm,
    Rain
}

[CreateAssetMenu(menuName = "Stitch Punk/Weather/Weather Preset")]
public class WeatherPresetSO : ScriptableObject
{
    public WeatherPresetType type;

    [Tooltip("Angle on the XZ plane in degrees, measured from +X toward +Z.")]
    [Range(0f, 360f)] public float windDirectionDegrees;

    [Range(0f, 1f)] public float windStrength;
    [Range(0f, 1f)] public float gustiness;

    [Tooltip("Multiplier on the terrain grade's cloud strength. 1 = unchanged.")]
    public float cloudCover = 1f;

    [Tooltip("Multiplier on the terrain grade's cloud speed. 1 = unchanged.")]
    public float cloudSpeed = 1f;

    [Header("Rain, lightning and light")]
    [Tooltip("0 = dry, 1 = downpour (6,500 rain particles a second).")]
    [Range(0f, 1f)] public float rain01;

    [Tooltip("Seconds between lightning strikes. Max 0 = no lightning.")]
    public float lightningMinSeconds;
    public float lightningMaxSeconds;

    [Tooltip("Camera background brightness. 1 = unchanged.")]
    public float ambientScale = 1f;

    [Tooltip("Camera background saturation. 1 = unchanged.")]
    [Range(0f, 1f)] public float saturation = 1f;

    public WeatherPresetBlob ToBlob()
    {
        float windRadians = math.radians(windDirectionDegrees);
        return new WeatherPresetBlob
        {
            windDirection = new float2(math.cos(windRadians), math.sin(windRadians)),
            windStrength = windStrength,
            gustiness = gustiness,
            cloudCover = cloudCover,
            cloudSpeed = cloudSpeed,
            rain01 = math.saturate(rain01),
            lightningMinSeconds = math.max(lightningMinSeconds, 0f),
            lightningMaxSeconds = math.max(lightningMaxSeconds, 0f),
            ambientScale = ambientScale,
            saturation = saturation,
        };
    }

    // Used for a preset type the library has no asset for, and by WeatherAuthoring when the starting preset is missing.
    public static WeatherPresetBlob DefaultBlob()
    {
        return new WeatherPresetBlob
        {
            windDirection = new float2(1f, 0f),
            windStrength = 0.3f,
            gustiness = 0.5f,
            cloudCover = 1f,
            cloudSpeed = 1f,
            ambientScale = 1f,
            saturation = 1f,
        };
    }
}
