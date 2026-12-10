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
        EntityQuery candidateQuery = SystemAPI.QueryBuilder()
            .WithAll<LocalTransform, Health>()
            .WithNone<Player, PlayerImmune, Dead>()
            .Build();

        // The async gathers read transforms inside jobs, so the main thread never waits on transform writers here.
        NativeList<Entity> playerEntities = playerQuery.ToEntityListAsync(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle playerEntitiesHandle);
        NativeList<Entity> candidateEntities = candidateQuery.ToEntityListAsync(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle candidateEntitiesHandle);
        NativeList<LocalTransform> candidateTransforms = candidateQuery.ToComponentDataListAsync<LocalTransform>(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle candidateTransformsHandle);

        JobHandle gatheredHandle = JobHandle.CombineDependencies(
            playerEntitiesHandle, candidateEntitiesHandle, candidateTransformsHandle);

        state.Dependency = new PickNearestCombatTargetJob
        {
            playerEntities = playerEntities,
            candidateEntities = candidateEntities,
            candidateTransforms = candidateTransforms,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            combatTargetLookup = SystemAPI.GetComponentLookup<CombatTarget>(false),
            rangeSq = COMBAT_TARGET_RANGE * COMBAT_TARGET_RANGE,
        }.Schedule(JobHandle.CombineDependencies(state.Dependency, gatheredHandle));
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }

    [BurstCompile]
    private struct PickNearestCombatTargetJob : IJob
    {
        [ReadOnly] public NativeList<Entity> playerEntities;
        [ReadOnly] public NativeList<Entity> candidateEntities;
        [ReadOnly] public NativeList<LocalTransform> candidateTransforms;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        public ComponentLookup<CombatTarget> combatTargetLookup;
        public float rangeSq;

        public void Execute()
        {
            for (int playerIndex = 0; playerIndex < playerEntities.Length; playerIndex++)
            {
                Entity playerEntity = playerEntities[playerIndex];
                float3 playerPos = transformLookup[playerEntity].Position;

                Entity bestTarget = Entity.Null;
                float bestDistSq = float.MaxValue;

                for (int candidateIndex = 0; candidateIndex < candidateEntities.Length; candidateIndex++)
                {
                    float3 toCandidate = candidateTransforms[candidateIndex].Position - playerPos;
                    toCandidate.y = 0f;
                    float distSq = math.lengthsq(toCandidate);

                    if (distSq > rangeSq) continue;
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestTarget = candidateEntities[candidateIndex];
                    }
                }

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
}
