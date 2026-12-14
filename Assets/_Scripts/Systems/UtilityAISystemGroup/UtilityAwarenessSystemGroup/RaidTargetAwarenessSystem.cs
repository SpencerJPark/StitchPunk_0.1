using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// CampLoop Phase 6: raiders march on the player's station and only fight what stands within reach of them.
[BurstCompile]
[UpdateInGroup(typeof(UtilityAwarenessSystemGroup))]
[UpdateAfter(typeof(EnemyAwarenessSystem))]
[UpdateAfter(typeof(SelfDefenceAwarenessSystem))]
public partial struct RaidTargetAwarenessSystem : ISystem
{
    private ComponentLookup<Health>         healthLookup;
    private ComponentLookup<LocalTransform> transformLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<AttackLibrary>();
        state.RequireForUpdate<UnitDataLibrary>();
        state.RequireForUpdate<BrainLibrary>();

        healthLookup    = state.GetComponentLookup<Health>(true);
        transformLookup = state.GetComponentLookup<LocalTransform>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        healthLookup.Update(ref state);
        transformLookup.Update(ref state);

        state.Dependency = new RaidTargetAwarenessJob
        {
            healthLookup    = healthLookup,
            transformLookup = transformLookup,
            attackLibrary   = SystemAPI.GetSingleton<AttackLibrary>().library,
            unitLibrary     = SystemAPI.GetSingleton<UnitDataLibrary>().library,
            aiConfig        = SystemAPI.GetSingleton<BrainLibrary>().blob,
        }.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(UtilityBrain))]
[WithDisabled(typeof(Dead))]
public partial struct RaidTargetAwarenessJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<Health>         healthLookup;
    [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
    [ReadOnly] public BlobAssetReference<AttackLibraryBlob> attackLibrary;
    [ReadOnly] public BlobAssetReference<UnitLibraryBlob>   unitLibrary;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob>  aiConfig;

    public void Execute(
        ref DynamicBuffer<UtilityActions> actions,
        ref DynamicBuffer<Motivation>     motivations,
        in RaidAttacker                   raider,
        in LocalTransform                 transform,
        in UtilityBrain                   brain,
        in UnitData                       unitData)
    {
        bool stationStands = healthLookup.TryGetComponent(raider.targetWorkstation, out Health stationHealth)
            && stationHealth.healthAmount > 0
            && transformLookup.HasComponent(raider.targetWorkstation);
        if (!stationStands) return;

        float3 raiderPosition = transform.Position;
        for (int index = actions.Length - 1; index >= 0; index--)
        {
            UtilityActions option = actions[index];
            if (!option.actionType.IsCombatAction()) continue;
            if (option.targetEntity == raider.targetWorkstation) continue;

            bool withinReach = false;
            if (option.targetEntity != Entity.Null)
            {
                if (transformLookup.TryGetComponent(option.targetEntity, out LocalTransform targetTransform))
                    withinReach = IsWithinMetres(targetTransform.Position, raiderPosition, raider.defendWithinMetres);
            }
            else if (option.hasTargetPosition)
            {
                withinReach = IsWithinMetres(option.targetPosition, raiderPosition, raider.defendWithinMetres);
            }

            if (!withinReach) actions.RemoveAt(index);
        }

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

            if (AlreadyTargetsStation(actions, actionType, raider.targetWorkstation)) continue;

            actions.Add(new UtilityActions
            {
                actionType     = actionType,
                actionDefIndex = defIndex,
                targetEntity   = raider.targetWorkstation,
            });
        }
    }

    private static bool AlreadyTargetsStation(DynamicBuffer<UtilityActions> actions, ActionType actionType, Entity station)
    {
        for (int index = 0; index < actions.Length; index++)
        {
            if (actions[index].actionType == actionType && actions[index].targetEntity == station) return true;
        }
        return false;
    }

    private static bool IsWithinMetres(float3 position, float3 origin, float metres)
    {
        float3 offset = position - origin;
        return math.length(new float2(offset.x, offset.z)) <= metres;
    }
}
