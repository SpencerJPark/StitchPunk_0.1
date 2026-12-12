using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Every frame on foot: AimDirection follows the cursor point, else the right stick, else the move input. In aim mode
// (a gun is out, or the held item is a throwable rock) the player turns to face it and the indicator child shows.
[BurstCompile]
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
public partial struct PlayerAimSystem : ISystem
{
    private const float MinimumAimInputLengthSquared = 0.01f;
    private const float MinimumCursorDistanceSquared = 0.01f;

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
                     RefRO<LocalTransform> playerTransform, Entity playerEntity) in
                 SystemAPI.Query<RefRW<AimDirection>, RefRO<AimIndicatorRef>, RefRO<LocalTransform>>()
                     .WithAll<Player>()
                     .WithEntityAccess())
        {
            bool isRolling = SystemAPI.HasComponent<PlayerRoll>(playerEntity) &&
                             SystemAPI.IsComponentEnabled<PlayerRoll>(playerEntity);

            if (!isRolling)
                UpdateAimDirection(ref state, playerEntity, playerTransform.ValueRO.Position, ref aimDirection.ValueRW);

            bool isAimMode = IsAimMode(ref state, playerEntity);

            Entity indicatorEntity = indicatorRef.ValueRO.visualEntity;
            bool indicatorNeedsWrite = indicatorEntity != aimIndicatorLastWritten || isAimMode != aimIndicatorLastShown;
            if (indicatorNeedsWrite)
            {
                if (indicatorEntity != Entity.Null && SystemAPI.HasComponent<LocalTransform>(indicatorEntity))
                    SystemAPI.GetComponentRW<LocalTransform>(indicatorEntity).ValueRW.Scale = isAimMode ? 1f : 0f;
                aimIndicatorLastWritten = indicatorEntity;
                aimIndicatorLastShown = isAimMode;
            }

            if (!isAimMode || isRolling)
                continue;

            float3 facingDirection = aimDirection.ValueRO.direction;
            if (math.lengthsq(facingDirection) > 0.001f)
                SystemAPI.GetComponentRW<LocalTransform>(playerEntity).ValueRW.Rotation =
                    quaternion.LookRotationSafe(facingDirection, math.up());
        }
    }

    private void UpdateAimDirection(ref SystemState state, Entity playerEntity, float3 playerPosition,
        ref AimDirection aimDirection)
    {
        if (SystemAPI.HasComponent<PlayerAimPoint>(playerEntity))
        {
            PlayerAimPoint aimPoint = SystemAPI.GetComponent<PlayerAimPoint>(playerEntity);
            if (aimPoint.hasCursorPoint)
            {
                float3 toCursor = aimPoint.worldPoint - playerPosition;
                toCursor.y = 0f;
                if (math.lengthsq(toCursor) > MinimumCursorDistanceSquared)
                {
                    aimDirection.direction = math.normalize(toCursor);
                    return;
                }
            }
        }

        if (SystemAPI.HasComponent<LookPlayerInput>(playerEntity) &&
            SystemAPI.IsComponentEnabled<LookPlayerInput>(playerEntity))
        {
            float2 look = SystemAPI.GetComponent<LookPlayerInput>(playerEntity).lookInput;
            if (math.lengthsq(look) > MinimumAimInputLengthSquared)
            {
                aimDirection.direction = math.normalize(new float3(look.x, 0f, look.y));
                return;
            }
        }

        if (SystemAPI.HasComponent<MovePlayerInput>(playerEntity) &&
            SystemAPI.IsComponentEnabled<MovePlayerInput>(playerEntity))
        {
            float2 move = SystemAPI.GetComponent<MovePlayerInput>(playerEntity).moveInput;
            if (math.lengthsq(move) > MinimumAimInputLengthSquared)
                aimDirection.direction = math.normalize(new float3(move.x, 0f, move.y));
        }
    }

    private bool IsAimMode(ref SystemState state, Entity playerEntity)
    {
        if (SystemAPI.HasComponent<PlayerArsenal>(playerEntity) &&
            SystemAPI.GetComponent<PlayerArsenal>(playerEntity).equippedGun != ItemType.None)
            return true;

        if (!SystemAPI.HasComponent<UnitEquip>(playerEntity) || !SystemAPI.TryGetSingleton(out ItemLibrary itemLibrary))
            return false;

        Entity heldItemEntity = SystemAPI.GetComponent<UnitEquip>(playerEntity).equipItemEntity;
        if (heldItemEntity == Entity.Null || !SystemAPI.HasComponent<Item>(heldItemEntity))
            return false;

        ItemType heldItemType = SystemAPI.GetComponent<Item>(heldItemEntity).itemType;
        return itemLibrary.library.Value.items[(int)heldItemType].rangedKind == RangedKind.Throw;
    }
}
