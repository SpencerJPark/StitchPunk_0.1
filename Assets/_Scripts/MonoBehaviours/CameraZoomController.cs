using Unity.Entities;
using Unity.Cinemachine;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Serialization;

public class CameraZoomController : MonoBehaviour, IUpdateObserver
{
    [FormerlySerializedAs("controlUnitsCam")]
    [Header("References")]
    [SerializeField] private CinemachineCameraOffset cameraOffset;

    [Header("Zoom Settings")]
    [SerializeField] private float defaultOffset = -16.5f;
    [SerializeField] private float closestOffset = 1f;
    [SerializeField] private float farthestOffset = -50f;
    [SerializeField] private float zoomStep = 6f;
    [SerializeField] private float smoothTime = 0.15f;

    [Header("Rifle Scope")]
    [SerializeField] private float scopeOffsetMetres = 6f;
    [SerializeField] private float scopeSmoothTime = 0.15f;

    private Vector2 currentScopeOffset;
    private Vector2 scopeOffsetVelocity;

    private EntityManager entityManager;
    private EntityQuery playerQuery;
    private Entity playerEntity;
    private bool hasPlayer;

    private float currentOffset;
    private float targetOffset;
    private float offsetVelocity;
    private float lastZoomInput;
    private ActionMaps lastActionMap;

    private void Awake()
    {
        entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
        playerQuery = entityManager.CreateEntityQuery(
            ComponentType.ReadOnly<Player>(),
            ComponentType.ReadOnly<PlayerActionMap>());

        currentOffset = defaultOffset;
        targetOffset = defaultOffset;

        if (cameraOffset == null)
            Debug.LogError("CameraZoomController: CameraOffset not assigned!");
    }

    private void OnEnable()
    {
        UpdateManager.RegisterObserver(this);
        SetOffsetInstant(defaultOffset);
    }

    private void OnDisable()
    {
        UpdateManager.UnregisterObserver(this);
    }

    public void ObservedUpdate()
    {
        if (!EnsurePlayerEntity()) return;
        if (cameraOffset == null) return;

        PlayerActionMap actionMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity);

        if (actionMap.activeActionMap != lastActionMap)
        {
            lastActionMap = actionMap.activeActionMap;
            SetOffsetInstant(defaultOffset);
        }

        if (actionMap.activeActionMap != ActionMaps.ControlUnits) return;

        float rawZoom = 0f;
        if (entityManager.IsComponentEnabled<ZoomPlayerInput>(playerEntity))
            rawZoom = entityManager.GetComponentData<ZoomPlayerInput>(playerEntity).zoomInput;

        CalculateOffset(rawZoom);

        currentOffset = Mathf.SmoothDamp(currentOffset, targetOffset, ref offsetVelocity, smoothTime);

        Vector2 scopeTarget = ComputeScopeOffsetTarget();
        currentScopeOffset = Vector2.SmoothDamp(currentScopeOffset, scopeTarget, ref scopeOffsetVelocity, scopeSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        ApplyOffsetToCamera(currentOffset);
    }

    // Camera-local x/y toward the aim point; z stays the zoom. CameraShakeDriver adds on top of whatever absolute value is written here.
    private Vector2 ComputeScopeOffsetTarget()
    {
        if (!entityManager.HasComponent<PlayerArsenal>(playerEntity)
            || !entityManager.HasComponent<PlayerAimPoint>(playerEntity)
            || !entityManager.HasComponent<LocalTransform>(playerEntity)) return Vector2.zero;
        if (!entityManager.IsComponentEnabled<ScopePlayerInput>(playerEntity)) return Vector2.zero;
        if (entityManager.GetComponentData<PlayerArsenal>(playerEntity).equippedGun != ItemType.Rifle) return Vector2.zero;

        PlayerAimPoint aimPoint = entityManager.GetComponentData<PlayerAimPoint>(playerEntity);
        Camera mainCamera = Camera.main;
        if (mainCamera == null) return Vector2.zero;

        float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        Vector3 toAim = (Vector3)(aimPoint.worldPoint - playerPosition);
        toAim.y = 0f;
        toAim = Vector3.ClampMagnitude(toAim, scopeOffsetMetres);

        Transform cameraTransform = mainCamera.transform;
        return new Vector2(Vector3.Dot(toAim, cameraTransform.right), Vector3.Dot(toAim, cameraTransform.up));
    }

    private void CalculateOffset(float rawZoom)
    {
        if (Mathf.Abs(rawZoom) > 0.01f && Mathf.Abs(lastZoomInput) < 0.01f)
        {
            float direction = -Mathf.Sign(rawZoom);
            targetOffset -= direction * zoomStep;
            targetOffset = Mathf.Clamp(targetOffset, farthestOffset, closestOffset);
        }
        lastZoomInput = rawZoom;
    }

    private bool EnsurePlayerEntity()
    {
        // Leaving play mode disposes the world a frame before this stops being updated; the cached EntityManager then throws on any use.
        World defaultWorld = World.DefaultGameObjectInjectionWorld;
        if (defaultWorld == null || !defaultWorld.IsCreated) return false;

        if (hasPlayer)
        {
            // Loading a save replaces the player entity; re-resolve when the cached handle died.
            if (entityManager.Exists(playerEntity) && entityManager.HasComponent<Player>(playerEntity)) return true;
            hasPlayer = false;
        }

        if (playerQuery.IsEmpty) return false;

        playerEntity = playerQuery.GetSingletonEntity();
        hasPlayer = true;
        return true;
    }

    private void ApplyOffsetToCamera(float offset)
    {
        cameraOffset.Offset = new Vector3(currentScopeOffset.x, currentScopeOffset.y, offset);
    }

    public void ResetOffset()
    {
        targetOffset = defaultOffset;
        lastZoomInput = 0f;
    }

    public void SetOffsetInstant(float offset)
    {
        offset = Mathf.Clamp(offset, farthestOffset, closestOffset);
        currentOffset = offset;
        targetOffset = offset;
        offsetVelocity = 0f;
        lastZoomInput = 0f;
        ApplyOffsetToCamera(currentOffset);
    }
}
