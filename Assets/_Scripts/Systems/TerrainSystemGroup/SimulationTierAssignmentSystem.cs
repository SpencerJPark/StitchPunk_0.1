using System.Collections.Generic;
using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Picks Full / Puppet / Crowd per unit from distance to the player and camera zoom, then caps Full by a brain-cost budget.
[BurstCompile]
[UpdateInGroup(typeof(TerrainSystemGroup))]
[UpdateAfter(typeof(AbstractArrivalSystem))]
public partial struct SimulationTierAssignmentSystem : ISystem
{
    private const int InitialCandidateCapacity = 256;

    private uint frameCounter;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        frameCounter++;

        bool foundFocus = false;
        float3 focusPosition = float3.zero;
        Entity focusEntity = Entity.Null;
        foreach ((RefRO<LocalTransform> focusTransform, Entity candidateFocusEntity)
            in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<TerrainNavFocus>().WithEntityAccess())
        {
            focusPosition = focusTransform.ValueRO.Position;
            focusEntity = candidateFocusEntity;
            foundFocus = true;
            break;
        }
        // Scenes without terrain streaming have no nav focus; the player is the centre there.
        if (!foundFocus)
        {
            foreach ((RefRO<LocalTransform> playerTransform, Entity playerEntity)
                in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player>().WithEntityAccess())
            {
                focusPosition = playerTransform.ValueRO.Position;
                focusEntity = playerEntity;
                foundFocus = true;
                break;
            }
        }
        if (!foundFocus)
            return;

        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        float strategicMix01 = 0f;
        if (SystemAPI.TryGetSingleton<SimulationViewState>(out SimulationViewState viewState))
            strategicMix01 = viewState.strategicMix01;
        float radiusScale = SimulationTierRules.RadiusScaleForStrategicMix(strategicMix01, settings.strategicMixAtWhichRadiiReachZero);

        bool hasBrainLibrary = SystemAPI.TryGetSingleton<BrainLibrary>(out BrainLibrary brainLibrary) && brainLibrary.blob.IsCreated;

        NativeList<FullSlotCandidate> fullSlotCandidates =
            new NativeList<FullSlotCandidate>(InitialCandidateCapacity, state.WorldUpdateAllocator);

        CrowdReleaseJob crowdReleaseJob = new CrowdReleaseJob
        {
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            playerUnitBrainLookup = SystemAPI.GetComponentLookup<PlayerUnitBrain>(true),
            cutsceneActorLookup = SystemAPI.GetComponentLookup<CutsceneActor>(true),
            pinnedActiveLookup = SystemAPI.GetComponentLookup<PinnedActive>(true)
        };
        state.Dependency = crowdReleaseJob.Schedule(state.Dependency);

        SimulationTierScanJob scanJob = new SimulationTierScanJob
        {
            focusEntity = focusEntity,
            focusPosition = focusPosition,
            deltaTime = SystemAPI.Time.DeltaTime,
            frameCounter = frameCounter,
            scaledFullRadiusMetres = settings.fullRadiusMetres * radiusScale,
            scaledPuppetRadiusMetres = settings.puppetRadiusMetres * radiusScale,
            dropRadiusMultiplier = settings.dropRadiusMultiplier,
            tierChangeDelaySeconds = settings.tierChangeDelaySeconds,
            puppetThinkIntervalSeconds = settings.puppetThinkIntervalSeconds,
            minimumBrainCostWeight = settings.minimumBrainCostWeight,
            hasBrainLibrary = hasBrainLibrary,
            brainLibraryBlob = hasBrainLibrary ? brainLibrary.blob : default,
            mobMemberLookup = SystemAPI.GetComponentLookup<MobMember>(true),
            fullSlotCandidates = fullSlotCandidates
        };
        state.Dependency = scanJob.Schedule(state.Dependency);

        FullSlotBudgetJob budgetJob = new FullSlotBudgetJob
        {
            fullSlotCandidates = fullSlotCandidates,
            maximumFullBrainCost = settings.maximumFullBrainCost,
            puppetThinkIntervalSeconds = settings.puppetThinkIntervalSeconds,
            unitSimulationTierLookup = SystemAPI.GetComponentLookup<UnitSimulationTier>(false),
            thinkRateLookup = SystemAPI.GetComponentLookup<ThinkRate>(false),
            utilityBrainLookup = SystemAPI.GetComponentLookup<UtilityBrain>(false),
            crowdAgentLookup = SystemAPI.GetComponentLookup<CrowdAgent>(false)
        };
        state.Dependency = budgetJob.Schedule(state.Dependency);
        // Single-threaded on purpose: waking every worker to copy one bit a unit cost 0.3 ms summed (300 units, 2026-12-08).
        state.Dependency = new CrowdMoverCollisionModeJob().Schedule(state.Dependency);
    }
}

