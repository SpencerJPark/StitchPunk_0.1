using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// An NPC-driven caravan (TravellingCaravans_System.md). It has Caravan and Vehicle like the player's, but no
// Workstation: the player's caravan never carries this component, which is what keeps NPCs off it (NC-D1).
public struct TravellingCaravan : IComponentData
{
    public TravellingCaravanPhase phase;
    public Entity destinationZone;
    public int destinationBayIndex;
    public Entity occupiedZone;            // the bay it is standing in, freed when it pulls away
    public int occupiedBayIndex;
    public float arrivalHeadingDegrees;
    public bool hasArrivalHeading;
    public double stayUntilWorldSeconds;
    public double phaseStartedWorldSeconds;
    public float laneOffsetMetres;         // to the left of the road centre line (NC-D12)
    public int lastCampRerouteDay;         // weekNumber * 7 + dayOfWeek of the last night it turned for a camp
    public UnitType crewUnitType;
    public CaravanCrewKind crewKind;
    // Hunting only: where the player was this frame.
    public float3 huntPosition;
    public bool needsGrounding;            // placed without knowing the ground height: CaravanGroundingSystem settles it once
    // Its tile is not loaded: there is no ground to drive on, so CaravanOffScreenTravelSystem slides it along its route
    // and the crew are seated without walking.
    public bool isOnUnloadedTile;
    // CaravanThreatSystem: the wagon's health when last looked at, and when it or its crew were last hurt.
    public int lastSeenHealthAmount;
    public double lastHurtWorldSeconds;
    // The phaseStartedWorldSeconds of the town stop it last restocked at, so a robbed wagon does not refill in the same stop.
    public double cargoRestockedForStopStartedWorldSeconds;
    public Random random;
}

// The steer an NPC wagon wants this frame, in the same form as the player's stick: a world direction whose length
// is the fraction of top speed. It lives on the wagon, not the driver, so writing it never touches another entity.
public struct CaravanAutoSteer : IComponentData
{
    public float2 steer;
    // Sideways pull onto the lane line that CaravanDriveSystem adds to the wagon's position on auto steer, strongest zoomed out.
    public float2 laneCorrectionMetresPerSecond;
}

// The current leg along the road centre line; the lane offset is applied each frame.
[InternalBufferCapacity(0)]
public struct CaravanRouteWaypoint : IBufferElementData
{
    public float3 position;
    public bool isOnRoad;
}

public struct CaravanRouteProgress : IComponentData
{
    public int nextWaypointIndex;
    public bool reachedEnd;
    // How long it has wanted to move and could not (CaravanYieldSystem).
    public float blockedSeconds;
    // While going round something: how far to the right of its line it aims (negative = left), and for how much longer.
    public float avoidOffsetMetres;
    public float avoidSecondsLeft;
}

// Who belongs to this wagon. unit is Entity.Null until the body is spawned, and again while the wagon is abstract.
[InternalBufferCapacity(4)]
public struct CaravanCrewSlot : IBufferElementData
{
    public Entity unit;
    public bool isDriver;
    public bool isDead;
    public bool isAboard;
    public bool isWalkingToBoard;
}

// On a crew body. Enabled = riding: the brain is off and the drive system or the wagon places the body.
public struct CaravanCrewMember : IComponentData, IEnableableComponent
{
    public Entity caravan;
    // The driver sits on the seat in view and is placed by CaravanDriveSystem; passengers ride hidden inside.
    public bool isDriver;
}

// What the wagon carries. The Currency row is the crew's purse: a trader pays from it and is paid into it.
// A price of 0 means that side of the trade is not offered.
[InternalBufferCapacity(4)]
public struct CaravanCargo : IBufferElementData
{
    public ResourceType resourceType;
    public int amount;
    public int priceToBuyOne;
    public int pricePaidForOne;
}

// What the wagon set out with. CaravanCargoRestockSystem tops each cargo row back up to this at a town or city stop.
[InternalBufferCapacity(4)]
public struct CaravanCargoStock : IBufferElementData
{
    public ResourceType resourceType;
    public int amount;
    public int priceToBuyOne;
    public int pricePaidForOne;
}

// Enabled while the player has this wagon's panel up: CaravanTakeoverSystem opens it from the wagon, CaravanTalkSystem
// from one of its crew, CaravanShopSystem closes it.
public struct CaravanShopOpen : IComponentData, IEnableableComponent
{
    public Entity speaker;   // the crew member being talked to; Entity.Null = opened from the wagon itself
}

