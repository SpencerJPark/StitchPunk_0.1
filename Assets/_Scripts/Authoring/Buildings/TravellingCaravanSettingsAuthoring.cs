using Unity.Entities;
using UnityEngine;

// One per world, in the persistent subscene: how NPC caravans drive and when they camp (TravellingCaravans_System.md).
public class TravellingCaravanSettingsAuthoring : MonoBehaviour
{
    [Header("Driving")]
    [Range(0.1f, 1f)]
    [Tooltip("Share of the vehicle's top speed on an open road.")]
    public float cruiseSpeedFraction = 0.6f;
    [Range(0.1f, 1f)]
    public float fleeSpeedFraction = 1f;
    [Tooltip("How far ahead along the road it steers at. Longer is smoother and cuts corners more.")]
    public float lookaheadMetres = 6f;
    public float waypointReachedMetres = 2.5f;
    [Tooltip("Within this of the bay it counts as arrived.")]
    public float arrivalRadiusMetres = 1.2f;
    [Tooltip("A wagon that draws level with the bay this close to it also counts as arrived, so a near miss never circles back.")]
    public float arrivalOvershootMetres = 5f;
    [Tooltip("World seconds with nobody hurt before a fleeing wagon slows down, or a crew that stood to fight climbs back aboard.")]
    public float calmAfterAttackSeconds = 20f;

    [Header("Sharing the road")]
    public float brakeLookaheadSeconds = 2.5f;
    public float blockedSecondsBeforeGoingRound = 8f;

    [Header("Night")]
    [Range(0f, 1f)]
    [Tooltip("Time of day (0 = midnight) from which a wagon heads for a camp. 0.79 is 19:00.")]
    public float campHourStart01 = 0.79f;
    [Range(0f, 1f)]
    [Tooltip("Time of day camps break up. 0.25 is 06:00.")]
    public float campHourEnd01 = 0.25f;

    [Header("Trouble")]
    public float fleeOffRoadSeconds = 12f;
    [Range(0f, 1f)]
    [Tooltip("A crew whose average bravery is at least this stops and fights; a more timid one drives on.")]
    public float braveryToStandAndFight = 0.5f;

    [Range(0f, 1f)]
    [Tooltip("When a timid crew is attacked on the road: the chance they jump down and run instead of driving off. The wagon is left whole for anyone to take.")]
    public float abandonChanceWhenFrightened = 0.3f;

    [Header("Bandits")]
    [Tooltip("A bandit wagon on the road turns for the player inside this distance.")]
    public float banditSpotsPlayerMetres = 45f;
    [Tooltip("This close to the player it stops and the crew jump down to fight.")]
    public float banditDismountMetres = 12f;
    [Tooltip("Further than this and the bandits give up and go back to the road.")]
    public float banditGivesUpMetres = 90f;

    [Header("Start")]
    [Tooltip("Game seconds every wagon waits after the world starts before its first trip.")]
    public float firstDepartureDelaySeconds = 5f;

    [BakingVersion("stitchpunk", 3)]
    public class Baker : Baker<TravellingCaravanSettingsAuthoring>
    {
        public override void Bake(TravellingCaravanSettingsAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new TravellingCaravanSettings
            {
                cruiseSpeedFraction = authoring.cruiseSpeedFraction,
                fleeSpeedFraction = authoring.fleeSpeedFraction,
                campHourStart01 = authoring.campHourStart01,
                campHourEnd01 = authoring.campHourEnd01,
                lookaheadMetres = authoring.lookaheadMetres,
                waypointReachedMetres = authoring.waypointReachedMetres,
                arrivalRadiusMetres = authoring.arrivalRadiusMetres,
                arrivalOvershootMetres = authoring.arrivalOvershootMetres,
                calmAfterAttackSeconds = authoring.calmAfterAttackSeconds,
                brakeLookaheadSeconds = authoring.brakeLookaheadSeconds,
                blockedSecondsBeforeGoingRound = authoring.blockedSecondsBeforeGoingRound,
                fleeOffRoadSeconds = authoring.fleeOffRoadSeconds,
                braveryToStandAndFight = authoring.braveryToStandAndFight,
                firstDepartureDelaySeconds = authoring.firstDepartureDelaySeconds,
                abandonChanceWhenFrightened = authoring.abandonChanceWhenFrightened,
                banditSpotsPlayerMetres = authoring.banditSpotsPlayerMetres,
                banditDismountMetres = authoring.banditDismountMetres,
                banditGivesUpMetres = authoring.banditGivesUpMetres,
            });
        }
    }
}
