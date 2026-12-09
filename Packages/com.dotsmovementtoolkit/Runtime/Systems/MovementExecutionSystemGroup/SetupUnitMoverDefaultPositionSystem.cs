using Unity.Burst;
using Unity.Entities;
using Unity.Transforms;

namespace DotsMovementToolkit
{
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
partial struct SetupUnitMoverDefaultPositionSystem : ISystem {

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state) {
        EntityCommandBuffer endOfSimulationCommands =
            SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);

        // A job, not a main-thread loop: touching Movement here would stop the frame for every running path and move job.
        state.Dependency = new SetupUnitMoverDefaultPositionJob
        {
            endOfSimulationCommands = endOfSimulationCommands,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(SetupUnitMoverDefaultPosition))]
partial struct SetupUnitMoverDefaultPositionJob : IJobEntity
{
    public EntityCommandBuffer endOfSimulationCommands;

    public void Execute(Entity unitEntity, in LocalTransform localTransform, ref Movement unitMover)
    {
        unitMover.targetPosition = localTransform.Position;
        endOfSimulationCommands.RemoveComponent<SetupUnitMoverDefaultPosition>(unitEntity);
    }
}
}
