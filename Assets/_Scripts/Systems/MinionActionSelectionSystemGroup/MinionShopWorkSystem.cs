using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Keeps the zombie left in charge of the player's shop behind its counter (Shops_System.md SH-5). PlayerShopSystem gives it the job;
// any other order, or dying, ends it. The counter is looked up by spot id, so the job survives a load.
[BurstCompile]
[UpdateInGroup(typeof(MinionActionSelectionSystemGroup))]
[UpdateAfter(typeof(MinionCaravanLoadSystem))]
public partial struct MinionShopWorkSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<ShopMinder>();
        state.RequireForUpdate<BrainLibrary>();
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeHashMap<int, float3> minderPositionBySpotId = new NativeHashMap<int, float3>(8, state.WorldUpdateAllocator);
        state.Dependency = new GatherMinderPositionsJob { minderPositionBySpotId = minderPositionBySpotId }.Schedule(state.Dependency);
        state.Dependency = new MindShopJob
        {
            minderPositionBySpotId = minderPositionBySpotId,
            aiConfig = SystemAPI.GetSingleton<BrainLibrary>().blob,
            elapsedTime = SystemAPI.Time.ElapsedTime,
            commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged),
        }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct GatherMinderPositionsJob : IJobEntity
    {
        public NativeHashMap<int, float3> minderPositionBySpotId;

        public void Execute(in ShopCounter counter, in LocalTransform counterTransform)
        {
            if (counter.owner == ShopOwner.Player) minderPositionBySpotId[counter.spotId] = ShopRules.MinderPosition(in counterTransform);
        }
    }

    [BurstCompile]
    [WithPresent(typeof(Dead))]
    private partial struct MindShopJob : IJobEntity
    {
        [ReadOnly] public NativeHashMap<int, float3> minderPositionBySpotId;
        [ReadOnly] public BlobAssetReference<BrainLibraryBlob> aiConfig;
        public double elapsedTime;
        public EntityCommandBuffer commandBuffer;

        public void Execute(
            Entity minderEntity, in ShopMinder shopMinder, ref MinionGatherOrder gatherOrder, EnabledRefRO<Dead> deadEnabled,
            in LocalTransform transform, in UnitData unitData, ref DynamicBuffer<UtilityActions> actions)
        {
            bool isStillInCharge = !deadEnabled.ValueRO && gatherOrder.phase == GatherPhase.MindingShop;
            if (!isStillInCharge || !minderPositionBySpotId.TryGetValue(shopMinder.counterSpotId, out float3 minderPosition))
            {
                if (gatherOrder.phase == GatherPhase.MindingShop) gatherOrder.phase = GatherPhase.None;
                commandBuffer.RemoveComponent<ShopMinder>(minderEntity);
                return;
            }
            if (math.distance(transform.Position.xz, minderPosition.xz) > ConstGameData.Shops.MINDER_HAS_ARRIVED_WITHIN_METRES)
                GatherMoveOrder.Issue(ref gatherOrder, ref actions, ref aiConfig.Value, unitData.unitType, elapsedTime, minderPosition);
        }
    }
}
