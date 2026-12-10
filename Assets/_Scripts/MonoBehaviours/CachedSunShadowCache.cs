using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Draws the shadow casters that cannot move once, into square rings of ground around the camera focus, and keeps each ring until
// the focus has travelled or its casters change. URP's cascades are left with the moving casters only; receivers take the darker
// of the two (StitchCachedShadow.hlsl). The sun's direction is fixed in this game, so a drawn ring never goes stale by itself.
public class CachedSunShadowCache
{
    // 0 shows the scene without the cached term (still casters then cast nothing); captures compare 0 against 1.
    public static float Strength = 1f;
    // For before-and-after captures: the cache lets go and the cascades draw every caster, as the game did before it.
    public static bool IsSwitchedOffForComparison = false;
    public static bool IsSwitchedOnForComparison = false;
    // Tints each ring's ground a different colour in the Game view.
    public static bool ShowRingTint = false;

    public static int RingsDrawnSinceStart { get; private set; }
    public static double LastRingDrawMilliseconds { get; private set; }

    private const float InnermostRingWidthMetres = 64f;
    private const float LowestCasterHeightMetres = -60f;
    private const float HighestCasterHeightMetres = 260f;
    private const float RingEdgeFadeFraction = 0.1f;
    private const float SunAngleToleranceDegrees = 0.25f;
    // Inner rings sit inside the resident tiles and draw the real ground and walls; outer rings draw the stand-in's hills.
    private const int RingsThatDrawRealGround = 2;
    // A tile streams in over several frames; one redraw after it settles covers the burst.
    private const int FramesStillCastersMustSettle = 8;
    private const int LongestWaitForSettlingFrames = 40;
    private const uint EveryRenderingLayer = 0xFFFFFFFF;
    private const int FramesBetweenSunSearches = 30;

    private static readonly int[] RingTextureIds =
    {
        Shader.PropertyToID("_StitchCachedShadowRing0"), Shader.PropertyToID("_StitchCachedShadowRing1"),
        Shader.PropertyToID("_StitchCachedShadowRing2"), Shader.PropertyToID("_StitchCachedShadowRing3")
    };
    private static readonly int WorldToRingId = Shader.PropertyToID("_StitchCachedShadowWorldToRing");
    private static readonly int RingsDrawnId = Shader.PropertyToID("_StitchCachedShadowRingsDrawn");
    private static readonly int ParamsId = Shader.PropertyToID("_StitchCachedShadowParams");
    private static readonly int LightDirectionId = Shader.PropertyToID("_LightDirection");
    private static readonly int ShadowBiasId = Shader.PropertyToID("_ShadowBias");
    private static readonly ShaderTagId ShadowCasterPassTag = new ShaderTagId("ShadowCaster");
    private static readonly Vector3[] ViewportCorners =
    {
        new Vector3(0f, 0f, 1f), new Vector3(1f, 0f, 1f), new Vector3(0f, 1f, 1f), new Vector3(1f, 1f, 1f)
    };

    private readonly CachedShadowRingState[] ringStates = new CachedShadowRingState[CachedShadowRingMath.MaximumRingCount];
    private readonly Matrix4x4[] worldToRingMatrices = new Matrix4x4[CachedShadowRingMath.MaximumRingCount];
    private readonly Vector3[] viewCornerDirections = new Vector3[4];

    // Made when a ring is first drawn, so a session that never zooms out never pays for the outer rings.
    private readonly RenderTexture[] ringTextures = new RenderTexture[CachedShadowRingMath.MaximumRingCount];
    private Camera captureCamera;
    private int ringCount;
    private int ringResolution;
    private int ringWaitingToBeDrawn = CachedShadowRefreshScheduler.NoRing;
    private Vector2 focusInLightSpaceForWaitingRing;
    private CachedShadowLightBasis lightBasis;
    private Quaternion sunRotationWhenRingsWereDrawn;
    private bool isSubscribedToRendering;

