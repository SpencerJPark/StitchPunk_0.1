#if UNITY_EDITOR
using System;
using System.Reflection;
using Unity.Collections;
using Unity.Entities;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Entities adds every Unity object a streamed section references to a static list (AsyncLoadSceneOperation.s_UnityObjectsRefs)
// that marks them as asset-unload roots, and never removes them: after one visit to _BigWorld, 221 terrain meshes (1.2 GB)
// stayed loaded for the rest of the Editor session. Loaded sections root their objects through their own chunks, so the list
// only matters while a load is in flight; this empties it once nothing is streaming and unloads what is then unused.
[InitializeOnLoad]
public static class SubsceneAssetPinRelease
{
    private const string MenuPath = "Stitch Punk/Diagnostics/Release Subscene Asset Pins";
    private const double SecondsToWaitAfterTheTrigger = 2.0;
    private const double SecondsBeforeGivingUpOnStreaming = 60.0;
    private const double BytesInAMegabyte = 1048576.0;

    private static bool releaseIsWanted;
    private static double releaseNotBeforeSeconds;
    private static double giveUpAtSeconds;

    static SubsceneAssetPinRelease()
    {
        EditorSceneManager.sceneOpened += (UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode) => AskForRelease();
        EditorApplication.playModeStateChanged += (PlayModeStateChange change) =>
        {
            if (change == PlayModeStateChange.EnteredEditMode) AskForRelease();
        };
        EditorApplication.update += ReleaseWhenNothingIsStreaming;
    }

    [MenuItem(MenuPath)]
    private static void ReleaseFromMenu()
    {
        Debug.Log(ReleaseNow());
    }

    private static void AskForRelease()
    {
        releaseIsWanted = true;
        releaseNotBeforeSeconds = EditorApplication.timeSinceStartup + SecondsToWaitAfterTheTrigger;
        giveUpAtSeconds = EditorApplication.timeSinceStartup + SecondsBeforeGivingUpOnStreaming;
    }

    private static void ReleaseWhenNothingIsStreaming()
    {
        if (!releaseIsWanted) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (EditorApplication.timeSinceStartup < releaseNotBeforeSeconds) return;
        if (EditorApplication.timeSinceStartup > giveUpAtSeconds)
        {
            releaseIsWanted = false;
            return;
        }
        if (AnySectionIsStillLoading()) return;

        releaseIsWanted = false;
        ReleaseNow();
    }

    // A section mid-load has its objects on the list and not yet in a world; emptying the list then could unload them under it.
    private static bool AnySectionIsStillLoading()
    {
        foreach (World world in World.All)
        {
            if (!world.IsCreated || world.GetExistingSystem<SceneSystem>() == SystemHandle.Null) continue;
            EntityQuery requestedSections = world.EntityManager.CreateEntityQuery(
                ComponentType.ReadOnly<SceneSectionData>(), ComponentType.ReadOnly<RequestSceneLoaded>());
            NativeArray<Entity> sectionEntities = requestedSections.ToEntityArray(Allocator.Temp);
            bool anyLoading = false;
            for (int sectionIndex = 0; sectionIndex < sectionEntities.Length; sectionIndex++)
            {
                if (SceneSystem.IsSectionLoaded(world.Unmanaged, sectionEntities[sectionIndex])) continue;
                anyLoading = true;
                break;
            }
            sectionEntities.Dispose();
            requestedSections.Dispose();
            if (anyLoading) return true;
        }
        return false;
    }

    public static string ReleaseNow()
    {
        Type loadOperationType = typeof(SubScene).Assembly.GetType("Unity.Scenes.AsyncLoadSceneOperation");
        FieldInfo pinnedObjectsField = loadOperationType == null
            ? null
            : loadOperationType.GetField("s_UnityObjectsRefs", BindingFlags.Static | BindingFlags.NonPublic);
        if (pinnedObjectsField == null || pinnedObjectsField.FieldType != typeof(NativeList<EntityId>))
            return "Subscene asset pins: the Entities list was not found (package changed); nothing released.";

        NativeList<EntityId> pinnedObjects = (NativeList<EntityId>)pinnedObjectsField.GetValue(null);
        if (!pinnedObjects.IsCreated || pinnedObjects.Length == 0)
            return "Subscene asset pins: nothing pinned.";

        int pinnedCount = pinnedObjects.Length;
        long allocatedBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
        pinnedObjects.Clear();
        EditorUtility.UnloadUnusedAssetsImmediate(true);
        long allocatedAfter = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
        return "Subscene asset pins: " + pinnedCount + " released, "
            + ((allocatedBefore - allocatedAfter) / BytesInAMegabyte).ToString("F0") + " MB freed.";
    }
}
#endif
