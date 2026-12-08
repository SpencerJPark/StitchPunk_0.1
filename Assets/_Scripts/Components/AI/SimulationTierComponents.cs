using Unity.Entities;
using Unity.Mathematics;

public struct UnitSimulationTier : IComponentData
{
    public SimulationTier current;
    public SimulationTier wanted;
    public float secondsWantedTierHasHeld;
    // ThinkRate.interval as baked; Puppet overrides it, Full restores it.
    public float bakedThinkIntervalSeconds;
    // A promoted unit stays Full for this long whatever the zoom and distance, so a fight is not dropped mid-swing.
    public float promotionHoldSecondsRemaining;
    public TierPromotionReason lastPromotionReason;
}

// Enabled exactly while UnitSimulationTier.current == Crowd.
public struct CrowdAgent : IComponentData, IEnableableComponent
{
    public CrowdActivity activity;
    public float3 destination;
    // Same-tile handle, re-resolved from spotId when Null. Never saved.
    public Entity spotEntity;
    public int spotId;
    public float secondsUntilNextDecision;
    // One PathRequest per leg: the routers switch the request bit off when they take it, so the bit cannot say "already asked".
    public bool hasIssuedPathForThisLeg;
}

public struct TierPromotionRequest : IComponentData, IEnableableComponent
{
    public TierPromotionReason reason;
}

// Singleton written by StrategicRigDriver. Absent means normal view (strategicMix01 = 0).
public struct SimulationViewState : IComponentData
{
    public float strategicMix01;
}

// One-frame signal entity, destroyed by its consumer (StrategicRigDriver).
public struct CameraAttentionRequest : IComponentData
{
    public Entity focusUnit;
    public CameraAttentionReason reason;
}

// Exists only while the tier markers are switched on from the Diagnostics menu.
public struct SimulationTierDebug : IComponentData { }

// Singleton baked from SimulationTierSettingsSO.
public struct SimulationTierSettings : IComponentData
{
    public float fullRadiusMetres;
    public float puppetRadiusMetres;
    public float dropRadiusMultiplier;
    public float strategicMixAtWhichRadiiReachZero;
    public float maximumFullBrainCost;
    public float minimumBrainCostWeight;
    public float tierChangeDelaySeconds;
    public float puppetThinkIntervalSeconds;
    public float crowdDecisionIntervalSeconds;
    public float crowdPromotionScanIntervalSeconds;
    public float hostilePromotionRadiusMetres;
    public float talkApproachRadiusMetres;
    public float talkApproachChancePerScan;
    public float talkApproachCooldownSeconds;
    public float cameraPullInDamageFractionOfMaxHealth;
    public float cameraPullInDamageWindowSeconds;
    public bool pullInOnAttack;
    public bool pullInOnTalkApproach;
    public float fillerRecycleDelaySeconds;
    public float heroReplacementDelayDays;
    public float heroReplacementRandomExtraDays;
    public float householdWitnessRadiusMetres;

    public float mobFormsAtOutrage;
    public float outragePerKill;
    public float outragePerHit;
    public float outrageDecayPerSecond;
    public float mobRecruitRadiusMetres;
    public int maximumMobSize;
    public int mobFullSizeCeiling;
    public float mobReinforcementsPerSecond;
    public float mobTargetRefreshSeconds;
    public float mobDisbandAfterPlayerOutsideSeconds;
    public float mobBreakWhenFractionDead;
    // Bit per FactionType value: (1 << (int)faction).
    public uint mobJoinFactionMask;
}

// On the settings singleton entity: item prefabs an unarmed mob member may be handed (there is no ItemType to prefab map).
public struct MobImprovisedWeapon : IBufferElementData
{
    public Entity itemPrefab;
}
