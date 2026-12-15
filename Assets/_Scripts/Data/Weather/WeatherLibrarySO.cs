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

    [Header("Lightning (thunderstorm harvest, Weather_System.md 3.3)")]
    [Tooltip("Strikes land within this many metres of the player.")]
    public float strikeRollRadiusMetres = 80f;

    [Tooltip("A caravan lightning rod this close to the roll point may catch the strike.")]
    public float rodCatchRadiusMetres = 60f;

    [Tooltip("Chance a rod in range catches the strike.")]
    [Range(0f, 1f)]
    public float rodCatchChance01 = 0.85f;

    [Tooltip("Fallback only: Electricity a rod catch adds when the ledger has no Electricity cap row. With a cap row (the caravan bakes one) a catch fills Electricity to the cap.")]
    public int electricityPerRodStrike = 10;

    [Tooltip("Scrap to install the caravan lightning rod at the workstation.")]
    public int lightningRodScrapCost = 10;

    [Tooltip("Radius of a strike's damage.")]
    public float strikeDamageRadiusMetres = 4f;

    [Tooltip("Damage a strike deals to each victim in its radius.")]
    public int strikeDamage = 35;

    [Tooltip("Seconds a struck victim is stunned.")]
    public float strikeStunSeconds = 2f;

    [Tooltip("Ragdoll force applied to a struck victim.")]
    public float strikeRagdollForce = 1.5f;

    [Tooltip("Upward launch force on a struck victim.")]
    public float strikeLaunchForceY = 8f;

    [Tooltip("Sideways launch force on a struck victim.")]
    public float strikeLaunchForceX = 5f;

}
