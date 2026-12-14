#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Cinemachine;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Walks the camera focus limit's rectangle at three zoom mixes, renders with a magenta clear colour and counts magenta pixels where
// ground should be. Runs by itself in play mode; progress is in SessionState.
public static class BigWorldEdgeProbe
{
    public const string StatusSessionKey = "BigWorldEdgeProbe.Status";

    private const int PerimeterPointCount = 24;
    private const int PointsPerMix = PerimeterPointCount + 1;
    private const int MinimumSettleFrames = 60;
    private const int MaximumSettleFrames = 900;
    private const int StyleFrames = 2;
    private const int MaximumScreenshotFrames = 120;
    private const int MagentaRedMinimum = 200;
    private const int MagentaGreenMaximum = 80;
    private const int MagentaBlueMinimum = 200;
    private const float TileSizeMetres = 100f;
    private const string Header = "mix\tpoint\tx\tz\tmagenta_pixels\tground_pixels\ttile_loaded";
    private static readonly float[] Mixes = { 0f, 0.5f, 1f };
    private static readonly string[] MixLabels = { "000", "050", "100" };

    private enum Phase
    {
        Settling,
        StylingCamera,
        WaitingForScreenshot
    }

    private struct CameraPose
    {
        public Vector3 position;
        public Quaternion rotation;
        public float fieldOfView;
        public float aspect;
        public float farClipPlane;
    }

    private static bool isRunning;
    private static Phase phase;
    private static int sampleIndex;
    private static int framesInPhase;
    private static bool tileLoadedForSample;
    private static float lastGroundHeight;
    private static float seaLevelMetres;
    private static Vector2 focusMin;
    private static Vector2 focusMax;
    private static string outputFolder;
    private static string screenshotPath;
    private static long lastScreenshotLength;
    private static CameraPose recordedPose;
    private static GameObject focusDummy;
    private static Entity focusEntity;
    private static EntityQuery heightFieldQuery;
    private static EntityQuery tileEntryQuery;
    private static bool originalAsyncCompilation;
    private static Camera styledCamera;
    private static CameraClearFlags originalClearFlags;
    private static Color originalBackground;
    private static bool originalPostProcessing;
    private static readonly List<CinemachineCamera> redirectedCameras = new List<CinemachineCamera>();
    private static readonly List<Transform> originalFollowTargets = new List<Transform>();
    private static readonly List<string> resultRows = new List<string>();
    private static int worstMagentaCount;
    private static int samplesAboveZero;
    private static string worstDescription;
    private static string worstScreenshotPath;
    private static string worstFileLabel;
    private static string tsvPath;

