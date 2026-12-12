using DotsAnimationToolkit;
using DotsMovementToolkit;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Player bypasses the AI decision/execution split. Tap = next combo step on release, hold past the charge start = heavy.
// Writes PlayerMeleeArcSwing (PlayerMeleeArcHitSystem lands it) and PlayerLunge (PlayerLungeMoveSystem moves it); never AttackRequest.
[BurstCompile]
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
[UpdateAfter(typeof(PlayerCombatTargetingSystem))]
public partial struct PlayerAttackSystem : ISystem
{
    private const float ChargeMoveSpeedMultiplier = 0.5f;
    // A target nearer than this fraction of the attack range shortens the lunge so it stops this fraction short of it.
    private const float LungeShortenWithinFractionOfRange = 0.6f;
    private const float LungeKeepGapFractionOfRange = 0.3f;
    private const float ComboStepOneAnimationSpeed = 1.15f;
    private const float ComboStepTwoAnimationSpeed = 1.25f;
    private const float ComboStepThreeAnimationSpeed = 1.0f;
    private const float HeavyAnimationSpeed = 0.8f;
    private const float PlanarEpsilonSquared = 0.0001f;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<AttackLibrary>();
        state.RequireForUpdate<UnitDataLibrary>();
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // A scene without the narrative singleton behaves as "no cutscene".
        bool cutsceneActive = SystemAPI.TryGetSingletonEntity<NarrativeEventTag>(out Entity narrativeEntity)
            && SystemAPI.IsComponentEnabled<CutsceneActiveTag>(narrativeEntity);

        float deltaTime = SystemAPI.Time.DeltaTime;
        BlobAssetReference<AttackLibraryBlob> attackLibrary =
            SystemAPI.GetSingleton<AttackLibrary>().library;
        BlobAssetReference<UnitLibraryBlob> unitLibrary =
            SystemAPI.GetSingleton<UnitDataLibrary>().library;
        ComponentLookup<AnimationCommandPending> animationCommandPendingLookup =
            SystemAPI.GetComponentLookup<AnimationCommandPending>(false);

