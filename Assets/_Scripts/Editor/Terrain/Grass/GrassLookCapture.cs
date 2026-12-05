using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Play-mode grass look gate: GrassLookCapture.Begin("<roundLabel>") returns at once, EditorApplication.update drives the rest.
// Zoom views go through CameraZoomController.SetOffsetInstant on the real follow camera. The zoomed-in view is NOT
// the FollowZoomedInCamera prefab (it needs a player to follow): the CinemachineBrain is switched off for that one
// frame and the camera is posed by hand to the prefab's lens (FOV 50, ~7 m, pitch ~15 degrees) around the default view's focus point.
public static partial class GrassLookCapture
{
    const int RenderWidth = 1600;
    const int RenderHeight = 900;
    const int StripCropWidth = 480;
    const int StripCropHeight = 270;
    const int SheetCellWidth = 640;
    const int SheetCellHeight = 360;
    const int SheetColumns = 3;
    const int SheetRows = 7;
    const int StripFrameCount = 6;
    const double SettleSeconds = 0.7;
    const double StripIntervalSeconds = 1.0 / 3.0;

    const float NearZoomOffset = 1f;
    const float DefaultZoomOffset = -16.5f;
    const float FarZoomOffset = -50f;
    const float ZoomedInFieldOfView = 50f;
    const float ZoomedInDistanceMetres = 7f;
    const float ZoomedInPitchDegrees = 15f;

    const string ReferenceImagePath = "Assets/_Vault/Tasks/References/GrassFeature/Screenshot 2026-12-02 163254.png";

    // Hand-posed sandbox views. Targets come from GrassSandboxSceneBuilder: road polyline z = -3 + 4 sin(0.08 x), road width 4 m
    // (TerrainRoadProfile.widthMetres) so the +z edge at x=0 is z=-1 (builder line 619); plateau corners x -34..-8, z 15..38, height 3 m, ramp
    // centred x=-21 (lines 590-600); wheat field x 12..44, z -40..-12 (line 654).
    const float PoseFieldOfView = 15f;
    const float PosePitchDegrees = 26f;
    const float PoseDistanceMetres = 40f;
    const float VehicleDistanceMetres = 57f;
    const int PoseViewCount = 6;
    const int PoseFirstStepIndex = 4 + StripFrameCount;
    const float RoadEdgeTargetWorldX = -28f;
    static readonly Vector3 RoadEdgeTarget = new Vector3(RoadEdgeTargetWorldX, 0f, RoadCentreLineZ(RoadEdgeTargetWorldX));
    static readonly Vector3 PlateauRimTarget = new Vector3(-30f, 1.5f, 15f);
    static readonly Vector3 WheatEdgeTarget = new Vector3(12f, 0f, -26f);

    // Sandbox plateau (GrassSandboxSceneBuilder.CreatePlateauWithRamp): corners x -34..-8, z 15..38, top 3 m. The ramp sits on edge 0
    // (the z=15 south edge) at its midpoint x=-21, 6 m wide, protruding 9 m south, so it covers x -24..-18, z 6..15.
    static readonly Vector3 RampTarget = new Vector3(-21f, 1.5f, 10.5f);
    static readonly Vector3 PlateauTopTarget = new Vector3(-21f, 3f, 26.5f);

    enum ViewKind { Near, Default, Far, ZoomedIn, Strip, RoadEdge, PlateauRim, WheatEdge, Vehicle, Ramp, PlateauTop, RoadTopDown }

    const float RoadTopDownWidthMetres = 30f;
    const float RoadTopDownCameraHeightMetres = 120f;
    const float CoverCellMetres = 0.5f;
    const float CoverTileMetres = 100f;
    const int RoadTopDownColumnBandHalfWidthPixels = 10;
    static Texture2D roadTopDownFrame;
    static Texture2D roadTopDownBlockedFrame;
    static bool savedOrthographic;
    static float savedOrthographicSize;

    struct CaptureStep
    {
        public ViewKind kind;
        public string fileSuffix;
        public double settleSeconds;
    }

    static bool isRunning;
    static string roundLabel;
    static string outputFolder;
    static List<CaptureStep> steps;
    static int stepIndex;
    static double nextCaptureTime;
    static Camera gameCamera;
    static CameraZoomController zoomController;
    static GrassCarpetRenderer carpetRenderer;
    const double RingSettleUnchangedSeconds = 0.5;
    const double RingSettleCapSeconds = 5.0;
    enum StepPhase { Setup, RingWait }
    static StepPhase stepPhase;
    static double stepHardDeadline;
    static double runHardDeadline;
    const double StepTimeoutMarginSeconds = 3.0;
    const double RunTimeoutSeconds = 150.0;
    static string currentZoomPath;
    static List<double> stripCaptureTimes;
    static bool ringSettleTrackingStarted;
    static int ringSettleLastCardCount;
    static double ringSettleLastChangeTime;
    static double ringSettleStartTime;
    static double lastRingSettleWaitedSeconds;
    static bool lastRingSettleSettled;
    static RenderTexture captureTexture;
    static List<Behaviour> disabledBrains;
    static Texture2D[] viewFrames;
    static Texture2D[] stripFrames;
    static StringBuilder doneReport;
    static int framesCaptured;

    static Vector3 savedPosition;
    static Quaternion savedRotation;
    static float savedFieldOfView;
    static RenderTexture savedTargetTexture;
    static float savedZoomCurrentOffset;
    static Vector3 defaultViewPosition;
    static Vector3 defaultViewForward;
    static Texture2D[] stripFramesThirds;
    static Texture2D[] poseFrames;
    static Vector3 zoomLookTarget;
    static Vector3 zoomSetupPosition;
    static Vector3 zoomLastSamplePosition;
    static double zoomWaitDeadline;
    static bool manualZoomModeActive;
    const double ZoomSettleTimeoutSeconds = 1.0;
    const float ManualNearDistanceMetres = 18f;
    const float ManualDefaultDistanceMetres = 40f;
    const float ManualFarDistanceMetres = 70f;
    const int EnlargedCropWidth = 214;
    const int EnlargedCropHeight = 120;

    static readonly FieldInfo ZoomCurrentOffsetField = typeof(CameraZoomController).GetField("currentOffset", BindingFlags.Instance | BindingFlags.NonPublic);

