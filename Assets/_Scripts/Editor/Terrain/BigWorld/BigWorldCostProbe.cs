#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Runs the zoom sweep by itself over many frames from an execute_code call in play mode; progress is in SessionState.
public static class BigWorldCostProbe
{
    public const string StatusSessionKey = "BigWorldCostProbe.Status";

    private const int SettleFrames = 45;
    private const int SampleFrames = 30;
    private const int ScreenshotWaitFrames = 3;
    private const int MixStepCount = 11;
    private const int TotalStepCount = MixStepCount + 1;
    private const string Header = "mix\tsetpass\tdraw_calls\ttriangles\tvertices\tentities\tloaded_tiles\tgraphics_megabytes\tshadow_distance_metres\ttime_scale\tframe_ms_median\tframe_ms_p95";

    private enum Phase
    {
        Settling,
        Sampling,
        WaitingForScreenshot
    }

    private static bool isRunning;
    private static Phase phase;
    private static int stepIndex;
    private static int framesInPhase;
    private static int lastFrameCount;
    private static string label;
    private static string tierName;
    private static string outputFolder;
    private static string tsvPath;
    private static Light sunLight;
    private static LightShadows sunOriginalShadows;
    private static readonly List<float> setPassSamples = new List<float>();
    private static readonly List<float> drawCallSamples = new List<float>();
    private static readonly List<float> triangleSamples = new List<float>();
    private static readonly List<float> vertexSamples = new List<float>();
    private static readonly List<float> frameMillisecondSamples = new List<float>();
    private static readonly List<string> resultRows = new List<string>();

    public static string Begin(string runLabel, string runTierName)
    {
        if (!EditorApplication.isPlaying)
            return Fail("not in play mode");
        if (isRunning)
            return Fail("a run is already going");
        if (!BigWorldZoomHold.BeginHold())
            return Fail("zoom hold could not start (no StrategicViewToggle or zoom profile)");

        try
        {
            TerrainPlatformTier tier = (TerrainPlatformTier)Enum.Parse(typeof(TerrainPlatformTier), runTierName);
            TerrainPlatformProfile profile = TerrainPlatformProfile.CreatePreset(tier);
            profile.hideFlags = HideFlags.HideAndDontSave;
            TerrainPlatformProfile.SetMeasurementOverride(profile);
            ShaderUtil.allowAsyncCompilation = false;

            label = runLabel;
            tierName = runTierName;
            outputFolder = "Assets/_Vault/Tasks/Captures/BigWorldPerf_" + DateTime.Now.ToString("yyyy-MM-dd");
            Directory.CreateDirectory(outputFolder);
            tsvPath = outputFolder + "/" + label + "_" + tierName + ".tsv";
            sunLight = FindSun();
            if (sunLight != null)
                sunOriginalShadows = sunLight.shadows;
        }
        catch (Exception exception)
        {
            Finish("failed: " + exception.Message);
            return "failed: " + exception.Message;
        }

        resultRows.Clear();
        stepIndex = 0;
        isRunning = true;
        StartPhase(Phase.Settling);
        SetStatus("running 1 of " + TotalStepCount);
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += FinishWhenLeavingPlayMode;
        return "started";
    }

    public static void Cancel()
    {
        if (isRunning)
            Finish("failed: cancelled");
    }

    private static string Fail(string reason)
    {
        SetStatus("failed: " + reason);
        return "failed: " + reason;
    }

    private static void SetStatus(string status)
    {
        SessionState.SetString(StatusSessionKey, status);
    }

