using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Moves bullets in a straight XZ line and runs the shared swept hit test (SmartHumanAI H5-D4/D6); friendly fire is on (RC-D1).
// Same main-thread DamageBus write as ThrownItemHitSystem: ItemSystemGroup runs before every parallel raw producer.
[BurstCompile]
[UpdateInGroup(typeof(ThrownItemSystemGroup))]
[UpdateAfter(typeof(ThrownItemHitSystem))]
public partial struct ProjectileFlightSystem : ISystem
{
    private ComponentLookup<Dead> deadLookup;
    private ComponentLookup<DodgeInvulnerable> dodgeInvulnerableLookup;
    private ComponentLookup<ExtraHitRadius> extraHitRadiusLookup;
    private ComponentLookup<HurtInvulnerable> hurtInvulnerableLookup;

    private const float PlanarDirectionEpsilonSquared = 1e-6f;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<DamageBus>();
        state.RequireForUpdate<AttackLibrary>();
        state.RequireForUpdate<Projectile>();
        deadLookup = state.GetComponentLookup<Dead>(true);
        dodgeInvulnerableLookup = state.GetComponentLookup<DodgeInvulnerable>(true);
        extraHitRadiusLookup = state.GetComponentLookup<ExtraHitRadius>(true);
        hurtInvulnerableLookup = state.GetComponentLookup<HurtInvulnerable>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        deadLookup.Update(ref state);
        dodgeInvulnerableLookup.Update(ref state);
        extraHitRadiusLookup.Update(ref state);
        hurtInvulnerableLookup.Update(ref state);

        float deltaTime = SystemAPI.Time.DeltaTime;
        BlobAssetReference<AttackLibraryBlob> attackLibrary = SystemAPI.GetSingleton<AttackLibrary>().library;
        NativeQueue<DamageEvent> damageQueue = SystemAPI.GetSingleton<DamageBus>().raw;

        NativeList<ProjectileHitCandidate> candidates = new NativeList<ProjectileHitCandidate>(64, state.WorldUpdateAllocator);
        foreach ((RefRO<LocalTransform> transform, Entity entity) in
            SystemAPI.Query<RefRO<LocalTransform>>()
                .WithAll<Health>()
                .WithEntityAccess())
        {
            if (EntityUtils.IsDead(in deadLookup, entity)) continue;
            if (dodgeInvulnerableLookup.HasComponent(entity) && dodgeInvulnerableLookup.IsComponentEnabled(entity)) continue;
            if (hurtInvulnerableLookup.HasComponent(entity) && hurtInvulnerableLookup.IsComponentEnabled(entity)) continue;
            extraHitRadiusLookup.TryGetComponent(entity, out ExtraHitRadius extraHitRadius);
            candidates.Add(new ProjectileHitCandidate { entity = entity, position = transform.ValueRO.Position, extraRadius = extraHitRadius.metres });
        }
        NativeArray<ProjectileHitCandidate> candidateArray = candidates.AsArray();

