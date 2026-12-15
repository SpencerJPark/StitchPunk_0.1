using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// CampLoop Phase 7: the rival engineer's station; spends a regenerating budget on zombie waves sent at the
// player's station (RivalSummonSystem). No Workstation component on purpose (CL-A17).
public class RivalWorkstationAuthoring : MonoBehaviour
{
    [Header("Points")]
    [Tooltip("Where its zombies appear. Defaults to (0,0,2) when empty.")]
    public Transform summonSpawnPoint;

    [Header("Health")]
    public int maxHealth = 200;
    [Tooltip("Melee attackers count their reach from this far out from the station's centre, because they cannot walk into its body.")]
    public float meleeHitRadiusMetres = 3.5f;

    [Header("Summon loop")]
    [SearchableEnum]
    [Tooltip("The zombie type each wave is made of.")]
    public UnitType zombieUnitType = UnitType.MaleRotter;
    [Tooltip("Zombies launched per wave.")]
    public int zombiesPerWave = 3;
    [Tooltip("Budget spent per zombie.")]
    public int zombieCost = 1;
    [Tooltip("Budget the station starts with.")]
    public float startingBudget = 3f;
    [Tooltip("Budget regained per second. 0.05 is one zombie's worth every 20 s at cost 1.")]
    public float budgetPerSecond = 0.05f;
    [Tooltip("The budget never grows past this.")]
    public float budgetCap = 12f;
    [Tooltip("Seconds from the start until the first wave.")]
    public float firstWaveDelaySeconds = 120f;
    [Tooltip("Seconds between waves after the first.")]
    public float secondsBetweenWaves = 150f;
    [Tooltip("Its zombies still fight hostiles this close instead of heading for the station.")]
    public float zombieDefendWithinMetres = 4f;

    [Header("Payoff when destroyed")]
    [Tooltip("Corpses paid into the player's ledger when the station is destroyed, on top of ScrapMetal equal to its remaining budget (floored).")]
    public int corpseReward = 2;
    [Tooltip("Spawned once at the station's position and rotation when it is destroyed. Empty = nothing spawns.")]
    public GameObject ruinPrefab;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<RivalWorkstationAuthoring>
    {
        public override void Bake(RivalWorkstationAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);

            float3 summonSpawnLocalOffset = authoring.summonSpawnPoint != null
                ? (float3)authoring.transform.InverseTransformPoint(authoring.summonSpawnPoint.position)
                : new float3(0f, 0f, 2f);

            float budgetCap = math.max(0f, authoring.budgetCap);
            AddComponent(entity, new RivalWorkstation
            {
                zombieUnitType = authoring.zombieUnitType,
                zombiesPerWave = math.max(1, authoring.zombiesPerWave),
                zombieCost = math.max(0, authoring.zombieCost),
                budget = math.clamp(authoring.startingBudget, 0f, budgetCap),
                budgetPerSecond = math.max(0f, authoring.budgetPerSecond),
                budgetCap = budgetCap,
                secondsBetweenWaves = math.max(0f, authoring.secondsBetweenWaves),
                secondsUntilNextWave = math.max(0f, authoring.firstWaveDelaySeconds),
                summonSpawnLocalOffset = summonSpawnLocalOffset,
                zombieDefendWithinMetres = math.max(0f, authoring.zombieDefendWithinMetres),
                wavesLaunched = 0,
            });

            int maxHealth = math.max(1, authoring.maxHealth);
            AddComponent(entity, new Health
            {
                healthAmount = maxHealth,
                healthAmountMax = maxHealth,
            });
            AddComponent(entity, new StructureHitRadius { metres = math.max(0f, authoring.meleeHitRadiusMetres) });
            AddComponent(entity, new Faction { factionType = FactionType.Rottens });
            AddBuffer<PendingRaiderSpawn>(entity);
            AddComponent(entity, new RivalStationPayoff
            {
                ruinPrefab = authoring.ruinPrefab != null ? GetEntity(authoring.ruinPrefab, TransformUsageFlags.Dynamic) : Entity.Null,
                corpseReward = math.max(0, authoring.corpseReward),
                rewardPaid = 0,
                ruinSpawned = 0,
                spawnedRuin = Entity.Null,
            });
        }
    }
}
