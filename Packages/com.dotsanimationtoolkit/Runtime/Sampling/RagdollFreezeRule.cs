// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;

namespace DotsAnimationToolkit
{
    [BurstCompile]
    public static class RagdollFreezeRule
    {
        // maxAwakeSeconds <= 0 turns the time limit off; sleep still freezes.
        public static bool ShouldFreeze(in RagdollState state, float maxAwakeSeconds)
        {
            bool isAsleep = (state.flags & RagdollStateFlags.Sleeping) != 0;
            bool hitTimeLimit = maxAwakeSeconds > 0f && state.awakeSeconds >= maxAwakeSeconds;
            return isAsleep || hitTimeLimit;
        }

        public static void AdvanceAwakeSeconds(ref RagdollState state, float deltaTime)
        {
            state.awakeSeconds += deltaTime;
        }
    }
}