// The mover's cheap wall check is on exactly while the unit is in the Crowd tier, whichever path put it there or took it out.
[BurstCompile]
[WithPresent(typeof(CrowdAgent))]
public partial struct CrowdMoverCollisionModeJob : IJobEntity
{
    public void Execute(ref Movement movement, EnabledRefRO<CrowdAgent> crowdAgentEnabled)
    {
        movement.usesNavGridCollisionOnly = crowdAgentEnabled.ValueRO;
    }
}

public struct FullSlotCandidate
{
    public Entity entity;
    public float rank;
    public float brainCost;
}

public struct FullSlotCandidateRankComparer : IComparer<FullSlotCandidate>
{
    public int Compare(FullSlotCandidate left, FullSlotCandidate right)
    {
        return left.rank.CompareTo(right.rank);
    }
}

public static class SimulationTierTransitions
{
    public static void BecomeFull(ref UnitSimulationTier unitSimulationTier, ref ThinkRate thinkRate,
        out bool utilityBrainShouldBeEnabled, out bool crowdAgentShouldBeEnabled)
    {
        unitSimulationTier.current = SimulationTier.Full;
        thinkRate.interval = unitSimulationTier.bakedThinkIntervalSeconds;
        thinkRate.timeUntilNextThink = 0f;
        utilityBrainShouldBeEnabled = true;
        crowdAgentShouldBeEnabled = false;
    }

    public static void BecomePuppet(ref UnitSimulationTier unitSimulationTier, ref ThinkRate thinkRate,
        float puppetThinkIntervalSeconds, out bool utilityBrainShouldBeEnabled, out bool crowdAgentShouldBeEnabled)
    {
        bool cameFromCrowd = unitSimulationTier.current == SimulationTier.Crowd;
        unitSimulationTier.current = SimulationTier.Puppet;
        thinkRate.interval = math.max(unitSimulationTier.bakedThinkIntervalSeconds, puppetThinkIntervalSeconds);
        if (cameFromCrowd)
            thinkRate.timeUntilNextThink = 0f;
        utilityBrainShouldBeEnabled = true;
        crowdAgentShouldBeEnabled = false;
    }

    public static void BecomeCrowd(ref UnitSimulationTier unitSimulationTier, ref CrowdAgent crowdAgent,
        out bool utilityBrainShouldBeEnabled, out bool crowdAgentShouldBeEnabled)
    {
        unitSimulationTier.current = SimulationTier.Crowd;
        crowdAgent = default;
        utilityBrainShouldBeEnabled = false;
        crowdAgentShouldBeEnabled = true;
    }
}

[BurstCompile]
[WithAll(typeof(CrowdAgent))]
[WithPresent(typeof(UtilityBrain))]
public partial struct CrowdReleaseJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<Dead> deadLookup;
    [ReadOnly] public ComponentLookup<PlayerUnitBrain> playerUnitBrainLookup;
    [ReadOnly] public ComponentLookup<CutsceneActor> cutsceneActorLookup;
    [ReadOnly] public ComponentLookup<PinnedActive> pinnedActiveLookup;

    public void Execute(Entity entity, ref UnitSimulationTier unitSimulationTier, ref ThinkRate thinkRate,
        EnabledRefRW<CrowdAgent> crowdAgentEnabled, EnabledRefRW<UtilityBrain> utilityBrainEnabled)
    {
        bool isDead = deadLookup.HasComponent(entity) && deadLookup.IsComponentEnabled(entity);
        bool isMinion = playerUnitBrainLookup.HasComponent(entity) && playerUnitBrainLookup.IsComponentEnabled(entity);
        bool isCutsceneActor = cutsceneActorLookup.HasComponent(entity) && cutsceneActorLookup.IsComponentEnabled(entity);
        bool isPinned = pinnedActiveLookup.HasComponent(entity);
        if (!isDead && !isMinion && !isCutsceneActor && !isPinned)
            return;

        unitSimulationTier.current = SimulationTier.Full;
        unitSimulationTier.wanted = SimulationTier.Full;
        thinkRate.interval = unitSimulationTier.bakedThinkIntervalSeconds;
        crowdAgentEnabled.ValueRW = false;
        // Death and revive own the brain bit; only the cutscene and pinned cases hand the brain back.
        if (isCutsceneActor || isPinned)
            utilityBrainEnabled.ValueRW = true;
    }
}

