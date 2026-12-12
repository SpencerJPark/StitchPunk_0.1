#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Entities;
using Unity.Scenes;
using UnityEditor;
using UnityEngine;
using SceneGuid = Unity.Entities.Hash128;

// Closed tile subscenes have AutoLoadScene off and draw nothing in edit mode. This asks the SubScene's own scene
// entity to load its cached baked content (the same toggle as the SubScene inspector's Load button), so no rebake runs.
// Order and in-flight cap live in TerrainClosedTilePreviewQueue; tiles not drawn yet get the strategic stand-in
// through TerrainEditorTileResidency.
[InitializeOnLoad]
public static class TerrainClosedTilePreview
{
    const string PREVIEW_ENABLED_PREF = "TerrainEditor.PreviewClosedTiles";
    const string TILES_IN_FLIGHT_PREF = "TerrainEditor.PreviewTilesInFlight";
    const string MENU_PATH = "Stitch Punk/Terrain/Dev/Preview Closed Tiles";
    const string STRATEGIC_SUBSCENE_PREFIX = "Strategic_";
    const int DEFAULT_TILES_IN_FLIGHT = 4;
    const double POLL_SECONDS_WHILE_STREAMING = 0.25;
    const double POLL_SECONDS_WHEN_SETTLED = 1.0;
    const double IN_FLIGHT_TIMEOUT_SECONDS = 10.0;
    const double STRATEGIC_FIRST_MAX_WAIT_SECONDS = 5.0;
    // Once every missing tile has timed out this often, tick only on the poll so one broken tile cannot pin the Editor
    // at a repaint per update forever. It is still asked for again; nothing is abandoned.
    const int TIMEOUTS_BEFORE_SLOW_TICKING = 3;

    static readonly TerrainClosedTilePreviewQueue previewQueue = new TerrainClosedTilePreviewQueue(DEFAULT_TILES_IN_FLIGHT, IN_FLIGHT_TIMEOUT_SECONDS);
    static readonly Dictionary<SceneGuid, Entity> previewedSceneEntities = new Dictionary<SceneGuid, Entity>();
    static readonly Dictionary<SceneGuid, string> tileNamesBySceneGuid = new Dictionary<SceneGuid, string>();
    static readonly HashSet<SceneGuid> wantedSceneGuids = new HashSet<SceneGuid>();
    static readonly List<(SceneGuid sceneGuid, Vector2Int coordinate)> wantedTiles = new List<(SceneGuid sceneGuid, Vector2Int coordinate)>();
    static readonly List<Vector2Int> allTileCoordinates = new List<Vector2Int>();
    static readonly HashSet<Vector2Int> drawnTileCoordinates = new HashSet<Vector2Int>();
    static readonly List<SubScene> autoLoadedStrategicSubScenes = new List<SubScene>();
    static readonly List<SubScene> subScenesOfOpenScenes = new List<SubScene>();
    static readonly HashSet<SceneGuid> timeoutLoggedThisWindow = new HashSet<SceneGuid>();
    static readonly List<SceneGuid> staleSceneGuids = new List<SceneGuid>();

    static double nextPollTime;
    static double windowStartTime;
    static bool strategicGateOpen;
    static bool keepTicking;
    static bool tickEveryUpdate;
    // Never a real sequence number, so the first poll after a domain reload always starts a fresh window.
    static ulong trackedWorldSequenceNumber = ulong.MaxValue;

    static TerrainClosedTilePreview()
    {
        EditorApplication.update += UpdateWhileEditing;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += (UnityEngine.SceneManagement.Scene scene, UnityEditor.SceneManagement.OpenSceneMode mode) => ForgetRequests();
        EditorApplication.playModeStateChanged += (PlayModeStateChange change) =>
        {
            if (change == PlayModeStateChange.ExitingEditMode || change == PlayModeStateChange.EnteredPlayMode) ForgetRequests();
        };
    }

    static void ForgetRequests()
    {
        previewedSceneEntities.Clear();
        previewQueue.Clear();
        timeoutLoggedThisWindow.Clear();
        strategicGateOpen = false;
        keepTicking = false;
        windowStartTime = EditorApplication.timeSinceStartup;
        nextPollTime = 0;
    }

