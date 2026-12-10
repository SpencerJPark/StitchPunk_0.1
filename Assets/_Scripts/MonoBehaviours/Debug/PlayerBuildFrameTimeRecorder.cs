#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Editor frame times swing 2x between runs and carry safety checks, so the 60 fps target is judged from a development build.
// Always records there and writes a small table to persistentDataPath/perf; in the Editor only while its debug toggle is on.
public class PlayerBuildFrameTimeRecorder : MonoBehaviour
{
    public const string ToggleName = "Frame time record";
    public const string OutputFolderName = "perf";

    private const float SecondsSkippedWhileTheSceneLoads = 5f;
    private const float SecondsBetweenWrites = 20f;
    private const float SixtyFpsBudgetMs = 16.7f;
    private const float ThirtyFpsBudgetMs = 33.4f;
    // A vsynced frame lands a hair either side of the refresh; only a frame clearly past it counts as missed.
    private const float MissedFrameToleranceMs = 1.5f;
    private const int WorstFramesKept = 15;
    private const float FullyClosedMix = 0.02f;
    private const float FullyFarMix = 0.98f;

    private enum ZoomBand { UpClose, Zooming, FarOut }

    private class BandSamples
    {
        public string label;
        public readonly List<float> frameMilliseconds = new List<float>();
        public double mainThreadMillisecondsSum;
        public double gpuMillisecondsSum;
        public int framesWithTimingStats;
    }

    private struct WorstFrame
    {
        public float milliseconds;
        public float secondsSinceStart;
        public float zoomMix;
    }

    private static PlayerBuildFrameTimeRecorder installedInstance;

    private readonly BandSamples[] samplesByBand =
    {
        new BandSamples { label = "up_close" },
        new BandSamples { label = "zooming" },
        new BandSamples { label = "far_out" },
    };
    private readonly List<WorstFrame> worstFrames = new List<WorstFrame>();
    private readonly List<float> sortedScratch = new List<float>();
    private readonly FrameTiming[] latestFrameTiming = new FrameTiming[1];
    private string outputPath;
    private float startRealtime;
    private float nextWriteRealtime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (installedInstance != null)
            return;

