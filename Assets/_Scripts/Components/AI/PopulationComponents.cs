using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

public struct Citizen : IComponentData
{
    public PopulationKind kind;
    // Index into CitizenRoleLibraryBlob.roles.
    public byte roleIndex;
    // 0 = belongs to no district.
    public int districtId;
}

// Zeroed on fillers.
public struct Resident : IComponentData
{
    public int homeSpotId;
    public int workSpotId;
}

public struct HouseholdMember : IComponentData
{
    // 0 = none. Kept through zombification.
    public int householdId;
    public bool isPostHolder;
    // 0 = staying.
    public float moveOutAtWorldDay;
}

public struct HouseholdGrudge : IComponentData, IEnableableComponent { }

public struct Immortal : IComponentData { }

public struct Indoors : IComponentData, IEnableableComponent
{
    public double untilWorldSeconds;
}

public struct InteractionSpot : IComponentData
{
    // Hash of the baked world position, stable across tile loads and saves.
    public int spotId;
    public ScheduleBlock scheduleBlock;
    public bool isLongStay;
    public bool hidesOccupant;
}

public struct District : IComponentData
{
    public int districtId;
    public float radiusMetres;
    // 40 for a town, 100 or more for a city (owner).
    public int mobFullSize;
}

public struct DistrictRoleQuota : IBufferElementData
{
    public byte roleIndex;
    public int wantedCount;
    public int liveCount;
}

// On a work-post entity.
public struct HeroPost : IComponentData
{
    public byte roleIndex;
    public int homeSpotId;
    public int minimumFamilySize;
    public int maximumFamilySize;
}

public struct SpawnedForPopulationSlot : IComponentData
{
    // HeroPost: the work spotId. Filler door: 0. Mob reinforcement: MobRules.MobReinforcementSlotKey.
    public int slotKey;
    public int districtId;
}

// Frame-local singleton list, cleared at the start of DamageEventSystem.
public struct WitnessEvents : IComponentData
{
    public NativeList<WitnessEvent> events;
}

public struct WitnessEvent
{
    public Entity victim;
    public Entity attacker;
    public float3 position;
    public int damageAmount;
    public bool wasLethal;
}

// Singleton, saved. 4096 bytes holds about 120 hero slots.
public struct PopulationSnapshot : IComponentData, IPersist
{
    public byte hasData;
    public FixedList4096Bytes<HeroSlotRecord> heroSlots;
    public int nextHouseholdId;
}

public struct HeroSlotRecord
{
    public int workSpotId;
    public int householdId;
    public HeroSlotState state;
    public float vacantSinceWorldDay;
    public float refillAtWorldDay;
    public uint designSeed;
}

public struct DistrictOutrage : IComponentData
{
    public float outrage;
    public float3 lastIncidentPosition;
    public Entity mobHordeEntity;
    public int largestMemberCount;
    public float secondsPlayerHasBeenOutside;
}

public struct MobMember : IComponentData, IEnableableComponent
{
    public Entity districtEntity;
    public UnitType unitTypeBeforeMob;
    public bool wasGivenWeapon;
}

// The one way into a mob, for recruits and for spawned reinforcements.
public struct MobJoinRequest : IComponentData, IEnableableComponent
{
    public Entity districtEntity;
}

// Singleton. Spots are found by id because tiles unload and a save replaces entities; rebuilt when the set of spots changes.
public struct InteractionSpotRegistry : IComponentData
{
    public NativeHashMap<int, Entity> spotEntityById;
}
