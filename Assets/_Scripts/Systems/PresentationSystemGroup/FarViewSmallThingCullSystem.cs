using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

// Zoomed out, anything under a couple of pixels is not submitted at all: a unit's nose or a camp stool cost a draw each for nothing.
[UpdateInGroup(typeof(PresentationSystemGroup))]
public partial class FarViewSmallThingCullSystem : SystemBase
{
    public const float SmallestDrawnSizePixels = 2f;

    private static readonly int StrategicLayerFadeId = Shader.PropertyToID("_StrategicLayerFade");

    // A destroyed entity left in the set is harmless: it is never matched again.
    private NativeHashSet<Entity> entitiesThisSystemHid;
    // The set cannot be written in parallel, so the job queues its changes and the main thread applies them after completion.
    private NativeQueue<Entity> newlyHiddenEntities;
    private NativeQueue<Entity> restoredEntities;

    protected override void OnCreate()
    {
        entitiesThisSystemHid = new NativeHashSet<Entity>(1024, Allocator.Persistent);
        newlyHiddenEntities = new NativeQueue<Entity>(Allocator.Persistent);
        restoredEntities = new NativeQueue<Entity>(Allocator.Persistent);
    }

    protected override void OnDestroy()
    {
        CompleteDependency();
        if (entitiesThisSystemHid.IsCreated)
            entitiesThisSystemHid.Dispose();
        if (newlyHiddenEntities.IsCreated)
            newlyHiddenEntities.Dispose();
        if (restoredEntities.IsCreated)
            restoredEntities.Dispose();
    }

    protected override void OnUpdate()
    {
        bool zoomedOut = Shader.GetGlobalFloat(StrategicLayerFadeId) > 0.0001f;
        if (!zoomedOut && entitiesThisSystemHid.IsEmpty)
            return;

        Camera camera = Camera.main;
        if (camera == null)
            return;

        float pixelsPerMetreAtOneMetre = camera.pixelHeight / (2f * math.tan(math.radians(camera.fieldOfView) * 0.5f));

        HideWhatIsTooSmallToSeeJob job = new HideWhatIsTooSmallToSeeJob
        {
            cameraPosition = camera.transform.position,
            pixelsPerMetreAtOneMetre = pixelsPerMetreAtOneMetre,
            smallestDrawnSizePixels = SmallestDrawnSizePixels,
            zoomedOut = zoomedOut,
            entitiesThisSystemHid = entitiesThisSystemHid,
            newlyHiddenEntities = newlyHiddenEntities.AsParallelWriter(),
            restoredEntities = restoredEntities.AsParallelWriter(),
        };
        Dependency = job.ScheduleParallel(Dependency);
        // Must finish before this frame renders: the renderer's culling callback reads MaterialMeshInfo outside the system
        // dependency chain, so a job still running there throws every frame and leaks the culling pass's TempJob memory.
        CompleteDependency();

        if (zoomedOut)
        {
            Entity newlyHiddenEntity;
            while (newlyHiddenEntities.TryDequeue(out newlyHiddenEntity))
                entitiesThisSystemHid.Add(newlyHiddenEntity);
            Entity restoredEntity;
            while (restoredEntities.TryDequeue(out restoredEntity))
                entitiesThisSystemHid.Remove(restoredEntity);
        }
        else
        {
            // Everything still matching was just restored; stale entries (destroyed or re-enabled elsewhere) would keep the scan alive for ever.
            newlyHiddenEntities.Clear();
            restoredEntities.Clear();
            entitiesThisSystemHid.Clear();
        }
    }

    [BurstCompile]
    [WithNone(typeof(FarViewProp))]
    [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
    private partial struct HideWhatIsTooSmallToSeeJob : IJobEntity
    {
        public float3 cameraPosition;
        public float pixelsPerMetreAtOneMetre;
        public float smallestDrawnSizePixels;
        public bool zoomedOut;
        [ReadOnly] public NativeHashSet<Entity> entitiesThisSystemHid;
        public NativeQueue<Entity>.ParallelWriter newlyHiddenEntities;
        public NativeQueue<Entity>.ParallelWriter restoredEntities;

        private void Execute(Entity entity, in WorldRenderBounds worldRenderBounds, EnabledRefRW<MaterialMeshInfo> materialMeshInfoEnabled)
        {
            float3 extents = worldRenderBounds.Value.Extents;
            float largestSideMetres = 2f * math.cmax(extents);
            float distanceMetres = math.max(math.distance(cameraPosition, worldRenderBounds.Value.Center), 0.01f);
            float sizePixels = largestSideMetres / distanceMetres * pixelsPerMetreAtOneMetre;
            bool tooSmallToSee = zoomedOut && sizePixels < smallestDrawnSizePixels;

            if (materialMeshInfoEnabled.ValueRO && tooSmallToSee)
            {
                materialMeshInfoEnabled.ValueRW = false;
                newlyHiddenEntities.Enqueue(entity);
            }
            else if (!materialMeshInfoEnabled.ValueRO && !tooSmallToSee && entitiesThisSystemHid.Contains(entity))
            {
                // Only what this system hid comes back: emotes, a rolling player and cutscene actors switch the same bit for their own reasons.
                materialMeshInfoEnabled.ValueRW = true;
                restoredEntities.Enqueue(entity);
            }
        }
    }
}