        foreach ((RefRW<PlayerMeleeCombo> meleeCombo, RefRO<PlayerCombatSettings> combatSettings, Entity selfEntity) in
            SystemAPI.Query<RefRW<PlayerMeleeCombo>, RefRO<PlayerCombatSettings>>()
                .WithAll<Player>()
                .WithEntityAccess())
        {
            PlayerCombatSettings settings = combatSettings.ValueRO;
            TickComboChainWindow(ref meleeCombo.ValueRW, deltaTime);

            bool attackPressed = SystemAPI.IsComponentEnabled<OnAttackPlayerInput>(selfEntity);
            if (attackPressed) SystemAPI.SetComponentEnabled<OnAttackPlayerInput>(selfEntity, false);
            bool attackReleased = SystemAPI.IsComponentEnabled<OnAttackReleasedPlayerInput>(selfEntity);
            float releasedHeldSeconds = SystemAPI.GetComponent<OnAttackReleasedPlayerInput>(selfEntity).heldSeconds;
            if (attackReleased) SystemAPI.SetComponentEnabled<OnAttackReleasedPlayerInput>(selfEntity, false);
            bool attackHeld = SystemAPI.IsComponentEnabled<AttackHeldPlayerInput>(selfEntity);
            float attackHeldSeconds = SystemAPI.GetComponent<AttackHeldPlayerInput>(selfEntity).heldSeconds;

            bool combatInputAllowed = !cutsceneActive
                && SystemAPI.GetComponent<PlayerActionMap>(selfEntity).activeActionMap == ActionMaps.Player;
            if (!combatInputAllowed)
            {
                EndChargeAndRestoreMoveSpeed(ref state, selfEntity, ref meleeCombo.ValueRW);
                continue;
            }

            // No swinging mid-roll. A press near the end is queued and PlayerRollMoveSystem re-raises it on landing.
            if (PlayerIsRolling(ref state, selfEntity))
            {
                HandSwingAndChargeOverToRoll(ref state, selfEntity, ref meleeCombo.ValueRW);
                if (attackPressed) QueueAttackIfNearLanding(ref state, selfEntity);
                continue;
            }

            if (attackHeld && !meleeCombo.ValueRO.charging && attackHeldSeconds >= settings.heavyChargeStartSeconds)
            {
                meleeCombo.ValueRW.charging = true;
                ScaleMoveSpeedBaseline(ref state, selfEntity, ChargeMoveSpeedMultiplier);
            }
            if (meleeCombo.ValueRO.charging && attackHeld)
                meleeCombo.ValueRW.chargeSeconds = math.max(0f, attackHeldSeconds - settings.heavyChargeStartSeconds);

            bool swingRequested = false;
            bool heavyRequested = false;
            if (attackReleased)
            {
                swingRequested = true;
                heavyRequested = releasedHeldSeconds >= settings.heavyChargeFullSeconds;
                // Restore before the swing so the lunge captures the un-slowed speed.
                EndChargeAndRestoreMoveSpeed(ref state, selfEntity, ref meleeCombo.ValueRW);
            }
            else if (!attackHeld)
            {
                // Hold lost without a release (command layer took over): drop the charge.
                EndChargeAndRestoreMoveSpeed(ref state, selfEntity, ref meleeCombo.ValueRW);
                // A press with no hold behind it is the roll-buffer re-raise: swing now.
                swingRequested = attackPressed;
            }

            if (!swingRequested) continue;
            if (SystemAPI.IsComponentEnabled<AttackCooldown>(selfEntity)) continue;
            if (SystemAPI.IsComponentEnabled<PlayerParry>(selfEntity)) continue;
            if (SystemAPI.HasComponent<PlayerDeath>(selfEntity) && SystemAPI.IsComponentEnabled<PlayerDeath>(selfEntity)) continue;

            StartSwing(ref state, selfEntity, ref meleeCombo.ValueRW, in settings, heavyRequested,
                attackLibrary, unitLibrary, ref animationCommandPendingLookup);
        }
    }

    private void StartSwing(ref SystemState state, Entity selfEntity, ref PlayerMeleeCombo meleeCombo,
        in PlayerCombatSettings settings, bool heavy, BlobAssetReference<AttackLibraryBlob> attackLibrary,
        BlobAssetReference<UnitLibraryBlob> unitLibrary,
        ref ComponentLookup<AnimationCommandPending> animationCommandPendingLookup)
    {
        // A cooldown shorter than hitTime would overwrite a swing before it lands and lose its hit.
        if (SystemAPI.IsComponentEnabled<PlayerMeleeArcSwing>(selfEntity)) return;
        if (!SystemAPI.HasComponent<UnitData>(selfEntity)) return;
        UnitData unitData = SystemAPI.GetComponent<UnitData>(selfEntity);
        int unitIndex = unitLibrary.Value.FindByUnitType(unitData.unitType);
        if (unitIndex < 0 || unitIndex >= unitLibrary.Value.units.Length) return;
        ref UnitDataBlob unitBlob = ref unitLibrary.Value.units[unitIndex];
        if (unitBlob.attacks.Length == 0) return;

        byte nextComboStep = heavy ? (byte)0 : PlayerCombatRules.NextComboStep(meleeCombo.step, meleeCombo.chainWindowRemaining);
        DamageSource wantedSource = heavy ? DamageSource.SwordHeavy : ComboStepDamageSource(nextComboStep);

        // Until the sword AttackSO assets exist their slots hold the baker's range-0 default: swing the old attack instead.
        DamageSource damageSource = wantedSource;
        if (!AttackIsAuthored(ref attackLibrary.Value, wantedSource))
        {
            PlayerSelectedAttack selectedAttack = SystemAPI.GetComponent<PlayerSelectedAttack>(selfEntity);
            damageSource = selectedAttack.damageSource != DamageSource.None
                ? selectedAttack.damageSource
                : unitBlob.attacks[0].attack;
        }
        int attackIndex = (int)damageSource;
        if (attackIndex <= 0 || attackIndex >= attackLibrary.Value.attacks.Length) return;
        ref AttackBlob attackBlob = ref attackLibrary.Value.attacks[attackIndex];

        LocalTransform playerTransform = SystemAPI.GetComponent<LocalTransform>(selfEntity);
        bool hasLiveTarget = TryGetLiveCombatTargetPosition(ref state, selfEntity, out float3 targetPosition);
        float3 toTarget = targetPosition - playerTransform.Position;
        toTarget.y = 0f;
        if (math.lengthsq(toTarget) < PlanarEpsilonSquared) hasLiveTarget = false;
        float3 swingDirection = hasLiveTarget
            ? math.normalize(toTarget)
            : ResolveUntargetedSwingDirection(ref state, selfEntity, in playerTransform);

        // One-shot snap; the toolkit's facing turns the sprite from this rotation.
        RefRW<LocalTransform> playerTransformRW = SystemAPI.GetComponentRW<LocalTransform>(selfEntity);
        playerTransformRW.ValueRW.Rotation = quaternion.LookRotationSafe(swingDirection, math.up());

        SystemAPI.SetComponent(selfEntity, new PlayerMeleeArcSwing
        {
            damageSource = damageSource,
            direction = swingDirection,
            elapsed = 0f,
            hitFired = false,
        });
        SystemAPI.SetComponentEnabled<PlayerMeleeArcSwing>(selfEntity, true);

        float lungeDistance = heavy ? settings.heavyLungeDistance : settings.lungeDistance;
        if (hasLiveTarget)
        {
            float targetDistance = math.length(toTarget);
            if (targetDistance < attackBlob.range * LungeShortenWithinFractionOfRange)
                lungeDistance = math.min(lungeDistance,
                    math.max(0f, targetDistance - attackBlob.range * LungeKeepGapFractionOfRange));
        }
        StartLunge(ref state, selfEntity, swingDirection, lungeDistance, settings.lungeSeconds);

        // The player has one attack clip; the toolkit picks the directional variant from ActorFacing.
        ActionType actionType = AIUtils.GetActionByAttack(ref unitBlob, unitBlob.attacks[0].attack);
        uint animationKey = AIUtils.GetAnimationKeyByAction(ref unitBlob, actionType);
        if (animationKey != 0 && SystemAPI.HasBuffer<AnimationCommand>(selfEntity)
            && animationCommandPendingLookup.HasComponent(selfEntity))
        {
            DynamicBuffer<AnimationCommand> animationCommands = SystemAPI.GetBuffer<AnimationCommand>(selfEntity);
            PlaybackApi.PlayAnimation(
                ref animationCommands,
                animationCommandPendingLookup.GetEnabledRefRW<AnimationCommandPending>(selfEntity),
                animationKey,
                heavy ? HeavyAnimationSpeed : ComboStepAnimationSpeed(nextComboStep));
        }

        // Cooldown is game feel, not clip sync. The chain window opens once the swing could repeat.
        RefRW<AttackCooldown> attackCooldown = SystemAPI.GetComponentRW<AttackCooldown>(selfEntity);
        attackCooldown.ValueRW.remaining = attackBlob.cooldown;
        SystemAPI.SetComponentEnabled<AttackCooldown>(selfEntity, true);

        meleeCombo.step = nextComboStep;
        meleeCombo.chainWindowRemaining = heavy ? 0f : attackBlob.cooldown + settings.comboChainWindowSeconds;
    }

    private void StartLunge(ref SystemState state, Entity selfEntity, float3 direction, float distance, float duration)
    {
        if (distance <= 0f || duration <= 0f) return;

        // Like roll start: capture the walk speed for the mover to restore. A lunge still running owns moveSpeed
        // right now, so its captured value is the real walk speed.
        float restoreMoveSpeed = SystemAPI.IsComponentEnabled<PlayerLunge>(selfEntity)
            ? SystemAPI.GetComponent<PlayerLunge>(selfEntity).restoreMoveSpeed
            : SystemAPI.GetComponent<Movement>(selfEntity).moveSpeed;

        SystemAPI.SetComponent(selfEntity, new PlayerLunge
        {
            direction = direction,
            distance = distance,
            elapsed = 0f,
            duration = duration,
            restoreMoveSpeed = restoreMoveSpeed,
        });
        SystemAPI.SetComponentEnabled<PlayerLunge>(selfEntity, true);
    }

    private bool TryGetLiveCombatTargetPosition(ref SystemState state, Entity selfEntity, out float3 targetPosition)
    {
        targetPosition = float3.zero;
        if (!SystemAPI.IsComponentEnabled<CombatTarget>(selfEntity)) return false;
        Entity targetEntity = SystemAPI.GetComponent<CombatTarget>(selfEntity).entity;
        if (targetEntity == Entity.Null) return false;
        // Dead present but disabled = alive.
        if (!SystemAPI.HasComponent<Dead>(targetEntity)) return false;
        if (SystemAPI.IsComponentEnabled<Dead>(targetEntity)) return false;
        // Rendezvous hold: cutscene actors are still immune (DamageEventSystem), so don't steer at them.
        if (SystemAPI.HasComponent<CutsceneActor>(targetEntity)
            && SystemAPI.IsComponentEnabled<CutsceneActor>(targetEntity)) return false;
        if (!SystemAPI.HasComponent<LocalTransform>(targetEntity)) return false;
        targetPosition = SystemAPI.GetComponent<LocalTransform>(targetEntity).Position;
        return true;
    }

    private float3 ResolveUntargetedSwingDirection(ref SystemState state, Entity selfEntity, in LocalTransform playerTransform)
    {
        if (SystemAPI.HasComponent<AimDirection>(selfEntity))
        {
            float3 aimDirection = SystemAPI.GetComponent<AimDirection>(selfEntity).direction;
            aimDirection.y = 0f;
            if (math.lengthsq(aimDirection) > PlanarEpsilonSquared) return math.normalize(aimDirection);
        }

        float3 facingDirection = playerTransform.Forward();
        facingDirection.y = 0f;
        return math.lengthsq(facingDirection) > PlanarEpsilonSquared
            ? math.normalize(facingDirection)
            : new float3(0f, 0f, 1f);
    }

    private bool PlayerIsRolling(ref SystemState state, Entity selfEntity)
    {
        return SystemAPI.HasComponent<PlayerRoll>(selfEntity) && SystemAPI.IsComponentEnabled<PlayerRoll>(selfEntity);
    }

    private void QueueAttackIfNearLanding(ref SystemState state, Entity selfEntity)
    {
        PlayerRollSettings rollSettings = SystemAPI.GetComponent<PlayerRollSettings>(selfEntity);
        RefRW<PlayerRoll> playerRoll = SystemAPI.GetComponentRW<PlayerRoll>(selfEntity);
        float rollSecondsRemaining = rollSettings.rollDuration - playerRoll.ValueRO.elapsed;
        if (rollSecondsRemaining <= rollSettings.attackBufferWindow)
            playerRoll.ValueRW.attackQueued = true;
    }

    // The roll cancels the swing. Roll start captured Movement.moveSpeed as its restore value, which is wrong if a
    // lunge was driving moveSpeed or the charge had halved it, so hand it the real walk speed.
    private void HandSwingAndChargeOverToRoll(ref SystemState state, Entity selfEntity, ref PlayerMeleeCombo meleeCombo)
    {
        SystemAPI.SetComponentEnabled<PlayerMeleeArcSwing>(selfEntity, false);
        if (SystemAPI.IsComponentEnabled<PlayerLunge>(selfEntity))
        {
            RefRW<PlayerRoll> playerRoll = SystemAPI.GetComponentRW<PlayerRoll>(selfEntity);
            playerRoll.ValueRW.restoreMoveSpeed = SystemAPI.GetComponent<PlayerLunge>(selfEntity).restoreMoveSpeed;
            SystemAPI.SetComponentEnabled<PlayerLunge>(selfEntity, false);
        }
        EndChargeAndRestoreMoveSpeed(ref state, selfEntity, ref meleeCombo);
    }

    private void EndChargeAndRestoreMoveSpeed(ref SystemState state, Entity selfEntity, ref PlayerMeleeCombo meleeCombo)
    {
        if (!meleeCombo.charging) return;
        meleeCombo.charging = false;
        meleeCombo.chargeSeconds = 0f;
        ScaleMoveSpeedBaseline(ref state, selfEntity, 1f / ChargeMoveSpeedMultiplier);
    }

    // While a roll or lunge drives moveSpeed per frame, the walk speed lives in its restore field; scale that instead.
    private void ScaleMoveSpeedBaseline(ref SystemState state, Entity selfEntity, float multiplier)
    {
        if (PlayerIsRolling(ref state, selfEntity))
        {
            RefRW<PlayerRoll> playerRoll = SystemAPI.GetComponentRW<PlayerRoll>(selfEntity);
            playerRoll.ValueRW.restoreMoveSpeed *= multiplier;
            return;
        }
        if (SystemAPI.IsComponentEnabled<PlayerLunge>(selfEntity))
        {
            RefRW<PlayerLunge> playerLunge = SystemAPI.GetComponentRW<PlayerLunge>(selfEntity);
            playerLunge.ValueRW.restoreMoveSpeed *= multiplier;
            return;
        }
        RefRW<Movement> movement = SystemAPI.GetComponentRW<Movement>(selfEntity);
        movement.ValueRW.moveSpeed *= multiplier;
    }

    private static void TickComboChainWindow(ref PlayerMeleeCombo meleeCombo, float deltaTime)
    {
        if (meleeCombo.step == 0) return;
        meleeCombo.chainWindowRemaining -= deltaTime;
        if (meleeCombo.chainWindowRemaining > 0f) return;
        meleeCombo.chainWindowRemaining = 0f;
        meleeCombo.step = 0;
    }

    // Unset sword slots keep the baker's DefaultAttack, whose range is 0.
    private static bool AttackIsAuthored(ref AttackLibraryBlob attackLibrary, DamageSource damageSource)
    {
        int attackIndex = (int)damageSource;
        return attackIndex > 0 && attackIndex < attackLibrary.attacks.Length
            && attackLibrary.attacks[attackIndex].range > 0f;
    }

    private static DamageSource ComboStepDamageSource(byte comboStep)
    {
        if (comboStep == 2) return DamageSource.SwordCombo2;
        if (comboStep == 3) return DamageSource.SwordCombo3;
        return DamageSource.SwordCombo1;
    }

    private static float ComboStepAnimationSpeed(byte comboStep)
    {
        if (comboStep == 2) return ComboStepTwoAnimationSpeed;
        if (comboStep == 3) return ComboStepThreeAnimationSpeed;
        return ComboStepOneAnimationSpeed;
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }
}
