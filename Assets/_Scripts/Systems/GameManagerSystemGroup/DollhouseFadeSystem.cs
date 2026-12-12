using Unity.Burst;
using Unity.Entities;

[UpdateInGroup(typeof(GameManagerSystemGroup))]
[UpdateAfter(typeof(DollhouseDecisionSystem))]
public partial struct DollhouseFadeSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<DollhouseFade>();
    }

    // Not Burst: unscaled time, because the world is slowing to a stop while the coat opens and scaled time would freeze the fade.
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new DollhouseFadeJob
        {
            unscaledDeltaSeconds = UnityEngine.Time.unscaledDeltaTime,
        }.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
[WithPresent(typeof(DollhouseHidden))]
public partial struct DollhouseFadeJob : IJobEntity
{
    public float unscaledDeltaSeconds;

    public void Execute(ref DollhouseFade dollhouseFade, EnabledRefRO<DollhouseHidden> dollhouseHiddenEnabled)
    {
        float steppedShown01 = DollhouseViewMath.StepFadeTowardsTarget(dollhouseFade.shown01, dollhouseHiddenEnabled.ValueRO, unscaledDeltaSeconds);
        if (steppedShown01 != dollhouseFade.shown01)
            dollhouseFade.shown01 = steppedShown01;
    }
}
