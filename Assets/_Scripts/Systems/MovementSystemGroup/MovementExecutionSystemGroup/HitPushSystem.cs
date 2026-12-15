using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Applies the short ease-out shove a hit leaves behind (PlayerCombat_System §3.1). HitFeedbackSystem writes
// velocity = direction * (2 * distance / pushSeconds); the linear ease here integrates back to exactly `distance`.
// Runs after UnitMoverSystem like PlayerBodyBlockSystem; the two touch different concerns, so no order between them.
[BurstCompile]
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
[UpdateAfter(typeof(UnitMoverSystem))]
[RequireMatchingQueriesForUpdate]
public partial struct HitPushSystem : ISystem
{
    private const float DEFAULT_PUSH_SECONDS = 0.12f;

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        if (deltaTime <= 0f) return;

        float pushSeconds = DEFAULT_PUSH_SECONDS;
        if (SystemAPI.TryGetSingleton(out HitFeedbackConfig hitFeedbackConfig) && hitFeedbackConfig.pushSeconds > 0f)
            pushSeconds = hitFeedbackConfig.pushSeconds;

        HitPushJob job = new HitPushJob
        {
            deltaTime = deltaTime,
            pushSeconds = pushSeconds,
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            playerRollLookup = SystemAPI.GetComponentLookup<PlayerRoll>(true),
            hitStopLookup = SystemAPI.GetComponentLookup<HitStop>(true),
        };

        if (SystemAPI.TryGetSingleton(out NavGridConfig navGridConfig)
            && SystemAPI.TryGetSingleton(out NavGridCostMap navGridCostMap)
            && SystemAPI.TryGetSingleton(out NavGridSettings navGridSettings)
            && navGridCostMap.costs.IsCreated)
        {
            job.hasNavGrid = true;
            job.navGridCosts = navGridCostMap.costs;
            job.navGridWidth = navGridConfig.width;
            job.navGridHeight = navGridConfig.height;
            job.navGridCellSize = navGridConfig.cellSize;
            job.navGridOrigin = navGridConfig.gridOrigin;
            job.navGridWallCost = navGridSettings.wallCost;
        }

        state.Dependency = job.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(HitPush))]
public partial struct HitPushJob : IJobEntity
{
    public float deltaTime;
    public float pushSeconds;
    [ReadOnly] public ComponentLookup<Dead> deadLookup;
    [ReadOnly] public ComponentLookup<PlayerRoll> playerRollLookup;
    [ReadOnly] public ComponentLookup<HitStop> hitStopLookup;

    public bool hasNavGrid;
    [ReadOnly] public NativeArray<byte> navGridCosts;
    public int navGridWidth;
    public int navGridHeight;
    public float navGridCellSize;
    public float3 navGridOrigin;
    public byte navGridWallCost;

    public void Execute(Entity unitEntity, ref LocalTransform unitTransform, ref HitPush hitPush,
        EnabledRefRW<HitPush> hitPushEnabled)
    {
        bool shoveSuppressed = ComponentIsEnabled(in deadLookup, unitEntity)
            || ComponentIsEnabled(in playerRollLookup, unitEntity)
            || ComponentIsEnabled(in hitStopLookup, unitEntity);

        if (!shoveSuppressed)
        {
            float easeFactor = math.saturate(hitPush.remaining / pushSeconds);
            float3 step = new float3(hitPush.velocity.x, 0f, hitPush.velocity.z) * (easeFactor * deltaTime);
            // Same wall rule as UnitMoverSystem: only a step that enters a wall cell is refused.
            if (!hasNavGrid || NavGridStepIsAllowed(unitTransform.Position, step))
                unitTransform.Position += step;
        }

        // A hit-stop (0.05–0.12 s) is about as long as the push itself; ticking through it would swallow the push.
        if (ComponentIsEnabled(in hitStopLookup, unitEntity)) return;

        hitPush.remaining -= deltaTime;
        if (hitPush.remaining <= 0f)
            hitPushEnabled.ValueRW = false;
    }

    private bool NavGridStepIsAllowed(float3 currentPosition, float3 step)
    {
        if (PathfindingUtils.IsWalkable(currentPosition + step, navGridWidth, navGridHeight, navGridCosts,
                navGridCellSize, navGridOrigin, navGridWallCost))
            return true;
        // Already inside a wall: let the shove carry them out rather than pin them.
        return !PathfindingUtils.IsWalkable(currentPosition, navGridWidth, navGridHeight, navGridCosts,
            navGridCellSize, navGridOrigin, navGridWallCost);
    }

    private static bool ComponentIsEnabled<TComponent>(in ComponentLookup<TComponent> lookup, Entity entity)
        where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        return lookup.HasComponent(entity) && lookup.IsComponentEnabled(entity);
    }
}
