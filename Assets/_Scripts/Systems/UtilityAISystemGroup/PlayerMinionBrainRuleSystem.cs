using Unity.Burst;
using Unity.Entities;

// OS-D26: a player minion has no utility brain; it runs player orders and the minion reactions only. This is the one
// owner of that rule. Whatever switched UtilityBrain back on (the spawn-state reset, a save record, a tier or
// cutscene hand-back), it is off again before any motivation, awareness or scoring system runs this frame.
[BurstCompile]
[UpdateInGroup(typeof(UtilityAISystemGroup), OrderFirst = true)]
public partial struct PlayerMinionBrainRuleSystem : ISystem
{
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new SwitchOffPlayerMinionUtilityBrainJob().ScheduleParallel(state.Dependency);
    }
}

// The EnabledRefRW parameter makes UtilityBrain an enabled-only filter, so the job visits only player minions whose
// brain is wrongly on: on a normal frame it matches nothing.
[BurstCompile]
[WithAll(typeof(PlayerUnitBrain))]
public partial struct SwitchOffPlayerMinionUtilityBrainJob : IJobEntity
{
    public void Execute(EnabledRefRW<UtilityBrain> utilityBrainEnabled)
    {
        utilityBrainEnabled.ValueRW = false;
    }
}
