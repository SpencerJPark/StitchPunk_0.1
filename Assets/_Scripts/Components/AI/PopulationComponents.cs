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
    // Fillers only: how long this one has been out of the camera's view and beyond the Puppet radius.
    public float secondsOutOfSight;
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
    // As authored. wantedCount is this while the role is awake and 0 while its schedule says Sleep.
    public int authoredCount;
    public int wantedCount;
    public int liveCount;
}

// A door or a gate of a district: bodies come and go here. Carries a disabled UnitSpawner.
public struct PopulationDoor : IComponentData
{
    public int districtId;
}

// On a work-post entity.
public struct HeroPost : IComponentData
{
    public byte roleIndex;
    // What the rest of the household is: idler, child, old person.
    public byte familyRoleIndex;
    public int districtId;
    public int homeSpotId;
    // The household spawns at this door (same subscene, so the baked handle is valid). Never saved.
    public Entity homeDoorEntity;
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
    public DamageSource damageSource;   // PlayerCombat: HitFeedbackSystem picks push/hit-stop per attack
    public float3 sourcePosition;       // push direction source; valid even when attacker is Null (thrown items, hazards)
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
    // Set by the load, cleared when the household has been spawned again.
    public bool respawnHouseholdAfterLoad;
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

// What UnitSpawner.populationSlotKey and SpawnedForPopulationSlot.slotKey mean. Any other value is a HeroPost's work spotId.
public static class PopulationSlotKeys
{
    public const int Filler = 0;
    public const int MobReinforcement = -2;
    // A member of a walking group; the stamp's districtId field then carries CrowdGroup.groupId.
    public const int CrowdGroup = -3;
    // Citizen.roleIndex of a body with no role: it follows no schedule and counts toward no district quota.
    public const byte NoRoleIndex = 255;
}

// A group that walks together behind one shepherd (a package Horde). On the group's own entity, with a disabled UnitSpawner.
public struct CrowdGroup : IComponentData
{
    public int groupId;
    public int memberCount;
    public byte roleIndex;
    public bool hasSpawned;
    // Made when the first member arrives. Never saved.
    public Entity hordeEntity;
}

