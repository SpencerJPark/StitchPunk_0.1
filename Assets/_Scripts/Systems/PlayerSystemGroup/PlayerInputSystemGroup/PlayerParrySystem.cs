using Unity.Burst;
using Unity.Entities;
using DotsMovementToolkit;

// Ticks PlayerParry and turns a parry press into one. The window (elapsed <= parryWindowSeconds) is read by the
// damage rules; the rest of the recovery is the cost of a miss. Starting a parry cancels the player's own swing.
[BurstCompile]
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
[UpdateBefore(typeof(PlayerRollStartSystem))]
public partial struct PlayerParrySystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // A scene without the narrative singleton behaves as "no cutscene".
        bool cutsceneActive = SystemAPI.TryGetSingletonEntity<NarrativeEventTag>(out Entity narrativeEntity)
            && SystemAPI.IsComponentEnabled<CutsceneActiveTag>(narrativeEntity);

        float deltaTime = SystemAPI.Time.DeltaTime;

        foreach ((RefRW<PlayerParry> playerParry, EnabledRefRW<PlayerParry> playerParryEnabled,
                     EnabledRefRW<OnParryPlayerInput> onParryPlayerInputEnabled,
                     RefRO<PlayerCombatSettings> combatSettings, Entity playerEntity) in
                 SystemAPI.Query<
                         RefRW<PlayerParry>,
                         EnabledRefRW<PlayerParry>,
                         EnabledRefRW<OnParryPlayerInput>,
                         RefRO<PlayerCombatSettings>>()
                     .WithAll<Player>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                     .WithEntityAccess())
        {
            if (playerParryEnabled.ValueRO)
            {
                playerParry.ValueRW.elapsed += deltaTime;
                if (playerParry.ValueRO.elapsed >= combatSettings.ValueRO.parryRecoverySeconds)
                    playerParryEnabled.ValueRW = false;
            }

            if (!onParryPlayerInputEnabled.ValueRO) continue;
            onParryPlayerInputEnabled.ValueRW = false;

            bool parryAllowed = !playerParryEnabled.ValueRO
                && !cutsceneActive
                && !SystemAPI.IsComponentEnabled<PlayerRoll>(playerEntity)
                && !SystemAPI.IsComponentEnabled<PlayerDeath>(playerEntity)
                && SystemAPI.GetComponent<PlayerActionMap>(playerEntity).activeActionMap == ActionMaps.Player;
            if (!parryAllowed) continue;

            playerParry.ValueRW = new PlayerParry { elapsed = 0f };
            playerParryEnabled.ValueRW = true;

            CancelOwnSwing(ref state, playerEntity);
        }
    }

    private void CancelOwnSwing(ref SystemState state, Entity playerEntity)
    {
        if (SystemAPI.IsComponentEnabled<PlayerMeleeArcSwing>(playerEntity)
            && !SystemAPI.GetComponent<PlayerMeleeArcSwing>(playerEntity).hitFired)
            SystemAPI.SetComponentEnabled<PlayerMeleeArcSwing>(playerEntity, false);

        if (SystemAPI.IsComponentEnabled<PlayerLunge>(playerEntity))
        {
            float restoreMoveSpeed = SystemAPI.GetComponent<PlayerLunge>(playerEntity).restoreMoveSpeed;
            SystemAPI.SetComponentEnabled<PlayerLunge>(playerEntity, false);
            RefRW<Movement> movement = SystemAPI.GetComponentRW<Movement>(playerEntity);
            movement.ValueRW.moveSpeed = restoreMoveSpeed;
        }
    }
}