    static bool IsPreviewEnabled => EditorPrefs.GetBool(PREVIEW_ENABLED_PREF, true);

    static int TilesInFlightCap => Mathf.Max(1, EditorPrefs.GetInt(TILES_IN_FLIGHT_PREF, DEFAULT_TILES_IN_FLIGHT));

    [MenuItem(MENU_PATH)]
    static void TogglePreview()
    {
        bool nowEnabled = !IsPreviewEnabled;
        EditorPrefs.SetBool(PREVIEW_ENABLED_PREF, nowEnabled);
        if (!nowEnabled) UnloadAllPreviews();
    }

    [MenuItem(MENU_PATH, true)]
    static bool TogglePreviewValidate()
    {
        Menu.SetChecked(MENU_PATH, IsPreviewEnabled);
        return true;
    }

    static void UpdateWhileEditing()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        bool pollingThisUpdate = EditorApplication.timeSinceStartup >= nextPollTime;
        if (pollingThisUpdate) PollWhileEditing();

        // An idle edit-mode world only ticks when asked, and one tile load takes several world updates (resolve, read,
        // then one section moved in per update), so asking only on the poll made even cached tiles take seconds.
        if (keepTicking && (tickEveryUpdate || pollingThisUpdate))
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            // An unfocused Editor ignores QueuePlayerLoopUpdate entirely, so tiles would sit unloaded until the user came
            // back (the wait after a recompile is exactly when they tab away). Tick the world by hand instead.
            if (!UnityEditorInternal.InternalEditorUtility.isApplicationActive) UpdateEditWorldByHand();
        }
    }

    static void UpdateEditWorldByHand()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) return;
        world.Update();
    }

    static void PollWhileEditing()
    {
        double now = EditorApplication.timeSinceStartup;
        nextPollTime = now + POLL_SECONDS_WHEN_SETTLED;
        keepTicking = false;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
        {
            ForgetRequests();
            nextPollTime = now + POLL_SECONDS_WHILE_STREAMING;
            return;
        }
        if (world.SequenceNumber != trackedWorldSequenceNumber)
        {
            ForgetRequests();
            trackedWorldSequenceNumber = world.SequenceNumber;
        }
        if (world.GetExistingSystem<SceneSystem>() == SystemHandle.Null) return;

        CollectTilesOfOpenScenes();
        TerrainEditorGroundPreview.SyncWithOpenScenes(world, subScenesOfOpenScenes);
        if (!IsPreviewEnabled)
        {
            TerrainEditorGroundPreview.AddTilesThePreviewDraws(wantedTiles, drawnTileCoordinates);
            TerrainEditorTileResidency.Publish(allTileCoordinates, drawnTileCoordinates);
            return;
        }

        previewQueue.MaxInFlight = TilesInFlightCap;
        previewQueue.SetWanted(wantedTiles);
        ForgetPreviewsNoLongerWanted();
        MarkArrivedTilesLoaded(world);
        RequeueTimedOutTiles(world);

        bool allStrategicChunksLoaded = AllAutoLoadedStrategicChunksLoaded(world);
        if (allStrategicChunksLoaded) TerrainLoadTimer.RecordStrategicChunksLoaded();
        else ReaskStrategicChunksNotLoaded(world);
        if (!strategicGateOpen && (allStrategicChunksLoaded || now - windowStartTime > STRATEGIC_FIRST_MAX_WAIT_SECONDS))
        {
            strategicGateOpen = true;
            if (!allStrategicChunksLoaded) TerrainLoadTimer.RecordStrategicGateTimedOut();
        }
        if (strategicGateOpen)
        {
            foreach (SceneGuid requestedSceneGuid in previewQueue.TakeTilesToRequest(SceneCameraPositionXZ(), now))
                RequestTileScene(world, requestedSceneGuid);
            // Every in-flight tile is re-asked until loaded: right after a reload the scene entity exists but its
            // sections are not resolved yet, and a request made then never reaches them.
            foreach ((SceneGuid sceneGuid, Vector2Int coordinate) wantedTile in wantedTiles)
                if (previewQueue.IsInFlight(wantedTile.sceneGuid)) RequestTileScene(world, wantedTile.sceneGuid);
        }

        foreach ((SceneGuid sceneGuid, Vector2Int coordinate) wantedTile in wantedTiles)
            if (previewQueue.IsLoaded(wantedTile.sceneGuid)) drawnTileCoordinates.Add(wantedTile.coordinate);
        TerrainEditorGroundPreview.AddTilesThePreviewDraws(wantedTiles, drawnTileCoordinates);
        TerrainEditorTileResidency.Publish(allTileCoordinates, drawnTileCoordinates);

        bool anyWantedTileNotLoaded = previewQueue.AnyWantedNotLoaded;
        keepTicking = anyWantedTileNotLoaded || !allStrategicChunksLoaded;
        tickEveryUpdate = !allStrategicChunksLoaded || previewQueue.AnyWantedNotLoadedWithFewerTimeoutsThan(TIMEOUTS_BEFORE_SLOW_TICKING);
        if (keepTicking) nextPollTime = now + POLL_SECONDS_WHILE_STREAMING;
        TerrainLoadTimer.ReportGroundReadyState(anyWantedTileNotLoaded, allTileCoordinates.Count);
    }

    static void CollectTilesOfOpenScenes()
    {
        wantedTiles.Clear();
        wantedSceneGuids.Clear();
        allTileCoordinates.Clear();
        drawnTileCoordinates.Clear();
        autoLoadedStrategicSubScenes.Clear();
        subScenesOfOpenScenes.Clear();
        foreach (SubScene subScene in Object.FindObjectsByType<SubScene>(FindObjectsInactive.Exclude))
        {
            subScenesOfOpenScenes.Add(subScene);
            if (subScene.name.StartsWith(STRATEGIC_SUBSCENE_PREFIX))
            {
                if (subScene.AutoLoadScene && subScene.SceneGUID.IsValid) autoLoadedStrategicSubScenes.Add(subScene);
                continue;
            }
            if (!TerrainClosedTilePreviewQueue.TryParseTileCoordinateFromName(subScene.name, out Vector2Int tileCoordinate)) continue;
            allTileCoordinates.Add(tileCoordinate);
            if (subScene.EditingScene.isLoaded)
            {
                drawnTileCoordinates.Add(tileCoordinate);
                continue;
            }
            SceneGuid sceneGuid = subScene.SceneGUID;
            if (!sceneGuid.IsValid) continue;
            wantedTiles.Add((sceneGuid, tileCoordinate));
            wantedSceneGuids.Add(sceneGuid);
            tileNamesBySceneGuid[sceneGuid] = subScene.name;
        }
    }

    // A tile opened for edit (or removed) is simply forgotten: live baking and the SubScene own that entity then,
    // so unloading it here could blank the tile the user is editing.
    static void ForgetPreviewsNoLongerWanted()
    {
        staleSceneGuids.Clear();
        foreach (KeyValuePair<SceneGuid, Entity> previewed in previewedSceneEntities)
            if (!wantedSceneGuids.Contains(previewed.Key)) staleSceneGuids.Add(previewed.Key);
        foreach (SceneGuid staleSceneGuid in staleSceneGuids) previewedSceneEntities.Remove(staleSceneGuid);
    }

    // Checked for every wanted tile, not only in-flight ones, so a tile that timed out still lands the moment it arrives.
    static void MarkArrivedTilesLoaded(World world)
    {
        EntityManager entityManager = world.EntityManager;
        foreach ((SceneGuid sceneGuid, Vector2Int coordinate) wantedTile in wantedTiles)
        {
            if (previewQueue.IsLoaded(wantedTile.sceneGuid)) continue;
            if (!previewedSceneEntities.TryGetValue(wantedTile.sceneGuid, out Entity sceneEntity)) continue;
            if (!entityManager.Exists(sceneEntity) || !SceneSystem.IsSceneLoaded(world.Unmanaged, sceneEntity)) continue;
            previewQueue.MarkLoaded(wantedTile.sceneGuid);
            if (previewQueue.TryGetFirstRequestTime(wantedTile.sceneGuid, out double firstRequestTime))
            {
                float distanceToCameraMetres = Mathf.Sqrt(TerrainClosedTilePreviewQueue.SquaredDistanceToTileCentre(wantedTile.coordinate, SceneCameraPositionXZ()));
                TerrainLoadTimer.RecordTileLoaded(tileNamesBySceneGuid[wantedTile.sceneGuid], (EditorApplication.timeSinceStartup - firstRequestTime) * 1000.0, distanceToCameraMetres);
            }
        }
    }

    static void RequeueTimedOutTiles(World world)
    {
        foreach (SceneGuid timedOutSceneGuid in previewQueue.TakeTimedOut(EditorApplication.timeSinceStartup))
        {
            if (!timeoutLoggedThisWindow.Add(timedOutSceneGuid)) continue;
            string tileName = tileNamesBySceneGuid.TryGetValue(timedOutSceneGuid, out string knownName) ? knownName : timedOutSceneGuid.ToString();
            Debug.LogWarning("TerrainClosedTilePreview: " + tileName + " did not load within " + IN_FLIGHT_TIMEOUT_SECONDS
                + " s (" + DescribeStreamingState(world, timedOutSceneGuid) + "); asking again after the other tiles.");
        }
    }

    // Resolved section count stands in for "import artifact exists": the artifact lookup itself is internal to Entities.
    static string DescribeStreamingState(World world, SceneGuid sceneGuid)
    {
        if (!previewedSceneEntities.TryGetValue(sceneGuid, out Entity sceneEntity) || !world.EntityManager.Exists(sceneEntity))
            return "no scene entity";
        SceneSystem.SceneStreamingState streamingState = SceneSystem.GetSceneStreamingState(world.Unmanaged, sceneEntity);
        int resolvedSectionCount = world.EntityManager.HasBuffer<ResolvedSectionEntity>(sceneEntity)
            ? world.EntityManager.GetBuffer<ResolvedSectionEntity>(sceneEntity, true).Length
            : 0;
        return "state " + streamingState + ", sections resolved " + resolvedSectionCount;
    }

    static bool AllAutoLoadedStrategicChunksLoaded(World world)
    {
        foreach (SubScene strategicSubScene in autoLoadedStrategicSubScenes)
        {
            Entity sceneEntity = SceneSystem.GetSceneEntity(world.Unmanaged, strategicSubScene.SceneGUID);
            if (sceneEntity == Entity.Null || !SceneSystem.IsSceneLoaded(world.Unmanaged, sceneEntity)) return false;
        }
        return true;
    }

    // The SubScene's own auto-load request is made right after a reload, before the scene's sections resolve, and is
    // then lost the same way an early tile request is: without this the stand-in itself never streams in.
    static void ReaskStrategicChunksNotLoaded(World world)
    {
        foreach (SubScene strategicSubScene in autoLoadedStrategicSubScenes)
        {
            Entity sceneEntity = SceneSystem.GetSceneEntity(world.Unmanaged, strategicSubScene.SceneGUID);
            if (sceneEntity != Entity.Null && SceneSystem.IsSceneLoaded(world.Unmanaged, sceneEntity)) continue;
            SceneSystem.LoadSceneAsync(world.Unmanaged, strategicSubScene.SceneGUID, new SceneSystem.LoadParameters());
        }
    }

    static void RequestTileScene(World world, SceneGuid sceneGuid)
    {
        Entity sceneEntity = SceneSystem.LoadSceneAsync(world.Unmanaged, sceneGuid, new SceneSystem.LoadParameters());
        if (sceneEntity != Entity.Null) previewedSceneEntities[sceneGuid] = sceneEntity;
    }

    static Vector2 SceneCameraPositionXZ()
    {
        if (SceneView.lastActiveSceneView == null || SceneView.lastActiveSceneView.camera == null) return Vector2.zero;
        Vector3 cameraPosition = SceneView.lastActiveSceneView.camera.transform.position;
        return new Vector2(cameraPosition.x, cameraPosition.z);
    }

    static void UnloadAllPreviews()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world != null && world.IsCreated && world.SequenceNumber == trackedWorldSequenceNumber)
        {
            foreach (KeyValuePair<SceneGuid, Entity> previewed in previewedSceneEntities)
            {
                if (!world.EntityManager.Exists(previewed.Value)) continue;
                SceneSystem.UnloadScene(world.Unmanaged, previewed.Value, SceneSystem.UnloadParameters.Default);
            }
        }
        ForgetRequests();
    }
}
#endif