[BurstCompile]
[WithPresent(typeof(UtilityBrain), typeof(CrowdAgent), typeof(TierPromotionRequest), typeof(ActionInterruptRequest))]
[WithNone(typeof(PinnedActive), typeof(PlayerUnitBrain), typeof(TerrainNavFocus), typeof(Dead), typeof(CutsceneActor), typeof(AbstractSimulation), typeof(Indoors), typeof(Parent))]
public partial struct SimulationTierScanJob : IJobEntity
{
    private const float PromotionHoldSeconds = 10f;
    private const uint FramesBetweenUnitChecks = 10;

    public Entity focusEntity;
    public float3 focusPosition;
    public float deltaTime;
    public uint frameCounter;
    public float scaledFullRadiusMetres;
    public float scaledPuppetRadiusMetres;
    public float dropRadiusMultiplier;
    public float tierChangeDelaySeconds;
    public float puppetThinkIntervalSeconds;
    public float minimumBrainCostWeight;
    public bool hasBrainLibrary;
    [ReadOnly] public ComponentLookup<MobMember> mobMemberLookup;
    public BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
    public NativeList<FullSlotCandidate> fullSlotCandidates;

    public void Execute(Entity entity, ref UnitSimulationTier unitSimulationTier, in LocalTransform localTransform,
        in StateMachine stateMachine, ref ThinkRate thinkRate, ref UtilityBrain utilityBrain, ref CrowdAgent crowdAgent,
        ref TierPromotionRequest tierPromotionRequest,
        EnabledRefRW<TierPromotionRequest> tierPromotionRequestEnabled, EnabledRefRW<UtilityBrain> utilityBrainEnabled,
        EnabledRefRW<CrowdAgent> crowdAgentEnabled, EnabledRefRW<ActionInterruptRequest> actionInterruptRequestEnabled)
    {
        unitSimulationTier.promotionHoldSecondsRemaining = math.max(0f, unitSimulationTier.promotionHoldSecondsRemaining - deltaTime);
        if (tierPromotionRequestEnabled.ValueRO)
        {
            tierPromotionRequestEnabled.ValueRW = false;
            unitSimulationTier.lastPromotionReason = tierPromotionRequest.reason;
            unitSimulationTier.promotionHoldSecondsRemaining = PromotionHoldSeconds;
        }

        float distanceMetres = math.distance(localTransform.Position, focusPosition);
        bool isTargetingPlayer = stateMachine.targetEntity != Entity.Null && stateMachine.targetEntity == focusEntity;
        bool isInFight = stateMachine.action.IsCombatAction();
        bool isHeldFull = unitSimulationTier.promotionHoldSecondsRemaining > 0f;
        // A mob member storms the player for as long as the mob stands; its small brain is what keeps a whole mob inside the budget.
        bool isMobMember = mobMemberLookup.HasComponent(entity) && mobMemberLookup.IsComponentEnabled(entity);
        bool mustBeFull = isHeldFull || isTargetingPlayer || isInFight || isMobMember;

        if (mustBeFull)
        {
            unitSimulationTier.wanted = SimulationTier.Full;
            unitSimulationTier.secondsWantedTierHasHeld = tierChangeDelaySeconds;
        }
        else if ((uint)entity.Index % FramesBetweenUnitChecks == frameCounter % FramesBetweenUnitChecks)
        {
            SimulationTier wantedNow = SimulationTierRules.WantedTier(distanceMetres, unitSimulationTier.current,
                scaledFullRadiusMetres, scaledPuppetRadiusMetres, dropRadiusMultiplier);
            if (wantedNow != unitSimulationTier.wanted)
            {
                unitSimulationTier.wanted = wantedNow;
                unitSimulationTier.secondsWantedTierHasHeld = 0f;
            }
            else
            {
                unitSimulationTier.secondsWantedTierHasHeld += deltaTime * FramesBetweenUnitChecks;
            }
        }

        bool isReady = unitSimulationTier.wanted != unitSimulationTier.current
            && unitSimulationTier.secondsWantedTierHasHeld >= tierChangeDelaySeconds;

        bool utilityBrainShouldBeEnabled;
        bool crowdAgentShouldBeEnabled;
        if (unitSimulationTier.wanted == SimulationTier.Full || (unitSimulationTier.current == SimulationTier.Full && !isReady))
        {
            float brainCost = 1f;
            if (hasBrainLibrary)
            {
                ref BlobArray<BrainBlob> brains = ref brainLibraryBlob.Value.brains;
                int brainIndex = (int)utilityBrain.unitType;
                if (brainIndex >= 0 && brainIndex < brains.Length)
                {
                    brainCost = SimulationTierRules.BrainCostWeight(brains[brainIndex].totalConsiderationCount,
                        brainLibraryBlob.Value.largestTotalConsiderationCount, minimumBrainCostWeight);
                }
            }
            fullSlotCandidates.Add(new FullSlotCandidate
            {
                entity = entity,
                // A mob member ranks with the promoted: at 150 the far ones lost their slot to citizens standing nearer the player.
                rank = SimulationTierRules.FullSlotRank(isHeldFull || isMobMember, isTargetingPlayer, isInFight, distanceMetres),
                brainCost = brainCost
            });
        }
        else if (isReady && unitSimulationTier.wanted == SimulationTier.Puppet)
        {
            SimulationTierTransitions.BecomePuppet(ref unitSimulationTier, ref thinkRate, puppetThinkIntervalSeconds,
                out utilityBrainShouldBeEnabled, out crowdAgentShouldBeEnabled);
            utilityBrainEnabled.ValueRW = utilityBrainShouldBeEnabled;
            crowdAgentEnabled.ValueRW = crowdAgentShouldBeEnabled;
        }
        else if (isReady && unitSimulationTier.wanted == SimulationTier.Crowd)
        {
            if (stateMachine.activeBehavior != BehaviorType.None)
            {
                actionInterruptRequestEnabled.ValueRW = true;
                return;
            }
            SimulationTierTransitions.BecomeCrowd(ref unitSimulationTier, ref crowdAgent,
                out utilityBrainShouldBeEnabled, out crowdAgentShouldBeEnabled);
            utilityBrainEnabled.ValueRW = utilityBrainShouldBeEnabled;
            crowdAgentEnabled.ValueRW = crowdAgentShouldBeEnabled;
        }
    }
}

