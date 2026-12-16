using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial struct InteractionSpatialHashSystem : ISystem
{

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<InteractionLibrary>();
        state.EntityManager.CreateSingleton(new SpatialHashRegistry
        {
            waypointCells    = new NativeParallelMultiHashMap<int2, Entity>(1024, Allocator.Persistent),
            interactionCells = new NativeParallelMultiHashMap<SpatialInteractionKey, Entity>(1024, Allocator.Persistent),
            itemCells        = new NativeParallelMultiHashMap<int2, Entity>(512, Allocator.Persistent),
            scheduleSpotCells = new NativeParallelMultiHashMap<SpatialScheduleKey, Entity>(512, Allocator.Persistent),
        });
    }

    public void OnDestroy(ref SystemState state)
    {
        if (SystemAPI.TryGetSingleton<SpatialHashRegistry>(out SpatialHashRegistry singleton))
        {
            if (singleton.waypointCells.IsCreated)    singleton.waypointCells.Dispose();
            if (singleton.interactionCells.IsCreated) singleton.interactionCells.Dispose();
            if (singleton.itemCells.IsCreated)        singleton.itemCells.Dispose();
            if (singleton.scheduleSpotCells.IsCreated) singleton.scheduleSpotCells.Dispose();
        }
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        InteractionLibrary interactionLib = SystemAPI.GetSingleton<InteractionLibrary>();
        if (!interactionLib.library.IsCreated) return;

        RefRW<SpatialHashRegistry> registryRW = SystemAPI.GetSingletonRW<SpatialHashRegistry>();
        registryRW.ValueRW.waypointCells.Clear();
        registryRW.ValueRW.interactionCells.Clear();
        registryRW.ValueRW.itemCells.Clear();
        registryRW.ValueRW.scheduleSpotCells.Clear();

        JobHandle interactionsHandle = new RegisterInteractionsJob
        {
            interactionLibrary = interactionLib.library,
            interactionWriter  = registryRW.ValueRW.interactionCells.AsParallelWriter(),
            scheduleSpotWriter = registryRW.ValueRW.scheduleSpotCells.AsParallelWriter(),
            heroPostLookup     = SystemAPI.GetComponentLookup<HeroPost>(true),
            shopCounterLookup  = SystemAPI.GetComponentLookup<ShopCounter>(true),
        }.ScheduleParallel(state.Dependency);

        JobHandle itemsHandle = new RegisterItemsJob
        {
            itemWriter = registryRW.ValueRW.itemCells.AsParallelWriter(),
        }.ScheduleParallel(state.Dependency);

        state.Dependency = JobHandle.CombineDependencies(interactionsHandle, itemsHandle);

        // Complete before leaving so awareness systems read a fully populated registry.
        state.Dependency.Complete();
    }

    public static int2 GetCell(float3 position) => new int2(
        (int)math.floor(position.x / ConstGameData.World.INTERACTION_HASH_CELL_SIZE_METRES),
        (int)math.floor(position.z / ConstGameData.World.INTERACTION_HASH_CELL_SIZE_METRES));
}

[BurstCompile]
[WithAll(typeof(Item), typeof(LocalTransform), typeof(EquipBy))]
public partial struct RegisterItemsJob : IJobEntity
{
    public NativeParallelMultiHashMap<int2, Entity>.ParallelWriter itemWriter;

    public void Execute(Entity entity, in LocalTransform transform, in EquipBy equip)
    {
        if (equip.owner != Entity.Null) return;
        itemWriter.Add(InteractionSpatialHashSystem.GetCell(transform.Position), entity);
    }
}

[BurstCompile]
[WithPresent(typeof(Interaction))]
public partial struct RegisterInteractionsJob : IJobEntity
{
    [ReadOnly] public BlobAssetReference<InteractionLibraryBlob> interactionLibrary;
    public NativeParallelMultiHashMap<SpatialInteractionKey, Entity>.ParallelWriter interactionWriter;
    public NativeParallelMultiHashMap<SpatialScheduleKey, Entity>.ParallelWriter scheduleSpotWriter;
    [ReadOnly] public ComponentLookup<HeroPost> heroPostLookup;
    [ReadOnly] public ComponentLookup<ShopCounter> shopCounterLookup;

    public void Execute(Entity entity, in LocalTransform transform, in Interaction interaction)
    {
        int2 cell = InteractionSpatialHashSystem.GetCell(transform.Position);

        ref InteractionBlob blob = ref interactionLibrary.Value.interactions[(int)interaction.action];
        if (blob.satisfiedNeed != NeedType.None)
            interactionWriter.Add(new SpatialInteractionKey(cell, blob.satisfiedNeed), entity);
        // A held post belongs to its holder, who finds it by id. Offered to everyone, a passer-by takes it and the holder, who wants
        // no other, loses the claim every frame and stands frozen. Nor does anyone work at the player's shop or an empty one.
        if (blob.scheduleBlock != ScheduleBlock.None && !heroPostLookup.HasComponent(entity) && !shopCounterLookup.HasComponent(entity))
            scheduleSpotWriter.Add(new SpatialScheduleKey(cell, blob.scheduleBlock), entity);
    }
}
