using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Transforms;

// Scanning a whole faction per thinking unit cost 4.7 ms at 500 citizens (SocialAwarenessJob, all of it lookups).
[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial struct FactionSpatialIndexSystem : ISystem
{
    private ComponentTypeHandle<Dead> deadHandle;

    public void OnCreate(ref SystemState state)
    {
        state.EntityManager.CreateSingleton(new FactionSpatialIndex
        {
            entriesByFactionAndCell = new NativeParallelMultiHashMap<int, FactionSpatialEntry>(1024, Allocator.Persistent)
        });

        deadHandle = state.GetComponentTypeHandle<Dead>(true);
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
        deadHandle.Update(ref state);

        // Taking the singleton for writing waits for last frame's readers of the map. The rebuild itself is a job
        // (0.7 ms of main thread at 1,000 units before); a reader's GetSingleton waits for it if it is still running.
        RefRW<FactionSpatialIndex> index = SystemAPI.GetSingletonRW<FactionSpatialIndex>();
        state.Dependency = new ClearFactionSpatialIndexJob
        {
            entriesByFactionAndCell = index.ValueRW.entriesByFactionAndCell,
        }.Schedule(state.Dependency);
        state.Dependency = new RebuildFactionSpatialIndexJob
        {
            entriesByFactionAndCell = index.ValueRW.entriesByFactionAndCell,
            deadHandle = deadHandle,
        }.Schedule(state.Dependency);
    }
}

// Its own job: the rebuild's Execute never runs when no unit matches, and the map must still empty.
[BurstCompile]
public struct ClearFactionSpatialIndexJob : IJob
{
    public NativeParallelMultiHashMap<int, FactionSpatialEntry> entriesByFactionAndCell;

    public void Execute()
    {
        entriesByFactionAndCell.Clear();
    }
}

// Single-threaded: one map, filled in entity order so readers see the same order every frame.
[BurstCompile]
[WithNone(typeof(AbstractSimulation))]
public partial struct RebuildFactionSpatialIndexJob : IJobEntity, IJobEntityChunkBeginEnd
{
    public NativeParallelMultiHashMap<int, FactionSpatialEntry> entriesByFactionAndCell;
    [ReadOnly] public ComponentTypeHandle<Dead> deadHandle;
    private bool chunkHasDead;
    private ArchetypeChunk currentChunk;

    public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
    {
        chunkHasDead = chunk.Has(ref deadHandle);
        currentChunk = chunk;
        return true;
    }

    public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
    {
    }

    // Dead is read from the chunk: the per-entity lookup was two random chunk lookups a unit.
    public void Execute(Entity entity, [EntityIndexInChunk] int entityIndexInChunk, in Faction faction, in LocalTransform transform)
    {
        if (chunkHasDead && currentChunk.IsComponentEnabled(ref deadHandle, entityIndexInChunk))
            return;

        byte factionKey = (byte)faction.factionType;
        FactionSpatialEntry entry = new FactionSpatialEntry
        {
            entity = entity,
            position = transform.Position,
            cell = FactionSpatialIndexMath.CellOf(transform.Position),
            faction = factionKey,
        };
        entriesByFactionAndCell.Add(FactionSpatialIndexMath.KeyOf(factionKey, entry.cell), entry);
    }
}
