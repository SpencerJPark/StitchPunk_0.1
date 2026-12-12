#if UNITY_EDITOR
using System;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Stitch Punk > Terrain > Create Test World: a copy of CampLoop with its tiles swapped for a fresh N x N grid
public static class TerrainTestWorldBuilder
{
    public const string TestWorldScenePath = "Assets/Scenes/Sandbox/TerrainWorld.unity";
    public const string TestWorldTileFolder = "Assets/Terrain/TestWorld";
    // CampLoop.unity was removed (4d6c660b); TerrainWorld carries the same atmosphere, lighting bridge and edge-tile setup.
    const string TemplateScenePath = "Assets/Scenes/Sandbox/TerrainWorld.unity";
    const string TerrainWorldRootName = "TerrainWorld";
    const string TileObjectPrefix = "Tile_";
    const string SharedSubSceneName = "TerrainWorld_Sub";
    const string SharedSubScenePath = "Assets/Scenes/SubScenes/TerrainWorld_Sub.unity";
    const string TestWorldSubSceneName = "TerrainWorld_Sub";
    const string TestWorldSubScenePath = "Assets/Scenes/SubScenes/TerrainWorld_Sub.unity";
    const string RequiredTileFolderPrefix = "Assets/Terrain/";

    public struct TerrainWorldBuildTarget
    {
        public string scenePath;
        public string tileFolder;
        public string subSceneName;
        public string subScenePath;
        public string progressTitle;
    }

    public static readonly TerrainWorldBuildTarget TestWorldTarget = new TerrainWorldBuildTarget
    {
        scenePath = TestWorldScenePath,
        tileFolder = TestWorldTileFolder,
        subSceneName = TestWorldSubSceneName,
        subScenePath = TestWorldSubScenePath,
        progressTitle = "Create Test World"
    };

    public static readonly TerrainWorldBuildTarget RandomWorldTarget = new TerrainWorldBuildTarget
    {
        scenePath = "Assets/Scenes/Sandbox/RandomWorld.unity",
        tileFolder = "Assets/Terrain/RandomWorld",
        subSceneName = "RandomWorld_Sub",
        subScenePath = "Assets/Scenes/SubScenes/RandomWorld_Sub.unity",
        progressTitle = "Create Random World"
    };

    static TerrainWorldBuildTarget activeTarget = TestWorldTarget;

    // Content steps read their folder and scene from here while a build runs
    public static TerrainWorldBuildTarget ActiveTarget
    {
        get { return activeTarget; }
        private set { activeTarget = value; }
    }

    [MenuItem("Stitch Punk/Terrain/Create Test World (7 x 7)")]
    static void CreateSevenBySevenFromMenu()
    {
        BuildFromMenu(7);
    }

    [MenuItem("Stitch Punk/Terrain/Create Test World (11 x 11)")]
    static void CreateElevenByElevenFromMenu()
    {
        BuildFromMenu(11);
    }

    static void BuildFromMenu(int tilesPerSide)
    {
        string message = "This builds a NEW scene at " + TestWorldScenePath + " (copied from CampLoop, replacing any earlier test world) "
            + "with a " + tilesPerSide + " x " + tilesPerSide + " grid of tiles under " + TestWorldTileFolder + ".\n\nCampLoop and its tiles are never touched.";
        if (!EditorUtility.DisplayDialog("Create Test World", message, "Create", "Cancel")) return;
        string report = BuildTestWorld(tilesPerSide, TerrainTestWorldContent.PopulateTestWorld);
        Debug.Log("[Terrain] " + report);
    }

    public static Vector2Int TileRangeForSide(int tilesPerSide)
    {
        int half = tilesPerSide / 2;
        return new Vector2Int(-half, half);
    }

    public static string BuildTestWorld(int tilesPerSide, Action<int> afterTilesCreated)
    {
        string buildReport = BuildWorld(TestWorldTarget, tilesPerSide, afterTilesCreated);
        if (!buildReport.StartsWith("World built") || EditorSceneManager.GetActiveScene().path != TestWorldTarget.scenePath) return buildReport;
        return buildReport + System.Environment.NewLine + AddGrassToOpenWorldAndReport();
    }

    // The end step of every generated world: per-tile palettes, then grass and weather, then the cover migration into the tile subscenes.
    // A REFUSED step is reported and does not stop the next one: a world without grass is still a usable world.
    public static string AddGrassToOpenWorldAndReport()
    {
        System.Text.StringBuilder report = new System.Text.StringBuilder();
        try
        {
            report.Append("Grass: palettes: ").AppendLine(GrassWorldSetup.WritePalettesIntoTileDataOfOpenWorldAndReport().Trim());
            report.Append("Grass: setup: ").AppendLine(GrassWorldSetup.AddGrassAndWeatherToOpenWorldAndReport().Trim());
            report.Append("Grass: migration: ").Append(GrassCoverBakedMigration.MigrateOpenWorldAndReport().Trim());
        }
        catch (Exception exception)
        {
            report.AppendLine().Append("Grass: FAILED after the world was built: ").Append(exception.Message);
        }
        return report.ToString();
    }

