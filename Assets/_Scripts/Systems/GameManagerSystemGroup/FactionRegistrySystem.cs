using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

// to be deleted

/// <summary>
/// Rebuilds the FactionRegistry singleton every frame.
/// Mirrors SpatialHashSystem but for body entities keyed by FactionType.
///
/// Runs in UtilityAwarenessSystemGroup so the registry is ready before
/// AIScoringSystemGroup and AIExecutionSystemGroup run their targeting queries.
///
/// Only alive entities (Dead disabled or no Dead component) are indexed.
/// </summary>
[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial struct FactionRegistrySystem : ISystem
{
    private ComponentTypeHandle<Dead> deadHandle;

    public void OnCreate(ref SystemState state)
    {
        state.EntityManager.CreateSingleton(new FactionRegistry
        {
            entities = new NativeParallelMultiHashMap<byte, Entity>(256, Allocator.Persistent)
        });

        deadHandle = state.GetComponentTypeHandle<Dead>(true);

        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<Faction>();
    }

    public void OnDestroy(ref SystemState state)
    {
        if (SystemAPI.TryGetSingleton<FactionRegistry>(out FactionRegistry registry))
        {
            if (registry.entities.IsCreated)
                registry.entities.Dispose();
        }
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        deadHandle.Update(ref state);

        // Rebuilt in a job (0.6 ms of main thread at 1,000 units before); a reader's GetSingleton waits for it if needed.
        RefRW<FactionRegistry> registry = SystemAPI.GetSingletonRW<FactionRegistry>();
        state.Dependency = new ClearFactionRegistryJob { entities = registry.ValueRW.entities }.Schedule(state.Dependency);
        state.Dependency = new RebuildFactionRegistryJob
        {
            entities = registry.ValueRW.entities,
            deadHandle = deadHandle,
        }.Schedule(state.Dependency);
    }
}

// Its own job: the rebuild's Execute never runs when no unit matches, and the map must still empty.
[BurstCompile]
public struct ClearFactionRegistryJob : IJob
{
    public NativeParallelMultiHashMap<byte, Entity> entities;

    public void Execute()
    {
        entities.Clear();
    }
}

// Single-threaded: one map, filled in entity order.
[BurstCompile]
[WithNone(typeof(AbstractSimulation))]
public partial struct RebuildFactionRegistryJob : IJobEntity, IJobEntityChunkBeginEnd
{
    public NativeParallelMultiHashMap<byte, Entity> entities;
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
    public void Execute(Entity entity, [EntityIndexInChunk] int entityIndexInChunk, in Faction faction)
    {
        if (chunkHasDead && currentChunk.IsComponentEnabled(ref deadHandle, entityIndexInChunk))
            return;

        entities.Add((byte)faction.factionType, entity);
    }
}
