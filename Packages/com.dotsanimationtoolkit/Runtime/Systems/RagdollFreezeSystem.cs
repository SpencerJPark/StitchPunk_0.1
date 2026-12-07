// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace DotsAnimationToolkit
{
    // After apply, not before: apply skips a frozen actor, so freezing earlier would drop the final pose write.
    [UpdateInGroup(typeof(AnimationToolkitRagdollSystemGroup))]
    [UpdateAfter(typeof(RagdollApplySystem))]
    [BurstCompile]
    public partial struct RagdollFreezeSystem : ISystem
    {
        private ComponentLookup<RagdollState> ragdollStateLookup;
        private ComponentLookup<RagdollFrozen> ragdollFrozenLookup;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RagdollBody>();
            ragdollStateLookup = state.GetComponentLookup<RagdollState>(false);
            ragdollFrozenLookup = state.GetComponentLookup<RagdollFrozen>(false);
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

            ragdollStateLookup.Update(ref state);
            ragdollFrozenLookup.Update(ref state);
            ReviveRagdollJob reviveJob = new ReviveRagdollJob
            {
                ragdollStateLookup = ragdollStateLookup,
                ragdollFrozenLookup = ragdollFrozenLookup
            };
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

    // Writes only on a real difference: a standing actor must not bump its chunk's RagdollState change version every frame.
    // Lookup reads are read-only access (no version bump); each entity touches only itself, so parallel writes are safe.
    [BurstCompile]
    [WithAll(typeof(RagdollState))]
    [WithDisabled(typeof(RagdollActor))]
    [WithPresent(typeof(RagdollFrozen))]
    internal partial struct ReviveRagdollJob : IJobEntity
    {
        [NativeDisableParallelForRestriction] public ComponentLookup<RagdollState> ragdollStateLookup;
        [NativeDisableParallelForRestriction] public ComponentLookup<RagdollFrozen> ragdollFrozenLookup;

        private void Execute(Entity entity)
        {
            if (ragdollStateLookup[entity].awakeSeconds != 0f)
            {
                ragdollStateLookup.GetRefRW(entity).ValueRW.awakeSeconds = 0f;
            }

            if (ragdollFrozenLookup.IsComponentEnabled(entity))
            {
                ragdollFrozenLookup.SetComponentEnabled(entity, false);
            }
        }
    }
}