    public static string BuildWorld(TerrainWorldBuildTarget target, int tilesPerSide, Action<int> afterTilesCreated)
    {
        if (string.IsNullOrEmpty(target.tileFolder) || target.tileFolder == "Assets" || !target.tileFolder.StartsWith(RequiredTileFolderPrefix))
            return "Refused: the tile folder '" + target.tileFolder + "' must be under " + RequiredTileFolderPrefix + " because a build deletes it.";
        if (tilesPerSide < 1 || tilesPerSide % 2 == 0) return "Tiles per side must be a positive odd number.";
        // The build deletes the target's tile folder before copying, so a target that is the template would lose its tiles.
        if (target.scenePath == TemplateScenePath) return "Refused: " + target.scenePath + " is the template scene this build copies from.";
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return "Cancelled: the open scene was not saved.";

        ActiveTarget = target;
        TerrainTileAssets.RootFolderOverride = target.tileFolder;
        int tilesCreated = 0;
        try
        {
            TerrainBuildStageTimer.Mark("Copying the template scene");
            EditorUtility.DisplayProgressBar(target.progressTitle, "Copying the template scene", 0f);
            // Replacing a scene file that is open makes Unity ask "reload?" in a modal dialog, which stalls an unattended build.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.DeleteAsset(target.tileFolder)) AssetDatabase.Refresh();
            EnsureFolder(target.tileFolder);
            if (!AssetDatabase.CopyAsset(TemplateScenePath, target.scenePath)) return "Could not copy " + TemplateScenePath + " to " + target.scenePath;
            EditorSceneManager.OpenScene(target.scenePath, OpenSceneMode.Single);

            DetachCopiedTilesAndRoads();

            Vector2Int range = TileRangeForSide(tilesPerSide);
            int totalTiles = tilesPerSide * tilesPerSide;
            for (int tileZ = range.x; tileZ <= range.y; tileZ++)
            {
                for (int tileX = range.x; tileX <= range.y; tileX++)
                {
                    TerrainBuildStageTimer.Mark("Creating tile scenes");
                    EditorUtility.DisplayProgressBar(target.progressTitle, "Tile " + tileX + ", " + tileZ, tilesCreated / (float)totalTiles);
                    SubScene created = TerrainTileCreator.CreateTileScene(new Vector2Int(tileX, tileZ), TerrainSplatLayer.Grass);
                    if (created != null) tilesCreated++;
                }
            }

            if (afterTilesCreated != null)
            {
                TerrainBuildStageTimer.Mark("Adding content");
                EditorUtility.DisplayProgressBar(target.progressTitle, "Adding content", 1f);
                afterTilesCreated(tilesPerSide);
            }

            TerrainBuildStageTimer.Mark("Forking shared subscene");
            ForkSharedSubScene();
            TerrainBuildStageTimer.Mark("Adding fast travel");
            AddFastTravel();
            TerrainBuildStageTimer.Mark("Saving world scene and assets");
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
        }
        finally
        {
            TerrainTileAssets.RootFolderOverride = null;
            ActiveTarget = TestWorldTarget;
            EditorUtility.ClearProgressBar();
        }
        return "World built: " + tilesCreated + " tiles under " + target.tileFolder + ", scene " + target.scenePath;
    }

    // Fast travel = the zoomed-out miniature view. Only its ground is per world (the always-loaded strategic layer, baked here);
    // the camera rig builds itself on start from the CameraManager prefab's StrategicRigSettings.
    public static void AddFastTravel()
    {
        EditorApplication.ExecuteMenuItem("Stitch Punk/Terrain/Dev/Bake Strategic Layer");
        StrategicCameraRigBuilder.EnsureSharedRigSettings();
    }

    // The tile registry (TerrainWorldAuthoring.tiles) is serialized inside CampLoop_Sub, which CampLoop uses too: the test world gets its own copy
    // of that sub-scene, so filling in 49 tiles never changes CampLoop's nine.
    public static void ForkSharedSubScene()
    {
        SubScene subScene = null;
        foreach (SubScene candidate in UnityEngine.Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include))
        {
            if (candidate.gameObject.name == SharedSubSceneName || candidate.gameObject.name == ActiveTarget.subSceneName) { subScene = candidate; break; }
        }
        if (subScene == null)
        {
            Debug.LogWarning("[Terrain] Test world: no '" + SharedSubSceneName + "' SubScene to fork; the tile registry was not updated.");
            return;
        }