    private Light sunLight;
    private UniversalAdditionalLightData sunLightData;
    private bool sunHadCustomShadowLayers;
    private RenderingLayerMask sunOriginalShadowRenderingLayers;

    private int stillCasterSetVersionSeen;
    private int frameStillCastersFirstChanged = -1;
    private int frameStillCastersLastChanged = -1;

    public void Tick(Camera gameCamera, Vector3 focusPoint)
    {
        TerrainPlatformProfile platformProfile = TerrainPlatformProfile.Active;
        int wantedRingCount = BenchmarkFeatureSwitches.CachedShadowsAreForcedOn || IsSwitchedOnForComparison
            ? CachedShadowRingMath.MaximumRingCount
            : Mathf.Min(platformProfile.cachedShadowRingCount, CachedShadowRingMath.MaximumRingCount);
        if (BenchmarkFeatureSwitches.CachedShadowsAreOff || IsSwitchedOffForComparison || wantedRingCount <= 0 || gameCamera == null || !TakeHoldOfSun())
        {
            Release();
            return;
        }

        EnsureRingTextures(wantedRingCount, Mathf.Max(platformProfile.cachedShadowRingResolution, 256));
        EnsureCaptureCamera();
        if (!isSubscribedToRendering)
        {
            RenderPipelineManager.beginContextRendering += DrawWaitingRing;
            isSubscribedToRendering = true;
        }
        CachedShadowSignals.CacheIsRunning = true;

        // The sun never moves in play; this only catches someone turning it in the Editor.
        if (Quaternion.Angle(sunLight.transform.rotation, sunRotationWhenRingsWereDrawn) > SunAngleToleranceDegrees)
        {
            sunRotationWhenRingsWereDrawn = sunLight.transform.rotation;
            lightBasis = CachedShadowRingMath.LightBasis(sunRotationWhenRingsWereDrawn);
            for (int ringIndex = 0; ringIndex < ringCount; ringIndex++)
                ringStates[ringIndex].isDrawn = false;
        }

        for (int cornerIndex = 0; cornerIndex < ViewportCorners.Length; cornerIndex++)
            viewCornerDirections[cornerIndex] = gameCamera.ViewportPointToRay(ViewportCorners[cornerIndex]).direction;
        float outermostRingWidthMetres = ringStates[ringCount - 1].widthMetres;
        float viewHalfExtentMetres = CachedShadowRingMath.ViewHalfExtentMetres(gameCamera.transform.position, viewCornerDirections,
            focusPoint, lightBasis, outermostRingWidthMetres * 0.5f);
        int ringCoveringView = CachedShadowRingMath.SmallestRingCoveringView(viewHalfExtentMetres, InnermostRingWidthMetres, ringCount);

        TakeInChangedStillCasters(ringCoveringView);

        Vector2 focusInLightSpace = CachedShadowRingMath.LightSpacePoint(focusPoint, lightBasis);
        ringWaitingToBeDrawn = CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, ringCount, ringCoveringView,
            focusInLightSpace, viewHalfExtentMetres);
        focusInLightSpaceForWaitingRing = focusInLightSpace;

