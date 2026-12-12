using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// Red ground ring around the enemy the squad was last ordered to attack. Comes up on its own after scene
// load, no scene object needed.
public class CommandTargetMarkerPresenter : MonoBehaviour
{
    private const float MarkerVisibleSeconds = 6f;
    private const float RingRadiusMeters = 0.8f;
    private const int RingSegments = 32;
    private const float GroundLiftMeters = 0.08f;
    private const float BaseWidthMeters = 0.12f;
    private const float PulseWidthMeters = 0.04f;
    private const float PulseSpeed = 5f;

    private static readonly Color RingColor = new Color(1f, 0.15f, 0.12f, 0.9f);

    private LineRenderer ringLine;
    private Material ringMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<CommandTargetMarkerPresenter>() != null)
            return;

        GameObject presenterObject = new GameObject("CommandTargetMarkerPresenter");
        presenterObject.AddComponent<CommandTargetMarkerPresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void Awake()
    {
        ringMaterial = new Material(Shader.Find("Sprites/Default"));

        GameObject lineObject = new GameObject("Ring");
        lineObject.transform.SetParent(transform, false);
        ringLine = lineObject.AddComponent<LineRenderer>();
        ringLine.useWorldSpace = true;
        ringLine.loop = true;
        ringLine.positionCount = RingSegments;
        ringLine.alignment = LineAlignment.TransformZ;
        ringLine.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        ringLine.sharedMaterial = ringMaterial;
        ringLine.startColor = RingColor;
        ringLine.endColor = RingColor;
        ringLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ringLine.receiveShadows = false;
        ringLine.enabled = false;
    }

    private void OnDestroy()
    {
        if (ringMaterial != null) Destroy(ringMaterial);
    }

    private void SetRingVisible(bool visible)
    {
        if (ringLine.enabled != visible) ringLine.enabled = visible;
    }

    private void LateUpdate()
    {
        Entity target = CommandFeedback.LastOrderedAttackTarget;
        World world = World.DefaultGameObjectInjectionWorld;
        if (target == Entity.Null || world == null || !world.IsCreated
            || Time.realtimeSinceStartup - CommandFeedback.LastOrderedAttackTargetTime >= MarkerVisibleSeconds)
        {
            SetRingVisible(false);
            return;
        }

        EntityManager entityManager = world.EntityManager;
        if (!entityManager.Exists(target) || !entityManager.HasComponent<LocalTransform>(target))
        {
            SetRingVisible(false);
            return;
        }

        if (entityManager.HasComponent<Dead>(target) && entityManager.IsComponentEnabled<Dead>(target))
        {
            SetRingVisible(false);
            return;
        }
        if (entityManager.HasComponent<Health>(target) && entityManager.GetComponentData<Health>(target).healthAmount <= 0)
        {
            SetRingVisible(false);
            return;
        }

        float3 targetPosition = entityManager.GetComponentData<LocalTransform>(target).Position;
        float ringY = targetPosition.y + GroundLiftMeters;
        for (int segmentIndex = 0; segmentIndex < RingSegments; segmentIndex++)
        {
            float angleRadians = segmentIndex * (2f * Mathf.PI / RingSegments);
            ringLine.SetPosition(segmentIndex, new Vector3(
                targetPosition.x + Mathf.Cos(angleRadians) * RingRadiusMeters,
                ringY,
                targetPosition.z + Mathf.Sin(angleRadians) * RingRadiusMeters));
        }

        ringLine.widthMultiplier = BaseWidthMeters + Mathf.Sin(Time.realtimeSinceStartup * PulseSpeed) * PulseWidthMeters;
        SetRingVisible(true);
    }
}
