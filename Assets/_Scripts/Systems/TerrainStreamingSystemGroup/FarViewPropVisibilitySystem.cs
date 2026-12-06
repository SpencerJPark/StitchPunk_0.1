using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

// A far-view copy and its real object must swap on the frame the tile's state changes, or a tree shows twice or not at all.
// Runs a pass only when the set of loaded tiles or the number of copies changed, so ordinary frames schedule nothing.
[BurstCompile]
[UpdateInGroup(typeof(TerrainStreamingSystemGroup))]
[UpdateAfter(typeof(TerrainStreamingSystem))]
public partial struct FarViewPropVisibilitySystem : ISystem
{
    private NativeHashSet<int2> loadedTiles;
    private EntityQuery farViewPropQuery;
    private uint lastLoadedTilesSignature;
    private int lastLoadedTileCount;
    private int lastFarViewPropCount;
    private bool hasRunAPass;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TerrainStreamingSettings>();
        state.RequireForUpdate<FarViewProp>();
        loadedTiles = new NativeHashSet<int2>(256, Allocator.Persistent);
        farViewPropQuery = SystemAPI.QueryBuilder()
            .WithAll<FarViewProp, MaterialMeshInfo>()
            .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
            .Build();
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state)
    {
        state.CompleteDependency();
        if (loadedTiles.IsCreated)
            loadedTiles.Dispose();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        Entity settingsEntity = SystemAPI.GetSingletonEntity<TerrainStreamingSettings>();
        DynamicBuffer<TerrainTileEntry> entries = SystemAPI.GetBuffer<TerrainTileEntry>(settingsEntity);

        uint loadedTilesSignature = 0;
        int loadedTileCount = 0;
        for (int index = 0; index < entries.Length; index++)
        {
            if (entries[index].state != TerrainTileState.Loaded)
                continue;
            loadedTilesSignature += math.hash(entries[index].coordinate);
            loadedTileCount++;
        }
        int farViewPropCount = farViewPropQuery.CalculateEntityCount();

        if (hasRunAPass
            && loadedTilesSignature == lastLoadedTilesSignature
            && loadedTileCount == lastLoadedTileCount
            && farViewPropCount == lastFarViewPropCount)
            return;

        hasRunAPass = true;
        lastLoadedTilesSignature = loadedTilesSignature;
        lastLoadedTileCount = loadedTileCount;
        lastFarViewPropCount = farViewPropCount;

        state.CompleteDependency();
        loadedTiles.Clear();
        for (int index = 0; index < entries.Length; index++)
        {
            if (entries[index].state == TerrainTileState.Loaded)
                loadedTiles.Add(entries[index].coordinate);
        }

        ShowFarViewPropsOfUnloadedTilesJob job = new ShowFarViewPropsOfUnloadedTilesJob { loadedTiles = loadedTiles };
        state.Dependency = job.ScheduleParallel(state.Dependency);
    }

    [BurstCompile]
    [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
    private partial struct ShowFarViewPropsOfUnloadedTilesJob : IJobEntity
    {
        [ReadOnly] public NativeHashSet<int2> loadedTiles;

        private void Execute(in FarViewProp farViewProp, EnabledRefRW<MaterialMeshInfo> materialMeshInfoEnabled)
        {
            materialMeshInfoEnabled.ValueRW = !loadedTiles.Contains(farViewProp.tileCoordinate);
        }
    }
}
