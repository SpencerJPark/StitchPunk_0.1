using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

// A parried AI unit (Staggered, enabled by PlayerDamageRulesSystem, ticked off by HitFeedbackTickSystem) loses its
// action and stands still until the stagger ends. Before ActionExecutionSystemGroup so the interrupt raised here is
// torn down by BehaviorInterruptSystem and BehaviorExecutionSystem never advances the unit while it is staggered.
[BurstCompile]
[UpdateInGroup(typeof(StateMachineSystemGroup))]
[UpdateBefore(typeof(ActionExecutionSystemGroup))]
public partial struct StaggerSystem : ISystem
{
    private const int INITIAL_STAGGERED_UNIT_CAPACITY = 32;

    // Units whose first staggered frame has already raised the interrupt; pruned when their stagger ends.
    private NativeHashSet<Entity> unitsAlreadyInterruptedByStagger;
    private ComponentLookup<Staggered>     staggeredLookup;
    private ComponentLookup<AttackRequest> attackRequestLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        unitsAlreadyInterruptedByStagger = new NativeHashSet<Entity>(INITIAL_STAGGERED_UNIT_CAPACITY, Allocator.Persistent);
        staggeredLookup     = state.GetComponentLookup<Staggered>(true);
        attackRequestLookup = state.GetComponentLookup<AttackRequest>(false);
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state)
    {
        state.CompleteDependency();
        if (unitsAlreadyInterruptedByStagger.IsCreated)
            unitsAlreadyInterruptedByStagger.Dispose();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        staggeredLookup.Update(ref state);
        attackRequestLookup.Update(ref state);

        state.Dependency = new ForgetUnitsWhoseStaggerEndedJob
        {
            unitsAlreadyInterruptedByStagger = unitsAlreadyInterruptedByStagger,
            staggeredLookup                  = staggeredLookup,
        }.Schedule(state.Dependency);

        // Single-threaded: the job adds to a plain NativeHashSet. Staggered units are a handful at most.
        state.Dependency = new HoldStaggeredUnitJob
        {
            unitsAlreadyInterruptedByStagger = unitsAlreadyInterruptedByStagger,
            attackRequestLookup              = attackRequestLookup,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
public struct ForgetUnitsWhoseStaggerEndedJob : IJob
{
    public NativeHashSet<Entity> unitsAlreadyInterruptedByStagger;
    [ReadOnly] public ComponentLookup<Staggered> staggeredLookup;

    public void Execute()
    {
        if (unitsAlreadyInterruptedByStagger.IsEmpty) return;

        NativeArray<Entity> rememberedUnits = unitsAlreadyInterruptedByStagger.ToNativeArray(Allocator.Temp);
        for (int unitIndex = 0; unitIndex < rememberedUnits.Length; unitIndex++)
        {
            Entity rememberedUnit = rememberedUnits[unitIndex];
            bool stillStaggered = staggeredLookup.HasComponent(rememberedUnit)
                && staggeredLookup.IsComponentEnabled(rememberedUnit);
            if (!stillStaggered)
                unitsAlreadyInterruptedByStagger.Remove(rememberedUnit);
        }
        rememberedUnits.Dispose();
    }
}

// The query matches exactly the units BehaviorInterruptJob can tear down (StateMachine + ActionInterruptRequest).
// Dead units keep running their death behaviour; the player and cutscene actors are never staggered here.
[BurstCompile]
[WithAll(typeof(Staggered))]
[WithNone(typeof(Player), typeof(Dead), typeof(CutsceneActor))]
[WithPresent(typeof(ActionInterruptRequest), typeof(MeleeWindUp))]
public partial struct HoldStaggeredUnitJob : IJobEntity
{
    public NativeHashSet<Entity> unitsAlreadyInterruptedByStagger;
    public ComponentLookup<AttackRequest> attackRequestLookup;

    public void Execute(
        Entity                               unit,
        ref StateMachine                     stateMachine,
        EnabledRefRW<ActionInterruptRequest> actionInterruptRequestEnabled,
        EnabledRefRW<MeleeWindUp>            meleeWindUpEnabled)
    {
        bool isFirstStaggeredFrame = unitsAlreadyInterruptedByStagger.Add(unit);
        if (isFirstStaggeredFrame)
        {
            // The real teardown: interruption cleanup, halted pathing, RangedAim off, options cleared, reset to Idle.
            actionInterruptRequestEnabled.ValueRW = true;
        }
        else
        {
            // Anything live now was started by WinnerSelection this frame and never executed, so there is nothing
            // to clean up; resetting directly skips running a never-started behaviour's interruptionCleanup.
            StateMachineTransitions.ResetToIdle(ref stateMachine);
            StateMachineTransitions.ClearPending(ref stateMachine);
        }

        // The swing in flight never lands and its telegraph clears; not every staggerable unit carries AttackRequest.
        if (attackRequestLookup.HasComponent(unit))
            attackRequestLookup.SetComponentEnabled(unit, false);
        meleeWindUpEnabled.ValueRW = false;
    }
}
