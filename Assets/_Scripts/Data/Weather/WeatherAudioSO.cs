using UnityEngine;

// Weather_System.md DECISION 6 (owner 2026-12-15): placeholder clips behind this one asset, so the audio pass swaps one asset.
// Read directly by WorldAtmosphereDriver (presentation only, never baked). Its own file: an SO sharing a file loads as null.
[CreateAssetMenu(menuName = "Stitch Punk/Weather/Weather Audio")]
public class WeatherAudioSO : ScriptableObject
{
    [Header("Thunder")]
    [Tooltip("Sharp crack then rumble, played for strikes nearer than Close Thunder Within Metres.")]
    public AudioClip closeThunderClip;
    [Tooltip("Low rolling rumble for strikes at or beyond Close Thunder Within Metres.")]
    public AudioClip distantThunderClip;
    public float closeThunderWithinMetres = 150f;
    [Tooltip("Multiplies the distance volume (1 within the driver's full-volume distance, silent past its silent distance).")]
    public Vector2 thunderVolumeRange = new Vector2(0.15f, 1f);

    [Header("Ambience loops")]
    public AudioClip rainLoopClip;
    [Tooltip("Volume at rain01 = 0 (x) and rain01 = 1 (y).")]
    public Vector2 rainVolumeRange = new Vector2(0f, 0.6f);
    public AudioClip windLoopClip;
    [Tooltip("Volume at windStrength = 0 (x) and at Wind Strength For Full Volume (y).")]
    public Vector2 windVolumeRange = new Vector2(0f, 0.45f);
    public float windStrengthForFullVolume = 1f;
    [Tooltip("Seconds for a loop's volume to cover most of the way to its target.")]
    public float loopVolumeSmoothingSeconds = 1.5f;

    public AudioClip ThunderClipForDistance(float distanceMetres)
    {
        bool isClose = distanceMetres < closeThunderWithinMetres;
        AudioClip preferredClip = isClose ? closeThunderClip : distantThunderClip;
        return preferredClip != null ? preferredClip : (isClose ? distantThunderClip : closeThunderClip);
    }
}
