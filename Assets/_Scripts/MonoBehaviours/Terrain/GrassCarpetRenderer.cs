using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

// Draws the grass carpet around the camera with pooled dynamic meshes; nothing is saved into the scene.
// One material and one submesh for every plant; per-plant rows come from global arrays indexed by plant id.
[ExecuteAlways]
public class GrassCarpetRenderer : MonoBehaviour
{
    const float InputCheckIntervalSeconds = 0.5f;
    const int MaxJobsStartedPerFrame = 2;
    // The ring grows several times over while the camera pulls back; at the normal rate it took five seconds to fill.
    const int MaxJobsStartedPerFrameWhileZoomingOut = 10;
    const int MaxVerticesPerMesh = 65535;
    const string GrassShaderName = "Painted/Grass";

    const string PlantOutlineKeyword = "_STITCH_PLANT_OUTLINE";
    static readonly int CardShapesId = Shader.PropertyToID("_CardShapes");
    static readonly int CardShapesDistanceFieldId = Shader.PropertyToID("_CardShapesSdf");
    static readonly int DistanceRuleId = Shader.PropertyToID("_StitchGrassDistanceRule");
    static readonly int StitchSrcBlendId = Shader.PropertyToID("_StitchSrcBlend");
    static readonly int StitchDstBlendId = Shader.PropertyToID("_StitchDstBlend");
    static readonly int StitchZWriteFlagId = Shader.PropertyToID("_StitchZWriteFlag");
    static readonly int CloseViewCameraId = Shader.PropertyToID("_StitchGrassCloseViewCamera");
    static readonly int ZoomOutId = Shader.PropertyToID("_StitchGrassZoomOut");
    static readonly int PlantSizeId = Shader.PropertyToID("_StitchPlantSize");
    static readonly int PlantPressId = Shader.PropertyToID("_StitchPlantPress");
    static readonly int PlantPressLieId = Shader.PropertyToID("_StitchPlantPressLie");
    static readonly int PlantFarShapeId = Shader.PropertyToID("_StitchPlantFarShape");
    static readonly int PlantAtlasId = Shader.PropertyToID("_StitchPlantAtlas");
    static readonly int PlantToneDarkId = Shader.PropertyToID("_StitchPlantToneDark");
    static readonly int PlantToneBaseId = Shader.PropertyToID("_StitchPlantToneBase");
    static readonly int PlantToneLightId = Shader.PropertyToID("_StitchPlantToneLight");
    static readonly int PlantTonePatchId = Shader.PropertyToID("_StitchPlantTonePatch");
    static readonly int PlantAccentToneId = Shader.PropertyToID("_StitchPlantAccentTone");
    static readonly int PlantGroundToneId = Shader.PropertyToID("_StitchPlantGroundTone");
    static readonly int ToneFarPatchScaleId = Shader.PropertyToID("_StitchGrassToneFarPatchScale");
    static readonly int FarViewMeshId = Shader.PropertyToID("_FarViewMesh");
    static readonly int FarViewShareOfPresenceId = Shader.PropertyToID("_FarViewShareOfPresence");
    const float FarViewTileSizeMetres = 100f;
    static readonly int DollhouseViewerPositionId = Shader.PropertyToID("_DollhouseViewerPosition");
    static readonly int DollhousePlayerPositionId = Shader.PropertyToID("_DollhousePlayerPosition");
    static readonly int DollhouseRadiusId = Shader.PropertyToID("_DollhouseRadius");
    static readonly int DollhouseGrassShown01Id = Shader.PropertyToID("_DollhouseGrassShown01");
    float dollhouseGrassShown01 = 1f;

    public TerrainPalette palette;
    public TerrainTileData[] coverTileData;
    public bool forceOff;
    [Tooltip("Debug: additive flat 10 percent white per card so stacked cards read brighter (budget overdraw view).")]
    public bool overdrawDebug;
    [Tooltip("Far view cover: 1 = the plants cover the same ground zoomed out as close up; the cards left grow to hold it.")]
    [Range(0.25f, 2f)] public float farViewCoverage = 1f;
    [Tooltip("Smallest distance the distance rule measures against. On foot the camera is nearer than this, so nothing changes there; a wider close view (the caravan) uses its own distance.")]
    [Min(1f)] public float minimumReferenceDistanceMetres = GroundPlantScale.MinimumReferenceDistanceMetres;
    [Min(1f)] public float maxDistanceScale = 3f;
    [Tooltip("Ground height the view rays are intersected with to find the camera's focus and footprint.")]
    public float groundPlaneHeightMetres = 0f;
    public int placementSeed = 1;
    [Tooltip("Baked per-tile meshes of the wheat cards still standing at full zoom-out; drawn while zoomed out so wheat shows on tiles that are not loaded.")]
    public GrassFarViewMeshSet farViewMeshSet;
    [Tooltip("Share of a wheat cover's far-view presence that the far mesh keeps; fewer, larger cards.")]
    [Range(0f, 1f)] public float farViewMeshShareOfPresence = 0.5f;
    [Tooltip("Zooming out to the far view: the cards thin out one by one and the last are gone once the camera has pulled back this many metres.")]
    [Min(1f)] public float cardsGoneWhenPulledBackMetres = 130f;
    [Min(1f)] [Tooltip("Extra camera pull-back at which the close ring has fully handed over to the far-view wheat meshes and is no longer drawn. Only used when a far-view mesh set is assigned.")] public float ringRetiredWhenPulledBackMetres = 150f;
    [Tooltip("The grass colour patches have fully merged into the bigger far-view patches once the camera has pulled back this many metres.")]
    [Min(1f)] public float tonePatchesCoarseWhenPulledBackMetres = 400f;
    [Tooltip("How many times bigger the colour patches are in the far view.")]
    [Range(1.5f, 20f)] public float farViewTonePatchScale = 6f;