    public static string Begin(string label)
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("GrassLookCapture: refused, enter play mode in GrassSandbox first.");
            return "ERROR: not in play mode";
        }
        if (isRunning)
        {
            Debug.LogError("GrassLookCapture: refused, a capture is already running.");
            return "ERROR: already running";
        }
        zoomController = UnityEngine.Object.FindFirstObjectByType<CameraZoomController>();
        gameCamera = Camera.main != null ? Camera.main : UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (zoomController == null || gameCamera == null)
        {
            Debug.LogError("GrassLookCapture: refused, no CameraZoomController or Camera in the loaded scenes.");
            return "ERROR: no follow camera";
        }

        roundLabel = label;
        outputFolder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "GrassWeather"));
        Directory.CreateDirectory(outputFolder);
        carpetRenderer = UnityEngine.Object.FindFirstObjectByType<GrassCarpetRenderer>();

        steps = new List<CaptureStep>
        {
            new CaptureStep { kind = ViewKind.Near, fileSuffix = "near", settleSeconds = SettleSeconds },
            new CaptureStep { kind = ViewKind.Default, fileSuffix = "default", settleSeconds = SettleSeconds },
            new CaptureStep { kind = ViewKind.Far, fileSuffix = "far", settleSeconds = SettleSeconds },
            new CaptureStep { kind = ViewKind.ZoomedIn, fileSuffix = "zoomedin", settleSeconds = SettleSeconds },
        };
        for (int stripIndex = 0; stripIndex < StripFrameCount; stripIndex++)
        {
            steps.Add(new CaptureStep
            {
                kind = ViewKind.Strip,
                fileSuffix = "strip" + stripIndex,
                settleSeconds = stripIndex == 0 ? SettleSeconds : StripIntervalSeconds,
            });
        }

        steps.Add(new CaptureStep { kind = ViewKind.RoadEdge, fileSuffix = "roadedge", settleSeconds = SettleSeconds });
        steps.Add(new CaptureStep { kind = ViewKind.PlateauRim, fileSuffix = "plateaurim", settleSeconds = SettleSeconds });
        steps.Add(new CaptureStep { kind = ViewKind.WheatEdge, fileSuffix = "wheatedge", settleSeconds = SettleSeconds });
        steps.Add(new CaptureStep { kind = ViewKind.Vehicle, fileSuffix = "vehicle", settleSeconds = SettleSeconds });
        steps.Add(new CaptureStep { kind = ViewKind.Ramp, fileSuffix = "ramp", settleSeconds = SettleSeconds });
        steps.Add(new CaptureStep { kind = ViewKind.PlateauTop, fileSuffix = "plateautop", settleSeconds = SettleSeconds });
        steps.Add(new CaptureStep { kind = ViewKind.RoadTopDown, fileSuffix = "roadtopdown", settleSeconds = SettleSeconds });
        poseFrames = new Texture2D[PoseViewCount];

        savedPosition = gameCamera.transform.position;
        savedRotation = gameCamera.transform.rotation;
        savedFieldOfView = gameCamera.fieldOfView;
        savedOrthographic = gameCamera.orthographic;
        savedOrthographicSize = gameCamera.orthographicSize;
        savedTargetTexture = gameCamera.targetTexture;
        savedZoomCurrentOffset = ZoomCurrentOffsetField != null ? (float)ZoomCurrentOffsetField.GetValue(zoomController) : DefaultZoomOffset;
        disabledBrains = new List<Behaviour>();
        viewFrames = new Texture2D[4];
        stripFrames = new Texture2D[StripFrameCount];
        stripFramesThirds = new Texture2D[StripFrameCount];
        manualZoomModeActive = false;
        Vector3 initialForward = savedRotation * Vector3.forward;
        zoomLookTarget = initialForward.y < -0.01f ? savedPosition + initialForward * (-savedPosition.y / initialForward.y) : savedPosition + initialForward * 16.5f;
        framesCaptured = 0;
        doneReport = new StringBuilder();
        captureTexture = new RenderTexture(RenderWidth, RenderHeight, 24, RenderTextureFormat.ARGB32);

        stepIndex = 0;
        stripCaptureTimes = new List<double>();
        currentZoomPath = null;
        runHardDeadline = EditorApplication.timeSinceStartup + RunTimeoutSeconds;
        ResetRingSettleTracking();
        ApplyStepSetup(steps[0]);
        nextCaptureTime = EditorApplication.timeSinceStartup + steps[0].settleSeconds;
        isRunning = true;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        return Path.Combine(outputFolder, "P3_" + roundLabel + "_sheet.png");
    }

    // ---- P4 trample capture: BeginTrample("<label>") drives three timed scenarios with debug stamps on its own update callback. ----
    enum TrampleScenario { SingleWalkerGrass, HordeGrass, SingleWalkerWheat }
    enum TramplePhase { Settle, Run }
    struct TrampleFrameRequest
    {
        public TrampleScenario scenario;
        public double timeSeconds;
        public string caption;
    }

    const double TrampleSettleSeconds = 1.5;
    const double TrampleRunHardSeconds = 120.0;
    const double TrampleScenarioMarginSeconds = 15.0;
    const float WalkerRadiusMetres = 0.6f;
    const float TrampleFocusTowardCameraMetres = 8f;
    const float WalkerLineLengthMetres = 8f;
    const double WalkerWalkSeconds = 3.0;
    const float HordeRadiusMetres = 0.5f;
    const int HordeStampCount = 200;
    const float HordeSpacingMetres = 0.1f;
    const float HordeCrossMetres = 12f;
    const double HordeCrossSeconds = 4.0;
    const float NeighbourSampleOffsetMetres = 0.3f;
    const int TrampleScenarioCount = 3;
    const int TrampleTextFirstSheetRow = 4;
    const int TrampleTextLineBudget = 30;
    const int EcsStampCountExpectedMinimum = 20;
    static readonly Vector3 WheatFieldDefaultCentre = new Vector3(22f, 0f, -26f);
    // Moved onto real wheat cover by BeginWheat; reset to the default at the start of every capture.
    static Vector3 WheatFieldCentre = WheatFieldDefaultCentre;
    static bool trampleGrassRectangleFound;
    static Vector3 trampleGrassRectangleCentre;
    static bool trampleWheatRectangleFound;
    static Vector3 trampleWheatRectangleCentre;
    static bool trampleAimIsFixed;
    static List<string> trampleChosenRectangleLines;
    static readonly Vector3 WheatWalkerStart = new Vector3(16f, 0f, -26f);

    static GrassTrampleFieldRenderer trampleRenderer;
    static TrampleScenario trampleScenario;
    static TramplePhase tramplePhase;
    static double trampleSettleEnd;
    static double trampleScenarioStart;
    static double trampleScenarioDeadline;
    static double trampleRunDeadline;
    static Vector3 trampleFocus;
    static Vector3 trampleLineStart;
    static int trampleFrameCursor;
    static bool trampleCaptureArmed;
    static List<TrampleFrameRequest> trampleFrames;
    static Texture2D[] trampleTextures;
    static List<string> trampleSampleLines;
    static List<string> trampleDetailLines;
    static RectInt[] trampleCropRect;
    static Color32[][] trampleCropBaseline;
    static double[] trampleCropBaselineTime;
    static int[] trampleMaxStampsDrawn;
    static int[] trampleMaxEcsStamps;
    static float[] trampleLastStepRate;
    static StringBuilder trampleReport;

    public static string BeginTrample(string label)
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("GrassLookCapture: refused, enter play mode in GrassSandbox first.");
            return "ERROR: not in play mode";
        }
        if (isRunning)
        {
            Debug.LogError("GrassLookCapture: refused, a capture is already running.");
            return "ERROR: already running";
        }
        zoomController = UnityEngine.Object.FindFirstObjectByType<CameraZoomController>();
        gameCamera = Camera.main != null ? Camera.main : UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (zoomController == null || gameCamera == null)
        {
            Debug.LogError("GrassLookCapture: refused, no CameraZoomController or Camera in the loaded scenes.");
            return "ERROR: no follow camera";
        }

        roundLabel = label;
        outputFolder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "GrassWeather"));
        Directory.CreateDirectory(outputFolder);
        string sheetPath = Path.Combine(outputFolder, "P4_" + label + "_sheet.png");
        trampleReport = new StringBuilder();

        trampleRenderer = UnityEngine.Object.FindFirstObjectByType<GrassTrampleFieldRenderer>();
        if (trampleRenderer == null)
        {
            string message = "FAILED: no GrassTrampleFieldRenderer in the loaded scenes";
            Debug.LogError("GrassLookCapture: " + message);
            File.WriteAllText(Path.Combine(outputFolder, "P4_" + label + "_done.txt"), message + "\n");
            return "ERROR: no GrassTrampleFieldRenderer";
        }
        carpetRenderer = UnityEngine.Object.FindFirstObjectByType<GrassCarpetRenderer>();

        trampleFrames = new List<TrampleFrameRequest>();
        double[] walkerGrassTimes = { 0.0, 1.0, 2.0, 3.0, 4.5, 8.0 };
        foreach (double frameTime in walkerGrassTimes) AddTrampleFrame(TrampleScenario.SingleWalkerGrass, frameTime, "A WALKER GRASS");
        double[] hordeTimes = { 2.0, 4.0, 6.0 };
        foreach (double frameTime in hordeTimes) AddTrampleFrame(TrampleScenario.HordeGrass, frameTime, "B HORDE GRASS");
        double[] walkerWheatTimes = { 3.0, 20.0 };
        foreach (double frameTime in walkerWheatTimes) AddTrampleFrame(TrampleScenario.SingleWalkerWheat, frameTime, "C WALKER WHEAT");
        trampleTextures = new Texture2D[trampleFrames.Count];
        trampleSampleLines = new List<string>();
        trampleDetailLines = new List<string>();
        trampleCropRect = new RectInt[TrampleScenarioCount];
        trampleCropBaseline = new Color32[TrampleScenarioCount][];
        trampleCropBaselineTime = new double[TrampleScenarioCount];
        trampleMaxStampsDrawn = new int[TrampleScenarioCount];
        trampleMaxEcsStamps = new int[TrampleScenarioCount];
        trampleLastStepRate = new float[TrampleScenarioCount];
        trampleFrameCursor = 0;
        trampleCaptureArmed = false;

        savedPosition = gameCamera.transform.position;
        savedRotation = gameCamera.transform.rotation;
        savedFieldOfView = gameCamera.fieldOfView;
        savedOrthographic = gameCamera.orthographic;
        savedOrthographicSize = gameCamera.orthographicSize;
        savedTargetTexture = gameCamera.targetTexture;
        savedZoomCurrentOffset = ZoomCurrentOffsetField != null ? (float)ZoomCurrentOffsetField.GetValue(zoomController) : DefaultZoomOffset;
        disabledBrains = new List<Behaviour>();
        framesCaptured = 0;
        doneReport = new StringBuilder();
        captureTexture = new RenderTexture(RenderWidth, RenderHeight, 24, RenderTextureFormat.ARGB32);

        WheatFieldCentre = WheatFieldDefaultCentre;
        Vector3 savedForward = savedRotation * Vector3.forward;
        Vector3 savedViewGroundPoint = savedForward.y < -0.01f
            ? savedPosition + savedForward * (-savedPosition.y / savedForward.y)
            : savedPosition + savedForward * 16.5f;
        Vector3 grassSearchTarget = new Vector3(savedViewGroundPoint.x, 0f, savedViewGroundPoint.z);
        trampleGrassRectangleFound = TryFindUniformCoverRectangle(GrassCoverLayerByte, TrampleRectangleLongSideMetres, TrampleRectangleShortSideMetres, grassSearchTarget, out trampleGrassRectangleCentre);
        trampleWheatRectangleFound = TryFindUniformCoverRectangle(WheatCoverLayerByte, TrampleRectangleLongSideMetres, TrampleRectangleShortSideMetres, WheatFieldDefaultCentre, out trampleWheatRectangleCentre);
        trampleChosenRectangleLines = new List<string>
        {
            DescribeCoverRectangleSearch("grass walker+horde", GrassCoverLayerByte, TrampleRectangleLongSideMetres, TrampleRectangleShortSideMetres, trampleGrassRectangleFound, trampleGrassRectangleCentre),
            DescribeCoverRectangleSearch("wheat walker", WheatCoverLayerByte, TrampleRectangleLongSideMetres, TrampleRectangleShortSideMetres, trampleWheatRectangleFound, trampleWheatRectangleCentre),
        };

        trampleRunDeadline = EditorApplication.timeSinceStartup + TrampleRunHardSeconds;
        BeginTrampleScenario(TrampleScenario.SingleWalkerGrass);
        isRunning = true;
        EditorApplication.update += OnTrampleUpdate;
        EditorApplication.playModeStateChanged += OnTramplePlayModeStateChanged;
        return sheetPath;
    }

    static void AddTrampleFrame(TrampleScenario scenario, double timeSeconds, string captionPrefix)
    {
        trampleFrames.Add(new TrampleFrameRequest
        {
            scenario = scenario,
            timeSeconds = timeSeconds,
            caption = captionPrefix + " T " + timeSeconds.ToString("F1") + " S",
        });
    }

    static void BeginTrampleScenario(TrampleScenario scenario)
    {
        trampleScenario = scenario;
        RestoreBrains();
        gameCamera.transform.position = savedPosition;
        gameCamera.transform.rotation = savedRotation;
        gameCamera.fieldOfView = savedFieldOfView;
        gameCamera.orthographic = savedOrthographic;
        gameCamera.orthographicSize = savedOrthographicSize;
        zoomController.SetOffsetInstant(DefaultZoomOffset);
        trampleAimIsFixed = false;
        bool scenarioIsWheat = scenario == TrampleScenario.SingleWalkerWheat;
        bool rectangleFound = scenarioIsWheat ? trampleWheatRectangleFound : trampleGrassRectangleFound;
        if (rectangleFound || scenarioIsWheat)
        {
            // Same hand pose the P3 sandbox views use: yaw 0 so the +x walker line runs left to right across the frame.
            Vector3 aimCentre = !rectangleFound ? WheatFieldCentre : (scenarioIsWheat ? trampleWheatRectangleCentre : trampleGrassRectangleCentre);
            Quaternion rotation = Quaternion.Euler(PosePitchDegrees, 0f, 0f);
            DisableCinemachineBrains();
            gameCamera.transform.rotation = rotation;
            gameCamera.transform.position = aimCentre - rotation * Vector3.forward * PoseDistanceMetres;
            gameCamera.fieldOfView = PoseFieldOfView;
            trampleFocus = aimCentre;
            float lineLengthMetres = scenario == TrampleScenario.HordeGrass ? HordeCrossMetres : WalkerLineLengthMetres;
            trampleLineStart = !rectangleFound ? WheatWalkerStart : aimCentre + Vector3.left * (lineLengthMetres * 0.5f);
            trampleAimIsFixed = true;
        }
        ResetRingSettleTracking();
        tramplePhase = TramplePhase.Settle;
        double now = EditorApplication.timeSinceStartup;
        trampleSettleEnd = now + TrampleSettleSeconds;
        double lastFrameSeconds = 0.0;
        foreach (TrampleFrameRequest request in trampleFrames)
        {
            if (request.scenario == scenario) lastFrameSeconds = Math.Max(lastFrameSeconds, request.timeSeconds);
        }
        trampleScenarioDeadline = now + TrampleSettleSeconds + RingSettleCapSeconds + lastFrameSeconds + TrampleScenarioMarginSeconds;
        trampleCaptureArmed = false;
    }

    static void PickGrassFocusFromCamera()
    {
        Vector3 cameraPosition = gameCamera.transform.position;
        Vector3 cameraForward = gameCamera.transform.forward;
        Vector3 groundPoint = cameraForward.y < -0.01f
            ? cameraPosition + cameraForward * (-cameraPosition.y / cameraForward.y)
            : cameraPosition + cameraForward * 16.5f;
        trampleFocus = new Vector3(groundPoint.x, 0f, groundPoint.z);
        Vector3 flatForward = new Vector3(cameraForward.x, 0f, cameraForward.z).normalized;
        trampleFocus -= flatForward * TrampleFocusTowardCameraMetres;
        trampleLineStart = trampleScenario == TrampleScenario.HordeGrass
            ? trampleFocus + Vector3.left * (HordeCrossMetres * 0.5f)
            : trampleFocus + Vector3.left * (WalkerLineLengthMetres * 0.5f);
    }

    static void ApplyTrampleStamps(double elapsedSeconds)
    {
        Vector2 direction = new Vector2(1f, 0f);
        if (trampleScenario == TrampleScenario.HordeGrass)
        {
            if (elapsedSeconds > HordeCrossSeconds) return;
            float frontX = trampleLineStart.x + HordeCrossMetres * Mathf.Clamp01((float)(elapsedSeconds / HordeCrossSeconds));
            for (int stampIndex = 0; stampIndex < HordeStampCount; stampIndex++)
            {
                float stampZ = trampleLineStart.z + (stampIndex - (HordeStampCount - 1) * 0.5f) * HordeSpacingMetres;
                trampleRenderer.DebugStamp(new Vector3(frontX, trampleLineStart.y, stampZ), direction, HordeRadiusMetres);
            }
            return;
        }
        if (elapsedSeconds > WalkerWalkSeconds) return;
        float walkerX = trampleLineStart.x + WalkerLineLengthMetres * Mathf.Clamp01((float)(elapsedSeconds / WalkerWalkSeconds));
        trampleRenderer.DebugStamp(new Vector3(walkerX, trampleLineStart.y, trampleLineStart.z), direction, WalkerRadiusMetres);
    }

    static void TrackTrampleStats()
    {
        int scenarioIndex = (int)trampleScenario;
        trampleMaxStampsDrawn[scenarioIndex] = Mathf.Max(trampleMaxStampsDrawn[scenarioIndex], trampleRenderer.LastStampsDrawnThisStep);
        trampleMaxEcsStamps[scenarioIndex] = Mathf.Max(trampleMaxEcsStamps[scenarioIndex], trampleRenderer.LastEcsStampCount);
        if (trampleRenderer.MeasuredStepsPerSecond > 0f) trampleLastStepRate[scenarioIndex] = trampleRenderer.MeasuredStepsPerSecond;
    }

    static void OnTramplePlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) AbortTrample("play mode exited mid-run");
    }

    static void OnTrampleUpdate()
    {
        if (!isRunning) return;
        if (!Application.isPlaying || gameCamera == null || trampleRenderer == null)
        {
            AbortTrample("play mode, camera or trample renderer went away");
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        if (now > trampleRunDeadline)
        {
            trampleReport.AppendLine("TIMEOUT whole run at frame " + trampleFrameCursor);
            FinishTrample("whole run timed out");
            return;
        }

        try
        {
            bool scenarioTimedOut = now > trampleScenarioDeadline;
            if (tramplePhase == TramplePhase.Settle)
            {
                if (now < trampleSettleEnd && !scenarioTimedOut) return;
                if (!scenarioTimedOut && !HasRingSettledOrCapHit()) return;
                if (!trampleAimIsFixed) PickGrassFocusFromCamera();
                tramplePhase = TramplePhase.Run;
                trampleScenarioStart = now;
                trampleCaptureArmed = false;
                return;
            }

            double elapsedSeconds = now - trampleScenarioStart;
            ApplyTrampleStamps(elapsedSeconds);
            TrackTrampleStats();
            if (scenarioTimedOut)
            {
                trampleReport.AppendLine("TIMEOUT scenario " + trampleScenario + " at frame " + trampleFrameCursor + ", remaining frames skipped");
                while (trampleFrameCursor < trampleFrames.Count && trampleFrames[trampleFrameCursor].scenario == trampleScenario) trampleFrameCursor++;
                AdvanceTrampleScenarioOrFinish();
                return;
            }

            TrampleFrameRequest nextFrame = trampleFrames[trampleFrameCursor];
            if (elapsedSeconds < nextFrame.timeSeconds) return;
            // One extra tick after the due time so the renderer has drawn this tick's stamps before the frame is rendered.
            if (!trampleCaptureArmed)
            {
                trampleCaptureArmed = true;
                return;
            }
            CaptureTrampleFrame(nextFrame, elapsedSeconds);
            trampleCaptureArmed = false;
            trampleFrameCursor++;
            AdvanceTrampleScenarioOrFinish();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            trampleReport.AppendLine("EXCEPTION at frame " + trampleFrameCursor + ": " + exception);
            FinishTrample("exception: " + exception.Message);
        }
    }

    static void AdvanceTrampleScenarioOrFinish()
    {
        if (trampleFrameCursor >= trampleFrames.Count)
        {
            FinishTrample(null);
            return;
        }
        if (trampleFrames[trampleFrameCursor].scenario != trampleScenario) BeginTrampleScenario(trampleFrames[trampleFrameCursor].scenario);
    }

    static void CaptureTrampleFrame(TrampleFrameRequest request, double elapsedSeconds)
    {
        trampleTextures[trampleFrameCursor] = RenderFrame();
        framesCaptured++;
        RecordTrampleFrameOutputs(request, trampleTextures[trampleFrameCursor]);
        if (request.scenario == TrampleScenario.HordeGrass) return;

        Vector2 startXZ = new Vector2(trampleLineStart.x, trampleLineStart.z);
        Vector2[] sampleOffsets =
        {
            Vector2.zero,
            new Vector2(NeighbourSampleOffsetMetres, 0f),
            new Vector2(-NeighbourSampleOffsetMetres, 0f),
            new Vector2(0f, NeighbourSampleOffsetMetres),
            new Vector2(0f, -NeighbourSampleOffsetMetres),
        };
        float fastPressSum = 0f;
        float slowPressSum = 0f;
        foreach (Vector2 sampleOffset in sampleOffsets)
        {
            Vector4 fieldSample = trampleRenderer.SampleFieldAtWorld(startXZ + sampleOffset);
            fastPressSum += fieldSample.z;
            slowPressSum += fieldSample.w;
        }
        string scenarioName = request.scenario == TrampleScenario.SingleWalkerGrass ? "WALKER GRASS" : "WALKER WHEAT";
        trampleSampleLines.Add(scenarioName + " T " + request.timeSeconds.ToString("F1") + " S (REAL " + elapsedSeconds.ToString("F2")
            + "): MEAN FAST B " + (fastPressSum / sampleOffsets.Length).ToString("F3") + " SLOW A " + (slowPressSum / sampleOffsets.Length).ToString("F3"));
    }

    static string TrampleScenarioShortName(TrampleScenario scenario)
    {
        if (scenario == TrampleScenario.SingleWalkerGrass) return "walkerGrass";
        return scenario == TrampleScenario.HordeGrass ? "hordeGrass" : "walkerWheat";
    }

    static string FormatTramplePoint(Vector3 point)
    {
        return "(" + point.x.ToString("F2") + "," + point.y.ToString("F2") + "," + point.z.ToString("F2") + ")";
    }

    // Writes the full frame, the 3x path crop, the stamp/camera stats lines and the pixel DIFF against the scenario's first frame.
    static void RecordTrampleFrameOutputs(TrampleFrameRequest request, Texture2D frame)
    {
        int scenarioIndex = (int)request.scenario;
        string scenarioShort = TrampleScenarioShortName(request.scenario);
        string timeText = request.timeSeconds.ToString("F1");
        WritePng(frame, "P4_" + roundLabel + "_" + scenarioShort + "_" + timeText + "s.png");

        bool isHorde = request.scenario == TrampleScenario.HordeGrass;
        float lineLength = isHorde ? HordeCrossMetres : WalkerLineLengthMetres;
        Vector3 pathStart = trampleLineStart;
        Vector3 pathEnd = trampleLineStart + new Vector3(lineLength, 0f, 0f);
        Vector3 pathMiddle = (pathStart + pathEnd) * 0.5f;

        gameCamera.aspect = RenderWidth / (float)RenderHeight;
        Vector3 startViewport = gameCamera.WorldToViewportPoint(pathStart);
        Vector3 endViewport = gameCamera.WorldToViewportPoint(pathEnd);
        Vector3 middleViewport = gameCamera.WorldToViewportPoint(pathMiddle);
        gameCamera.ResetAspect();

        if (trampleCropBaseline[scenarioIndex] == null)
        {
            float spanPixels = Mathf.Abs(endViewport.x - startViewport.x) * RenderWidth;
            float cropWidthFloat = Mathf.Max(spanPixels * 1.4f, 48f);
            int cropWidth = Mathf.Min(RenderWidth, Mathf.RoundToInt(cropWidthFloat));
            int cropHeight = Mathf.Min(RenderHeight, Mathf.RoundToInt(RenderHeight * 0.25f));
            int cropX = Mathf.Clamp(Mathf.RoundToInt(middleViewport.x * RenderWidth - cropWidth * 0.5f), 0, RenderWidth - cropWidth);
            int cropY = Mathf.Clamp(Mathf.RoundToInt(middleViewport.y * RenderHeight - cropHeight * 0.5f), 0, RenderHeight - cropHeight);
            trampleCropRect[scenarioIndex] = new RectInt(cropX, cropY, cropWidth, cropHeight);
            trampleCropBaseline[scenarioIndex] = frame.GetPixels32();
            trampleCropBaselineTime[scenarioIndex] = request.timeSeconds;

            Vector3 cameraPosition = gameCamera.transform.position;
            Vector3 cameraForward = gameCamera.transform.forward;
            trampleDetailLines.Add("CAM " + scenarioShort + " POS " + FormatTramplePoint(cameraPosition) + " FWD " + FormatTramplePoint(cameraForward));
            if (isHorde)
            {
                float halfSpanZ = (HordeStampCount - 1) * 0.5f * HordeSpacingMetres;
                trampleDetailLines.Add("STAMPS " + scenarioShort + " FRONT FIRST " + FormatTramplePoint(pathStart + new Vector3(0f, 0f, -halfSpanZ))
                    + " LAST " + FormatTramplePoint(pathEnd + new Vector3(0f, 0f, halfSpanZ)));
            }
            else
            {
                trampleDetailLines.Add("STAMPS " + scenarioShort + " FIRST " + FormatTramplePoint(pathStart) + " MIDDLE " + FormatTramplePoint(pathMiddle)
                    + " LAST " + FormatTramplePoint(pathEnd));
            }
            trampleDetailLines.Add("CROP " + scenarioShort + " RECT " + cropX + "," + cropY + "," + cropWidth + "," + cropHeight);
        }

        RectInt cropRect = trampleCropRect[scenarioIndex];
        Color32[] cropRegion = ExtractRegion(frame.GetPixels32(), cropRect);
        const int CropUpscale = 3;
        Texture2D cropTexture = new Texture2D(cropRect.width * CropUpscale, cropRect.height * CropUpscale, TextureFormat.RGB24, false);
        Color32[] upscaled = new Color32[cropTexture.width * cropTexture.height];
        for (int rowIndex = 0; rowIndex < cropTexture.height; rowIndex++)
        {
            for (int columnIndex = 0; columnIndex < cropTexture.width; columnIndex++)
            {
                upscaled[rowIndex * cropTexture.width + columnIndex] = cropRegion[(rowIndex / CropUpscale) * cropRect.width + columnIndex / CropUpscale];
            }
        }
        cropTexture.SetPixels32(upscaled);
        cropTexture.Apply();
        WritePng(cropTexture, "P4_" + roundLabel + "_" + scenarioShort + "_crop_" + timeText + "s.png");
        UnityEngine.Object.DestroyImmediate(cropTexture);

        Color32[] baselineRegion = ExtractRegion(trampleCropBaseline[scenarioIndex], cropRect);
        double differenceSum = 0.0;
        for (int pixelIndex = 0; pixelIndex < cropRegion.Length; pixelIndex++)
        {
            differenceSum += Math.Abs(cropRegion[pixelIndex].r - baselineRegion[pixelIndex].r)
                + Math.Abs(cropRegion[pixelIndex].g - baselineRegion[pixelIndex].g)
                + Math.Abs(cropRegion[pixelIndex].b - baselineRegion[pixelIndex].b);
        }
        double meanDifference = differenceSum / (cropRegion.Length * 3.0);
        trampleDetailLines.Add("DIFF " + scenarioShort + " T " + timeText + " : " + meanDifference.ToString("F3") + " (BASE T " + trampleCropBaselineTime[scenarioIndex].ToString("F1") + ")");
    }

    static Color32[] ExtractRegion(Color32[] fullFramePixels, RectInt region)
    {
        Color32[] regionPixels = new Color32[region.width * region.height];
        for (int rowIndex = 0; rowIndex < region.height; rowIndex++)
        {
            Array.Copy(fullFramePixels, (region.y + rowIndex) * RenderWidth + region.x, regionPixels, rowIndex * region.width, region.width);
        }
        return regionPixels;
    }

    static List<string> BuildTrampleStatLines()
    {
        List<string> lines = new List<string>();
        string[] scenarioNames = { "A", "B", "C" };
        StringBuilder drawnLine = new StringBuilder("STAMPS DRAWN PER STEP MAX:");
        StringBuilder rateLine = new StringBuilder("MEASURED FIELD STEPS PER SECOND:");
        StringBuilder ecsLine = new StringBuilder("REAL UNIT STAMP COUNT MAX:");
        int ecsOverall = 0;
        for (int scenarioIndex = 0; scenarioIndex < TrampleScenarioCount; scenarioIndex++)
        {
            drawnLine.Append(" ").Append(scenarioNames[scenarioIndex]).Append(" ").Append(trampleMaxStampsDrawn[scenarioIndex]);
            rateLine.Append(" ").Append(scenarioNames[scenarioIndex]).Append(" ").Append(trampleLastStepRate[scenarioIndex].ToString("F1"));
            ecsLine.Append(" ").Append(scenarioNames[scenarioIndex]).Append(" ").Append(trampleMaxEcsStamps[scenarioIndex]);
            ecsOverall = Mathf.Max(ecsOverall, trampleMaxEcsStamps[scenarioIndex]);
        }
        lines.Add(drawnLine.ToString());
        lines.Add(rateLine.ToString());
        lines.Add(ecsLine.ToString());
        if (ecsOverall < EcsStampCountExpectedMinimum) lines.Add("NOTE: REAL UNIT STAMP COUNT BELOW " + EcsStampCountExpectedMinimum + " (MAX " + ecsOverall + ")");
        lines.AddRange(trampleSampleLines);
        lines.AddRange(trampleDetailLines);
        return lines;
    }

    static string ToSheetSafeText(string text)
    {
        StringBuilder safeText = new StringBuilder();
        foreach (char character in text)
        {
            safeText.Append(GlyphCharacters.IndexOf(char.ToUpperInvariant(character)) >= 0 ? character : ' ');
        }
        return safeText.ToString();
    }

    static void BuildTrampleSheet(string sheetPath, List<string> statLines)
    {
        int sheetWidth = SheetCellWidth * SheetColumns;
        int sheetHeight = SheetCellHeight * SheetRows;
        Color32[] sheetPixels = new Color32[sheetWidth * sheetHeight];
        Color32 backgroundColour = new Color32(24, 24, 28, 255);
        for (int pixelIndex = 0; pixelIndex < sheetPixels.Length; pixelIndex++) sheetPixels[pixelIndex] = backgroundColour;

        for (int frameIndex = 0; frameIndex < trampleFrames.Count; frameIndex++)
        {
            DrawCell(sheetPixels, sheetWidth, frameIndex % SheetColumns, frameIndex / SheetColumns, trampleTextures[frameIndex], trampleFrames[frameIndex].caption);
        }
        int firstLineBottom = sheetHeight - TrampleTextFirstSheetRow * SheetCellHeight - 24;
        for (int lineIndex = 0; lineIndex < statLines.Count && lineIndex < TrampleTextLineBudget; lineIndex++)
        {
            DrawLabel(sheetPixels, sheetWidth, 6, firstLineBottom - lineIndex * 22, ToSheetSafeText(statLines[lineIndex]));
        }

        Texture2D sheet = new Texture2D(sheetWidth, sheetHeight, TextureFormat.RGB24, false);
        sheet.SetPixels32(sheetPixels);
        sheet.Apply();
        File.WriteAllBytes(sheetPath, sheet.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(sheet);
    }

    // The done file is written last so a poller that sees it can trust the sheet and stats file already exist.
    static void FinishTrample(string endNote)
    {
        string sheetPath = Path.Combine(outputFolder, "P4_" + roundLabel + "_sheet.png");
        try
        {
            List<string> statLines = BuildTrampleStatLines();
            BuildTrampleSheet(sheetPath, statLines);
            statLines.AddRange(trampleChosenRectangleLines);
            File.WriteAllText(Path.Combine(outputFolder, "P4_" + roundLabel + "_stats.txt"), string.Join("\n", statLines) + "\n");
            StringBuilder doneText = new StringBuilder();
            if (endNote != null) doneText.AppendLine("ENDED EARLY: " + endNote);
            doneText.AppendLine("frames captured: " + framesCaptured + " of " + trampleFrames.Count);
            doneText.AppendLine("sheet: " + sheetPath);
            doneText.Append(trampleReport);
            foreach (string statLine in statLines) doneText.AppendLine(statLine);
            File.WriteAllText(Path.Combine(outputFolder, "P4_" + roundLabel + "_done.txt"), doneText.ToString());
            Debug.Log("GrassLookCapture: trample done, " + sheetPath);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            AbortTrample("exception while building sheet: " + exception.Message);
            return;
        }
        TrampleCleanup();
    }

    static void AbortTrample(string reason)
    {
        Debug.LogWarning("GrassLookCapture: trample aborted, " + reason);
        try
        {
            if (outputFolder != null && trampleReport != null)
            {
                File.WriteAllText(Path.Combine(outputFolder, "P4_" + roundLabel + "_done.txt"),
                    "ABORTED: " + reason + "\nframes captured: " + framesCaptured + "\n" + trampleReport);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        TrampleCleanup();
    }

    static void TrampleCleanup()
    {
        EditorApplication.update -= OnTrampleUpdate;
        EditorApplication.playModeStateChanged -= OnTramplePlayModeStateChanged;
        DestroyAll(trampleTextures);
        trampleTextures = null;
        trampleRenderer = null;
        Cleanup();
    }

    static void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) Abort("play mode exited mid-run");
    }

    static void OnEditorUpdate()
    {
        if (!isRunning) return;
        if (!Application.isPlaying || gameCamera == null || zoomController == null)
        {
            Abort("play mode or camera went away");
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        if (now > runHardDeadline)
        {
            doneReport.AppendLine("TIMEOUT whole run at step " + stepIndex + " phase " + stepPhase);
            Finish("whole run timed out");
            return;
        }
        if (now < nextCaptureTime) return;

        try
        {
            CaptureStep step = steps[stepIndex];
            bool stepTimedOut = now >= stepHardDeadline;
            if (stepTimedOut) doneReport.AppendLine("TIMEOUT " + step.fileSuffix + " " + stepPhase);

            if (stepPhase == StepPhase.Setup)
            {
                if (IsZoomView(step.kind) && !stepTimedOut)
                {
                    Vector3 currentPosition = gameCamera.transform.position;
                    bool stillMoving = (currentPosition - zoomLastSamplePosition).sqrMagnitude > 0.0001f;
                    zoomLastSamplePosition = currentPosition;
                    if (stillMoving && now < zoomWaitDeadline)
                    {
                        nextCaptureTime = now + 0.1;
                        return;
                    }
                }
                // The chunk ring refills over several frames after the camera moves, so pose on this tick and render only once it stops growing.
                if (!IsFollowUpStripStep()) PoseStepView(step);
                ResetRingSettleTracking();
                stepPhase = StepPhase.RingWait;
                if (!IsFollowUpStripStep() && !stepTimedOut)
                {
                    nextCaptureTime = now + 0.1;
                    return;
                }
            }
            if (!IsFollowUpStripStep() && !stepTimedOut && !HasRingSettledOrCapHit())
            {
                nextCaptureTime = now + 0.1;
                return;
            }
            CaptureCurrentStep(step);
            stepIndex++;
            ResetRingSettleTracking();
            if (stepIndex >= steps.Count)
            {
                Finish(null);
                return;
            }
            ApplyStepSetup(steps[stepIndex]);
            double nextSettleSeconds = steps[stepIndex].settleSeconds;
            // Strip frames are spaced from the previous capture's start, not its end, so render time does not stretch the gap.
            nextCaptureTime = steps[stepIndex].kind == ViewKind.Strip && stepIndex > 0 && steps[stepIndex - 1].kind == ViewKind.Strip
                ? stripCaptureTimes[stripCaptureTimes.Count - 1] + StripIntervalSeconds
                : EditorApplication.timeSinceStartup + nextSettleSeconds;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            doneReport.AppendLine("EXCEPTION at step " + stepIndex + " phase " + stepPhase + ": " + exception);
            Finish("exception: " + exception.Message);
        }
    }

    static void ResetRingSettleTracking()
    {
        ringSettleTrackingStarted = false;
        lastRingSettleWaitedSeconds = 0.0;
        lastRingSettleSettled = true;
    }

    static bool HasRingSettledOrCapHit()
    {
        if (carpetRenderer == null) return true;
        double now = EditorApplication.timeSinceStartup;
        int cardCount = carpetRenderer.TotalBuiltCardCount;
        if (!ringSettleTrackingStarted)
        {
            ringSettleTrackingStarted = true;
            ringSettleStartTime = now;
            ringSettleLastChangeTime = now;
            ringSettleLastCardCount = cardCount;
        }
        else if (cardCount != ringSettleLastCardCount)
        {
            ringSettleLastCardCount = cardCount;
            ringSettleLastChangeTime = now;
        }
        bool unchangedLongEnough = now - ringSettleLastChangeTime >= RingSettleUnchangedSeconds;
        bool capHit = now - ringSettleStartTime >= RingSettleCapSeconds;
        lastRingSettleWaitedSeconds = now - ringSettleStartTime;
        lastRingSettleSettled = unchangedLongEnough;
        return unchangedLongEnough || capHit;
    }

    static void ApplyStepSetup(CaptureStep step)
    {
        stepPhase = StepPhase.Setup;
        stepHardDeadline = EditorApplication.timeSinceStartup + step.settleSeconds + ZoomSettleTimeoutSeconds + RingSettleCapSeconds + StepTimeoutMarginSeconds;
        if (step.kind == ViewKind.Strip && stepIndex > 0 && steps[stepIndex - 1].kind == ViewKind.Strip) return;

        RestoreBrains();
        gameCamera.transform.position = savedPosition;
        gameCamera.transform.rotation = savedRotation;
        gameCamera.fieldOfView = savedFieldOfView;
        gameCamera.orthographic = savedOrthographic;
        gameCamera.orthographicSize = savedOrthographicSize;

        switch (step.kind)
        {
            case ViewKind.Near: zoomController.SetOffsetInstant(NearZoomOffset); break;
            case ViewKind.Default:
            case ViewKind.Strip: zoomController.SetOffsetInstant(DefaultZoomOffset); break;
            case ViewKind.Far: zoomController.SetOffsetInstant(FarZoomOffset); break;
            default: zoomController.SetOffsetInstant(DefaultZoomOffset); break;
        }
        zoomSetupPosition = gameCamera.transform.position;
        zoomLastSamplePosition = zoomSetupPosition;
        zoomWaitDeadline = EditorApplication.timeSinceStartup + step.settleSeconds + ZoomSettleTimeoutSeconds;
    }

    static bool IsFollowUpStripStep()
    {
        return steps[stepIndex].kind == ViewKind.Strip && stepIndex > 0 && steps[stepIndex - 1].kind == ViewKind.Strip;
    }

    // Poses the camera for this view on its own tick; the ring-settle wait then runs against the final pose.
    static void PoseStepView(CaptureStep step)
    {
        currentZoomPath = null;
        if (IsZoomView(step.kind)) currentZoomPath = PoseZoomViewOrFallBack(step.kind);
        else if (step.kind == ViewKind.ZoomedIn) PoseCameraAsZoomedIn();
        else if (step.kind == ViewKind.RoadTopDown) PoseCameraForRoadTopDown();
        else if (step.kind >= ViewKind.RoadEdge) PoseCameraForSandboxView(step.kind);
    }

    static bool IsZoomView(ViewKind kind)
    {
        return kind == ViewKind.Near || kind == ViewKind.Default || kind == ViewKind.Far;
    }

    static void DisableCinemachineBrains()
    {
        foreach (Behaviour behaviour in gameCamera.GetComponents<Behaviour>())
        {
            if (behaviour != null && behaviour.enabled && behaviour.GetType().Name == "CinemachineBrain")
            {
                behaviour.enabled = false;
                disabledBrains.Add(behaviour);
            }
        }
    }

    // Returns "cinemachine" when the brain really moved the camera, else poses it by hand along the saved view axis.
    static string PoseZoomViewOrFallBack(ViewKind kind)
    {
        bool cameraMoved = (gameCamera.transform.position - zoomSetupPosition).magnitude > 0.05f;
        if (kind == ViewKind.Default && !manualZoomModeActive) return "cinemachine";
        if (kind != ViewKind.Default && cameraMoved && !manualZoomModeActive) return "cinemachine";
        manualZoomModeActive = true;
        float distanceMetres = kind == ViewKind.Near ? ManualNearDistanceMetres : kind == ViewKind.Far ? ManualFarDistanceMetres : ManualDefaultDistanceMetres;
        DisableCinemachineBrains();
        Vector3 viewAxis = savedRotation * Vector3.forward;
        gameCamera.transform.position = zoomLookTarget - viewAxis * distanceMetres;
        gameCamera.transform.rotation = savedRotation;
        gameCamera.fieldOfView = savedFieldOfView;
        return "manual";
    }

    static void CaptureCurrentStep(CaptureStep step)
    {
        string zoomPath = currentZoomPath;
        bool isPoseView = step.kind >= ViewKind.RoadEdge && step.kind != ViewKind.RoadTopDown;

        if (step.kind == ViewKind.Strip) stripCaptureTimes.Add(EditorApplication.timeSinceStartup);
        Texture2D frame = RenderFrame();
        Transform cameraTransform = gameCamera.transform;
        string viewLine = step.fileSuffix + ": pos=" + cameraTransform.position.ToString("F2") + " fov=" + gameCamera.fieldOfView.ToString("F1")
            + " euler=" + cameraTransform.eulerAngles.ToString("F1") + (zoomPath != null ? " path=" + zoomPath : "");
        doneReport.AppendLine(viewLine);
        if (carpetRenderer != null)
        {
            doneReport.AppendLine("  cards=" + carpetRenderer.TotalBuiltCardCount + " waited=" + lastRingSettleWaitedSeconds.ToString("F2")
                + " ring settled=" + (lastRingSettleSettled ? "yes" : "no"));
        }
        if (step.kind == ViewKind.RoadEdge)
        {
            doneReport.AppendLine("road edge brown fraction (middle third by height): " + MeasureBrownFractionInMiddleThird(frame).ToString("F4"));
        }

        if (step.kind == ViewKind.Default)
        {
            defaultViewPosition = cameraTransform.position;
            defaultViewForward = cameraTransform.forward;
        }

        if (step.kind == ViewKind.Strip)
        {
            int stripIndex = stepIndex - 4;
            int cropX = (RenderWidth - StripCropWidth) / 2;
            int cropY = (RenderHeight - StripCropHeight) / 2;
            Texture2D crop = CropTexture(frame, cropX, cropY, StripCropWidth, StripCropHeight);
            Texture2D thirdsCrop = CropTexture(frame, RenderWidth / 3, RenderHeight - RenderHeight / 3 - StripCropHeight, StripCropWidth, StripCropHeight);
            UnityEngine.Object.DestroyImmediate(frame);
            stripFrames[stripIndex] = crop;
            stripFramesThirds[stripIndex] = thirdsCrop;
            WritePng(crop, "P3_" + roundLabel + "_" + step.fileSuffix + ".png");
            WritePng(thirdsCrop, "P3_" + roundLabel + "_" + step.fileSuffix + "_thirds.png");
        }
        else if (step.kind == ViewKind.RoadTopDown)
        {
            roadTopDownFrame = frame;
            WritePng(frame, "P3_" + roundLabel + "_roadtopdown.png");
            roadTopDownBlockedFrame = BuildBlockedCellsFrameAndMeasure(frame);
            WritePng(roadTopDownBlockedFrame, "P3_" + roundLabel + "_roadtopdown_blocked.png");
        }
        else if (isPoseView)
        {
            poseFrames[stepIndex - PoseFirstStepIndex] = frame;
            WritePng(frame, "P3_" + roundLabel + "_" + step.fileSuffix + ".png");
        }
        else
        {
            viewFrames[stepIndex] = frame;
            WritePng(frame, "P3_" + roundLabel + "_" + step.fileSuffix + ".png");
        }
        framesCaptured++;
    }

    static Texture2D CropTexture(Texture2D source, int cropX, int cropY, int width, int height)
    {
        Texture2D crop = new Texture2D(width, height, TextureFormat.RGB24, false);
        crop.SetPixels32(ExtractRegion(source, cropX, cropY, width, height));
        crop.Apply();
        return crop;
    }

    static Color32[] ExtractRegion(Texture2D source, int cropX, int cropY, int width, int height)
    {
        Color[] region = source.GetPixels(cropX, cropY, width, height);
        Color32[] converted = new Color32[region.Length];
        for (int pixelIndex = 0; pixelIndex < region.Length; pixelIndex++) converted[pixelIndex] = region[pixelIndex];
        return converted;
    }

    static void PoseCameraAsZoomedIn()
    {
        Vector3 focusPoint;
        if (defaultViewForward.y < -0.01f) focusPoint = defaultViewPosition + defaultViewForward * (-defaultViewPosition.y / defaultViewForward.y);
        else focusPoint = defaultViewPosition + defaultViewForward * 16.5f;
        focusPoint.y += 0.5f;

        Vector3 flatForward = new Vector3(defaultViewForward.x, 0f, defaultViewForward.z);
        flatForward = flatForward.sqrMagnitude < 0.0001f ? Vector3.forward : flatForward.normalized;
        float pitchRadians = ZoomedInPitchDegrees * Mathf.Deg2Rad;
        Vector3 cameraPosition = focusPoint - flatForward * (ZoomedInDistanceMetres * Mathf.Cos(pitchRadians)) + Vector3.up * (ZoomedInDistanceMetres * Mathf.Sin(pitchRadians));

        DisableCinemachineBrains();
        gameCamera.transform.position = cameraPosition;
        gameCamera.transform.rotation = Quaternion.LookRotation(focusPoint - cameraPosition, Vector3.up);
        gameCamera.fieldOfView = ZoomedInFieldOfView;
    }

    // Mirrors GrassSandboxSceneBuilder.CreateRoad's centre line.
    static float RoadCentreLineZ(float worldX)
    {
        return -3f + 4f * Mathf.Sin(0.08f * worldX);
    }

    static bool IsBrownPixel(Color32 pixel)
    {
        bool nearWhite = pixel.r >= 235 && pixel.g >= 235 && pixel.b >= 235;
        bool magenta = pixel.r > 200 && pixel.b > 200 && pixel.g < 80;
        return !nearWhite && !magenta && pixel.r - pixel.g >= 10;
    }

    // Straight down, orthographic, 30 m wide. Euler(90,0,0) makes camera up = world +Z, so texture row 0 (bottom) is the smallest z.
    static void PoseCameraForRoadTopDown()
    {
        DisableCinemachineBrains();
        gameCamera.orthographic = true;
        gameCamera.orthographicSize = RoadTopDownWidthMetres * 0.5f * RenderHeight / RenderWidth;
        gameCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        gameCamera.transform.position = new Vector3(RoadEdgeTarget.x, RoadTopDownCameraHeightMetres, RoadEdgeTarget.z);
    }

    // Returns 0..255 layer byte for the 0.5 m cover cell under a world XZ, or -1 when the tile or its cover grid is missing.
    static int LookUpCoverLayerByte(Dictionary<Vector2Int, TerrainTileData> tilesByCoordinate, float worldX, float worldZ)
    {
        Vector2Int tileCoordinate = new Vector2Int(Mathf.RoundToInt(worldX / CoverTileMetres), Mathf.RoundToInt(worldZ / CoverTileMetres));
        TerrainTileData tileData;
        if (!tilesByCoordinate.TryGetValue(tileCoordinate, out tileData) || !tileData.HasGrassCoverGrid) return -1;
        float minCornerX = tileCoordinate.x * CoverTileMetres - CoverTileMetres * 0.5f;
        float minCornerZ = tileCoordinate.y * CoverTileMetres - CoverTileMetres * 0.5f;
        int column = Mathf.Clamp(Mathf.FloorToInt((worldX - minCornerX) / CoverCellMetres), 0, TerrainTileData.GrassCoverCellsPerSide - 1);
        int row = Mathf.Clamp(Mathf.FloorToInt((worldZ - minCornerZ) / CoverCellMetres), 0, TerrainTileData.GrassCoverCellsPerSide - 1);
        return tileData.grassCoverCells[(row * TerrainTileData.GrassCoverCellsPerSide + column) * TerrainTileData.GrassCoverBytesPerCell];
    }

    // World XZ per pixel is computed analytically from the ortho frame, no second render. Returns the red-tinted copy.
    static Texture2D BuildBlockedCellsFrameAndMeasure(Texture2D frame)
    {
        Color32[] untintedPixels = frame.GetPixels32();
        Color32[] tintedPixels = (Color32[])untintedPixels.Clone();
        int frameWidth = frame.width;
        int frameHeight = frame.height;
        float metresPerPixel = RoadTopDownWidthMetres / frameWidth;
        float heightMetres = metresPerPixel * frameHeight;
        float centreX = RoadEdgeTarget.x;
        float centreZ = RoadEdgeTarget.z;

        Dictionary<Vector2Int, TerrainTileData> tilesByCoordinate = new Dictionary<Vector2Int, TerrainTileData>();
        if (carpetRenderer != null && carpetRenderer.coverTileData != null)
        {
            foreach (TerrainTileData tileData in carpetRenderer.coverTileData)
            {
                if (tileData != null) tilesByCoordinate[tileData.coordinate] = tileData;
            }
        }
        if (tilesByCoordinate.Count == 0)
        {
            doneReport.AppendLine("road top-down: no cover tile data on the carpet renderer, blocked image is untinted, no measurement");
            Texture2D untintedCopy = new Texture2D(frameWidth, frameHeight, TextureFormat.RGB24, false);
            untintedCopy.SetPixels32(tintedPixels);
            untintedCopy.Apply();
            return untintedCopy;
        }

        int centreColumn = frameWidth / 2;
        int bandFirstColumn = centreColumn - RoadTopDownColumnBandHalfWidthPixels;
        int bandEndColumn = centreColumn + RoadTopDownColumnBandHalfWidthPixels;
        double brownZSum = 0; int brownRowCount = 0; float brownMinZ = float.MaxValue; float brownMaxZ = float.MinValue;
        double blockedZSum = 0; int blockedRowCount = 0; float blockedMinZ = float.MaxValue; float blockedMaxZ = float.MinValue;
        int missingCoverPixelCount = 0;

        for (int row = 0; row < frameHeight; row++)
        {
            float worldZ = centreZ + ((row + 0.5f) / frameHeight - 0.5f) * heightMetres;
            int brownPixelsInBand = 0;
            for (int column = 0; column < frameWidth; column++)
            {
                float worldX = centreX + ((column + 0.5f) / frameWidth - 0.5f) * RoadTopDownWidthMetres;
                int layerByte = LookUpCoverLayerByte(tilesByCoordinate, worldX, worldZ);
                if (layerByte < 0) missingCoverPixelCount++;
                bool blocked = layerByte == TerrainTileData.GrassCoverNoLayer;
                int pixelIndex = row * frameWidth + column;
                if (blocked)
                {
                    Color32 original = untintedPixels[pixelIndex];
                    tintedPixels[pixelIndex] = new Color32((byte)((original.r + 255) / 2), (byte)(original.g / 2), (byte)(original.b / 2), 255);
                }
                if (column >= bandFirstColumn && column < bandEndColumn && IsBrownPixel(untintedPixels[pixelIndex])) brownPixelsInBand++;
                if (column == centreColumn && blocked)
                {
                    blockedZSum += worldZ; blockedRowCount++;
                    blockedMinZ = Mathf.Min(blockedMinZ, worldZ); blockedMaxZ = Mathf.Max(blockedMaxZ, worldZ);
                }
            }
            if (brownPixelsInBand * 2 > bandEndColumn - bandFirstColumn)
            {
                brownZSum += worldZ; brownRowCount++;
                brownMinZ = Mathf.Min(brownMinZ, worldZ); brownMaxZ = Mathf.Max(brownMaxZ, worldZ);
            }
        }

        doneReport.AppendLine("road top-down: centre x=" + centreX.ToString("F2") + " z=" + centreZ.ToString("F2") + " metres/pixel=" + metresPerPixel.ToString("F5")
            + " ortho width=" + RoadTopDownWidthMetres.ToString("F1") + " m; world XZ computed analytically (up = +z, row 0 = smallest z)");
        if (missingCoverPixelCount > 0)
        {
            doneReport.AppendLine("road top-down: " + missingCoverPixelCount + " pixels had no cover tile/grid (frame may cross a tile boundary or tile unbaked)");
        }
        if (brownRowCount > 0 && blockedRowCount > 0)
        {
            double brownCentroidZ = brownZSum / brownRowCount;
            double blockedCentroidZ = blockedZSum / blockedRowCount;
            doneReport.AppendLine("road top-down centre column (x " + (centreX - RoadTopDownColumnBandHalfWidthPixels * metresPerPixel).ToString("F2") + ".."
                + (centreX + RoadTopDownColumnBandHalfWidthPixels * metresPerPixel).ToString("F2") + "): brown centroid z=" + brownCentroidZ.ToString("F3")
                + " blocked centroid z=" + blockedCentroidZ.ToString("F3") + " difference (brown minus blocked)=" + (brownCentroidZ - blockedCentroidZ).ToString("F3") + " m");
            doneReport.AppendLine("  brown band z " + brownMinZ.ToString("F3") + ".." + brownMaxZ.ToString("F3") + " (" + brownRowCount + " rows)"
                + "; blocked band z " + blockedMinZ.ToString("F3") + ".." + blockedMaxZ.ToString("F3") + " (" + blockedRowCount + " rows)");
        }
        else
        {
            doneReport.AppendLine("road top-down centre column: brownRows=" + brownRowCount + " blockedRows=" + blockedRowCount + ", no centroid difference possible");
        }

        Texture2D tintedTexture = new Texture2D(frameWidth, frameHeight, TextureFormat.RGB24, false);
        tintedTexture.SetPixels32(tintedPixels);
        tintedTexture.Apply();
        return tintedTexture;
    }

    static float MeasureBrownFractionInMiddleThird(Texture2D frame)
    {
        Color32[] framePixels = frame.GetPixels32();
        int frameWidth = frame.width;
        int firstRow = frame.height / 3;
        int endRow = frame.height * 2 / 3;
        int brownPixelCount = 0;
        int countedPixelCount = 0;
        for (int row = firstRow; row < endRow; row++)
        {
            for (int column = 0; column < frameWidth; column++)
            {
                Color32 pixel = framePixels[row * frameWidth + column];
                countedPixelCount++;
                bool nearWhite = pixel.r >= 235 && pixel.g >= 235 && pixel.b >= 235;
                bool magenta = pixel.r > 200 && pixel.b > 200 && pixel.g < 80;
                if (!nearWhite && !magenta && pixel.r - pixel.g >= 10) brownPixelCount++;
            }
        }
        return countedPixelCount > 0 ? brownPixelCount / (float)countedPixelCount : 0f;
    }

    static void PoseCameraForSandboxView(ViewKind kind)
    {
        Vector3 flatForward = new Vector3(defaultViewForward.x, 0f, defaultViewForward.z);
        flatForward = flatForward.sqrMagnitude < 0.0001f ? Vector3.forward : flatForward.normalized;
        float yawDegrees = Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg;
        Vector3 lookTarget = zoomLookTarget;
        float pitchDegrees = PosePitchDegrees;
        float distanceMetres = PoseDistanceMetres;
        switch (kind)
        {
            // Yaw 0 looks along +Z so the road (tangent roughly +X) runs left-right across the frame.
            case ViewKind.RoadEdge: lookTarget = RoadEdgeTarget; yawDegrees = 0f; break;
            case ViewKind.PlateauRim: lookTarget = PlateauRimTarget; yawDegrees = 0f; break;
            case ViewKind.WheatEdge: lookTarget = WheatEdgeTarget; break;
            // Yaw 0 looks +Z from the south, the low side, so the ramp rises away from the camera.
            case ViewKind.Ramp: lookTarget = RampTarget; yawDegrees = 0f; break;
            case ViewKind.PlateauTop: lookTarget = PlateauTopTarget; yawDegrees = 0f; break;
            case ViewKind.Vehicle:
                // No follow-camera pitch is authored in code, so the default view's own pitch stands in for it.
                pitchDegrees = defaultViewForward.y < -0.01f ? Mathf.Asin(-defaultViewForward.y) * Mathf.Rad2Deg : PosePitchDegrees;
                distanceMetres = VehicleDistanceMetres;
                break;
        }
        Quaternion rotation = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
        DisableCinemachineBrains();
        gameCamera.transform.rotation = rotation;
        gameCamera.transform.position = lookTarget - rotation * Vector3.forward * distanceMetres;
        gameCamera.fieldOfView = PoseFieldOfView;
    }

    static void RestoreBrains()
    {
        if (disabledBrains == null) return;
        foreach (Behaviour brain in disabledBrains)
        {
            if (brain != null) brain.enabled = true;
        }
        disabledBrains.Clear();
    }

    static Texture2D RenderFrame()
    {
        RenderTexture previousActive = RenderTexture.active;
        gameCamera.targetTexture = captureTexture;
        gameCamera.aspect = RenderWidth / (float)RenderHeight;
        try
        {
            gameCamera.Render();
            RenderTexture.active = captureTexture;
            Texture2D frame = new Texture2D(RenderWidth, RenderHeight, TextureFormat.RGB24, false);
            frame.ReadPixels(new Rect(0, 0, RenderWidth, RenderHeight), 0, 0);
            frame.Apply();
            return frame;
        }
        finally
        {
            RenderTexture.active = previousActive;
            gameCamera.targetTexture = savedTargetTexture;
            gameCamera.ResetAspect();
        }
    }

    static void WritePng(Texture2D texture, string fileName)
    {
        File.WriteAllBytes(Path.Combine(outputFolder, fileName), texture.EncodeToPNG());
    }

    // endNote is null for a normal finish; otherwise the sequence is ending early and the sheet holds only the frames captured so far.
    static void Finish(string endNote)
    {
        string sheetPath = Path.Combine(outputFolder, "P3_" + roundLabel + "_sheet.png");
        try
        {
            BuildContactSheet(sheetPath);
            AppendGlobalsToReport();
            AppendMotionNumbers("strip centre crop", stripFrames);
            AppendMotionNumbers("strip thirds crop", stripFramesThirds);
            WriteThirdsStripPng();
            StringBuilder gapLine = new StringBuilder("strip real-time gaps (s, target " + StripIntervalSeconds.ToString("F3") + "):");
            for (int captureIndex = 1; captureIndex < stripCaptureTimes.Count; captureIndex++)
            {
                gapLine.Append(" ").Append((stripCaptureTimes[captureIndex] - stripCaptureTimes[captureIndex - 1]).ToString("F3"));
            }
            doneReport.AppendLine(gapLine.ToString());
            doneReport.Insert(0, (endNote != null ? "ENDED EARLY: " + endNote + "\n" : "") + "frames captured: " + framesCaptured + "\nsheet: " + sheetPath + "\n");
            File.WriteAllText(Path.Combine(outputFolder, "P3_" + roundLabel + "_done.txt"), doneReport.ToString());
            Debug.Log("GrassLookCapture: done, " + sheetPath);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Abort("exception while building sheet: " + exception.Message);
            return;
        }
        Cleanup();
    }

    static void Abort(string reason)
    {
        Debug.LogWarning("GrassLookCapture: aborted, " + reason);
        try
        {
            if (outputFolder != null && doneReport != null)
            {
                doneReport.Insert(0, "ABORTED: " + reason + "\nframes captured: " + framesCaptured + "\n");
                File.WriteAllText(Path.Combine(outputFolder, "P3_" + roundLabel + "_done.txt"), doneReport.ToString());
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        Cleanup();
    }

    static void Cleanup()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        isRunning = false;
        RestoreBrains();
        if (gameCamera != null)
        {
            gameCamera.targetTexture = savedTargetTexture;
            gameCamera.ResetAspect();
            gameCamera.transform.position = savedPosition;
            gameCamera.transform.rotation = savedRotation;
            gameCamera.fieldOfView = savedFieldOfView;
            gameCamera.orthographic = savedOrthographic;
            gameCamera.orthographicSize = savedOrthographicSize;
        }
        if (roadTopDownFrame != null) UnityEngine.Object.DestroyImmediate(roadTopDownFrame);
        if (roadTopDownBlockedFrame != null) UnityEngine.Object.DestroyImmediate(roadTopDownBlockedFrame);
        roadTopDownFrame = null;
        roadTopDownBlockedFrame = null;
        if (zoomController != null) zoomController.SetOffsetInstant(savedZoomCurrentOffset);
        if (captureTexture != null) UnityEngine.Object.DestroyImmediate(captureTexture);
        captureTexture = null;
        DestroyAll(viewFrames);
        DestroyAll(stripFrames);
        DestroyAll(stripFramesThirds);
        stripFramesThirds = null;
        viewFrames = null;
        stripFrames = null;
    }

    static void DestroyAll(Texture2D[] textures)
    {
        if (textures == null) return;
        foreach (Texture2D texture in textures)
        {
            if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    // Mean absolute per-channel difference (0-255) between consecutive frames; 0 means nothing moved.
    static void AppendMotionNumbers(string stripName, Texture2D[] frames)
    {
        StringBuilder line = new StringBuilder("motion " + stripName + " (mean abs diff 0-255):");
        for (int frameIndex = 1; frameIndex < frames.Length; frameIndex++)
        {
            if (frames[frameIndex - 1] == null || frames[frameIndex] == null) continue;
            Color32[] previousPixels = frames[frameIndex - 1].GetPixels32();
            Color32[] currentPixels = frames[frameIndex].GetPixels32();
            double totalDifference = 0.0;
            for (int pixelIndex = 0; pixelIndex < currentPixels.Length; pixelIndex++)
            {
                totalDifference += Mathf.Abs(currentPixels[pixelIndex].r - previousPixels[pixelIndex].r)
                    + Mathf.Abs(currentPixels[pixelIndex].g - previousPixels[pixelIndex].g)
                    + Mathf.Abs(currentPixels[pixelIndex].b - previousPixels[pixelIndex].b);
            }
            line.Append(" ").Append((totalDifference / (currentPixels.Length * 3.0)).ToString("F4"));
        }
        doneReport.AppendLine(line.ToString());
    }

    static void WriteThirdsStripPng()
    {
        int stripWidth = StripCropWidth * StripFrameCount;
        Color32[] stripPixels = new Color32[stripWidth * StripCropHeight];
        for (int frameIndex = 0; frameIndex < StripFrameCount; frameIndex++)
        {
            if (stripFramesThirds[frameIndex] == null) continue;
            Color32[] framePixels = stripFramesThirds[frameIndex].GetPixels32();
            for (int pixelY = 0; pixelY < StripCropHeight; pixelY++)
            {
                Array.Copy(framePixels, pixelY * StripCropWidth, stripPixels, pixelY * stripWidth + frameIndex * StripCropWidth, StripCropWidth);
            }
        }
        Texture2D stripTexture = new Texture2D(stripWidth, StripCropHeight, TextureFormat.RGB24, false);
        stripTexture.SetPixels32(stripPixels);
        stripTexture.Apply();
        WritePng(stripTexture, "P3_" + roundLabel + "_strip_thirds_all.png");
        UnityEngine.Object.DestroyImmediate(stripTexture);
    }

    static void AppendGlobalsToReport()
    {
        doneReport.AppendLine("_StitchWind: " + Shader.GetGlobalVector("_StitchWind").ToString("F3"));
        doneReport.AppendLine("_StitchWindNoise: " + Shader.GetGlobalVector("_StitchWindNoise").ToString("F3"));
        string[] toneNames = { "_StitchPlantToneDark", "_StitchPlantToneBase", "_StitchPlantToneLight", "_StitchPlantTonePatch", "_StitchPlantGroundTone" };
        foreach (string toneName in toneNames)
        {
            Vector4[] values = Shader.GetGlobalVectorArray(toneName);
            StringBuilder line = new StringBuilder(toneName + ":");
            if (values != null)
            {
                foreach (Vector4 value in values) line.Append(" ").Append(value.ToString("F3"));
            }
            doneReport.AppendLine(line.ToString());
        }
        doneReport.AppendLine("grass cards built: " + (carpetRenderer != null ? carpetRenderer.TotalBuiltCardCount.ToString() : "no GrassCarpetRenderer"));
        if (carpetRenderer != null)
        {
            doneReport.AppendLine("grass ring: activeChunks=" + carpetRenderer.ActiveChunkCount + " wantedChunks=" + carpetRenderer.WantedChunkCount
                + " maxRingChunkCount=" + TerrainPlatformProfile.Active.maxGrassRingChunkCount);
        }
    }

    static void BuildContactSheet(string sheetPath)
    {
        int sheetWidth = SheetCellWidth * SheetColumns;
        int sheetHeight = SheetCellHeight * SheetRows;
        Color32[] sheetPixels = new Color32[sheetWidth * sheetHeight];
        Color32 backgroundColour = new Color32(24, 24, 28, 255);
        for (int pixelIndex = 0; pixelIndex < sheetPixels.Length; pixelIndex++) sheetPixels[pixelIndex] = backgroundColour;

        Texture2D referenceTexture = LoadReferenceTexture();
        if (referenceTexture != null) DrawCell(sheetPixels, sheetWidth, 0, 0, referenceTexture, "REFERENCE");
        DrawCell(sheetPixels, sheetWidth, 1, 0, viewFrames[1], "DEFAULT");
        if (viewFrames[1] != null)
        {
            Texture2D enlargedCrop = CropTexture(viewFrames[1], (RenderWidth - EnlargedCropWidth) / 2, (RenderHeight - EnlargedCropHeight) / 2, EnlargedCropWidth, EnlargedCropHeight);
            DrawCell(sheetPixels, sheetWidth, 2, 0, enlargedCrop, "DEFAULT CENTRE CROP 3X");
            UnityEngine.Object.DestroyImmediate(enlargedCrop);
        }
        DrawCell(sheetPixels, sheetWidth, 0, 1, viewFrames[0], "NEAR");
        DrawCell(sheetPixels, sheetWidth, 1, 1, viewFrames[2], "FAR");
        DrawCell(sheetPixels, sheetWidth, 2, 1, viewFrames[3], "ZOOMED IN");
        for (int stripIndex = 0; stripIndex < StripFrameCount; stripIndex++)
        {
            DrawCell(sheetPixels, sheetWidth, stripIndex % SheetColumns, 2 + stripIndex / SheetColumns, stripFrames[stripIndex], "STRIP " + stripIndex + " CENTRE CROP");
        }
        string[] poseLabels = { "ROAD EDGE", "PLATEAU RIM", "WHEAT EDGE", "VEHICLE", "RAMP", "PLATEAU TOP" };
        for (int poseIndex = 0; poseIndex < PoseViewCount; poseIndex++)
        {
            DrawCell(sheetPixels, sheetWidth, poseIndex % SheetColumns, 4 + poseIndex / SheetColumns, poseFrames[poseIndex], poseLabels[poseIndex]);
        }
        DrawCell(sheetPixels, sheetWidth, 1, 6, roadTopDownFrame, "ROAD TOP-DOWN");
        DrawCell(sheetPixels, sheetWidth, 2, 6, roadTopDownBlockedFrame, "ROAD TOP-DOWN + BLOCKED CELLS");
        if (referenceTexture != null) UnityEngine.Object.DestroyImmediate(referenceTexture);

        Texture2D sheet = new Texture2D(sheetWidth, sheetHeight, TextureFormat.RGB24, false);
        sheet.SetPixels32(sheetPixels);
        sheet.Apply();
        File.WriteAllBytes(sheetPath, sheet.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(sheet);
    }

    static Texture2D LoadReferenceTexture()
    {
        string absolutePath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ReferenceImagePath));
        if (!File.Exists(absolutePath))
        {
            doneReport.AppendLine("reference image missing: " + absolutePath);
            return null;
        }
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(absolutePath)))
        {
            UnityEngine.Object.DestroyImmediate(texture);
            return null;
        }
        return texture;
    }

    // Row 0 is the TOP row of the sheet; Texture2D pixel rows run bottom-up so the row is flipped here.
    static void DrawCell(Color32[] sheetPixels, int sheetWidth, int column, int topRow, Texture2D source, string label)
    {
        if (source == null) return;
        int cellLeft = column * SheetCellWidth;
        int cellBottom = (SheetRows - 1 - topRow) * SheetCellHeight;
        float sourceAspect = source.width / (float)source.height;
        float cellAspect = SheetCellWidth / (float)SheetCellHeight;
        int drawWidth = sourceAspect > cellAspect ? SheetCellWidth : Mathf.RoundToInt(SheetCellHeight * sourceAspect);
        int drawHeight = sourceAspect > cellAspect ? Mathf.RoundToInt(SheetCellWidth / sourceAspect) : SheetCellHeight;
        int offsetX = (SheetCellWidth - drawWidth) / 2;
        int offsetY = (SheetCellHeight - drawHeight) / 2;

        for (int pixelY = 0; pixelY < drawHeight; pixelY++)
        {
            float sampleV = (pixelY + 0.5f) / drawHeight;
            int rowStart = (cellBottom + offsetY + pixelY) * sheetWidth + cellLeft + offsetX;
            for (int pixelX = 0; pixelX < drawWidth; pixelX++)
            {
                sheetPixels[rowStart + pixelX] = source.GetPixelBilinear((pixelX + 0.5f) / drawWidth, sampleV);
            }
        }
        DrawLabel(sheetPixels, sheetWidth, cellLeft + 6, cellBottom + SheetCellHeight - 24, label);
    }

    const string GlyphCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_.:/ ";
    static readonly string[] GlyphRowsHex =
    {
        "0E11111F111111",
        "1E11111E11111E",
        "0E11101010110E",
        "1E11111111111E",
        "1F10101E10101F",
        "1F10101E101010",
        "0E11101711110F",
        "1111111F111111",
        "0E04040404040E",
        "0702020202120C",
        "11121418141211",
        "1010101010101F",
        "111B1515111111",
        "11111915131111",
        "0E11111111110E",
        "1E11111E101010",
        "0E11111115120D",
        "1E11111E141211",
        "0F10100E01011E",
        "1F040404040404",
        "1111111111110E",
        "11111111110A04",
        "1111111515150A",
        "11110A040A1111",
        "11110A04040404",
        "1F01020408101F",
        "0E11131519110E",
        "040C040404040E",
        "0E11010204081F",
        "1F02040201110E",
        "02060A121F0202",
        "1F101E0101110E",
        "0608101E11110E",
        "1F010204080808",
        "0E11110E11110E",
        "0E11110F01020C",
        "0000001F000000",
        "0000000000001F",
        "00000000000C0C",
        "000C0C000C0C00",
        "01010204081010",
        "00000000000000",
    };

    static void DrawLabel(Color32[] sheetPixels, int sheetWidth, int leftPixel, int bottomPixel, string text)
    {
        const int glyphScale = 2;
        const int glyphAdvance = 6 * glyphScale;
        string upperText = text.ToUpperInvariant();
        int backingWidth = upperText.Length * glyphAdvance + 4;
        FillRectangle(sheetPixels, sheetWidth, leftPixel - 2, bottomPixel - 2, backingWidth, 7 * glyphScale + 4, new Color32(0, 0, 0, 255));
        for (int characterIndex = 0; characterIndex < upperText.Length; characterIndex++)
        {
            int glyphIndex = GlyphCharacters.IndexOf(upperText[characterIndex]);
            if (glyphIndex < 0) continue;
            string rowsHex = GlyphRowsHex[glyphIndex];
            for (int glyphRow = 0; glyphRow < 7; glyphRow++)
            {
                int rowBits = Convert.ToInt32(rowsHex.Substring(glyphRow * 2, 2), 16);
                for (int glyphColumn = 0; glyphColumn < 5; glyphColumn++)
                {
                    if ((rowBits & (1 << (4 - glyphColumn))) == 0) continue;
                    FillRectangle(sheetPixels, sheetWidth,
                        leftPixel + characterIndex * glyphAdvance + glyphColumn * glyphScale,
                        bottomPixel + (6 - glyphRow) * glyphScale,
                        glyphScale, glyphScale, new Color32(255, 255, 255, 255));
                }
            }
        }
    }

    static void FillRectangle(Color32[] sheetPixels, int sheetWidth, int left, int bottom, int width, int height, Color32 colour)
    {
        int sheetHeight = sheetPixels.Length / sheetWidth;
        for (int pixelY = Mathf.Max(0, bottom); pixelY < Mathf.Min(sheetHeight, bottom + height); pixelY++)
        {
            for (int pixelX = Mathf.Max(0, left); pixelX < Mathf.Min(sheetWidth, left + width); pixelX++)
            {
                sheetPixels[pixelY * sheetWidth + pixelX] = colour;
            }
        }
    }
}
