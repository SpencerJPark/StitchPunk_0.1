#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

// Fire-and-forget look round: per scene open, relayout, rebuild, bake-wait, capture, project outlines; then the report script. All state in SessionState so a domain reload resumes it.
public static class LookRoundRunner
{
    const string KeyPrefix = "LookRound.";
    const string StatusKey = KeyPrefix + "Status";
    const string RoundKey = KeyPrefix + "Round";
    const string LogKey = KeyPrefix + "Log";
    const string ScenesKey = KeyPrefix + "Scenes";
    const string SceneIndexKey = KeyPrefix + "SceneIndex";
    const string StepKey = KeyPrefix + "Step";
    const string StepStartKey = KeyPrefix + "StepStart";
    const string BakeHashKey = KeyPrefix + "BakeHash";
    const string BakeTimeKey = KeyPrefix + "BakeTime";
    const string OutlinesKey = KeyPrefix + "Outlines";

    const string StepOpen = "Open";
    const string StepRelayout = "Relayout";
    const string StepRebuildPaint = "RebuildPaint";
    const string StepBake = "Bake";
    const string StepWarmUp = "WarmUp";
    const string StepFinal = "Final";
    const string StepProject = "Project";
    const string StepReport = "Report";

    const string WideWorldSceneName = "WideWorld";
    const string BakeCapturePath = "Temp/LookRound/bake.png";
    const string ReportScriptPath = "Tools/terrain_edge_mock/look_round_report.py";
    const int CaptureWidth = 2000;
    const int CaptureHeight = 1125;
    const double SettleSeconds = 0.5;
    const double BakeCaptureSpacingSeconds = 1.0;
    const double BakeCapSeconds = 60.0;
    const double ReportCapSeconds = 180.0;
    const int StatusLogLineCount = 15;
    const string FragmentSeparator = "\n";

    static readonly string[] KnownSceneNames = { "Edges1", "Edges2", "Edges3", WideWorldSceneName };

    static bool isAttached;
    static double lastActionTime;
    static Process reportProcess;
    static StringBuilder reportOutputBuffer;
    static string reportLastErrorLine;
    static double reportStartTime;

    static string StatusValue => SessionState.GetString(StatusKey, "idle");
    static int RoundNumber => SessionState.GetInt(RoundKey, 0);

    [InitializeOnLoadMethod]
    static void ResumeAfterDomainReload()
    {
        if (!StatusValue.StartsWith("running")) return;
        // The loaded scene is lost on reload, so the current scene restarts from Open.
        SessionState.SetString(StepKey, StepOpen);
        SessionState.SetFloat(StepStartKey, (float)EditorApplication.timeSinceStartup);
        SessionState.SetString(BakeHashKey, "");
        AppendLog("resumed after domain reload");
        SetRunningStatus();
        Attach();
    }

    public static string Start(int roundNumber, string scenes)
    {
        if (EditorApplication.isPlaying) return "ERROR: cannot start a look round while playing.";
        if (StatusValue.StartsWith("running")) return "ERROR: a look round is already running (" + StatusValue + ").";

        List<string> sceneNames = new List<string>();
        foreach (string rawName in (scenes ?? "").Split(','))
        {
            string sceneName = rawName.Trim();
            if (sceneName.Length == 0) continue;
            if (Array.IndexOf(KnownSceneNames, sceneName) < 0)
                return "ERROR: unknown scene '" + sceneName + "', expected Edges1, Edges2, Edges3 or WideWorld.";
            sceneNames.Add(sceneName);
        }
        if (sceneNames.Count == 0) return "ERROR: no scenes given.";

        SessionState.SetInt(RoundKey, roundNumber);
        SessionState.SetString(LogKey, "");
        SessionState.SetString(ScenesKey, string.Join(",", sceneNames));
        SessionState.SetInt(SceneIndexKey, 0);
        SessionState.SetString(OutlinesKey, "");
        SessionState.SetString(BakeHashKey, "");
        SessionState.SetString(StepKey, StepOpen);
        SessionState.SetFloat(StepStartKey, (float)EditorApplication.timeSinceStartup);
        lastActionTime = EditorApplication.timeSinceStartup;
        AppendLog("start round " + roundNumber + " scenes " + string.Join(",", sceneNames));
        SetRunningStatus();
        Attach();
        return "Look round " + roundNumber + " started for " + string.Join(",", sceneNames) + "; poll LookRoundRunner.Status().";
    }

