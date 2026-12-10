#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Cinemachine;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Profiling;

// Plays a development build through a fixed benchmark with nobody at the keyboard, when it is started with -benchmark:
// held zoom levels, the real zoom transition both ways, a straight run across tiles, then a crowd in steps of 250.
// One row per leg goes to persistentDataPath/perf/benchmark_<date>.tsv and the game quits.
public class BenchmarkAutopilot : MonoBehaviour
{
    private const string CommandLineSwitch = "-benchmark";
    private const float SecondsForTheSceneToLoad = 25f;
    private const float SecondsToSettleBeforeSampling = 3f;
    private const float SecondsSampledPerHeldZoom = 8f;
    private const float TravelMetres = 300f;
    private const float TravelMetresPerSecond = 20f;
    private const int CrowdBatches = 8;
    private const float SecondsForACrowdBatchToSettle = 8f;
    private const float SecondsSampledPerCrowdSize = 8f;
    private const float CrowdMidZoomMix = 0.3f;
    private const float HeldTransitionSeconds = 1000000000f;
    private const float SixtyFpsBudgetWithToleranceMs = 18.2f;
    private const float SecondsOfProfilerCapture = 2f;
    private const string JobWaitMarkerName = "JobHandle.Complete";
    // The fixed-step group's own marker wraps every step of a frame, so the steps are counted on a system inside it.
    private const string OncePerFixedStepMarkerName = "Default World Unity.Physics.Systems.BuildPhysicsWorld";

    private static readonly float[] HeldZoomMixes = { 0f, 0.15f, 0.3f, 0.6f, 1f };