    static readonly Vector2[] FootprintViewportSamples =
    {
        new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f)
    };
    Camera lastGoodCamera;

    // The last view before a zoom-out began, kept relative to its focus so the ring can follow the focus while the camera is far away.
    bool hasCloseView;
    Vector3 closeViewCameraOffsetFromFocus;
    float2 closeViewFootprintMinOffset;
    float2 closeViewFootprintMaxOffset;
    float zoomOutExtraDistanceMetres;
    float zoomedOutShare;
    float effectiveFadeOutDistanceMetres = 120f;
    Vector3 zoomOutCloseViewCameraPosition;
    bool zoomOutInProgress;
    float zoomOutMixReachedZeroTime;
    const float ZoomOutReturnTimeoutSeconds = 3f;
    const float ZoomOutReturnedDistanceTolerance = 1.15f;

    class GrassChunk
    {
        public int2 coordinate;
        public Mesh mesh;
        public NativeArray<GrassCardVertex> vertices;
        public NativeArray<ushort> indices;
        public NativeArray<int> cardCount;
        public JobHandle handle;
        public bool jobRunning;
        public int builtVersion = -1;
        public bool drawable;
        public Bounds worldBounds;
    }

    readonly Dictionary<int2, GrassChunk> activeChunks = new Dictionary<int2, GrassChunk>();
    readonly Dictionary<byte[], int> coverCellChecksumByArray = new Dictionary<byte[], int>();
    readonly List<byte[]> staleChecksumArrays = new List<byte[]>();
    public int ActiveChunkCount => activeChunks.Count;
    public float CloseViewDistanceMetres => hasCloseView ? closeViewCameraOffsetFromFocus.magnitude : 0f;
    public float ReferenceDistanceMetres => GroundPlantScale.ReferenceDistance(CloseViewDistanceMetres, minimumReferenceDistanceMetres);
    public float ZoomedOut01 => zoomedOutShare;
    public float EffectiveFadeOutDistanceMetres => effectiveFadeOutDistanceMetres;
    public int WantedChunkCount => wantedChunks.Count;

    public string DescribeNearestCards(Vector3 worldPoint, int count)
    {
        int2 chunkCoordinate = GrassCardPlacement.ChunkCoordinateOf(new float2(worldPoint.x, worldPoint.z));
        if (!activeChunks.TryGetValue(chunkCoordinate, out GrassChunk chunk) || !chunk.drawable || !chunk.vertices.IsCreated)
            return "no drawable chunk at " + chunkCoordinate;
        int cardTotal = chunk.cardCount.IsCreated ? chunk.cardCount[0] : 0;
        System.Text.StringBuilder builder = new System.Text.StringBuilder();
        builder.AppendLine("chunk " + chunkCoordinate + " cards " + cardTotal + " drawMatrix translation (0,0,0) identity, mesh bounds " + chunk.mesh.bounds);
        int shown = math.min(count, cardTotal);
        for (int cardIndex = 0; cardIndex < shown; cardIndex++)
            builder.AppendLine("card " + cardIndex + " root " + (Vector3)chunk.vertices[cardIndex * GrassCardPlacement.VerticesPerCard].position);
        return builder.ToString();
    }
    public int TotalBuiltCardCount
    {
        get
        {
            int total = 0;
            foreach (KeyValuePair<int2, GrassChunk> pair in activeChunks)
            {
                GrassChunk chunk = pair.Value;
                if (chunk.drawable && !chunk.jobRunning && chunk.cardCount.IsCreated) total += chunk.cardCount[0];
            }
            return total;
        }
    }

    readonly List<GrassChunk> pooledChunks = new List<GrassChunk>();
    readonly List<GrassRingEntry> wantedChunks = new List<GrassRingEntry>();
    readonly HashSet<int2> wantedChunkSet = new HashSet<int2>();
    readonly List<int2> releaseScratch = new List<int2>();
    // Baked cover (streamed tile entity) wins over the authoring asset, which stays as the fallback for worlds not yet re-baked.
    public struct GatheredTileCover
    {
        public TerrainTileData tileData;
        public BlobAssetReference<TerrainTileGrassCoverBlob> bakedCover;
    }
    readonly Dictionary<Vector2Int, GatheredTileCover> gatheredTiles = new Dictionary<Vector2Int, GatheredTileCover>();
    // Every palette in play: the carpet's fallback plus each gathered tile's own.
    readonly List<TerrainPalette> distinctPalettes = new List<TerrainPalette>();
    readonly Dictionary<Vector2Int, TerrainPalette> gatheredTilePalettes = new Dictionary<Vector2Int, TerrainPalette>();
    // Plant id per palette layer for each gathered tile, from that tile's own palette; -1 = the layer grows nothing there.
    // A tile's other-biome palettes (biome slots 1 and 2); a missing entry means that slot grows the tile's own palette.
    readonly Dictionary<Vector2Int, TerrainPalette> gatheredTileFirstOtherPalettes = new Dictionary<Vector2Int, TerrainPalette>();
    readonly Dictionary<Vector2Int, TerrainPalette> gatheredTileSecondOtherPalettes = new Dictionary<Vector2Int, TerrainPalette>();
    // BiomeSlotCount x LayerCount plant ids per tile: [biomeSlot * LayerCount + layer].
    readonly Dictionary<Vector2Int, int[]> tileLayerPlantIds = new Dictionary<Vector2Int, int[]>();
    readonly List<GrassCoverSettings> growingCovers = new List<GrassCoverSettings>();
    Material carpetMaterial;
    Material farViewMaterial;
    GroundPlantSet activePlantSet;
    readonly HashSet<string> reportedProblems = new HashSet<string>();

    NativeArray<GrassLayerPlacement> layerSettings;
    NativeArray<int2> coverTileCoordinates;
    NativeArray<byte> coverCells;
    NativeArray<TerrainTileHeightField> loadedTiles;

    World queriedWorld;
    EntityQuery heightFieldQuery;
    EntityQuery grassCoverQuery;
    float nextInputCheckTime;
    int inputFingerprint;
    bool hasFingerprint;
    bool hasDrawableData;
    bool warnedMissingShader;
    int dataVersion;
    int chunkCapacity;
    // What each tile's chunks were filled from at the last rebuild; a rebuild refills only chunks over a tile whose entry changed.
    Dictionary<Vector2Int, int> tilePlacementHashes = new Dictionary<Vector2Int, int>();
    Dictionary<Vector2Int, int> previousTilePlacementHashes = new Dictionary<Vector2Int, int>();
    bool hasBuiltPlacementGrid;
    float builtGridCardsPerSquareMetre;
    int builtPlacementSeed;
    // Wheat cards snap onto rows, so a card can sit a little outside its chunk's square.
    const float ChunkTileDependencyMarginMetres = 2f;
    // Measurement switch: true restores the old behaviour (every chunk refills whenever a tile loads or unloads).
    public static bool RefillEveryChunkWhenTilesChange;
    public static int ChunksKeptAtLastRebuild { get; private set; }
    public static int ChunksRefilledAtLastRebuild { get; private set; }
    float gridCardsPerSquareMetre;
    float cardPaddingMetres = 1f;
    float fadeOutDistanceMetres = 120f;

    void OnEnable()
    {
        hasFingerprint = false;
        nextInputCheckTime = 0f;
        // Benchmark proof switches: no ground plants at all, or the close ring kept until far out (the hand-over before 2026-12-10, 4.5 ms GPU dearer at zoom mix 0.30).
        if (BenchmarkFeatureSwitches.GroundPlantsAreOff) forceOff = true;
        if (BenchmarkFeatureSwitches.CloseGrassRingHandsOverLate)
        {
            cardsGoneWhenPulledBackMetres = 250f;
            ringRetiredWhenPulledBackMetres = 450f;
        }
        GatherPaletteAndTiles();
        PushToneGlobals(forceOff);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update += EditModeUpdate;
        editModeDrawsAwaitACameraRender = false;
        RenderPipelineManager.endCameraRendering += MarkEditModeDrawsRendered;
#endif
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditModeUpdate;
        RenderPipelineManager.endCameraRendering -= MarkEditModeDrawsRendered;
#endif
        TearDown();
    }

    void OnDestroy()
    {
        TearDown();
    }

    void Update()
    {
        if (Application.isPlaying) Tick();
    }

#if UNITY_EDITOR
    void EditModeUpdate()
    {
        if (Application.isPlaying || this == null) return;
        Tick();
    }

    // Edit-mode draws wait in Unity's queue until a camera renders. Unfocused or with the screen off nothing renders,
    // and queueing a ring every tick grew the Editor to 109 GB and crashed it (2026-12-11): one queued ring at a time.
    bool editModeDrawsAwaitACameraRender;

    void MarkEditModeDrawsRendered(ScriptableRenderContext renderContext, Camera renderedCamera)
    {
        if (renderedCamera.cameraType == CameraType.SceneView || renderedCamera.cameraType == CameraType.Game) editModeDrawsAwaitACameraRender = false;
    }
#endif

    bool ShouldQueueDrawsThisTick()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            if (editModeDrawsAwaitACameraRender) return false;
            editModeDrawsAwaitACameraRender = true;
        }
