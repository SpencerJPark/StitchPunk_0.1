#if UNITY_EDITOR
using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Logs one error per Play session when the live unit root grows past the Citizen Entity Layout limits.
    [InitializeOnLoad]
    public static class UnitEntityLayoutRatchet
    {
        // Measured 2026-12-07 after Citizen Entity Layout Phases 1-3: citizen root 4,190 bytes, chunk capacity 3
        // (was 7,704 and 1). Capacity limit is 2 because the first unit found is not always a citizen.
        public const int MaxRootBytes = 4400;
        public const int MinRootChunkCapacity = 2;
        private const double GiveUpAfterSeconds = 10.0;

        private static double playModeEnteredAtSeconds;
        private static bool isPolling;

        static UnitEntityLayoutRatchet()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange stateChange)
        {
            if (stateChange == PlayModeStateChange.EnteredPlayMode)
            {
                playModeEnteredAtSeconds = EditorApplication.timeSinceStartup;
                StartPolling();
                return;
            }
            StopPolling();
        }

        private static void StartPolling()
        {
            if (isPolling)
            {
                return;
            }
            isPolling = true;
            EditorApplication.update += PollForUnit;
        }

        private static void StopPolling()
        {
            if (!isPolling)
            {
                return;
            }
            isPolling = false;
            EditorApplication.update -= PollForUnit;
        }

        private static void PollForUnit()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager entityManager = world.EntityManager;
            EntityQuery unitQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<Unit>(), ComponentType.ReadOnly<LinkedEntityGroup>());
            NativeArray<Entity> unitEntities = unitQuery.ToEntityArray(Allocator.Temp);
            bool foundUnit = unitEntities.Length > 0;
            Entity rootEntity = foundUnit ? unitEntities[0] : Entity.Null;
            unitEntities.Dispose();
            unitQuery.Dispose();

            if (!foundUnit)
            {
                if (EditorApplication.timeSinceStartup - playModeEnteredAtSeconds > GiveUpAfterSeconds)
                {
                    StopPolling();
                }
                return;
            }

            EntityArchetype rootArchetype = entityManager.GetChunk(rootEntity).Archetype;
            NativeArray<ComponentType> componentTypes = rootArchetype.GetComponentTypes(Allocator.Temp);
            int rootBytes = UnitEntityLayoutDump.SumBytes(componentTypes);
            componentTypes.Dispose();
            int rootChunkCapacity = rootArchetype.ChunkCapacity;

            if (rootBytes > MaxRootBytes || rootChunkCapacity < MinRootChunkCapacity)
            {
                Debug.LogError("Unit entity layout ratchet: root is " + rootBytes + " bytes (limit " + MaxRootBytes
                    + ") with chunk capacity " + rootChunkCapacity + " (minimum " + MinRootChunkCapacity
                    + "); run Stitch Punk/Diagnostics/Dump Unit Entity Layout for the breakdown.");
            }
            StopPolling();
        }
    }
}
#endif
