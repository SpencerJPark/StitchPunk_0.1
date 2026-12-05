using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

// Keeps a camera-following RG/BA trample field texture: decays and scrolls last step's field, then stamps this step's presses.
[ExecuteAlways]
[AddComponentMenu("Stitch Punk/Terrain/Grass Trample Field Renderer")]
public class GrassTrampleFieldRenderer : MonoBehaviour
{
    public float stepsPerSecond = 8f;
    // Named differently from the old single-window fields on purpose: scenes serialized 128/512 there and must not carry over.
    public float closeWindowSizeMetres = GrassTrampleLayers.CloseWindowSizeMetres;
    public int closeTexelsPerSide = GrassTrampleLayers.CloseTexelsPerSide;
    public float farWindowSizeMetres = GrassTrampleLayers.FarWindowSizeMetres;
    public int farTexelsPerSide = GrassTrampleLayers.FarTexelsPerSide;
    public float grassRecoverySeconds = 1.5f;
    public float wheatRecoverySeconds = 90f;
    [Tooltip("Slow press under which a lying plant lets go of the direction it fell in; the carpet renderer pushes the slow cover's press knee here.")]
    public float heldDirectionReleasePress = 0.3f;
    public bool forceOff;
    [Tooltip("Ground height the camera view ray is intersected with to find the window focus; match the carpet renderer.")]
    public float groundPlaneHeightMetres = 0f;

    public int LastStampsDrawnThisStep { get; private set; }
    public int LastEcsStampCount { get; private set; }
    public float MeasuredStepsPerSecond { get; private set; }
    // Stored value lost per real second for the fast (B) and slow (A) channels, as configured.
    public Vector2 EffectiveDecayPerSecond
    {
        get
        {
            return new Vector2(
                1f / math.max(0.001f, grassRecoverySeconds),
                1f / math.max(0.001f, wheatRecoverySeconds));
        }
    }
    public RenderTexture CurrentFieldTexture { get { return closeMask.currentField; } }

    const int StampCapacity = 4096;
    const float FocusRayMaxDistanceMetres = 120f;
    const float FarViewFocusRayMaxDistanceMetres = 2000f;
    const float MaxStepDeltaSeconds = 0.5f;
    const int RollingStepTimestampCount = 16;

    static readonly int FieldGlobalId = Shader.PropertyToID("_StitchTrampleField");
    static readonly int WindowGlobalId = Shader.PropertyToID("_StitchTrampleWindow");
    static readonly int DecaySourceId = Shader.PropertyToID("_StitchTrampleSource");
    static readonly int DecayScrollUvId = Shader.PropertyToID("_StitchTrampleScrollUv");
    static readonly int DecayPerStepId = Shader.PropertyToID("_StitchTrampleDecayPerStep");
    static readonly int StampBufferId = Shader.PropertyToID("_StitchTrampleStamps");
    static readonly int StampWindowId = Shader.PropertyToID("_StitchTrampleStampWindow");
    static readonly int HeldDirectionGlobalId = Shader.PropertyToID("_StitchTrampleHeldDirection");
    static readonly int FarFieldGlobalId = Shader.PropertyToID("_StitchTrampleFarField");
    static readonly int FarWindowGlobalId = Shader.PropertyToID("_StitchTrampleFarWindow");
    static readonly int FarHeldDirectionGlobalId = Shader.PropertyToID("_StitchTrampleFarHeldDirection");
    static readonly int PreviousFieldId = Shader.PropertyToID("_StitchTramplePreviousField");
    static readonly int PreviousScrollUvId = Shader.PropertyToID("_StitchTramplePreviousScrollUv");
    static readonly int HeldReleasePressId = Shader.PropertyToID("_StitchTrampleHeldReleasePress");
    const int HeldDirectionStampPass = 2;

    struct DebugStampRequest
    {
        public float2 positionXZ;
        public float2 directionXZ;
        public float radiusMetres;
    }

    class TrampleMask
    {
        public float windowSizeMetres;
        public int texelsPerSide;
        public float minimumStampRadiusMetres;
        public float2 origin;
        public bool hasStepped;
        public int allocatedTexelsPerSide;
        public RenderTexture currentField;
        public RenderTexture nextField;
        public RenderTexture currentHeldDirection;
        public RenderTexture nextHeldDirection;
    }