    [MenuItem("Stitch Punk/Terrain/Dev/Big World Edge Probe (play mode)")]
    private static void BeginFromMenu()
    {
        Debug.Log("BigWorldEdgeProbe: " + Begin());
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Big World Edge Probe (play mode)", true)]
    private static bool CanBeginFromMenu()
    {
        return EditorApplication.isPlaying;
    }

    public static string Begin()
    {
        if (!EditorApplication.isPlaying)
            return Fail("not in play mode");
        if (isRunning)
            return Fail("a run is already going");
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
            return Fail("no default world");
        if (!TerrainWorldBoundsLookup.TryGetWorldBounds(out TerrainWorldBounds worldBounds))
            return Fail("world has no bounds");
        StrategicRigDriver rigDriver = UnityEngine.Object.FindFirstObjectByType<StrategicRigDriver>();
        if (rigDriver == null)
            return Fail("no StrategicRigDriver");
        if (!rigDriver.TryGetFocusLimit(out focusMin, out focusMax))
            return Fail("no camera focus limit");
        if (!BigWorldZoomHold.BeginHold())
            return Fail("zoom hold could not start (no StrategicViewToggle or zoom profile)");

        try
        {
            seaLevelMetres = worldBounds.seaLevelMetres;
            lastGroundHeight = seaLevelMetres + 2f;
            originalAsyncCompilation = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;

            EntityManager entityManager = world.EntityManager;
            focusEntity = entityManager.CreateEntity(typeof(TerrainStreamingFocusOverride));
            heightFieldQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TerrainTileHeightField>());
            tileEntryQuery = entityManager.CreateEntityQuery(typeof(TerrainTileEntry));

            focusDummy = new GameObject("BigWorldEdgeProbeFocus");
            redirectedCameras.Clear();
            originalFollowTargets.Clear();
            CinemachineCamera[] cameras = UnityEngine.Object.FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
            for (int cameraIndex = 0; cameraIndex < cameras.Length; cameraIndex++)
            {
                if (cameras[cameraIndex].Follow == null)
                    continue;
                redirectedCameras.Add(cameras[cameraIndex]);
                originalFollowTargets.Add(cameras[cameraIndex].Follow);
                cameras[cameraIndex].Follow = focusDummy.transform;
            }

            outputFolder = "Logs/BigWorldEdgeProbe/" + DateTime.Now.ToString("yyyy-MM-dd_HHmm");
            Directory.CreateDirectory(outputFolder);
            tsvPath = outputFolder + "/edge_probe.tsv";
        }
        catch (Exception exception)
        {
            Finish("failed: " + exception.Message);
            return "failed: " + exception.Message;
        }

        resultRows.Clear();
        sampleIndex = 0;
        worstMagentaCount = -1;
        samplesAboveZero = 0;
        worstDescription = null;
        worstScreenshotPath = null;
        worstFileLabel = null;
        isRunning = true;
        StartSample();
        SetStatus("running 1 of " + Mixes.Length * PointsPerMix);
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

    private static int MixIndexOfSample()
    {
        return sampleIndex / PointsPerMix;
    }

    private static int PointIndexOfSample()
    {
        return sampleIndex % PointsPerMix;
    }

    // Point 0 is the centre; points 1 to 24 are evenly spaced by perimeter length, starting at the min corner and going around.
    private static Vector2 PointPosition(int pointIndex)
    {
        if (pointIndex == 0)
            return (focusMin + focusMax) * 0.5f;

        float width = focusMax.x - focusMin.x;
        float depth = focusMax.y - focusMin.y;
        float distanceAlong = (pointIndex - 1) * (2f * (width + depth) / PerimeterPointCount);
        if (distanceAlong < width)
            return new Vector2(focusMin.x + distanceAlong, focusMin.y);
        distanceAlong -= width;
        if (distanceAlong < depth)
            return new Vector2(focusMax.x, focusMin.y + distanceAlong);
        distanceAlong -= depth;
        if (distanceAlong < width)
            return new Vector2(focusMax.x - distanceAlong, focusMax.y);
        distanceAlong -= width;
        return new Vector2(focusMin.x, focusMax.y - distanceAlong);
    }

    private static string SampleFileLabel()
    {
        return "mix" + MixLabels[MixIndexOfSample()] + "_p" + PointIndexOfSample().ToString("00", CultureInfo.InvariantCulture);
    }

    private static void StartSample()
    {
        phase = Phase.Settling;
        framesInPhase = 0;
        tileLoadedForSample = false;
        BigWorldZoomHold.SetMix(Mixes[MixIndexOfSample()]);
        PlaceFocus();
    }

    private static void PlaceFocus()
    {
        Vector2 point = PointPosition(PointIndexOfSample());
        NativeArray<TerrainTileHeightField> loadedTileHeightFields = heightFieldQuery.ToComponentDataArray<TerrainTileHeightField>(Allocator.Temp);
        if (TerrainHeightSampler.TrySampleGroundHeight(in loadedTileHeightFields, new float3(point.x, 0f, point.y), out float groundHeight))
            lastGroundHeight = groundHeight;
        loadedTileHeightFields.Dispose();

        Vector3 position = new Vector3(point.x, lastGroundHeight, point.y);
        focusDummy.transform.position = position;
        World.DefaultGameObjectInjectionWorld.EntityManager.SetComponentData(focusEntity, new TerrainStreamingFocusOverride { position = position });
    }

    private static bool IsTileOfPointLoaded()
    {
        Vector2 point = PointPosition(PointIndexOfSample());
        // The max edge belongs to the last tile, not the one beyond it.
        int2 tileCoordinate = new int2(
            Mathf.FloorToInt((Mathf.Min(point.x, focusMax.x - 0.01f) + TileSizeMetres * 0.5f) / TileSizeMetres),
            Mathf.FloorToInt((Mathf.Min(point.y, focusMax.y - 0.01f) + TileSizeMetres * 0.5f) / TileSizeMetres));

        EntityManager entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
        NativeArray<Entity> tileHolders = tileEntryQuery.ToEntityArray(Allocator.Temp);
        bool isLoaded = false;
        if (tileHolders.Length > 0)
        {
            DynamicBuffer<TerrainTileEntry> tileEntries = entityManager.GetBuffer<TerrainTileEntry>(tileHolders[0], true);
            for (int entryIndex = 0; entryIndex < tileEntries.Length; entryIndex++)
            {
                if (tileEntries[entryIndex].coordinate.Equals(tileCoordinate) && tileEntries[entryIndex].state == TerrainTileState.Loaded)
                {
                    isLoaded = true;
                    break;
                }
            }
        }
        tileHolders.Dispose();
        return isLoaded;
    }

    private static void Tick()
    {
        try
        {
            framesInPhase++;
            if (phase == Phase.Settling)
                TickSettling();
            else if (phase == Phase.StylingCamera)
                TickStyling();
            else
                TickWaitingForScreenshot();
        }
        catch (Exception exception)
        {
            Finish("failed: " + exception.Message);
        }
    }

    private static void TickSettling()
    {
        PlaceFocus();
        if (framesInPhase < MinimumSettleFrames)
            return;
        bool tileIsLoaded = IsTileOfPointLoaded();
        if (!tileIsLoaded && framesInPhase < MaximumSettleFrames)
            return;

        tileLoadedForSample = tileIsLoaded;
        styledCamera = Camera.main;
        if (styledCamera == null)
            throw new InvalidOperationException("no main camera");
        UniversalAdditionalCameraData cameraData = styledCamera.GetUniversalAdditionalCameraData();
        originalClearFlags = styledCamera.clearFlags;
        originalBackground = styledCamera.backgroundColor;
        originalPostProcessing = cameraData.renderPostProcessing;
        styledCamera.clearFlags = CameraClearFlags.SolidColor;
        styledCamera.backgroundColor = Color.magenta;
        cameraData.renderPostProcessing = false;
        phase = Phase.StylingCamera;
        framesInPhase = 0;
    }

    private static void TickStyling()
    {
        PlaceFocus();
        if (framesInPhase < StyleFrames)
            return;

        recordedPose = new CameraPose
        {
            position = styledCamera.transform.position,
            rotation = styledCamera.transform.rotation,
            fieldOfView = styledCamera.fieldOfView,
            aspect = styledCamera.aspect,
            farClipPlane = styledCamera.farClipPlane
        };
        screenshotPath = outputFolder + "/" + SampleFileLabel() + ".png";
        lastScreenshotLength = -1;
        ScreenCapture.CaptureScreenshot(screenshotPath);
        phase = Phase.WaitingForScreenshot;
        framesInPhase = 0;
    }

    private static void TickWaitingForScreenshot()
    {
        PlaceFocus();
        long length = File.Exists(screenshotPath) ? new FileInfo(screenshotPath).Length : 0;
        bool isStable = length > 0 && length == lastScreenshotLength;
        lastScreenshotLength = length;
        if (!isStable)
        {
            if (framesInPhase >= MaximumScreenshotFrames)
                throw new TimeoutException("screenshot never appeared: " + screenshotPath);
            return;
        }

        RestoreCamera();
        int groundPixels;
        int magentaPixels = CountMagentaOnGround(File.ReadAllBytes(screenshotPath), out groundPixels);
        RecordSample(magentaPixels, groundPixels);

        sampleIndex++;
        if (sampleIndex >= Mixes.Length * PointsPerMix)
        {
            WriteResultsAndFinish();
            return;
        }
        StartSample();
        SetStatus("running " + (sampleIndex + 1) + " of " + Mixes.Length * PointsPerMix);
    }

    private static int CountMagentaOnGround(byte[] pngBytes, out int groundPixelCount)
    {
        Texture2D image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            image.LoadImage(pngBytes);
            int width = image.width;
            int height = image.height;
            Color32[] pixels = image.GetPixels32();
            float tanHalfVertical = Mathf.Tan(recordedPose.fieldOfView * 0.5f * Mathf.Deg2Rad);
            int magentaCount = 0;
            groundPixelCount = 0;
            for (int rowIndex = 0; rowIndex < height; rowIndex++)
            {
                float viewportV = (rowIndex + 0.5f) / height;
                for (int columnIndex = 0; columnIndex < width; columnIndex++)
                {
                    float viewportU = (columnIndex + 0.5f) / width;
                    Vector3 localDirection = new Vector3((viewportU * 2f - 1f) * tanHalfVertical * recordedPose.aspect, (viewportV * 2f - 1f) * tanHalfVertical, 1f).normalized;
                    Vector3 direction = recordedPose.rotation * localDirection;
                    if (direction.y >= 0f)
                        continue;
                    float distanceToSea = (recordedPose.position.y - seaLevelMetres) / -direction.y;
                    if (distanceToSea < 0f || distanceToSea > recordedPose.farClipPlane)
                        continue;

                    groundPixelCount++;
                    Color32 pixel = pixels[rowIndex * width + columnIndex];
                    if (pixel.r >= MagentaRedMinimum && pixel.g <= MagentaGreenMaximum && pixel.b >= MagentaBlueMinimum)
                        magentaCount++;
                }
            }
            return magentaCount;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(image);
        }
    }

