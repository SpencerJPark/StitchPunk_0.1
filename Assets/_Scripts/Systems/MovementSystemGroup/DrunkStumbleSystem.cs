using DotsMovementToolkit;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(MovementSystemGroup))]
[UpdateAfter(typeof(MovementSteeringSystemGroup))]
[UpdateBefore(typeof(MovementExecutionSystemGroup))]
public partial struct DrunkStumbleSystem : ISystem
{
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        DrunkStumbleJob job = new DrunkStumbleJob
        {
            elapsedTime = (float)SystemAPI.Time.ElapsedTime
        };
        state.Dependency = job.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
public partial struct DrunkStumbleJob : IJobEntity
{

    public float elapsedTime;

    public void Execute(
        Entity entity,
        ref Intoxication intoxication,
        ref Movement movement,
        in LocalTransform localTransform)
    {
        // Undo last frame's wobble first, then apply the new one: a follower may not rewrite targetPosition every frame.
        movement.targetPosition -= intoxication.appliedWobble;
        intoxication.appliedWobble = float3.zero;

        if (intoxication.level <= ConstGameData.CrowdLife.TIPSY_INTOXICATION_THRESHOLD)
        {
            if (intoxication.baseMoveSpeed > 0f)
                movement.moveSpeed = intoxication.baseMoveSpeed;
            return;
        }

        if (intoxication.baseMoveSpeed > 0f)
            movement.moveSpeed = intoxication.baseMoveSpeed * (1f - ConstGameData.CrowdLife.DRUNK_SLOWDOWN_PER_LEVEL * intoxication.level);

        if (!movement.isMoving)
            return;

        float3 toTarget = movement.targetPosition - localTransform.Position;
        toTarget.y = 0f;
        if (math.length(toTarget) < 0.05f)
            return;

        float3 direction = math.normalize(toTarget);
        float3 perpendicular = new float3(-direction.z, 0f, direction.x);
        float phase = elapsedTime * math.PI * 2f * ConstGameData.CrowdLife.DRUNK_WOBBLE_HERTZ + entity.Index * 1.7f;
        float3 wobble = perpendicular * (math.sin(phase) * ConstGameData.CrowdLife.DRUNK_WOBBLE_AMPLITUDE_PER_LEVEL * intoxication.level);

        movement.targetPosition += wobble;
        intoxication.appliedWobble = wobble;
    }
}