        if (subScene.gameObject.name == SharedSubSceneName)
        {
            AssetDatabase.DeleteAsset(ActiveTarget.subScenePath);
            if (!AssetDatabase.CopyAsset(SharedSubScenePath, ActiveTarget.subScenePath))
            {
                Debug.LogError("[Terrain] Test world: could not copy " + SharedSubScenePath + " to " + ActiveTarget.subScenePath);
                return;
            }
            SceneAsset copy = AssetDatabase.LoadAssetAtPath<SceneAsset>(ActiveTarget.subScenePath);
            SerializedObject serializedSubScene = new SerializedObject(subScene);
            SerializedProperty sceneAssetProperty = serializedSubScene.FindProperty("_SceneAsset");
            if (sceneAssetProperty == null)
            {
                Debug.LogError("[Terrain] Test world: SubScene has no _SceneAsset property in this Entities version.");
                return;
            }
            sceneAssetProperty.objectReferenceValue = copy;
            serializedSubScene.ApplyModifiedProperties();
            subScene.gameObject.name = ActiveTarget.subSceneName;
        }

        Unity.Scenes.Editor.SubSceneUtility.EditScene(subScene);
        UnityEngine.SceneManagement.Scene editingScene = subScene.EditingScene;
        if (!editingScene.IsValid() || !editingScene.isLoaded)
        {
            Debug.LogError("[Terrain] Test world: the forked sub-scene could not be opened for editing.");
            return;
        }
        foreach (GameObject rootObject in editingScene.GetRootGameObjects())
        {
            TerrainWorldAuthoring world = rootObject.GetComponentInChildren<TerrainWorldAuthoring>(true);
            if (world != null) TerrainWorldIndexBuilder.Refresh(world);
        }
        EditorSceneManager.SaveScene(editingScene);
    }

    // Only the scene's SubScene objects are removed; the tile scene assets of CampLoop stay on disk
    static void DetachCopiedTilesAndRoads()
    {
        foreach (GameObject rootObject in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (rootObject.name != TerrainWorldRootName) continue;
            for (int childIndex = rootObject.transform.childCount - 1; childIndex >= 0; childIndex--)
            {
                GameObject child = rootObject.transform.GetChild(childIndex).gameObject;
                if (child.name.StartsWith(TileObjectPrefix)) UnityEngine.Object.DestroyImmediate(child);
            }
        }
        foreach (TerrainRoad road in UnityEngine.Object.FindObjectsByType<TerrainRoad>(FindObjectsInactive.Include))
            UnityEngine.Object.DestroyImmediate(road.gameObject);
        foreach (TerrainRegion copiedRegion in UnityEngine.Object.FindObjectsByType<TerrainRegion>(FindObjectsInactive.Include))
            UnityEngine.Object.DestroyImmediate(copiedRegion.gameObject);
        // The template's own water, plateaus and forest areas belong to its layout, not to the world being built.
        foreach (TerrainRiver copiedRiver in UnityEngine.Object.FindObjectsByType<TerrainRiver>(FindObjectsInactive.Include))
            if (copiedRiver != null) UnityEngine.Object.DestroyImmediate(copiedRiver.gameObject);
        foreach (TerrainWaterBody copiedBody in UnityEngine.Object.FindObjectsByType<TerrainWaterBody>(FindObjectsInactive.Include))
            if (copiedBody != null) UnityEngine.Object.DestroyImmediate(copiedBody.gameObject);
        foreach (TerrainCrossing copiedCrossing in UnityEngine.Object.FindObjectsByType<TerrainCrossing>(FindObjectsInactive.Include))
            if (copiedCrossing != null) UnityEngine.Object.DestroyImmediate(copiedCrossing.gameObject);
        foreach (TerrainPlateau copiedPlateau in UnityEngine.Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Include))
            if (copiedPlateau != null) UnityEngine.Object.DestroyImmediate(copiedPlateau.gameObject);
        foreach (TerrainArea copiedArea in UnityEngine.Object.FindObjectsByType<TerrainArea>(FindObjectsInactive.Include))
            if (copiedArea != null) UnityEngine.Object.DestroyImmediate(copiedArea.gameObject);
    }

    static void EnsureFolder(string folderPath)
    {
        string[] segments = folderPath.Split('/');
        string builtPath = segments[0];
        for (int index = 1; index < segments.Length; index++)
        {
            string nextPath = builtPath + "/" + segments[index];
            if (!AssetDatabase.IsValidFolder(nextPath)) AssetDatabase.CreateFolder(builtPath, segments[index]);
            builtPath = nextPath;
        }
    }
}
#endif
