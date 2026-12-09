using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Settles what every door does this frame from its zones and any script override, then swings it (CV-D20).
// A door with clips (DoorAnimationKeys) is left to its actor's Open/Close/Slam clips (VehicleAnimationSystem).
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[UpdateAfter(typeof(CaravanExitSequenceSystem))]
public partial struct DoorSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Door>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        AdvanceDoorsJob advanceDoorsJob = new AdvanceDoorsJob { deltaTime = SystemAPI.Time.DeltaTime };
        state.Dependency = advanceDoorsJob.ScheduleParallel(state.Dependency);

        SwingDoorsJob swingDoorsJob = new SwingDoorsJob();
        state.Dependency = swingDoorsJob.ScheduleParallel(state.Dependency);
    }

    [BurstCompile]
    private partial struct AdvanceDoorsJob : IJobEntity
    {
        public float deltaTime;

        private void Execute(ref Door door)
        {
            DoorControl.ApplyRequests(ref door);
            DoorControl.Advance(ref door, deltaTime);
        }
    }

    [BurstCompile]
    [WithNone(typeof(DoorAnimationKeys))]
    private partial struct SwingDoorsJob : IJobEntity
    {
        private void Execute(ref LocalTransform doorTransform, in Door door, in DoorHinge doorHinge)
        {
            quaternion swing = quaternion.AxisAngle(math.up(), math.radians(door.angleDegrees));
            doorTransform.Rotation = math.mul(swing, doorHinge.restRotation);
        }
    }
}
