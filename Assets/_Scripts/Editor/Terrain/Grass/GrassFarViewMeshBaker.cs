#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Far-view wheat can only be built while a tile's cover and height data are loaded, so this runs in play mode:
// force every tile to load, build one mesh per tile through the renderer, save them all into one asset.
public static class GrassFarViewMeshBaker
{
    public const string StatusSessionKey = "GrassFarViewMeshBaker.Status";
    public const string AssetFileName = "GrassFarViewMeshes.asset";
    const string AssetPathSessionKey = "GrassFarViewMeshBaker.AssetPath";

    const double LoadTimeoutSeconds = 900.0;
    const int SettleFramesBeforeRefresh = 120;
    const int SettleFramesAfterRefresh = 60;
    const int TilesBuiltPerTick = 4;

    enum Phase { Idle, WaitingForTiles, SettlingBeforeRefresh, SettlingAfterRefresh, Building }

    static Phase phase = Phase.Idle;
    static GrassCarpetRenderer renderer;
    static string assetPath;
    static double startTime;
    static int phaseStartFrame;
    static int nextTileIndex;
    static int totalCards;
    static List<GrassFarViewTileMesh> builtTiles = new List<GrassFarViewTileMesh>();
    static List<Mesh> builtMeshes = new List<Mesh>();
    static TerrainStreamingSettings rememberedSettings;
    static bool hasRememberedSettings;
    static TerrainPlatformProfile tierPreset;

    public static string BeginInPlayMode(string tierName)
    {
        if (!EditorApplication.isPlaying) return "refused: not in play mode";
        if (phase != Phase.Idle) return "refused: already running";
        renderer = UnityEngine.Object.FindFirstObjectByType<GrassCarpetRenderer>();
        if (renderer == null) return "refused: no GrassCarpetRenderer in the scene";
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) return "refused: no default world";
        EntityQuery settingsQuery = world.EntityManager.CreateEntityQuery(typeof(TerrainStreamingSettings));
        bool hasSingleton = settingsQuery.CalculateEntityCount() == 1;
        if (!hasSingleton) return "refused: no TerrainStreamingSettings singleton";

        string worldTileFolder = TerrainTileAssets.TileFolderOfTheOpenWorld;
        if (string.IsNullOrEmpty(worldTileFolder)) return "refused: open world has no tile folder";
        string strategicFolder = worldTileFolder + "/Strategic";
        if (!AssetDatabase.IsValidFolder(strategicFolder)) AssetDatabase.CreateFolder(worldTileFolder, "Strategic");
        assetPath = strategicFolder + "/" + AssetFileName;

        tierPreset = TerrainPlatformProfile.CreatePreset((TerrainPlatformTier)Enum.Parse(typeof(TerrainPlatformTier), tierName));
        tierPreset.hideFlags = HideFlags.HideAndDontSave;
        TerrainPlatformProfile.SetMeasurementOverride(tierPreset);

        Entity settingsEntity = settingsQuery.GetSingletonEntity();
        rememberedSettings = world.EntityManager.GetComponentData<TerrainStreamingSettings>(settingsEntity);
        hasRememberedSettings = true;
        world.EntityManager.SetComponentData(settingsEntity, new TerrainStreamingSettings
        {
            loadRadiusTiles = 64,
            unloadRadiusTiles = 65,
            maxLoadsPerFrame = 4
        });

