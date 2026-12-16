using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;

// Tells the simulation where the water is (CampPower_System.md): rivers are splines on scene objects, which systems cannot read. Comes up on
// its own, and measures every TerrainRiver again when a scene loads or unloads.
public class RiverCoursePublisher : MonoBehaviour
{
    private World publishedWorld;
    private bool needsMeasuring = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        GameObject publisherObject = new GameObject("RiverCoursePublisher");
        publisherObject.AddComponent<RiverCoursePublisher>();
        DontDestroyOnLoad(publisherObject);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        SceneManager.sceneUnloaded += HandleSceneUnloaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneUnloaded -= HandleSceneUnloaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => needsMeasuring = true;

    private void HandleSceneUnloaded(Scene scene) => needsMeasuring = true;

    private void Update()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated || (!needsMeasuring && world == publishedWorld)) return;
        needsMeasuring = false;
        publishedWorld = world;

        EntityManager entityManager = world.EntityManager;
        using EntityQuery publishedRivers = entityManager.CreateEntityQuery(ComponentType.ReadOnly<RiverSegment>());
        entityManager.DestroyEntity(publishedRivers);
        foreach (TerrainRiver river in FindObjectsByType<TerrainRiver>(FindObjectsInactive.Exclude))
        {
            if (river.Container == null || river.Container.Splines.Count == 0) continue;
            Entity riverEntity = entityManager.CreateEntity();
            FillWithCourse(entityManager.AddBuffer<RiverSegment>(riverEntity), river);
        }
    }

    private static void FillWithCourse(DynamicBuffer<RiverSegment> segments, TerrainRiver river)
    {
        int segmentCount = Mathf.Max(Mathf.CeilToInt(river.Container.CalculateLength() / ConstGameData.Power.RIVER_SAMPLE_METRES), 1);
        float2 previousPoint = default;
        float previousHalfWidth = 0f;
        for (int pointIndex = 0; pointIndex <= segmentCount; pointIndex++)
        {
            float fraction = pointIndex / (float)segmentCount;
            float2 point = river.Container.EvaluatePosition(fraction).xz;
            float halfWidth = river.WidthMetresAtFraction(fraction) * 0.5f;
            if (pointIndex > 0)
            {
                segments.Add(new RiverSegment { startXZ = previousPoint, endXZ = point, startHalfWidth = previousHalfWidth, endHalfWidth = halfWidth });
            }
            previousPoint = point;
            previousHalfWidth = halfWidth;
        }
    }
}
