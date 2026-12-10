using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

// An NPC caravan is placed in the persistent subscene without knowing how high the ground is there. Once its tile's
// height field is loaded this drops it onto the ground, once. A moving wagon is grounded by CaravanDriveSystem.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup))]
[UpdateBefore(typeof(CaravanItinerarySystem))]
public partial struct CaravanGroundingSystem : ISystem
{
    private EntityQuery loadedTileHeightFieldQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        loadedTileHeightFieldQuery = SystemAPI.QueryBuilder().WithAll<TerrainTileHeightField>().Build();
        state.RequireForUpdate<TravellingCaravan>();
        state.RequireForUpdate<TerrainTileHeightField>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        new CaravanGroundingJob
        {
            loadedTileHeightFields = loadedTileHeightFieldQuery.ToComponentDataArray<TerrainTileHeightField>(state.WorldUpdateAllocator),
        }.Schedule();
    }
}

[BurstCompile]
public partial struct CaravanGroundingJob : IJobEntity
{
    [ReadOnly] public NativeArray<TerrainTileHeightField> loadedTileHeightFields;

    private void Execute(ref LocalTransform caravanTransform, ref TravellingCaravan travellingCaravan)
    {
        if (!travellingCaravan.needsGrounding || travellingCaravan.isOnUnloadedTile) return;
        if (!TerrainHeightSampler.TrySampleGroundHeight(in loadedTileHeightFields, caravanTransform.Position, out float groundHeight)) return;
        caravanTransform.Position.y = groundHeight;
        travellingCaravan.needsGrounding = false;
    }
}
