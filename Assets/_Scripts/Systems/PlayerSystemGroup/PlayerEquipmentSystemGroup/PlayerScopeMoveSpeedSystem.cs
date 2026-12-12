using Unity.Entities;
using DotsMovementToolkit;

// Scoped rifle slows the player. Multiplies the current speed on start and divides it back on end, so it composes with the bandage slow in either order.
[UpdateInGroup(typeof(PlayerEquipmentSystemGroup))]
public partial struct PlayerScopeMoveSpeedSystem : ISystem
{
    private bool _scopeSlowApplied;
    private float _appliedMultiplier;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<PlayerCombatSettings>();
    }

    public void OnUpdate(ref SystemState state)
    {
        foreach ((RefRO<PlayerCombatSettings> combatSettings,
                  RefRO<PlayerArsenal> playerArsenal,
                  Entity playerEntity) in
            SystemAPI.Query<RefRO<PlayerCombatSettings>, RefRO<PlayerArsenal>>()
                .WithAll<Player>()
                .WithEntityAccess())
        {
            bool scopeWanted = SystemAPI.IsComponentEnabled<ScopePlayerInput>(playerEntity)
                && playerArsenal.ValueRO.equippedGun == ItemType.Rifle
                && !SystemAPI.IsComponentEnabled<PlayerDeath>(playerEntity);

            if (scopeWanted == _scopeSlowApplied) continue;

            if (scopeWanted)
            {
                float multiplier = combatSettings.ValueRO.scopedMoveSpeedMultiplier;
                if (multiplier <= 0f) continue;
                _appliedMultiplier = multiplier;
                ScaleCurrentOrRestoreMoveSpeed(ref state, playerEntity, multiplier);
                _scopeSlowApplied = true;
            }
            else
            {
                ScaleCurrentOrRestoreMoveSpeed(ref state, playerEntity, 1f / _appliedMultiplier);
                _scopeSlowApplied = false;
            }
        }
    }

    // A roll or lunge owns Movement.moveSpeed while it runs and writes restoreMoveSpeed back when it ends, so the scale goes on the restore value.
    private void ScaleCurrentOrRestoreMoveSpeed(ref SystemState state, Entity playerEntity, float factor)
    {
        bool scaledARestoreOwner = false;

        if (SystemAPI.IsComponentEnabled<PlayerRoll>(playerEntity))
        {
            SystemAPI.GetComponentRW<PlayerRoll>(playerEntity).ValueRW.restoreMoveSpeed *= factor;
            scaledARestoreOwner = true;
        }
        if (SystemAPI.IsComponentEnabled<PlayerLunge>(playerEntity))
        {
            SystemAPI.GetComponentRW<PlayerLunge>(playerEntity).ValueRW.restoreMoveSpeed *= factor;
            scaledARestoreOwner = true;
        }

        if (scaledARestoreOwner) return;
        SystemAPI.GetComponentRW<Movement>(playerEntity).ValueRW.moveSpeed *= factor;
    }
}