        builtTiles.Clear();
        builtMeshes.Clear();
        nextTileIndex = 0;
        totalCards = 0;
        startTime = EditorApplication.timeSinceStartup;
        phase = Phase.WaitingForTiles;
        SetStatus("running: loading tiles 0 of 0");
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        return "started";
    }

    public static void Cancel()
    {
        if (phase == Phase.Idle) return;
        Finish("failed: cancelled");
    }

    public static string AssignToRendererOfOpenScene()
    {
        if (EditorApplication.isPlaying) return "refused: leave play mode first";
        string path = SessionState.GetString(AssetPathSessionKey, "");
        if (string.IsNullOrEmpty(path)) path = TerrainTileAssets.TileFolderOfTheOpenWorld + "/Strategic/" + AssetFileName;
        GrassFarViewMeshSet set = AssetDatabase.LoadAssetAtPath<GrassFarViewMeshSet>(path);
        if (set == null) return "refused: no GrassFarViewMeshSet at " + path;
        GrassCarpetRenderer carpetRenderer = UnityEngine.Object.FindFirstObjectByType<GrassCarpetRenderer>(FindObjectsInactive.Include);
        if (carpetRenderer == null) return "refused: no GrassCarpetRenderer in the open scene";

        Undo.RecordObject(carpetRenderer, "Assign far view mesh set");
        carpetRenderer.farViewMeshSet = set;
        EditorUtility.SetDirty(carpetRenderer);
        UnityEngine.SceneManagement.Scene scene = carpetRenderer.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "assigned " + path + " (" + set.tiles.Count + " tiles) to " + carpetRenderer.name + " in " + scene.name;
    }

    static void Tick()
    {
        try
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || renderer == null)
            {
                Finish("failed: world or renderer disappeared");
                return;
            }
            switch (phase)
            {
                case Phase.WaitingForTiles: TickWaitingForTiles(world); break;
                case Phase.SettlingBeforeRefresh: TickSettlingBeforeRefresh(); break;
                case Phase.SettlingAfterRefresh: TickSettlingAfterRefresh(); break;
                case Phase.Building: TickBuilding(world); break;
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Finish("failed: " + exception.Message);
        }
    }

    static DynamicBuffer<TerrainTileEntry> FetchTileBuffer(World world)
    {
        EntityQuery query = world.EntityManager.CreateEntityQuery(typeof(TerrainStreamingSettings));
        Entity settingsEntity = query.GetSingletonEntity();
        return world.EntityManager.GetBuffer<TerrainTileEntry>(settingsEntity);
    }

    static void TickWaitingForTiles(World world)
    {
        if (EditorApplication.timeSinceStartup - startTime > LoadTimeoutSeconds)
        {
            Finish("failed: tiles did not all load within 900 seconds");
            return;
        }
        DynamicBuffer<TerrainTileEntry> tiles = FetchTileBuffer(world);
        int loadedCount = 0;
        for (int index = 0; index < tiles.Length; index++)
        {
            if (tiles[index].state == TerrainTileState.Loaded) loadedCount++;
        }
        SetStatus("running: loading tiles " + loadedCount + " of " + tiles.Length);
        if (tiles.Length == 0 || loadedCount < tiles.Length) return;
        phaseStartFrame = Time.frameCount;
        phase = Phase.SettlingBeforeRefresh;
    }

    static void TickSettlingBeforeRefresh()
    {
        SetStatus("running: settling before refresh");
        if (Time.frameCount - phaseStartFrame < SettleFramesBeforeRefresh) return;
        renderer.RefreshSettingsNow();
        phaseStartFrame = Time.frameCount;
        phase = Phase.SettlingAfterRefresh;
    }

    static void TickSettlingAfterRefresh()
    {
        SetStatus("running: settling after refresh");
        if (Time.frameCount - phaseStartFrame < SettleFramesAfterRefresh) return;
        phase = Phase.Building;
    }

    static void TickBuilding(World world)
    {
        DynamicBuffer<TerrainTileEntry> tiles = FetchTileBuffer(world);
        int tileCount = tiles.Length;
        int stopIndex = Math.Min(nextTileIndex + TilesBuiltPerTick, tileCount);
        for (; nextTileIndex < stopIndex; nextTileIndex++)
        {
            Unity.Mathematics.int2 coordinate = tiles[nextTileIndex].coordinate;
            Vector2Int tileCoordinate = new Vector2Int(coordinate.x, coordinate.y);
            Bounds worldBounds;
            int cardCount;
            Mesh mesh = renderer.BuildFarViewMeshForTile(tileCoordinate, out worldBounds, out cardCount);
            if (mesh == null) continue;
            mesh.name = "GrassFarView_" + tileCoordinate.x + "_" + tileCoordinate.y;
            builtMeshes.Add(mesh);
            builtTiles.Add(new GrassFarViewTileMesh { tileCoordinate = tileCoordinate, mesh = mesh, worldBounds = worldBounds });
            totalCards += cardCount;
        }
        SetStatus("running: building " + nextTileIndex + " of " + tileCount);
        if (nextTileIndex < tileCount) return;
        SaveAssetAndFinish();
    }

    static void SaveAssetAndFinish()
    {
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
        GrassFarViewMeshSet set = ScriptableObject.CreateInstance<GrassFarViewMeshSet>();
        set.tiles = new List<GrassFarViewTileMesh>(builtTiles);
        AssetDatabase.CreateAsset(set, assetPath);
        long totalBytes = 0;
        for (int index = 0; index < builtMeshes.Count; index++)
        {
            AssetDatabase.AddObjectToAsset(builtMeshes[index], set);
            totalBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(builtMeshes[index]);
        }
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        SessionState.SetString(AssetPathSessionKey, assetPath);
        double megabytes = totalBytes / 1048576.0;
        Finish("done " + assetPath + " tiles=" + builtTiles.Count + " cards=" + totalCards + " megabytes=" + megabytes.ToString("F1"));
    }

    static void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) Finish("failed: play mode ended");
    }

    static void Finish(string finalStatus)
    {
        if (phase == Phase.Idle) return;
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        try
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (hasRememberedSettings && world != null && world.IsCreated)
            {
                EntityQuery query = world.EntityManager.CreateEntityQuery(typeof(TerrainStreamingSettings));
                if (query.CalculateEntityCount() == 1)
                    world.EntityManager.SetComponentData(query.GetSingletonEntity(), rememberedSettings);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        hasRememberedSettings = false;
        TerrainPlatformProfile.SetMeasurementOverride(null);
        phase = Phase.Idle;
        renderer = null;
        builtTiles.Clear();
        builtMeshes.Clear();
        SetStatus(finalStatus);
        Debug.Log("GrassFarViewMeshBaker: " + finalStatus);
    }

    static void SetStatus(string status)
    {
        SessionState.SetString(StatusSessionKey, status);
    }
}
#endif