        // Until the ring under the view exists the cascades keep every caster, so nothing is ever unshadowed.
        bool viewIsCovered = ringStates[ringCoveringView].isDrawn;
        SetSunShadowRenderingLayers(viewIsCovered ? EveryRenderingLayer & ~CachedShadowSignals.StillCasterRenderingLayerMask : EveryRenderingLayer);
        PublishShaderGlobals();
    }

    public void Release()
    {
        if (isSubscribedToRendering)
        {
            RenderPipelineManager.beginContextRendering -= DrawWaitingRing;
            isSubscribedToRendering = false;
        }
        CachedShadowSignals.CacheIsRunning = false;
        ringWaitingToBeDrawn = CachedShadowRefreshScheduler.NoRing;
        Shader.SetGlobalVector(ParamsId, Vector4.zero);
        Shader.SetGlobalVector(RingsDrawnId, Vector4.zero);

        if (sunLightData != null)
        {
            // Renderers already moved onto the still-caster layer keep casting only while the sun's shadow mask includes that layer.
            sunLightData.shadowRenderingLayers = sunHadCustomShadowLayers ? sunOriginalShadowRenderingLayers : (RenderingLayerMask)EveryRenderingLayer;
            sunLightData.customShadowLayers = sunHadCustomShadowLayers || CachedShadowSignals.StillCasterSetVersion != 0;
        }
        sunLight = null;
        sunLightData = null;

        DestroyRingTextures();
        if (captureCamera != null)
        {
            Object.Destroy(captureCamera.gameObject);
            captureCamera = null;
        }
        ringCount = 0;
    }

    private bool TakeHoldOfSun()
    {
        if (sunLight != null && sunLight.isActiveAndEnabled && sunLight.shadows != LightShadows.None)
            return true;
        if (sunLightData != null)
            Release();

        Light candidate = RenderSettings.sun;
        if (candidate == null && Time.frameCount % FramesBetweenSunSearches == 0)
            candidate = FindShadowCastingDirectionalLight();
        if (candidate == null || !candidate.isActiveAndEnabled || candidate.type != LightType.Directional || candidate.shadows == LightShadows.None)
            return false;
        if (!candidate.TryGetComponent(out UniversalAdditionalLightData candidateData))
            return false;

        sunLight = candidate;
        sunLightData = candidateData;
        sunHadCustomShadowLayers = candidateData.customShadowLayers;
        sunOriginalShadowRenderingLayers = candidateData.shadowRenderingLayers;
        sunRotationWhenRingsWereDrawn = candidate.transform.rotation;
        lightBasis = CachedShadowRingMath.LightBasis(sunRotationWhenRingsWereDrawn);
        return true;
    }

    private static Light FindShadowCastingDirectionalLight()
    {
        Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int lightIndex = 0; lightIndex < lights.Length; lightIndex++)
        {
            if (lights[lightIndex].isActiveAndEnabled && lights[lightIndex].type == LightType.Directional && lights[lightIndex].shadows != LightShadows.None)
                return lights[lightIndex];
        }
        return null;
    }

    private void SetSunShadowRenderingLayers(uint shadowRenderingLayers)
    {
        if (!sunLightData.customShadowLayers)
            sunLightData.customShadowLayers = true;
        if ((uint)sunLightData.shadowRenderingLayers != shadowRenderingLayers)
            sunLightData.shadowRenderingLayers = shadowRenderingLayers;
    }

    private void EnsureRingTextures(int wantedRingCount, int wantedRingResolution)
    {
        if (ringCount == wantedRingCount && ringResolution == wantedRingResolution)
            return;
        DestroyRingTextures();
        ringCount = wantedRingCount;
        ringResolution = wantedRingResolution;
        for (int ringIndex = 0; ringIndex < ringStates.Length; ringIndex++)
        {
            ringStates[ringIndex] = new CachedShadowRingState();
            ringStates[ringIndex].widthMetres = CachedShadowRingMath.RingWidthMetres(InnermostRingWidthMetres, ringIndex);
            worldToRingMatrices[ringIndex] = Matrix4x4.identity;
        }
    }

    private RenderTexture RingTexture(int ringIndex)
    {
        if (ringTextures[ringIndex] != null)
            return ringTextures[ringIndex];
        RenderTextureDescriptor descriptor = new RenderTextureDescriptor(ringResolution, ringResolution, GraphicsFormat.None, GraphicsFormat.D16_UNorm);
        RenderTexture ringTexture = new RenderTexture(descriptor);
        ringTexture.name = "StitchCachedShadowRing" + ringIndex;
        ringTexture.filterMode = FilterMode.Bilinear;
        ringTexture.wrapMode = TextureWrapMode.Clamp;
        ringTexture.hideFlags = HideFlags.HideAndDontSave;
        ringTexture.Create();
        ringTextures[ringIndex] = ringTexture;
        return ringTexture;
    }

    private void DestroyRingTextures()
    {
        for (int ringIndex = 0; ringIndex < ringTextures.Length; ringIndex++)
        {
            if (ringTextures[ringIndex] == null)
                continue;
            ringTextures[ringIndex].Release();
            Object.Destroy(ringTextures[ringIndex]);
            ringTextures[ringIndex] = null;
        }
    }

    private void EnsureCaptureCamera()
    {
        if (captureCamera != null)
            return;
        GameObject cameraObject = new GameObject("CachedSunShadowCaptureCamera");
        cameraObject.hideFlags = HideFlags.HideAndDontSave;
        captureCamera = cameraObject.AddComponent<Camera>();
        // Never renders by itself: it only lends its box to the cull, so casters the game camera cannot see are found.
        captureCamera.enabled = false;
        captureCamera.orthographic = true;
        captureCamera.aspect = 1f;
        captureCamera.nearClipPlane = 0f;
    }

    private void TakeInChangedStillCasters(int ringCoveringView)
    {
        int frame = Time.frameCount;
        if (stillCasterSetVersionSeen != CachedShadowSignals.StillCasterSetVersion)
        {
            stillCasterSetVersionSeen = CachedShadowSignals.StillCasterSetVersion;
            if (frameStillCastersFirstChanged < 0)
                frameStillCastersFirstChanged = frame;
            frameStillCastersLastChanged = frame;
        }
        if (frameStillCastersFirstChanged >= 0)
        {
            bool hasSettled = frame - frameStillCastersLastChanged >= FramesStillCastersMustSettle;
            bool hasWaitedLongEnough = frame - frameStillCastersFirstChanged >= LongestWaitForSettlingFrames;
            if (hasSettled || hasWaitedLongEnough)
            {
                CachedShadowRefreshScheduler.MarkEveryRingChanged(ringStates, ringCount, ringCoveringView);
                frameStillCastersFirstChanged = -1;
            }
        }

        List<Bounds> changedWorldBoxes = CachedShadowSignals.ChangedWorldBoxes;
        for (int boxIndex = 0; boxIndex < changedWorldBoxes.Count; boxIndex++)
            CachedShadowRefreshScheduler.MarkRingsTouchingBoxChanged(ringStates, ringCount, ringCoveringView, changedWorldBoxes[boxIndex], lightBasis);
        changedWorldBoxes.Clear();
    }

    private void DrawWaitingRing(ScriptableRenderContext context, List<Camera> cameras)
    {
        int ringIndex = ringWaitingToBeDrawn;
        if (ringIndex == CachedShadowRefreshScheduler.NoRing || ringIndex >= ringCount || captureCamera == null)
            return;
        ringWaitingToBeDrawn = CachedShadowRefreshScheduler.NoRing;
        double startedAt = Time.realtimeSinceStartupAsDouble;

        float ringWidthMetres = ringStates[ringIndex].widthMetres;
        Vector2 ringCentreInLightSpace = CachedShadowRingMath.SnapToRingTexels(focusInLightSpaceForWaitingRing, ringWidthMetres, ringResolution);
        CachedShadowRingMath.RingCaptureBox(ringCentreInLightSpace, lightBasis, ringWidthMetres, LowestCasterHeightMetres, HighestCasterHeightMetres,
            out Vector3 eyePosition, out float depthRangeMetres);
        Matrix4x4 viewMatrix = CachedShadowRingMath.RingViewMatrix(eyePosition, lightBasis);
        Matrix4x4 projectionMatrix = CachedShadowRingMath.RingProjectionMatrix(ringWidthMetres, depthRangeMetres);

        captureCamera.transform.SetPositionAndRotation(eyePosition, lightBasis.rotation);
        captureCamera.orthographicSize = ringWidthMetres * 0.5f;
        captureCamera.farClipPlane = depthRangeMetres;
        if (!captureCamera.TryGetCullingParameters(out ScriptableCullingParameters cullingParameters))
            return;
        cullingParameters.cullingOptions &= ~CullingOptions.ShadowCasters;

        FarViewRealGroundGateSystem realGroundGate = null;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world != null && world.IsCreated)
            realGroundGate = world.GetExistingSystemManaged<FarViewRealGroundGateSystem>();
        if (realGroundGate != null)
            realGroundGate.ApplyShadowCasterPassesForCachedShadowCapture(ringIndex < RingsThatDrawRealGround);

        CullingResults cullingResults = context.Cull(ref cullingParameters);
        SortingSettings sortingSettings = new SortingSettings(captureCamera);
        sortingSettings.criteria = SortingCriteria.None;
        DrawingSettings drawingSettings = new DrawingSettings(ShadowCasterPassTag, sortingSettings);
        drawingSettings.enableInstancing = true;
        drawingSettings.enableDynamicBatching = false;
        FilteringSettings filteringSettings = new FilteringSettings(RenderQueueRange.all, -1, CachedShadowSignals.StillCasterRenderingLayerMask);
        RendererListParams rendererListParams = new RendererListParams(cullingResults, drawingSettings, filteringSettings);
        RendererList stillCasters = context.CreateRendererList(ref rendererListParams);

        CommandBuffer commands = CommandBufferPool.Get("Cached Sun Shadow Ring");
        commands.SetRenderTarget(RingTexture(ringIndex));
        commands.ClearRenderTarget(true, false, Color.clear);
        commands.SetViewProjectionMatrices(viewMatrix, projectionMatrix);
        commands.SetGlobalVector(LightDirectionId, -lightBasis.forward);
        commands.SetGlobalVector(ShadowBiasId, CachedShadowRingMath.ShadowCasterBias(ringWidthMetres, ringResolution));
        // A spot light's shadow pass can leave this on, and a ShadowCaster pass then biases toward a point, not along the sun.
        commands.DisableShaderKeyword("_CASTING_PUNCTUAL_LIGHT_SHADOW");
        commands.SetGlobalDepthBias(1f, 2.5f);
        commands.DrawRendererList(stillCasters);
        commands.SetGlobalDepthBias(0f, 0f);
        context.ExecuteCommandBuffer(commands);
        context.Submit();
        CommandBufferPool.Release(commands);

        if (realGroundGate != null)
            realGroundGate.RestorePassesAfterCachedShadowCapture();

        ringStates[ringIndex].isDrawn = true;
        ringStates[ringIndex].isDirty = false;
        ringStates[ringIndex].centreInLightSpace = ringCentreInLightSpace;
        worldToRingMatrices[ringIndex] = CachedShadowRingMath.WorldToRingTexture(viewMatrix, projectionMatrix, SystemInfo.usesReversedZBuffer);
        PublishShaderGlobals();

        RingsDrawnSinceStart++;
        LastRingDrawMilliseconds = (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;
    }

    private void PublishShaderGlobals()
    {
        Vector4 ringsDrawn = Vector4.zero;
        for (int ringIndex = 0; ringIndex < ringCount; ringIndex++)
            ringsDrawn[ringIndex] = ringStates[ringIndex].isDrawn ? 1f : 0f;
        for (int ringIndex = 0; ringIndex < ringCount; ringIndex++)
        {
            if (ringTextures[ringIndex] != null)
                Shader.SetGlobalTexture(RingTextureIds[ringIndex], ringTextures[ringIndex]);
        }
        Shader.SetGlobalMatrixArray(WorldToRingId, worldToRingMatrices);
        Shader.SetGlobalVector(RingsDrawnId, ringsDrawn);
        Shader.SetGlobalVector(ParamsId, new Vector4(ringCount, RingEdgeFadeFraction, Mathf.Clamp01(Strength), ShowRingTint ? 1f : 0f));
    }
}
