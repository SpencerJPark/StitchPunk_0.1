using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Holds a mounted player on the workstation's mount point. Inside the caravan that point is on the floor, which is not
// ground to UnitGravitySystem (the caravan collider is on the Objects layer), so without this the player drops through.
[BurstCompile]
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
[UpdateAfter(typeof(UnitGravitySystem))]
[UpdateAfter(typeof(PlayerBodyBlockSystem))]
public partial struct WorkstationMountPinSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WorkstationMounted>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // A job chained behind the mover, gravity and body-block jobs instead of a main-thread wait for all three.
        state.Dependency = new WorkstationMountPinJob
        {
            workstationLookup = SystemAPI.GetComponentLookup<Workstation>(true),
            localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(false),
            movementLookup = SystemAPI.GetComponentLookup<Movement>(false),
            gravityLookup = SystemAPI.GetComponentLookup<Gravity>(false),
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(Player), typeof(LocalTransform))]
public partial struct WorkstationMountPinJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<Workstation> workstationLookup;
    // One lookup reads the workstation's pose and writes the player's, so LocalTransform is not also a job parameter.
    public ComponentLookup<LocalTransform> localTransformLookup;
    public ComponentLookup<Movement> movementLookup;
    public ComponentLookup<Gravity> gravityLookup;

    public void Execute(Entity playerEntity, in WorkstationMounted workstationMounted)
    {
        Entity workstationEntity = workstationMounted.workstation;
        if (!workstationLookup.HasComponent(workstationEntity) || !localTransformLookup.HasComponent(workstationEntity))
            return;

        LocalTransform workstationTransform = localTransformLookup[workstationEntity];
        float3 mountPosition = workstationTransform.Position
            + math.rotate(workstationTransform.Rotation, workstationLookup[workstationEntity].mountLocalOffset);
        localTransformLookup.GetRefRW(playerEntity).ValueRW.Position = mountPosition;

        if (movementLookup.HasComponent(playerEntity))
            movementLookup.GetRefRW(playerEntity).ValueRW.targetPosition = mountPosition;
        if (gravityLookup.HasComponent(playerEntity))
            gravityLookup.GetRefRW(playerEntity).ValueRW.verticalVelocity = 0f;
    }
}
