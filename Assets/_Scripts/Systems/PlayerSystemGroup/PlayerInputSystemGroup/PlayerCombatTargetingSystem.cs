using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

/// <summary>
/// Picks the sword-assist target: the best-scored hostile in front of the player's aim, and maintains
/// CombatTarget on the player — enabled when one is found, disabled otherwise.
/// Separate from the interaction Target maintained by PlayerTargetingSystem (attack vs interact button).
///
/// Candidates = Health, alive (Dead present-but-disabled), not the player. WithNone respects enableable
/// state, so Dead/PlayerImmune/Minion only exclude when enabled. Own-faction, Workstation and Caravan are excluded too.
/// </summary>
[BurstCompile]
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
[UpdateAfter(typeof(PlayerAimSystem))]
public partial struct PlayerCombatTargetingSystem : ISystem
{
    private const float FALLBACK_ASSIST_RANGE = 5f;
    private const float FALLBACK_ASSIST_HALF_ANGLE_DEGREES = 60f;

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
        float assistRange = FALLBACK_ASSIST_RANGE;
        float assistHalfAngleDegrees = FALLBACK_ASSIST_HALF_ANGLE_DEGREES;
        if (SystemAPI.HasComponent<PlayerCombatSettings>(playerEntity))
        {
            PlayerCombatSettings combatSettings = SystemAPI.GetComponent<PlayerCombatSettings>(playerEntity);
            assistRange = combatSettings.swordAssistRange;
            assistHalfAngleDegrees = combatSettings.swordAssistHalfAngleDegrees;
        }

        float3 aimDirection = new float3(0f, 0f, 1f);
        if (SystemAPI.HasComponent<AimDirection>(playerEntity))
        {
            aimDirection = SystemAPI.GetComponent<AimDirection>(playerEntity).direction;
        }

        bool playerHasFaction = SystemAPI.HasComponent<Faction>(playerEntity);
        FactionType playerFactionType = playerHasFaction ? SystemAPI.GetComponent<Faction>(playerEntity).factionType : default;

        NativeReference<NearestCandidate> nearestCandidate = new NativeReference<NearestCandidate>(state.WorldUpdateAllocator);
        nearestCandidate.Value = new NearestCandidate { entity = Entity.Null, score = float.MaxValue };

        JobHandle scanHandle = new ScanForNearestCombatTargetJob
        {
            playerEntity = playerEntity,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            factionLookup = SystemAPI.GetComponentLookup<Faction>(true),
            nearestCandidate = nearestCandidate,
            aimDirection = aimDirection,
            assistRange = assistRange,
            assistHalfAngleDegrees = assistHalfAngleDegrees,
            playerHasFaction = playerHasFaction,
            playerFactionType = playerFactionType,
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
        public float score;
    }

    [BurstCompile]
    [WithAll(typeof(Health))]
    [WithNone(typeof(Player), typeof(PlayerImmune), typeof(Dead), typeof(Minion), typeof(Workstation), typeof(Caravan))]
    private partial struct ScanForNearestCombatTargetJob : IJobEntity
    {
        public Entity playerEntity;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        [ReadOnly] public ComponentLookup<Faction> factionLookup;
        public NativeReference<NearestCandidate> nearestCandidate;
        public float3 aimDirection;
        public float assistRange;
        public float assistHalfAngleDegrees;
        public bool playerHasFaction;
        public FactionType playerFactionType;

        public void Execute(Entity candidateEntity, in LocalTransform candidateTransform)
        {
            if (playerHasFaction && factionLookup.HasComponent(candidateEntity)
                && factionLookup[candidateEntity].factionType == playerFactionType) return;

            float score = PlayerCombatRules.ScoreAssistTarget(
                transformLookup[playerEntity].Position, aimDirection, candidateTransform.Position,
                assistRange, assistHalfAngleDegrees);

            if (score < nearestCandidate.Value.score)
            {
                nearestCandidate.Value = new NearestCandidate { entity = candidateEntity, score = score };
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