    private readonly List<float> frameMilliseconds = new List<float>();
    private readonly FrameTiming[] latestFrameTiming = new FrameTiming[1];
    private readonly StringBuilder table = new StringBuilder();
    private double mainThreadMillisecondsSum;
    private double gpuMillisecondsSum;
    private int framesWithTimingStats;
    // A marker name can be registered more than once (measured in the Editor: 37 handles for 24 names), and only one of them counts.
    private readonly List<ProfilerRecorder> mainThreadJobWaitRecorders = new List<ProfilerRecorder>();
    private readonly List<ProfilerRecorder> fixedStepRecorders = new List<ProfilerRecorder>();
    private double jobWaitMillisecondsSum;
    private long fixedStepsSum;
    private int framesWithMarkerSamples;
    private bool isSampling;
    private bool isHoldingMix;
    private float heldMix;
    private string outputPath;
    private StrategicZoomProfile zoomProfile;
    private float originalTransitionSeconds;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallWhenAskedForOnTheCommandLine()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), CommandLineSwitch) < 0)
            return;

        GameObject host = new GameObject("BenchmarkAutopilot");
        DontDestroyOnLoad(host);
        host.AddComponent<BenchmarkAutopilot>();
    }

    private void Awake()
    {
        // Frame times pinned to the display refresh say nothing about how much headroom there is.
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        string folder = Path.Combine(Application.persistentDataPath, PlayerBuildFrameTimeRecorder.OutputFolderName);
        outputPath = Path.Combine(folder, "benchmark_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".tsv");
    }

    private IEnumerator Start()
    {
        WriteHeader();
        yield return new WaitForSecondsRealtime(SecondsForTheSceneToLoad);
        FindTheZoomProfile();
        StartTheMarkerRecorders();

        for (int mixIndex = 0; mixIndex < HeldZoomMixes.Length; mixIndex++)
        {
            HoldMix(HeldZoomMixes[mixIndex]);
            yield return new WaitForSecondsRealtime(SecondsToSettleBeforeSampling);
            yield return SampleFor(SecondsSampledPerHeldZoom, "zoom_held_" + Fixed(HeldZoomMixes[mixIndex], 2));
            yield return SaveScreenshot("zoom_held_" + Fixed(HeldZoomMixes[mixIndex], 2));
            // Every held zoom gets a capture: which job leads changes with the view, and a table row cannot say which.
            yield return CaptureProfilerFrames(mixIndex == 0 ? "no_crowd_up_close" : "no_crowd_zoom_" + Fixed(HeldZoomMixes[mixIndex], 2));
        }

        HoldMix(0f);
        yield return new WaitForSecondsRealtime(1f);
        ReleaseMix();
        yield return SampleTheRealTransition(true, "zoom_transition_out");
        yield return SampleTheRealTransition(false, "zoom_transition_in");

        yield return TravelInAStraightLine(0f, "travel_up_close");
        yield return TravelInAStraightLine(1f, "travel_far_out");

        // The mid-zoom view again with no crowd yet: separates what the crowd costs from what the later hour and the travelled tiles cost.
        HoldMix(CrowdMidZoomMix);
        yield return new WaitForSecondsRealtime(SecondsToSettleBeforeSampling);
        yield return SampleFor(SecondsSampledPerHeldZoom, "no_crowd_mid_zoom_after_travel");
        yield return SaveScreenshot("no_crowd_mid_zoom_after_travel");

        for (int batchIndex = 1; batchIndex <= CrowdBatches; batchIndex++)
        {
            HoldMix(0f);
            if (CrowdStressSpawner.Installed != null)
                CrowdStressSpawner.Installed.SpawnOneBatchAroundThePlayer();
            int crowdSize = batchIndex * CrowdStressSpawner.UnitsPerBatch;
            yield return new WaitForSecondsRealtime(SecondsForACrowdBatchToSettle);
            yield return SampleFor(SecondsSampledPerCrowdSize, "crowd_" + crowdSize + "_up_close");
            if (batchIndex == 1 || batchIndex == 4 || batchIndex == CrowdBatches)
                yield return SaveScreenshot("crowd_" + crowdSize + "_up_close");
            if (batchIndex == 2 || batchIndex == 4 || batchIndex == CrowdBatches)
                yield return CaptureProfilerFrames("crowd_" + crowdSize + "_up_close");
            HoldMix(CrowdMidZoomMix);
            yield return new WaitForSecondsRealtime(SecondsToSettleBeforeSampling);
            yield return SampleFor(SecondsSampledPerCrowdSize, "crowd_" + crowdSize + "_mid_zoom");
            if (batchIndex == 1 || batchIndex == 4 || batchIndex == CrowdBatches)
                yield return SaveScreenshot("crowd_" + crowdSize + "_mid_zoom");
            if (batchIndex == 4 || batchIndex == CrowdBatches)
            {
                yield return CaptureProfilerFrames("crowd_" + crowdSize + "_mid_zoom");
                HoldMix(1f);
                yield return new WaitForSecondsRealtime(SecondsToSettleBeforeSampling);
                yield return SampleFor(SecondsSampledPerCrowdSize, "crowd_" + crowdSize + "_far_out");
                yield return SaveScreenshot("crowd_" + crowdSize + "_far_out");
                yield return CaptureProfilerFrames("crowd_" + crowdSize + "_far_out");
            }
        }

        ReleaseMix();
        table.Append("# finished\n");
        WriteTable();
        Application.Quit();
    }

    private void Update()
    {
        if (isHoldingMix)
            StrategicZoomState.Mix01 = heldMix;
        if (!isSampling)
            return;

        frameMilliseconds.Add(Time.unscaledDeltaTime * 1000f);
        AddTheLastFrameOfMarkerSamples();
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, latestFrameTiming) == 0 || latestFrameTiming[0].cpuMainThreadFrameTime <= 0.0)
            return;
        mainThreadMillisecondsSum += latestFrameTiming[0].cpuMainThreadFrameTime;
        gpuMillisecondsSum += latestFrameTiming[0].gpuFrameTime;
        framesWithTimingStats++;
    }

    private void OnDestroy()
    {
        for (int recorderIndex = 0; recorderIndex < mainThreadJobWaitRecorders.Count; recorderIndex++)
            mainThreadJobWaitRecorders[recorderIndex].Dispose();
        for (int recorderIndex = 0; recorderIndex < fixedStepRecorders.Count; recorderIndex++)
            fixedStepRecorders[recorderIndex].Dispose();
    }

    // Both markers are read on the main thread only: a wait on a worker thread does not hold the frame.
    private void StartTheMarkerRecorders()
    {
        List<ProfilerRecorderHandle> availableMarkers = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(availableMarkers);
        ProfilerRecorderOptions mainThreadOnly = ProfilerRecorderOptions.Default | ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately;
        for (int markerIndex = 0; markerIndex < availableMarkers.Count; markerIndex++)
        {
            ProfilerRecorderDescription description = ProfilerRecorderHandle.GetDescription(availableMarkers[markerIndex]);
            if (description.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds)
                continue;
            if (description.Name == JobWaitMarkerName)
                mainThreadJobWaitRecorders.Add(new ProfilerRecorder(availableMarkers[markerIndex], 1, mainThreadOnly));
            else if (description.Name == OncePerFixedStepMarkerName)
                fixedStepRecorders.Add(new ProfilerRecorder(availableMarkers[markerIndex], 1, mainThreadOnly));
        }

        if (mainThreadJobWaitRecorders.Count == 0 || fixedStepRecorders.Count == 0)
            Debug.LogWarning("[BenchmarkAutopilot] A profiler marker was not found; the fixed-step and job-wait columns will be empty.");
    }

    private void AddTheLastFrameOfMarkerSamples()
    {
        if (mainThreadJobWaitRecorders.Count == 0 || fixedStepRecorders.Count == 0)
            return;
        for (int recorderIndex = 0; recorderIndex < mainThreadJobWaitRecorders.Count; recorderIndex++)
            jobWaitMillisecondsSum += mainThreadJobWaitRecorders[recorderIndex].LastValue / 1000000.0;
        for (int recorderIndex = 0; recorderIndex < fixedStepRecorders.Count; recorderIndex++)
        {
            if (fixedStepRecorders[recorderIndex].Count > 0)
                fixedStepsSum += fixedStepRecorders[recorderIndex].GetSample(0).Count;
        }
        framesWithMarkerSamples++;
    }

    private void FindTheZoomProfile()
    {
        StrategicViewToggle viewToggle = FindFirstObjectByType<StrategicViewToggle>();
        if (viewToggle == null)
            return;
        FieldInfo profileField = typeof(StrategicViewToggle).GetField("zoomProfile", BindingFlags.NonPublic | BindingFlags.Instance);
        zoomProfile = profileField == null ? null : profileField.GetValue(viewToggle) as StrategicZoomProfile;
        if (zoomProfile != null)
            originalTransitionSeconds = zoomProfile.transitionSeconds;
    }

    // The view toggle steps the mix toward its target every frame; a transition this long makes that step nil.
    private void HoldMix(float mix)
    {
        heldMix = mix;
        isHoldingMix = true;
        if (zoomProfile != null)
            zoomProfile.transitionSeconds = HeldTransitionSeconds;
        StrategicZoomState.Mix01 = mix;
    }

    private void ReleaseMix()
    {
        isHoldingMix = false;
        if (zoomProfile != null)
            zoomProfile.transitionSeconds = originalTransitionSeconds;
    }

    private IEnumerator SampleFor(float seconds, string label)
    {
        BeginSampling();
        yield return new WaitForSecondsRealtime(seconds);
        EndSamplingAndWriteRow(label);
    }

    private IEnumerator SampleTheRealTransition(bool towardStrategic, string label)
    {
        float finishedMix = towardStrategic ? 1f : 0f;
        float givenUpAtRealtime = Time.realtimeSinceStartup + 20f;
        BeginSampling();
        StrategicZoomState.SetStrategicTarget(towardStrategic);
        while (Mathf.Abs(StrategicZoomState.Mix01 - finishedMix) > 0.001f && Time.realtimeSinceStartup < givenUpAtRealtime)
            yield return null;
        yield return new WaitForSecondsRealtime(1f);
        EndSamplingAndWriteRow(label);
    }

    // The player may be mounted and pinned, so the streaming focus and every follow camera are carried along a dummy instead.
    private IEnumerator TravelInAStraightLine(float mix, string label)
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
            yield break;
        EntityManager entityManager = world.EntityManager;

        HoldMix(mix);
        Vector3 startPosition = Vector3.zero;
        List<CinemachineCamera> redirectedCameras = new List<CinemachineCamera>();
        List<Transform> originalFollowTargets = new List<Transform>();
        CinemachineCamera[] cameras = FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
        for (int cameraIndex = 0; cameraIndex < cameras.Length; cameraIndex++)
        {
            if (cameras[cameraIndex].Follow == null)
                continue;
            if (redirectedCameras.Count == 0)
                startPosition = cameras[cameraIndex].Follow.position;
            redirectedCameras.Add(cameras[cameraIndex]);
            originalFollowTargets.Add(cameras[cameraIndex].Follow);
        }

        GameObject travelTarget = new GameObject("BenchmarkTravelTarget");
        travelTarget.transform.position = startPosition;
        for (int cameraIndex = 0; cameraIndex < redirectedCameras.Count; cameraIndex++)
            redirectedCameras[cameraIndex].Follow = travelTarget.transform;
        Entity focusEntity = entityManager.CreateEntity(typeof(TerrainStreamingFocusOverride));
        EntityQuery heightFieldQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TerrainTileHeightField>());

        yield return new WaitForSecondsRealtime(SecondsToSettleBeforeSampling);
        BeginSampling();
        float travelledMetres = 0f;
        float lastGroundHeight = startPosition.y;
        while (travelledMetres < TravelMetres)
        {
            travelledMetres += TravelMetresPerSecond * Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Vector3 position = startPosition + new Vector3(0.7071f, 0f, 0.7071f) * travelledMetres;
            NativeArray<TerrainTileHeightField> loadedTileHeightFields = heightFieldQuery.ToComponentDataArray<TerrainTileHeightField>(Allocator.Temp);
            if (TerrainHeightSampler.TrySampleGroundHeight(in loadedTileHeightFields, new float3(position.x, 0f, position.z), out float groundHeight))
                lastGroundHeight = groundHeight;
            loadedTileHeightFields.Dispose();
            position.y = lastGroundHeight;
            travelTarget.transform.position = position;
            entityManager.SetComponentData(focusEntity, new TerrainStreamingFocusOverride { position = position });
            yield return null;
        }
        EndSamplingAndWriteRow(label);

        // Back to where the player is, so the crowd legs are measured on the tiles the earlier legs used.
        entityManager.DestroyEntity(focusEntity);
        heightFieldQuery.Dispose();
        for (int cameraIndex = 0; cameraIndex < redirectedCameras.Count; cameraIndex++)
            redirectedCameras[cameraIndex].Follow = originalFollowTargets[cameraIndex];
        Destroy(travelTarget);
        yield return new WaitForSecondsRealtime(6f);
    }

    // Taken after a leg's row, never during it: recording costs frame time. The .raw file opens in the Editor's Profiler.
    private IEnumerator CaptureProfilerFrames(string label)
    {
        BenchmarkCaptureWindow.Open();
        Profiler.maxUsedMemory = 512 * 1024 * 1024;
        Profiler.logFile = Path.Combine(Path.GetDirectoryName(outputPath), Path.GetFileNameWithoutExtension(outputPath) + "_" + label + ".raw");
        Profiler.enableBinaryLog = true;
        Profiler.enabled = true;
        yield return new WaitForSecondsRealtime(SecondsOfProfilerCapture);
        Profiler.enabled = false;
        Profiler.enableBinaryLog = false;
        Profiler.logFile = "";
        yield return null;
        BenchmarkCaptureWindow.Close();
    }

    // A build has nobody looking at it: these are how a missing shader or a pink unit gets noticed.
    private IEnumerator SaveScreenshot(string label)
    {
        BenchmarkCaptureWindow.Open();
        ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(outputPath), Path.GetFileNameWithoutExtension(outputPath) + "_" + label + ".png"));
        yield return null;
        yield return null;
        BenchmarkCaptureWindow.Close();
    }

    private void BeginSampling()
    {
        frameMilliseconds.Clear();
        mainThreadMillisecondsSum = 0.0;
        gpuMillisecondsSum = 0.0;
        framesWithTimingStats = 0;
        jobWaitMillisecondsSum = 0.0;
        fixedStepsSum = 0;
        framesWithMarkerSamples = 0;
        isSampling = true;
    }

    private void EndSamplingAndWriteRow(string label)
    {
        isSampling = false;
        int frameCount = frameMilliseconds.Count;
        table.Append(label).Append('\t').Append(frameCount).Append('\t');
        if (frameCount == 0)
        {
            table.Append("-\t-\t-\t-\t-\t-\t-\t-\t-\t-\t");
            AppendMemoryColumns();
            WriteTable();
            return;
        }

        frameMilliseconds.Sort();
        double sum = 0.0;
        int framesMissingSixty = 0;
        for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            sum += frameMilliseconds[frameIndex];
            if (frameMilliseconds[frameIndex] > SixtyFpsBudgetWithToleranceMs)
                framesMissingSixty++;
        }

        table.Append(Fixed((float)(sum / frameCount), 2)).Append('\t');
        table.Append(Fixed(frameMilliseconds[frameCount / 2], 2)).Append('\t');
        table.Append(Fixed(frameMilliseconds[Mathf.Min(frameCount - 1, (int)(frameCount * 0.95f))], 2)).Append('\t');
        table.Append(Fixed(frameMilliseconds[Mathf.Min(frameCount - 1, (int)(frameCount * 0.99f))], 2)).Append('\t');
        table.Append(Fixed(frameMilliseconds[frameCount - 1], 2)).Append('\t');
        table.Append(Fixed(100f * framesMissingSixty / frameCount, 1)).Append('\t');
        if (framesWithTimingStats > 0)
        {
            table.Append(Fixed((float)(mainThreadMillisecondsSum / framesWithTimingStats), 2)).Append('\t');
            table.Append(Fixed((float)(gpuMillisecondsSum / framesWithTimingStats), 2)).Append('\t');
        }
        else
        {
            table.Append("-\t-\t");
        }

        if (framesWithMarkerSamples > 0)
        {
            table.Append(Fixed((float)((double)fixedStepsSum / framesWithMarkerSamples), 2)).Append('\t');
            table.Append(Fixed((float)(jobWaitMillisecondsSum / framesWithMarkerSamples), 2)).Append('\t');
        }
        else
        {
            table.Append("-\t-\t");
        }
        AppendMemoryColumns();
        WriteTable();
    }

    // Read at the end of a leg, never during it. Mesh count is the tell for streamed tiles that never unload.
    private void AppendMemoryColumns()
    {
        const double BytesInAMegabyte = 1048576.0;
        table.Append(Fixed((float)(Profiler.GetTotalAllocatedMemoryLong() / BytesInAMegabyte), 0)).Append('\t');
        table.Append(Fixed((float)(Profiler.GetAllocatedMemoryForGraphicsDriver() / BytesInAMegabyte), 0)).Append('\t');
        table.Append(Resources.FindObjectsOfTypeAll<Mesh>().Length).Append('\n');
    }

    private void WriteHeader()
    {
        table.Append("# ").Append(Application.isEditor ? "editor" : "development build");
        table.Append(" | ").Append(Screen.width).Append('x').Append(Screen.height);
        table.Append(" | vsync off");
        table.Append(" | quality ").Append(QualitySettings.names[QualitySettings.GetQualityLevel()]);
        table.Append(" | job workers ").Append(Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount);
        table.Append(" (").Append(JobWorkerRule.HowTheCountWasFound).Append(')');
        table.Append(" | ").Append(SystemInfo.graphicsDeviceName);
        table.Append(" | ").Append(SystemInfo.processorType).Append('\n');
        table.Append("leg\tframes\tmean_ms\tmedian_ms\tp95_ms\tp99_ms\tworst_ms\tpercent_missing_60\tmain_thread_ms\tgpu_ms\tfixed_steps_per_frame\tjob_wait_ms\tallocated_mb\tgraphics_mb\tloaded_meshes\n");
    }

    private void WriteTable()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.WriteAllText(outputPath, table.ToString());
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[BenchmarkAutopilot] Could not write " + outputPath + ": " + exception.Message);
        }
    }

    private static string Fixed(float value, int decimals)
    {
        return value.ToString("F" + decimals, CultureInfo.InvariantCulture);
    }
}

public static class BenchmarkCaptureWindow
{
    public static bool IsOpen { get; private set; }
    public static int LastOpenFrame { get; private set; } = -10;

    public static void Open()
    {
        IsOpen = true;
        LastOpenFrame = Time.frameCount;
    }

    public static void Close()
    {
        IsOpen = false;
        LastOpenFrame = Time.frameCount;
    }
}
#endif