    public static string Status()
    {
        string[] logLines = SessionState.GetString(LogKey, "").Split('\n');
        int firstLine = Math.Max(0, logLines.Length - StatusLogLineCount);
        StringBuilder text = new StringBuilder(StatusValue);
        for (int lineIndex = firstLine; lineIndex < logLines.Length; lineIndex++)
            text.Append('\n').Append(logLines[lineIndex]);
        return text.ToString();
    }

    static void Attach()
    {
        if (isAttached) return;
        EditorApplication.update += Tick;
        isAttached = true;
    }

    static void Detach()
    {
        if (!isAttached) return;
        EditorApplication.update -= Tick;
        isAttached = false;
    }

    static string[] GetSceneNames()
    {
        return SessionState.GetString(ScenesKey, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
    }

    static string CurrentSceneName()
    {
        string[] sceneNames = GetSceneNames();
        int sceneIndex = SessionState.GetInt(SceneIndexKey, 0);
        return sceneIndex < sceneNames.Length ? sceneNames[sceneIndex] : "";
    }

    static void SetRunningStatus()
    {
        string step = SessionState.GetString(StepKey, StepOpen);
        SessionState.SetString(StatusKey, "running:" + (step == StepReport ? "report" : CurrentSceneName()) + ":" + step);
    }

    static void SetStep(string step)
    {
        SessionState.SetString(StepKey, step);
        SessionState.SetFloat(StepStartKey, (float)EditorApplication.timeSinceStartup);
        SetRunningStatus();
    }

    static double StepElapsedSeconds()
    {
        return EditorApplication.timeSinceStartup - SessionState.GetFloat(StepStartKey, 0f);
    }

    static void AppendLog(string message)
    {
        string existing = SessionState.GetString(LogKey, "");
        string line = "[" + StepElapsedSeconds().ToString("F1", CultureInfo.InvariantCulture) + "s] " + message.Replace('\n', ' ');
        SessionState.SetString(LogKey, existing.Length == 0 ? line : existing + "\n" + line);
    }

    static void Fail(string message)
    {
        AppendLog("FAILED: " + message);
        SessionState.SetString(StatusKey, "failed:" + message.Replace('\n', ' '));
        KillReportProcess();
        Detach();
    }

    static bool IsFailureReport(string report)
    {
        return report == null
            || report.StartsWith("ERROR")
            || report.StartsWith("No RecreationCamera")
            || report.StartsWith("Reference number");
    }

    static int EdgesReferenceNumber(string sceneName)
    {
        return int.Parse(sceneName.Substring("Edges".Length), CultureInfo.InvariantCulture);
    }

    static string RoundFolder()
    {
        return "Assets/_Vault/Tasks/Captures/WorldLook_Round" + RoundNumber.ToString("D2", CultureInfo.InvariantCulture);
    }

    static string FinalCapturePath(string sceneName)
    {
        return RoundFolder() + "/" + sceneName + "_round" + RoundNumber.ToString("D2", CultureInfo.InvariantCulture) + ".png";
    }

    static void Tick()
    {
        try
        {
            if (!StatusValue.StartsWith("running")) { Detach(); return; }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlaying) { Fail("entered play mode during the run"); return; }
            double now = EditorApplication.timeSinceStartup;
            if (now - lastActionTime < SettleSeconds) return;
            lastActionTime = now;

            string step = SessionState.GetString(StepKey, StepOpen);
            if (step == StepReport) { TickReport(); return; }
            RunSceneStep(step, CurrentSceneName());
        }
        catch (Exception exception)
        {
            Fail(exception.GetType().Name + ": " + exception.Message);
        }
    }

    static void RunSceneStep(string step, string sceneName)
    {
        bool isWideWorld = sceneName == WideWorldSceneName;
        string report;
        switch (step)
        {
            case StepOpen:
                report = isWideWorld ? WideWorldRecreationScene.Open() : EdgeRecreationCapture.OpenRecreation(EdgesReferenceNumber(sceneName));
                FinishStep(report, StepRelayout);
                break;
            case StepRelayout:
                report = isWideWorld ? WideWorldRecreationScene.RelayoutOpenScene() : EdgeRecreationScenes.RelayoutOpenScene(EdgesReferenceNumber(sceneName));
                FinishStep(report, StepRebuildPaint);
                break;
            case StepRebuildPaint:
                report = isWideWorld ? WideWorldRecreationScene.RebuildAndPaint() : EdgeRecreationCapture.RebuildAndPaint(EdgesReferenceNumber(sceneName));
                FinishStep(report, StepBake);
                break;
            case StepBake:
                RunBakeStep();
                break;
            case StepWarmUp:
                report = EdgeRecreationCapture.CaptureToFile(BakeCapturePath, CaptureWidth, CaptureHeight);
                FinishStep(report, StepFinal);
                break;
            case StepFinal:
                report = EdgeRecreationCapture.CaptureToFile(FinalCapturePath(sceneName), CaptureWidth, CaptureHeight);
                FinishStep(report, StepProject);
                break;
            case StepProject:
                RunProjectStep(sceneName);
                break;
            default:
                Fail("unknown step " + step);
                break;
        }
    }

