using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Graphics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

// Keeps the cached sun shadows honest about what is in them. A renderer that cannot move (no LocalTransform, or baked Static) is
// moved onto the still-caster rendering layer, so URP's cascades skip it and the cache draws it; and whenever that set of
// renderers changes (a tile streams in or out, a CachedShadowDirtyRequest arrives) the cache is told to redraw.
[UpdateInGroup(typeof(PresentationSystemGroup))]
public partial class CachedShadowInvalidationSystem : SystemBase
{
    private EntityQuery renderersWithoutLocalTransformQuery;
    private EntityQuery staticRenderersWithLocalTransformQuery;
    private EntityQuery dirtyRequestQuery;
    private NativeList<RenderFilterSettings> unmarkedCasterFilterSettings;
    private int sharedComponentCountAtLastScan = -1;
    private int stillRendererCountLastFrame = -1;

    protected override void OnCreate()
    {
        renderersWithoutLocalTransformQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<RenderFilterSettings, MaterialMeshInfo>()
            .WithNone<LocalTransform>()
            .Build(this);
        staticRenderersWithLocalTransformQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<RenderFilterSettings, MaterialMeshInfo, LocalTransform, Static>()
            .Build(this);
        dirtyRequestQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<CachedShadowDirtyRequest>()
            .Build(this);
        unmarkedCasterFilterSettings = new NativeList<RenderFilterSettings>(16, Allocator.Persistent);
    }

    protected override void OnDestroy()
    {
        unmarkedCasterFilterSettings.Dispose();
    }

    protected override void OnUpdate()
    {
        if (!dirtyRequestQuery.IsEmptyIgnoreFilter)
            ConsumeDirtyRequests();

        if (!CachedShadowSignals.CacheIsRunning)
            return;

        // A tile streaming in brings filter settings this world has not seen, which changes this count.
        int sharedComponentCount = EntityManager.GetSharedComponentCount();
        if (sharedComponentCount != sharedComponentCountAtLastScan)
        {
            sharedComponentCountAtLastScan = sharedComponentCount;
            CollectUnmarkedCasterFilterSettings();
        }

        bool markedSomething = false;
        for (int settingsIndex = 0; settingsIndex < unmarkedCasterFilterSettings.Length; settingsIndex++)
        {
            RenderFilterSettings unmarked = unmarkedCasterFilterSettings[settingsIndex];
            RenderFilterSettings marked = unmarked;
            marked.RenderingLayerMask = CachedShadowSignals.StillCasterRenderingLayerMask;
            markedSomething |= MoveOntoStillCasterLayer(renderersWithoutLocalTransformQuery, unmarked, marked);
            markedSomething |= MoveOntoStillCasterLayer(staticRenderersWithLocalTransformQuery, unmarked, marked);
        }

        int stillRendererCount = renderersWithoutLocalTransformQuery.CalculateEntityCountWithoutFiltering()
            + staticRenderersWithLocalTransformQuery.CalculateEntityCountWithoutFiltering();
        if (markedSomething || stillRendererCount != stillRendererCountLastFrame)
            CachedShadowSignals.StillCasterSetVersion++;
        stillRendererCountLastFrame = stillRendererCount;
    }

    private void ConsumeDirtyRequests()
    {
        NativeArray<CachedShadowDirtyRequest> requests = dirtyRequestQuery.ToComponentDataArray<CachedShadowDirtyRequest>(Allocator.Temp);
        for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
        {
            Vector3 centre = requests[requestIndex].centreMetres;
            Vector3 size = requests[requestIndex].halfExtentsMetres * 2f;
            CachedShadowSignals.ChangedWorldBoxes.Add(new Bounds(centre, size));
        }
        requests.Dispose();
        EntityManager.DestroyEntity(dirtyRequestQuery);
    }

    private void CollectUnmarkedCasterFilterSettings()
    {
        unmarkedCasterFilterSettings.Clear();
        EntityManager.GetAllUniqueSharedComponents(out NativeList<RenderFilterSettings> everyFilterSettings, Allocator.Temp);
        for (int settingsIndex = 0; settingsIndex < everyFilterSettings.Length; settingsIndex++)
        {
            RenderFilterSettings filterSettings = everyFilterSettings[settingsIndex];
            // ShadowsOnly renderers are not in a camera's cull results, which is how the cache gathers its casters: they stay in the cascades.
            bool castsAndIsDrawn = filterSettings.ShadowCastingMode == ShadowCastingMode.On || filterSettings.ShadowCastingMode == ShadowCastingMode.TwoSided;
            bool isMarked = (filterSettings.RenderingLayerMask & CachedShadowSignals.StillCasterRenderingLayerMask) != 0;
            if (castsAndIsDrawn && !isMarked)
                unmarkedCasterFilterSettings.Add(filterSettings);
        }
        everyFilterSettings.Dispose();
    }

    private bool MoveOntoStillCasterLayer(EntityQuery stillRendererQuery, RenderFilterSettings unmarked, RenderFilterSettings marked)
    {
        stillRendererQuery.SetSharedComponentFilter(unmarked);
        bool foundUnmarked = !stillRendererQuery.IsEmpty;
        if (foundUnmarked)
            EntityManager.SetSharedComponent(stillRendererQuery, marked);
        stillRendererQuery.ResetFilter();
        return foundUnmarked;
    }
}