    readonly TrampleMask closeMask = new TrampleMask();
    readonly TrampleMask farMask = new TrampleMask();
    Material heldDirectionScrollMaterial;
    GraphicsBuffer stampBuffer;
    Material decayMaterial;
    Material stampMaterial;
    float4[] stampUploadScratch;
    readonly List<DebugStampRequest> debugStamps = new List<DebugStampRequest>();
    readonly Queue<double> recentStepTimestamps = new Queue<double>();
    Camera lastGoodCamera;
    float accumulatedSeconds;
    bool shaderMissingLogged;
    bool floatFilterFallbackLogged;
    bool focusIsBeyondRayReach;

    World queriedWorld;
    EntityQuery singletonQuery;

    void OnEnable()
    {
        accumulatedSeconds = 0f;
        CreateResources();
    }

    void OnDisable()
    {
        ReleaseResources();
        PushOffState();
    }

    void LateUpdate()
    {
        if (forceOff || !TryGetFocusXZ(out float2 focusXZ))
        {
            PushOffState();
            debugStamps.Clear();
            return;
        }
        if (closeMask.currentField == null || farMask.currentField == null
            || closeMask.allocatedTexelsPerSide != closeTexelsPerSide
            || farMask.allocatedTexelsPerSide != farTexelsPerSide)
        {
            ReleaseResources();
            CreateResources();
            if (closeMask.currentField == null) return;
        }

        // A view ray that never reaches the ground has no real focus; stepping on it would scroll every press out of the window.
        if (focusIsBeyondRayReach)
        {
            accumulatedSeconds = 0f;
            return;
        }

        accumulatedSeconds += Time.unscaledDeltaTime;
        if (accumulatedSeconds < 1f / math.max(0.01f, stepsPerSecond)) return;

        float stepSeconds = math.min(accumulatedSeconds, MaxStepDeltaSeconds);
        accumulatedSeconds = 0f;
        RunStep(focusXZ, stepSeconds);
    }

    // Fast channel is B (grass), slow channel is A (wheat); the carpet renderer pushes the active covers' recoverySeconds here.
    public void SetRecoverySecondsPerChannel(float fastChannelBSeconds, float slowChannelASeconds)
    {
        grassRecoverySeconds = fastChannelBSeconds;
        wheatRecoverySeconds = slowChannelASeconds;
    }

    // A moving point re-queued every frame leaves a trail; the queue is drained by the next step.
    public void DebugStamp(Vector3 worldPosition, Vector2 directionXZ, float radiusMetres)
    {
        if (debugStamps.Count >= StampCapacity) return;
        debugStamps.Add(new DebugStampRequest
        {
            positionXZ = new float2(worldPosition.x, worldPosition.z),
            directionXZ = new float2(directionXZ.x, directionXZ.y),
            radiusMetres = radiusMetres,
        });
    }

    // Capture-only: reads back one texel, slow on purpose.
    public Vector4 SampleFieldAtWorld(Vector2 worldXZ)
    {
        float2 worldPoint = new float2(worldXZ.x, worldXZ.y);
        if (closeMask.hasStepped && GrassTrampleWindow.ContainsWorld(worldPoint, closeMask.origin, closeMask.windowSizeMetres))
            return ReadSingleTexel(closeMask, worldPoint);
        return SampleFarFieldAtWorld(worldXZ);
    }

    // Capture-only: always reads the far mask, zero outside its window.
    public Vector4 SampleFarFieldAtWorld(Vector2 worldXZ)
    {
        return ReadSingleTexel(farMask, new float2(worldXZ.x, worldXZ.y));
    }

