using Unity.Cinemachine;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// One gameplay camera wrapped in a mix with its own zoomed-out camera, so zooming never has to hand over between cameras.
public struct StrategicZoomMix
{
    public CinemachineCameraType cameraType;
    public CinemachineMixingCamera mixingCamera;
    public CinemachineCamera closeCamera;
    public CinemachineCamera zoomedOutCamera;
}

public class StrategicRigDriver : MonoBehaviour
{
    private static readonly int StrategicLayerFadeId = Shader.PropertyToID("_StrategicLayerFade");
    private static readonly int TerrainDirectionalStrengthId = Shader.PropertyToID("_TerrainDirectionalStrength");
    private static readonly int TerrainFocusPositionId = Shader.PropertyToID("_TerrainFocusPosition");
    private static readonly int TiltShiftStrengthId = Shader.PropertyToID("_TiltShiftStrength");
    private static readonly int TiltShiftCenterYId = Shader.PropertyToID("_TiltShiftCenterY");
    private static readonly int TiltShiftBandHalfHeightId = Shader.PropertyToID("_TiltShiftBandHalfHeight");
    private static readonly int TiltShiftFalloffId = Shader.PropertyToID("_TiltShiftFalloff");
    private static readonly int TiltShiftMaxPixelsId = Shader.PropertyToID("_TiltShiftMaxPixels");
    private static readonly int ZoomOutlineSuppressionId = Shader.PropertyToID("_ZoomOutlineSuppression");

    // Built at runtime by StrategicRigRuntime; the first entry is the fallback for camera types that have no mix of their own.
    private StrategicZoomMix[] zoomMixes = new StrategicZoomMix[0];
    private Transform focusTarget;
    private Transform[] zoomedOutFocusProxies = new Transform[0];
    private CinemachineFollow[] zoomedOutFollows = new CinemachineFollow[0];
    private bool hasFocusLimit;
    private float2 focusLimitMinMetres;
    private float2 focusLimitMaxMetres;
    [SerializeField] private StrategicZoomProfile zoomProfile;
    [SerializeField] private ScriptableRendererFeature tiltShiftFeature;
    [Tooltip("Edge-detect outline passes: fine at ground level, thick black borders from the miniature camera.")]
    [SerializeField] private ScriptableRendererFeature[] outlineFeaturesOffWhileZoomed;

    public float ScatterDistanceMultiplier { get; private set; } = 1f;
    public float HudFade { get; private set; }

    // Above the camera manager's active priority, for camera types that have no zoom mix of their own (aiming, unit control, map).
    private const int LivePriorityWhileZoomed = 500;
    private const float TiltShiftBandHalfHeight = 0.18f;
    private const float TiltShiftFalloff = 0.40f;
    private const float TiltShiftMaxPixels = 12f;

    private World cachedSizeWorld;
    private EntityQuery sizeScalesQuery;
    private World cachedViewStateWorld;
    private EntityQuery simulationViewStateQuery;
    private EntityQuery cameraAttentionRequestQuery;
    private bool takenOver;
    private readonly ZoomedShadowRange zoomedShadowRange = new ZoomedShadowRange();
    // Made on first use: its shader property ids cannot be looked up while this component is being constructed.
    private CachedSunShadowCache cachedSunShadowCache;

    // Called by StrategicRigRuntime before the rig object is switched on.
    public void Initialise(StrategicZoomMix[] mixes, StrategicZoomProfile profile, ScriptableRendererFeature tiltShift, ScriptableRendererFeature[] outlineFeatures)
    {
        zoomMixes = mixes ?? new StrategicZoomMix[0];
        zoomProfile = profile;
        tiltShiftFeature = tiltShift;
        outlineFeaturesOffWhileZoomed = outlineFeatures;

        zoomedOutFocusProxies = new Transform[zoomMixes.Length];
        zoomedOutFollows = new CinemachineFollow[zoomMixes.Length];
        for (int mixIndex = 0; mixIndex < zoomMixes.Length; mixIndex++)
        {
            GameObject proxyObject = new GameObject("StrategicFocusProxy_" + mixIndex);
            proxyObject.hideFlags = HideFlags.DontSave;
            proxyObject.transform.SetParent(transform, false);
            zoomedOutFocusProxies[mixIndex] = proxyObject.transform;
            if (zoomMixes[mixIndex].zoomedOutCamera != null)
                zoomedOutFollows[mixIndex] = zoomMixes[mixIndex].zoomedOutCamera.GetComponent<CinemachineFollow>();
        }
    }

