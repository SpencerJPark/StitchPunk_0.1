using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Entities;
using Unity.Scenes;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

// Entities 6.5 leaks every subscene section load that is cancelled while it waits for its Unity objects: that wait is
// status WaitingForUnityObjectReferencesLoad, and AsyncLoadSceneOperation.Dispose frees the read buffers, blob buffer
// and chunks only in the statuses after it. Play exit hits this every time: the Play world starts its next batch of
// section loads in the last frames after exit is requested, then SubScene.OnDisable cancels them (4 loads, about
// 30 allocations, reported as "Leak Detected: Persistent allocates N" at the next reload).
//
// While a Play-mode switch is pending, this finishes the object load of any section caught in that wait and moves it
// on to WaitingForEntitiesLoad, where Entities' own Dispose frees everything. If the world is not torn down after all,
// the load simply continues from there with its objects ready. It runs as a player-loop step because the loads are
// created after playModeStateChanged fires and cancelled before anything else gets a turn.
// Every Entities name reached by reflection is checked; if an upgrade renames one, this warns once and does nothing.
[InitializeOnLoad]
public static class CancelledSubSceneLoadRescue
{
    private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const int WaitWithoutTimeout = 0;

    private static readonly PlayerLoopSystem.UpdateFunction rescueStep = RescueWaitingLoadsWhilePlayModeSwitchIsPending;

    private static FieldInfo streamsField;
    private static FieldInfo streamOperationField;
    private static FieldInfo loadingStatusField;
    private static FieldInfo objectReferencesHandleField;
    private static MethodInfo waitForInstanceCompletionMethod;
    private static object waitingForObjectReferencesStatus;
    private static object waitingForEntitiesStatus;

    static CancelledSubSceneLoadRescue()
    {
        if (!TryResolveEntitiesInternals())
            return;

        InsertRescueStepIntoPlayerLoop();
        // Something may reset the player loop to its default between Play sessions; put the step back each switch.
        EditorApplication.playModeStateChanged += (PlayModeStateChange change) => InsertRescueStepIntoPlayerLoop();
        AssemblyReloadEvents.beforeAssemblyReload += () =>
        {
            RescueLoadsWaitingForObjectReferences();
            RemoveRescueStepFromPlayerLoop();
        };
    }

