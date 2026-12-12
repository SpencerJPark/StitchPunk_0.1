using DotsMovementToolkit;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Drives the short attack lunge. Same trick as PlayerRollMoveSystem: write a per-frame moveSpeed and a far
// targetPosition after PlayerMoveSystem, and let the toolkit's UnitMoverSystem do the moving so walls still slide.
[BurstCompile]
[UpdateInGroup(typeof(MovementFollowerSystemGroup))]
[UpdateAfter(typeof(PlayerMoveSystem))]
public partial struct PlayerLungeMoveSystem : ISystem
{
    // Far enough that UnitMoverSystem never "arrives" mid-lunge; the per-frame speed caps the step.
    private const float LUNGE_TARGET_LOOKAHEAD = 50f;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        if (deltaTime <= 0f) return;

        foreach ((RefRW<PlayerLunge> playerLunge, EnabledRefRW<PlayerLunge> playerLungeEnabled,
                     EnabledRefRO<PlayerRoll> playerRollEnabled, RefRW<Movement> movement,
                     RefRO<LocalTransform> playerTransform) in
                 SystemAPI.Query<
                         RefRW<PlayerLunge>,
                         EnabledRefRW<PlayerLunge>,
                         EnabledRefRO<PlayerRoll>,
                         RefRW<Movement>,
                         RefRO<LocalTransform>>()
                     .WithAll<Player>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            if (!playerLungeEnabled.ValueRO) continue;

            // The roll owns moveSpeed now; restoring here would fight it.
            if (playerRollEnabled.ValueRO)
            {
                playerLungeEnabled.ValueRW = false;
                continue;
            }

            float duration = math.max(playerLunge.ValueRO.duration, 0.0001f);

            // End a frame after the last step: that step's speed has to survive until UnitMoverSystem runs.
            if (playerLunge.ValueRO.elapsed >= duration)
            {
                movement.ValueRW.moveSpeed = playerLunge.ValueRO.restoreMoveSpeed;
                playerLungeEnabled.ValueRW = false;
                continue;
            }

            float previousFraction = math.saturate(playerLunge.ValueRO.elapsed / duration);
            playerLunge.ValueRW.elapsed += deltaTime;
            float currentFraction = math.saturate(playerLunge.ValueRO.elapsed / duration);

            // Fractions are clamped, so the summed steps never exceed distance.
            float distanceThisFrame = playerLunge.ValueRO.distance * (currentFraction - previousFraction);
            float3 planarDirection = new float3(playerLunge.ValueRO.direction.x, 0f, playerLunge.ValueRO.direction.z);

            movement.ValueRW.moveSpeed = distanceThisFrame / deltaTime;
            movement.ValueRW.isRunning = false;
            movement.ValueRW.targetPosition = playerTransform.ValueRO.Position
                + planarDirection * LUNGE_TARGET_LOOKAHEAD;
        }
    }
}