    static void FinishStep(string report, string nextStep)
    {
        if (IsFailureReport(report)) { Fail(report ?? "step returned null"); return; }
        AppendLog(CurrentSceneName() + " " + SessionState.GetString(StepKey, "") + ": " + report);
        SetStep(nextStep);
    }

    static void RunBakeStep()
    {
        double now = EditorApplication.timeSinceStartup;
        string previousHash = SessionState.GetString(BakeHashKey, "");
        double lastBakeCapture = SessionState.GetFloat(BakeTimeKey, -100f);
        if (previousHash.Length > 0 && now - lastBakeCapture < BakeCaptureSpacingSeconds) return;

        if (StepElapsedSeconds() >= BakeCapSeconds)
        {
            AppendLog(CurrentSceneName() + " bake: 60 s cap hit without a stable capture, continuing");
            SessionState.SetString(BakeHashKey, "");
            SetStep(StepWarmUp);
            return;
        }

        string report = EdgeRecreationCapture.CaptureToFile(BakeCapturePath, CaptureWidth, CaptureHeight);
        if (IsFailureReport(report)) { Fail(report); return; }
        string currentHash = HashFile(report);
        SessionState.SetFloat(BakeTimeKey, (float)now);
        if (currentHash == previousHash)
        {
            AppendLog(CurrentSceneName() + " bake: two identical captures");
            SessionState.SetString(BakeHashKey, "");
            SetStep(StepWarmUp);
            return;
        }
        SessionState.SetString(BakeHashKey, currentHash);
    }

    static string HashFile(string absolutePath)
    {
        using (MD5 hasher = MD5.Create())
            return BitConverter.ToString(hasher.ComputeHash(File.ReadAllBytes(absolutePath)));
    }

    static void RunProjectStep(string sceneName)
    {
        Camera poseCamera = EdgeRecreationCapture.FindPoseCamera();
        if (poseCamera == null) { Fail("no RecreationCamera for outline projection in " + sceneName); return; }

        TerrainPlateau[] plateaus = UnityEngine.Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Exclude);
        Array.Sort(plateaus, (TerrainPlateau left, TerrainPlateau right) => string.CompareOrdinal(left.name, right.name));

        float previousAspect = poseCamera.aspect;
        poseCamera.aspect = CaptureWidth / (float)CaptureHeight;
        Matrix4x4 viewProjection = poseCamera.projectionMatrix * poseCamera.worldToCameraMatrix;
        poseCamera.aspect = previousAspect;

        StringBuilder rimJson = new StringBuilder();
        StringBuilder footJson = new StringBuilder();
        for (int plateauIndex = 0; plateauIndex < plateaus.Length; plateauIndex++)
        {
            TerrainPlateau plateau = plateaus[plateauIndex];
            List<float2> outline = plateau.BuildDetailedOutlineWorld();
            float footHeight = plateau.parent != null ? plateau.parent.heightMetres : 0f;
            if (plateauIndex > 0) { rimJson.Append(','); footJson.Append(','); }
            AppendProjectedPolygon(rimJson, outline, plateau.heightMetres, viewProjection);
            AppendProjectedPolygon(footJson, outline, footHeight, viewProjection);
        }

        string fragment = "\"" + sceneName + "\":{\"rim\":[" + rimJson + "],\"foot\":[" + footJson + "]}";
        string existing = SessionState.GetString(OutlinesKey, "");
        SessionState.SetString(OutlinesKey, existing.Length == 0 ? fragment : existing + FragmentSeparator + fragment);
        AppendLog(sceneName + " project: " + plateaus.Length + " plateaus");

