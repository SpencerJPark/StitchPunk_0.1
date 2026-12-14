using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// CampLoop Phase 7: when the rival station falls its engineer decides once, by the flee break-off rule with the
// station's 0 HP standing in for its own health, so bravery alone decides (CL-A18); then it keeps fleeing from or attacking the player.
[BurstCompile]
[UpdateInGroup(typeof(UtilityAwarenessSystemGroup))]
[UpdateAfter(typeof(FleeAwarenessSystem))]
[UpdateAfter(typeof(GuardPostAwarenessSystem))]
public partial struct RivalEngineerAwarenessSystem : ISystem
{
    private ComponentLookup<Health> healthLookup;

    public static RivalEngineerResolve ResolveWhenStationFalls(float bravery)
        => FleeAwarenessSystem.WouldBreakOffToFlee(0f, bravery) ? RivalEngineerResolve.Flee : RivalEngineerResolve.Fight;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<BrainLibrary>();
        state.RequireForUpdate<UnitDataLibrary>();
        state.RequireForUpdate<AttackLibrary>();
        state.RequireForUpdate<RivalEngineer>();

        healthLookup = state.GetComponentLookup<Health>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        if (!SystemAPI.TryGetSingletonEntity<Player>(out Entity playerEntity)) return;

        healthLookup.Update(ref state);

        bool loggingEnabled = !SystemAPI.TryGetSingleton<LoggingConfig>(out LoggingConfig loggingCfg)
            || (loggingCfg.EnabledCategories & (int)LogCategory.AI) != 0;

        EntityCommandBuffer.ParallelWriter ecb = SystemAPI
            .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(state.WorldUnmanaged)
            .AsParallelWriter();

        state.Dependency = new RivalEngineerAwarenessJob
        {
            healthLookup   = healthLookup,
            playerEntity   = playerEntity,
            attackLibrary  = SystemAPI.GetSingleton<AttackLibrary>().library,
            unitLibrary    = SystemAPI.GetSingleton<UnitDataLibrary>().library,
            aiConfig       = SystemAPI.GetSingleton<BrainLibrary>().blob,
            ecb            = ecb,
            loggingEnabled = loggingEnabled,
            timestamp      = SystemAPI.Time.ElapsedTime,
        }.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(UtilityBrain))]
[WithDisabled(typeof(Dead))]
public partial struct RivalEngineerAwarenessJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<Health> healthLookup;
    public Entity playerEntity;
    [ReadOnly] public BlobAssetReference<AttackLibraryBlob> attackLibrary;
    [ReadOnly] public BlobAssetReference<UnitLibraryBlob>   unitLibrary;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob>  aiConfig;
    public EntityCommandBuffer.ParallelWriter ecb;
    public bool loggingEnabled;
    public double timestamp;

    public void Execute(
        [EntityIndexInQuery] int sortKey,
        Entity self,
        ref RivalEngineer engineer,
        ref DynamicBuffer<UtilityActions> actions,
        ref DynamicBuffer<Motivation> motivations,
        in DynamicBuffer<PersonalityAttributes> personality,
        in UtilityBrain brain,
        in UnitData unitData,
        in StateMachine stateMachine)
    {
        if (engineer.resolve == RivalEngineerResolve.Undecided)
        {
            if (engineer.rivalStation == Entity.Null) return;

            bool stationStands = healthLookup.TryGetComponent(engineer.rivalStation, out Health stationHealth)
                && stationHealth.healthAmount > 0;
            if (stationStands) return;

            float bravery = 0.5f; // same default as ConsiderationScoringSystem.GetTraitValue
            for (int personalityIndex = 0; personalityIndex < personality.Length; personalityIndex++)
            {
                if (personality[personalityIndex].personality != PersonalityTypes.Bravery) continue;
                bravery = math.saturate(personality[personalityIndex].value);
                break;
            }

            engineer.resolve = RivalEngineerAwarenessSystem.ResolveWhenStationFalls(bravery);

            // Drop the leash so it does not walk back to the ruin.
            ecb.RemoveComponent<GuardPost>(sortKey, self);

            if (loggingEnabled)
            {
                int fleeFlag = engineer.resolve == RivalEngineerResolve.Flee ? 1 : 0; // hoisted: Burst forbids control flow inside format arguments (BC1352)
                LogUtil.Log(ref ecb, sortKey,
                    $"[RivalEngineer] Entity {self.Index} lost its station: flee {fleeFlag}",
                    LogLevel.Info, timestamp, category: LogCategory.AI);
            }
        }

        if (engineer.resolve == RivalEngineerResolve.Flee)
        {
            if (stateMachine.action == ActionType.Flee) return;

            int fleeDefIndex = BrainBlobUtils.GetActionDefIndex(ref aiConfig.Value, brain.unitType, ActionType.Flee);
            if (fleeDefIndex < 0) return;

            AIUtils.SetMotivationValue(ref motivations, NeedType.SelfPreservation, 100f);
            actions.Add(new UtilityActions
            {
                actionType     = ActionType.Flee,
                actionDefIndex = fleeDefIndex,
                targetEntity   = playerEntity,
                priority       = FleeAwarenessSystem.FLEE_CRITICAL_PRIORITY,
            });
            return;
        }

        if (engineer.resolve != RivalEngineerResolve.Fight) return;

        AIUtils.SetMotivationValue(ref motivations, NeedType.BloodLust, 100f);

        int unitIndex = unitLibrary.Value.FindByUnitType(unitData.unitType);
        if (unitIndex < 0) return;
        ref UnitDataBlob unitBlob = ref unitLibrary.Value.units[unitIndex];

        for (int attackEntryIndex = 0; attackEntryIndex < unitBlob.attacks.Length; attackEntryIndex++)
        {
            ActionType actionType = unitBlob.attacks[attackEntryIndex].action;
            int attackIndex = (int)unitBlob.attacks[attackEntryIndex].attack;
            if (attackIndex <= 0 || attackIndex >= attackLibrary.Value.attacks.Length) continue;

            int defIndex = BrainBlobUtils.GetActionDefIndex(ref aiConfig.Value, brain.unitType, actionType);
            if (defIndex < 0) continue;

            if (AlreadyTargets(actions, actionType, playerEntity)) continue;

            actions.Add(new UtilityActions
            {
                actionType     = actionType,
                actionDefIndex = defIndex,
                targetEntity   = playerEntity,
            });
        }
    }

    private static bool AlreadyTargets(DynamicBuffer<UtilityActions> actions, ActionType actionType, Entity target)
    {
        for (int index = 0; index < actions.Length; index++)
        {
            if (actions[index].actionType == actionType && actions[index].targetEntity == target) return true;
        }
        return false;
    }
}
