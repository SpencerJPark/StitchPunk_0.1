using Unity.Entities;
using UnityEngine;

// CampLoop Phase 6: one per scene; timed bandit waves sent at the player's workstation (RaidWaveSystem).
public class RaidScheduleAuthoring : MonoBehaviour
{
    [Tooltip("Unit type spawned for each raider.")]
    [SearchableEnum] public UnitType raiderUnitType = UnitType.Bandit;
    [Tooltip("Raiders spawned per wave.")]
    public int raidersPerWave = 4;
    [Tooltip("Seconds before the first raid.")]
    public float firstRaidDelaySeconds = 180f;
    [Tooltip("Seconds between raid waves after the first.")]
    public float secondsBetweenRaids = 240f;
    [Tooltip("How far from the target workstation raiders spawn.")]
    public float spawnDistanceMetres = 40f;
    [Tooltip("Raiders attack anything hostile within this distance of the workstation.")]
    public float raiderDefendWithinMetres = 4f;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<RaidScheduleAuthoring>
    {
        public override void Bake(RaidScheduleAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new RaidSchedule
            {
                raiderUnitType = authoring.raiderUnitType,
                raidersPerWave = System.Math.Max(1, authoring.raidersPerWave),
                secondsBetweenRaids = System.Math.Max(0f, authoring.secondsBetweenRaids),
                spawnDistanceMetres = System.Math.Max(0f, authoring.spawnDistanceMetres),
                raiderDefendWithinMetres = System.Math.Max(0f, authoring.raiderDefendWithinMetres),
                secondsUntilNextRaid = System.Math.Max(0f, authoring.firstRaidDelaySeconds),
                wavesLaunched = 0,
            });
            AddBuffer<PendingRaiderSpawn>(entity);
        }
    }
}
