using System;
using UnityEngine;

// Its own file on purpose: an asset of a ScriptableObject class that shares another class's file saves with no script and loads as null.
[CreateAssetMenu(menuName = "Stitch Punk/Weather/Weather Library")]
public class WeatherLibrarySO : ScriptableObject
{
    [Serializable]
    public struct WeatherPresetWeight
    {
        public WeatherPresetType preset;
        public float weight;
    }

    public WeatherPresetSO[] presets;

    // Weather_System.md DECISION 2 (owner 2026-12-15: "Stormier", every preset equally likely): these defaults are the one place the schedule numbers live.
    [Header("Schedule (WeatherScheduleSystem)")]
    [Tooltip("Relative chance of each preset at a change. A preset with no asset in Presets is skipped whatever its weight.")]
    public WeatherPresetWeight[] presetWeights =
    {
        new WeatherPresetWeight { preset = WeatherPresetType.Calm, weight = 20f },
        new WeatherPresetWeight { preset = WeatherPresetType.Breezy, weight = 20f },
        new WeatherPresetWeight { preset = WeatherPresetType.Overcast, weight = 20f },
        new WeatherPresetWeight { preset = WeatherPresetType.Rain, weight = 20f },
        new WeatherPresetWeight { preset = WeatherPresetType.Storm, weight = 20f },
    };

    [Tooltip("Game minutes (pauses with the clock) between weather changes: x = shortest, y = longest.")]
    public Vector2 minutesBetweenChanges = new Vector2(4f, 10f);

    [Tooltip("Real seconds to blend from one preset to the next.")]
    public float blendSeconds = 40f;

    [Header("Wetness (WeatherWetnessSystem)")]
    [Tooltip("Seconds of full rain to soak the ground from dry; lighter rain soaks slower in proportion.")]
    public float secondsToSoakInFullRain = 90f;

    [Tooltip("Seconds with no rain to dry the ground from soaked.")]
    public float secondsToDryOut = 300f;
}
