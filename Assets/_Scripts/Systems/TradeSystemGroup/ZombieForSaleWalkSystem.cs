using DotsMovementToolkit;
using Unity.Burst;
using Unity.Entities;

// Sends a zombie put up for sale to its place beside the counter, a beat later for the same reason as DeliveredUnitWalkSystem. One that
// is killed there is stock no longer.
[BurstCompile]
[UpdateInGroup(typeof(TradeSystemGroup))]
public partial struct ZombieForSaleWalkSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<ZombieForSale>();
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new WalkToSalePlaceJob
        {
            deltaTime = SystemAPI.Time.DeltaTime,
            commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged),
        }.Schedule(state.Dependency);
    }

    [BurstCompile]
    [WithPresent(typeof(PathRequest), typeof(Dead))]
    private partial struct WalkToSalePlaceJob : IJobEntity
    {
        public float deltaTime;
        public EntityCommandBuffer commandBuffer;

        public void Execute(
            Entity zombieEntity, ref ZombieForSale zombie, ref PathRequest pathRequest, EnabledRefRW<PathRequest> pathRequestEnabled, EnabledRefRO<Dead> deadEnabled)
        {
            if (deadEnabled.ValueRO)
            {
                commandBuffer.RemoveComponent<ZombieForSale>(zombieEntity);
                commandBuffer.RemoveComponent<PinnedActive>(zombieEntity);
                return;
            }
            zombie.secondsSincePutUp += deltaTime;
            if (zombie.walkOrdered || zombie.secondsSincePutUp < ConstGameData.Population.DELIVERED_WALK_ORDER_DELAY_SECONDS) return;
            MovementAPI.BeginPathRequest(ref pathRequest, pathRequestEnabled, zombie.standPoint, ConstGameData.Shops.SALE_WALK_STOPPING_METRES);
            zombie.walkOrdered = true;
        }
    }
}
