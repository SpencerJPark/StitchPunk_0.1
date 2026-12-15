using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Keyed by XZ cell; value is the corpse root's Y. A native container through a singleton bypasses
// ECS dependency tracking, so readers must register their JobHandle via AddJobHandleForReader.
public struct CorpseCells : IComponentData
{
    public NativeParallelMultiHashMap<int2, float> map;
}

// Rebuilt every frame from settled corpses (Sleeping or RagdollFrozen), so revive/despawn needs no bookkeeping.
// Position registry only. The toolkit ragdoll has no cross-actor collision, so corpses pass through
// each other; any stacking needs a future reader of this map (none exists yet).
// Main-thread rebuild is fine, settled corpses cap out in the low hundreds.
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial class CorpseCellSystem : SystemBase
{

    private NativeParallelMultiHashMap<int2, float> cells;
    private JobHandle                               readerHandle;

    // Readers of the CorpseCells map register their JobHandle here (ECB-owner pattern).
    public void AddJobHandleForReader(JobHandle readerDependency)
    {
        readerHandle = JobHandle.CombineDependencies(readerHandle, readerDependency);
    }

    protected override void OnCreate()
    {
        RequireForUpdate<GameSceneTag>();

        cells = new NativeParallelMultiHashMap<int2, float>(256, Allocator.Persistent);

        Entity singleton = EntityManager.CreateEntity();
        EntityManager.SetName(singleton, "CorpseCells");
        EntityManager.AddComponentData(singleton, new CorpseCells { map = cells });
    }

    protected override void OnUpdate()
    {
        // Last frame's readers must finish before the map is recycled.
        readerHandle.Complete();
        readerHandle = default;

        cells.Clear();

        foreach ((RefRO<LocalTransform> transform, RefRO<RagdollState> ragdollState, Entity corpseEntity) in
            SystemAPI.Query<RefRO<LocalTransform>, RefRO<RagdollState>>()
                .WithAll<RagdollActor>()
                .WithEntityAccess())
        {
            // A ragdoll frozen by the awake limit (A115) is settled too, and may never have slept.
            bool isFrozen = SystemAPI.HasComponent<RagdollFrozen>(corpseEntity) && SystemAPI.IsComponentEnabled<RagdollFrozen>(corpseEntity);
            if ((ragdollState.ValueRO.flags & RagdollStateFlags.Sleeping) == 0 && !isFrozen)
                continue;

            float3 position = transform.ValueRO.Position;
            int2 cell = new int2(
                (int)math.floor(position.x / ConstGameData.World.CORPSE_CELL_SIZE_METRES),
                (int)math.floor(position.z / ConstGameData.World.CORPSE_CELL_SIZE_METRES));
            cells.Add(cell, position.y);
        }
    }

    protected override void OnDestroy()
    {
        readerHandle.Complete();

        if (cells.IsCreated)
            cells.Dispose();
    }
}
