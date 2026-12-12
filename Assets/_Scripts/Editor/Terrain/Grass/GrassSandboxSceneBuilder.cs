#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds Assets/Scenes/Sandbox/GrassSandbox.unity additively: a 3x3 tile world with meadow, plateau + ramp, wheat field, road,
// twenty units, camera, light and the grass carpet. Never touches any scene it did not create.
public static class GrassSandboxSceneBuilder
{
    const string SandboxFolder = "Assets/Terrain/GrassSandbox";
    const string TileFolder = SandboxFolder + "/Tiles";
    const string ScenePath = "Assets/Scenes/Sandbox/GrassSandbox.unity";
    const string SourcePalettePath = "Assets/Terrain/Palettes/Palette_Grassland.asset";
    const string CliffStylePath = "Assets/ScriptableObjects/Terrain/CliffStyles/CliffStyle_Rock.asset";
    const string FollowCameraPrefabPath = "Assets/Prefabs/SetUp/FollowCamera.prefab";
    const string GrassLeafPath = "Assets/Textures/Terrain/PlantCards/grassleaf.png";
    const string MeadowFillPath = "Assets/Textures/Terrain/GroundFills/Fill_Meadow.png";
    const string AccentLeafPath = "Assets/Textures/Terrain/PlantAccents/accentleaf.png";
    const string TemplateScenePath = "Assets/Scenes/Sandbox/TerrainWorld.unity";
    const string TemplateGameplaySubSceneName = "TerrainWorld_Sub";
    const string SandboxSubScenePath = "Assets/Scenes/SubScenes/GrassSandbox_Sub.unity";
    const string SandboxSubSceneName = "GrassSandbox_Sub";
    const float PlateauHeightMetres = 3f;
    public const float RoadWidthMetresDefault = 4f;
    const float RoadStartX = -45f;
    const float RoadEndX = 45f;
    const float RoadSampleStepMetres = 1f;
    static int dirtRoadCellsPainted;
    const int UnitCount = 20;

    [MenuItem("Stitch Punk/Terrain/Dev/Grass Sandbox/Build GrassSandbox")]
    static void BuildFromMenu()
    {
        Debug.Log("[GrassSandbox] " + BuildAndReport());
    }

    public static string BuildAndReport()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: Editor is in or entering play mode.";

        Scene originalActiveScene = SceneManager.GetActiveScene();
        string refusal = CloseOrRefuseExistingSandboxScene();
        if (refusal != null) return refusal;