#endif
        return true;
    }

    public void RefreshSettingsNow()
    {
        hasFingerprint = false;
        nextInputCheckTime = 0f;
        RefreshIfInputsChanged();
    }

    void PublishDollhouseViewCorridor()
    {
        if (!Application.isPlaying)
        {
            Shader.SetGlobalFloat(DollhouseRadiusId, 0f);
            return;
        }

        // Unscaled: the coat stops the world.
        dollhouseGrassShown01 = DollhouseViewMath.StepFadeTowardsTarget(dollhouseGrassShown01, DollhouseViewCorridorState.IsOn, Time.unscaledDeltaTime);
        bool corridorStillMatters = DollhouseViewCorridorState.IsOn || dollhouseGrassShown01 < 1f;
        Shader.SetGlobalVector(DollhouseViewerPositionId, DollhouseViewCorridorState.ViewerPosition);
        Shader.SetGlobalVector(DollhousePlayerPositionId, DollhouseViewCorridorState.PlayerChestPosition);
        Shader.SetGlobalFloat(DollhouseRadiusId, corridorStillMatters ? DollhouseViewCorridorState.RadiusMetres : 0f);
        Shader.SetGlobalFloat(DollhouseGrassShown01Id, dollhouseGrassShown01);
    }

    void Tick()
    {
        PublishDollhouseViewCorridor();
        float now = Time.realtimeSinceStartup;
        if (now >= nextInputCheckTime)
        {
            nextInputCheckTime = now + InputCheckIntervalSeconds;
            RefreshIfInputsChanged();
        }

        PollFinishedJobs();
        if (forceOff || !hasDrawableData) return;
        if (carpetMaterial == null) return;

        // No camera this frame (blend hand-over): keep the last ring instead of emptying it.
        if (TryGetActiveCamera(out Camera activeCamera))
        {
            UpdateZoomOutInProgress();
            effectiveFadeOutDistanceMetres = ComputeEffectiveFadeOutDistanceMetres();
            if (zoomOutInProgress) CollectWantedChunksWhileZoomingOut(activeCamera);
            else CollectWantedChunksForCamera(activeCamera);
        }
        else if (wantedChunks.Count == 0) return;
        float zoomOutThinned = zoomOutInProgress ? math.smoothstep(0f, cardsGoneWhenPulledBackMetres, zoomOutExtraDistanceMetres) : 0f;
        zoomedOutShare = zoomOutThinned;
        Shader.SetGlobalVector(DistanceRuleId, new Vector4(ReferenceDistanceMetres, effectiveFadeOutDistanceMetres, farViewCoverage, maxDistanceScale));
        float tonePatchesCoarsened = zoomOutInProgress ? math.smoothstep(0f, tonePatchesCoarseWhenPulledBackMetres, zoomOutExtraDistanceMetres) : 0f;
        float ringRetired = RingRetiredShare();
        Shader.SetGlobalVector(ZoomOutId, new Vector4(zoomOutThinned, zoomOutExtraDistanceMetres, ringRetired, tonePatchesCoarsened));
        Shader.SetGlobalFloat(ToneFarPatchScaleId, farViewTonePatchScale);
        Shader.SetGlobalVector(CloseViewCameraId, zoomOutInProgress
            ? new Vector4(zoomOutCloseViewCameraPosition.x, zoomOutCloseViewCameraPosition.y, zoomOutCloseViewCameraPosition.z, 1f)
            : Vector4.zero);
        bool queueDrawsThisTick = ShouldQueueDrawsThisTick();
        if (queueDrawsThisTick) DrawFarViewMeshes();
        // Benchmark proof switch (-benchmark-off-grass-ring): no close ring pooled, scheduled or drawn.
        if (BenchmarkFeatureSwitches.CloseGrassRingIsOff) return;
        // Retired ring: keep its chunks built (zooming back in finds them) but neither pool, schedule nor draw.
        if (ringRetired >= 1f) return;
        // Fully zoomed out, only covers that keep a share of their cards (wheat) are still worth drawing.
        if (zoomOutThinned >= 1f && !AnyCoverKeepsCardsInFarView()) return;
        ReleaseChunksOutsideRing();
        ScheduleChunkJobs();
        if (queueDrawsThisTick) DrawChunks();
    }

    // With far-view wheat meshes present the ring cross-fades into them and stops drawing (about 180 draws on the Switch tier for a patch of the far view).
    float RingRetiredShare()
    {
        bool farViewMeshesCanTakeOver = farViewMeshSet != null && farViewMaterial != null;
        if (!zoomOutInProgress || !farViewMeshesCanTakeOver) return 0f;
        return math.smoothstep(cardsGoneWhenPulledBackMetres, math.max(ringRetiredWhenPulledBackMetres, cardsGoneWhenPulledBackMetres + 1f), zoomOutExtraDistanceMetres);
    }

    // A wider close view (the caravan) widens the fade distance in step, so it keeps the same far rows; the chunk cap bounds how far.
    float ComputeEffectiveFadeOutDistanceMetres()
    {
        float widenedFade = fadeOutDistanceMetres * ReferenceDistanceMetres / math.max(minimumReferenceDistanceMetres, 1f);
        int chunkCap = TerrainPlatformProfile.Active.maxGrassRingChunkCount;
        float radiusTheCapCanFill = 0.5f * math.sqrt(math.max(chunkCap, 1)) * GrassCardPlacement.ChunkSizeMetres;
        return math.max(fadeOutDistanceMetres, math.min(widenedFade, radiusTheCapCanFill));
    }

    bool AnyCoverKeepsCardsInFarView()
    {
        if (carpetMaterial == null) return false;
        foreach (GrassCoverSettings cover in growingCovers)
        {
            if (cover.EffectiveFarViewPresence > 0f) return true;
        }
        return false;
    }

    void ReleaseChunksOutsideRing()
    {
        wantedChunkSet.Clear();
        for (int index = 0; index < wantedChunks.Count; index++) wantedChunkSet.Add(wantedChunks[index].chunk);
        releaseScratch.Clear();
        foreach (KeyValuePair<int2, GrassChunk> pair in activeChunks)
        {
            if (!wantedChunkSet.Contains(pair.Key)) releaseScratch.Add(pair.Key);
        }
        for (int index = 0; index < releaseScratch.Count; index++)
        {
            pooledChunks.Add(activeChunks[releaseScratch[index]]);
            activeChunks.Remove(releaseScratch[index]);
        }
        for (int index = pooledChunks.Count - 1; index >= 0 && pooledChunks.Count > wantedChunks.Count; index--)
        {
            if (pooledChunks[index].jobRunning) continue;
            DestroyChunk(pooledChunks[index]);
            pooledChunks.RemoveAt(index);
        }
    }

    void ScheduleChunkJobs()
    {
        int startedThisFrame = 0;
        int maxJobsStartedThisFrame = zoomOutInProgress ? MaxJobsStartedPerFrameWhileZoomingOut : MaxJobsStartedPerFrame;
        for (int index = 0; index < wantedChunks.Count && startedThisFrame < maxJobsStartedThisFrame; index++)
        {
            int2 coordinate = wantedChunks[index].chunk;
            if (!activeChunks.TryGetValue(coordinate, out GrassChunk chunk))
            {
                chunk = AcquireChunk(coordinate);
                activeChunks.Add(coordinate, chunk);
            }
            if (chunk.jobRunning || chunk.builtVersion == dataVersion) continue;

            GrassCardPlacement.FillChunkJob job = new GrassCardPlacement.FillChunkJob
            {
                chunkCoordinate = coordinate,
                seed = placementSeed,
                gridCardsPerSquareMetre = gridCardsPerSquareMetre,
                layerSettings = layerSettings,
                coverTileCoordinates = coverTileCoordinates,
                coverCells = coverCells,
                loadedTiles = loadedTiles,
                vertices = chunk.vertices,
                indices = chunk.indices,
                cardCountOut = chunk.cardCount,
            };
            chunk.handle = job.Schedule();
            chunk.jobRunning = true;
            chunk.builtVersion = dataVersion;
            startedThisFrame++;
        }
    }

    GrassChunk AcquireChunk(int2 coordinate)
    {
        GrassChunk chunk = null;
        for (int index = 0; index < pooledChunks.Count; index++)
        {
            if (pooledChunks[index].jobRunning) continue;
            chunk = pooledChunks[index];
            pooledChunks.RemoveAt(index);
            break;
        }
        if (chunk == null)
        {
            chunk = new GrassChunk();
            chunk.vertices = new NativeArray<GrassCardVertex>(chunkCapacity * GrassCardPlacement.VerticesPerCard, Allocator.Persistent);
            chunk.indices = new NativeArray<ushort>(chunkCapacity * GrassCardPlacement.IndicesPerCard, Allocator.Persistent);
            chunk.cardCount = new NativeArray<int>(1, Allocator.Persistent);
        }
        chunk.coordinate = coordinate;
        chunk.drawable = false;
        chunk.builtVersion = -1;
        return chunk;
    }

    void PollFinishedJobs()
    {
        foreach (GrassChunk chunk in activeChunks.Values) FinishChunkIfCompleted(chunk, true, false);
        for (int index = 0; index < pooledChunks.Count; index++) FinishChunkIfCompleted(pooledChunks[index], false, false);
    }

    void UploadChunkMesh(GrassChunk chunk)
    {
        int cardCount = chunk.cardCount[0];
        if (cardCount <= 0)
        {
            chunk.drawable = false;
            return;
        }
        if (chunk.mesh == null)
        {
            chunk.mesh = new Mesh { name = "GrassCarpetChunk", hideFlags = HideFlags.HideAndDontSave };
            chunk.mesh.MarkDynamic();
            chunk.mesh.SetVertexBufferParams(chunkCapacity * GrassCardPlacement.VerticesPerCard, GrassCardPlacement.CreateVertexLayout());
            chunk.mesh.SetIndexBufferParams(chunkCapacity * GrassCardPlacement.IndicesPerCard, IndexFormat.UInt16);
        }

        MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;
        int vertexCount = cardCount * GrassCardPlacement.VerticesPerCard;
        chunk.mesh.SetVertexBufferData(chunk.vertices, 0, 0, vertexCount, 0, flags);
        chunk.mesh.subMeshCount = 1;
        int indexCount = cardCount * GrassCardPlacement.IndicesPerCard;
        chunk.mesh.SetIndexBufferData(chunk.indices, 0, 0, indexCount, flags);
        chunk.mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexCount, MeshTopology.Triangles), flags);

        float lowestRoot = float.MaxValue;
        float highestRoot = float.MinValue;
        for (int cardIndex = 0; cardIndex < cardCount; cardIndex++)
        {
            float rootHeight = chunk.vertices[cardIndex * GrassCardPlacement.VerticesPerCard].position.y;
            lowestRoot = math.min(lowestRoot, rootHeight);
            highestRoot = math.max(highestRoot, rootHeight);
        }
        float2 chunkMin = (float2)chunk.coordinate * GrassCardPlacement.ChunkSizeMetres;
        float verticalPadding = cardPaddingMetres + 1f;
        Vector3 boundsMin = new Vector3(chunkMin.x - cardPaddingMetres, lowestRoot - 1f, chunkMin.y - cardPaddingMetres);
        Vector3 boundsMax = new Vector3(chunkMin.x + GrassCardPlacement.ChunkSizeMetres + cardPaddingMetres, highestRoot + verticalPadding, chunkMin.y + GrassCardPlacement.ChunkSizeMetres + cardPaddingMetres);
        chunk.worldBounds = new Bounds((boundsMin + boundsMax) * 0.5f, boundsMax - boundsMin);
        chunk.mesh.bounds = chunk.worldBounds;
        chunk.drawable = true;
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.SceneView.RepaintAll();
#endif
    }

    void DrawFarViewMeshes()
    {
        if (farViewMeshSet == null || farViewMaterial == null || !zoomOutInProgress || zoomedOutShare <= 0f) return;
        RenderParams renderParams = new RenderParams(farViewMaterial)
        {
            layer = 0,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            camera = null,
        };
        List<GrassFarViewTileMesh> farViewTiles = farViewMeshSet.tiles;
        for (int tileIndex = 0; tileIndex < farViewTiles.Count; tileIndex++)
        {
            GrassFarViewTileMesh entry = farViewTiles[tileIndex];
            if (entry.mesh == null) continue;
            renderParams.worldBounds = entry.worldBounds;
            Graphics.RenderMesh(renderParams, entry.mesh, 0, Matrix4x4.identity);
        }
    }

    // Keeps only wheat cards whose roll is under the far-view presence share, so a tile's mesh matches what survives at full zoom-out.
    public Mesh BuildFarViewMeshForTile(Vector2Int tileCoordinate, out Bounds worldBounds, out int cardCount)
    {
        worldBounds = new Bounds();
        cardCount = 0;
        if (!coverCells.IsCreated || !layerSettings.IsCreated || !coverTileCoordinates.IsCreated || !loadedTiles.IsCreated) return null;
        if (activePlantSet == null || activePlantSet.covers == null || chunkCapacity <= 0) return null;

        int plantSlotCount = activePlantSet.covers.Length;
        bool[] plantIsWheat = new bool[plantSlotCount];
        float[] plantRollLimit = new float[plantSlotCount];
        for (int plantId = 0; plantId < plantSlotCount; plantId++)
        {
            GrassCoverSettings cover = activePlantSet.covers[plantId];
            if (cover == null || cover.plantKind != GrassPlantKind.Wheat) continue;
            plantIsWheat[plantId] = true;
            plantRollLimit[plantId] = cover.EffectiveFarViewPresence * farViewMeshShareOfPresence;
        }

        float2 tileMin = new float2(tileCoordinate.x, tileCoordinate.y) * FarViewTileSizeMetres - FarViewTileSizeMetres * 0.5f;
        float2 tileMax = tileMin + FarViewTileSizeMetres;
        int2 firstChunk = GrassCardPlacement.ChunkCoordinateOf(tileMin);
        int2 lastChunk = GrassCardPlacement.ChunkCoordinateOf(tileMax - 0.001f);

        NativeArray<GrassCardVertex> scratchVertices = new NativeArray<GrassCardVertex>(chunkCapacity * GrassCardPlacement.VerticesPerCard, Allocator.Temp);
        NativeArray<ushort> scratchIndices = new NativeArray<ushort>(chunkCapacity * GrassCardPlacement.IndicesPerCard, Allocator.Temp);
        List<GrassCardVertex> keptVertices = new List<GrassCardVertex>();
        List<uint> keptIndices = new List<uint>();
        float lowestRoot = float.MaxValue;
        float highestRoot = float.MinValue;
        float2 rootMin = new float2(float.MaxValue);
        float2 rootMax = new float2(float.MinValue);

        for (int chunkY = firstChunk.y; chunkY <= lastChunk.y; chunkY++)
        {
            for (int chunkX = firstChunk.x; chunkX <= lastChunk.x; chunkX++)
            {
                int cardsInChunk = GrassCardPlacement.FillChunk(new int2(chunkX, chunkY), placementSeed, gridCardsPerSquareMetre,
                    layerSettings, coverTileCoordinates, coverCells, loadedTiles, scratchVertices, scratchIndices);
                for (int cardIndex = 0; cardIndex < cardsInChunk; cardIndex++)
                {
                    int vertexBase = cardIndex * GrassCardPlacement.VerticesPerCard;
                    GrassCardVertex firstVertex = scratchVertices[vertexBase];
                    float3 root = firstVertex.position;
                    if (root.x < tileMin.x || root.x >= tileMax.x || root.z < tileMin.y || root.z >= tileMax.y) continue;
                    int plantId = (int)math.round(firstVertex.cardData.w);
                    if (plantId < 0 || plantId >= plantSlotCount || !plantIsWheat[plantId]) continue;
                    if (firstVertex.cardData.z >= plantRollLimit[plantId]) continue;

                    uint keptVertexBase = (uint)keptVertices.Count;
                    for (int cornerIndex = 0; cornerIndex < GrassCardPlacement.VerticesPerCard; cornerIndex++)
                        keptVertices.Add(scratchVertices[vertexBase + cornerIndex]);
                    int indexBase = cardIndex * GrassCardPlacement.IndicesPerCard;
                    for (int indexOffset = 0; indexOffset < GrassCardPlacement.IndicesPerCard; indexOffset++)
                        keptIndices.Add(keptVertexBase + (uint)(scratchIndices[indexBase + indexOffset] - vertexBase));

                    lowestRoot = math.min(lowestRoot, root.y);
                    highestRoot = math.max(highestRoot, root.y);
                    rootMin = math.min(rootMin, root.xz);
                    rootMax = math.max(rootMax, root.xz);
                    cardCount++;
                }
            }
        }
        scratchVertices.Dispose();
        scratchIndices.Dispose();
        if (cardCount == 0) return null;

        float verticalPadding = cardPaddingMetres + 1f;
        Vector3 boundsMin = new Vector3(rootMin.x - cardPaddingMetres, lowestRoot - 1f, rootMin.y - cardPaddingMetres);
        Vector3 boundsMax = new Vector3(rootMax.x + cardPaddingMetres, highestRoot + verticalPadding, rootMax.y + cardPaddingMetres);
        worldBounds = new Bounds((boundsMin + boundsMax) * 0.5f, boundsMax - boundsMin);

        Mesh mesh = new Mesh { name = "GrassFarView_" + tileCoordinate.x + "_" + tileCoordinate.y };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertexBufferParams(keptVertices.Count, GrassCardPlacement.CreateVertexLayout());
        mesh.SetVertexBufferData(keptVertices, 0, 0, keptVertices.Count);
        mesh.SetIndexBufferParams(keptIndices.Count, IndexFormat.UInt32);
        mesh.SetIndexBufferData(keptIndices, 0, 0, keptIndices.Count);
        mesh.subMeshCount = 1;
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, keptIndices.Count, MeshTopology.Triangles));
        mesh.bounds = worldBounds;
        return mesh;
    }

    void DrawChunks()
    {
        if (carpetMaterial == null) return;
        RenderParams renderParams = new RenderParams(carpetMaterial)
        {
            layer = 0,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            camera = null,
        };
        foreach (GrassChunk chunk in activeChunks.Values)
        {
            if (!chunk.drawable || chunk.mesh == null) continue;
            renderParams.worldBounds = chunk.worldBounds;
            Graphics.RenderMesh(renderParams, chunk.mesh, 0, Matrix4x4.identity);
        }
    }

    // The ring follows what the camera looks at, not where it sits: a 57 m vehicle camera looks ~50 m ahead of its own XZ.
    void CollectWantedChunksForCamera(Camera activeCamera)
    {
        Vector3 cameraPosition = activeCamera.transform.position;
        float cameraHeightAboveGround = math.max(0f, cameraPosition.y - groundPlaneHeightMetres);
        float2 cameraXZ = new float2(cameraPosition.x, cameraPosition.z);
        float2 footprintMin = cameraXZ;
        float2 footprintMax = cameraXZ;
        float2 focusXZ = cameraXZ;
        for (int sampleIndex = 0; sampleIndex < FootprintViewportSamples.Length; sampleIndex++)
        {
            Ray viewRay = activeCamera.ViewportPointToRay(new Vector3(FootprintViewportSamples[sampleIndex].x, FootprintViewportSamples[sampleIndex].y, 0f));
            float rayDistance = effectiveFadeOutDistanceMetres;
            if (viewRay.direction.y < -0.01f)
            {
                float planeDistance = (groundPlaneHeightMetres - viewRay.origin.y) / viewRay.direction.y;
                if (planeDistance > 0f) rayDistance = math.min(planeDistance, effectiveFadeOutDistanceMetres);
            }
            Vector3 groundPoint = viewRay.origin + viewRay.direction * rayDistance;
            float2 groundXZ = new float2(groundPoint.x, groundPoint.z);
            if (sampleIndex == 0)
            {
                focusXZ = groundXZ;
                closeViewCameraOffsetFromFocus = cameraPosition - groundPoint;
            }
            footprintMin = math.min(footprintMin, groundXZ);
            footprintMax = math.max(footprintMax, groundXZ);
        }
        closeViewFootprintMinOffset = footprintMin - focusXZ;
        closeViewFootprintMaxOffset = footprintMax - focusXZ;
        hasCloseView = true;
        zoomOutExtraDistanceMetres = 0f;
        GrassChunkRing.CollectFootprintNearestFocusFirst(footprintMin, footprintMax, focusXZ, cameraXZ, cameraHeightAboveGround, effectiveFadeOutDistanceMetres, TerrainPlatformProfile.Active.maxGrassRingChunkCount, wantedChunks);
    }

    // The camera eases behind the zoom value on the way out and blends home after it reaches zero on the way back,
    // so the zoom-out lasts until the camera is back at its close distance (or a timeout, if the close camera changed meanwhile).
    void UpdateZoomOutInProgress()
    {
        float zoomOutMix = Application.isPlaying ? StrategicZoomState.Mix01 : 0f;
        if (zoomOutMix > 0f)
        {
            zoomOutInProgress = hasCloseView;
            zoomOutMixReachedZeroTime = Time.unscaledTime;
            return;
        }
        if (!zoomOutInProgress) return;
        bool cameraIsHome = zoomOutExtraDistanceMetres <= closeViewCameraOffsetFromFocus.magnitude * (ZoomOutReturnedDistanceTolerance - 1f);
        bool timedOut = Time.unscaledTime - zoomOutMixReachedZeroTime > ZoomOutReturnTimeoutSeconds;
        if (cameraIsHome || timedOut) zoomOutInProgress = false;
    }

    // The far camera is hundreds of metres back, outside every fade distance; the ring is placed as if the close view still looked at the same spot.
    void CollectWantedChunksWhileZoomingOut(Camera activeCamera)
    {
        Ray centreRay = activeCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (centreRay.direction.y > -0.01f) return;
        float planeDistance = (groundPlaneHeightMetres - centreRay.origin.y) / centreRay.direction.y;
        if (planeDistance <= 0f) return;

        Vector3 focusPoint = centreRay.origin + centreRay.direction * planeDistance;
        float2 focusXZ = new float2(focusPoint.x, focusPoint.z);
        Vector3 closeViewCameraPosition = focusPoint + closeViewCameraOffsetFromFocus;
        zoomOutExtraDistanceMetres = math.max(0f, planeDistance - closeViewCameraOffsetFromFocus.magnitude);
        zoomOutCloseViewCameraPosition = closeViewCameraPosition;
        // Retired ring: nothing reads the wanted list until the ring comes back, and gathering and sorting it is 0.5 ms a frame.
        if (RingRetiredShare() >= 1f) return;
        // Pulled back, the view takes in far more ground than the close view did, so the ring grows to everything inside the fade distance
        // (the chunk cap keeps the nearest); the close view's own footprint would end in a straight line across a wheat field.
        float2 wholeFadeDistance = new float2(effectiveFadeOutDistanceMetres, effectiveFadeOutDistanceMetres);
        GrassChunkRing.CollectFootprintNearestFocusFirst(
            math.min(focusXZ + closeViewFootprintMinOffset, focusXZ - wholeFadeDistance), math.max(focusXZ + closeViewFootprintMaxOffset, focusXZ + wholeFadeDistance), focusXZ,
            new float2(closeViewCameraPosition.x, closeViewCameraPosition.z), math.max(0f, closeViewCameraPosition.y - groundPlaneHeightMetres),
            effectiveFadeOutDistanceMetres, TerrainPlatformProfile.Active.maxGrassRingChunkCount, wantedChunks);
    }

    // Camera.main can be null or switch mid-blend; any enabled camera is better than dropping the carpet.
    bool TryGetActiveCamera(out Camera activeCamera)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.SceneView sceneView = UnityEditor.SceneView.lastActiveSceneView;
            if (sceneView != null && sceneView.camera != null)
            {
                activeCamera = sceneView.camera;
                return true;
            }
        }
