using UnityEngine;

public enum WeatherPresetType
{
    Calm,
    Breezy,
    Overcast,
    Storm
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
}

[CreateAssetMenu(menuName = "Stitch Punk/Weather/Weather Library")]
public class WeatherLibrarySO : ScriptableObject
{
    public WeatherPresetSO[] presets;
}
