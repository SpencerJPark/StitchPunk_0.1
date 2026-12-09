using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// While the player holds aim: writes AimDirection from the look input, turns the player to face it (a throw uses
// Forward()), and shows the aim indicator child by scaling it.
[BurstCompile]
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
public partial struct PlayerAimSystem : ISystem
{
    // Touching LocalTransform on the main thread stops the frame for every job that reads or writes it, so a
    // frame with no aim and no change to the indicator must not touch it. One player, so one remembered state.
    private Entity aimIndicatorLastWritten;
    private bool aimIndicatorLastShown;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        foreach ((RefRW<AimDirection> aimDirection, RefRO<AimIndicatorRef> indicatorRef,
                     EnabledRefRO<AimPlayerInput> aimPlayerInputEnabled, RefRO<LookPlayerInput> lookInput,
                     EnabledRefRO<LookPlayerInput> lookPlayerInputEnabled, Entity playerEntity) in
                 SystemAPI.Query<
                         RefRW<AimDirection>,
                         RefRO<AimIndicatorRef>,
                         EnabledRefRO<AimPlayerInput>,
                         RefRO<LookPlayerInput>,
                         EnabledRefRO<LookPlayerInput>>()
                     .WithAll<Player, LocalTransform>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                     .WithEntityAccess())
        {
            bool isAiming = aimPlayerInputEnabled.ValueRO;

            Entity indicatorEntity = indicatorRef.ValueRO.visualEntity;
            bool indicatorNeedsWrite = indicatorEntity != aimIndicatorLastWritten || isAiming != aimIndicatorLastShown;
            if (indicatorNeedsWrite)
            {
                if (indicatorEntity != Entity.Null && SystemAPI.HasComponent<LocalTransform>(indicatorEntity))
                    SystemAPI.GetComponentRW<LocalTransform>(indicatorEntity).ValueRW.Scale = isAiming ? 1f : 0f;
                aimIndicatorLastWritten = indicatorEntity;
                aimIndicatorLastShown = isAiming;
            }

            if (!isAiming)
                continue;

            // PlayerRollStartSystem cancels aim on roll start; this keeps a held aim from turning the roll.
            if (SystemAPI.HasComponent<PlayerRoll>(playerEntity) && SystemAPI.IsComponentEnabled<PlayerRoll>(playerEntity))
                continue;

            if (lookPlayerInputEnabled.ValueRO)
            {
                float2 look = lookInput.ValueRO.lookInput;
                if (math.lengthsq(look) > 0.01f)
                    aimDirection.ValueRW.direction = math.normalize(new float3(look.x, 0f, look.y));
            }

            float3 facingDirection = aimDirection.ValueRO.direction;
            if (math.lengthsq(facingDirection) > 0.001f)
                SystemAPI.GetComponentRW<LocalTransform>(playerEntity).ValueRW.Rotation =
                    quaternion.LookRotationSafe(facingDirection, math.up());
        }
    }
}