        int nextSceneIndex = SessionState.GetInt(SceneIndexKey, 0) + 1;
        SessionState.SetInt(SceneIndexKey, nextSceneIndex);
        if (nextSceneIndex < GetSceneNames().Length)
        {
            SetStep(StepOpen);
            return;
        }
        FinishAllScenesAndStartReport();
    }

    static void AppendProjectedPolygon(StringBuilder json, List<float2> outlineWorld, float heightMetres, Matrix4x4 viewProjection)
    {
        json.Append('[');
        for (int pointIndex = 0; pointIndex < outlineWorld.Count; pointIndex++)
        {
            Vector4 clip = viewProjection * new Vector4(outlineWorld[pointIndex].x, heightMetres, outlineWorld[pointIndex].y, 1f);
            float pixelX = (clip.x / clip.w * 0.5f + 0.5f) * CaptureWidth;
            float pixelY = (1f - (clip.y / clip.w * 0.5f + 0.5f)) * CaptureHeight;
            if (pointIndex > 0) json.Append(',');
            json.Append('[').Append(pixelX.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                .Append(pixelY.ToString("F1", CultureInfo.InvariantCulture)).Append(']');
        }
        json.Append(']');
    }

    static void FinishAllScenesAndStartReport()
    {
        string folder = RoundFolder();
        Directory.CreateDirectory(folder);
        string[] fragments = SessionState.GetString(OutlinesKey, "").Split(new[] { FragmentSeparator }, StringSplitOptions.RemoveEmptyEntries);
        string outlinesPath = folder + "/outlines_round" + RoundNumber.ToString("D2", CultureInfo.InvariantCulture) + ".json";
        File.WriteAllText(outlinesPath, "{" + string.Join(",", fragments) + "}");
        AppendLog("wrote " + outlinesPath);
        SetStep(StepReport);
        StartReportProcess();
    }

    static void StartReportProcess()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        if (!File.Exists(Path.Combine(projectRoot, ReportScriptPath))) { Fail("report script missing"); return; }

        reportOutputBuffer = new StringBuilder();
        reportLastErrorLine = "";
        ProcessStartInfo startInfo = new ProcessStartInfo("python", ReportScriptPath + " " + RoundNumber.ToString(CultureInfo.InvariantCulture))
        {
            WorkingDirectory = projectRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        reportProcess = new Process { StartInfo = startInfo };
        reportProcess.OutputDataReceived += (object sender, DataReceivedEventArgs received) =>
        {
            if (received.Data == null) return;
            lock (reportOutputBuffer) reportOutputBuffer.AppendLine(received.Data);
        };
        reportProcess.ErrorDataReceived += (object sender, DataReceivedEventArgs received) =>
        {
            if (received.Data == null) return;
            lock (reportOutputBuffer)
            {
                reportOutputBuffer.AppendLine(received.Data);
                if (received.Data.Trim().Length > 0) reportLastErrorLine = received.Data.Trim();
            }
        };
        reportProcess.Start();
        reportProcess.BeginOutputReadLine();
        reportProcess.BeginErrorReadLine();
        reportStartTime = EditorApplication.timeSinceStartup;
    }

    static void TickReport()
    {
        if (reportProcess == null)
        {
            // Process handle is lost after a domain reload, so run the report again.
            StartReportProcess();
            return;
        }
        if (!reportProcess.HasExited)
        {
            if (EditorApplication.timeSinceStartup - reportStartTime >= ReportCapSeconds)
                Fail("report script exceeded 180 s");
            return;
        }

        reportProcess.WaitForExit();
        int exitCode = reportProcess.ExitCode;
        string output;
        string lastErrorLine;
        lock (reportOutputBuffer) { output = reportOutputBuffer.ToString(); lastErrorLine = reportLastErrorLine; }
        foreach (string outputLine in output.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            AppendLog("report: " + outputLine.TrimEnd('\r'));
        reportProcess.Dispose();
        reportProcess = null;

        string contactPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, RoundFolder(), "contact.png");
        if (exitCode == 0 && File.Exists(contactPath))
        {
            SessionState.SetString(StatusKey, "done");
            AppendLog("done");
            Detach();
            return;
        }
        Fail("report exit " + exitCode + (File.Exists(contactPath) ? "" : ", contact.png missing") + (lastErrorLine.Length > 0 ? ": " + lastErrorLine : ""));
    }

    static void KillReportProcess()
    {
        try
        {
            if (reportProcess != null && !reportProcess.HasExited) reportProcess.Kill();
        }
        catch (Exception)
        {
        }
        reportProcess = null;
    }
}
#endif
