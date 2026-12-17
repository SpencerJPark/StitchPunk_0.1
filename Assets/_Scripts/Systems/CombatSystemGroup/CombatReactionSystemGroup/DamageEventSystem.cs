using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Drains DamageBus.resolved. DamageResolutionSystem completes its expand job first, so this
// main-thread drain is safe.
// Threat registers only for a hostile attacker source; friendly-fire and sourceless damage never do.
[BurstCompile]
[UpdateInGroup(typeof(CombatReactionSystemGroup))]
public partial struct DamageEventSystem : ISystem
{
    private ComponentLookup<Health>       healthLookup;
    private BufferLookup<ThreatEntry>     threatLookup;
    private ComponentLookup<Dead>         deadLookup;
    private ComponentLookup<CutsceneActor> cutsceneActorLookup;
    private ComponentLookup<DodgeInvulnerable> dodgeInvulnerableLookup;
    private ComponentLookup<Faction>      factionLookup;
    private BufferLookup<AttackFaction>   attackFactionLookup;
    private ComponentLookup<StateMachine> stateMachineLookup;
    private ComponentLookup<Immortal>     immortalLookup;
    private ComponentLookup<TierPromotionRequest> tierPromotionRequestLookup;
    private ComponentLookup<LocalTransform> localTransformLookup;
    private ComponentLookup<RaidAttacker> raidAttackerLookup;
    private ComponentLookup<Workstation>  workstationLookup;
    private Entity witnessEventsEntity;
    private float raidDamageCarriedOver;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<DamageBus>();

        immortalLookup             = state.GetComponentLookup<Immortal>(true);
        tierPromotionRequestLookup = state.GetComponentLookup<TierPromotionRequest>(false);
        localTransformLookup       = state.GetComponentLookup<LocalTransform>(true);
        raidAttackerLookup         = state.GetComponentLookup<RaidAttacker>(true);
        workstationLookup          = state.GetComponentLookup<Workstation>(true);

        // Later systems in CombatReactionSystemGroup read this list on the main thread after this system.
        witnessEventsEntity = state.EntityManager.CreateEntity();
        state.EntityManager.AddComponentData(witnessEventsEntity, new WitnessEvents
        {
            events = new NativeList<WitnessEvent>(64, Allocator.Persistent),
        });

