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
        // Measured 2026-12-10 after trimming eleven inline buffers: citizen root 3,156 to 3,164 bytes, chunk capacity 4
        // (4,340 and 2 before; 7,704 and 1 on 2026-12-07). Capacity 4 is lost somewhere under 3,784 bytes.
        // 2026-12-12: Player Combat's six enableable hit-feedback components took the root to 3,272 (still 4 a chunk).
        public const int MaxRootBytes = 3300;
        public const int MinRootChunkCapacity = 4;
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
            // Citizens only: the player carries two 4 KB save snapshots and is one entity, so it is not the crowd's layout.
            EntityQuery unitQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<Unit>(), ComponentType.ReadOnly<Citizen>(), ComponentType.ReadOnly<LinkedEntityGroup>());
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
