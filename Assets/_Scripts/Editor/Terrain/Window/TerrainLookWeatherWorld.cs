#if UNITY_EDITOR
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum TerrainLookWeatherWorldState
{
    NoGameplaySubScene,
    SubSceneClosed,
    NoAuthoring,
    Ready
}

// Finds the world's gameplay subscene and its WeatherAuthoring, same rule as GrassWorldSetup.
public static class TerrainLookWeatherWorld
{
    private const string WeatherLibraryPath = "Assets/ScriptableObjects/Weather/_WeatherLibrary.asset";
    private const string TileSubSceneNamePrefix = "Tile_";
    private const string GameplaySubSceneNameSuffix = "_Sub";

    public static WeatherLibrarySO LoadLibrary()
    {
        return AssetDatabase.LoadAssetAtPath<WeatherLibrarySO>(WeatherLibraryPath);
    }

    public static TerrainLookWeatherWorldState Inspect(out SubScene gameplaySubScene, out WeatherAuthoring authoring)
    {
        gameplaySubScene = null;
        authoring = null;
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.isLoaded) return TerrainLookWeatherWorldState.NoGameplaySubScene;

        foreach (GameObject rootObject in activeScene.GetRootGameObjects())
        {
            foreach (SubScene subScene in rootObject.GetComponentsInChildren<SubScene>(true))
            {
                if (!subScene.name.StartsWith(TileSubSceneNamePrefix) && subScene.name.EndsWith(GameplaySubSceneNameSuffix)) gameplaySubScene = subScene;
            }
        }
        if (gameplaySubScene == null) return TerrainLookWeatherWorldState.NoGameplaySubScene;
        if (!gameplaySubScene.EditingScene.isLoaded) return TerrainLookWeatherWorldState.SubSceneClosed;

        foreach (GameObject rootObject in gameplaySubScene.EditingScene.GetRootGameObjects())
        {
            WeatherAuthoring found = rootObject.GetComponentInChildren<WeatherAuthoring>(true);
            if (found != null)
            {
                authoring = found;
                return TerrainLookWeatherWorldState.Ready;
            }
        }
        return TerrainLookWeatherWorldState.NoAuthoring;
    }

    // WeatherAuthoring picks a preset by type, so presets sharing a type are the same choice.
    public static bool TryUsePresetInWorld(WeatherPresetSO preset, out string message)
    {
        message = null;
        if (preset == null)
        {
            message = "No preset selected.";
            return false;
        }

        SubScene gameplaySubScene;
        WeatherAuthoring authoring;
        TerrainLookWeatherWorldState state = Inspect(out gameplaySubScene, out authoring);
        if (state == TerrainLookWeatherWorldState.NoGameplaySubScene)
        {
            message = "This scene has no gameplay subscene (a SubScene named <World>_Sub) to hold the weather.";
            return false;
        }
        if (state == TerrainLookWeatherWorldState.SubSceneClosed)
        {
            message = "The subscene " + gameplaySubScene.name + " is closed. Open it first.";
            return false;
        }
        if (state == TerrainLookWeatherWorldState.NoAuthoring)
        {
            message = "The subscene " + gameplaySubScene.name + " has no WeatherAuthoring object.";
            return false;
        }

        Undo.RecordObject(authoring, "Use weather preset in world");
        if (authoring.library == null) authoring.library = LoadLibrary();
        authoring.startingPreset = preset.type;
        EditorUtility.SetDirty(authoring);
        Scene gameplayScene = gameplaySubScene.EditingScene;
        EditorSceneManager.MarkSceneDirty(gameplayScene);
        EditorSceneManager.SaveScene(gameplayScene);
        message = "Weather set to " + preset.name + " in " + gameplaySubScene.name + ". Enter play to see presets blend.";
        return true;
    }

    public static void OpenGameplaySubScene()
    {
        SubScene gameplaySubScene;
        WeatherAuthoring authoring;
        TerrainLookWeatherWorldState state = Inspect(out gameplaySubScene, out authoring);
        if (state == TerrainLookWeatherWorldState.SubSceneClosed) Unity.Scenes.Editor.SubSceneUtility.EditScene(gameplaySubScene);
    }
}
#endif
