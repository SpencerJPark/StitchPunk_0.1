using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// P5 budget probe: carpet cost per platform tier with 500 moving trample stamps. Same lifecycle as BeginTrample.
public static partial class GrassLookCapture
{
    enum BudgetPhase { InitialZoom, Settle, Measure, Overdraw }

    const int BudgetStampCount = 500;
    const int BudgetMeasureFrames = 120;
    const float BudgetMinimumSettleSeconds = 1f;
    const float BudgetSettleCapSeconds = 20f;
    const float BudgetSettleUnchangedSeconds = 1f;
    const float BudgetInitialZoomSeconds = 1.5f;
    const double BudgetRunHardSeconds = 420.0;
    const float BudgetStampRadiusMetres = 0.6f;
    const float BudgetStampRingMetres = 14f;

    static readonly TerrainPlatformTier[] BudgetTiers = { TerrainPlatformTier.PC, TerrainPlatformTier.SteamDeck, TerrainPlatformTier.Switch };
    static readonly string[] BudgetTierNames = { "PC", "Deck", "Switch" };

    static BudgetPhase budgetPhase;
    static int budgetStepIndex;
    static double budgetRunDeadline;
    static double budgetPhaseStart;
    static double budgetSettleLastChangeTime;
    static int budgetSettleLastCardCount;
    static double budgetSettleCapDeadline;
    static int budgetLastFrameCount;
    static float budgetPhaseTimeSeconds;
    static Vector3 budgetFocus;
    static string budgetProfileSnapshot;
    static TerrainPlatformProfile budgetProfile;
    static bool budgetSavedForceOff;
    static bool budgetSavedOverdraw;
    static List<float> budgetFrameMillis;
    static List<float> budgetGpuMillis;
    static List<float> budgetCpuMillis;
    static StringBuilder budgetReport;
    static List<string> budgetResultLines;
    static float[] budgetMeanMillis;
    static int budgetCardsAtStepStart;
    static int budgetChunksAtStepStart;
    static float budgetSettleWaitedSeconds;
    static bool budgetSettleHitCap;
    static string budgetOverdrawFileName;
    static int budgetOverdrawFrameWait;

