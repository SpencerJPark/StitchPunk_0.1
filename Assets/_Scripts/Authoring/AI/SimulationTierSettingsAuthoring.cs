using Unity.Entities;
using UnityEngine;

public class SimulationTierSettingsAuthoring : MonoBehaviour
{
    public SimulationTierSettingsSO settings;

    [BakingVersion("stitchpunk", 3)]
    public class Baker : Baker<SimulationTierSettingsAuthoring>
    {
        public override void Bake(SimulationTierSettingsAuthoring authoring)
        {
            if (authoring.settings == null)
                return;

            SimulationTierSettingsSO source = authoring.settings;
            DependsOn(source);

            uint mobJoinFactionMask = 0u;
            for (int factionIndex = 0; factionIndex < source.mobJoinFactions.Count; factionIndex++)
                mobJoinFactionMask |= 1u << (int)source.mobJoinFactions[factionIndex];

            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new SimulationTierSettings
            {
                fullRadiusMetres = source.fullRadiusMetres,
                puppetRadiusMetres = source.puppetRadiusMetres,
                dropRadiusMultiplier = source.dropRadiusMultiplier,
                strategicMixAtWhichRadiiReachZero = source.strategicMixAtWhichRadiiReachZero,
                maximumFullBrainCost = source.maximumFullBrainCost,
                minimumBrainCostWeight = source.minimumBrainCostWeight,
                tierChangeDelaySeconds = source.tierChangeDelaySeconds,
                puppetThinkIntervalSeconds = source.puppetThinkIntervalSeconds,
                crowdDecisionIntervalSeconds = source.crowdDecisionIntervalSeconds,
                crowdPromotionScanIntervalSeconds = source.crowdPromotionScanIntervalSeconds,
                hostilePromotionRadiusMetres = source.hostilePromotionRadiusMetres,
                talkApproachRadiusMetres = source.talkApproachRadiusMetres,
                talkApproachChancePerScan = source.talkApproachChancePerScan,
                talkApproachCooldownSeconds = source.talkApproachCooldownSeconds,
                cameraPullInDamageFractionOfMaxHealth = source.cameraPullInDamageFractionOfMaxHealth,
                cameraPullInDamageWindowSeconds = source.cameraPullInDamageWindowSeconds,
                pullInOnAttack = source.pullInOnAttack,
                pullInOnTalkApproach = source.pullInOnTalkApproach,
                fillerRecycleDelaySeconds = source.fillerRecycleDelaySeconds,
                heroReplacementDelayDays = source.heroReplacementDelayDays,
                heroReplacementRandomExtraDays = source.heroReplacementRandomExtraDays,
                householdWitnessRadiusMetres = source.householdWitnessRadiusMetres,
                mobFormsAtOutrage = source.mobFormsAtOutrage,
                outragePerKill = source.outragePerKill,
                outragePerHit = source.outragePerHit,
                outrageDecayPerSecond = source.outrageDecayPerSecond,
                mobRecruitRadiusMetres = source.mobRecruitRadiusMetres,
                maximumMobSize = source.maximumMobSize,
                mobFullSizeCeiling = source.mobFullSizeCeiling,
                mobReinforcementsPerSecond = source.mobReinforcementsPerSecond,
                mobTargetRefreshSeconds = source.mobTargetRefreshSeconds,
                mobDisbandAfterPlayerOutsideSeconds = source.mobDisbandAfterPlayerOutsideSeconds,
                mobBreakWhenFractionDead = source.mobBreakWhenFractionDead,
                mobJoinFactionMask = mobJoinFactionMask,
            });

            DynamicBuffer<MobImprovisedWeapon> weaponBuffer = AddBuffer<MobImprovisedWeapon>(entity);
            for (int prefabIndex = 0; prefabIndex < source.mobImprovisedWeaponPrefabs.Count; prefabIndex++)
            {
                GameObject weaponPrefab = source.mobImprovisedWeaponPrefabs[prefabIndex];
                if (weaponPrefab == null)
                    continue;
                weaponBuffer.Add(new MobImprovisedWeapon { itemPrefab = GetEntity(weaponPrefab, TransformUsageFlags.Dynamic) });
            }
        }
    }
}
