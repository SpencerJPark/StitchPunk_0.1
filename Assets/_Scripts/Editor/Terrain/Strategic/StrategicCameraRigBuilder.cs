#if UNITY_EDITOR
using System.Text;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// The zoomed-out camera rig builds itself on start (StrategicRigRuntime). This keeps the one shared settings asset the
// CameraManager prefab points at, and removes the rig older scenes still carry wired by hand.
public static class StrategicCameraRigBuilder
{
    private const string ProfileFolder = "Assets/Terrain/Profiles";
    private const string ZoomProfilePath = ProfileFolder + "/StrategicZoomProfile.asset";
    private const string LookProfilePath = ProfileFolder + "/StrategicLook.asset";
    private const string RigSettingsPath = ProfileFolder + "/StrategicRigSettings.asset";
    private const string CameraManagerPrefabPath = "Assets/Prefabs/Managers/CameraManager.prefab";
    private const string RigSettingsFieldName = "strategicRigSettings";
    private const string HandWiredDepthOfFieldObjectName = "StrategicDepthOfField";

    [MenuItem("Stitch Punk/Terrain/Dev/Strategic Camera/Ensure Shared Rig Settings")]
    public static void EnsureSharedRigSettingsFromMenu()
    {
        StrategicRigSettings settings = EnsureSharedRigSettings();
        Debug.Log("[StrategicRig] Shared settings " + (settings != null ? RigSettingsPath + " are on the CameraManager prefab." : "could not be set up."));
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Strategic Camera/Remove Hand-Wired Rig From Open Scene")]
    public static void RemoveHandWiredRigFromMenu()
    {
        Debug.Log("[StrategicRig] " + RemoveHandWiredRigFromOpenSceneAndReport());
    }

    public static StrategicRigSettings EnsureSharedRigSettings()
    {
        EnsureFolder();
        StrategicRigSettings settings = LoadOrCreate(RigSettingsPath, ScriptableObject.CreateInstance<StrategicRigSettings>);
        settings.zoomProfile = LoadOrCreate(ZoomProfilePath, StrategicZoomProfile.CreateDefault);
        settings.lookProfile = LoadOrCreate(LookProfilePath, CreateLookProfile);
        StrategicTiltShiftSetup.EnsureAndWire(settings);
        EditorUtility.SetDirty(settings);

        GameObject managerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraManagerPrefabPath);
        CameraManager prefabManager = managerPrefab != null ? managerPrefab.GetComponent<CameraManager>() : null;
        if (prefabManager == null)
        {
            Debug.LogError("[StrategicRig] No CameraManager on " + CameraManagerPrefabPath + "; no scene will build the zoomed-out rig.");
            AssetDatabase.SaveAssets();
            return null;
        }
        SerializedObject managerObject = new SerializedObject(prefabManager);
        SerializedProperty settingsProperty = managerObject.FindProperty(RigSettingsFieldName);
        if (settingsProperty.objectReferenceValue != settings)
        {
            settingsProperty.objectReferenceValue = settings;
            managerObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(managerPrefab);
        }
        AssetDatabase.SaveAssets();
        return settings;
    }

    // Puts the close camera back where it was before the old menu wrapped it in a mix, and deletes the rig objects.
    public static string RemoveHandWiredRigFromOpenSceneAndReport()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: Editor is in or entering play mode.";
        Scene scene = SceneManager.GetActiveScene();
        StringBuilder report = new StringBuilder(scene.path + ": ");

        // Found by the names the old menu gave them, so this keeps working whatever the driver's fields are called.
        StrategicRigDriver driver = null;
        CameraManager manager = null;
        CinemachineMixingCamera mixingCamera = null;
        Volume depthOfFieldVolume = null;
        foreach (GameObject rootObject in scene.GetRootGameObjects())
        {
            if (driver == null) driver = rootObject.GetComponentInChildren<StrategicRigDriver>(true);
            if (manager == null) manager = rootObject.GetComponentInChildren<CameraManager>(true);
            foreach (CinemachineMixingCamera candidate in rootObject.GetComponentsInChildren<CinemachineMixingCamera>(true))
                if (candidate.gameObject.name == StrategicRigRuntime.MixObjectName) mixingCamera = candidate;
            foreach (Volume candidate in rootObject.GetComponentsInChildren<Volume>(true))
                if (candidate.gameObject.name == HandWiredDepthOfFieldObjectName) depthOfFieldVolume = candidate;
        }
        if (driver == null && mixingCamera == null) return report.Append("no hand-wired rig.").ToString();

        CinemachineCamera closeCamera = null;
        CinemachineCamera strategicCamera = null;
        if (mixingCamera != null)
        {
            foreach (Transform child in mixingCamera.transform)
            {
                CinemachineCamera childCamera = child.GetComponent<CinemachineCamera>();
                if (childCamera == null) continue;
                if (child.name == StrategicRigRuntime.StrategicCameraObjectName) strategicCamera = childCamera;
                else if (closeCamera == null) closeCamera = childCamera;
            }
        }

        if (mixingCamera != null && closeCamera != null && closeCamera.transform.parent == mixingCamera.transform)
        {
            int mixSiblingIndex = mixingCamera.transform.GetSiblingIndex();
            closeCamera.transform.SetParent(mixingCamera.transform.parent, true);
            closeCamera.transform.SetSiblingIndex(mixSiblingIndex);
            report.Append("close camera '" + closeCamera.name + "' moved out of the mix; ");
        }

        if (manager != null)
        {
            SerializedObject managerObject = new SerializedObject(manager);
            SerializedProperty vehicleProperty = managerObject.FindProperty("vehicleCam");
            if (mixingCamera != null && vehicleProperty.objectReferenceValue == mixingCamera)
            {
                vehicleProperty.objectReferenceValue = closeCamera;
                managerObject.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(manager);
                report.Append("vehicle slot points at the close camera again; ");
            }
        }

        int removedCount = 0;
        if (strategicCamera != null) { Object.DestroyImmediate(strategicCamera.gameObject); removedCount++; }
        if (mixingCamera != null && mixingCamera.transform.childCount == 0) { Object.DestroyImmediate(mixingCamera.gameObject); removedCount++; }
        if (depthOfFieldVolume != null) { Object.DestroyImmediate(depthOfFieldVolume.gameObject); removedCount++; }
        if (driver != null) { Object.DestroyImmediate(driver.gameObject); removedCount++; }

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        return report.Append("removed " + removedCount + " rig objects, scene saved: " + saved).ToString();
    }

    private static VolumeProfile CreateLookProfile()
    {
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        // No colour grade: zoomed out must be the same colour as zoomed in (the time-of-day lighting carries the mood).
        Vignette vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.2f);
        return profile;
    }

    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder(ProfileFolder))
            AssetDatabase.CreateFolder("Assets/Terrain", "Profiles");
    }

    private static TAsset LoadOrCreate<TAsset>(string path, System.Func<TAsset> factory) where TAsset : ScriptableObject
    {
        TAsset existing = AssetDatabase.LoadAssetAtPath<TAsset>(path);
        if (existing != null)
            return existing;
        TAsset created = factory();
        AssetDatabase.CreateAsset(created, path);
        VolumeProfile volumeProfile = created as VolumeProfile;
        if (volumeProfile != null)
        {
            foreach (VolumeComponent component in volumeProfile.components)
                AssetDatabase.AddObjectToAsset(component, created);
        }
        AssetDatabase.SaveAssets();
        return created;
    }
}
#endif
