#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Simulation tiers, schedules and mobs only run in a world whose subscene bakes their three singletons.
    public static class SimulationTierSceneSetup
    {
        private const string SettingsAssetPath = "Assets/ScriptableObjects/AI/SimulationTierSettings.asset";
        private const string RoleLibraryAssetPath = "Assets/ScriptableObjects/AI/Roles/_CitizenRoleLibrary.asset";

        [MenuItem("Stitch Punk/Content/Add Simulation Tier Objects To Open Subscenes")]
        public static void AddSimulationTierObjectsToOpenSubscenes()
        {
            int scenesChanged = 0;
            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                Scene scene = SceneManager.GetSceneAt(sceneIndex);
                if (!scene.isLoaded || !HoldsTheGameLibraries(scene))
                    continue;
                if (AddSimulationTierObjects(scene))
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    scenesChanged++;
                }
            }
            Debug.Log("[SimulationTierSceneSetup] Subscenes changed: " + scenesChanged
                + ". Open a world's subscene for editing first if this says 0.");
        }

        // Returns true when it added something. Safe to run twice.
        public static bool AddSimulationTierObjects(Scene subScene)
        {
            bool addedSomething = false;

            if (FindInScene<SimulationTierSettingsAuthoring>(subScene) == null)
            {
                SimulationTierSettingsSO settings = AssetDatabase.LoadAssetAtPath<SimulationTierSettingsSO>(SettingsAssetPath);
                SimulationTierSettingsAuthoring settingsAuthoring = CreateRoot<SimulationTierSettingsAuthoring>(subScene, "SimulationTierSettings");
                settingsAuthoring.settings = settings;
                addedSomething = true;
            }

            if (FindInScene<CitizenRoleLibraryAuthoring>(subScene) == null)
            {
                CitizenRoleLibrarySO roleLibrary = AssetDatabase.LoadAssetAtPath<CitizenRoleLibrarySO>(RoleLibraryAssetPath);
                CitizenRoleLibraryAuthoring roleLibraryAuthoring = CreateRoot<CitizenRoleLibraryAuthoring>(subScene, "CitizenRoleLibrary");
                roleLibraryAuthoring.library = roleLibrary;
                addedSomething = true;
            }

            // Schedules, households and indoors all read the world clock; a world that already has one keeps its day length.
            if (FindInScene<WorldClockAuthoring>(subScene) == null)
            {
                CreateRoot<WorldClockAuthoring>(subScene, "WorldClock");
                addedSomething = true;
            }

            return addedSomething;
        }

        private static bool HoldsTheGameLibraries(Scene scene)
        {
            return FindInScene<InteractionLibraryAuthoring>(scene) != null;
        }

        private static TComponent FindInScene<TComponent>(Scene scene) where TComponent : Component
        {
            GameObject[] rootObjects = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < rootObjects.Length; rootIndex++)
            {
                TComponent found = rootObjects[rootIndex].GetComponentInChildren<TComponent>(true);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static TComponent CreateRoot<TComponent>(Scene scene, string objectName) where TComponent : Component
        {
            GameObject rootObject = new GameObject(objectName);
            SceneManager.MoveGameObjectToScene(rootObject, scene);
            return rootObject.AddComponent<TComponent>();
        }
    }
}
#endif
