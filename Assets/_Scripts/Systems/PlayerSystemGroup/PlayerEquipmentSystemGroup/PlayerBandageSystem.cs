using Unity.Entities;
using DotsMovementToolkit;

// Hold-to-heal: a short slowed channel that spends one Bandage for one heart, or eats one Food for half of one. One player, so main thread.
[UpdateInGroup(typeof(PlayerEquipmentSystemGroup))]
public partial struct PlayerBandageSystem : ISystem
{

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
                // Starting mid-swing, mid-charge or during i-frames would cancel next frame and churn the slow.
                if (IsBusyWithCombat(ref state, playerEntity)) continue;
                if (SystemAPI.HasComponent<WorkstationMounted>(playerEntity) && SystemAPI.IsComponentEnabled<WorkstationMounted>(playerEntity)) continue;
                if (!SystemAPI.HasBuffer<ResourceStack>(ledgerHolder)) continue;

                Health health = SystemAPI.GetComponent<Health>(playerEntity);
                if (health.healthAmount >= health.healthAmountMax) continue;

                DynamicBuffer<ResourceStack> resourceStack = SystemAPI.GetBuffer<ResourceStack>(ledgerHolder);
                ResourceType healingSupply = HealingSupplyRules.ChooseFor(
                    health.healthAmountMax - health.healthAmount, ResourceLedger.Get(in resourceStack, ResourceType.Bandage),
                    ResourceLedger.Get(in resourceStack, ResourceType.Food), combatSettings.ValueRO.halfHeartsPerHeal);
                if (healingSupply == ResourceType.None) continue;

                ScaleCurrentOrRestoreMoveSpeed(ref state, playerEntity, ConstGameData.Player.BANDAGE_CHANNEL_MOVE_SPEED_MULTIPLIER);
                playerBandageChannel.ValueRW = new PlayerBandageChannel { elapsed = 0f, spending = healingSupply };
                playerBandageChannelEnabled.ValueRW = true;
                continue;
            }

            bool cancelled = !inputHeld
                || rolling
                || IsBusyWithCombat(ref state, playerEntity)
                || SystemAPI.IsComponentEnabled<PlayerDeath>(playerEntity);
            if (cancelled)
            {
                ScaleCurrentOrRestoreMoveSpeed(ref state, playerEntity, 1f / ConstGameData.Player.BANDAGE_CHANNEL_MOVE_SPEED_MULTIPLIER);
                playerBandageChannelEnabled.ValueRW = false;
                continue;
            }

            playerBandageChannel.ValueRW.elapsed += deltaTime;
            if (playerBandageChannel.ValueRO.elapsed < combatSettings.ValueRO.bandageChannelSeconds) continue;

            ScaleCurrentOrRestoreMoveSpeed(ref state, playerEntity, 1f / ConstGameData.Player.BANDAGE_CHANNEL_MOVE_SPEED_MULTIPLIER);
            playerBandageChannelEnabled.ValueRW = false;
            _mustReleaseBeforeNextChannel = true;

            if (!SystemAPI.HasBuffer<ResourceStack>(ledgerHolder) || !resourceShortfallLookup.HasComponent(ledgerHolder))
                continue;

            ResourceType spentSupply = playerBandageChannel.ValueRO.spending;
            DynamicBuffer<ResourceStack> ledgerStack = SystemAPI.GetBuffer<ResourceStack>(ledgerHolder);
            DynamicBuffer<ResourceChangeRequest> requests = SystemAPI.GetBuffer<ResourceChangeRequest>(ledgerHolder);
            bool paid = ResourceLedger.TrySpendSingle(
                in ledgerStack, ref requests, spentSupply, 1,
                SystemAPI.Time.ElapsedTime, ref resourceShortfallLookup.GetRefRW(ledgerHolder).ValueRW,
                resourceShortfallLookup.GetEnabledRefRW<ResourceShortfall>(ledgerHolder));
            if (!paid || !SystemAPI.HasComponent<HealRequest>(playerEntity)) continue;

            SystemAPI.SetComponent(playerEntity, new HealRequest
            {
                healAmount = spentSupply == ResourceType.Food ? ConstGameData.Player.FOOD_HEALS_HALF_HEARTS : combatSettings.ValueRO.halfHeartsPerHeal
            });
            SystemAPI.SetComponentEnabled<HealRequest>(playerEntity, true);
        }
    }

    private bool IsBusyWithCombat(ref SystemState state, Entity playerEntity)
    {
        if (SystemAPI.IsComponentEnabled<HurtInvulnerable>(playerEntity)) return true;
        if (SystemAPI.IsComponentEnabled<PlayerMeleeArcSwing>(playerEntity)) return true;
        if (SystemAPI.IsComponentEnabled<PlayerLunge>(playerEntity)) return true;
        return SystemAPI.HasComponent<PlayerMeleeCombo>(playerEntity) && SystemAPI.GetComponent<PlayerMeleeCombo>(playerEntity).charging;
    }

    // Multiply on start, divide on end (never store an absolute speed) so the bandage slow composes with the scope slow
    // in either order. A roll or lunge owns Movement.moveSpeed while it runs, so the scale goes on its restore value.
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