    private void OnDestroy()
    {
        foreach (Transform proxy in zoomedOutFocusProxies)
        {
            if (proxy != null)
                Destroy(proxy.gameObject);
        }
    }

    public bool TryGetFocusLimit(out Vector2 focusMinMetres, out Vector2 focusMaxMetres)
    {
        focusMinMetres = new Vector2(focusLimitMinMetres.x, focusLimitMinMetres.y);
        focusMaxMetres = new Vector2(focusLimitMaxMetres.x, focusLimitMaxMetres.y);
        return hasFocusLimit;
    }

    // BigWorldTest BW-D6, computed from the live rig, no authored inset.
    private void UpdateFocusLimit()
    {
        hasFocusLimit = false;
        if (!TerrainWorldBoundsLookup.TryGetWorldBounds(out TerrainWorldBounds worldBounds))
            return;

        for (int mixIndex = 0; mixIndex < zoomMixes.Length; mixIndex++)
        {
            CinemachineFollow follow = zoomedOutFollows[mixIndex];
            if (zoomMixes[mixIndex].zoomedOutCamera == null || follow == null)
                continue;

            float3 offset = (float3)follow.FollowOffset;
            float verticalFieldOfView = zoomMixes[mixIndex].zoomedOutCamera.Lens.FieldOfView;
            float farClip = zoomMixes[mixIndex].zoomedOutCamera.Lens.FarClipPlane;
            float aspect = Camera.main != null ? Camera.main.aspect : 16f / 9f;
            float4 footprint = StrategicFocusLimit.ComputeGroundFootprintExtents(offset, verticalFieldOfView, aspect, farClip);
            // The sea sheet covers the far clip all round the camera.
            float4 reach = StrategicFocusLimit.ComputeDrawnReachBeyondLand(worldBounds, farClip);
            StrategicFocusLimit.TryComputeFocusRectangle(worldBounds.landMinMetres, worldBounds.landMaxMetres, reach, footprint,
                out focusLimitMinMetres, out focusLimitMaxMetres);
            hasFocusLimit = true;
            return;
        }
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(StrategicLayerFadeId, 0f);
        Shader.SetGlobalFloat(TerrainDirectionalStrengthId, 1f);
        ScatterDistanceMultiplier = 1f;
        HudFade = 0f;
        Shader.SetGlobalFloat(TiltShiftStrengthId, 0f);
        Shader.SetGlobalFloat(ZoomOutlineSuppressionId, 0f);
        zoomedShadowRange.Restore();
        if (cachedSunShadowCache != null)
            cachedSunShadowCache.Release();
        SetTiltShiftActive(false);
        SetOutlinesActive(true);
    }

    private void LateUpdate()
    {
        float mix = StrategicZoomState.Mix01;
        int liveMixIndex = ResolveLiveMixIndex(out bool currentCameraHasItsOwnMix);
        UpdateTakeover(mix > 0.001f && !currentCameraHasItsOwnMix, liveMixIndex);
        UpdateFocusLimit();
        ApplyMixingWeights(mix);
        if (liveMixIndex >= 0 && zoomMixes[liveMixIndex].closeCamera != null)
            focusTarget = zoomMixes[liveMixIndex].closeCamera.Follow;

        if (focusTarget != null)
            Shader.SetGlobalVector(TerrainFocusPositionId, focusTarget.position);
        UpdateShadowRange(mix > 0.001f);
        if (cachedSunShadowCache == null)
            cachedSunShadowCache = new CachedSunShadowCache();
        if (focusTarget != null)
            cachedSunShadowCache.Tick(Camera.main, focusTarget.position);
        else
            cachedSunShadowCache.Release();
        PublishSimulationViewState(mix);

        if (zoomProfile == null)
            return;

        Shader.SetGlobalFloat(StrategicLayerFadeId, zoomProfile.EvaluateStrategicLayerFade(mix));
        Shader.SetGlobalFloat(TerrainDirectionalStrengthId, zoomProfile.EvaluateGroundDirectionalStrength(mix));
        ScatterDistanceMultiplier = zoomProfile.EvaluateScatterDistanceMultiplier(mix);
        HudFade = zoomProfile.EvaluateHudFade(mix);

        ApplyDepthOfField(zoomProfile.EvaluateDofStrength(mix));
        ApplyOutlineFade(mix, zoomProfile.outlinesGoneAtMix01);
        StrategicSizeScales sizeScales = new StrategicSizeScales();
        zoomProfile.EvaluateSizeScales(mix, out sizeScales.wandererScale, out sizeScales.hordeScale, out sizeScales.vehicleScale,
            out sizeScales.landmarkScale, out sizeScales.playerScale);
        PublishSizeScales(sizeScales);
    }

