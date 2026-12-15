using Unity.Burst;
using Unity.Entities;

// Pooled bodies keep the population data and enabled bits of their previous life; a reclaimed body must not
// come back as a dead shopkeeper. SpawnedForPopulationSlot is deliberately untouched (the spawner just stamped it).
[UpdateInGroup(typeof(SpawnInitSystemGroup))]
[UpdateAfter(typeof(SpawnStateInitSystem))]
[RequireMatchingQueriesForUpdate]
[BurstCompile]
public partial struct PopulationSpawnResetSystem : ISystem
{
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new PopulationSpawnResetJob
        {
            stateMachineLookup = SystemAPI.GetComponentLookup<StateMachine>(false)
        }.Schedule(state.Dependency);
    }
}

// WithPresent names every enableable type touched: an EnabledRefRW parameter alone would filter to entities where it is enabled.
[BurstCompile]
[WithAll(typeof(NewlySpawned))]
[WithPresent(typeof(CrowdAgent), typeof(TierPromotionRequest), typeof(HouseholdGrudge), typeof(Indoors),
    typeof(MobMember), typeof(MobJoinRequest), typeof(UtilityBrain))]
public partial struct PopulationSpawnResetJob : IJobEntity
{
    // A lookup, not a parameter: a unit without a StateMachine must still be reset.
    public ComponentLookup<StateMachine> stateMachineLookup;

    public void Execute(
        Entity entity,
        ref UnitSimulationTier unitSimulationTier,
        ref ThinkRate thinkRate,
        ref UtilityBrain utilityBrain,
        ref MobMember mobMember,
        EnabledRefRW<MobMember> mobMemberEnabled,
        ref CrowdAgent crowdAgent,
        EnabledRefRW<CrowdAgent> crowdAgentEnabled,
        EnabledRefRW<TierPromotionRequest> tierPromotionRequestEnabled,
        EnabledRefRW<HouseholdGrudge> householdGrudgeEnabled,
        EnabledRefRW<Indoors> indoorsEnabled,
        EnabledRefRW<MobJoinRequest> mobJoinRequestEnabled,
        ref Citizen citizen,
        ref Resident resident,
        ref HouseholdMember householdMember)
    {
        unitSimulationTier.current = SimulationTier.Full;
        unitSimulationTier.wanted = SimulationTier.Full;
        unitSimulationTier.secondsWantedTierHasHeld = 0f;
        unitSimulationTier.promotionHoldSecondsRemaining = 0f;
        unitSimulationTier.lastPromotionReason = TierPromotionReason.None;

        // A body pooled mid-behaviour came back still "walking into the door" and was recycled again the frame it spawned at one.
        if (stateMachineLookup.HasComponent(entity))
        {
            StateMachine stateMachine = stateMachineLookup[entity];
            StateMachineTransitions.ResetToIdle(ref stateMachine);
            StateMachineTransitions.ClearPending(ref stateMachine);
            stateMachineLookup[entity] = stateMachine;
        }

        thinkRate.interval = unitSimulationTier.bakedThinkIntervalSeconds;

        if (mobMemberEnabled.ValueRO)
            utilityBrain.unitType = mobMember.unitTypeBeforeMob;
        mobMember = default;
        mobMemberEnabled.ValueRW = false;

        crowdAgent = default;
        crowdAgentEnabled.ValueRW = false;
        tierPromotionRequestEnabled.ValueRW = false;
        householdGrudgeEnabled.ValueRW = false;
        indoorsEnabled.ValueRW = false;
        mobJoinRequestEnabled.ValueRW = false;

        citizen = default;
        resident = default;
        householdMember = default;
    }
}
