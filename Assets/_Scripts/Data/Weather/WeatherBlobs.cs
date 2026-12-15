using Unity.Entities;
using Unity.Mathematics;

public struct WeatherPresetBlob
{
    public float2 windDirection;
    public float windStrength;
    public float gustiness;
    public float cloudCover;
    public float cloudSpeed;
    public float rain01;
    public float lightningMinSeconds;
    public float lightningMaxSeconds;
    public float ambientScale;
    public float saturation;
}

public struct WeatherLibraryBlob
{
    public BlobArray<WeatherPresetBlob> presets;          // indexed by WeatherPresetType
    public BlobArray<float> presetWeights;                // indexed by WeatherPresetType; 0 = never rolled (also when the library has no preset of that type)
    public float minMinutesBetweenChanges;                // game minutes (WorldClock.totalWorldSeconds / 60)
    public float maxMinutesBetweenChanges;
    public float blendSeconds;
    public float secondsToSoakInFullRain;
    public float secondsToDryOut;

    // Thunderstorm harvest (Weather_System.md 3.3), from WeatherLibrarySO's Lightning header.
    public float strikeRollRadiusMetres;
    public float rodCatchRadiusMetres;
    public float rodCatchChance01;
    public int electricityPerRodStrike;          // fallback when the ledger has no Electricity cap row
    public int lightningRodScrapCost;
    public float strikeDamageRadiusMetres;
    public int strikeDamage;
    public float strikeStunSeconds;
    public float strikeRagdollForce;
    public float strikeLaunchForceY;
    public float strikeLaunchForceX;
}
