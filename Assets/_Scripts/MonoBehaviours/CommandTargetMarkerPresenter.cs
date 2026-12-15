using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// Red ground ring around the enemy the squad was last ordered to attack. Comes up on its own after scene
// load, no scene object needed.
public class CommandTargetMarkerPresenter : MonoBehaviour
{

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
        ringLine.positionCount = ConstGameData.Markers.COMMAND_TARGET_RING_SEGMENTS;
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
            || Time.realtimeSinceStartup - CommandFeedback.LastOrderedAttackTargetTime >= ConstGameData.Markers.COMMAND_TARGET_MARKER_VISIBLE_SECONDS)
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
        float ringY = targetPosition.y + ConstGameData.Markers.COMMAND_TARGET_RING_GROUND_LIFT_METRES;
        for (int segmentIndex = 0; segmentIndex < ConstGameData.Markers.COMMAND_TARGET_RING_SEGMENTS; segmentIndex++)
        {
            float angleRadians = segmentIndex * (2f * Mathf.PI / ConstGameData.Markers.COMMAND_TARGET_RING_SEGMENTS);
            ringLine.SetPosition(segmentIndex, new Vector3(
                targetPosition.x + Mathf.Cos(angleRadians) * ConstGameData.Markers.COMMAND_TARGET_RING_RADIUS_METRES,
                ringY,
                targetPosition.z + Mathf.Sin(angleRadians) * ConstGameData.Markers.COMMAND_TARGET_RING_RADIUS_METRES));
        }

        ringLine.widthMultiplier = ConstGameData.Markers.COMMAND_TARGET_RING_BASE_WIDTH_METRES + Mathf.Sin(Time.realtimeSinceStartup * ConstGameData.Markers.COMMAND_TARGET_RING_PULSE_SPEED) * ConstGameData.Markers.COMMAND_TARGET_RING_PULSE_WIDTH_METRES;
        SetRingVisible(true);
    }
}
