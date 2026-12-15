using UnityEngine;

// Pure placement and thunder numbers for WorldAtmosphereDriver's lightning; random values come in so tests can pin them.
public static class LightningStrikeMath
{
    public const float SpeedOfSoundMetresPerSecond = 343f;

    public static Vector3 StrikePointAroundFocus(Vector3 focusPosition, float radiusMetres, float angleRandom01, float distanceRandom01)
    {
        float angleRadians = angleRandom01 * 2f * Mathf.PI;
        // Square root spreads strikes evenly over the disc instead of bunching them at the focus.
        float distanceMetres = Mathf.Max(0f, radiusMetres) * Mathf.Sqrt(Mathf.Clamp01(distanceRandom01));
        return focusPosition + new Vector3(Mathf.Cos(angleRadians) * distanceMetres, 0f, Mathf.Sin(angleRadians) * distanceMetres);
    }

    public static float ThunderDelaySeconds(float distanceMetres)
    {
        return Mathf.Max(0f, distanceMetres) / SpeedOfSoundMetresPerSecond;
    }

    // Full volume inside fullVolumeWithinMetres, then inverse-distance, faded linearly to silence at silentBeyondMetres.
    public static float ThunderVolume01(float distanceMetres, float fullVolumeWithinMetres, float silentBeyondMetres)
    {
        float safeFullVolumeMetres = Mathf.Max(0.01f, fullVolumeWithinMetres);
        if (distanceMetres <= safeFullVolumeMetres)
        {
            return 1f;
        }
        if (distanceMetres >= silentBeyondMetres)
        {
            return 0f;
        }
        float inverseDistanceVolume = safeFullVolumeMetres / distanceMetres;
        float fadeToSilence = Mathf.Clamp01((silentBeyondMetres - distanceMetres) / Mathf.Max(0.01f, silentBeyondMetres - safeFullVolumeMetres));
        return inverseDistanceVolume * fadeToSilence;
    }
}
