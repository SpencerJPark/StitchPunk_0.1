#if UNITY_EDITOR
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Reusable open / rebuild / paint / capture steps for the three edge recreation scenes, replacing one-off execute_code scripts.
public static class EdgeRecreationCapture
{
    const string RecreationCameraObjectName = "RecreationCamera";
    const string TileSubSceneNamePrefix = "Tile_";

    static string GetScenePath(int referenceNumber)
    {
        return "Assets/Scenes/Sandbox/EdgeRecreations/Edges" + referenceNumber + ".unity";
    }

    static string GetSceneName(int referenceNumber)
    {
        return "Edges" + referenceNumber;
    }

    public static string OpenRecreation(int referenceNumber)
    {
        if (EditorApplication.isPlaying) return "ERROR: cannot open a recreation scene while playing.";
        string scenePath = GetScenePath(referenceNumber);
        if (!File.Exists(scenePath)) return "ERROR: scene not found at " + scenePath;

        EditorSceneManager.SaveOpenScenes();
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        List<Unity.Scenes.SubScene> tileSubScenes = new List<Unity.Scenes.SubScene>();
        foreach (Unity.Scenes.SubScene subScene in Object.FindObjectsByType<Unity.Scenes.SubScene>(FindObjectsInactive.Include))
            if (subScene.name.StartsWith(TileSubSceneNamePrefix)) tileSubScenes.Add(subScene);
        Unity.Scenes.Editor.SubSceneUtility.EditScene(tileSubScenes.ToArray());
        return "Opened " + scenePath + " with " + tileSubScenes.Count + " tile subscenes in edit mode.";
    }

    public static string RebuildAndPaint(int referenceNumber)
    {
        string expectedSceneName = GetSceneName(referenceNumber);
        string activeSceneName = SceneManager.GetActiveScene().name;
        if (activeSceneName != expectedSceneName)
            return "ERROR: active scene is " + activeSceneName + ", expected " + expectedSceneName;

        Stopwatch stopwatch = Stopwatch.StartNew();
        int tileCount = RebuildEveryLoadedTile();
        if (referenceNumber == 3) TerrainWaterBaker.RebakeAllWater(false);
        string paintReport = EdgeRecreationScenes.PaintGround(referenceNumber);
        RebuildEveryLoadedTile();
        stopwatch.Stop();
        return "Rebuilt " + tileCount + " tiles twice, painted (" + paintReport + ") in " + stopwatch.Elapsed.TotalSeconds.ToString("F1") + " s.";
    }

    static int RebuildEveryLoadedTile()
    {
        TerrainTile[] tiles = Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude);
        foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);
        return tiles.Length;
    }

    public static Camera FindPoseCamera()
    {
        GameObject poseObject = GameObject.Find(RecreationCameraObjectName);
        return poseObject == null ? null : poseObject.GetComponent<Camera>();
    }

    public static string Capture(int referenceNumber, string outputFolder, string label, int width = 2000, int height = 1125)
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string absoluteFolder = Path.IsPathRooted(outputFolder) ? outputFolder : Path.Combine(projectRoot, outputFolder);
        Directory.CreateDirectory(absoluteFolder);
        string outputPath = Path.GetFullPath(Path.Combine(absoluteFolder, "Edges" + referenceNumber + "_" + label + ".png"));
        return CaptureToFile(outputPath, width, height);
    }

    public static string CaptureToFile(string outputPngAbsoluteOrProjectRelativePath, int width = 2000, int height = 1125)
    {
        Camera poseCamera = FindPoseCamera();
        if (poseCamera == null) return "ERROR: no " + RecreationCameraObjectName + " camera in the loaded scenes.";

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string outputPath = Path.GetFullPath(Path.IsPathRooted(outputPngAbsoluteOrProjectRelativePath)
            ? outputPngAbsoluteOrProjectRelativePath
            : Path.Combine(projectRoot, outputPngAbsoluteOrProjectRelativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

        GameObject temporaryObject = new GameObject("TempCaptureCam");
        RenderTexture renderTexture = null;
        Texture2D texture = null;
        Camera captureCamera = null;
        try
        {
            captureCamera = temporaryObject.AddComponent<Camera>();
            captureCamera.CopyFrom(poseCamera);
            captureCamera.enabled = false;
            UniversalAdditionalCameraData cameraData = temporaryObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.requiresDepthTexture = true;
            cameraData.renderShadows = true;

            renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            captureCamera.targetTexture = renderTexture;
            captureCamera.aspect = width / (float)height;
            captureCamera.Render();

            RenderTexture.active = renderTexture;
            texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(outputPath, texture.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = null;
            if (captureCamera != null) captureCamera.targetTexture = null;
            if (renderTexture != null) Object.DestroyImmediate(renderTexture);
            if (texture != null) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(temporaryObject);
        }
        return outputPath;
    }

    public static string CaptureAll(string outputFolder, string label, bool rebuildFirst)
    {
        if (EditorApplication.isPlaying) return "ERROR: CaptureAll runs in edit mode only.";
        StringBuilder report = new StringBuilder();
        for (int referenceNumber = 1; referenceNumber <= 3; referenceNumber++)
        {
            string openReport = OpenRecreation(referenceNumber);
            if (openReport.StartsWith("ERROR"))
            {
                report.AppendLine("Edges" + referenceNumber + ": " + openReport);
                continue;
            }
            string rebuildReport = rebuildFirst ? RebuildAndPaint(referenceNumber) + " " : "";
            report.AppendLine("Edges" + referenceNumber + ": " + rebuildReport + Capture(referenceNumber, outputFolder, label));
        }
        return report.ToString();
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Edge Recreations/Capture All To Scratch")]
    static void CaptureAllToScratchMenu()
    {
        UnityEngine.Debug.Log(CaptureAll("Temp/EdgeRecreationCaptures", "menu", false));
    }
}
#endif
