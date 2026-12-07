// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;
using Unity.Entities;

namespace DotsAnimationToolkit
{
    // After apply, not before: apply skips a frozen actor, so freezing earlier would drop the final pose write.
    [UpdateInGroup(typeof(AnimationToolkitRagdollSystemGroup))]
    [UpdateAfter(typeof(RagdollApplySystem))]
    [BurstCompile]
    public partial struct RagdollFreezeSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RagdollBody>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // A missing config reads as maxAwakeSeconds = 0: no time limit, sleep still freezes.
            SystemAPI.TryGetSingleton(out RagdollConfig config);

            FreezeRagdollJob freezeJob = new FreezeRagdollJob
            {
                maxAwakeSeconds = config.maxAwakeSeconds,
                deltaTime = SystemAPI.Time.DeltaTime
            };
            state.Dependency = freezeJob.ScheduleParallel(state.Dependency);

            ReviveRagdollJob reviveJob = new ReviveRagdollJob();
            state.Dependency = reviveJob.ScheduleParallel(state.Dependency);
        }
    }

    // RagdollFrozen is WithPresent, not All: an EnabledRefRW parameter would otherwise demand it enabled.
    [BurstCompile]
    [WithAll(typeof(RagdollActor))]
    [WithPresent(typeof(RagdollFrozen))]
    internal partial struct FreezeRagdollJob : IJobEntity
    {
        public float maxAwakeSeconds;
        public float deltaTime;

        private void Execute(ref RagdollState ragdollState, EnabledRefRW<RagdollFrozen> ragdollFrozenEnabled)
        {
            if (ragdollFrozenEnabled.ValueRO)
            {
                return;
            }

            RagdollFreezeRule.AdvanceAwakeSeconds(ref ragdollState, deltaTime);
            if (RagdollFreezeRule.ShouldFreeze(in ragdollState, maxAwakeSeconds))
            {
                ragdollFrozenEnabled.ValueRW = true;
            }
        }
    }

    // A switched-off ragdoll starts its next fall clean: not frozen, awake clock at zero.
    [BurstCompile]
    [WithDisabled(typeof(RagdollActor))]
    [WithPresent(typeof(RagdollFrozen))]
    internal partial struct ReviveRagdollJob : IJobEntity
    {
        private void Execute(ref RagdollState ragdollState, EnabledRefRW<RagdollFrozen> ragdollFrozenEnabled)
        {
            ragdollState.awakeSeconds = 0f;
            ragdollFrozenEnabled.ValueRW = false;
        }
    }
}