    public static string BeginBudget(string label)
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
        trampleRenderer = UnityEngine.Object.FindFirstObjectByType<GrassTrampleFieldRenderer>();
        carpetRenderer = UnityEngine.Object.FindFirstObjectByType<GrassCarpetRenderer>();
        roundLabel = label;
        outputFolder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "GrassWeather"));
        Directory.CreateDirectory(outputFolder);
        string reportPath = Path.Combine(outputFolder, "P5_" + label + "_budget.txt");
        if (zoomController == null || gameCamera == null || carpetRenderer == null || trampleRenderer == null)
        {
            string message = "FAILED: need CameraZoomController, Camera, GrassCarpetRenderer and GrassTrampleFieldRenderer in the loaded scenes";
            Debug.LogError("GrassLookCapture: " + message);
            File.WriteAllText(Path.Combine(outputFolder, "P5_" + label + "_budget_done.txt"), message + "\n");
            return "ERROR: missing scene objects";
        }

        budgetProfile = TerrainPlatformProfile.Active;
        budgetProfileSnapshot = JsonUtility.ToJson(budgetProfile);
        budgetSavedForceOff = carpetRenderer.forceOff;
        budgetSavedOverdraw = carpetRenderer.overdrawDebug;
        budgetReport = new StringBuilder();
        budgetResultLines = new List<string>();
        budgetMeanMillis = new float[BudgetTiers.Length * 2];
        budgetFrameMillis = new List<float>();
        budgetGpuMillis = new List<float>();
        budgetCpuMillis = new List<float>();
        budgetStepIndex = 0;
        budgetLastFrameCount = -1;
        budgetPhaseTimeSeconds = 0f;

        savedPosition = gameCamera.transform.position;
        savedRotation = gameCamera.transform.rotation;
        savedFieldOfView = gameCamera.fieldOfView;
        savedOrthographic = gameCamera.orthographic;
        savedOrthographicSize = gameCamera.orthographicSize;
        savedTargetTexture = gameCamera.targetTexture;
        savedZoomCurrentOffset = ZoomCurrentOffsetField != null ? (float)ZoomCurrentOffsetField.GetValue(zoomController) : DefaultZoomOffset;
        disabledBrains = new List<Behaviour>();
        framesCaptured = 0;
        captureTexture = new RenderTexture(RenderWidth, RenderHeight, 24, RenderTextureFormat.ARGB32);

        zoomController.SetOffsetInstant(FarZoomOffset);
        budgetPhase = BudgetPhase.InitialZoom;
        budgetPhaseStart = EditorApplication.timeSinceStartup;
        budgetRunDeadline = budgetPhaseStart + BudgetRunHardSeconds;
        isRunning = true;
        EditorApplication.update += OnBudgetUpdate;
        EditorApplication.playModeStateChanged += OnBudgetPlayModeStateChanged;
        return reportPath;
    }

    static void OnBudgetPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) AbortBudget("play mode exited mid-run");
    }

    static void OnBudgetUpdate()
    {
        if (!isRunning) return;
        if (!Application.isPlaying || gameCamera == null || carpetRenderer == null || trampleRenderer == null)
        {
            AbortBudget("play mode, camera or renderers went away");
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        if (now > budgetRunDeadline)
        {
            budgetReport.AppendLine("TIMEOUT whole run at step " + budgetStepIndex);
            FinishBudget("whole run timed out");
            return;
        }
        try
        {
            switch (budgetPhase)
            {
                case BudgetPhase.InitialZoom:
                    if (now - budgetPhaseStart < BudgetInitialZoomSeconds) return;
                    BudgetPickFocus();
                    BudgetBeginStep(now);
                    return;
                case BudgetPhase.Settle:
                    BudgetUpdateSettle(now);
                    return;
                case BudgetPhase.Measure:
                    BudgetUpdateMeasure(now);
                    return;
                case BudgetPhase.Overdraw:
                    BudgetUpdateOverdraw(now);
                    return;
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            budgetReport.AppendLine("EXCEPTION at step " + budgetStepIndex + ": " + exception);
            FinishBudget("exception: " + exception.Message);
        }
    }

    static void BudgetPickFocus()
    {
        Vector3 cameraPosition = gameCamera.transform.position;
        Vector3 cameraForward = gameCamera.transform.forward;
        Vector3 groundPoint = cameraForward.y < -0.01f
            ? cameraPosition + cameraForward * (-cameraPosition.y / cameraForward.y)
            : cameraPosition + cameraForward * 16.5f;
        budgetFocus = new Vector3(groundPoint.x, 0f, groundPoint.z);
    }

    static void BudgetBeginStep(double now)
    {
        int tierIndex = budgetStepIndex / 2;
        bool carpetOn = budgetStepIndex % 2 == 0;
        if (carpetOn) BudgetForceTier(BudgetTiers[tierIndex]);
        carpetRenderer.forceOff = !carpetOn;
        carpetRenderer.RefreshSettingsNow();
        budgetPhase = BudgetPhase.Settle;
        budgetPhaseStart = now;
        budgetSettleLastChangeTime = now;
        budgetSettleLastCardCount = carpetRenderer.TotalBuiltCardCount;
        budgetSettleCapDeadline = now + BudgetSettleCapSeconds;
    }

    static void BudgetForceTier(TerrainPlatformTier tier)
    {
        TerrainPlatformProfile preset = TerrainPlatformProfile.CreatePreset(tier);
        try
        {
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(preset), budgetProfile);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(preset);
        }
    }

    static void BudgetUpdateSettle(double now)
    {
        BudgetDriveStamps();
        int cardCount = carpetRenderer.TotalBuiltCardCount;
        if (cardCount != budgetSettleLastCardCount)
        {
            budgetSettleLastCardCount = cardCount;
            budgetSettleLastChangeTime = now;
        }
        bool minimumElapsed = now - budgetPhaseStart >= BudgetMinimumSettleSeconds;
        bool unchangedLongEnough = now - budgetSettleLastChangeTime >= BudgetSettleUnchangedSeconds;
        budgetSettleHitCap = now >= budgetSettleCapDeadline;
        if (!budgetSettleHitCap && !(minimumElapsed && unchangedLongEnough)) return;
        budgetSettleWaitedSeconds = (float)(now - budgetPhaseStart);
        budgetCardsAtStepStart = cardCount;
        budgetChunksAtStepStart = carpetRenderer.ActiveChunkCount;
        budgetFrameMillis.Clear();
        budgetGpuMillis.Clear();
        budgetCpuMillis.Clear();
        budgetLastFrameCount = -1;
        budgetPhase = BudgetPhase.Measure;
    }

    static void BudgetDriveStamps()
    {
        budgetPhaseTimeSeconds += Time.unscaledDeltaTime;
        for (int stampIndex = 0; stampIndex < BudgetStampCount; stampIndex++)
        {
            float stampFraction = stampIndex / (float)BudgetStampCount;
            float ringRadius = BudgetStampRingMetres * (0.15f + 0.85f * Mathf.Sqrt(stampFraction));
            float angularSpeed = (stampIndex % 2 == 0 ? 0.35f : -0.25f) / Mathf.Max(1f, ringRadius * 0.2f);
            float angle = stampFraction * 137.5f * Mathf.Deg2Rad * 10f + budgetPhaseTimeSeconds * angularSpeed;
            Vector3 position = budgetFocus + new Vector3(Mathf.Cos(angle) * ringRadius, 0f, Mathf.Sin(angle) * ringRadius);
            Vector2 direction = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
            trampleRenderer.DebugStamp(position, direction, BudgetStampRadiusMetres);
        }
    }

    static void BudgetUpdateMeasure(double now)
    {
        BudgetDriveStamps();
        if (Time.frameCount == budgetLastFrameCount) return;
        budgetLastFrameCount = Time.frameCount;
        budgetFrameMillis.Add(Time.unscaledDeltaTime * 1000f);
        FrameTimingManager.CaptureFrameTimings();
        FrameTiming[] timings = new FrameTiming[1];
        if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
        {
            if (timings[0].gpuFrameTime > 0.0) budgetGpuMillis.Add((float)timings[0].gpuFrameTime);
            if (timings[0].cpuFrameTime > 0.0) budgetCpuMillis.Add((float)timings[0].cpuFrameTime);
        }
        if (budgetFrameMillis.Count < BudgetMeasureFrames) return;

        int tierIndex = budgetStepIndex / 2;
        bool carpetOn = budgetStepIndex % 2 == 0;
        float mean = BudgetMean(budgetFrameMillis);
        budgetMeanMillis[budgetStepIndex] = mean;
        string timingNote = budgetGpuMillis.Count > 0 ? " FrameTimingManager gpu mean " + BudgetMean(budgetGpuMillis).ToString("F2") + " ms, cpu mean " + BudgetMean(budgetCpuMillis).ToString("F2") + " ms" : " FrameTimingManager returned no data";
        budgetResultLines.Add(BudgetTierNames[tierIndex] + " carpet " + (carpetOn ? "ON " : "OFF") + ": mean " + mean.ToString("F2") + " ms, p95 " + BudgetPercentile95(budgetFrameMillis).ToString("F2")
            + " ms, cards " + budgetCardsAtStepStart + ", chunks " + budgetChunksAtStepStart + ", settle " + budgetSettleWaitedSeconds.ToString("F1") + " s" + (budgetSettleHitCap ? " (CAP HIT)" : "") + "," + timingNote);
        if (!carpetOn)
            budgetResultLines.Add(BudgetTierNames[tierIndex] + " carpet cost (on mean - off mean): " + (budgetMeanMillis[budgetStepIndex - 1] - mean).ToString("F2") + " ms");

        budgetStepIndex++;
        if (budgetStepIndex < BudgetTiers.Length * 2)
        {
            BudgetBeginStep(now);
            return;
        }
        carpetRenderer.forceOff = false;
        carpetRenderer.overdrawDebug = true;
        carpetRenderer.RefreshSettingsNow();
        budgetOverdrawFileName = "P5_" + roundLabel + "_overdraw.png";
        budgetPhase = BudgetPhase.Overdraw;
        budgetPhaseStart = now;
        budgetOverdrawFrameWait = 0;
    }

    static void BudgetUpdateOverdraw(double now)
    {
        if (now - budgetPhaseStart < BudgetMinimumSettleSeconds) return;
        // One extra tick so the overdraw material state has been drawn before the frame is rendered.
        if (budgetOverdrawFrameWait++ < 1) return;
        Texture2D frame = RenderFrame();
        try
        {
            WritePng(frame, budgetOverdrawFileName);
            framesCaptured++;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(frame);
        }
        FinishBudget(null);
    }

    static float BudgetMean(List<float> values)
    {
        if (values.Count == 0) return 0f;
        float sum = 0f;
        foreach (float value in values) sum += value;
        return sum / values.Count;
    }

    static float BudgetPercentile95(List<float> values)
    {
        if (values.Count == 0) return 0f;
        List<float> sorted = new List<float>(values);
        sorted.Sort();
        int index = Mathf.Min(sorted.Count - 1, Mathf.CeilToInt(sorted.Count * 0.95f) - 1);
        return sorted[Mathf.Max(0, index)];
    }

    static void FinishBudget(string endNote)
    {
        try
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("DEVELOPMENT-MACHINE numbers at Switch-tier settings (density 3, fade 60 m), Editor play mode; NOT a Switch device result.");
            text.AppendLine("spec threshold: carpet cost > 2 ms on the dev machine at Switch tier means lower density first");
            text.AppendLine("metric: Time.unscaledDeltaTime per Editor update frame (includes Editor overhead), " + BudgetMeasureFrames + " frames per row; FrameTimingManager shown per row when it returned data");
            text.AppendLine("trample stamps queued per frame: " + BudgetStampCount + " (renderer capacity is 4096, so all fit)");
            if (endNote != null) text.AppendLine("ENDED EARLY: " + endNote);
            foreach (string line in budgetResultLines) text.AppendLine(line);
            text.Append(budgetReport);
            text.AppendLine("overdraw view: " + Path.Combine(outputFolder, budgetOverdrawFileName ?? "(not rendered)"));
            File.WriteAllText(Path.Combine(outputFolder, "P5_" + roundLabel + "_budget.txt"), text.ToString());
            Debug.Log("GrassLookCapture: budget done, " + outputFolder);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        BudgetCleanup(endNote == null ? "OK" : "ENDED EARLY: " + endNote);
    }

    static void AbortBudget(string reason)
    {
        Debug.LogWarning("GrassLookCapture: budget aborted, " + reason);
        BudgetCleanup("ABORTED: " + reason);
    }

    // Restores the platform profile, carpet flags and camera first; the done file is written last.
    static void BudgetCleanup(string doneText)
    {
        EditorApplication.update -= OnBudgetUpdate;
        EditorApplication.playModeStateChanged -= OnBudgetPlayModeStateChanged;
        try
        {
            if (budgetProfile != null && budgetProfileSnapshot != null) JsonUtility.FromJsonOverwrite(budgetProfileSnapshot, budgetProfile);
            if (carpetRenderer != null)
            {
                carpetRenderer.forceOff = budgetSavedForceOff;
                carpetRenderer.overdrawDebug = budgetSavedOverdraw;
                carpetRenderer.RefreshSettingsNow();
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        trampleRenderer = null;
        Cleanup();
        try
        {
            if (outputFolder != null)
                File.WriteAllText(Path.Combine(outputFolder, "P5_" + roundLabel + "_budget_done.txt"), doneText + "\nframes captured: " + framesCaptured + "\n");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        budgetProfile = null;
        budgetProfileSnapshot = null;
    }
}
