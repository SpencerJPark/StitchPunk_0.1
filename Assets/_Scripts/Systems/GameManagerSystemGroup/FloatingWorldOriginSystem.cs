using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial struct FloatingWorldOriginSystem : ISystem
{
    private double nextCheckTime;


    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        nextCheckTime = 0;
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        double time = SystemAPI.Time.ElapsedTime;
        if (time < nextCheckTime)
        {
            return;
        }

        nextCheckTime = time + ConstGameData.World.FLOATING_ORIGIN_CHECK_INTERVAL_SECONDS;

        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();

        LocalTransform playerTransform = SystemAPI.GetComponent<LocalTransform>(playerEntity);
        float3 playerPosition = playerTransform.Position;

        float distanceSquared = math.lengthsq(playerPosition);
        float maxDistanceSquared = ConstGameData.World.FLOATING_ORIGIN_MAX_DISTANCE_METRES * ConstGameData.World.FLOATING_ORIGIN_MAX_DISTANCE_METRES;

        if (distanceSquared < maxDistanceSquared)
        {
            return;
        }

        float3 offset = -playerPosition;

        ShiftWorldJob shiftJob = new ShiftWorldJob
        {
            offset = offset
        };

        state.Dependency = shiftJob.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
public partial struct ShiftWorldJob : IJobEntity
{
    public float3 offset;

    public void Execute(ref LocalTransform transform)
    {
        transform.Position += offset;
    }
}
