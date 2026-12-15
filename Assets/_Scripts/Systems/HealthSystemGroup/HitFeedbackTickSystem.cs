using Unity.Burst;
using Unity.Entities;

// Counts the hit-feedback timers down and disables them. HitPush is owned by HitPushSystem, not ticked here.
[BurstCompile]
[UpdateInGroup(typeof(HealthSystemGroup))]
[RequireMatchingQueriesForUpdate]
public partial struct HitFeedbackTickSystem : ISystem
{
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        state.Dependency = new TickHitFlashJob { deltaTime = deltaTime }.ScheduleParallel(state.Dependency);
        state.Dependency = new TickHitStopJob { deltaTime = deltaTime }.ScheduleParallel(state.Dependency);
        state.Dependency = new TickStaggeredJob { deltaTime = deltaTime }.ScheduleParallel(state.Dependency);
        state.Dependency = new TickParryMarkedJob { deltaTime = deltaTime }.ScheduleParallel(state.Dependency);
        state.Dependency = new TickHurtInvulnerableJob { deltaTime = deltaTime }.ScheduleParallel(state.Dependency);
    }

    [BurstCompile]
    private partial struct TickHitFlashJob : IJobEntity
    {
        public float deltaTime;

        private void Execute(ref HitFlash hitFlash, EnabledRefRW<HitFlash> hitFlashEnabled)
        {
            hitFlash.remaining -= deltaTime;
            if (hitFlash.remaining <= 0f)
            {
                hitFlashEnabled.ValueRW = false;
            }
        }
    }

    [BurstCompile]
    private partial struct TickHitStopJob : IJobEntity
    {
        public float deltaTime;

        private void Execute(ref HitStop hitStop, EnabledRefRW<HitStop> hitStopEnabled)
        {
            hitStop.remaining -= deltaTime;
            if (hitStop.remaining <= 0f)
            {
                hitStopEnabled.ValueRW = false;
            }
        }
    }

    [BurstCompile]
    private partial struct TickStaggeredJob : IJobEntity
    {
        public float deltaTime;

        private void Execute(ref Staggered staggered, EnabledRefRW<Staggered> staggeredEnabled)
        {
            staggered.remaining -= deltaTime;
            if (staggered.remaining <= 0f)
            {
                staggeredEnabled.ValueRW = false;
            }
        }
    }

    [BurstCompile]
    private partial struct TickParryMarkedJob : IJobEntity
    {
        public float deltaTime;

        private void Execute(ref ParryMarked parryMarked, EnabledRefRW<ParryMarked> parryMarkedEnabled)
        {
            parryMarked.remaining -= deltaTime;
            if (parryMarked.remaining <= 0f)
            {
                parryMarkedEnabled.ValueRW = false;
            }
        }
    }

    [BurstCompile]
    private partial struct TickHurtInvulnerableJob : IJobEntity
    {
        public float deltaTime;

        private void Execute(ref HurtInvulnerable hurtInvulnerable, EnabledRefRW<HurtInvulnerable> hurtInvulnerableEnabled)
        {
            hurtInvulnerable.remaining -= deltaTime;
            if (hurtInvulnerable.remaining <= 0f)
            {
                hurtInvulnerableEnabled.ValueRW = false;
            }
        }
    }
}