    Vector4 ReadSingleTexel(TrampleMask mask, float2 worldPoint)
    {
        if (mask.currentField == null || !mask.hasStepped) return Vector4.zero;
        if (!GrassTrampleWindow.ContainsWorld(worldPoint, mask.origin, mask.windowSizeMetres)) return Vector4.zero;
        float2 uv = GrassTrampleWindow.WorldToUv(worldPoint, mask.origin, mask.windowSizeMetres);

        int texelX = math.clamp((int)(uv.x * mask.texelsPerSide), 0, mask.texelsPerSide - 1);
        int texelY = math.clamp((int)(uv.y * mask.texelsPerSide), 0, mask.texelsPerSide - 1);

        RenderTexture singleTexel = RenderTexture.GetTemporary(1, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        Graphics.CopyTexture(mask.currentField, 0, 0, texelX, texelY, 1, 1, singleTexel, 0, 0, 0, 0);
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = singleTexel;
        Texture2D readbackTexture = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
        readbackTexture.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
        readbackTexture.Apply();
        Color texel = readbackTexture.GetPixel(0, 0);
        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(singleTexel);
        if (Application.isPlaying) Destroy(readbackTexture); else DestroyImmediate(readbackTexture);
        return new Vector4(texel.r, texel.g, texel.b, texel.a);
    }

    public RenderTexture CurrentHeldDirectionTexture { get { return closeMask.currentHeldDirection; } }

    void RunStep(float2 focusXZ, float stepSeconds)
    {
        int stampCount = GatherStamps();
        LastStampsDrawnThisStep = stampCount;

        closeMask.windowSizeMetres = closeWindowSizeMetres;
        closeMask.texelsPerSide = closeTexelsPerSide;
        closeMask.minimumStampRadiusMetres = 0f;
        farMask.windowSizeMetres = farWindowSizeMetres;
        farMask.texelsPerSide = farTexelsPerSide;
        farMask.minimumStampRadiusMetres = GrassTrampleLayers.MinimumStampRadiusMetres(farWindowSizeMetres, farTexelsPerSide);

        StepMask(closeMask, focusXZ, stepSeconds, stampCount);
        StepMask(farMask, focusXZ, stepSeconds, stampCount);

        // The far window contains the close one, so one request makes the collect system gather enough for both.
        WriteWindowRequestToEcs(farMask.origin, farMask.windowSizeMetres);

        Shader.SetGlobalTexture(FieldGlobalId, closeMask.currentField);
        Shader.SetGlobalTexture(HeldDirectionGlobalId, closeMask.currentHeldDirection);
        Shader.SetGlobalVector(WindowGlobalId, new Vector4(closeMask.origin.x, closeMask.origin.y, closeMask.windowSizeMetres, 1f));
        Shader.SetGlobalTexture(FarFieldGlobalId, farMask.currentField);
        Shader.SetGlobalTexture(FarHeldDirectionGlobalId, farMask.currentHeldDirection);
        Shader.SetGlobalVector(FarWindowGlobalId, new Vector4(farMask.origin.x, farMask.origin.y, farMask.windowSizeMetres, 1f));
        RecordStepTimestamp();
    }

    // Executes its own command buffer immediately: the shared materials are read at execution time, so the next mask must not set them first.
    void StepMask(TrampleMask mask, float2 focusXZ, float stepSeconds, int stampCount)
    {
        float2 newOrigin = GrassTrampleWindow.SnapOriginForFocus(focusXZ, mask.windowSizeMetres, mask.texelsPerSide);
        bool isFirstStep = !mask.hasStepped;
        float2 oldOrigin = isFirstStep ? newOrigin : mask.origin;
        int2 scrollTexels = GrassTrampleWindow.ScrollTexels(oldOrigin, newOrigin, mask.windowSizeMetres, mask.texelsPerSide);
        float2 scrollUv = GrassTrampleWindow.ScrollUvOffset(scrollTexels, mask.texelsPerSide);

        decayMaterial.SetTexture(DecaySourceId, mask.currentField);
        decayMaterial.SetVector(DecayScrollUvId, new Vector4(scrollUv.x, scrollUv.y, 0f, 0f));
        decayMaterial.SetVector(DecayPerStepId, new Vector4(
            stepSeconds / math.max(0.001f, grassRecoverySeconds),
            stepSeconds / math.max(0.001f, wheatRecoverySeconds), 0f, 0f));

        heldDirectionScrollMaterial.SetTexture(DecaySourceId, mask.currentHeldDirection);
        heldDirectionScrollMaterial.SetVector(DecayScrollUvId, new Vector4(scrollUv.x, scrollUv.y, 0f, 0f));
        heldDirectionScrollMaterial.SetVector(DecayPerStepId, Vector4.zero);
        stampMaterial.SetTexture(PreviousFieldId, mask.currentField);
        stampMaterial.SetVector(PreviousScrollUvId, new Vector4(scrollUv.x, scrollUv.y, 0f, 0f));
        stampMaterial.SetFloat(HeldReleasePressId, heldDirectionReleasePress);

        CommandBuffer commandBuffer = new CommandBuffer { name = "GrassTrampleFieldStep" };
        commandBuffer.SetRenderTarget(mask.nextField);
        if (isFirstStep) commandBuffer.ClearRenderTarget(false, true, Color.clear);
        else commandBuffer.DrawProcedural(Matrix4x4.identity, decayMaterial, 0, MeshTopology.Triangles, 3, 1);

        if (stampCount > 0)
        {
            stampBuffer.SetData(stampUploadScratch, 0, 0, stampCount * 2);
            stampMaterial.SetBuffer(StampBufferId, stampBuffer);
            stampMaterial.SetVector(StampWindowId, new Vector4(newOrigin.x, newOrigin.y, mask.windowSizeMetres, mask.minimumStampRadiusMetres));
            commandBuffer.DrawProcedural(Matrix4x4.identity, stampMaterial, 0, MeshTopology.Triangles, 6, stampCount);
            commandBuffer.DrawProcedural(Matrix4x4.identity, stampMaterial, 1, MeshTopology.Triangles, 6, stampCount);
        }

        commandBuffer.SetRenderTarget(mask.nextHeldDirection);
        if (isFirstStep) commandBuffer.ClearRenderTarget(false, true, Color.clear);
        else commandBuffer.DrawProcedural(Matrix4x4.identity, heldDirectionScrollMaterial, 0, MeshTopology.Triangles, 3, 1);
        if (stampCount > 0)
            commandBuffer.DrawProcedural(Matrix4x4.identity, stampMaterial, HeldDirectionStampPass, MeshTopology.Triangles, 6, stampCount);
        Graphics.ExecuteCommandBuffer(commandBuffer);
        commandBuffer.Release();

        RenderTexture swap = mask.currentField;
        mask.currentField = mask.nextField;
        mask.nextField = swap;
        RenderTexture heldDirectionSwap = mask.currentHeldDirection;
        mask.currentHeldDirection = mask.nextHeldDirection;
        mask.nextHeldDirection = heldDirectionSwap;
        mask.origin = newOrigin;
        mask.hasStepped = true;
    }

    // ECS stamps first, then debug stamps, packed as two float4 per stamp; debug stamps live for exactly one step.
    int GatherStamps()
    {
        int stampCount = 0;
        LastEcsStampCount = 0;

        if (TryGetSingletonEntity(out EntityManager entityManager, out Entity singletonEntity))
        {
            entityManager.CompleteAllTrackedJobs();
            DynamicBuffer<GrassTrampleStampEntry> ecsStamps = entityManager.GetBuffer<GrassTrampleStampEntry>(singletonEntity, true);
            LastEcsStampCount = ecsStamps.Length;
            for (int stampIndex = 0; stampIndex < ecsStamps.Length && stampCount < StampCapacity; stampIndex++)
            {
                GrassTrampleStampEntry entry = ecsStamps[stampIndex];
                stampUploadScratch[stampCount * 2] = new float4(entry.positionXZ, entry.directionXZ);
                stampUploadScratch[stampCount * 2 + 1] = new float4(entry.radiusMetres, 0f, 0f, 0f);
                stampCount++;
            }
        }

        for (int debugIndex = 0; debugIndex < debugStamps.Count && stampCount < StampCapacity; debugIndex++)
        {
            DebugStampRequest request = debugStamps[debugIndex];
            stampUploadScratch[stampCount * 2] = new float4(request.positionXZ, request.directionXZ);
            stampUploadScratch[stampCount * 2 + 1] = new float4(request.radiusMetres, 0f, 0f, 0f);
            stampCount++;
        }
        debugStamps.Clear();
        return stampCount;
    }

    void WriteWindowRequestToEcs(float2 requestedOrigin, float requestedSizeMetres)
    {
        if (!TryGetSingletonEntity(out EntityManager entityManager, out Entity singletonEntity)) return;
        entityManager.SetComponentData(singletonEntity, new GrassTrampleWindowRequest
        {
            originXZ = requestedOrigin,
            sizeMetres = requestedSizeMetres,
        });
    }

    // Edit mode has no entity world and the singleton is made by a system, so both can legitimately be absent.
    bool TryGetSingletonEntity(out EntityManager entityManager, out Entity singletonEntity)
    {
        entityManager = default;
        singletonEntity = Entity.Null;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) { queriedWorld = null; return false; }
        entityManager = world.EntityManager;
        if (world != queriedWorld)
        {
            singletonQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadWrite<GrassTrampleWindowRequest>(),
                ComponentType.ReadOnly<GrassTrampleStampEntry>());
            queriedWorld = world;
        }
        if (singletonQuery.CalculateEntityCount() != 1) return false;
        singletonEntity = singletonQuery.GetSingletonEntity();
        return true;
    }

    // Same focus as GrassCarpetRenderer: where the screen-centre ray meets the ground, falling back to the camera XZ.
    bool TryGetFocusXZ(out float2 focusXZ)
    {
        focusXZ = default;
        Camera activeCamera = null;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.SceneView sceneView = UnityEditor.SceneView.lastActiveSceneView;
            if (sceneView != null && sceneView.camera != null) activeCamera = sceneView.camera;
        }
