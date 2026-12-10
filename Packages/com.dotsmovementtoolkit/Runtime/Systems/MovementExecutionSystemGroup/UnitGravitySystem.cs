using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace DotsMovementToolkit
{
[BurstCompile]
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
[UpdateAfter(typeof(UnitMoverSystem))] // move first, then stick to ground
public partial struct UnitGravitySystem : ISystem
{
    private uint updateCount;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<PhysicsWorldSingleton>();
        state.RequireForUpdate<NavGridSettings>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        PhysicsWorldSingleton physicsWorldSingleton = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
        CollisionWorld collisionWorld = physicsWorldSingleton.CollisionWorld;

        float deltaTime = SystemAPI.Time.DeltaTime;

        CollisionFilter filter = new CollisionFilter
        {
            BelongsTo    = ~0u,
            CollidesWith = SystemAPI.GetSingleton<NavGridSettings>().groundLayerMask,
            GroupIndex   = 0,
        };

        UnitGravityJob job = new UnitGravityJob
        {
            deltaTime       = deltaTime,
            collisionWorld  = collisionWorld,
            collisionFilter = filter,
            maxCheckDist    = 3f,
            updateCount     = updateCount++
        };

        job.ScheduleParallel();
    }
}

[BurstCompile]
[WithNone(typeof(Parent))]  // only roots, not visual children
public partial struct UnitGravityJob : IJobEntity
{
    public float deltaTime;

    [ReadOnly] public CollisionWorld collisionWorld;
    [ReadOnly] public CollisionFilter collisionFilter;

    public float maxCheckDist;
    public uint updateCount;

    // A unit standing where it last touched ground only re-probes this often (staggered by entity), in case the ground under it went away.
    private const uint UpdatesBetweenProbesWhileStandingStill = 8;
    private const float MetresWalkedBeforeProbingAnyway = 1f;
    // A hit steeper than this is a wall face, not ground to follow.
    private const float FlattestNormalHeightStillGround = 0.45f;

    public void Execute(
        Entity entity,
        ref LocalTransform transform,
        ref Gravity gravity)
    {
        float3 position = transform.Position;
        // The ground ray was 2 ms a frame for 500 units, most of it spent on units that had not moved.
        bool standingWhereLastGrounded = gravity.isGrounded && gravity.hasLastGroundedPosition
            && math.all(position == gravity.lastGroundedPosition);
        if (standingWhereLastGrounded && (updateCount + (uint)entity.Index) % UpdatesBetweenProbesWhileStandingStill != 0)
            return;
        // Between probes a walking unit follows the slope it last stood on; the next probe snaps it to the ground.
        if (gravity.isGrounded && gravity.groundProbeEveryNthUpdate > 1
            && (updateCount + (uint)entity.Index) % gravity.groundProbeEveryNthUpdate != 0)
        {
            if (!gravity.hasLastGroundedPosition)
                return;
            float2 movedSinceLastProbe = position.xz - gravity.lastGroundedPosition.xz;
            // Further than this since the last probe is a teleport or a recycle, not a walk: probe now.
            if (math.lengthsq(movedSinceLastProbe) <= MetresWalkedBeforeProbingAnyway * MetresWalkedBeforeProbingAnyway)
            {
                float2 groundRisePerMetre = new float2(gravity.groundRisePerMetreAlongXInSixtyFourths, gravity.groundRisePerMetreAlongZInSixtyFourths) / 64f;
                position.y = gravity.lastGroundedPosition.y + math.dot(groundRisePerMetre, movedSinceLastProbe);
                transform.Position = position;
                return;
            }
        }

        float3 up       = new float3(0f, 1f, 0f);

        RaycastInput input = new RaycastInput
        {
            Start  = position + up * GravityStep.PROBE_HEIGHT,
            End    = position - up * GravityStep.SweepDistance(gravity.verticalVelocity, gravity.fallSpeed, deltaTime, maxCheckDist),
            Filter = collisionFilter
        };

        bool hasGround = collisionWorld.CastRay(input, out RaycastHit hit);
        float groundY = 0f;
        if (hasGround)
        {
            float3 hitPoint = math.lerp(input.Start, input.End, hit.Fraction);
            groundY = hitPoint.y + gravity.groundOffset;
        }

        GravityStepResult result = GravityStep.Resolve(position.y, gravity.verticalVelocity, gravity.fallSpeed, deltaTime, hasGround, groundY);

        position.y               = result.positionY;
        gravity.verticalVelocity = result.verticalVelocity;
        gravity.isGrounded       = result.isGrounded;
        transform.Position       = position;

        if (result.isGrounded)
        {
            gravity.lastGroundedPosition    = transform.Position;
            gravity.hasLastGroundedPosition = true;
            float2 groundRisePerMetreInSixtyFourths = float2.zero;
            if (hasGround && hit.SurfaceNormal.y >= FlattestNormalHeightStillGround)
                groundRisePerMetreInSixtyFourths = math.clamp(-hit.SurfaceNormal.xz / hit.SurfaceNormal.y * 64f, -127f, 127f);
            gravity.groundRisePerMetreAlongXInSixtyFourths = (sbyte)math.round(groundRisePerMetreInSixtyFourths.x);
            gravity.groundRisePerMetreAlongZInSixtyFourths = (sbyte)math.round(groundRisePerMetreInSixtyFourths.y);
        }
        else if (!hasGround && gravity.hasLastGroundedPosition
                 && transform.Position.y < gravity.lastGroundedPosition.y - GravityStep.RECOVERY_FALL_DISTANCE)
        {
            // Last-resort net: a unit that fell through the world comes back instead of falling forever.
            transform.Position       = gravity.lastGroundedPosition;
            gravity.verticalVelocity = 0f;
        }
    }
}
}