using DotsAnimationToolkit;
using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Gives every unit one level of detail from its distance to the focus and the zoom (UnitBodyLodRules), and writes it
// where the two packages read it: the animation sample rate, the ground-probe rate and the mover's cheap wall check.
// After the tier pass so the Crowd tier's cheap wall check is decided in one place. The player is left at full detail.
[BurstCompile]
[UpdateInGroup(typeof(TerrainSystemGroup))]
[UpdateAfter(typeof(SimulationTierAssignmentSystem))]
public partial struct UnitBodyLodSystem : ISystem
{
    private EntityQuery navFocusQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        navFocusQuery = SystemAPI.QueryBuilder().WithAll<TerrainNavFocus>().Build();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // Scenes without terrain streaming have no nav focus; the player is the centre there.
        Entity focusEntity;
        if (navFocusQuery.IsEmptyIgnoreFilter)
        {
            focusEntity = SystemAPI.GetSingletonEntity<Player>();
        }
        else
        {
            NativeArray<Entity> navFocusEntities = navFocusQuery.ToEntityArray(Allocator.Temp);
            focusEntity = navFocusEntities[0];
            navFocusEntities.Dispose();
        }

        float strategicMix01 = 0f;
        if (SystemAPI.TryGetSingleton<SimulationViewState>(out SimulationViewState viewState))
            strategicMix01 = viewState.strategicMix01;

        // The focus position is read inside a job, so this system never stops the main thread for a LocalTransform writer.
        NativeReference<float3> focusPosition = new NativeReference<float3>(state.WorldUpdateAllocator);
        state.Dependency = new ReadFocusPositionJob
        {
            focusEntity = focusEntity,
            localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            focusPosition = focusPosition,
        }.Schedule(state.Dependency);

        // Single-threaded on purpose: a few bytes a unit, and waking every worker for it costs more than the work.
        state.Dependency = new UnitBodyLodJob
        {
            focusPosition = focusPosition,
            levelFromStrategicMix = UnitBodyLodRules.LevelFromStrategicMix(strategicMix01),
            crowdAgentLookup = SystemAPI.GetComponentLookup<CrowdAgent>(true),
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
public struct ReadFocusPositionJob : IJob
{
    public Entity focusEntity;
    [ReadOnly] public ComponentLookup<LocalTransform> localTransformLookup;
    public NativeReference<float3> focusPosition;

    public void Execute()
    {
        focusPosition.Value = localTransformLookup.TryGetComponent(focusEntity, out LocalTransform focusTransform)
            ? focusTransform.Position
            : float3.zero;
    }
}

[BurstCompile]
[WithAll(typeof(Unit))]
[WithNone(typeof(Player))]
public partial struct UnitBodyLodJob : IJobEntity
{
    [ReadOnly] public NativeReference<float3> focusPosition;
    public byte levelFromStrategicMix;
    [ReadOnly] public ComponentLookup<CrowdAgent> crowdAgentLookup;

    public void Execute(Entity unitEntity, in LocalTransform unitTransform, ref AnimLod animLod, ref Gravity gravity,
        ref Movement movement)
    {
        float2 offsetFromFocus = unitTransform.Position.xz - focusPosition.Value.xz;
        byte level = UnitBodyLodRules.Level(math.lengthsq(offsetFromFocus), levelFromStrategicMix);

        animLod.level = level;
        gravity.groundProbeEveryNthUpdate = UnitBodyLodRules.GroundProbeEveryNthUpdate(level);

        bool inCrowdTier = crowdAgentLookup.HasComponent(unitEntity) && crowdAgentLookup.IsComponentEnabled(unitEntity);
        movement.usesNavGridCollisionOnly = inCrowdTier || level >= UnitBodyLodRules.CheapWallCollisionFromLevel;
    }
}
