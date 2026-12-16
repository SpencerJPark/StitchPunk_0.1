using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Player hearts rules (PlayerCombat_System.md §3.3, §3.4): drains DamageBus.resolved like VehicleDamageSystem,
// rewrites events aimed at the player (parry, hurt i-frames, a hit costs hearts, not its damage amount) and re-enqueues the rest
// in order, so DamageEventSystem stays untouched.
[BurstCompile]
[UpdateInGroup(typeof(CombatReactionSystemGroup))]
[UpdateAfter(typeof(DamageResolutionSystem))]
[UpdateBefore(typeof(DamageEventSystem))]
public partial struct PlayerDamageRulesSystem : ISystem
{
    private const float PlanarDirectionEpsilonSquared = 1e-6f;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<DamageBus>();
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        DamageBus damageBus = SystemAPI.GetSingleton<DamageBus>();
        if (damageBus.resolved.Count == 0) return;
        // Main-thread lookup writes below wait for nothing on their own (Gotchas.md).
        state.CompleteDependency();

        bool hasAttackLibrary = SystemAPI.TryGetSingleton(out AttackLibrary attackLibraryComponent)
            && attackLibraryComponent.library.IsCreated;

        NativeList<DamageEvent> damageEvents = new NativeList<DamageEvent>(damageBus.resolved.Count, Allocator.Temp);
        while (damageBus.resolved.TryDequeue(out DamageEvent dequeuedEvent))
            damageEvents.Add(dequeuedEvent);

        for (int eventIndex = 0; eventIndex < damageEvents.Length; eventIndex++)
        {
            DamageEvent damageEvent = damageEvents[eventIndex];
            Entity target = damageEvent.targetEntity;

            if (!SystemAPI.HasComponent<Player>(target) || !SystemAPI.HasComponent<PlayerCombatSettings>(target))
            {
                damageBus.resolved.Enqueue(damageEvent);
                continue;
            }

            // DamageEventSystem drops a dodged hit; granting hurt i-frames for it would be wrong.
            if (SystemAPI.HasComponent<DodgeInvulnerable>(target) && SystemAPI.IsComponentEnabled<DodgeInvulnerable>(target))
            {
                damageBus.resolved.Enqueue(damageEvent);
                continue;
            }

            PlayerCombatSettings settings = SystemAPI.GetComponent<PlayerCombatSettings>(target);

            if (TryParryMeleeHit(ref state, target, in damageEvent, in settings, hasAttackLibrary, attackLibraryComponent))
                continue;

            if (SystemAPI.HasComponent<HurtInvulnerable>(target) && SystemAPI.IsComponentEnabled<HurtInvulnerable>(target))
                continue;

            damageEvent.damageAmount = damageEvent.halfHeartsFromPlayer > 0 ? damageEvent.halfHeartsFromPlayer : settings.halfHeartsPerHit;
            if (SystemAPI.HasComponent<HurtInvulnerable>(target))
            {
                // Enabled now so a second event this same frame is dropped above.
                SystemAPI.SetComponent(target, new HurtInvulnerable { remaining = settings.hurtInvulnerableSeconds });
                SystemAPI.SetComponentEnabled<HurtInvulnerable>(target, true);
            }
            damageBus.resolved.Enqueue(damageEvent);
        }

        damageEvents.Dispose();
    }

    private bool TryParryMeleeHit(ref SystemState state, Entity player, in DamageEvent damageEvent,
        in PlayerCombatSettings settings, bool hasAttackLibrary, AttackLibrary attackLibraryComponent)
    {
        if (!SystemAPI.HasComponent<PlayerParry>(player) || !SystemAPI.IsComponentEnabled<PlayerParry>(player)) return false;
        PlayerParry parry = SystemAPI.GetComponent<PlayerParry>(player);
        if (!PlayerCombatRules.IsParryActive(parry.elapsed, settings.parryWindowSeconds)) return false;

        Entity attacker = damageEvent.sourceEntity;
        if (attacker == Entity.Null || !SystemAPI.HasComponent<LocalTransform>(attacker)) return false;
        if (!SystemAPI.HasComponent<LocalTransform>(player)) return false;

        LocalTransform playerTransform = SystemAPI.GetComponent<LocalTransform>(player);
        float3 attackerPosition = SystemAPI.GetComponent<LocalTransform>(attacker).Position;
        // Only melee is parried here (bullets deflect in ProjectileFlightSystem): a projectile or thrown hit's
        // sourcePosition is the impact point, a melee hit's is the attacker itself.
        if (math.distancesq(damageEvent.sourcePosition, attackerPosition) > ConstGameData.Player.MELEE_SOURCE_POSITION_TOLERANCE_SQUARED) return false;
        float3 playerForward = ResolvePlayerForward(ref state, player, in playerTransform);
        if (!PlayerCombatRules.IsInFrontArc(playerTransform.Position, playerForward, attackerPosition,
                settings.parryFrontHalfAngleDegrees))
            return false;

        if (hasAttackLibrary)
        {
            int attackIndex = (int)damageEvent.damageSource;
            ref BlobArray<AttackBlob> attacks = ref attackLibraryComponent.library.Value.attacks;
            if (attackIndex >= 0 && attackIndex < attacks.Length && attacks[attackIndex].unparryable)
                return false;
        }

        if (SystemAPI.HasComponent<Staggered>(attacker))
        {
            SystemAPI.SetComponent(attacker, new Staggered { remaining = settings.staggerSeconds });
            SystemAPI.SetComponentEnabled<Staggered>(attacker, true);
        }
        if (SystemAPI.HasComponent<ParryMarked>(attacker))
        {
            SystemAPI.SetComponent(attacker, new ParryMarked { remaining = settings.parryMarkSeconds });
            SystemAPI.SetComponentEnabled<ParryMarked>(attacker, true);
        }
        if (SystemAPI.HasComponent<ParryLanded>(player))
        {
            SystemAPI.SetComponent(player, new ParryLanded { attacker = attacker });
            SystemAPI.SetComponentEnabled<ParryLanded>(player, true);
        }
        return true;
    }

    private float3 ResolvePlayerForward(ref SystemState state, Entity player, in LocalTransform playerTransform)
    {
        if (SystemAPI.HasComponent<AimDirection>(player))
        {
            float3 aim = SystemAPI.GetComponent<AimDirection>(player).direction;
            if (math.lengthsq(aim.xz) > PlanarDirectionEpsilonSquared) return aim;
        }
        return playerTransform.Forward();
    }
}
