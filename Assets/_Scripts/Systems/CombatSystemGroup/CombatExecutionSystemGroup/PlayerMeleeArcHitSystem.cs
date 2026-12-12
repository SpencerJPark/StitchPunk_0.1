using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Player sword/arc melee: when the swing's Attack anim event fires (or hitTime times out) every
// Health-bearing living entity inside the arc takes a DamageEvent. Friendly fire is on (PC-D10).
// Runs UpdateBefore AttackRequestSystem so this synchronous main-thread write to DamageBus.raw never
// overlaps the parallel melee enqueue job (same reasoning as HazardZoneSystem).
[BurstCompile]
[UpdateInGroup(typeof(CombatExecutionSystemGroup))]
[UpdateBefore(typeof(AttackRequestSystem))]
public partial struct PlayerMeleeArcHitSystem : ISystem
{
    private const float DEFAULT_ARC_HALF_ANGLE_DEGREES = 70f;

    private EntityQuery arcCandidateQuery;
    private ComponentLookup<Dead>              deadLookup;
    private BufferLookup<AnimEventOutput>      animEventOutputLookup;
    private ComponentLookup<AnimEventsPending> animEventsPendingLookup;
    private ComponentLookup<UnitData>          unitDataLookup;
    private ComponentLookup<PlayerCombatSettings> combatSettingsLookup;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<AttackLibrary>();
        state.RequireForUpdate<DamageBus>();

        arcCandidateQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Health, LocalTransform>()
            .Build(ref state);