        healthLookup        = state.GetComponentLookup<Health>(false);
        threatLookup        = state.GetBufferLookup<ThreatEntry>(false);
        deadLookup          = state.GetComponentLookup<Dead>(false);
        cutsceneActorLookup = state.GetComponentLookup<CutsceneActor>(true);
        dodgeInvulnerableLookup = state.GetComponentLookup<DodgeInvulnerable>(true);
        factionLookup       = state.GetComponentLookup<Faction>(true);
        attackFactionLookup = state.GetBufferLookup<AttackFaction>(true);
        stateMachineLookup  = state.GetComponentLookup<StateMachine>(true);
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state)
    {
        if (!state.EntityManager.Exists(witnessEventsEntity))
            return;
        WitnessEvents witnessEvents = state.EntityManager.GetComponentData<WitnessEvents>(witnessEventsEntity);
        if (witnessEvents.events.IsCreated)
            witnessEvents.events.Dispose();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        DamageBus bus = SystemAPI.GetSingleton<DamageBus>();

        // Cleared before the early return so later systems never re-read last frame's hits.
        NativeList<WitnessEvent> witnessEventList =
            state.EntityManager.GetComponentData<WitnessEvents>(witnessEventsEntity).events;
        witnessEventList.Clear();

        if (bus.resolved.Count == 0)
            return;

        immortalLookup.Update(ref state);
        tierPromotionRequestLookup.Update(ref state);
        localTransformLookup.Update(ref state);
        raidAttackerLookup.Update(ref state);
        workstationLookup.Update(ref state);

        healthLookup.Update(ref state);
        threatLookup.Update(ref state);
        deadLookup.Update(ref state);
        cutsceneActorLookup.Update(ref state);
        dodgeInvulnerableLookup.Update(ref state);
        factionLookup.Update(ref state);
        attackFactionLookup.Update(ref state);
        stateMachineLookup.Update(ref state);

        bool hasConfig = SystemAPI.TryGetSingleton<LoggingConfig>(out LoggingConfig loggingCfg);
        bool combatLogging = !hasConfig || (loggingCfg.EnabledCategories & (int)LogCategory.Combat) != 0;
        bool healthLogging = !hasConfig || (loggingCfg.EnabledCategories & (int)LogCategory.Health) != 0;
        double timestamp   = SystemAPI.Time.ElapsedTime;

        EntityCommandBuffer ecb = (combatLogging || healthLogging)
            ? SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged)
            : default;

        int appliedCount = 0;

        while (bus.resolved.TryDequeue(out DamageEvent damageEvent))
        {
            Entity target = damageEvent.targetEntity;

            if (!healthLookup.HasComponent(target))
                continue;

            if (EntityUtils.IsDead(in deadLookup, target))
                continue;

            // A puppeted cutscene actor cannot flee or fight back, so it is immune; an on-camera death
            // must be authored in a narrative action after release.
            bool targetIsPuppetedCutsceneActor = cutsceneActorLookup.HasComponent(target)
                && cutsceneActorLookup.IsComponentEnabled(target);
            if (targetIsPuppetedCutsceneActor)
                continue;

            // Mid-dodge (the player's roll i-frames). Skipped before threat too: a dodged hit never landed.
            if (dodgeInvulnerableLookup.HasComponent(target) && dodgeInvulnerableLookup.IsComponentEnabled(target))
                continue;

            if (immortalLookup.HasComponent(target))
                continue;

            appliedCount++;

            RequestFullTier(target, TierPromotionReason.TookDamage);
            if (damageEvent.sourceEntity != Entity.Null)
                RequestFullTier(damageEvent.sourceEntity, TierPromotionReason.DealtDamage);

            // Faction gate: allies caught in an AOE must not turn on the caster.
            if (SourceHostileToTarget(damageEvent.sourceEntity, target) && threatLookup.HasBuffer(target))
            {
                DynamicBuffer<ThreatEntry> threatBuffer = threatLookup[target];
                bool found = false;
                for (int threatIndex = 0; threatIndex < threatBuffer.Length; threatIndex++)
                {
                    if (threatBuffer[threatIndex].attackerEntity == damageEvent.sourceEntity)
                    {
                        ThreatEntry entry = threatBuffer[threatIndex];
                        entry.threatScore += damageEvent.damageAmount;
                        entry.staleTimer   = ConstGameData.Combat.THREAT_TTL_SECONDS;
                        threatBuffer[threatIndex] = entry;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    threatBuffer.Add(new ThreatEntry
                    {
                        attackerEntity = damageEvent.sourceEntity,
                        threatScore    = damageEvent.damageAmount,
                        reactionDelay  = ConstGameData.Combat.DAMAGE_REACTION_TIME_SECONDS,
                        staleTimer     = ConstGameData.Combat.THREAT_TTL_SECONDS,
                    });

                    if (combatLogging)
                        LogUtil.Log(ref ecb,
                            $"[ThreatUpdate] Entity {target.Index} gained ThreatEntry for attacker {damageEvent.sourceEntity.Index} (damage {damageEvent.damageAmount})",
                            LogLevel.Info, timestamp, category: LogCategory.Combat);
                }
            }

            Health health = healthLookup[target];
            int healthBefore = health.healthAmount;
            int appliedDamage = ClampBrawlDamageToFloor(damageEvent.sourceEntity, target, health, damageEvent.damageAmount);
            if (raidAttackerLookup.HasComponent(damageEvent.sourceEntity) && workstationLookup.HasComponent(target))
                appliedDamage = RaidDamageToWorkstation(appliedDamage);
            health.healthAmount -= appliedDamage;

            // A structure (the workstation) has no Dead: it bottoms out at 0 HP and CaravanBrokenSystem / WorkstationDestroyedSystem take it from there.
            bool targetCanDie = deadLookup.HasComponent(target);
            if (!targetCanDie)
                health.healthAmount = math.max(0, health.healthAmount);

            if (healthLogging)
                LogUtil.Log(ref ecb,
                    $"[Damage] Entity {target.Index} took {appliedDamage} dmg. HP: {healthBefore}->{health.healthAmount}",
                    LogLevel.Info, timestamp, category: LogCategory.Health);

            if (health.healthAmount <= 0)
            {
                // Captured for RagdollLaunchInitSystem, which reads Health.kill* after death.
                health.killSourcePosition = damageEvent.sourcePosition;
                health.killRagdollForce   = damageEvent.ragdollForce;
                health.killLaunchForceY   = damageEvent.launchForceY;
                health.killLaunchForceX   = damageEvent.launchForceX;
                health.killFlailIntensity = damageEvent.flailIntensity;
                health.killSpin           = damageEvent.spin;
                health.killRestitution    = damageEvent.restitution;
                health.killDamageSource   = damageEvent.damageSource;
                if (targetCanDie)
                    deadLookup.SetComponentEnabled(target, true);

                if (healthLogging && targetCanDie)
                    LogUtil.Log(ref ecb,
                        $"[Damage] Entity {target.Index} killed.",
                        LogLevel.Warning, timestamp, category: LogCategory.Health);
            }

            healthLookup[target] = health;

            witnessEventList.Add(new WitnessEvent
            {
                victim       = target,
                attacker     = damageEvent.sourceEntity,
                position     = localTransformLookup.HasComponent(target)
                    ? localTransformLookup[target].Position
                    : damageEvent.sourcePosition,
                damageAmount = appliedDamage,
                wasLethal    = health.healthAmount <= 0,
                damageSource   = damageEvent.damageSource,
                sourcePosition = damageEvent.sourcePosition,
            });
        }

        if (combatLogging && appliedCount > 0)
            LogUtil.Log(ref ecb,
                $"[DamageBus] Applied {appliedCount} damage event(s) this frame.",
                LogLevel.Info, timestamp, category: LogCategory.Combat);
    }

    private void RequestFullTier(Entity entity, TierPromotionReason reason)
    {
        if (!tierPromotionRequestLookup.HasComponent(entity))
            return;
        tierPromotionRequestLookup[entity] = new TierPromotionRequest { reason = reason };
        tierPromotionRequestLookup.SetComponentEnabled(entity, true);
    }

    // Brawls are drunk flavour and must never kill (LH-D14).
    private int ClampBrawlDamageToFloor(Entity source, Entity target, Health health, int damageAmount)
    {
        if (source == Entity.Null || !factionLookup.HasComponent(source) || !factionLookup.HasComponent(target))
            return damageAmount;
        if (factionLookup[source].factionType != factionLookup[target].factionType)
            return damageAmount;
        if (!stateMachineLookup.HasComponent(source) || stateMachineLookup[source].action != ActionType.Brawl)
            return damageAmount;

        int brawlFloor = (int)math.ceil(ConstGameData.Combat.BRAWL_HEALTH_FLOOR_FRACTION * health.healthAmountMax);
        int allowedDamage = health.healthAmount - brawlFloor;
        return math.clamp(damageAmount, 0, math.max(allowedDamage, 0));
    }

    // A raider's share is often less than one health, so fractions wait for the next hit. One running total: the player has one caravan.
    private int RaidDamageToWorkstation(int damageAmount)
    {
        raidDamageCarriedOver += damageAmount * ConstGameData.Combat.RAID_DAMAGE_SHARE_TO_WORKSTATION;
        int wholeDamage = (int)math.floor(raidDamageCarriedOver);
        raidDamageCarriedOver -= wholeDamage;
        return wholeDamage;
    }

    // Mirrors EnemyAwarenessSystem: hostile means the source's faction is in the target's AttackFaction buffer.
    private bool SourceHostileToTarget(Entity source, Entity target)
    {
        if (source == Entity.Null)
            return false;
        if (!factionLookup.HasComponent(source))
            return false;
        if (!attackFactionLookup.HasBuffer(target))
            return false;

        FactionType sourceFaction = factionLookup[source].factionType;
        DynamicBuffer<AttackFaction> attackFactions = attackFactionLookup[target];
        for (int factionIndex = 0; factionIndex < attackFactions.Length; factionIndex++)
        {
            if (attackFactions[factionIndex].faction == sourceFaction)
                return true;
        }
        return false;
    }
}