    private static Light FindSun()
    {
        Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int lightIndex = 0; lightIndex < lights.Length; lightIndex++)
        {
            Light candidate = lights[lightIndex];
            if (candidate.enabled && candidate.type == LightType.Directional && candidate.shadows != LightShadows.None)
                return candidate;
        }
        return null;
    }

    private static bool IsShadowsOffStep()
    {
        return stepIndex == MixStepCount;
    }

    private static float MixForStep()
    {
        return IsShadowsOffStep() ? 1f : stepIndex / 10f;
    }

    private static string RowName()
    {
        return IsShadowsOffStep() ? "1.0_sun_shadows_off" : MixForStep().ToString("0.0", CultureInfo.InvariantCulture);
    }

    private static string ScreenshotPath()
    {
        int mixNumber = IsShadowsOffStep() ? 10 : stepIndex;
        string suffix = IsShadowsOffStep() ? "_sun_shadows_off" : "";
        return outputFolder + "/" + label + "_" + tierName + "_mix_" + mixNumber.ToString("00") + suffix + ".png";
    }

    private static void StartPhase(Phase newPhase)
    {
        phase = newPhase;
        framesInPhase = 0;
        lastFrameCount = Time.frameCount;
        setPassSamples.Clear();
        drawCallSamples.Clear();
        triangleSamples.Clear();
        vertexSamples.Clear();
        frameMillisecondSamples.Clear();
    }

    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying)
            {
                Finish("failed: play mode ended");
                return;
            }

            BigWorldZoomHold.SetMix(MixForStep());
            if (sunLight != null)
                sunLight.shadows = IsShadowsOffStep() ? LightShadows.None : sunOriginalShadows;

            if (Time.frameCount == lastFrameCount)
                return;
            lastFrameCount = Time.frameCount;
            framesInPhase++;

            if (phase == Phase.Settling)
            {
                if (framesInPhase >= SettleFrames)
                    StartPhase(Phase.Sampling);
            }
            else if (phase == Phase.Sampling)
            {
                setPassSamples.Add(UnityStats.setPassCalls);
                drawCallSamples.Add(UnityStats.drawCalls);
                triangleSamples.Add(UnityStats.triangles);
                vertexSamples.Add(UnityStats.vertices);
                frameMillisecondSamples.Add(Time.unscaledDeltaTime * 1000f);
                if (framesInPhase >= SampleFrames)
                {
                    resultRows.Add(BuildRow());
                    // Close, half way and far are enough to judge a lever by; a picture per step is twelve files a run in the vault.
                    bool stepIsWorthAPicture = stepIndex == 0 || stepIndex == 5 || stepIndex == 10;
                    if (stepIsWorthAPicture)
                        ScreenCapture.CaptureScreenshot(ScreenshotPath());
                    StartPhase(Phase.WaitingForScreenshot);
                }
            }
            else if (framesInPhase >= ScreenshotWaitFrames)
            {
                stepIndex++;
                if (stepIndex >= TotalStepCount)
                {
                    WriteTsvAndFinish();
                    return;
                }
                StartPhase(Phase.Settling);
                SetStatus("running " + (stepIndex + 1) + " of " + TotalStepCount);
            }
        }
        catch (Exception exception)
        {
            Finish("failed: " + exception.Message);
        }
    }

    private static string BuildRow()
    {
        EntityManager entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
        int entityCount = entityManager.UniversalQuery.CalculateEntityCount();

        EntityQuery tileQuery = entityManager.CreateEntityQuery(typeof(TerrainTileEntry));
        NativeArray<Entity> tileHolders = tileQuery.ToEntityArray(Allocator.Temp);
        int loadedTileCount = 0;
        if (tileHolders.Length > 0)
        {
            DynamicBuffer<TerrainTileEntry> tileEntries = entityManager.GetBuffer<TerrainTileEntry>(tileHolders[0]);
            for (int entryIndex = 0; entryIndex < tileEntries.Length; entryIndex++)
                if (tileEntries[entryIndex].state == TerrainTileState.Loaded) loadedTileCount++;
        }
        tileHolders.Dispose();

        long graphicsMegabytes = UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576;
        UniversalRenderPipelineAsset urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        float shadowDistance = urpAsset != null ? urpAsset.shadowDistance : -1f;

        StringBuilder row = new StringBuilder();
        row.Append(RowName());
        row.Append('\t').Append(Median(setPassSamples).ToString("0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(Median(drawCallSamples).ToString("0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(Median(triangleSamples).ToString("0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(Median(vertexSamples).ToString("0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(entityCount.ToString(CultureInfo.InvariantCulture));
        row.Append('\t').Append(loadedTileCount.ToString(CultureInfo.InvariantCulture));
        row.Append('\t').Append(graphicsMegabytes.ToString(CultureInfo.InvariantCulture));
        row.Append('\t').Append(shadowDistance.ToString("0.0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(Time.timeScale.ToString("0.00", CultureInfo.InvariantCulture));
        row.Append('\t').Append(Median(frameMillisecondSamples).ToString("0.00", CultureInfo.InvariantCulture));
        row.Append('\t').Append(Percentile95(frameMillisecondSamples).ToString("0.00", CultureInfo.InvariantCulture));
        return row.ToString();
    }

    private static float Median(List<float> samples)
    {
        List<float> sorted = new List<float>(samples);
        sorted.Sort();
        return sorted.Count == 0 ? 0f : sorted[sorted.Count / 2];
    }

    private static float Percentile95(List<float> samples)
    {
        List<float> sorted = new List<float>(samples);
        sorted.Sort();
        if (sorted.Count == 0)
            return 0f;
        int index = Mathf.Min(sorted.Count - 1, Mathf.CeilToInt(sorted.Count * 0.95f) - 1);
        return sorted[Mathf.Max(0, index)];
    }

    private static void WriteTsvAndFinish()
    {
        string tsvText = Header + "\n" + string.Join("\n", resultRows) + "\n";
        File.WriteAllText(tsvPath, tsvText);
        Debug.Log(tsvText);
        Finish("done " + tsvPath);
    }

    private static void FinishWhenLeavingPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode)
            Finish("failed: play mode exited");
    }

    private static void Finish(string status)
    {
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= FinishWhenLeavingPlayMode;
        isRunning = false;
        if (sunLight != null)
            sunLight.shadows = sunOriginalShadows;
        sunLight = null;
        BigWorldZoomHold.SetMix(0f);
        BigWorldZoomHold.EndHold();
        TerrainPlatformProfile.SetMeasurementOverride(null);
        SetStatus(status);
    }
}
#endif