        deadLookup              = state.GetComponentLookup<Dead>(true);
        animEventOutputLookup   = state.GetBufferLookup<AnimEventOutput>(true);
        animEventsPendingLookup = state.GetComponentLookup<AnimEventsPending>(true);
        unitDataLookup          = state.GetComponentLookup<UnitData>(true);
        combatSettingsLookup    = state.GetComponentLookup<PlayerCombatSettings>(true);
    }

    public void OnUpdate(ref SystemState state)
    {
        deadLookup.Update(ref state);
        animEventOutputLookup.Update(ref state);
        animEventsPendingLookup.Update(ref state);
        unitDataLookup.Update(ref state);
        combatSettingsLookup.Update(ref state);

        BlobAssetReference<AttackLibraryBlob> attackLibrary = SystemAPI.GetSingleton<AttackLibrary>().library;
        float deltaTime = SystemAPI.Time.DeltaTime;

        foreach ((RefRW<PlayerMeleeArcSwing> swingRef, RefRO<LocalTransform> playerTransform,
                  EnabledRefRW<PlayerMeleeArcSwing> playerMeleeArcSwingEnabled, Entity playerEntity) in
            SystemAPI.Query<RefRW<PlayerMeleeArcSwing>, RefRO<LocalTransform>, EnabledRefRW<PlayerMeleeArcSwing>>()
                .WithAll<Player>()
                .WithEntityAccess())
        {
            PlayerMeleeArcSwing swing = swingRef.ValueRO;
            if (swing.hitFired)
            {
                playerMeleeArcSwingEnabled.ValueRW = false;
                continue;
            }

            int attackIndex = (int)swing.damageSource;
            if (attackIndex <= 0 || attackIndex >= attackLibrary.Value.attacks.Length)
            {
                playerMeleeArcSwingEnabled.ValueRW = false;
                continue;
            }
            ref AttackBlob attackBlob = ref attackLibrary.Value.attacks[attackIndex];

            swing.elapsed += deltaTime;

            // hitTime is only the timeout fallback; the clip's Attack event decides hit timing.
            uint attackAnimationKey = ResolveAttackAnimationKey(ref state, playerEntity, swing.damageSource);
            bool attackEventFired   = HasAttackAnimationEventFired(playerEntity, attackAnimationKey);
            bool timedOut           = swing.elapsed >= attackBlob.hitTime;
            if (!attackEventFired && !timedOut)
            {
                swingRef.ValueRW = swing;
                continue;
            }

            float halfAngleDegrees = DEFAULT_ARC_HALF_ANGLE_DEGREES;
            if (combatSettingsLookup.TryGetComponent(playerEntity, out PlayerCombatSettings combatSettings)
                && combatSettings.swordArcHalfAngleDegrees > 0f)
                halfAngleDegrees = combatSettings.swordArcHalfAngleDegrees;

            bool anythingHit = EnqueueArcHits(
                ref state, playerEntity, playerTransform.ValueRO.Position, in swing, in attackBlob, halfAngleDegrees);

            if (!anythingHit)
            {
                EntityCommandBuffer whiffEcb = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged);
                SoundUtil.PlayOn(ref whiffEcb, SoundType.AttackSwing, playerEntity);
            }

            swing.hitFired       = true;
            swingRef.ValueRW     = swing;
            playerMeleeArcSwingEnabled.ValueRW = false;
        }
    }

    private bool EnqueueArcHits(
        ref SystemState state, Entity playerEntity, float3 playerPosition,
        in PlayerMeleeArcSwing swing, in AttackBlob attackBlob, float halfAngleDegrees)
    {
        NativeQueue<DamageEvent> damageQueue = SystemAPI.GetSingleton<DamageBus>().raw;

        NativeArray<Entity>         candidateEntities   = arcCandidateQuery.ToEntityArray(Allocator.Temp);
        NativeArray<LocalTransform> candidateTransforms = arcCandidateQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);

        float rangeSq   = attackBlob.range * attackBlob.range;
        bool  anythingHit = false;

        for (int candidateIndex = 0; candidateIndex < candidateEntities.Length; candidateIndex++)
        {
            Entity candidate = candidateEntities[candidateIndex];
            if (candidate == playerEntity || EntityUtils.IsDead(in deadLookup, candidate))
                continue;

            float3 candidatePosition = candidateTransforms[candidateIndex].Position;
            float  deltaX            = candidatePosition.x - playerPosition.x;
            float  deltaZ            = candidatePosition.z - playerPosition.z;
            float  distanceSq        = deltaX * deltaX + deltaZ * deltaZ;
            if (distanceSq > rangeSq)
                continue;

            if (!PlayerCombatRules.IsInFrontArc(in playerPosition, in swing.direction, in candidatePosition, halfAngleDegrees))
                continue;

            damageQueue.Enqueue(new DamageEvent
            {
                targetEntity    = candidate,
                sourceEntity    = playerEntity,
                damageSource    = swing.damageSource,
                damageAmount    = attackBlob.damageAmount,
                distance        = math.sqrt(distanceSq),
                ragdollForce    = attackBlob.ragdollForce,
                launchForceY    = attackBlob.launchForceY,
                launchForceX    = attackBlob.launchForceX,
                flailIntensity  = attackBlob.flailIntensity,
                spin            = attackBlob.spin,
                restitution     = attackBlob.restitution,
                damageBehaviour = attackBlob.damageBehaviour,
                sourcePosition  = playerPosition,
                range           = attackBlob.range,
            });
            anythingHit = true;
        }

        return anythingHit;
    }

    // Match by playing animation key, not a fixed layer, so an attack on any layer still lands.
    private uint ResolveAttackAnimationKey(ref SystemState state, Entity playerEntity, DamageSource damageSource)
    {
        if (!unitDataLookup.TryGetComponent(playerEntity, out UnitData playerUnitData)
            || !SystemAPI.TryGetSingleton<UnitDataLibrary>(out UnitDataLibrary unitDataLibrary))
            return 0;

        BlobAssetReference<UnitLibraryBlob> unitLibrary = unitDataLibrary.library;
        int unitIndex = unitLibrary.Value.FindByUnitType(playerUnitData.unitType);
        if (unitIndex < 0)
            return 0;

        ref UnitDataBlob unitBlob = ref unitLibrary.Value.units[unitIndex];
        // The sword sources are not in the player's UnitSO attack map; PlayerAttackSystem plays the first attack's clip for every step.
        DamageSource clipSource = damageSource;
        if (AIUtils.GetActionByAttack(ref unitBlob, damageSource) == ActionType.Idle && unitBlob.attacks.Length > 0)   // Idle = not in the map
            clipSource = unitBlob.attacks[0].attack;
        ActionType actionType = AIUtils.GetActionByAttack(ref unitBlob, clipSource);
        return AIUtils.GetAnimationKeyByAction(ref unitBlob, actionType);
    }

    private bool HasAttackAnimationEventFired(Entity playerEntity, uint attackAnimationKey)
    {
        if (attackAnimationKey == 0
            || !animEventsPendingLookup.HasComponent(playerEntity)
            || !animEventsPendingLookup.IsComponentEnabled(playerEntity)
            || !animEventOutputLookup.HasBuffer(playerEntity))
            return false;

        DynamicBuffer<AnimEventOutput> playerEvents = animEventOutputLookup[playerEntity];
        for (int eventIndex = 0; eventIndex < playerEvents.Length; eventIndex++)
        {
            if (playerEvents[eventIndex].eventKey == AnimEvents.Attack
                && playerEvents[eventIndex].animationKey == attackAnimationKey)
                return true;
        }
        return false;
    }
}