        StringBuilder report = new StringBuilder();
        string previousRootFolderOverride = TerrainTileAssets.RootFolderOverride;
        Dictionary<Scene, bool> foreignSceneDirtyBeforeRun = new Dictionary<Scene, bool>();
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(sceneIndex);
            if (loadedScene.path != ScenePath) foreignSceneDirtyBeforeRun[loadedScene] = loadedScene.isDirty;
        }
        HashSet<int> foreignRootsBeforeRun = new HashSet<int>();
        try
        {
            // A failed earlier run can leave a Tile_ SubScene object (and its TerrainWorld parent) in a foreign scene; remove those before the folder they point at is deleted.
            RemoveStraySandboxTileSubScenes(report);
            foreach (Scene foreignScene in foreignSceneDirtyBeforeRun.Keys)
                if (foreignScene.isLoaded) foreach (GameObject rootObject in foreignScene.GetRootGameObjects()) foreignRootsBeforeRun.Add(rootObject.GetEntityId().GetHashCode());
            if (AssetDatabase.IsValidFolder(SandboxFolder)) AssetDatabase.DeleteAsset(SandboxFolder);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SandboxSubScenePath) != null) AssetDatabase.DeleteAsset(SandboxSubScenePath);
            EnsureFolder(TileFolder);

            // The template is the playable world shell (managers, UI, camera, gameplay subscene); it is copied and the copy opened additively.
            if (!AssetDatabase.CopyAsset(TemplateScenePath, ScenePath)) throw new System.Exception("could not copy " + TemplateScenePath + " to " + ScenePath);
            Scene sandboxScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(sandboxScene);
            StripTemplateTerrainContent(sandboxScene, report);
            EditorSceneManager.SaveScene(sandboxScene, ScenePath);
            TerrainTileAssets.RootFolderOverride = TileFolder;

            TerrainPalette palette = CreatePalette(report);
            List<TerrainTile> tiles = CreateTiles(palette);
            report.AppendLine("tiles=" + tiles.Count + " under " + TileFolder);

            foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);
            CreatePlateauWithRamp(sandboxScene, report);
            foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);

            PaintWheatField(FindTile(tiles, Vector2Int.zero), report);
            dirtRoadCellsPainted = 0;
            CreateSandboxRoad(sandboxScene, tiles, report);
            EditorSceneManager.SaveScene(sandboxScene, ScenePath);
            foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);

            PlaceUnitMarker(FindTile(tiles, Vector2Int.zero), report);
            CreateSceneFurniture(sandboxScene, palette, tiles, report);

            int coverCellsTotal = 0, coverCellsGrass = 0, coverCellsBlockedByRoad = 0, coverCellsBlockedByOther = 0;
            foreach (TerrainTile tile in tiles)
            {
                GrassCoverGridBaker.BakeTile(tile);
                GrassCoverBakeStats bakeStats = GrassCoverGridBaker.LastTileStats;
                coverCellsTotal += bakeStats.totalCells;
                coverCellsGrass += bakeStats.grassCells;
                coverCellsBlockedByRoad += bakeStats.cellsBlockedByRoad;
                coverCellsBlockedByOther += bakeStats.cellsBlockedByOtherCauses;
            }
            report.AppendLine("grass cover grid baked on " + tiles.Count + " tiles");
            report.AppendLine("cover cells total=" + coverCellsTotal + " grass=" + coverCellsGrass + " blockedByRoad=" + coverCellsBlockedByRoad + " blockedByOther=" + coverCellsBlockedByOther);

            // Converting destroys the tile GameObjects (their scene closes), so nothing may touch the tiles list afterwards.
            int tileCount = tiles.Count;
            List<SubScene> tileSubScenes = new List<SubScene>();
            for (int tileIndex = 0; tileIndex < tileCount; tileIndex++)
            {
                // ConvertToTileScene opens a temporary additive scene (which becomes active) and closes it, after which Unity
                // falls back to another loaded scene and the function reads THAT as active. Sandbox at index 0 steers the fallback; the move below is the guarantee.
                EditorSceneManager.MoveSceneBefore(sandboxScene, SceneManager.GetSceneAt(0));
                SceneManager.SetActiveScene(sandboxScene);
                SubScene tileSubScene = TerrainTileCreator.ConvertToTileScene(tiles[tileIndex], false);
                if (tileSubScene == null) continue;
                MoveTileSubSceneIntoSandbox(tileSubScene, sandboxScene, foreignRootsBeforeRun);
                if (tileSubScene.gameObject.scene != sandboxScene) throw new System.Exception("tile SubScene " + tileSubScene.name + " landed in scene '" + tileSubScene.gameObject.scene.name + "' instead of the sandbox and could not be moved");
                tileSubScenes.Add(tileSubScene);
            }
            report.AppendLine("tiles converted to subscenes=" + tileSubScenes.Count + " (SubScene objects under TerrainWorld in the sandbox scene)");

            SceneManager.SetActiveScene(sandboxScene);
            ForkGameplaySubScene(sandboxScene, tileSubScenes, report);
            EditorSceneManager.SaveScene(sandboxScene, ScenePath);
            Unity.Scenes.Editor.SubSceneUtility.EditScene(tileSubScenes.ToArray());
            report.AppendLine("saved " + ScenePath + " (left loaded additively, tile subscenes opened for edit)");
            AppendSelfCheck(report, palette, tileSubScenes.Count, sandboxScene);
            report.AppendLine("reused: TerrainTileCreator.CreateTile/ConvertToTileScene, TerrainTileAssets, TerrainTileBuilder.Rebuild, EdgeRecreationScenes.CreatePlateau, TerrainTestWorldContent.CreateRoad, TerrainRoadBaker.BakeTile, TerrainCompositor.Composite, GrassCardShapeSetBuilder.Rebuild, GrassCoverGridBaker.BakeTile");
            report.AppendLine("MISSING: the zoomed-out view; run Stitch Punk/Terrain/Dev/Grass Sandbox/Add Zoomed-Out View with the sandbox as the active scene.");
            report.AppendLine("MISSING: wheat is hand paint (paintOverlay), not a TerrainArea recipe; units are one persistent spawn marker (spawns only at runtime once the tile subscene bakes). Play streams the tiles from the forked gameplay subscene " + SandboxSubSceneName + ".");
        }
        catch (System.Exception exception)
        {
            report.AppendLine("ERROR: " + exception.Message + "\n" + exception.StackTrace);
        }
        finally
        {
            TerrainTileAssets.RootFolderOverride = previousRootFolderOverride;
            try
            {
                RemoveStraySandboxTileSubScenes(report);
                RemoveEmptyTerrainWorldRootsCreatedByThisRun(foreignRootsBeforeRun);
                foreach (KeyValuePair<Scene, bool> sceneEntry in foreignSceneDirtyBeforeRun)
                    if (!sceneEntry.Value && sceneEntry.Key.isLoaded && sceneEntry.Key.isDirty) TryClearSceneDirtiness(sceneEntry.Key);
            }
            catch (System.Exception cleanupException)
            {
                report.AppendLine("ERROR during cleanup: " + cleanupException.Message);
            }
            if (originalActiveScene.IsValid() && originalActiveScene.isLoaded) SceneManager.SetActiveScene(originalActiveScene);
            report.AppendLine("SELFCHECK_FINAL " + DescribeActiveAndDirtyForeignScenes());
        }
        return report.ToString();
    }

    static string DescribeActiveAndDirtyForeignScenes()
    {
        List<string> dirtyForeignSceneNames = new List<string>();
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(sceneIndex);
            bool isOwnedScene = loadedScene.path == ScenePath || loadedScene.path == SandboxSubScenePath || loadedScene.path.StartsWith(TileFolder + "/");
            if (!isOwnedScene && loadedScene.isDirty) dirtyForeignSceneNames.Add(loadedScene.name);
        }
        return "activeScene=" + SceneManager.GetActiveScene().name + " dirtyNonSandboxScenes=[" + string.Join(",", dirtyForeignSceneNames) + "] (expected none)";
    }

    // Roots only can move between scenes, so a SubScene object under a TerrainWorld root takes the root's place: reparented under the sandbox's own TerrainWorld, or the whole root moves.
    static void MoveTileSubSceneIntoSandbox(SubScene tileSubScene, Scene sandboxScene, HashSet<int> foreignRootsBeforeRun)
    {
        GameObject subSceneObject = tileSubScene.gameObject;
        if (subSceneObject.scene == sandboxScene) return;
        Transform worldRoot = subSceneObject.transform.parent;
        Scene wrongScene = subSceneObject.scene;
        Transform sandboxWorldRoot = null;
        foreach (GameObject rootObject in sandboxScene.GetRootGameObjects())
            if (rootObject.name == worldRoot.name && rootObject.transform != worldRoot) sandboxWorldRoot = rootObject.transform;

        bool worldRootIsPreExistingForeign = foreignRootsBeforeRun.Contains(worldRoot.gameObject.GetEntityId().GetHashCode());
        if (sandboxWorldRoot == null && !worldRootIsPreExistingForeign)
        {
            // Root was created by ConvertToTileScene, so it moves whole.
            SceneManager.MoveGameObjectToScene(worldRoot.gameObject, sandboxScene);
            return;
        }
        if (sandboxWorldRoot == null)
        {
            GameObject newWorldRoot = new GameObject(worldRoot.name);
            SceneManager.MoveGameObjectToScene(newWorldRoot, sandboxScene);
            sandboxWorldRoot = newWorldRoot.transform;
        }
        subSceneObject.transform.SetParent(null, true);
        SceneManager.MoveGameObjectToScene(subSceneObject, sandboxScene);
        subSceneObject.transform.SetParent(sandboxWorldRoot, false);
        if (wrongScene.isLoaded && worldRoot.childCount == 0 && !foreignRootsBeforeRun.Contains(worldRoot.gameObject.GetEntityId().GetHashCode()))
            Object.DestroyImmediate(worldRoot.gameObject);
        EditorSceneManager.MarkSceneDirty(sandboxScene);
    }

    static void RemoveEmptyTerrainWorldRootsCreatedByThisRun(HashSet<int> foreignRootsBeforeRun)
    {
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(sceneIndex);
            if (loadedScene.path == ScenePath || loadedScene.path == SandboxSubScenePath || loadedScene.path.StartsWith(TileFolder + "/")) continue;
            foreach (GameObject rootObject in loadedScene.GetRootGameObjects())
            {
                bool createdByThisRun = !foreignRootsBeforeRun.Contains(rootObject.GetEntityId().GetHashCode());
                if (createdByThisRun && rootObject.name == "TerrainWorld" && rootObject.transform.childCount == 0) Object.DestroyImmediate(rootObject);
            }
        }
    }

    // Leftovers of an earlier failed run: SubScene objects in foreign scenes that point into the sandbox tile folder.
    static void RemoveStraySandboxTileSubScenes(StringBuilder report)
    {
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(sceneIndex);
            if (!loadedScene.isLoaded || loadedScene.path == ScenePath || loadedScene.path == SandboxSubScenePath || loadedScene.path.StartsWith(TileFolder + "/")) continue;
            foreach (GameObject rootObject in loadedScene.GetRootGameObjects())
            {
                foreach (SubScene strayCandidate in rootObject.GetComponentsInChildren<SubScene>(true))
                {
                    string subScenePath = strayCandidate.SceneAsset != null ? AssetDatabase.GetAssetPath(strayCandidate.SceneAsset) : "";
                    bool pointsIntoSandbox = subScenePath.StartsWith(TileFolder + "/") || (strayCandidate.SceneAsset == null && strayCandidate.name.StartsWith("Tile_"));
                    if (!pointsIntoSandbox) continue;
                    Transform strayParent = strayCandidate.transform.parent;
                    report.AppendLine("removed stray " + strayCandidate.name + " from scene " + loadedScene.name);
                    Object.DestroyImmediate(strayCandidate.gameObject);
                    if (strayParent != null && strayParent.childCount == 0 && strayParent.parent == null && strayParent.name == "TerrainWorld") Object.DestroyImmediate(strayParent.gameObject);
                }
            }
        }
    }

    // ClearSceneDirtiness is not public API in every Unity version, so it is looked up and skipped when absent.
    static void TryClearSceneDirtiness(Scene scene)
    {
        System.Reflection.MethodInfo clearMethod = typeof(EditorSceneManager).GetMethod("ClearSceneDirtiness", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (clearMethod != null) clearMethod.Invoke(null, new object[] { scene });
    }

    // Only clean scenes owned by the sandbox (its scene, its gameplay subscene, its tile scenes) are closed; anything of ours that is dirty stops the build.
    static string CloseOrRefuseExistingSandboxScene()
    {
        List<Scene> ownedScenes = new List<Scene>();
        Scene sandboxLoaded = default(Scene);
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(sceneIndex);
            bool isSandboxScene = loadedScene.path == ScenePath;
            bool isOwnedSubScene = loadedScene.path == SandboxSubScenePath || loadedScene.path.StartsWith(TileFolder + "/");
            if (!isSandboxScene && !isOwnedSubScene) continue;
            if (loadedScene.isDirty) return "REFUSED: " + loadedScene.path + " is loaded with unsaved changes; save or close it first.";
            if (isSandboxScene) sandboxLoaded = loadedScene;
            else ownedScenes.Add(loadedScene);
        }
        if (sandboxLoaded.IsValid())
        {
            if (SceneManager.sceneCount == 1) return "REFUSED: the sandbox is the only open scene, cannot close it.";
            if (SceneManager.GetActiveScene() == sandboxLoaded) return "REFUSED: the sandbox is the active scene; make another scene active first.";
        }
        foreach (Scene ownedScene in ownedScenes) EditorSceneManager.CloseScene(ownedScene, true);
        if (sandboxLoaded.IsValid()) EditorSceneManager.CloseScene(sandboxLoaded, true);

        // CreateTile reuses any tile found at the same coordinate in ANY loaded scene, so another open terrain scene would be rebuilt in place.
        if (Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include).Length > 0)
            return "REFUSED: TerrainTile objects exist in other loaded scenes (a tile subscene of another world is open); close them first.";
        return null;
    }

    static List<ComponentType> ComponentsInScene<ComponentType>(Scene scene) where ComponentType : Component
    {
        List<ComponentType> found = new List<ComponentType>();
        foreach (GameObject rootObject in scene.GetRootGameObjects()) found.AddRange(rootObject.GetComponentsInChildren<ComponentType>(true));
        return found;
    }

    static int DestroyOwningObjects<ComponentType>(Scene scene) where ComponentType : Component
    {
        int destroyedCount = 0;
        foreach (ComponentType component in ComponentsInScene<ComponentType>(scene))
        {
            if (component == null) continue;
            Object.DestroyImmediate(component.gameObject);
            destroyedCount++;
        }
        return destroyedCount;
    }

    // Removes the template's own test-world terrain content from the sandbox copy of the scene only; scene assets stay on disk.
    static void StripTemplateTerrainContent(Scene sandboxScene, StringBuilder report)
    {
        int removedCount = 0;
        foreach (SubScene subScene in ComponentsInScene<SubScene>(sandboxScene))
        {
            if (subScene == null) continue;
            string subSceneName = subScene.gameObject.name;
            if (!subSceneName.StartsWith("Tile_") && !subSceneName.StartsWith("Strategic_")) continue;
            Object.DestroyImmediate(subScene.gameObject);
            removedCount++;
        }
        removedCount += DestroyOwningObjects<TerrainRoad>(sandboxScene);
        removedCount += DestroyOwningObjects<TerrainRegion>(sandboxScene);
        removedCount += DestroyOwningObjects<TerrainRiver>(sandboxScene);
        removedCount += DestroyOwningObjects<TerrainWaterBody>(sandboxScene);
        removedCount += DestroyOwningObjects<TerrainCrossing>(sandboxScene);
        removedCount += DestroyOwningObjects<TerrainPlateau>(sandboxScene);
        removedCount += DestroyOwningObjects<TerrainArea>(sandboxScene);
        foreach (GameObject rootObject in sandboxScene.GetRootGameObjects())
        {
            bool isTemplateGround = rootObject.name == "GroundDecals" || rootObject.name == "StrategicZoomRig" || rootObject.name.StartsWith("Decal_");
            if (!isTemplateGround) continue;
            Object.DestroyImmediate(rootObject);
            removedCount++;
        }
        report.AppendLine("template scene copied to " + ScenePath + "; removed " + removedCount + " template terrain objects (tiles, strategic layer, roads, regions, water, plateaus, areas, decals)");
    }

    // The gameplay subscene holds the tile registry (TerrainWorldAuthoring) and streaming settings; it is forked so the template world keeps its own.
    static void ForkGameplaySubScene(Scene sandboxScene, List<SubScene> tileSubScenes, StringBuilder report)
    {
        SubScene gameplaySubScene = null;
        foreach (SubScene candidate in ComponentsInScene<SubScene>(sandboxScene))
            if (candidate.gameObject.name == TemplateGameplaySubSceneName) gameplaySubScene = candidate;
        if (gameplaySubScene == null)
        {
            report.AppendLine("MISSING: no '" + TemplateGameplaySubSceneName + "' SubScene in the template copy; the sandbox has no gameplay world and will not stream tiles.");
            return;
        }
        string sourceScenePath = AssetDatabase.GetAssetPath(gameplaySubScene.SceneAsset);
        if (!AssetDatabase.CopyAsset(sourceScenePath, SandboxSubScenePath)) throw new System.Exception("could not copy " + sourceScenePath + " to " + SandboxSubScenePath);
        gameplaySubScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(SandboxSubScenePath);
        gameplaySubScene.gameObject.name = SandboxSubSceneName;
        EditorSceneManager.MarkSceneDirty(sandboxScene);

        Unity.Scenes.Editor.SubSceneUtility.EditScene(gameplaySubScene);
        Scene editingScene = gameplaySubScene.EditingScene;
        if (!editingScene.IsValid() || !editingScene.isLoaded) throw new System.Exception("the forked gameplay subscene could not be opened for editing");

        List<TerrainTileSceneRef> registry = new List<TerrainTileSceneRef>();
        foreach (SubScene tileSubScene in tileSubScenes)
        {
            string[] nameParts = tileSubScene.gameObject.name.Split('_');
            registry.Add(new TerrainTileSceneRef
            {
                coordinate = new Vector2Int(int.Parse(nameParts[1]), int.Parse(nameParts[2])),
                sceneGuid = tileSubScene.SceneGUID.ToString()
            });
        }
        registry.Sort((TerrainTileSceneRef left, TerrainTileSceneRef right) =>
            left.coordinate.y != right.coordinate.y ? left.coordinate.y.CompareTo(right.coordinate.y) : left.coordinate.x.CompareTo(right.coordinate.x));

        int worldsFilled = 0;
        foreach (TerrainWorldAuthoring world in ComponentsInScene<TerrainWorldAuthoring>(editingScene))
        {
            world.tiles = registry;
            EditorUtility.SetDirty(world);
            worldsFilled++;
        }
        EditorSceneManager.MarkSceneDirty(editingScene);
        EditorSceneManager.SaveScene(editingScene);
        report.AppendLine("gameplay subscene forked to " + SandboxSubScenePath + "; tile registry filled on " + worldsFilled + " TerrainWorldAuthoring with " + registry.Count + " tiles");
    }

    static void AppendSelfCheck(StringBuilder report, TerrainPalette palette, int tileScenesCreated, Scene sandboxScene)
    {
        GrassCardShapeSet shapeSet = palette.grass.grassCover != null ? palette.grass.grassCover.shapeSet : null;
        int spriteCount = -1;
        if (shapeSet != null) spriteCount = (shapeSet.shapeSprites != null ? shapeSet.shapeSprites.Length : 0) + (shapeSet.accentSprites != null ? shapeSet.accentSprites.Length : 0);
        int tilesFindable = 0;
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
            if (tile.gameObject.scene.path.StartsWith(TileFolder + "/")) tilesFindable++;
        int worldAuthoringCount = 0;
        int registryTileCount = 0;
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(sceneIndex);
            if (loadedScene.path != SandboxSubScenePath) continue;
            foreach (TerrainWorldAuthoring world in ComponentsInScene<TerrainWorldAuthoring>(loadedScene))
            {
                worldAuthoringCount++;
                registryTileCount += world.tiles.Count;
            }
        }
        HashSet<Vector2Int> distinctTileCoordinates = new HashSet<Vector2Int>();
        int tileDataAssetCount = 0;
        foreach (string tileDataGuid in AssetDatabase.FindAssets("t:TerrainTileData", new[] { TileFolder }))
        {
            TerrainTileData tileDataAsset = AssetDatabase.LoadAssetAtPath<TerrainTileData>(AssetDatabase.GUIDToAssetPath(tileDataGuid));
            if (tileDataAsset == null) continue;
            tileDataAssetCount++;
            distinctTileCoordinates.Add(tileDataAsset.coordinate);
        }
        if (distinctTileCoordinates.Count != tileScenesCreated || tileDataAssetCount != tileScenesCreated)
            report.AppendLine("ERROR: tile data coordinates are not distinct: distinct=" + distinctTileCoordinates.Count + " dataAssets=" + tileDataAssetCount + " tiles=" + tileScenesCreated);
        Color grassBase = palette.grass.grassCover != null ? palette.grass.grassCover.toneBase : Color.magenta;
        report.AppendLine("SELFCHECK tileCoordinatesDistinct=" + distinctTileCoordinates.Count + " dirt road cells painted=" + dirtRoadCellsPainted + " sprites=" + spriteCount + " slices=" + (shapeSet != null ? shapeSet.TotalSliceCount : -1) + " builtArray!=null " + (shapeSet != null && shapeSet.builtArray != null)
            + " | tileScenes=" + tileScenesCreated + " TerrainTile findable=" + tilesFindable + " | worldAuthoring=" + worldAuthoringCount + " registryTiles=" + registryTileCount
            + " | expected grass toneBase=#" + ColorUtility.ToHtmlStringRGB(grassBase) + " | sandbox scene loaded=" + sandboxScene.isLoaded + " | " + DescribeActiveAndDirtyForeignScenes());
    }

    static void StampUncompressedDefaultPlatform(TextureImporter importer)
    {
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        TextureImporterPlatformSettings defaultSettings = importer.GetDefaultPlatformTextureSettings();
        defaultSettings.format = TextureImporterFormat.Automatic;
        defaultSettings.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SetPlatformTextureSettings(defaultSettings);
    }

    // Sprite import settings the shape set array builder needs: a Sprite sub-asset, point filtered, uncompressed, straight alpha.
    internal static Sprite ImportAsSpriteAndLoad(string texturePath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        if (importer == null) return null;
        bool needsReimport = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single
            || importer.filterMode != FilterMode.Point || importer.textureCompression != TextureImporterCompression.Uncompressed || !importer.alphaIsTransparency;
        if (needsReimport)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.isReadable = true;
            StampUncompressedDefaultPlatform(importer);
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(texturePath);
    }

    internal static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;
        int lastSlash = folderPath.LastIndexOf('/');
        string parentFolder = folderPath.Substring(0, lastSlash);
        EnsureFolder(parentFolder);
        AssetDatabase.CreateFolder(parentFolder, folderPath.Substring(lastSlash + 1));
    }

    static Color ColourFromHtml(string htmlColour)
    {
        Color parsed;
        ColorUtility.TryParseHtmlString(htmlColour, out parsed);
        return parsed;
    }

    static Color ScaleValueAndBoostSaturation(Color source, float valueScale, float saturationScale)
    {
        Color.RGBToHSV(source, out float hue, out float saturation, out float value);
        return Color.HSVToRGB(hue, Mathf.Clamp01(saturation * saturationScale), Mathf.Clamp01(value * valueScale));
    }

    // Mean of the texture's sRGB pixels via a blit (the import is not CPU-readable); fallback when it cannot load.
    static Color MeasureMeanColourOfTexture(string texturePath, Color fallback)
    {
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (texture == null) return fallback;
        RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previousActive = RenderTexture.active;
        Graphics.Blit(texture, target);
        RenderTexture.active = target;
        Texture2D readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false, false);
        readable.ReadPixels(new Rect(0f, 0f, texture.width, texture.height), 0, 0);
        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(target);
        Color32[] pixels = readable.GetPixels32();
        Object.DestroyImmediate(readable);
        double red = 0.0, green = 0.0, blue = 0.0;
        for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            red += pixels[pixelIndex].r;
            green += pixels[pixelIndex].g;
            blue += pixels[pixelIndex].b;
        }
        float count = pixels.Length * 255f;
        return new Color((float)(red / count), (float)(green / count), (float)(blue / count), 1f);
    }

    static GrassCoverSettings CreateCoverSettings(string assetName, GrassCardShapeSet shapeSet, bool wheat)
    {
        GrassCoverSettings settings = ScriptableObject.CreateInstance<GrassCoverSettings>();
        settings.shapeSet = shapeSet;
        ApplyCoverDials(settings, wheat);
        AssetDatabase.CreateAsset(settings, SandboxFolder + "/" + assetName + ".asset");
        AssetDatabase.SaveAssetIfDirty(settings);
        return settings;
    }

    internal static void ApplyCoverDials(GrassCoverSettings settings, bool wheat)
    {
        if (wheat)
        {
            settings.cardsPerSquareMetre = 6f;
            settings.cardWidthMetres = 0.6f;
            settings.cardHeightMetres = 1.75f;
            settings.farViewWidthScale = 1.3f;
            settings.farViewHeightScale = 0.7f;
            settings.maxBendDegrees = 25f;
            settings.pressChannel = GrassPressChannel.SlowA;
            settings.recoverySeconds = 90f;
            settings.accentChance = 0f;
            settings.plantKind = GrassPlantKind.Wheat;
            settings.toneDark = ColourFromHtml("#a8812a");
            settings.toneBase = ColourFromHtml("#c9a23a");
            settings.toneLight = ColourFromHtml("#e3c25a");
        }
        else
        {
            settings.cardsPerSquareMetre = 8f;
            settings.cardWidthMetres = 0.5f;
            settings.cardHeightMetres = 0.5f;
            settings.maxBendDegrees = 60f;
            settings.pressChannel = GrassPressChannel.FastB;
            settings.recoverySeconds = 0.5f;
            settings.accentChance = 1f / 60f;
            settings.plantKind = GrassPlantKind.Grass;
            // Light tone = mean of the meadow palette fill (measured ~ (105,129,67)); base and dark are the same hue,
            // 10% more saturated, value x0.85 and x0.70.
            Color meadowMean = MeasureMeanColourOfTexture(MeadowFillPath, ColourFromHtml("#698143"));
            settings.toneLight = meadowMean;
            settings.toneBase = ScaleValueAndBoostSaturation(meadowMean, 0.85f, 1.1f);
            settings.toneDark = ScaleValueAndBoostSaturation(meadowMean, 0.70f, 1.1f);
        }
        settings.windFramesPerSecond = 3f;
    }

    static Texture2D CreateWheatGroundTexture()
    {
        const int Resolution = 64;
        Color32[] pixels = new Color32[Resolution * Resolution];
        System.Random random = new System.Random(7);
        for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            float shade = 0.85f + (float)random.NextDouble() * 0.15f;
            pixels[pixelIndex] = new Color32((byte)(200 * shade), (byte)(165 * shade), (byte)(70 * shade), 255);
        }
        string texturePath = SandboxFolder + "/T_WheatGround.png";
        TerrainSplatCodec.WritePng(texturePath, pixels, Resolution, false);
        // WritePng stamps a data texture (linear, clamped); this is a tiled albedo, and an explicit uncompressed default platform clears the BC7 mismatch warning.
        TextureImporter wheatImporter = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        if (wheatImporter != null)
        {
            wheatImporter.textureType = TextureImporterType.Default;
            wheatImporter.sRGBTexture = true;
            wheatImporter.wrapMode = TextureWrapMode.Repeat;
            wheatImporter.filterMode = FilterMode.Bilinear;
            wheatImporter.mipmapEnabled = true;
            StampUncompressedDefaultPlatform(wheatImporter);
            wheatImporter.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
    }

    static TerrainPalette CreatePalette(StringBuilder report)
    {
        GrassCardShapeSet shapeSet = ScriptableObject.CreateInstance<GrassCardShapeSet>();
        AssetDatabase.CreateAsset(shapeSet, SandboxFolder + "/GrassCardShapeSet_Sandbox.asset");
        Sprite grassLeaf = ImportAsSpriteAndLoad(GrassLeafPath);
        Sprite accentLeaf = ImportAsSpriteAndLoad(AccentLeafPath);
        if (grassLeaf == null || accentLeaf == null) report.AppendLine("WARNING: grassleaf/accentleaf PNG is not imported as a Sprite; shape set is empty.");
        shapeSet.shapeSprites = grassLeaf != null ? new Sprite[] { grassLeaf } : new Sprite[0];
        shapeSet.accentSprites = accentLeaf != null ? new Sprite[] { accentLeaf } : new Sprite[0];
        EditorUtility.SetDirty(shapeSet);
        bool shapeSetBuilt = GrassCardShapeSetBuilder.Rebuild(shapeSet);
        report.AppendLine("shape set built=" + shapeSetBuilt);

        GrassCardShapeSet wheatShapeSet = ScriptableObject.CreateInstance<GrassCardShapeSet>();
        AssetDatabase.CreateAsset(wheatShapeSet, SandboxFolder + "/GrassCardShapeSet_Wheat.asset");
        wheatShapeSet.shapeSprites = GenerateAndLoadWheatSprites(SandboxFolder);
        wheatShapeSet.farViewSprites = GenerateAndLoadWheatFarViewSprites(SandboxFolder);
        wheatShapeSet.accentSprites = new Sprite[0];
        EditorUtility.SetDirty(wheatShapeSet);
        bool wheatShapeSetBuilt = GrassCardShapeSetBuilder.Rebuild(wheatShapeSet);
        report.AppendLine("wheat shape set built=" + wheatShapeSetBuilt);

        GrassCoverSettings grassSettings = CreateCoverSettings("GrassCover_Meadow", shapeSet, false);
        GrassCoverSettings wheatSettings = CreateCoverSettings("GrassCover_Wheat", wheatShapeSet, true);

        string palettePath = SandboxFolder + "/Palette_GrassSandbox.asset";
        AssetDatabase.CopyAsset(SourcePalettePath, palettePath);
        TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(palettePath);
        palette.grass.grassCover = grassSettings;
        palette.special1.layerTexture = CreateWheatGroundTexture();
        palette.special1.tileSizeMetres = 6f;
        palette.special1.grassCover = wheatSettings;
        EditorUtility.SetDirty(palette);
        AssetDatabase.SaveAssetIfDirty(palette);
        report.AppendLine("assets: " + palettePath + ", GrassCover_Meadow, GrassCover_Wheat, GrassCardShapeSet_Sandbox, GrassCardShapeSet_Wheat, Wheat_Stalks_A..D.png, T_WheatGround.png");
        return palette;
    }

    internal static Sprite[] GenerateAndLoadWheatSprites(string folder)
    {
        return LoadSpritesAt(GrassWheatSpriteGenerator.GenerateInto(folder));
    }

    internal static Sprite[] GenerateAndLoadWheatFarViewSprites(string folder)
    {
        return LoadSpritesAt(GrassWheatSpriteGenerator.GenerateFarViewInto(folder));
    }

    static Sprite[] LoadSpritesAt(string[] wheatSpritePaths)
    {
        List<Sprite> loadedSprites = new List<Sprite>();
        for (int pathIndex = 0; pathIndex < wheatSpritePaths.Length; pathIndex++)
        {
            Sprite wheatSprite = AssetDatabase.LoadAssetAtPath<Sprite>(wheatSpritePaths[pathIndex]);
            if (wheatSprite != null) loadedSprites.Add(wheatSprite);
        }
        return loadedSprites.ToArray();
    }

    // The build strips the template's far view (its ground belonged to the template world); this bakes the sandbox's own.
    [MenuItem("Stitch Punk/Terrain/Dev/Grass Sandbox/Add Zoomed-Out View")]
    public static void AddZoomedOutViewMenu()
    {
        Debug.Log("[GrassSandbox] " + AddZoomedOutViewAndReport());
    }

    public static string AddZoomedOutViewAndReport()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: Editor is in or entering play mode.";
        Scene sandboxScene = SceneManager.GetActiveScene();
        if (sandboxScene.path != ScenePath) return "REFUSED: open " + ScenePath + " as the active scene first.";

        TerrainTestWorldBuilder.AddFastTravel();
        int farViewChunkCount = 0;
        foreach (SubScene subScene in ComponentsInScene<SubScene>(sandboxScene))
            if (subScene != null && subScene.gameObject.name.StartsWith("Strategic_")) farViewChunkCount++;
        EditorSceneManager.MarkSceneDirty(sandboxScene);
        bool saved = EditorSceneManager.SaveScene(sandboxScene);
        return "far view chunks: " + farViewChunkCount + ", scene saved: " + saved;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Grass Sandbox/Refresh Wheat Assets")]
    public static void RefreshWheatAssetsMenu()
    {
        Debug.Log("[GrassSandbox] " + RefreshWheatAssetsAndReport());
    }

    public static string RefreshWheatAssetsAndReport()
    {
        string shapeSetPath = SandboxFolder + "/GrassCardShapeSet_Wheat.asset";
        string coverPath = SandboxFolder + "/GrassCover_Wheat.asset";
        GrassCardShapeSet shapeSet = AssetDatabase.LoadAssetAtPath<GrassCardShapeSet>(shapeSetPath);
        GrassCoverSettings cover = AssetDatabase.LoadAssetAtPath<GrassCoverSettings>(coverPath);
        if (cover == null)
        {
            return "REFUSED: missing " + coverPath + "; build the sandbox first.";
        }
        if (shapeSet == null)
        {
            shapeSet = ScriptableObject.CreateInstance<GrassCardShapeSet>();
            AssetDatabase.CreateAsset(shapeSet, shapeSetPath);
        }
        cover.shapeSet = shapeSet;

        Sprite[] wheatSprites = GenerateAndLoadWheatSprites(SandboxFolder);
        shapeSet.shapeSprites = wheatSprites;
        shapeSet.accentSprites = new Sprite[0];
        EditorUtility.SetDirty(shapeSet);
        bool shapeSetBuilt = GrassCardShapeSetBuilder.Rebuild(shapeSet);

        ApplyCoverDials(cover, true);
        EditorUtility.SetDirty(cover);
        AssetDatabase.SaveAssetIfDirty(shapeSet);
        AssetDatabase.SaveAssetIfDirty(cover);

        return "wheat sprites=" + wheatSprites.Length + ", slices=" + shapeSet.shapeSprites.Length
            + ", shape set built=" + shapeSetBuilt + ", builtArray != null: " + (shapeSet.builtArray != null)
            + ", cards/m2=" + cover.cardsPerSquareMetre + ", width=" + cover.cardWidthMetres
            + ", height=" + cover.cardHeightMetres + ", maxBend=" + cover.maxBendDegrees
            + ", pressChannel=" + cover.pressChannel + ", recoverySeconds=" + cover.recoverySeconds;
    }

    static List<TerrainTile> CreateTiles(TerrainPalette palette)
    {
        List<TerrainTile> tiles = new List<TerrainTile>();
        for (int coordinateZ = -1; coordinateZ <= 1; coordinateZ++)
        {
            for (int coordinateX = -1; coordinateX <= 1; coordinateX++)
            {
                TerrainTile tile = TerrainTileCreator.CreateTile(new Vector2Int(coordinateX, coordinateZ), TerrainSplatLayer.Grass);
                tile.palette = palette;
                MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
                if (tileRenderer != null && tileRenderer.sharedMaterial != null)
                {
                    palette.ApplyToMaterial(tileRenderer.sharedMaterial);
                    EditorUtility.SetDirty(tileRenderer.sharedMaterial);
                }
                EditorUtility.SetDirty(tile);
                tiles.Add(tile);
            }
        }
        return tiles;
    }

    static TerrainTile FindTile(List<TerrainTile> tiles, Vector2Int coordinate)
    {
        foreach (TerrainTile tile in tiles) if (tile.tileCoordinate == coordinate) return tile;
        return null;
    }

    static void CreatePlateauWithRamp(Scene sandboxScene, StringBuilder report)
    {
        GameObject plateausRoot = new GameObject("Plateaus");
        SceneManager.MoveGameObjectToScene(plateausRoot, sandboxScene);
        TerrainCliffStyle cliffStyle = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(CliffStylePath);
        List<Vector2> corners = new List<Vector2>
        {
            new Vector2(-34f, 15f), new Vector2(-8f, 15f), new Vector2(-8f, 38f), new Vector2(-34f, 38f)
        };
        TerrainPlateau plateau = EdgeRecreationScenes.CreatePlateau("SandboxPlateau", plateausRoot.transform, corners, PlateauHeightMetres, cliffStyle);

        GameObject rampObject = new GameObject("Ramp");
        rampObject.transform.SetParent(plateau.transform, false);
        TerrainRamp ramp = rampObject.AddComponent<TerrainRamp>();
        ramp.controlEdgeIndex = 0;
        ramp.alongEdge01 = 0.5f;
        ramp.widthMetres = 6f;
        ramp.runMetres = PlateauHeightMetres * 3f;
        ramp.protrudes = true;
        report.AppendLine("plateau h=" + PlateauHeightMetres + " m with ramp on edge 0; cliffStyle " + (cliffStyle != null ? cliffStyle.name : "MISSING"));
    }

    // GrassLookCapture mirrors this formula.
    public static float RoadCentreLineZ(float worldX)
    {
        return -3f + 4f * Mathf.Sin(worldX * 0.08f);
    }

    public static Vector3[] RoadCentreLinePoints()
    {
        int segmentCount = Mathf.RoundToInt((RoadEndX - RoadStartX) / RoadSampleStepMetres);
        Vector3[] points = new Vector3[segmentCount + 1];
        for (int pointIndex = 0; pointIndex <= segmentCount; pointIndex++)
        {
            float worldX = RoadStartX + pointIndex * RoadSampleStepMetres;
            points[pointIndex] = new Vector3(worldX, 0f, RoadCentreLineZ(worldX));
        }
        return points;
    }

    static float DistanceToSegmentXZ(float pointX, float pointZ, Vector3 segmentStart, Vector3 segmentEnd)
    {
        float segmentX = segmentEnd.x - segmentStart.x;
        float segmentZ = segmentEnd.z - segmentStart.z;
        float lengthSquared = segmentX * segmentX + segmentZ * segmentZ;
        float along = lengthSquared > 0f ? Mathf.Clamp01(((pointX - segmentStart.x) * segmentX + (pointZ - segmentStart.z) * segmentZ) / lengthSquared) : 0f;
        float deltaX = pointX - (segmentStart.x + segmentX * along);
        float deltaZ = pointZ - (segmentStart.z + segmentZ * along);
        return Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
    }

    static void CreateSandboxRoad(Scene sandboxScene, List<TerrainTile> tiles, StringBuilder report)
    {
        GameObject rootObject = new GameObject("Roads");
        SceneManager.MoveGameObjectToScene(rootObject, sandboxScene);
        GameObject roadObject = new GameObject("SandboxRoad");
        roadObject.transform.SetParent(rootObject.transform, false);
        TerrainRoad road = roadObject.AddComponent<TerrainRoad>();
        UnityEngine.Splines.Spline spline = road.Container.Spline;
        spline.Clear();

        Vector3[] centreLinePoints = RoadCentreLinePoints();
        int knotCount = 0;
        for (int pointIndex = 0; pointIndex < centreLinePoints.Length; pointIndex += 8)
        {
            AddRoadKnot(spline, centreLinePoints[pointIndex], tiles);
            knotCount++;
        }
        int lastPointIndex = centreLinePoints.Length - 1;
        if (lastPointIndex % 8 != 0)
        {
            AddRoadKnot(spline, centreLinePoints[lastPointIndex], tiles);
            knotCount++;
        }

        string profilePath = SandboxFolder + "/SandboxRoadProfile.asset";
        TerrainRoadProfile profile = AssetDatabase.LoadAssetAtPath<TerrainRoadProfile>(profilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<TerrainRoadProfile>();
            profile.widthMetres = RoadWidthMetresDefault;
            profile.surfaceLayer = TerrainSplatLayer.Dirt;
            profile.carveHeight = false;
            profile.edgeNoiseMetres = 0f;
            profile.shoulderMetres = 2f;
            profile.ribbonStyle = null;
            AssetDatabase.CreateAsset(profile, profilePath);
            AssetDatabase.SaveAssets();
        }
        road.profile = profile;
        road.widthOverrideMetres = RoadWidthMetresDefault;
        road.priority = 0;

        List<TerrainRoadStamp> stamps = new List<TerrainRoadStamp>();
        stamps.Add(TerrainRoadBaker.StampFromRoad(road));
        foreach (TerrainTile tile in tiles) TerrainRoadBaker.BakeTile(tile, stamps);
        report.AppendLine("road: real TerrainRoad 'Roads/SandboxRoad' in the sandbox scene, " + knotCount + " knots, width " + RoadWidthMetresDefault + " m, baked via TerrainRoadBaker.BakeTile; composite draws it as the Dirt layer");
    }

    static void AddRoadKnot(UnityEngine.Splines.Spline spline, Vector3 point, List<TerrainTile> tiles)
    {
        float groundHeight = 0f;
        TerrainTile containingTile = FindTile(tiles, TerrainTile.CoordinateContaining(new Vector3(point.x, 0f, point.z)));
        if (containingTile != null && containingTile.tileData != null)
            groundHeight = containingTile.tileData.SampleBilinear(point.x, point.z) + TerrainTileCreator.GroundTopHeight;
        spline.Add(new Unity.Mathematics.float3(point.x, groundHeight, point.z), UnityEngine.Splines.TangentMode.AutoSmooth);
    }

    // Merges into the existing overlay (wheat) and lets Composite draw the grass/dirt border like any two ground layers.
    public static void PaintDirtRoadAlongPolyline(TerrainTile tile, Vector3[] centreLinePoints, float widthMetres)
    {
        int resolution = TerrainTileAssets.MaskResolutionFor(tile);
        string overlayPath = TerrainTileAssets.PaintOverlayPath(tile.tileCoordinate);
        Color32[] overlay = new Color32[resolution * resolution];
        if (System.IO.File.Exists(overlayPath))
        {
            int existingResolution;
            Color32[] existing = TerrainSplatCodec.ReadPng(overlayPath, out existingResolution);
            if (existingResolution == resolution) overlay = existing;
        }
        Color32 dirtColour = TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Dirt);
        dirtColour.a = 255;
        float halfWidthMetres = widthMetres * 0.5f;
        float texelSizeMetres = TerrainTile.TileSizeMetres / resolution;
        float tileMinX = tile.tileCoordinate.x * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        float tileMinZ = tile.tileCoordinate.y * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        int paintedTexelCount = 0;
        for (int texelY = 0; texelY < resolution; texelY++)
        {
            float worldZ = tileMinZ + (texelY + 0.5f) * texelSizeMetres;
            for (int texelX = 0; texelX < resolution; texelX++)
            {
                float worldX = tileMinX + (texelX + 0.5f) * texelSizeMetres;
                float nearestDistance = float.MaxValue;
                for (int segmentIndex = 0; segmentIndex < centreLinePoints.Length - 1; segmentIndex++)
                {
                    float distance = DistanceToSegmentXZ(worldX, worldZ, centreLinePoints[segmentIndex], centreLinePoints[segmentIndex + 1]);
                    if (distance < nearestDistance) nearestDistance = distance;
                }
                if (nearestDistance > halfWidthMetres) continue;
                overlay[texelY * resolution + texelX] = dirtColour;
                paintedTexelCount++;
            }
        }
        if (paintedTexelCount == 0) return;
        TerrainSplatCodec.WritePng(overlayPath, overlay, resolution, false);
        tile.tileData.paintOverlay = AssetDatabase.LoadAssetAtPath<Texture2D>(overlayPath);
        TerrainCompositor.Composite(tile);
        EditorUtility.SetDirty(tile.tileData);
        dirtRoadCellsPainted += paintedTexelCount;
    }

    static void PaintWheatField(TerrainTile tile, StringBuilder report)
    {
        int resolution = TerrainTileAssets.MaskResolutionFor(tile);
        Color32[] overlay = new Color32[resolution * resolution];
        Color32 wheatColour = TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Special1);
        wheatColour.a = 255;
        float texelSizeMetres = TerrainTile.TileSizeMetres / resolution;
        float tileMinX = tile.tileCoordinate.x * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        float tileMinZ = tile.tileCoordinate.y * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        for (int texelY = 0; texelY < resolution; texelY++)
        {
            for (int texelX = 0; texelX < resolution; texelX++)
            {
                float worldX = tileMinX + (texelX + 0.5f) * texelSizeMetres;
                float worldZ = tileMinZ + (texelY + 0.5f) * texelSizeMetres;
                bool insideField = worldX >= 12f && worldX <= 44f && worldZ >= -40f && worldZ <= -12f;
                if (insideField) overlay[texelY * resolution + texelX] = wheatColour;
            }
        }
        string overlayPath = TerrainTileAssets.PaintOverlayPath(tile.tileCoordinate);
        TerrainSplatCodec.WritePng(overlayPath, overlay, resolution, false);
        tile.tileData.paintOverlay = AssetDatabase.LoadAssetAtPath<Texture2D>(overlayPath);
        TerrainCompositor.Composite(tile);
        EditorUtility.SetDirty(tile.tileData);
        report.AppendLine("wheat field painted as Special1 on tile (0,0), x 12..44 z -40..-12");
    }

    static void PlaceUnitMarker(TerrainTile tile, StringBuilder report)
    {
        Vector3 position = new Vector3(-5f, 0f, -22f);
        float groundHeight = tile.tileData.SampleBilinear(position.x, position.z) + TerrainTileCreator.GroundTopHeight;
        GameObject markerObject = new GameObject("SandboxUnits");
        markerObject.transform.SetParent(tile.transform, false);
        markerObject.transform.position = new Vector3(position.x, groundHeight, position.z);
        TerrainSpawnMarkerAuthoring marker = markerObject.AddComponent<TerrainSpawnMarkerAuthoring>();
        marker.unitType = UnitType.MaleCitizen;
        marker.count = UnitCount;
        marker.radiusMetres = 14f;
        marker.persistent = true;
        marker.respawnAfterGameDays = 0f;
        report.AppendLine("units: 1 persistent spawn marker, " + UnitCount + " MaleCitizen, radius 14 m at (-5,-22), child of tile (0,0)");
    }

    static void CreateSceneFurniture(Scene sandboxScene, TerrainPalette palette, List<TerrainTile> tiles, StringBuilder report)
    {
        // The template copy already carries a camera, sun, grade and weather bridge; only what it lacks is added.
        if (ComponentsInScene<Camera>(sandboxScene).Count == 0)
        {
            GameObject cameraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FollowCameraPrefabPath);
            if (cameraPrefab != null) PrefabUtility.InstantiatePrefab(cameraPrefab, sandboxScene);
            else report.AppendLine("MISSING: " + FollowCameraPrefabPath);
        }

        bool sceneHasSun = false;
        foreach (Light existingLight in ComponentsInScene<Light>(sandboxScene)) if (existingLight.type == LightType.Directional) sceneHasSun = true;
        if (!sceneHasSun)
        {
            GameObject lightObject = new GameObject("Directional Light");
            SceneManager.MoveGameObjectToScene(lightObject, sandboxScene);
            Light sunLight = lightObject.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.color = new Color(1f, 0.96f, 0.86f, 1f);
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.sun = sunLight;
        }

        if (ComponentsInScene<TerrainGradeApplier>(sandboxScene).Count == 0)
        {
            GameObject gradeObject = new GameObject("TerrainGrade");
            SceneManager.MoveGameObjectToScene(gradeObject, sandboxScene);
            gradeObject.AddComponent<TerrainGradeApplier>();
        }

        if (ComponentsInScene<WeatherShaderBridge>(sandboxScene).Count == 0)
        {
            GameObject weatherObject = new GameObject("WeatherShaderBridge");
            SceneManager.MoveGameObjectToScene(weatherObject, sandboxScene);
            weatherObject.AddComponent<WeatherShaderBridge>();
        }

        GameObject carpetObject = new GameObject("GrassCarpetRenderer");
        SceneManager.MoveGameObjectToScene(carpetObject, sandboxScene);
        GrassCarpetRenderer carpet = carpetObject.AddComponent<GrassCarpetRenderer>();
        carpet.palette = palette;
        carpetObject.AddComponent<GrassTrampleFieldRenderer>();
        List<TerrainTileData> coverTileData = new List<TerrainTileData>();
        foreach (TerrainTile tile in tiles) coverTileData.Add(tile.tileData);
        carpet.coverTileData = coverTileData.ToArray();
        report.AppendLine("scene objects: FollowCamera, Directional Light, TerrainGrade, WeatherShaderBridge, GrassCarpetRenderer (" + coverTileData.Count + " cover tiles)");
    }
}
#endif
