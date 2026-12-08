using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "SimulationTierSettings", menuName = "Stitch Punk/AI/Simulation Tier Settings")]
public class SimulationTierSettingsSO : ScriptableObject
{
    public float fullRadiusMetres = 40f;
    public float puppetRadiusMetres = 90f;
    [Tooltip("A unit already in a tier only drops out past its radius times this, so it does not flicker at the edge.")]
    public float dropRadiusMultiplier = 1.25f;
    [Tooltip("Strategic camera mix at which both radii have shrunk to zero.")]
    public float strategicMixAtWhichRadiiReachZero = 0.6f;
    public float maximumFullBrainCost = 40f;
    public float minimumBrainCostWeight = 0.1f;
    public float tierChangeDelaySeconds = 1f;
    public float puppetThinkIntervalSeconds = 1f;
    public float crowdDecisionIntervalSeconds = 4f;
    public float crowdPromotionScanIntervalSeconds = 0.5f;
    public float hostilePromotionRadiusMetres = 25f;
    public float talkApproachRadiusMetres = 12f;
    [Tooltip("Chance that one scan (see crowdPromotionScanIntervalSeconds) sends ONE nearby townsperson to walk up to the player. Rolled once for the whole crowd, not per unit.")]
    public float talkApproachChancePerScan = 0.05f;
    [Tooltip("After a talk approach starts, no other can start for this long.")]
    public float talkApproachCooldownSeconds = 60f;
    public float cameraPullInDamageFractionOfMaxHealth = 0.2f;
    public float cameraPullInDamageWindowSeconds = 8f;
    public bool pullInOnAttack = true;
    public bool pullInOnTalkApproach = true;
    public float fillerRecycleDelaySeconds = 20f;
    public float heroReplacementDelayDays = 2f;
    public float heroReplacementRandomExtraDays = 1f;
    public float householdWitnessRadiusMetres = 8f;

    [Tooltip("Outrage at which a mob forms.")]
    public float mobFormsAtOutrage = 3f;
    public float outragePerKill = 1f;
    public float outragePerHit = 0.1f;
    public float outrageDecayPerSecond = 0.01f;
    public float mobRecruitRadiusMetres = 30f;
    public int maximumMobSize = 30;
    [Tooltip("Mob size above which a mob can no longer be simulated as full units.")]
    public int mobFullSizeCeiling = 150;
    public float mobReinforcementsPerSecond = 2f;
    public float mobTargetRefreshSeconds = 2f;
    public float mobDisbandAfterPlayerOutsideSeconds = 20f;
    public float mobBreakWhenFractionDead = 0.5f;
    public List<FactionType> mobJoinFactions = new List<FactionType> { FactionType.Citizens, FactionType.Army };
    [Tooltip("Item prefabs (each with an ItemAuthoring) an unarmed mob member may be handed: a rock, a torch, a pitchfork.")]
    public List<GameObject> mobImprovisedWeaponPrefabs = new List<GameObject>();
}
