#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Captures one screenshot per rendered frame while the strategic zoom mix is stepped out and back in, so a report can prove there is no pop.
// Started from an execute_code snippet in play mode; runs by itself through EditorApplication.update.
public static class BigWorldZoomStrip
{
    public const string StatusSessionKey = "BigWorldZoomStrip.Status";

    private const int LeadInFrames = 30;
    private const int TrailingFrames = 5;
    private const int FixedCaptureFramerate = 30;

    private static bool running;
    private static List<float> mixPerFrame;
    private static List<bool> captureThisFrame;
    private static int nextFrameIndex;
    private static int lastRenderedFrame;
    private static int capturedFrameCount;
    private static int totalCapturedFrames;
    private static string outputFolder;
    private static int previousCaptureFramerate;
    private static bool previousAllowAsyncCompilation;

    public static string Begin(string label, int stepsEachWay)
    {
        if (!EditorApplication.isPlaying)
            return "not in play mode";
        if (running)
            return "already running";
        if (stepsEachWay < 2)
            return "stepsEachWay must be at least 2";
        if (!BigWorldZoomHold.BeginHold())
            return "BigWorldZoomHold.BeginHold failed (no StrategicViewToggle or zoom profile)";

        previousAllowAsyncCompilation = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        previousCaptureFramerate = Time.captureFramerate;
        Time.captureFramerate = FixedCaptureFramerate;

        // Outside Assets: sixty full-size frames a run would each be imported as a texture and bloat the vault.
        outputFolder = "Logs/BigWorldZoomStrip/" + label + "_strip";
        Directory.CreateDirectory(outputFolder);
        foreach (string stalePath in Directory.GetFiles(outputFolder, "strip_*.png*"))
            File.Delete(stalePath);

        BuildSchedule(stepsEachWay);
        nextFrameIndex = 0;
        lastRenderedFrame = -1;
        capturedFrameCount = 0;
        running = true;
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += FinishWhenLeavingPlayMode;
        SessionState.SetString(StatusSessionKey, "running 0 of " + totalCapturedFrames);
        return "started";
    }

    public static void Cancel()
    {
        if (!running)
            return;
        Finish("failed: cancelled");
    }

    private static void BuildSchedule(int stepsEachWay)
    {
        mixPerFrame = new List<float>();
        captureThisFrame = new List<bool>();
        StringBuilder mixTable = new StringBuilder("frame_index\tmix\tdirection\n");

        for (int leadIn = 0; leadIn < LeadInFrames; leadIn++)
            AddFrame(0f, false);
        int frameIndex = 0;
        for (int step = 0; step <= stepsEachWay; step++)
        {
            float mix = step / (float)stepsEachWay;
            AddFrame(mix, true);
            mixTable.Append(frameIndex.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(mix.ToString("0.0000", CultureInfo.InvariantCulture)).Append("\tout\n");
            frameIndex++;
        }
        for (int step = stepsEachWay - 1; step >= 0; step--)
        {
            float mix = step / (float)stepsEachWay;
            AddFrame(mix, true);
            mixTable.Append(frameIndex.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(mix.ToString("0.0000", CultureInfo.InvariantCulture)).Append("\tin\n");
            frameIndex++;
        }
        for (int trailing = 0; trailing < TrailingFrames; trailing++)
            AddFrame(0f, false);

        totalCapturedFrames = frameIndex;
        File.WriteAllText(outputFolder + "/strip_mixes.tsv", mixTable.ToString());
    }

    private static void AddFrame(float mix, bool capture)
    {
        mixPerFrame.Add(mix);
        captureThisFrame.Add(capture);
    }

    private static void Tick()
    {
        try
        {
            int currentIndex = Mathf.Min(nextFrameIndex, mixPerFrame.Count - 1);
            if (Time.frameCount == lastRenderedFrame)
            {
                BigWorldZoomHold.SetMix(mixPerFrame[Mathf.Max(currentIndex - 1, 0)]);
                return;
            }
            lastRenderedFrame = Time.frameCount;

            if (nextFrameIndex >= mixPerFrame.Count)
            {
                Finish("done " + outputFolder);
                return;
            }

            BigWorldZoomHold.SetMix(mixPerFrame[nextFrameIndex]);
            if (captureThisFrame[nextFrameIndex])
            {
                ScreenCapture.CaptureScreenshot(outputFolder + "/strip_" + capturedFrameCount.ToString("000") + ".png");
                capturedFrameCount++;
            }
            nextFrameIndex++;
            SessionState.SetString(StatusSessionKey, "running " + capturedFrameCount + " of " + totalCapturedFrames);
        }
        catch (Exception exception)
        {
            Finish("failed: " + exception.Message);
        }
    }

    private static void FinishWhenLeavingPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode && running)
            Finish("failed: play mode exited");
    }

    private static void Finish(string status)
    {
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= FinishWhenLeavingPlayMode;
        running = false;
        try
        {
            BigWorldZoomHold.SetMix(0f);
        }
        catch (Exception)
        {
            // Leaving play mode can already have torn the zoom state down; the hold must still end.
        }
        BigWorldZoomHold.EndHold();
        Time.captureFramerate = previousCaptureFramerate;
        ShaderUtil.allowAsyncCompilation = previousAllowAsyncCompilation;
        SessionState.SetString(StatusSessionKey, status);
        Debug.Log("BigWorldZoomStrip: " + status);
    }
}
#endif
