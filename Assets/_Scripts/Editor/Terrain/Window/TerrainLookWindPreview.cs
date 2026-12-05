#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public struct TerrainLookWindValues
{
    public float directionDegrees;
    public float strength;
    public float gustiness;
}

public static class TerrainLookWindPreview
{
    public const float GustDurationSeconds = 3f;

    static WeatherPresetSO previewedPreset;
    static bool gustRunning;
    static double gustStartTime;
    static TerrainLookWindValues gustBaseline;
    static bool updateHooked;

    public static event Action Changed;

    public static bool IsGustRunning
    {
        get { return gustRunning; }
    }

    public static WeatherPresetSO PreviewedPreset
    {
        get { return previewedPreset; }
    }

    public static void PreviewPreset(WeatherPresetSO preset)
    {
        if (preset == null)
        {
            StopPreview();
            return;
        }
        previewedPreset = preset;
        HookUpdate();
        Changed?.Invoke();
    }

    public static void StopPreview()
    {
        if (previewedPreset == null)
        {
            return;
        }
        previewedPreset = null;
        Tick();
        Changed?.Invoke();
    }

    public static void StartGust()
    {
        gustBaseline = previewedPreset != null ? ReadPresetValues(previewedPreset) : ReadCurrentGlobalValues();
        gustStartTime = EditorApplication.timeSinceStartup;
        gustRunning = true;
        HookUpdate();
        Changed?.Invoke();
    }

    public static TerrainLookWindValues ComputeGustValues(TerrainLookWindValues baseline, float elapsedSeconds, float durationSeconds)
    {
        if (durationSeconds <= 0f)
        {
            return baseline;
        }
        float progress = elapsedSeconds / durationSeconds;
        if (progress <= 0f || progress >= 1f)
        {
            return baseline;
        }
        float envelope = Mathf.Sin(Mathf.PI * progress);
        TerrainLookWindValues gusted = baseline;
        gusted.strength = Mathf.Lerp(baseline.strength, 1f, envelope);
        gusted.gustiness = Mathf.Lerp(baseline.gustiness, 1f, envelope);
        return gusted;
    }

    public static bool TryResolveOverride(bool hasPreview, TerrainLookWindValues previewValues, bool gustRunning, TerrainLookWindValues gustBaseline, float gustElapsedSeconds, float gustDurationSeconds, out TerrainLookWindValues resolved)
    {
        if (gustRunning && gustElapsedSeconds < gustDurationSeconds)
        {
            resolved = ComputeGustValues(gustBaseline, gustElapsedSeconds, gustDurationSeconds);
            return true;
        }
        if (hasPreview)
        {
            resolved = previewValues;
            return true;
        }
        resolved = default;
        return false;
    }

    static TerrainLookWindValues ReadPresetValues(WeatherPresetSO preset)
    {
        TerrainLookWindValues values = new TerrainLookWindValues();
        values.directionDegrees = preset.windDirectionDegrees;
        values.strength = preset.windStrength;
        values.gustiness = preset.gustiness;
        return values;
    }

    static TerrainLookWindValues ReadCurrentGlobalValues()
    {
        Vector4 wind = Shader.GetGlobalVector("_StitchWind");
        float degrees = Mathf.Atan2(wind.y, wind.x) * Mathf.Rad2Deg;
        if (degrees < 0f)
        {
            degrees += 360f;
        }
        TerrainLookWindValues values = new TerrainLookWindValues();
        values.directionDegrees = degrees;
        values.strength = wind.z;
        values.gustiness = wind.w;
        return values;
    }

    static void HookUpdate()
    {
        if (updateHooked)
        {
            return;
        }
        EditorApplication.update += Tick;
        updateHooked = true;
    }

    static void UnhookUpdate()
    {
        if (!updateHooked)
        {
            return;
        }
        EditorApplication.update -= Tick;
        updateHooked = false;
    }

    static void Tick()
    {
        float gustElapsed = (float)(EditorApplication.timeSinceStartup - gustStartTime);
        bool gustJustEnded = false;
        if (gustRunning && gustElapsed >= GustDurationSeconds)
        {
            gustRunning = false;
            gustJustEnded = true;
        }

        bool hasPreview = previewedPreset != null;
        TerrainLookWindValues previewValues = hasPreview ? ReadPresetValues(previewedPreset) : default;
        TerrainLookWindValues resolved;
        if (TryResolveOverride(hasPreview, previewValues, gustRunning, gustBaseline, gustElapsed, GustDurationSeconds, out resolved))
        {
            WeatherShaderBridge.EditorWindOverride = new Vector3(resolved.directionDegrees, resolved.strength, resolved.gustiness);
        }
        else
        {
            WeatherShaderBridge.EditorWindOverride = null;
        }

        if (!hasPreview && !gustRunning)
        {
            UnhookUpdate();
        }
        SceneView.RepaintAll();
        if (gustJustEnded)
        {
            Changed?.Invoke();
        }
    }
}
#endif