    private static void RecordSample(int magentaPixels, int groundPixels)
    {
        Vector2 point = PointPosition(PointIndexOfSample());
        int mixIndex = MixIndexOfSample();
        int pointIndex = PointIndexOfSample();
        StringBuilder row = new StringBuilder();
        row.Append(Mixes[mixIndex].ToString("0.0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(pointIndex.ToString(CultureInfo.InvariantCulture));
        row.Append('\t').Append(point.x.ToString("0.0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(point.y.ToString("0.0", CultureInfo.InvariantCulture));
        row.Append('\t').Append(magentaPixels.ToString(CultureInfo.InvariantCulture));
        row.Append('\t').Append(groundPixels.ToString(CultureInfo.InvariantCulture));
        row.Append('\t').Append(tileLoadedForSample ? "tile loaded" : "tile not loaded");
        resultRows.Add(row.ToString());

        if (magentaPixels > 0)
            samplesAboveZero++;
        if (magentaPixels > worstMagentaCount)
        {
            worstMagentaCount = magentaPixels;
            worstScreenshotPath = screenshotPath;
            worstFileLabel = SampleFileLabel();
            worstDescription = magentaPixels + " magenta pixels at mix " + Mixes[mixIndex].ToString("0.0", CultureInfo.InvariantCulture) + " point " + pointIndex
                + " x " + point.x.ToString("0.0", CultureInfo.InvariantCulture) + " z " + point.y.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }

    private static void WriteResultsAndFinish()
    {
        File.WriteAllText(tsvPath, Header + "\n" + string.Join("\n", resultRows) + "\n");

        string vaultFolder = "Vault/Captures/BigWorldTest_" + DateTime.Now.ToString("yyyy-MM-dd");
        Directory.CreateDirectory(vaultFolder);
        File.Copy(tsvPath, vaultFolder + "/01_edge_probe.tsv", true);
        File.Copy(worstScreenshotPath, vaultFolder + "/01_edge_probe_worst_" + worstFileLabel + ".png", true);

        int sampleCount = Mixes.Length * PointsPerMix;
        string status = worstMagentaCount == 0
            ? "done: PASS (0 magenta pixels at " + sampleCount + " samples)"
            : "done: FAIL (worst " + worstDescription + "; " + samplesAboveZero + " samples above 0)";
        Finish(status);
    }

    private static void RestoreCamera()
    {
        if (styledCamera == null)
            return;
        styledCamera.clearFlags = originalClearFlags;
        styledCamera.backgroundColor = originalBackground;
        styledCamera.GetUniversalAdditionalCameraData().renderPostProcessing = originalPostProcessing;
        styledCamera = null;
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
        RestoreCamera();
        for (int cameraIndex = 0; cameraIndex < redirectedCameras.Count; cameraIndex++)
            if (redirectedCameras[cameraIndex] != null)
                redirectedCameras[cameraIndex].Follow = originalFollowTargets[cameraIndex];
        redirectedCameras.Clear();
        originalFollowTargets.Clear();
        if (focusDummy != null)
            UnityEngine.Object.Destroy(focusDummy);
        focusDummy = null;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world != null && world.IsCreated && focusEntity != Entity.Null && world.EntityManager.Exists(focusEntity))
            world.EntityManager.DestroyEntity(focusEntity);
        focusEntity = Entity.Null;
        ShaderUtil.allowAsyncCompilation = originalAsyncCompilation;
        BigWorldZoomHold.SetMix(0f);
        BigWorldZoomHold.EndHold();
        SetStatus(status);
        Debug.Log("BigWorldEdgeProbe " + status + " (output " + outputFolder + ")");
    }
}
#endif
