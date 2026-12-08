using Unity.Entities;
using UnityEngine;

public class SimulationTierSettingsAuthoring : MonoBehaviour
{
    public SimulationTierSettingsSO settings;

    [BakingVersion("stitchpunk", 1)]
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
            for (int itemIndex = 0; itemIndex < source.mobImprovisedWeaponItems.Count; itemIndex++)
            {
                ItemSO itemSo = source.mobImprovisedWeaponItems[itemIndex];
                if (itemSo == null)
                    continue;
                DependsOn(itemSo);
                weaponBuffer.Add(new MobImprovisedWeapon { itemType = itemSo.itemType });
            }
        }
    }
}