// Enabled while an unseen NPC wagon slides along its lane in CaravanOffScreenTravelSystem; the real drive skips it, so CaravanDriveSystem and CaravanCrashSystem need not complete dependencies for it.
public struct CaravanSlidingUnseen : IComponentData, IEnableableComponent { }

// What the player pressed in the panel. CaravanShopSystem applies and clears it.
[InternalBufferCapacity(0)]
public struct CaravanShopRequest : IBufferElementData
{
    public CaravanShopRequestKind kind;
    public ResourceType resourceType;
    public int quantity;
}

// Enable on a wagon to send it somewhere; CaravanItinerarySystem consumes it at its next stop.
public struct CaravanItineraryOverride : IComponentData, IEnableableComponent
{
    public Entity destinationZone;
}

public struct CaravanStopZone : IComponentData
{
    public CaravanStopZoneKind kind;
    public float minimumStayHours;
    public float maximumStayHours;
}

[InternalBufferCapacity(4)]
public struct CaravanStopBay : IBufferElementData
{
    public float3 position;
    public float headingDegrees;
    public Entity occupant;
}

public struct TravellingCaravanSettings : IComponentData
{
    public float cruiseSpeedFraction;
    public float fleeSpeedFraction;
    public float campHourStart01;
    public float campHourEnd01;
    public float lookaheadMetres;
    public float railFollowStartsAtStrategicMix01;
    public float railFollowFullAtStrategicMix01;
    public float railLookaheadMetres;
    public float laneWanderMetres;
    public float laneWanderWavelengthMetres;
    public float laneCorrectionPerSecond;
    public float waypointReachedMetres;
    public float arrivalRadiusMetres;
    public float arrivalOvershootMetres;
    public float brakeLookaheadSeconds;
    public float blockedSecondsBeforeGoingRound;
    public float fleeOffRoadSeconds;
    public float braveryToStandAndFight;
    public float firstDepartureDelaySeconds;
    public float calmAfterAttackSeconds;
    public float abandonChanceWhenFrightened;
    public float banditSpotsPlayerMetres;
    public float banditDismountMetres;
    public float banditGivesUpMetres;
    // CaravanPopulationSystem keeps the wagons that still have a crew inside this band (owner, section 0 answer 6: 5 to 10).
    public int minimumWagonCount;
    public int maximumWagonCount;
}

// One pristine copy of a wagon per crew kind, made a Prefab by CaravanPopulationSystem on the first frame wagons exist,
// so upkeep and a save load can spawn more without a prefab reference in the scene.
[InternalBufferCapacity(3)]
public struct CaravanWagonTemplate : IBufferElementData
{
    public Entity wagonPrefab;
    public CaravanCrewKind crewKind;
    public int startingCount;   // pristine wagons of this kind seen when the templates were taken: the mix upkeep refills towards
}

// On the entity CaravanPopulationSystem creates for itself, beside the CaravanWagonTemplate buffer.
public struct CaravanPopulationState : IComponentData
{
    public byte templatesTaken;
    public float secondsUntilNextCheck;
    public Random random;
}

// One wagon in the save. Zones are scene entities, so they are found again by position; no bool fields, because the
// save layer copies raw bytes.
public struct TravellingCaravanSnapshotEntry
{
    public float3 position;
    public quaternion rotation;
    public TravellingCaravanPhase phase;
    public CaravanCrewKind crewKind;
    public byte livingCrewCount;
    public byte hasOccupiedZone;
    public byte hasDestinationZone;
    public byte occupiedBayIndex;
    public byte destinationBayIndex;
    public UnitType crewUnitType;
    public float laneOffsetMetres;
    public int healthAmount;
    public float3 occupiedZonePosition;
    public float3 destinationZonePosition;
    public float staySecondsLeft;
    public uint randomState;
    public FixedList128Bytes<CaravanCargo> cargo;   // seven rows
}

// On the Player (GameData has no room left beside the trade, ledger and population snapshots): IPersist holds no buffers or
// entities, so the wagons are copied into a fixed list.
public struct TravellingCaravanSnapshot : IComponentData, IPersist
{
    public byte hasData;
    public FixedList4096Bytes<TravellingCaravanSnapshotEntry> wagons;   // about seventeen wagons; the band tops out at ten
}