    // Simulation tiers shrink their radii by this; no ECS system can read the static zoom state from Burst.
    private void PublishSimulationViewState(float strategicMix01)
    {
        World defaultWorld = World.DefaultGameObjectInjectionWorld;
        if (defaultWorld == null || !defaultWorld.IsCreated)
            return;
        if (cachedViewStateWorld != defaultWorld)
        {
            cachedViewStateWorld = defaultWorld;
            simulationViewStateQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<SimulationViewState>());
            cameraAttentionRequestQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<CameraAttentionRequest>());
        }
        if (simulationViewStateQuery.CalculateEntityCount() == 0)
            defaultWorld.EntityManager.CreateSingleton(new SimulationViewState());
        simulationViewStateQuery.SetSingleton(new SimulationViewState { strategicMix01 = strategicMix01 });
        ConsumeCameraAttentionRequests(defaultWorld.EntityManager);
    }

    // The player or the caravan is under attack, or someone walked up to talk: ease back to the normal view, as the zoom key would.
    private void ConsumeCameraAttentionRequests(EntityManager entityManager)
    {
        if (cameraAttentionRequestQuery.IsEmptyIgnoreFilter)
            return;
        StrategicZoomState.SetStrategicTarget(false);
        entityManager.DestroyEntity(cameraAttentionRequestQuery);
    }

    private void PublishSizeScales(StrategicSizeScales scales)
    {
        World defaultWorld = World.DefaultGameObjectInjectionWorld;
        if (defaultWorld == null || !defaultWorld.IsCreated)
            return;
        if (cachedSizeWorld != defaultWorld)
        {
            cachedSizeWorld = defaultWorld;
            sizeScalesQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<StrategicSizeScales>());
        }
        if (sizeScalesQuery.CalculateEntityCount() == 0)
            defaultWorld.EntityManager.CreateSingleton(StrategicSizeScales.Identity());
        sizeScalesQuery.SetSingleton(scales);
    }

    // The mix of the camera the manager has live; a camera type without one falls back to the first mix (the on-foot camera).
    private int ResolveLiveMixIndex(out bool currentCameraHasItsOwnMix)
    {
        currentCameraHasItsOwnMix = false;
        if (zoomMixes.Length == 0)
            return -1;
        CameraManager manager = CameraManager.Instance;
        if (manager == null)
            return 0;
        CinemachineCameraType currentType = manager.GetCurrentCamera();
        for (int mixIndex = 0; mixIndex < zoomMixes.Length; mixIndex++)
        {
            if (zoomMixes[mixIndex].cameraType != currentType)
                continue;
            currentCameraHasItsOwnMix = true;
            return mixIndex;
        }
        return 0;
    }

    // Only for a live camera with no mix of its own: the fallback mix is forced live while zoomed. CameraManager.SwitchCamera rewrites
    // priorities on every switch, so the priority is re-asserted every zoomed frame.
    private void UpdateTakeover(bool takeOver, int fallbackMixIndex)
    {
        if (fallbackMixIndex < 0 || zoomMixes[fallbackMixIndex].mixingCamera == null)
            return;

        if (takeOver)
        {
            takenOver = true;
            PrioritySettings live = zoomMixes[fallbackMixIndex].mixingCamera.Priority;
            live.Enabled = true;
            live.Value = LivePriorityWhileZoomed;
            zoomMixes[fallbackMixIndex].mixingCamera.Priority = live;
        }
        else if (takenOver)
        {
            takenOver = false;
            // Hand the priorities back to whichever camera the manager considers live right now.
            CameraManager manager = CameraManager.Instance;
            if (manager != null)
                manager.SwitchCamera(manager.GetCurrentCamera());
        }
    }

    private void ApplyMixingWeights(float mix)
    {
        for (int mixIndex = 0; mixIndex < zoomMixes.Length; mixIndex++)
        {
            StrategicZoomMix zoomMix = zoomMixes[mixIndex];
            if (zoomMix.mixingCamera == null || zoomMix.closeCamera == null || zoomMix.zoomedOutCamera == null)
                continue;

            // The close camera's target can be assigned after the rig is built (player spawn, boarding the caravan).
            Transform realFocus = zoomMix.closeCamera.Follow;
            Transform proxy = mixIndex < zoomedOutFocusProxies.Length ? zoomedOutFocusProxies[mixIndex] : null;
            // Without world bounds the camera follows the real target directly, exactly as before the limit existed.
            if (realFocus == null || proxy == null || !hasFocusLimit)
            {
                if (zoomMix.zoomedOutCamera.Follow != realFocus)
                    zoomMix.zoomedOutCamera.Follow = realFocus;
            }
            else
            {
                Vector3 limitedPosition = StrategicFocusLimit.ClampFocus(realFocus.position, focusLimitMinMetres, focusLimitMaxMetres);
                proxy.SetPositionAndRotation(limitedPosition, realFocus.rotation);
                if (zoomMix.zoomedOutCamera.Follow != proxy)
                    zoomMix.zoomedOutCamera.Follow = proxy;
            }

            // Weight index is hierarchy order inside the mixing camera, not field order.
            int closeIndex = zoomMix.mixingCamera.ChildCameras.IndexOf(zoomMix.closeCamera);
            int zoomedOutIndex = zoomMix.mixingCamera.ChildCameras.IndexOf(zoomMix.zoomedOutCamera);
            if (closeIndex < 0 || zoomedOutIndex < 0)
                continue;

            zoomMix.mixingCamera.SetWeight(closeIndex, 1f - mix);
            zoomMix.mixingCamera.SetWeight(zoomedOutIndex, mix);
        }
    }

    // Screen-Y band blur and grade live in the Painted Post pass (cheap enough for Switch).
    private void ApplyDepthOfField(float strength)
    {
        Shader.SetGlobalFloat(TiltShiftStrengthId, strength);
        SetTiltShiftActive(strength > 0f);
        if (strength <= 0f)
            return;

        float centerViewportY = 0.5f;
        Camera activeCamera = Camera.main;
        if (activeCamera != null && focusTarget != null)
            centerViewportY = Mathf.Clamp01(activeCamera.WorldToViewportPoint(focusTarget.position).y);
        Shader.SetGlobalFloat(TiltShiftCenterYId, centerViewportY);
        Shader.SetGlobalFloat(TiltShiftBandHalfHeightId, TiltShiftBandHalfHeight);
        Shader.SetGlobalFloat(TiltShiftFalloffId, TiltShiftFalloff);
        Shader.SetGlobalFloat(TiltShiftMaxPixelsId, TiltShiftMaxPixels);
    }

    private void UpdateShadowRange(bool zoomed)
    {
        Camera activeCamera = Camera.main;
        // Benchmark proof switch: zoomed shadow range never applies.
        if (BenchmarkFeatureSwitches.ZoomedShadowsAreOff || !zoomed || activeCamera == null || focusTarget == null)
        {
            zoomedShadowRange.Restore();
            return;
        }
        float cameraToFocusMetres = Vector3.Distance(activeCamera.transform.position, focusTarget.position);
        zoomedShadowRange.Apply(cameraToFocusMetres, TerrainPlatformProfile.Active.maxZoomedShadowDistanceMetres);
    }

    // Outlines fade out over the first part of the zoom (switching them off in one frame flashed black lines across the hills);
    // the passes are only switched off once fully faded, so zoomed out still saves their cost.
    private void ApplyOutlineFade(float mix, float fullyFadedAtMix)
    {
        float suppression = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(mix / Mathf.Max(fullyFadedAtMix, 0.01f)));
        Shader.SetGlobalFloat(ZoomOutlineSuppressionId, suppression);
        // Benchmark proof switch: outline features stay inactive at every zoom.
        SetOutlinesActive(!BenchmarkFeatureSwitches.OutlinesAreOff && suppression < 1f);
    }

    // Renderer features are shared assets, so the on/off state is restored whenever the zoom ends or this component is disabled.
    private void SetTiltShiftActive(bool active)
    {
        if (tiltShiftFeature != null && tiltShiftFeature.isActive != active)
            tiltShiftFeature.SetActive(active);
    }

    private void SetOutlinesActive(bool active)
    {
        if (outlineFeaturesOffWhileZoomed == null)
            return;
        foreach (ScriptableRendererFeature outlineFeature in outlineFeaturesOffWhileZoomed)
        {
            if (outlineFeature != null && outlineFeature.isActive != active)
                outlineFeature.SetActive(active);
        }
    }
}