#endif
        if (activeCamera == null)
        {
            activeCamera = Camera.main;
            if (activeCamera != null) lastGoodCamera = activeCamera;
            else if (lastGoodCamera != null && lastGoodCamera.isActiveAndEnabled) activeCamera = lastGoodCamera;
        }
        if (activeCamera == null) return false;

        Ray viewRay = activeCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        // In play the far view looks at the same ground point from hundreds of metres back, so the window stays on that point and keeps taking presses.
        float rayReachMetres = Application.isPlaying ? FarViewFocusRayMaxDistanceMetres : FocusRayMaxDistanceMetres;
        float rayDistance = FocusRayMaxDistanceMetres;
        focusIsBeyondRayReach = false;
        if (viewRay.direction.y < -0.01f)
        {
            float planeDistance = (groundPlaneHeightMetres - viewRay.origin.y) / viewRay.direction.y;
            if (planeDistance > 0f) rayDistance = math.min(planeDistance, rayReachMetres);
            focusIsBeyondRayReach = Application.isPlaying && planeDistance > rayReachMetres;
        }
        Vector3 groundPoint = viewRay.origin + viewRay.direction * rayDistance;
        focusXZ = new float2(groundPoint.x, groundPoint.z);
        return true;
    }

    void RecordStepTimestamp()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        recentStepTimestamps.Enqueue(now);
        while (recentStepTimestamps.Count > RollingStepTimestampCount) recentStepTimestamps.Dequeue();
        if (recentStepTimestamps.Count < 2) return;
        double oldest = recentStepTimestamps.Peek();
        if (now > oldest) MeasuredStepsPerSecond = (float)((recentStepTimestamps.Count - 1) / (now - oldest));
    }

    void CreateResources()
    {
        Shader decayShader = Shader.Find("Hidden/StitchPunk/StitchTrampleDecay");
        Shader stampShader = Shader.Find("Hidden/StitchPunk/StitchTrampleStamp");
        if (decayShader == null || stampShader == null)
        {
            if (!shaderMissingLogged) Debug.LogWarning("GrassTrampleFieldRenderer: trample shaders not found; disabling.", this);
            shaderMissingLogged = true;
            enabled = false;
            return;
        }

        decayMaterial = new Material(decayShader) { hideFlags = HideFlags.HideAndDontSave };
        stampMaterial = new Material(stampShader) { hideFlags = HideFlags.HideAndDontSave };
        heldDirectionScrollMaterial = new Material(decayShader) { hideFlags = HideFlags.HideAndDontSave };
        AllocateMaskTextures(closeMask, closeTexelsPerSide, "Close");
        AllocateMaskTextures(farMask, farTexelsPerSide, "Far");
        stampBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, StampCapacity * 2, 16);
        stampUploadScratch = new float4[StampCapacity * 2];
    }

    void AllocateMaskTextures(TrampleMask mask, int texelsPerSide, string maskName)
    {
        mask.allocatedTexelsPerSide = texelsPerSide;
        mask.texelsPerSide = texelsPerSide;
        mask.currentField = CreateFieldTexture("GrassTrampleField" + maskName + "A", texelsPerSide);
        mask.nextField = CreateFieldTexture("GrassTrampleField" + maskName + "B", texelsPerSide);
        mask.currentHeldDirection = CreateHeldDirectionTexture("GrassTrampleHeldDirection" + maskName + "A", texelsPerSide);
        mask.nextHeldDirection = CreateHeldDirectionTexture("GrassTrampleHeldDirection" + maskName + "B", texelsPerSide);
        mask.hasStepped = false;
    }

    RenderTexture CreateFieldTexture(string textureName, int texelsPerSide)
    {
        RenderTexture fieldTexture = new RenderTexture(texelsPerSide, texelsPerSide, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
        {
            name = textureName,
            filterMode = FieldFilterMode(),
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false,
            hideFlags = HideFlags.HideAndDontSave,
        };
        fieldTexture.Create();
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = fieldTexture;
        GL.Clear(false, true, Color.clear);
        RenderTexture.active = previousActive;
        return fieldTexture;
    }

    // Directions need no precision, and half float filters on every GPU.
    RenderTexture CreateHeldDirectionTexture(string textureName, int texelsPerSide)
    {
        RenderTexture directionTexture = new RenderTexture(texelsPerSide, texelsPerSide, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
        {
            name = textureName,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false,
            hideFlags = HideFlags.HideAndDontSave,
        };
        directionTexture.Create();
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = directionTexture;
        GL.Clear(false, true, Color.clear);
        RenderTexture.active = previousActive;
        return directionTexture;
    }

    // The field stays full float everywhere: half float cannot hold the small per-step loss of a 90 s wheat recovery.
    // A GPU that cannot blend float texels would return black for a Bilinear sample, so it reads the nearest texel instead
    // (press edges go blocky at 1 texel, about 0.25 m, rather than the press vanishing).
    FilterMode FieldFilterMode()
    {
        bool canBlendFloatTexels = SystemInfo.IsFormatSupported(
            UnityEngine.Experimental.Rendering.GraphicsFormat.R32G32B32A32_SFloat,
            UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Linear);
        if (!canBlendFloatTexels && !floatFilterFallbackLogged)
        {
            floatFilterFallbackLogged = true;
            Debug.LogWarning("GrassTrampleFieldRenderer: this GPU cannot filter float textures; the trample field is point sampled.", this);
        }
        return canBlendFloatTexels ? FilterMode.Bilinear : FilterMode.Point;
    }

    void ReleaseResources()
    {
        ReleaseMaskTextures(closeMask);
        ReleaseMaskTextures(farMask);
        DestroyObject(decayMaterial);
        DestroyObject(stampMaterial);
        DestroyObject(heldDirectionScrollMaterial);
        heldDirectionScrollMaterial = null;
        decayMaterial = null;
        stampMaterial = null;
        if (stampBuffer != null) stampBuffer.Release();
        stampBuffer = null;
    }

    static void ReleaseMaskTextures(TrampleMask mask)
    {
        DestroyObject(mask.currentField);
        DestroyObject(mask.nextField);
        DestroyObject(mask.currentHeldDirection);
        DestroyObject(mask.nextHeldDirection);
        mask.currentField = null;
        mask.nextField = null;
        mask.currentHeldDirection = null;
        mask.nextHeldDirection = null;
        mask.hasStepped = false;
    }

    static void DestroyObject(Object unityObject)
    {
        if (unityObject == null) return;
        if (unityObject is RenderTexture renderTexture) renderTexture.Release();
        if (Application.isPlaying) Destroy(unityObject); else DestroyImmediate(unityObject);
    }

    // w = 0 means the field is off, so a scene without this renderer reads as no press.
    static void PushOffState()
    {
        Shader.SetGlobalVector(WindowGlobalId, Vector4.zero);
        Shader.SetGlobalTexture(FieldGlobalId, Texture2D.blackTexture);
        Shader.SetGlobalTexture(HeldDirectionGlobalId, Texture2D.blackTexture);
        Shader.SetGlobalVector(FarWindowGlobalId, Vector4.zero);
        Shader.SetGlobalTexture(FarFieldGlobalId, Texture2D.blackTexture);
        Shader.SetGlobalTexture(FarHeldDirectionGlobalId, Texture2D.blackTexture);
    }
}