        GameObject host = new GameObject("PlayerBuildFrameTimeRecorder");
        DontDestroyOnLoad(host);
        installedInstance = host.AddComponent<PlayerBuildFrameTimeRecorder>();
    }

    private void Awake()
    {
        DebugMenuVisibility.RegisterToggle(ToggleName);
        startRealtime = Time.realtimeSinceStartup;
        nextWriteRealtime = startRealtime + SecondsSkippedWhileTheSceneLoads + SecondsBetweenWrites;
        string folder = Path.Combine(Application.persistentDataPath, OutputFolderName);
        outputPath = Path.Combine(folder, "frame_times_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".tsv");
    }

    private void OnDestroy()
    {
        if (installedInstance == this)
            installedInstance = null;
        WriteTable();
    }

    private void OnApplicationQuit()
    {
        WriteTable();
    }

    private static bool IsRecording()
    {
#if UNITY_EDITOR
        return DebugMenuVisibility.IsToggleOn(ToggleName);
#else
        return true;
#endif
    }

    private void Update()
    {
        if (!IsRecording())
            return;

        float secondsSinceStart = Time.realtimeSinceStartup - startRealtime;
        if (secondsSinceStart < SecondsSkippedWhileTheSceneLoads)
            return;

        // unscaledDeltaTime is the PREVIOUS frame's duration, so the frame after the window closes still carries the hitch.
        if (BenchmarkCaptureWindow.IsOpen || Time.frameCount <= BenchmarkCaptureWindow.LastOpenFrame + 1)
            return;

        float frameMilliseconds = Time.unscaledDeltaTime * 1000f;
        float zoomMix = StrategicZoomState.Mix01;
        BandSamples samples = samplesByBand[(int)BandFor(zoomMix)];
        samples.frameMilliseconds.Add(frameMilliseconds);
        AddMainThreadAndGpuTimes(samples);
        RememberIfAmongTheWorst(frameMilliseconds, secondsSinceStart, zoomMix);

        if (Time.realtimeSinceStartup >= nextWriteRealtime)
        {
            nextWriteRealtime = Time.realtimeSinceStartup + SecondsBetweenWrites;
            WriteTable();
        }
    }

    private static ZoomBand BandFor(float zoomMix)
    {
        if (zoomMix <= FullyClosedMix)
            return ZoomBand.UpClose;
        if (zoomMix >= FullyFarMix)
            return ZoomBand.FarOut;
        return ZoomBand.Zooming;
    }

    // Under vsync the frame time is pinned to the refresh; these two say how much of it was really used.
    // They read zero unless Player Settings > Frame Timing Stats is on.
    private void AddMainThreadAndGpuTimes(BandSamples samples)
    {
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, latestFrameTiming) == 0)
            return;
        if (latestFrameTiming[0].cpuMainThreadFrameTime <= 0.0)
            return;

        samples.mainThreadMillisecondsSum += latestFrameTiming[0].cpuMainThreadFrameTime;
        samples.gpuMillisecondsSum += latestFrameTiming[0].gpuFrameTime;
        samples.framesWithTimingStats++;
    }

    private void RememberIfAmongTheWorst(float frameMilliseconds, float secondsSinceStart, float zoomMix)
    {
        if (worstFrames.Count == WorstFramesKept && frameMilliseconds <= worstFrames[worstFrames.Count - 1].milliseconds)
            return;

        WorstFrame candidate = new WorstFrame { milliseconds = frameMilliseconds, secondsSinceStart = secondsSinceStart, zoomMix = zoomMix };
        int insertIndex = worstFrames.Count;
        while (insertIndex > 0 && worstFrames[insertIndex - 1].milliseconds < frameMilliseconds)
            insertIndex--;
        worstFrames.Insert(insertIndex, candidate);
        if (worstFrames.Count > WorstFramesKept)
            worstFrames.RemoveAt(worstFrames.Count - 1);
    }

    private void WriteTable()
    {
        int totalFrames = 0;
        for (int bandIndex = 0; bandIndex < samplesByBand.Length; bandIndex++)
            totalFrames += samplesByBand[bandIndex].frameMilliseconds.Count;
        if (totalFrames == 0)
            return;

        StringBuilder table = new StringBuilder();
        table.Append("# ").Append(Application.isEditor ? "editor" : "development build");
        table.Append(" | ").Append(Screen.width).Append('x').Append(Screen.height);
        table.Append(" | vsync ").Append(QualitySettings.vSyncCount);
        table.Append(" | target fps ").Append(Application.targetFrameRate);
        table.Append(" | refresh ").Append(Screen.currentResolution.refreshRateRatio.value.ToString("F0", CultureInfo.InvariantCulture));
        table.Append(" | quality ").Append(QualitySettings.names[QualitySettings.GetQualityLevel()]);
        table.Append(" | ").Append(SystemInfo.graphicsDeviceName);
        table.Append(" | ").Append(SystemInfo.processorType).Append('\n');
        table.Append("zoom\tframes\tmean_ms\tmedian_ms\tp95_ms\tp99_ms\tworst_ms\tpercent_missing_60\tpercent_missing_30\tmain_thread_ms\tgpu_ms\n");
        for (int bandIndex = 0; bandIndex < samplesByBand.Length; bandIndex++)
            AppendBandRow(table, samplesByBand[bandIndex]);

        table.Append("\nworst_frames\nseconds_in\tframe_ms\tzoom_mix\n");
        for (int worstIndex = 0; worstIndex < worstFrames.Count; worstIndex++)
        {
            table.Append(Fixed(worstFrames[worstIndex].secondsSinceStart, 1)).Append('\t');
            table.Append(Fixed(worstFrames[worstIndex].milliseconds, 1)).Append('\t');
            table.Append(Fixed(worstFrames[worstIndex].zoomMix, 2)).Append('\n');
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.WriteAllText(outputPath, table.ToString());
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[FrameTimeRecorder] Could not write " + outputPath + ": " + exception.Message);
        }
    }

    private void AppendBandRow(StringBuilder table, BandSamples samples)
    {
        int frameCount = samples.frameMilliseconds.Count;
        if (frameCount == 0)
            return;

        sortedScratch.Clear();
        sortedScratch.AddRange(samples.frameMilliseconds);
        sortedScratch.Sort();

        double sum = 0.0;
        int framesMissingSixty = 0;
        int framesMissingThirty = 0;
        for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            float milliseconds = sortedScratch[frameIndex];
            sum += milliseconds;
            if (milliseconds > SixtyFpsBudgetMs + MissedFrameToleranceMs)
                framesMissingSixty++;
            if (milliseconds > ThirtyFpsBudgetMs + MissedFrameToleranceMs)
                framesMissingThirty++;
        }

        table.Append(samples.label).Append('\t').Append(frameCount).Append('\t');
        table.Append(Fixed((float)(sum / frameCount), 2)).Append('\t');
        table.Append(Fixed(sortedScratch[frameCount / 2], 2)).Append('\t');
        table.Append(Fixed(sortedScratch[Mathf.Min(frameCount - 1, (int)(frameCount * 0.95f))], 2)).Append('\t');
        table.Append(Fixed(sortedScratch[Mathf.Min(frameCount - 1, (int)(frameCount * 0.99f))], 2)).Append('\t');
        table.Append(Fixed(sortedScratch[frameCount - 1], 2)).Append('\t');
        table.Append(Fixed(100f * framesMissingSixty / frameCount, 1)).Append('\t');
        table.Append(Fixed(100f * framesMissingThirty / frameCount, 1)).Append('\t');
        if (samples.framesWithTimingStats > 0)
        {
            table.Append(Fixed((float)(samples.mainThreadMillisecondsSum / samples.framesWithTimingStats), 2)).Append('\t');
            table.Append(Fixed((float)(samples.gpuMillisecondsSum / samples.framesWithTimingStats), 2)).Append('\n');
        }
        else
        {
            table.Append("-\t-\n");
        }
    }

    private static string Fixed(float value, int decimals)
    {
        return value.ToString("F" + decimals, CultureInfo.InvariantCulture);
    }
}
#endif
