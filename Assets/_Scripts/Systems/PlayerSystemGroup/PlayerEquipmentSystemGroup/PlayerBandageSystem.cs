using Unity.Entities;
using DotsMovementToolkit;

// Hold-to-bandage: a short slowed channel that spends one Bandage for one heart. One player, so main thread.
[UpdateInGroup(typeof(PlayerEquipmentSystemGroup))]
public partial struct PlayerBandageSystem : ISystem
{
    private const float ChannelMoveSpeedMultiplier = 0.4f;

    private float _unslowedMoveSpeed;
    private bool _mustReleaseBeforeNextChannel;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<PlayerCombatSettings>();
    }

    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup = SystemAPI.GetComponentLookup<ResourceLedgerLink>(true);
        ComponentLookup<ResourceShortfall> resourceShortfallLookup = SystemAPI.GetComponentLookup<ResourceShortfall>();

        foreach ((RefRO<PlayerCombatSettings> combatSettings,
                  RefRW<PlayerBandageChannel> playerBandageChannel,
                  EnabledRefRW<PlayerBandageChannel> playerBandageChannelEnabled,
                  Entity playerEntity) in
            SystemAPI.Query<
                RefRO<PlayerCombatSettings>,
                RefRW<PlayerBandageChannel>,
                EnabledRefRW<PlayerBandageChannel>>()
                    .WithAll<Player>()
                    .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                    .WithEntityAccess())
        {
            bool inputHeld = SystemAPI.IsComponentEnabled<BandageHeldPlayerInput>(playerEntity);
            if (!inputHeld) _mustReleaseBeforeNextChannel = false;

            bool rolling = SystemAPI.IsComponentEnabled<PlayerRoll>(playerEntity);
            Entity ledgerHolder = ResourceLedger.HolderOf(playerEntity, in resourceLedgerLinkLookup);

            if (!playerBandageChannelEnabled.ValueRO)
            {
                if (!inputHeld || _mustReleaseBeforeNextChannel || rolling) continue;
                if (SystemAPI.IsComponentEnabled<PlayerDeath>(playerEntity)) continue;
                if (!SystemAPI.HasBuffer<ResourceStack>(ledgerHolder)) continue;

                Health health = SystemAPI.GetComponent<Health>(playerEntity);
                if (health.healthAmount >= health.healthAmountMax) continue;

                DynamicBuffer<ResourceStack> resourceStack = SystemAPI.GetBuffer<ResourceStack>(ledgerHolder);
                if (ResourceLedger.Get(in resourceStack, ResourceType.Bandage) < 1) continue;

                RefRW<Movement> movement = SystemAPI.GetComponentRW<Movement>(playerEntity);
                _unslowedMoveSpeed = movement.ValueRO.moveSpeed;
                movement.ValueRW.moveSpeed = _unslowedMoveSpeed * ChannelMoveSpeedMultiplier;
                playerBandageChannel.ValueRW.elapsed = 0f;
                playerBandageChannelEnabled.ValueRW = true;
                continue;
            }

            bool cancelled = !inputHeld
                || rolling
                || SystemAPI.IsComponentEnabled<HurtInvulnerable>(playerEntity)
                || SystemAPI.IsComponentEnabled<PlayerMeleeArcSwing>(playerEntity)
                || SystemAPI.IsComponentEnabled<PlayerDeath>(playerEntity);
            if (cancelled)
            {
                RestoreUnslowedMoveSpeed(ref state, playerEntity);
                playerBandageChannelEnabled.ValueRW = false;
                continue;
            }

            playerBandageChannel.ValueRW.elapsed += deltaTime;
            if (playerBandageChannel.ValueRO.elapsed < combatSettings.ValueRO.bandageChannelSeconds) continue;

            RestoreUnslowedMoveSpeed(ref state, playerEntity);
            playerBandageChannelEnabled.ValueRW = false;
            _mustReleaseBeforeNextChannel = true;

            if (!SystemAPI.HasBuffer<ResourceStack>(ledgerHolder) || !resourceShortfallLookup.HasComponent(ledgerHolder))
                continue;

            DynamicBuffer<ResourceStack> ledgerStack = SystemAPI.GetBuffer<ResourceStack>(ledgerHolder);
            DynamicBuffer<ResourceChangeRequest> requests = SystemAPI.GetBuffer<ResourceChangeRequest>(ledgerHolder);
            bool paid = ResourceLedger.TrySpendSingle(
                in ledgerStack, ref requests, ResourceType.Bandage, 1,
                SystemAPI.Time.ElapsedTime, ref resourceShortfallLookup.GetRefRW(ledgerHolder).ValueRW,
                resourceShortfallLookup.GetEnabledRefRW<ResourceShortfall>(ledgerHolder));
            if (!paid || !SystemAPI.HasComponent<HealRequest>(playerEntity)) continue;

            SystemAPI.SetComponent(playerEntity, new HealRequest { healAmount = combatSettings.ValueRO.halfHeartsPerHeal });
            SystemAPI.SetComponentEnabled<HealRequest>(playerEntity, true);
        }
    }

    // A roll or lunge captured the slowed speed as its restore value, so the fix goes on them, not on Movement.
    private void RestoreUnslowedMoveSpeed(ref SystemState state, Entity playerEntity)
    {
        bool patchedARestoreOwner = false;

        if (SystemAPI.IsComponentEnabled<PlayerRoll>(playerEntity))
        {
            RefRW<PlayerRoll> playerRoll = SystemAPI.GetComponentRW<PlayerRoll>(playerEntity);
            playerRoll.ValueRW.restoreMoveSpeed = _unslowedMoveSpeed;
            patchedARestoreOwner = true;
        }
        if (SystemAPI.IsComponentEnabled<PlayerLunge>(playerEntity))
        {
            RefRW<PlayerLunge> playerLunge = SystemAPI.GetComponentRW<PlayerLunge>(playerEntity);
            playerLunge.ValueRW.restoreMoveSpeed = _unslowedMoveSpeed;
            patchedARestoreOwner = true;
        }

        if (patchedARestoreOwner) return;
        SystemAPI.GetComponentRW<Movement>(playerEntity).ValueRW.moveSpeed = _unslowedMoveSpeed;
    }
}