#endif
        activeCamera = Camera.main;
        if (activeCamera != null) lastGoodCamera = activeCamera;
        else if (lastGoodCamera != null && lastGoodCamera.isActiveAndEnabled) activeCamera = lastGoodCamera;
        return activeCamera != null;
    }

    void RefreshIfInputsChanged()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
        {
            queriedWorld = null;
            GatherPaletteAndTiles();
            if (hasDrawableData) ClearDataAndHideTones();
            PushToneGlobals(forceOff);
            return;
        }
        if (world != queriedWorld)
        {
            heightFieldQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<TerrainTileHeightField>());
            grassCoverQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<TerrainTileGrassCover>());
            queriedWorld = world;
        }

        GatherPaletteAndTiles();
        NativeArray<TerrainTileHeightField> heightFields = heightFieldQuery.ToComponentDataArray<TerrainTileHeightField>(Allocator.Temp);
        TerrainPlatformProfile profile = TerrainPlatformProfile.Active;
        int fingerprint = ComputeInputFingerprint(heightFields, profile);
        if (hasFingerprint && fingerprint == inputFingerprint)
        {
            heightFields.Dispose();
            return;
        }
        inputFingerprint = fingerprint;
        hasFingerprint = true;
        RebuildSharedData(heightFields, profile);
        heightFields.Dispose();
    }

    // TerrainTileData.coordinate is 0,0 in every baked sandbox asset, so keying by it collapsed all tiles onto one slot.
    // Trust it only when non-zero; otherwise read "Tile_X_Y_Data" from the asset name, then the live tile's position.
    public static Vector2Int ResolveTileCoordinate(TerrainTileData tileData, TerrainTile liveTile)
    {
        if (tileData.coordinate != Vector2Int.zero) return tileData.coordinate;
        string[] nameParts = tileData.name.Split('_');
        int parsedX;
        int parsedY;
        if (nameParts.Length >= 3 && nameParts[0] == "Tile" && int.TryParse(nameParts[1], out parsedX) && int.TryParse(nameParts[2], out parsedY))
            return new Vector2Int(parsedX, parsedY);
        if (liveTile != null)
        {
            Vector3 position = liveTile.transform.position;
            return new Vector2Int(Mathf.RoundToInt(position.x / TerrainTileData.TileSizeMetres), Mathf.RoundToInt(position.z / TerrainTileData.TileSizeMetres));
        }
        return tileData.coordinate;
    }

    public string DescribeCoverAt(Vector3 worldPoint)
    {
        if (!coverCells.IsCreated || !coverTileCoordinates.IsCreated) return "cover arrays not created";
        float2 worldXZ = new float2(worldPoint.x, worldPoint.z);
        int2 tileCoordinate = TerrainNavWindowMath.TileCoordinateOf(new float3(worldXZ.x, 0f, worldXZ.y), TerrainTileData.TileSizeMetres);
        int slotIndex = -1;
        for (int index = 0; index < coverTileCoordinates.Length; index++)
        {
            if (math.all(coverTileCoordinates[index] == tileCoordinate)) { slotIndex = index; break; }
        }
        if (slotIndex < 0) return "tile " + tileCoordinate + " has no slot; slots=" + coverTileCoordinates.Length;
        int cellByteOffset = GrassCoverGrid.CellByteOffsetInTile(worldXZ, tileCoordinate);
        int cellIndex = cellByteOffset / TerrainTileData.GrassCoverBytesPerCell;
        int row = cellIndex / TerrainTileData.GrassCoverCellsPerSide;
        int column = cellIndex % TerrainTileData.GrassCoverCellsPerSide;
        int byteIndex = slotIndex * TerrainTileData.GrassCoverByteCount + cellByteOffset;
        string assetLayer = "no asset";
        if (gatheredTiles.TryGetValue(new Vector2Int(tileCoordinate.x, tileCoordinate.y), out GatheredTileCover gatheredCover))
        {
            if (gatheredCover.bakedCover.IsCreated) assetLayer = GrassCoverGrid.LayerOf(gatheredCover.bakedCover.Value.cells[cellByteOffset]).ToString() + " (baked)";
            else if (gatheredCover.tileData != null && gatheredCover.tileData.HasGrassCoverGrid) assetLayer = GrassCoverGrid.LayerOf(gatheredCover.tileData.grassCoverCells[cellByteOffset]).ToString() + " (" + gatheredCover.tileData.name + ")";
        }
        string cardRootHeightDescription;
        if (!loadedTiles.IsCreated) cardRootHeightDescription = " cardRootHeight none (array not created)";
        else if (TerrainHeightSampler.TrySampleGroundHeight(loadedTiles, new float3(worldPoint.x, 0f, worldPoint.z), out float cardRootHeight))
            cardRootHeightDescription = " cardRootHeight " + cardRootHeight.ToString("F2");
        else cardRootHeightDescription = " cardRootHeight lookup failed (card would be skipped)";
        return "tile " + tileCoordinate + " slot " + slotIndex + " row " + row + " column " + column
            + " jobLayer " + GrassCoverGrid.LayerOf(coverCells[byteIndex]) + " biomeSlot " + GrassCoverGrid.BiomeSlotOf(coverCells[byteIndex]) + " jobArea " + coverCells[byteIndex + 1] + " assetLayer " + assetLayer
            + " slots=" + coverTileCoordinates.Length
            + cardRootHeightDescription + " pointY " + worldPoint.y.ToString("F2");
    }

    void GatherPaletteAndTiles()
    {
        gatheredTiles.Clear();
        gatheredTilePalettes.Clear();
        gatheredTileFirstOtherPalettes.Clear();
        gatheredTileSecondOtherPalettes.Clear();
        tileLayerPlantIds.Clear();
        distinctPalettes.Clear();
        growingCovers.Clear();
        TerrainTile[] liveTiles = FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude);
        TerrainPalette fallbackPalette = palette;
        if (fallbackPalette == null)
        {
            foreach (TerrainTile tile in liveTiles)
            {
                if (tile.palette != null) { fallbackPalette = tile.palette; break; }
            }
        }
        if (fallbackPalette != null) distinctPalettes.Add(fallbackPalette);

        if (queriedWorld != null && queriedWorld.IsCreated)
        {
            NativeArray<TerrainTileGrassCover> bakedCovers = grassCoverQuery.ToComponentDataArray<TerrainTileGrassCover>(Allocator.Temp);
            for (int bakedIndex = 0; bakedIndex < bakedCovers.Length; bakedIndex++)
            {
                TerrainTileGrassCover bakedCover = bakedCovers[bakedIndex];
                if (!bakedCover.blob.IsCreated) continue;
                Vector2Int bakedCoordinate = new Vector2Int(bakedCover.coordinate.x, bakedCover.coordinate.y);
                TerrainPalette bakedPalette = bakedCover.palette.Value;
                gatheredTiles[bakedCoordinate] = new GatheredTileCover { bakedCover = bakedCover.blob };
                gatheredTilePalettes[bakedCoordinate] = bakedPalette != null ? bakedPalette : fallbackPalette;
                RememberOtherBiomePalettes(bakedCoordinate, bakedCover.paletteFirstOtherBiome.Value, bakedCover.paletteSecondOtherBiome.Value);
            }
            bakedCovers.Dispose();
        }

        if (coverTileData != null)
        {
            foreach (TerrainTileData tileData in coverTileData)
            {
                if (tileData == null) continue;
                Vector2Int coordinate = ResolveTileCoordinate(tileData, null);
                if (gatheredTiles.ContainsKey(coordinate)) continue;
                gatheredTiles[coordinate] = new GatheredTileCover { tileData = tileData };
                gatheredTilePalettes[coordinate] = tileData.palette != null ? tileData.palette : fallbackPalette;
                RememberOtherBiomePalettes(coordinate, tileData.paletteFirstOtherBiome, tileData.paletteSecondOtherBiome);
            }
        }
        foreach (TerrainTile tile in liveTiles)
        {
            if (tile.tileData == null) continue;
            Vector2Int liveCoordinate = ResolveTileCoordinate(tile.tileData, tile);
            if (gatheredTiles.ContainsKey(liveCoordinate)) continue;
            gatheredTiles.Add(liveCoordinate, new GatheredTileCover { tileData = tile.tileData });
            gatheredTilePalettes[liveCoordinate] = tile.palette != null ? tile.palette : (tile.tileData.palette != null ? tile.tileData.palette : fallbackPalette);
            RememberOtherBiomePalettes(liveCoordinate, tile.tileData.paletteFirstOtherBiome, tile.tileData.paletteSecondOtherBiome);
        }
        foreach (KeyValuePair<Vector2Int, TerrainPalette> pair in gatheredTilePalettes)
        {
            if (pair.Value != null && !distinctPalettes.Contains(pair.Value)) distinctPalettes.Add(pair.Value);
        }
        foreach (KeyValuePair<Vector2Int, TerrainPalette> pair in gatheredTileFirstOtherPalettes)
        {
            if (!distinctPalettes.Contains(pair.Value)) distinctPalettes.Add(pair.Value);
        }
        foreach (KeyValuePair<Vector2Int, TerrainPalette> pair in gatheredTileSecondOtherPalettes)
        {
            if (!distinctPalettes.Contains(pair.Value)) distinctPalettes.Add(pair.Value);
        }

        activePlantSet = null;
        foreach (TerrainPalette distinctPalette in distinctPalettes)
        {
            for (int layerIndex = 0; layerIndex < GrassCardPlacement.LayerCount; layerIndex++)
            {
                GrassCoverSettings cover = distinctPalette.GetLayer(layerIndex).grassCover;
                GroundPlantSet layerPlantSet = cover != null ? cover.plantSet : null;
                if (layerPlantSet == null) continue;
                if (activePlantSet == null) activePlantSet = layerPlantSet;
                else if (layerPlantSet != activePlantSet && layerPlantSet.name != activePlantSet.name) ReportOnce("covers point at different plant sets; using " + activePlantSet.name);
            }
        }
        foreach (KeyValuePair<Vector2Int, TerrainPalette> pair in gatheredTilePalettes)
        {
            int[] plantIdPerBiomeSlotAndLayer = new int[TerrainTileData.GrassCoverBiomeSlotCount * GrassCardPlacement.LayerCount];
            for (int biomeSlot = 0; biomeSlot < TerrainTileData.GrassCoverBiomeSlotCount; biomeSlot++)
            {
                int[] plantIdPerLayer = ResolvePlantIdPerLayer(PaletteOfBiomeSlot(pair.Key, biomeSlot), activePlantSet, growingCovers, ReportOnce);
                System.Array.Copy(plantIdPerLayer, 0, plantIdPerBiomeSlotAndLayer, biomeSlot * GrassCardPlacement.LayerCount, GrassCardPlacement.LayerCount);
            }
            tileLayerPlantIds[pair.Key] = plantIdPerBiomeSlotAndLayer;
        }
    }

    void RememberOtherBiomePalettes(Vector2Int coordinate, TerrainPalette firstOtherPalette, TerrainPalette secondOtherPalette)
    {
        if (firstOtherPalette != null) gatheredTileFirstOtherPalettes[coordinate] = firstOtherPalette;
        if (secondOtherPalette != null) gatheredTileSecondOtherPalettes[coordinate] = secondOtherPalette;
    }

    // Slot 0 is the tile's own palette; an other-biome slot with no palette of its own grows the tile's.
    TerrainPalette PaletteOfBiomeSlot(Vector2Int coordinate, int biomeSlot)
    {
        TerrainPalette otherPalette;
        if (biomeSlot == 1 && gatheredTileFirstOtherPalettes.TryGetValue(coordinate, out otherPalette)) return otherPalette;
        if (biomeSlot == 2 && gatheredTileSecondOtherPalettes.TryGetValue(coordinate, out otherPalette)) return otherPalette;
        return gatheredTilePalettes[coordinate];
    }

    // Pure per-palette lookup; covers that grow are appended once to growingCoversOut. A cover outside the set is reported and grows nothing.
    public static int[] ResolvePlantIdPerLayer(TerrainPalette tilePalette, GroundPlantSet plantSet, List<GrassCoverSettings> growingCoversOut, System.Action<string> report)
    {
        int[] plantIdPerLayer = new int[GrassCardPlacement.LayerCount];
        for (int layerIndex = 0; layerIndex < GrassCardPlacement.LayerCount; layerIndex++)
        {
            plantIdPerLayer[layerIndex] = TerrainPalette.NoPlantId;
            if (tilePalette == null) continue;
            GrassCoverSettings cover = tilePalette.GetLayer(layerIndex).grassCover;
            if (cover == null || !cover.CanGrow) continue;
            int plantId = plantSet != null ? tilePalette.ResolveLayerPlantId(layerIndex, plantSet, true) : TerrainPalette.NoPlantId;
            if (plantId >= 0)
            {
                plantIdPerLayer[layerIndex] = plantId;
                if (growingCoversOut != null && !growingCoversOut.Contains(cover)) growingCoversOut.Add(cover);
            }
            else if (report != null)
            {
                report(plantSet == null ? "cover " + cover.name + " has no plant set; it grows nothing" : "cover " + cover.name + " is not in the world's ground plant set; it grows nothing");
            }
        }
        return plantIdPerLayer;
    }

    void ReportOnce(string message)
    {
        if (reportedProblems.Add(message)) Debug.LogWarning("GrassCarpetRenderer: " + message);
    }

    int ComputeInputFingerprint(NativeArray<TerrainTileHeightField> heightFields, TerrainPlatformProfile profile)
    {
        System.HashCode hash = new System.HashCode();
        hash.Add(forceOff);
        hash.Add(overdrawDebug);
        hash.Add(placementSeed);
        hash.Add(profile.maxGrassCardsPerSquareMetre);
        hash.Add(profile.grassFadeOutDistanceMetres);
        foreach (TerrainPalette distinctPalette in distinctPalettes)
        {
            for (int layerIndex = 0; layerIndex < GrassCardPlacement.LayerCount; layerIndex++) AddCoverSettings(ref hash, distinctPalette.GetLayer(layerIndex).grassCover);
        }
        AddPlantSetSettings(ref hash, activePlantSet);
        foreach (KeyValuePair<Vector2Int, GatheredTileCover> pair in gatheredTiles)
        {
            hash.Add(pair.Key);
            int[] plantIdPerLayer = tileLayerPlantIds[pair.Key];
            for (int layerIndex = 0; layerIndex < plantIdPerLayer.Length; layerIndex++) hash.Add(plantIdPerLayer[layerIndex]);
            if (pair.Value.bakedCover.IsCreated)
            {
                hash.Add(pair.Value.bakedCover.GetHashCode());
                continue;
            }
            hash.Add(pair.Value.tileData.GetHashCode());
            if (!pair.Value.tileData.HasGrassCoverGrid) continue;
            hash.Add(GetCoverCellChecksum(pair.Value.tileData.grassCoverCells));
        }
        PruneCoverCellChecksumsNotInGatheredTiles();
        for (int index = 0; index < heightFields.Length; index++)
        {
            hash.Add(heightFields[index].coordinate.x);
            hash.Add(heightFields[index].coordinate.y);
            hash.Add(heightFields[index].blob.GetHashCode());
        }
        return hash.ToHashCode();
    }

    // Keyed by array reference: a re-bake assigns a new array, so it is hashed once; in-place byte edits are not detected.
    int GetCoverCellChecksum(byte[] cells)
    {
        if (coverCellChecksumByArray.TryGetValue(cells, out int cachedChecksum)) return cachedChecksum;
        int checksum = unchecked((int)2166136261u + cells.Length);
        for (int byteIndex = 0; byteIndex < cells.Length; byteIndex++) checksum = unchecked(checksum * 16777619) ^ cells[byteIndex];
        coverCellChecksumByArray[cells] = checksum;
        return checksum;
    }

    void PruneCoverCellChecksumsNotInGatheredTiles()
    {
        staleChecksumArrays.Clear();
        foreach (KeyValuePair<byte[], int> pair in coverCellChecksumByArray)
        {
            bool stillGathered = false;
            foreach (KeyValuePair<Vector2Int, GatheredTileCover> tilePair in gatheredTiles)
            {
                if (tilePair.Value.tileData != null && ReferenceEquals(tilePair.Value.tileData.grassCoverCells, pair.Key)) { stillGathered = true; break; }
            }
            if (!stillGathered) staleChecksumArrays.Add(pair.Key);
        }
        foreach (byte[] staleArray in staleChecksumArrays) coverCellChecksumByArray.Remove(staleArray);
    }

    static void AddPlantSetSettings(ref System.HashCode hash, GroundPlantSet plantSet)
    {
        hash.Add(plantSet);
        if (plantSet == null) return;
        hash.Add(plantSet.builtAtlas);
        hash.Add(plantSet.builtDistanceAtlas);
        int coverCount = plantSet.covers != null ? plantSet.covers.Length : 0;
        hash.Add(coverCount);
        for (int coverIndex = 0; coverIndex < coverCount; coverIndex++) hash.Add(plantSet.covers[coverIndex]);
        int rowCount = plantSet.rows != null ? plantSet.rows.Length : 0;
        hash.Add(rowCount);
        for (int rowIndex = 0; rowIndex < rowCount; rowIndex++)
        {
            GroundPlantSet.PlantRow row = plantSet.rows[rowIndex];
            hash.Add(row.sliceStart);
            hash.Add(row.shapeSliceCount);
            hash.Add(row.accentSliceCount);
            hash.Add(row.farViewSliceCount);
            hash.Add(row.uvScale);
        }
    }

    static void AddCoverSettings(ref System.HashCode hash, GrassCoverSettings cover)
    {
        if (cover == null)
        {
            hash.Add(0);
            return;
        }
        hash.Add(cover.shapeSet != null ? cover.shapeSet.GetHashCode() : 0);
        hash.Add(cover.shapeSet != null ? cover.shapeSet.builtArray : null);
        hash.Add(cover.plantSet);
        hash.Add(cover.plantSet != null ? cover.plantSet.builtAtlas : null);
        hash.Add(cover.shapeSet != null ? cover.shapeSet.TotalSliceCount : 0);
        hash.Add(cover.cardsPerSquareMetre);
        hash.Add(cover.cardWidthMetres);
        hash.Add(cover.cardHeightMetres);
        hash.Add(cover.accentChance);
        hash.Add(cover.plantKind);
        hash.Add(cover.toneDark);
        hash.Add(cover.toneBase);
        hash.Add(cover.toneLight);
        hash.Add(cover.accentTone);
        hash.Add(cover.patchSizeMetres);
        hash.Add(cover.darkThreshold);
        hash.Add(cover.lightThreshold);
        hash.Add(cover.maxBendDegrees);
        hash.Add(cover.farViewPresence);
        hash.Add(cover.farViewWidthScale);
        hash.Add(cover.farViewHeightScale);
        hash.Add(cover.windFramesPerSecond);
        hash.Add(cover.pressChannel);
        hash.Add(cover.pressShade);
        hash.Add(cover.pressedHeightKeep);
        hash.Add(cover.pressKnee);
        hash.Add(cover.pressedMode);
        hash.Add(cover.pressLieSpreadDegrees);
        hash.Add(cover.groundToneMode);
        hash.Add(cover.groundTone);
        hash.Add(cover.outlineWidthMetres);
    }

    void RebuildSharedData(NativeArray<TerrainTileHeightField> heightFields, TerrainPlatformProfile profile)
    {
        // Upload what the finished jobs filled: a kept chunk is not refilled, so this is its only upload.
        CompleteAllJobsAndUploadActiveChunks();
        DisposeSharedArrays();
        Dictionary<Vector2Int, int> hashesOfLastRebuild = previousTilePlacementHashes;
        previousTilePlacementHashes = tilePlacementHashes;
        tilePlacementHashes = hashesOfLastRebuild;
        tilePlacementHashes.Clear();
        fadeOutDistanceMetres = profile.grassFadeOutDistanceMetres;

        int tileCount = gatheredTiles.Count;
        layerSettings = new NativeArray<GrassLayerPlacement>(math.max(tileCount, 1) * TerrainTileData.GrassCoverBiomeSlotCount * GrassCardPlacement.LayerCount, Allocator.Persistent);
        coverTileCoordinates = new NativeArray<int2>(tileCount, Allocator.Persistent);
        coverCells = new NativeArray<byte>(tileCount * TerrainTileData.GrassCoverByteCount, Allocator.Persistent);
        float gridDensity = 0f;
        float largestCardSide = 0.1f;
        int slotIndex = 0;
        foreach (KeyValuePair<Vector2Int, GatheredTileCover> pair in gatheredTiles)
        {
            coverTileCoordinates[slotIndex] = new int2(pair.Key.x, pair.Key.y);
            GrassCoverGrid.CopyPreferringBakedCellsIntoSlot(pair.Value.bakedCover, pair.Value.tileData, coverCells, slotIndex);
            int[] plantIdPerBiomeSlotAndLayer = tileLayerPlantIds[pair.Key];
            System.HashCode tilePlacementHash = new System.HashCode();
            tilePlacementHash.Add(CoverIdentityHash(pair.Value));
            for (int biomeSlot = 0; biomeSlot < TerrainTileData.GrassCoverBiomeSlotCount; biomeSlot++)
            {
                TerrainPalette slotPalette = PaletteOfBiomeSlot(pair.Key, biomeSlot);
                for (int layerIndex = 0; layerIndex < GrassCardPlacement.LayerCount; layerIndex++)
                {
                    int plantId = plantIdPerBiomeSlotAndLayer[biomeSlot * GrassCardPlacement.LayerCount + layerIndex];
                    tilePlacementHash.Add(plantId);
                    if (plantId < 0) continue;
                    GrassCoverSettings cover = slotPalette.GetLayer(layerIndex).grassCover;
                    GroundPlantSet.PlantRow plantRow = activePlantSet.rows[plantId];
                    float density = math.min(cover.cardsPerSquareMetre, profile.maxGrassCardsPerSquareMetre);
                    tilePlacementHash.Add(density);
                    tilePlacementHash.Add(cover.accentChance);
                    tilePlacementHash.Add(plantRow.shapeSliceCount);
                    tilePlacementHash.Add(plantRow.accentSliceCount);
                    gridDensity = math.max(gridDensity, density);
                    largestCardSide = math.max(largestCardSide, math.max(cover.cardWidthMetres, cover.cardHeightMetres));
                    layerSettings[GrassCardPlacement.LayerSettingsIndex(slotIndex, biomeSlot, layerIndex)] = new GrassLayerPlacement
                    {
                        enabled = 1,
                        cardsPerSquareMetre = density,
                        accentChance = cover.accentChance,
                        shapeSliceCount = plantRow.shapeSliceCount,
                        accentSliceCount = plantRow.accentSliceCount,
                        plantId = (float)plantId,
                    };
                }
            }
            tilePlacementHashes[pair.Key] = tilePlacementHash.ToHashCode();
            slotIndex++;
        }
        gridCardsPerSquareMetre = gridDensity;
        cardPaddingMetres = largestCardSide * 3f;
        loadedTiles = new NativeArray<TerrainTileHeightField>(heightFields, Allocator.Persistent);
        for (int heightFieldIndex = 0; heightFieldIndex < heightFields.Length; heightFieldIndex++)
        {
            Vector2Int heightTileCoordinate = new Vector2Int(heightFields[heightFieldIndex].coordinate.x, heightFields[heightFieldIndex].coordinate.y);
            tilePlacementHashes.TryGetValue(heightTileCoordinate, out int coverPartOfHash);
            tilePlacementHashes[heightTileCoordinate] = System.HashCode.Combine(coverPartOfHash, heightFields[heightFieldIndex].blob.GetHashCode(), 1);
        }

        int newCapacity = gridDensity > 0f ? GrassCardPlacement.MaxCardsPerChunk(gridDensity) : 0;
        if (newCapacity * GrassCardPlacement.VerticesPerCard > MaxVerticesPerMesh)
        {
            Debug.LogWarning("GrassCarpetRenderer: chunk would exceed 65535 vertices; lower the grass density.");
            newCapacity = 0;
        }
        bool placementGridUnchanged = hasBuiltPlacementGrid && newCapacity == chunkCapacity && gridDensity == builtGridCardsPerSquareMetre && placementSeed == builtPlacementSeed;
        if (newCapacity != chunkCapacity) DestroyAllChunks();
        chunkCapacity = newCapacity;
        hasDrawableData = newCapacity > 0 && tileCount > 0 && heightFields.Length > 0;
        int versionBeforeRebuild = dataVersion;
        dataVersion++;
        ChunksKeptAtLastRebuild = 0;
        ChunksRefilledAtLastRebuild = activeChunks.Count;
        if (placementGridUnchanged && !RefillEveryChunkWhenTilesChange) KeepChunksOverUnchangedTiles(versionBeforeRebuild);
        hasBuiltPlacementGrid = true;
        builtGridCardsPerSquareMetre = gridDensity;
        builtPlacementSeed = placementSeed;

        RebuildMaterials(profile);
        PushTrampleRecoveryTimes();
        PushToneGlobals(forceOff);
    }

    static int CoverIdentityHash(GatheredTileCover gatheredCover)
    {
        if (gatheredCover.bakedCover.IsCreated) return gatheredCover.bakedCover.GetHashCode();
        if (gatheredCover.tileData == null) return 0;
        // A repaint assigns a new cell array, so the array's identity changes with the cover.
        int cellArrayIdentity = gatheredCover.tileData.grassCoverCells != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(gatheredCover.tileData.grassCoverCells) : 0;
        return System.HashCode.Combine(gatheredCover.tileData.GetHashCode(), cellArrayIdentity);
    }

    void KeepChunksOverUnchangedTiles(int versionBeforeRebuild)
    {
        foreach (GrassChunk chunk in activeChunks.Values)
        {
            if (chunk.builtVersion != versionBeforeRebuild || ChunkTouchesChangedTile(chunk.coordinate)) continue;
            chunk.builtVersion = dataVersion;
            ChunksKeptAtLastRebuild++;
        }
        ChunksRefilledAtLastRebuild = activeChunks.Count - ChunksKeptAtLastRebuild;
    }

    bool ChunkTouchesChangedTile(int2 chunkCoordinate)
    {
        float2 chunkMin = (float2)chunkCoordinate * GrassCardPlacement.ChunkSizeMetres - ChunkTileDependencyMarginMetres;
        float2 chunkMax = chunkMin + GrassCardPlacement.ChunkSizeMetres + 2f * ChunkTileDependencyMarginMetres;
        int2 firstTile = TerrainNavWindowMath.TileCoordinateOf(new float3(chunkMin.x, 0f, chunkMin.y), TerrainTileData.TileSizeMetres);
        int2 lastTile = TerrainNavWindowMath.TileCoordinateOf(new float3(chunkMax.x, 0f, chunkMax.y), TerrainTileData.TileSizeMetres);
        for (int tileY = firstTile.y; tileY <= lastTile.y; tileY++)
        {
            for (int tileX = firstTile.x; tileX <= lastTile.x; tileX++)
            {
                Vector2Int tileCoordinate = new Vector2Int(tileX, tileY);
                bool hadTile = previousTilePlacementHashes.TryGetValue(tileCoordinate, out int previousHash);
                bool hasTile = tilePlacementHashes.TryGetValue(tileCoordinate, out int currentHash);
                if (hadTile != hasTile || previousHash != currentHash) return true;
            }
        }
        return false;
    }

    void PushTrampleRecoveryTimes()
    {
        GrassTrampleFieldRenderer trampleRenderer = Object.FindFirstObjectByType<GrassTrampleFieldRenderer>();
        if (trampleRenderer == null) return;
        float fastChannelSeconds = trampleRenderer.grassRecoverySeconds;
        float slowChannelSeconds = trampleRenderer.wheatRecoverySeconds;
        bool foundFast = false;
        bool foundSlow = false;
        foreach (GrassCoverSettings cover in growingCovers)
        {
            if (!foundFast && cover.pressChannel == GrassPressChannel.FastB)
            {
                // The card stays flat while stored press is above the knee, so the stored value needs 1/(1-knee) longer to keep the visible recovery at recoverySeconds.
                fastChannelSeconds = cover.recoverySeconds / (1f - cover.EffectivePressKnee);
                foundFast = true;
            }
            else if (!foundSlow && cover.pressChannel == GrassPressChannel.SlowA)
            {
                slowChannelSeconds = cover.recoverySeconds / (1f - cover.EffectivePressKnee);
                trampleRenderer.heldDirectionReleasePress = cover.EffectivePressKnee;
                foundSlow = true;
            }
        }
        trampleRenderer.SetRecoverySecondsPerChannel(fastChannelSeconds, slowChannelSeconds);
    }

    void RebuildMaterials(TerrainPlatformProfile profile)
    {
        Shader grassShader = Shader.Find(GrassShaderName);
        if (grassShader == null && !warnedMissingShader)
        {
            warnedMissingShader = true;
            Debug.LogWarning("GrassCarpetRenderer: shader 'Painted/Grass' not found; the carpet draws nothing.");
        }
        bool anyLayerGrows = growingCovers.Count > 0;
        if (grassShader == null || activePlantSet == null || activePlantSet.builtAtlas == null || !anyLayerGrows)
        {
            DestroyObject(carpetMaterial);
            carpetMaterial = null;
            DestroyObject(farViewMaterial);
            farViewMaterial = null;
            return;
        }
        if (carpetMaterial == null) carpetMaterial = new Material(grassShader) { name = "GrassCarpet", hideFlags = HideFlags.HideAndDontSave };
        ApplyMaterialSettings(carpetMaterial, activePlantSet, profile);
        ApplyOverdrawDebug(carpetMaterial, overdrawDebug);
        if (farViewMaterial == null) farViewMaterial = new Material(carpetMaterial) { name = "GrassCarpetFarView", hideFlags = HideFlags.HideAndDontSave };
        else farViewMaterial.CopyPropertiesFromMaterial(carpetMaterial);
        farViewMaterial.SetFloat(FarViewMeshId, 1f);
        farViewMaterial.SetFloat(FarViewShareOfPresenceId, farViewMeshShareOfPresence);
    }

    static void ApplyOverdrawDebug(Material material, bool enabled)
    {
        if (enabled) material.EnableKeyword("_STITCH_GRASS_OVERDRAW");
        else material.DisableKeyword("_STITCH_GRASS_OVERDRAW");
        SetFloatIfPresent(material, StitchSrcBlendId, 1f);
        SetFloatIfPresent(material, StitchDstBlendId, enabled ? 1f : 0f);
        SetFloatIfPresent(material, StitchZWriteFlagId, enabled ? 0f : 1f);
    }

    static void ApplyMaterialSettings(Material material, GroundPlantSet plantSet, TerrainPlatformProfile profile)
    {
        SetTextureIfPresent(material, CardShapesId, plantSet.builtAtlas);
        SetTextureIfPresent(material, CardShapesDistanceFieldId, plantSet.builtDistanceAtlas);
        if (plantSet.builtDistanceAtlas != null) material.EnableKeyword(PlantOutlineKeyword);
        else material.DisableKeyword(PlantOutlineKeyword);
    }

    static void SetTextureIfPresent(Material material, int propertyId, Texture texture)
    {
        if (material.HasProperty(propertyId)) material.SetTexture(propertyId, texture);
    }

    static void SetFloatIfPresent(Material material, int propertyId, float value)
    {
        if (material.HasProperty(propertyId)) material.SetFloat(propertyId, value);
    }

    void PushToneGlobals(bool overlayOff)
    {
        PushPlantTable(overlayOff);
    }

    void PushPlantTable(bool overlayOff)
    {
        int tableSize = GroundPlantSet.MaxPlantCount;
        Vector4[] size = new Vector4[tableSize];
        Vector4[] press = new Vector4[tableSize];
        Vector4[] pressLie = new Vector4[tableSize];
        Vector4[] atlas = new Vector4[tableSize];
        Vector4[] farShape = new Vector4[tableSize];
        Vector4[] toneDark = new Vector4[tableSize];
        Vector4[] toneBase = new Vector4[tableSize];
        Vector4[] toneLight = new Vector4[tableSize];
        Vector4[] tonePatch = new Vector4[tableSize];
        Vector4[] accentTone = new Vector4[tableSize];
        Vector4[] groundTone = new Vector4[tableSize];
        if (activePlantSet != null && !overlayOff && activePlantSet.covers != null && activePlantSet.rows != null)
        {
            int plantCount = Mathf.Min(Mathf.Min(activePlantSet.covers.Length, activePlantSet.rows.Length), tableSize);
            for (int plantId = 0; plantId < plantCount; plantId++)
            {
                GrassCoverSettings cover = activePlantSet.covers[plantId];
                if (cover == null) continue;
                GroundPlantSet.PlantRow row = activePlantSet.rows[plantId];
                size[plantId] = new Vector4(cover.cardWidthMetres, cover.cardHeightMetres, cover.maxBendDegrees, cover.windFramesPerSecond);
                press[plantId] = new Vector4((float)(int)cover.pressChannel, cover.EffectivePressShade, cover.EffectivePressedHeightKeep, cover.EffectivePressKnee);
                pressLie[plantId] = new Vector4(cover.EffectivePressLieFlat ? 1f : 0f, cover.EffectivePressLieSpreadDegrees, cover.EffectiveFarViewPresence, activePlantSet.OutlineWidthInAtlasTexels(cover, row));
                farShape[plantId] = new Vector4(cover.EffectiveFarViewWidthScale, cover.EffectiveFarViewHeightScale, row.shapeSliceCount + row.accentSliceCount, row.farViewSliceCount);
                atlas[plantId] = new Vector4(row.uvScale.x, row.uvScale.y, row.sliceStart, row.accentSliceCount > 0 ? row.shapeSliceCount : 1000f);
                Color darkLinear = cover.toneDark.linear;
                Color baseLinear = cover.toneBase.linear;
                Color lightLinear = cover.toneLight.linear;
                Color accentLinear = cover.accentTone.linear;
                toneDark[plantId] = new Vector4(darkLinear.r, darkLinear.g, darkLinear.b, 1f);
                toneBase[plantId] = new Vector4(baseLinear.r, baseLinear.g, baseLinear.b, 1f);
                toneLight[plantId] = new Vector4(lightLinear.r, lightLinear.g, lightLinear.b, 1f);
                tonePatch[plantId] = new Vector4(cover.patchSizeMetres, cover.darkThreshold, cover.lightThreshold, 1f);
                accentTone[plantId] = new Vector4(accentLinear.r, accentLinear.g, accentLinear.b, 1f);
                Color groundLinear = cover.EffectiveGroundTone.linear;
                groundTone[plantId] = new Vector4(groundLinear.r, groundLinear.g, groundLinear.b, cover.EffectiveUseGroundTone ? 1f : 0f);
            }
        }
        Shader.SetGlobalVectorArray(PlantSizeId, size);
        Shader.SetGlobalVectorArray(PlantPressId, press);
        Shader.SetGlobalVectorArray(PlantPressLieId, pressLie);
        Shader.SetGlobalVectorArray(PlantAtlasId, atlas);
        Shader.SetGlobalVectorArray(PlantFarShapeId, farShape);
        Shader.SetGlobalVectorArray(PlantToneDarkId, toneDark);
        Shader.SetGlobalVectorArray(PlantToneBaseId, toneBase);
        Shader.SetGlobalVectorArray(PlantToneLightId, toneLight);
        Shader.SetGlobalVectorArray(PlantTonePatchId, tonePatch);
        Shader.SetGlobalVectorArray(PlantAccentToneId, accentTone);
        Shader.SetGlobalVectorArray(PlantGroundToneId, groundTone);
    }

    void ClearDataAndHideTones()
    {
        CompleteAllJobs();
        hasDrawableData = false;
        hasFingerprint = false;
        PushToneGlobals(forceOff);
    }

    void CompleteAllJobsAndUploadActiveChunks()
    {
        foreach (GrassChunk chunk in activeChunks.Values) FinishChunkIfCompleted(chunk, true, true);
        for (int index = 0; index < pooledChunks.Count; index++) FinishChunkIfCompleted(pooledChunks[index], false, true);
    }

    void CompleteAllJobs()
    {
        foreach (GrassChunk chunk in activeChunks.Values) FinishChunkIfCompleted(chunk, false, true);
        for (int index = 0; index < pooledChunks.Count; index++) FinishChunkIfCompleted(pooledChunks[index], false, true);
    }

    // Blocking variant: only the rebuild path and teardown may wait on a running job.
    void FinishChunkIfCompleted(GrassChunk chunk, bool upload, bool block)
    {
        if (!chunk.jobRunning) return;
        if (!block && !chunk.handle.IsCompleted) return;
        chunk.handle.Complete();
        chunk.jobRunning = false;
        if (upload) UploadChunkMesh(chunk);
    }

    void DestroyChunk(GrassChunk chunk)
    {
        if (chunk.jobRunning)
        {
            chunk.handle.Complete();
            chunk.jobRunning = false;
        }
        if (chunk.vertices.IsCreated) chunk.vertices.Dispose();
        if (chunk.indices.IsCreated) chunk.indices.Dispose();
        if (chunk.cardCount.IsCreated) chunk.cardCount.Dispose();
        DestroyObject(chunk.mesh);
        chunk.mesh = null;
    }

    void DestroyAllChunks()
    {
        foreach (GrassChunk chunk in activeChunks.Values) DestroyChunk(chunk);
        for (int index = 0; index < pooledChunks.Count; index++) DestroyChunk(pooledChunks[index]);
        activeChunks.Clear();
        pooledChunks.Clear();
    }

    void DisposeSharedArrays()
    {
        if (layerSettings.IsCreated) layerSettings.Dispose();
        if (coverTileCoordinates.IsCreated) coverTileCoordinates.Dispose();
        if (coverCells.IsCreated) coverCells.Dispose();
        if (loadedTiles.IsCreated) loadedTiles.Dispose();
    }

    void TearDown()
    {
        Shader.SetGlobalVector(ZoomOutId, Vector4.zero);
        Shader.SetGlobalVector(DistanceRuleId, new Vector4(GroundPlantScale.MinimumReferenceDistanceMetres, 120f, 1f, 3f));
        Shader.SetGlobalVector(CloseViewCameraId, Vector4.zero);
        Shader.SetGlobalFloat(DollhouseRadiusId, 0f);
        dollhouseGrassShown01 = 1f;
        hasCloseView = false;
        zoomOutInProgress = false;
        DestroyAllChunks();
        DisposeSharedArrays();
        DestroyObject(carpetMaterial);
        carpetMaterial = null;
        DestroyObject(farViewMaterial);
        farViewMaterial = null;
        if (queriedWorld != null && queriedWorld.IsCreated)
        {
            heightFieldQuery.Dispose();
            grassCoverQuery.Dispose();
        }
        queriedWorld = null;
        hasDrawableData = false;
        hasFingerprint = false;
        chunkCapacity = 0;
        PushToneGlobals(true);
    }

    static void DestroyObject(Object target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
