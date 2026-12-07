using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

// Scanning a whole faction per thinking unit cost 4.7 ms at 500 citizens (SocialAwarenessJob, all of it lookups).
[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial struct FactionSpatialIndexSystem : ISystem
{
    private ComponentLookup<Dead> deadLookup;

    public void OnCreate(ref SystemState state)
    {
        state.EntityManager.CreateSingleton(new FactionSpatialIndex
        {
            entriesByFactionAndCell = new NativeParallelMultiHashMap<int, FactionSpatialEntry>(1024, Allocator.Persistent)
        });

        deadLookup = state.GetComponentLookup<Dead>(true);
        state.RequireForUpdate<Faction>();
    }

    public void OnDestroy(ref SystemState state)
    {
        if (SystemAPI.TryGetSingleton(out FactionSpatialIndex index) && index.entriesByFactionAndCell.IsCreated)
            index.entriesByFactionAndCell.Dispose();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        deadLookup.Update(ref state);

        // Taking the singleton for writing waits for last frame's readers of the map.
        RefRW<FactionSpatialIndex> index = SystemAPI.GetSingletonRW<FactionSpatialIndex>();
        NativeParallelMultiHashMap<int, FactionSpatialEntry> entriesByFactionAndCell = index.ValueRW.entriesByFactionAndCell;
        entriesByFactionAndCell.Clear();

        foreach ((RefRO<Faction> faction, RefRO<LocalTransform> transform, Entity entity) in
            SystemAPI.Query<RefRO<Faction>, RefRO<LocalTransform>>().WithNone<AbstractSimulation>().WithEntityAccess())
        {
            if (EntityUtils.IsDead(in deadLookup, entity))
                continue;

            byte factionKey = (byte)faction.ValueRO.factionType;
            FactionSpatialEntry entry = new FactionSpatialEntry
            {
                entity = entity,
                position = transform.ValueRO.Position,
                cell = FactionSpatialIndexMath.CellOf(transform.ValueRO.Position),
                faction = factionKey,
            };
            entriesByFactionAndCell.Add(FactionSpatialIndexMath.KeyOf(factionKey, entry.cell), entry);
        }

        index.ValueRW.entriesByFactionAndCell = entriesByFactionAndCell;
    }
}