        foreach ((RefRW<LocalTransform> transform,
                  RefRW<Projectile> projectile,
                  EnabledRefRW<Despawn> despawnEnabled) in
            SystemAPI.Query<RefRW<LocalTransform>, RefRW<Projectile>, EnabledRefRW<Despawn>>()
                .WithPresent<Despawn>())
        {
            if (despawnEnabled.ValueRO) continue;

            float3 previousPosition = transform.ValueRO.Position;
            float3 currentPosition  = previousPosition + projectile.ValueRO.velocity * deltaTime;
            transform.ValueRW.Position = currentPosition;

            if (!ProjectileHitUtils.FindFirstHitAlongSegment(
                    previousPosition, currentPosition, projectile.ValueRO.radius,
                    projectile.ValueRO.shooter, projectile.ValueRO.origin,
                    candidateArray, out int hitCandidateIndex, out float hitFraction))
                continue;

            ProjectileHitCandidate victim = candidateArray[hitCandidateIndex];
            float3 hitPoint = math.lerp(previousPosition, currentPosition, hitFraction);

            if (TryDeflectOffParryingPlayer(ref state, in victim, in hitPoint, ref projectile.ValueRW))
            {
                transform.ValueRW.Position = hitPoint;
                continue;
            }

            despawnEnabled.ValueRW = true;

            int attackIndex = (int)projectile.ValueRO.damageSource;
            if (attackIndex <= 0 || attackIndex >= attackLibrary.Value.attacks.Length) continue;
            ref AttackBlob attackBlob = ref attackLibrary.Value.attacks[attackIndex];

            damageQueue.Enqueue(new DamageEvent
            {
                targetEntity    = victim.entity,
                sourceEntity    = projectile.ValueRO.shooter,
                damageSource    = projectile.ValueRO.damageSource,
                damageAmount    = attackBlob.damageAmount,
                distance        = math.distance(hitPoint.xz, victim.position.xz),
                ragdollForce    = attackBlob.ragdollForce,
                launchForceY    = attackBlob.launchForceY,
                launchForceX    = attackBlob.launchForceX,
                flailIntensity  = attackBlob.flailIntensity,
                spin            = attackBlob.spin,
                restitution     = attackBlob.restitution,
                damageBehaviour = DamageBehaviour.SinlgeTarget,
                sourcePosition  = hitPoint,
                range           = 0f,
            });
        }
    }

    // Bullet deflect (PlayerCombat_System.md §3.4): a frontal hit inside the parry window sends the bullet back at its
    // shooter's current position, owned by the player, so friendly fire applies to whoever is in its new path.
    private bool TryDeflectOffParryingPlayer(ref SystemState state, in ProjectileHitCandidate victim, in float3 hitPoint,
        ref Projectile projectile)
    {
        Entity player = victim.entity;
        if (!SystemAPI.HasComponent<Player>(player) || !SystemAPI.HasComponent<PlayerCombatSettings>(player)) return false;
        if (!SystemAPI.HasComponent<PlayerParry>(player) || !SystemAPI.IsComponentEnabled<PlayerParry>(player)) return false;

        PlayerCombatSettings settings = SystemAPI.GetComponent<PlayerCombatSettings>(player);
        if (!PlayerCombatRules.IsParryActive(SystemAPI.GetComponent<PlayerParry>(player).elapsed, settings.parryWindowSeconds))
            return false;

        float3 incomingVelocity = projectile.velocity;
        float2 incomingPlanar = incomingVelocity.xz;
        if (math.lengthsq(incomingPlanar) < PlanarDirectionEpsilonSquared) return false;
        float2 incomingDirection = math.normalize(incomingPlanar);

        float3 playerPosition = victim.position;
        float3 playerForward = ResolvePlayerForward(ref state, player);
        float3 pointTheBulletCameFrom = playerPosition - new float3(incomingDirection.x, 0f, incomingDirection.y);
        if (!PlayerCombatRules.IsInFrontArc(playerPosition, playerForward, pointTheBulletCameFrom,
                settings.parryFrontHalfAngleDegrees))
            return false;

        Entity oldShooter = projectile.shooter;
        float deflectedSpeed = math.length(incomingVelocity) * settings.bulletDeflectSpeedMultiplier;
        float3 deflectedVelocity = -incomingVelocity * settings.bulletDeflectSpeedMultiplier;
        if (oldShooter != Entity.Null && SystemAPI.HasComponent<LocalTransform>(oldShooter))
        {
            float2 toShooter = SystemAPI.GetComponent<LocalTransform>(oldShooter).Position.xz - hitPoint.xz;
            if (math.lengthsq(toShooter) > PlanarDirectionEpsilonSquared)
            {
                float2 toShooterDirection = math.normalize(toShooter);
                deflectedVelocity = new float3(toShooterDirection.x, 0f, toShooterDirection.y) * deflectedSpeed;
            }
        }

        projectile.velocity = deflectedVelocity;
        projectile.shooter  = player;
        projectile.origin   = hitPoint;

        if (SystemAPI.HasComponent<ParryLanded>(player))
        {
            SystemAPI.SetComponent(player, new ParryLanded { attacker = oldShooter });
            SystemAPI.SetComponentEnabled<ParryLanded>(player, true);
        }
        return true;
    }

    private float3 ResolvePlayerForward(ref SystemState state, Entity player)
    {
        if (SystemAPI.HasComponent<AimDirection>(player))
        {
            float3 aim = SystemAPI.GetComponent<AimDirection>(player).direction;
            if (math.lengthsq(aim.xz) > PlanarDirectionEpsilonSquared) return aim;
        }
        return SystemAPI.HasComponent<LocalTransform>(player)
            ? SystemAPI.GetComponent<LocalTransform>(player).Forward()
            : new float3(0f, 0f, 1f);
    }
}
