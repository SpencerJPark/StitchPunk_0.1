using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

/// <summary>
/// Finds the nearest damageable entity within range of the player each frame and maintains
/// CombatTarget on the player — enabled when a valid target is in range, disabled otherwise.
/// Combat targeting is deliberately kept separate from the interaction Target maintained by
/// PlayerTargetingSystem (attack button vs interact button).
///
/// "Damageable" = has Health, is alive (Dead present-but-disabled), is not the player itself,
/// and is not PlayerImmune (enabled). WithNone respects enableable state, so Dead/PlayerImmune
/// only exclude when enabled. Faction is not filtered — the player can hit anything with Health.
/// </summary>
[BurstCompile]
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
public partial struct PlayerCombatTargetingSystem : ISystem
{
    // Acquisition range — intentionally wider than a given AttackBlob.range so the player
    // locks on then steps into swing distance. Matches PlayerTargetingSystem.TARGET_RANGE.
    private const float COMBAT_TARGET_RANGE = 5f;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        EntityQuery playerQuery = SystemAPI.QueryBuilder()
            .WithAll<Player, LocalTransform>()
            .WithPresent<CombatTarget>()
            .Build();

        if (playerQuery.IsEmptyIgnoreFilter) return;
        Entity playerEntity = playerQuery.GetSingletonEntity();

        // Single-threaded so chunks are visited in query order and ties resolve as the old main-thread loop did.
        NativeReference<NearestCandidate> nearestCandidate = new NativeReference<NearestCandidate>(state.WorldUpdateAllocator);
        nearestCandidate.Value = new NearestCandidate { entity = Entity.Null, distanceSquared = float.MaxValue };

        JobHandle scanHandle = new ScanForNearestCombatTargetJob
        {
            playerEntity = playerEntity,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            nearestCandidate = nearestCandidate,
            rangeSq = COMBAT_TARGET_RANGE * COMBAT_TARGET_RANGE,
        }.Schedule(state.Dependency);

        state.Dependency = new WriteCombatTargetJob
        {
            playerEntity = playerEntity,
            nearestCandidate = nearestCandidate,
            combatTargetLookup = SystemAPI.GetComponentLookup<CombatTarget>(false),
        }.Schedule(scanHandle);
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }

    private struct NearestCandidate
    {
        public Entity entity;
        public float distanceSquared;
    }

    [BurstCompile]
    [WithAll(typeof(Health))]
    [WithNone(typeof(Player), typeof(PlayerImmune), typeof(Dead))]
    private partial struct ScanForNearestCombatTargetJob : IJobEntity
    {
        public Entity playerEntity;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        public NativeReference<NearestCandidate> nearestCandidate;
        public float rangeSq;

        public void Execute(Entity candidateEntity, in LocalTransform candidateTransform)
        {
            float3 toCandidate = candidateTransform.Position - transformLookup[playerEntity].Position;
            toCandidate.y = 0f;
            float distSq = math.lengthsq(toCandidate);

            if (distSq > rangeSq) return;
            if (distSq < nearestCandidate.Value.distanceSquared)
            {
                nearestCandidate.Value = new NearestCandidate { entity = candidateEntity, distanceSquared = distSq };
            }
        }
    }

    [BurstCompile]
    private struct WriteCombatTargetJob : IJob
    {
        public Entity playerEntity;
        [ReadOnly] public NativeReference<NearestCandidate> nearestCandidate;
        public ComponentLookup<CombatTarget> combatTargetLookup;

        public void Execute()
        {
            Entity bestTarget = nearestCandidate.Value.entity;
            if (bestTarget != Entity.Null)
            {
                combatTargetLookup[playerEntity] = new CombatTarget { entity = bestTarget };
                combatTargetLookup.SetComponentEnabled(playerEntity, true);
            }
            else
            {
                combatTargetLookup.SetComponentEnabled(playerEntity, false);
            }
        }
    }
}