[BurstCompile]
public struct FullSlotBudgetJob : IJob
{
    public NativeList<FullSlotCandidate> fullSlotCandidates;
    public float maximumFullBrainCost;
    public float puppetThinkIntervalSeconds;
    public ComponentLookup<UnitSimulationTier> unitSimulationTierLookup;
    public ComponentLookup<ThinkRate> thinkRateLookup;
    public ComponentLookup<UtilityBrain> utilityBrainLookup;
    public ComponentLookup<CrowdAgent> crowdAgentLookup;

    public void Execute()
    {
        fullSlotCandidates.Sort(new FullSlotCandidateRankComparer());

        float spentBrainCost = 0f;
        for (int candidateIndex = 0; candidateIndex < fullSlotCandidates.Length; candidateIndex++)
        {
            FullSlotCandidate candidate = fullSlotCandidates[candidateIndex];
            UnitSimulationTier unitSimulationTier = unitSimulationTierLookup[candidate.entity];
            ThinkRate thinkRate = thinkRateLookup[candidate.entity];
            bool utilityBrainShouldBeEnabled;
            bool crowdAgentShouldBeEnabled;

            if (spentBrainCost + candidate.brainCost <= maximumFullBrainCost)
            {
                spentBrainCost += candidate.brainCost;
                if (unitSimulationTier.current == SimulationTier.Full)
                    continue;
                SimulationTierTransitions.BecomeFull(ref unitSimulationTier, ref thinkRate,
                    out utilityBrainShouldBeEnabled, out crowdAgentShouldBeEnabled);
            }
            else
            {
                if (unitSimulationTier.current == SimulationTier.Puppet)
                    continue;
                SimulationTierTransitions.BecomePuppet(ref unitSimulationTier, ref thinkRate, puppetThinkIntervalSeconds,
                    out utilityBrainShouldBeEnabled, out crowdAgentShouldBeEnabled);
            }

            unitSimulationTierLookup[candidate.entity] = unitSimulationTier;
            thinkRateLookup[candidate.entity] = thinkRate;
            utilityBrainLookup.SetComponentEnabled(candidate.entity, utilityBrainShouldBeEnabled);
            crowdAgentLookup.SetComponentEnabled(candidate.entity, crowdAgentShouldBeEnabled);
        }
    }
}
