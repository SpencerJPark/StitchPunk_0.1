#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Gives the open world scene what the grass sandbox builder gives the sandbox: grass covers on the farmland palettes,
// a cover grid on every tile, a weather bridge, and a carpet + trample renderer that know every tile. Safe to run again.
public static class GrassWorldSetup
{
    const string CarpetPalettePath = "Assets/Terrain/Palettes/Palette_Farmland.asset";
    const string TileSubSceneNamePrefix = "Tile_";

    const string WeatherFolder = "Assets/ScriptableObjects/Weather";
    const string WeatherLibraryPath = WeatherFolder + "/_WeatherLibrary.asset";
    const string GameplaySubSceneNameSuffix = "_Sub";

    [MenuItem("Stitch Punk/Terrain/Grass/Add Weather Presets To Open World")]
    static void AddWeatherFromMenu()
    {
        Debug.Log("[GrassWorld] " + EnsureWeatherInOpenWorldAndReport());
    }

    [MenuItem("Stitch Punk/Terrain/Grass/Add Grass And Weather To Open World")]
    static void AddFromMenu()
    {
        Debug.Log("[GrassWorld] " + AddGrassAndWeatherToOpenWorldAndReport());
    }

    public static string AddGrassAndWeatherToOpenWorldAndReport()
    {
        StringBuilder report = new StringBuilder();
        Scene worldScene = SceneManager.GetActiveScene();
        report.AppendLine("world scene: " + worldScene.path);

        List<Vector2Int> tileCoordinates = TileCoordinatesOfWorld(worldScene);
        if (tileCoordinates.Count == 0)
        {
            report.AppendLine("REFUSED: the active scene has no Tile_x_z subscenes, so it is not a terrain world.");
            return report.ToString();
        }

        report.Append(GrassWheatSetup.ApplyToFarmlandPalettesAndReport());
        // One carpet reads one palette, so every biome grows the farmland covers: meadow on the grass layer, wheat on special 1.
        TerrainPalette carpetPalette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(CarpetPalettePath);
        if (carpetPalette == null)
        {
            report.AppendLine("REFUSED: missing " + CarpetPalettePath);
            return report.ToString();
        }

        List<TerrainTileData> coverTileData = new List<TerrainTileData>();
        int grassCellCount = 0;
        int totalCellCount = 0;
        try
        {
            for (int tileIndex = 0; tileIndex < tileCoordinates.Count; tileIndex++)
            {
                Vector2Int coordinate = tileCoordinates[tileIndex];
                EditorUtility.DisplayProgressBar("Grass cover", "Tile " + coordinate.x + ", " + coordinate.y, tileIndex / (float)tileCoordinates.Count);
                bool wasOpen = TerrainTileCreator.FindTileAt(coordinate) != null;
                if (!wasOpen && !TerrainTilesPanel.OpenTileForEdit(coordinate))
                {
                    report.AppendLine("SKIPPED tile " + coordinate + ": could not open it");
                    continue;
                }

                TerrainTile tile = TerrainTileCreator.FindTileAt(coordinate);
                if (tile == null || tile.tileData == null)
                {
                    report.AppendLine("SKIPPED tile " + coordinate + ": no tile data");
                }
                else
                {
                    GrassCoverGridBaker.BakeTile(tile);
                    grassCellCount += GrassCoverGridBaker.LastTileStats.grassCells;
                    totalCellCount += GrassCoverGridBaker.LastTileStats.totalCells;
                    coverTileData.Add(tile.tileData);
                }

                // An open tile is live-baked on every reload, so only tiles the owner opened stay open.
                if (!wasOpen) TerrainTilesPanel.SaveAndCloseTile(coordinate);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        report.AppendLine("cover grid baked on " + coverTileData.Count + " of " + tileCoordinates.Count + " tiles, grass cells " + grassCellCount + " of " + totalCellCount);

        report.Append(EnsureWeatherInOpenWorldAndReport());

        GrassCarpetRenderer carpet = FindInScene<GrassCarpetRenderer>(worldScene);
        if (carpet == null)
        {
            GameObject carpetObject = new GameObject("GrassCarpetRenderer");
            SceneManager.MoveGameObjectToScene(carpetObject, worldScene);
            carpet = carpetObject.AddComponent<GrassCarpetRenderer>();
            report.AppendLine("added GrassCarpetRenderer");
        }
        if (carpet.GetComponent<GrassTrampleFieldRenderer>() == null)
        {
            carpet.gameObject.AddComponent<GrassTrampleFieldRenderer>();
            report.AppendLine("added GrassTrampleFieldRenderer");
        }
        carpet.palette = carpetPalette;
        carpet.coverTileData = coverTileData.ToArray();
        EditorUtility.SetDirty(carpet);

        EditorSceneManager.MarkSceneDirty(worldScene);
        bool saved = EditorSceneManager.SaveScene(worldScene);
        report.AppendLine("carpet palette " + carpetPalette.name + ", cover tiles " + coverTileData.Count + ", scene saved: " + saved);
        return report.ToString();
    }

    // The bridge only pushes shader values; presets and blending need a WeatherAuthoring baked in the world's gameplay subscene.
    public static string EnsureWeatherInOpenWorldAndReport()
    {
        StringBuilder report = new StringBuilder();
        Scene worldScene = SceneManager.GetActiveScene();
        if (FindInScene<WeatherShaderBridge>(worldScene) == null)
        {
            GameObject bridgeObject = new GameObject("WeatherShaderBridge");
            SceneManager.MoveGameObjectToScene(bridgeObject, worldScene);
            bridgeObject.AddComponent<WeatherShaderBridge>();
            EditorSceneManager.MarkSceneDirty(worldScene);
            EditorSceneManager.SaveScene(worldScene);
            report.AppendLine("added WeatherShaderBridge");
        }

        WeatherLibrarySO library = EnsureWeatherLibrary(report);
        SubScene gameplaySubScene = null;
        foreach (GameObject rootObject in worldScene.GetRootGameObjects())
        {
            foreach (SubScene subScene in rootObject.GetComponentsInChildren<SubScene>(true))
            {
                if (!subScene.name.StartsWith(TileSubSceneNamePrefix) && subScene.name.EndsWith(GameplaySubSceneNameSuffix)) gameplaySubScene = subScene;
            }
        }
        if (gameplaySubScene == null)
        {
            report.AppendLine("NO WEATHER PRESETS: the world has no gameplay subscene (a SubScene named <World>_Sub) to bake WeatherAuthoring into.");
            return report.ToString();
        }

        bool wasOpen = gameplaySubScene.EditingScene.isLoaded;
        if (!wasOpen) Unity.Scenes.Editor.SubSceneUtility.EditScene(gameplaySubScene);
        Scene gameplayScene = gameplaySubScene.EditingScene;
        WeatherAuthoring weatherAuthoring = FindInScene<WeatherAuthoring>(gameplayScene);
        if (weatherAuthoring == null)
        {
            GameObject weatherObject = new GameObject("Weather");
            SceneManager.MoveGameObjectToScene(weatherObject, gameplayScene);
            weatherAuthoring = weatherObject.AddComponent<WeatherAuthoring>();
            // Breezy is the bridge's own fallback values, so adding presets changes nothing on screen until a preset is asked for.
            weatherAuthoring.startingPreset = WeatherPresetType.Breezy;
            EditorSceneManager.MarkSceneDirty(gameplayScene);
            report.AppendLine("added WeatherAuthoring to " + gameplaySubScene.name);
        }
        if (weatherAuthoring.library != library)
        {
            weatherAuthoring.library = library;
            EditorUtility.SetDirty(weatherAuthoring);
            EditorSceneManager.MarkSceneDirty(gameplayScene);
        }
        if (gameplayScene.isDirty) EditorSceneManager.SaveScene(gameplayScene);
        if (!wasOpen) Unity.Scenes.Editor.SubSceneInspectorUtility.CloseSceneWithoutSaving(gameplaySubScene);
        report.AppendLine("weather presets ready in " + gameplaySubScene.name + " (library " + WeatherLibraryPath + ")");
        return report.ToString();
    }

    static WeatherLibrarySO EnsureWeatherLibrary(StringBuilder report)
    {
        WeatherLibrarySO library = AssetDatabase.LoadAssetAtPath<WeatherLibrarySO>(WeatherLibraryPath);
        if (library != null && library.presets != null && library.presets.Length == 4) return library;

        GrassSandboxSceneBuilder.EnsureFolder(WeatherFolder);
        WeatherPresetSO[] presets =
        {
            EnsureWeatherPreset(WeatherPresetType.Calm, 20f, 0.12f, 0.2f, 0.6f, 0.6f),
            EnsureWeatherPreset(WeatherPresetType.Breezy, 20f, 0.35f, 0.5f, 1f, 1f),
            EnsureWeatherPreset(WeatherPresetType.Overcast, 35f, 0.3f, 0.4f, 1.8f, 1.2f),
            EnsureWeatherPreset(WeatherPresetType.Storm, 60f, 0.9f, 0.9f, 2.5f, 3f),
        };
        if (library == null)
        {
            library = ScriptableObject.CreateInstance<WeatherLibrarySO>();
            library.presets = presets;
            AssetDatabase.CreateAsset(library, WeatherLibraryPath);
        }
        else
        {
            library.presets = presets;
            EditorUtility.SetDirty(library);
        }
        AssetDatabase.SaveAssets();
        report.AppendLine("created weather library with Calm, Breezy, Overcast and Storm (starting values, tune them in " + WeatherFolder + ")");
        return library;
    }

    static WeatherPresetSO EnsureWeatherPreset(WeatherPresetType type, float windDirectionDegrees, float windStrength, float gustiness, float cloudCover, float cloudSpeed)
    {
        string presetPath = WeatherFolder + "/Weather_" + type + ".asset";
        WeatherPresetSO preset = AssetDatabase.LoadAssetAtPath<WeatherPresetSO>(presetPath);
        if (preset != null) return preset;

        preset = ScriptableObject.CreateInstance<WeatherPresetSO>();
        preset.type = type;
        preset.windDirectionDegrees = windDirectionDegrees;
        preset.windStrength = windStrength;
        preset.gustiness = gustiness;
        preset.cloudCover = cloudCover;
        preset.cloudSpeed = cloudSpeed;
        AssetDatabase.CreateAsset(preset, presetPath);
        return preset;
    }

    static List<Vector2Int> TileCoordinatesOfWorld(Scene worldScene)
    {
        List<Vector2Int> coordinates = new List<Vector2Int>();
        foreach (GameObject rootObject in worldScene.GetRootGameObjects())
        {
            foreach (SubScene subScene in rootObject.GetComponentsInChildren<SubScene>(true))
            {
                if (!subScene.name.StartsWith(TileSubSceneNamePrefix)) continue;
                string[] nameParts = subScene.name.Split('_');
                int coordinateX;
                int coordinateZ;
                if (nameParts.Length == 3 && int.TryParse(nameParts[1], out coordinateX) && int.TryParse(nameParts[2], out coordinateZ))
                    coordinates.Add(new Vector2Int(coordinateX, coordinateZ));
            }
        }
        return coordinates;
    }

    static ComponentType FindInScene<ComponentType>(Scene scene) where ComponentType : Component
    {
        foreach (GameObject rootObject in scene.GetRootGameObjects())
        {
            ComponentType found = rootObject.GetComponentInChildren<ComponentType>(true);
            if (found != null) return found;
        }
        return null;
    }
}
#endif