    private static void RescueWaitingLoadsWhilePlayModeSwitchIsPending()
    {
        if (EditorApplication.isPlaying == EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        RescueLoadsWaitingForObjectReferences();
    }

    private static void RescueLoadsWaitingForObjectReferences()
    {
        foreach (World world in World.All)
        {
            if (!world.IsCreated)
                continue;
            SceneSectionStreamingSystem streamingSystem = world.GetExistingSystemManaged<SceneSectionStreamingSystem>();
            if (streamingSystem == null || !(streamsField.GetValue(streamingSystem) is Array streams))
                continue;

            for (int streamIndex = 0; streamIndex < streams.Length; streamIndex++)
            {
                object loadOperation = streamOperationField.GetValue(streams.GetValue(streamIndex));
                if (loadOperation == null || !Equals(loadingStatusField.GetValue(loadOperation), waitingForObjectReferencesStatus))
                    continue;

                object[] waitArguments = { objectReferencesHandleField.GetValue(loadOperation), WaitWithoutTimeout };
                bool objectReferencesLoaded = (bool)waitForInstanceCompletionMethod.Invoke(null, waitArguments);
                if (objectReferencesLoaded)
                    loadingStatusField.SetValue(loadOperation, waitingForEntitiesStatus);
            }
        }
    }

    private static void InsertRescueStepIntoPlayerLoop()
    {
        PlayerLoopSystem playerLoop = PlayerLoop.GetCurrentPlayerLoop();
        for (int phaseIndex = 0; phaseIndex < playerLoop.subSystemList.Length; phaseIndex++)
        {
            if (playerLoop.subSystemList[phaseIndex].type != typeof(PostLateUpdate))
                continue;

            List<PlayerLoopSystem> phaseSteps = new List<PlayerLoopSystem>(playerLoop.subSystemList[phaseIndex].subSystemList);
            foreach (PlayerLoopSystem existingStep in phaseSteps)
            {
                if (existingStep.updateDelegate == rescueStep)
                    return;
            }
            phaseSteps.Add(new PlayerLoopSystem { type = typeof(CancelledSubSceneLoadRescue), updateDelegate = rescueStep });
            playerLoop.subSystemList[phaseIndex].subSystemList = phaseSteps.ToArray();
            PlayerLoop.SetPlayerLoop(playerLoop);
            return;
        }
    }

    // The step's delegate belongs to this domain; left in the loop across a reload it would point at unloaded code.
    private static void RemoveRescueStepFromPlayerLoop()
    {
        PlayerLoopSystem playerLoop = PlayerLoop.GetCurrentPlayerLoop();
        for (int phaseIndex = 0; phaseIndex < playerLoop.subSystemList.Length; phaseIndex++)
        {
            PlayerLoopSystem[] phaseSteps = playerLoop.subSystemList[phaseIndex].subSystemList;
            if (phaseSteps == null)
                continue;
            List<PlayerLoopSystem> keptSteps = new List<PlayerLoopSystem>(phaseSteps.Length);
            foreach (PlayerLoopSystem step in phaseSteps)
            {
                if (step.updateDelegate != rescueStep)
                    keptSteps.Add(step);
            }
            playerLoop.subSystemList[phaseIndex].subSystemList = keptSteps.ToArray();
        }
        PlayerLoop.SetPlayerLoop(playerLoop);
    }

    private static bool TryResolveEntitiesInternals()
    {
        Type loadOperationType = typeof(SceneSectionStreamingSystem).Assembly.GetType("Unity.Scenes.AsyncLoadSceneOperation");
        Type streamType = typeof(SceneSectionStreamingSystem).GetNestedType("Stream", BindingFlags.NonPublic);
        Type loadingStatusType = loadOperationType?.GetNestedType("LoadingStatus", BindingFlags.Public | BindingFlags.NonPublic);
        Type contentManagerType = typeof(World).Assembly.GetType("Unity.Entities.Content.RuntimeContentManager");

        streamsField = typeof(SceneSectionStreamingSystem).GetField("m_Streams", InstanceMembers);
        streamOperationField = streamType?.GetField("Operation", InstanceMembers);
        loadingStatusField = loadOperationType?.GetField("_LoadingStatus", InstanceMembers);
        objectReferencesHandleField = loadOperationType?.GetField("_UnityObjectRefsHandle", InstanceMembers);
        waitForInstanceCompletionMethod = contentManagerType?.GetMethod("WaitForInstanceCompletion", StaticMembers);

        bool resolved = streamsField != null && streamOperationField != null && loadingStatusField != null
            && objectReferencesHandleField != null && waitForInstanceCompletionMethod != null
            && waitForInstanceCompletionMethod.ReturnType == typeof(bool) && loadingStatusType != null
            && Enum.IsDefined(loadingStatusType, "WaitingForUnityObjectReferencesLoad")
            && Enum.IsDefined(loadingStatusType, "WaitingForEntitiesLoad");
        if (!resolved)
        {
            Debug.LogWarning("[SubSceneLeak] Entities internals changed, so the cancelled-load leak rescue is off. Check whether the Entities upgrade fixed AsyncLoadSceneOperation.Dispose, then delete CancelledSubSceneLoadRescue.cs or update its names.");
            return false;
        }

        waitingForObjectReferencesStatus = Enum.Parse(loadingStatusType, "WaitingForUnityObjectReferencesLoad");
        waitingForEntitiesStatus = Enum.Parse(loadingStatusType, "WaitingForEntitiesLoad");
        return true;
    }
}
