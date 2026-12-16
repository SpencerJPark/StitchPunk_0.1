using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Turns this frame's WitnessEvents into flash, push, hit-stop, camera trauma and impact sound.
// Army fights get flash, push and impact sound; hit-stop and trauma are player-involved only.
[UpdateInGroup(typeof(CombatReactionSystemGroup))]
[UpdateAfter(typeof(DamageEventSystem))]
public partial struct HitFeedbackSystem : ISystem
{
    private ComponentLookup<Player> playerLookup;
    private ComponentLookup<HitFlash> hitFlashLookup;
    private ComponentLookup<HitPush> hitPushLookup;
    private ComponentLookup<HitStop> hitStopLookup;
    private ComponentLookup<LocalTransform> localTransformLookup;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WitnessEvents>();
        state.RequireForUpdate<AttackLibrary>();

        playerLookup = state.GetComponentLookup<Player>(true);
        hitFlashLookup = state.GetComponentLookup<HitFlash>(false);
        hitPushLookup = state.GetComponentLookup<HitPush>(false);
        hitStopLookup = state.GetComponentLookup<HitStop>(false);
        localTransformLookup = state.GetComponentLookup<LocalTransform>(true);

        if (!SystemAPI.HasSingleton<HitFeedbackConfig>())
        {
            Entity configEntity = state.EntityManager.CreateEntity();
            state.EntityManager.AddComponentData(configEntity, new HitFeedbackConfig
            {
                flashSeconds = 0.08f,
                pushSeconds = 0.12f,
                hitStopPlayerHitSeconds = 0.05f,
                hitStopHeavySeconds = 0.09f,
                hitStopParrySeconds = 0.12f,
                hitStopPlayerHurtSeconds = 0.1f,
                traumaPlayerHit = 0.15f,
                traumaPlayerHurt = 0.35f,
                traumaHeavy = 0.45f,
                traumaParry = 0.6f,
            });
        }
        if (!SystemAPI.HasSingleton<CameraShake>())
        {
            Entity cameraShakeEntity = state.EntityManager.CreateEntity();
            state.EntityManager.AddComponentData(cameraShakeEntity, new CameraShake { trauma = 0f });
        }
    }

    public void OnUpdate(ref SystemState state)
    {
        playerLookup.Update(ref state);
        hitFlashLookup.Update(ref state);
        hitPushLookup.Update(ref state);
        hitStopLookup.Update(ref state);
        localTransformLookup.Update(ref state);

        HitFeedbackConfig config = SystemAPI.GetSingleton<HitFeedbackConfig>();
        Entity cameraShakeEntity = SystemAPI.GetSingletonEntity<CameraShake>();
        EntityCommandBuffer entityCommandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(state.WorldUnmanaged);

        // A parry produces no damage event, so it is handled before the empty-witness early return.
        HandleParryLanded(ref state, config, cameraShakeEntity, ref entityCommandBuffer);

        // DamageEventSystem fills the list on the main thread earlier in this group, so no job dependency is pending.
        WitnessEvents witnessEvents = SystemAPI.GetSingleton<WitnessEvents>();
        if (!witnessEvents.events.IsCreated || witnessEvents.events.Length == 0)
        {
            return;
        }

        BlobAssetReference<AttackLibraryBlob> attackLibrary = SystemAPI.GetSingleton<AttackLibrary>().library;
        float cameraTrauma = state.EntityManager.GetComponentData<CameraShake>(cameraShakeEntity).trauma;

        for (int eventIndex = 0; eventIndex < witnessEvents.events.Length; eventIndex++)
        {
            WitnessEvent witnessEvent = witnessEvents.events[eventIndex];
            Entity victim = witnessEvent.victim;
            if (victim == Entity.Null || !state.EntityManager.Exists(victim))
            {
                continue;
            }

            bool victimIsPlayer = playerLookup.HasComponent(victim);
            bool attackerExists = witnessEvent.attacker != Entity.Null && state.EntityManager.Exists(witnessEvent.attacker);

            ApplyFlash(victim, config);
            if (!witnessEvent.wasLethal)
            {
                ApplyPush(victim, witnessEvent, config, ref attackLibrary.Value);
            }

            bool playerInvolved = victimIsPlayer || (attackerExists && playerLookup.HasComponent(witnessEvent.attacker));
            if (playerInvolved)
            {
                float hitStopSeconds;
                float traumaAmount;
                if (victimIsPlayer)
                {
                    hitStopSeconds = config.hitStopPlayerHurtSeconds;
                    traumaAmount = config.traumaPlayerHurt;
                }
                else if (IsHeavyDamageSource(witnessEvent.damageSource))
                {
                    hitStopSeconds = config.hitStopHeavySeconds;
                    traumaAmount = config.traumaHeavy;
                }
                else
                {
                    hitStopSeconds = config.hitStopPlayerHitSeconds;
                    traumaAmount = config.traumaPlayerHit;
                }

                ApplyHitStop(victim, hitStopSeconds);
                if (attackerExists)
                {
                    ApplyHitStop(witnessEvent.attacker, hitStopSeconds);
                }
                cameraTrauma = math.min(1f, cameraTrauma + traumaAmount);
            }

            SoundUtil.PlayOn(ref entityCommandBuffer, SoundType.AttackImpact, victim);
            if (victimIsPlayer)
            {
                SoundUtil.PlayOn(ref entityCommandBuffer, SoundType.Hurt, victim);
            }
            else if (witnessEvent.wasLethal && state.EntityManager.HasComponent<Unit>(victim) && !state.EntityManager.HasComponent<Animal>(victim))
            {
                // The player's own death sound is PlayerDeathSystem's.
                bool victimIsUndead = state.EntityManager.HasComponent<Undead>(victim) && state.EntityManager.IsComponentEnabled<Undead>(victim);
                SoundUtil.PlayOn(ref entityCommandBuffer, SoundType.Death, victim, 1f,
                    victimIsUndead ? ConstGameData.Sound.UNDEAD_DEATH_PITCH : 1f);
            }
        }

        state.EntityManager.SetComponentData(cameraShakeEntity, new CameraShake { trauma = cameraTrauma });
    }

    private void HandleParryLanded(ref SystemState state, HitFeedbackConfig config, Entity cameraShakeEntity, ref EntityCommandBuffer entityCommandBuffer)
    {
        EntityQuery parryQuery = SystemAPI.QueryBuilder().WithAll<Player, ParryLanded>().Build();
        if (parryQuery.IsEmpty)
        {
            return;
        }

        NativeArray<Entity> parryingPlayers = parryQuery.ToEntityArray(Allocator.Temp);
        float cameraTrauma = state.EntityManager.GetComponentData<CameraShake>(cameraShakeEntity).trauma;
        for (int playerIndex = 0; playerIndex < parryingPlayers.Length; playerIndex++)
        {
            Entity player = parryingPlayers[playerIndex];
            Entity attacker = state.EntityManager.GetComponentData<ParryLanded>(player).attacker;
            bool attackerExists = attacker != Entity.Null && state.EntityManager.Exists(attacker);

            if (attackerExists && hitFlashLookup.HasComponent(attacker))
            {
                hitFlashLookup[attacker] = new HitFlash { remaining = config.flashSeconds * 2.5f, color = new float4(1f, 1f, 1f, 1f) };
                hitFlashLookup.SetComponentEnabled(attacker, true);
            }

            ApplyHitStop(player, config.hitStopParrySeconds);
            if (attackerExists)
            {
                ApplyHitStop(attacker, config.hitStopParrySeconds);
            }

            cameraTrauma = math.min(1f, cameraTrauma + config.traumaParry);
            SoundUtil.PlayOn(ref entityCommandBuffer, SoundType.ParryClang, player);
            state.EntityManager.SetComponentEnabled<ParryLanded>(player, false);
        }
        state.EntityManager.SetComponentData(cameraShakeEntity, new CameraShake { trauma = cameraTrauma });
        parryingPlayers.Dispose();
    }

    private static bool IsHeavyDamageSource(DamageSource damageSource)
    {
        return damageSource == DamageSource.SwordCombo3
            || damageSource == DamageSource.SwordHeavy
            || damageSource == DamageSource.RiflePowerShot;
    }

    private void ApplyFlash(Entity victim, HitFeedbackConfig config)
    {
        if (!hitFlashLookup.HasComponent(victim))
        {
            return;
        }
        hitFlashLookup[victim] = new HitFlash { remaining = config.flashSeconds, color = new float4(1f, 1f, 1f, 1f) };
        hitFlashLookup.SetComponentEnabled(victim, true);
    }

    private void ApplyPush(Entity victim, WitnessEvent witnessEvent, HitFeedbackConfig config, ref AttackLibraryBlob attackLibrary)
    {
        int attackIndex = (int)witnessEvent.damageSource;
        if (attackIndex < 0 || attackIndex >= attackLibrary.attacks.Length || config.pushSeconds <= 0f)
        {
            return;
        }
        float hitPushDistance = attackLibrary.attacks[attackIndex].hitPushDistance;
        if (hitPushDistance <= 0f)
        {
            return;
        }
        if (!hitPushLookup.HasComponent(victim) || !localTransformLookup.HasComponent(victim))
        {
            return;
        }

        float3 away = localTransformLookup[victim].Position - witnessEvent.sourcePosition;
        away.y = 0f;
        if (math.lengthsq(away) < 1e-6f)
        {
            return;
        }
        float3 planarDirection = math.normalize(away);
        hitPushLookup[victim] = new HitPush
        {
            velocity = planarDirection * (2f * hitPushDistance / config.pushSeconds),
            remaining = config.pushSeconds,
        };
        hitPushLookup.SetComponentEnabled(victim, true);
    }

    private void ApplyHitStop(Entity target, float seconds)
    {
        if (!hitStopLookup.HasComponent(target))
        {
            return;
        }
        float remaining = seconds;
        if (hitStopLookup.IsComponentEnabled(target))
        {
            remaining = math.max(hitStopLookup[target].remaining, seconds);
        }
        hitStopLookup[target] = new HitStop { remaining = remaining };
        hitStopLookup.SetComponentEnabled(target, true);
    }
}
