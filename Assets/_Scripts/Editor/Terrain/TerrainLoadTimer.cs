#if UNITY_EDITOR
using System.Diagnostics;
using Unity.Entities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class TerrainLoadTimer
{
    const string ENABLED_PREF_KEY = "TerrainEditor.LogLoadTimes";
    const string MENU_PATH = "Stitch Punk/Terrain/Dev/Log Load Times";

    static Stopwatch sceneOpenStopwatch;
    static string sceneOpenName;
    static Stopwatch domainReloadStopwatch;

    // "Ground ready" window: from a trigger until every closed tile is open or preview-loaded (the number the owner waits on).
    static Stopwatch groundReadyStopwatch;
    static string groundReadyTrigger;
    static bool strategicGateLoggedThisWindow;
    static bool strategicReadyLoggedThisWindow;
    static bool groundPreviewDrawnLoggedThisWindow;
    static bool firstSceneViewFrameLoggedThisWindow;
    static int worldUpdatesThisWindow;
    static uint lastSeenGlobalSystemVersion;

    public static bool Enabled
    {
        get { return EditorPrefs.GetBool(ENABLED_PREF_KEY, false); }
        set { EditorPrefs.SetBool(ENABLED_PREF_KEY, value); }
    }

    static TerrainLoadTimer()
    {
        // Static constructors run right after a domain reload, so this stopwatch measures reload -> first update.
        domainReloadStopwatch = Stopwatch.StartNew();
        BeginGroundReadyWindow("domain reload");
        EditorApplication.update += LogFirstUpdateAfterEvents;
        EditorApplication.update += CountWorldUpdatesInGroundReadyWindow;
        EditorApplication.playModeStateChanged += (PlayModeStateChange change) =>
        {
            if (change == PlayModeStateChange.EnteredEditMode) BeginGroundReadyWindow("play exit");
            if (change == PlayModeStateChange.ExitingEditMode) groundReadyStopwatch = null;
        };
        EditorSceneManager.sceneOpened += (Scene openedScene, OpenSceneMode openMode) =>
        {
            if (openMode != OpenSceneMode.Single) return;
            sceneOpenName = openedScene.name;
            sceneOpenStopwatch = Stopwatch.StartNew();
            BeginGroundReadyWindow("scene open " + openedScene.name);
        };
    }

    static void LogFirstUpdateAfterEvents()
    {
        if (domainReloadStopwatch != null)
        {
            Record("domain reload", domainReloadStopwatch.Elapsed.TotalMilliseconds);
            domainReloadStopwatch = null;
        }
        if (sceneOpenStopwatch != null)
        {
            Record("scene open " + sceneOpenName, sceneOpenStopwatch.Elapsed.TotalMilliseconds);
            sceneOpenStopwatch = null;
        }
    }

    public static void BeginGroundReadyWindow(string trigger)
    {
        groundReadyStopwatch = Stopwatch.StartNew();
        groundReadyTrigger = trigger;
        strategicGateLoggedThisWindow = false;
        strategicReadyLoggedThisWindow = false;
        groundPreviewDrawnLoggedThisWindow = false;
        firstSceneViewFrameLoggedThisWindow = false;
        worldUpdatesThisWindow = 0;
    }

    // Counts editor ticks in which the edit-mode world ran at least one system (its global system version moved).
    static void CountWorldUpdatesInGroundReadyWindow()
    {
        if (groundReadyStopwatch == null) return;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) return;
        uint globalSystemVersion = world.EntityManager.GlobalSystemVersion;
        if (globalSystemVersion == lastSeenGlobalSystemVersion) return;
        lastSeenGlobalSystemVersion = globalSystemVersion;
        worldUpdatesThisWindow++;
    }

    public static void RecordTileLoaded(string tileName, double requestToLoadedMilliseconds, float distanceToCameraMetres)
    {
        Record("tile " + tileName + " (" + distanceToCameraMetres.ToString("F0") + " m from camera)", requestToLoadedMilliseconds);
    }

    public static void RecordStrategicGateTimedOut()
    {
        if (groundReadyStopwatch == null || strategicGateLoggedThisWindow) return;
        strategicGateLoggedThisWindow = true;
        Record("stand-in gate timed out " + groundReadyTrigger, groundReadyStopwatch.Elapsed.TotalMilliseconds);
    }

    public static void RecordStrategicChunksLoaded()
    {
        if (groundReadyStopwatch == null || strategicReadyLoggedThisWindow) return;
        strategicReadyLoggedThisWindow = true;
        Record("stand-in ready " + groundReadyTrigger, groundReadyStopwatch.Elapsed.TotalMilliseconds);
    }

    public static void RecordFirstSceneViewFrame()
    {
        if (groundReadyStopwatch == null || firstSceneViewFrameLoggedThisWindow) return;
        firstSceneViewFrameLoggedThisWindow = true;
        Record("first scene view frame " + groundReadyTrigger, groundReadyStopwatch.Elapsed.TotalMilliseconds);
    }

    // White time (SeamlessEditor SE-D1): the first camera render after a trigger that drew real ground from TerrainEditorGroundPreview.
    public static void RecordGroundPreviewDrawn()
    {
        if (groundReadyStopwatch == null || groundPreviewDrawnLoggedThisWindow) return;
        groundPreviewDrawnLoggedThisWindow = true;
        Record("preview ground drawn " + groundReadyTrigger, groundReadyStopwatch.Elapsed.TotalMilliseconds);
    }

    public static void ReportGroundReadyState(bool anyWantedTileNotLoaded, int tileCount)
    {
        if (groundReadyStopwatch == null || anyWantedTileNotLoaded) return;
        double elapsedMilliseconds = groundReadyStopwatch.Elapsed.TotalMilliseconds;
        groundReadyStopwatch = null;
        if (!Enabled || tileCount == 0) return;
        UnityEngine.Debug.Log("[TerrainLoad] ground ready " + groundReadyTrigger + " " + elapsedMilliseconds.ToString("F0")
            + " ms tiles=" + tileCount + " updates=" + worldUpdatesThisWindow);
    }

    public static Stopwatch Start()
    {
        return Stopwatch.StartNew();
    }

    public static void Record(string stage, double milliseconds)
    {
        if (!Enabled) return;
        UnityEngine.Debug.Log("[TerrainLoad] " + stage + " " + milliseconds.ToString("F0") + " ms");
    }

    [MenuItem(MENU_PATH)]
    static void ToggleEnabled()
    {
        Enabled = !Enabled;
    }

    [MenuItem(MENU_PATH, true)]
    static bool ToggleEnabledValidate()
    {
        Menu.SetChecked(MENU_PATH, Enabled);
        return true;
    }
}
#endif
