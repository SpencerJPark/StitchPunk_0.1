#if UNITY_EDITOR
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.Diagnostics
{
    public static class SimulationTierDebugMenu
    {
        [MenuItem("Stitch Punk/Diagnostics/Toggle Simulation Tier Markers")]
        private static void ToggleSimulationTierMarkers()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!EditorApplication.isPlaying || world == null || !world.IsCreated)
            {
                Debug.LogWarning("Simulation tier markers: enter Play mode first.");
                return;
            }

            using (EntityQuery markerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimulationTierDebug>()))
            {
                SetSimulationTierMarkers(markerQuery.IsEmptyIgnoreFilter);
            }
        }

        public static void SetSimulationTierMarkers(bool on)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!EditorApplication.isPlaying || world == null || !world.IsCreated)
            {
                Debug.LogWarning("Simulation tier markers: enter Play mode first.");
                return;
            }

            EntityManager entityManager = world.EntityManager;
            using (EntityQuery markerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimulationTierDebug>()))
            {
                bool isOn = !markerQuery.IsEmptyIgnoreFilter;
                if (on && !isOn)
                {
                    Entity markerEntity = entityManager.CreateEntity();
                    entityManager.AddComponent<SimulationTierDebug>(markerEntity);
                    Debug.Log("Simulation tier markers: on.");
                }
                else if (!on && isOn)
                {
                    entityManager.DestroyEntity(markerQuery);
                    Debug.Log("Simulation tier markers: off.");
                }
            }
        }
    }
}
#endif
