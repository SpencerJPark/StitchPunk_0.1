---
title: Simulation Tiers + World Interactions, build spec
status: built 2026-12-08, Waves 0 to 8 and the completion pass (hero slots saved, melee weapons, mob on the shared field). Owner checks in verify-simulation-tiers.md
created: 2026-12-08
area: AI, Movement, Terrain, Interactions, Population
design: SimulationTiers_System.md
---

# Simulation Tiers + World Interactions: build spec

The design, the owner's words and the reasons are in [`SimulationTiers_System.md`](SimulationTiers_System.md).
This file is what a fresh session builds from. Where the two disagree, this file wins (section 2 lists the
corrections) and the disagreement goes in the log (section 9).

## 1. Read first, in this order

1. Root `CLAUDE.md`, then `Vault/Code/RULES.md`, `Gotchas.md`, `Contracts.md`.
2. `SimulationTiers_System.md` in full, then this file in full.
3. `Code/Systems_AI.md`, `Systems_Movement.md`, `Terrain.md` section "Streaming and the abstract
   tier", `Performance.md` section "How to measure from the MCP".
4. Only then the files a task names. Do not read the other plans.

Execution protocol: `Specs/Cutscene_Roadmap.md` section 4, items 2 to 8, with these differences.
The gate is `python Tools/devloop/devloop.py gate StitchPunk.Systems` (or the assembly touched) once per
wave, then the Editor pass (refresh, console, rebake). Workers are `worker`, checkers are `verifier`, both
Sonnet, neither touches `mcp__UnityMCP__*`. There are no hard owner stops: every owner look goes into
`verify-simulation-tiers.md` at the end (standing rule: unseen checkpoints close as accepted).

## 2. Facts checked against the code on 2026-12-08

Names marked *(verify)* were not opened; grep before relying on them.

| Fact | Where |
|---|---|
| Unit capsules already do not collide with each other: layer 6, exclude mask 1663 includes layer 6 | `Assets/Prefabs/Units/BaseUnit.prefab` CapsuleCollider |
| Zoom amount is the static `StrategicZoomState.Mix01` (0 normal view, 1 fully out); `IsStrategicTarget` is the target state | `MonoBehaviours/StrategicZoomState.cs:9`, driven by `StrategicRigDriver.cs` |
| No ECS component carries zoom. `CameraView { float3 center; float viewRadius; }` singleton carries the view | `Components/Audio/SoundComponents.cs:35` |
| Systems that need zoom today read `Shader.GetGlobalFloat(_StrategicLayerFade)` | `FarViewSmallThingCullSystem.cs:34` |
| `UtilityBrain : IComponentData, IEnableableComponent { UnitType unitType; }`; disabled cuts every awareness and scoring system | `Components/AI/UtilityAiComponents.cs:7` |
| `ThinkRate { float interval; float timeUntilNextThink; bool wasIdle; }`, baked from `unitSo.thinkInterval` | `ThinkComponents.cs:6`, `Utils/Presentation/UnitBakingUtil.cs:19` |
| `ThinkScheduleJob` is `[WithAll(UtilityBrain)]` and raises `ActionRequest` when the timer is due | `ThinkScheduleSystem.cs:29` |
| The system that sees victim and attacker on every hit is `DamageEventSystem` (not `DamageResolutionSystem`); it enables `Dead` at :150 and checks `DodgeInvulnerable` at :89 | `Systems/CombatSystemGroup/CombatReactionSystemGroup/DamageEventSystem.cs` |
| `Health` stores no killer entity; after `DamageEventSystem` the attacker is gone | `Components/Units/UnitComponents.cs:22` |
| `Despawn : IComponentData, IEnableableComponent { DespawnMode mode; }`; pooled when `PoolOwner` is present and mode is not `ForceDestroy`; pool cap 64 per `UnitType` | `Components/Spawners/SpawnerComponents.cs:4`, `Systems/DespawnSystemGroup/DespawnSystem.cs` |
| Units are spawned by enabling `UnitSpawner { UnitType unitType; int spawnCount; float range; }` on a spawner entity that has a `LocalTransform`; `UnitSpawnerSystem` reclaims pooled bodies first and spawns out of `CameraView` | `SpawnerComponents.cs:15`, `Systems/SpawnSystemGroup/UnitSpawnerSystem.cs` |
| `NewlySpawned` (enableable) marks this frame's arrivals, fresh or reclaimed; init systems live in `SpawnInitSystemGroup` | `SpawnerComponents.cs:35` |
| A random design is rolled by `DesignRandomizeSystem` on `[WithAll(NewlySpawned, RandomizeDesign)]`, which then disables `RandomizeDesign`. Nothing re-enables it on a reclaim | `Systems/SpawnInitSystemGroup/DesignRandomizeSystem.cs:56` |
| Zombify and revive edit the same entity in place (`ZombifyRequest`, `ReviveRequest`, `SwapBrainRequest`); the result has `Undead` and an enabled `PlayerUnitBrain` | `Systems/HealthSystemGroup/` |
| `IPersist` is a marker; only blittable components save, `Entity` fields and buffers do not. Singleton snapshots use `FixedList4096Bytes<T>` | `Components/Save/PersistComponents.cs:5`, `TradeBoardSnapshot` in `Components/Trade/TradeComponents.cs:144` |
| The interaction library holds **one entry per `ActionType`**, so a new kind of spot needs a new `ActionType` (append only) | `Systems/PostBakingSystemGroup/InteractionLibraryBakingSystem.cs` |
| `InteractionAuthoring` has `ActionType actionType; bool playerInteractable;` and bakes an enabled `Interaction { action }` | `Authoring/AI/InteractionAuthoring.cs` |
| `SpatialHashRegistry` has `waypointCells`, `interactionCells` (key `SpatialInteractionKey { int2 cell; NeedType needType; }`), `itemCells`; `CELL_SIZE = 20f`; no `unitCells` yet | `Components/AI/SpatialHashRegistry.cs`, `Systems/GameManagerSystemGroup/InteractionSpatialHashSystem.cs` |
| `AIPriorityTier` is a static class of int consts (`Idle 0 … Leash 5`) | `Data/Enums/AIPriorityTier.cs` |
| `FleeAwarenessJob` sets `priority = FLEE_CRITICAL_PRIORITY` when `WouldBreakOffToFlee(...)` | `FleeAwarenessSystem.cs:146` |
| `AttackFaction : IBufferElementData { FactionType faction; }` lists who a unit attacks; `Faction { FactionType factionType; }` | `UtilityAiComponents.cs:82-87` |
| `AbstractTransitionJob` excludes `PinnedActive, PlayerUnitBrain, TerrainNavFocus, Dead, CutsceneActor, Parent`; go-active is `TryGoActive` (:239); parking is the private `SwitchSimulationOff` (:217) | `Systems/TerrainSystemGroup/AbstractTransitionSystem.cs` |
| Package `Movement { moveSpeed, runSpeed, rotationSpeed, float3 targetPosition, isMoving, isRunning }`; `UnitMoverJob` casts the collider every frame | `Packages/com.dotsmovementtoolkit/Runtime/` |
| `UnitGravityJob` already skips a unit standing still except every 8th update; moving units ray every update | `UnitGravitySystem.cs:64-87` |
| Wall check helper: `PathfindingUtils.IsWalkable(float3 worldPos, int width, int height, NativeArray<byte> costMap, float gridNodeSize, float3 gridOrigin, byte wallCost)`; `wallCost` is on `NavGridSettings`; layer 0 only | `Runtime/Utils/PathfindingUtils.cs:104` |
| `HordeUtils.CreateHorde / JoinHorde / LeaveHorde` take an `EntityManager` and need a `HordeRegistry`; no game code calls Create or Join today | `Runtime/Utils/HordeUtils.cs` |
| A system file's folder must be named after its `[UpdateInGroup]` group; ordering attributes never cross groups | `Tests/SystemPlacementConformanceTests.cs`, `SystemGroupOrderTests.cs` |

Corrections to the design doc that follow from this:

- The damage hook goes in `DamageEventSystem`.
- `CameraViewState` is renamed `SimulationViewState` to keep clear of the existing `CameraView`.
- The gravity cut is already half built; only the mover's collider cast is a candidate for Wave 4.
- New spot kinds cost a new `ActionType` and a behaviour asset each (Wave 5 content tasks).

## 3. Owner questions: built as settings on the recommended value

None of these blocks the build. Each is one field on the settings asset the owner can change.

| | Setting | Default |
|---|---|---|
| ST-Q1 | `maximumFullBrainCost` (owner is for the cap, and asked that brain complexity count); district quotas are per-district data | 40 |
| ST-Q6 | what sets a mob off and how big: `mobFormsAtOutrage`, `outragePerKill`, `outragePerHit`, `maximumMobSize` (Wave 7b) | 3, 1, 0.1, 30 |
| ST-Q2 | answered by the owner 2026-12-08: only hits on the player or the caravan pull the camera in, never hits on minions, and it is damage based: about three melee hits or one bullet. `cameraPullInDamageFractionOfMaxHealth`, `cameraPullInDamageWindowSeconds` | set from weapon data (see section 5), 8 |
| ST-Q4 | `pullInOnAttack`, `pullInOnTalkApproach`. Both automatic; a prompt needs HUD work and is not in this run | true, true |
| ST-Q5 | Not built. How far units are drawn belongs to Big World "L4 units and crowd" | n/a |

Settled by the owner, do not re-ask: story / hero / filler (ST-D8), roles with district quotas, heroes
replaced after about two days, households replaced whole by moving out, a witness to a family kill turns
hostile, a zombified relative causes panic.

## 4. Pinned public surfaces

Workers code against these exactly. A task may use another task's surface in the same wave.

```csharp
// Assets/_Scripts/Data/Enums/PopulationEnums.cs
public enum SimulationTier : byte { Full, Puppet, Crowd }
public enum CrowdActivity : byte { StandStill, WalkToDestination, StandAtSpot, FollowShepherd }
public enum TierPromotionReason : byte { None, TookDamage, DealtDamage, HostileNearPlayer, ApproachingPlayerToTalk, PlayerOrder }
public enum CameraAttentionReason : byte { PlayerAttacked, CaravanAttacked, TalkApproachArrived }
public enum ScheduleBlock : byte { None, Work, Eat, Sleep, Leisure, Travel }
public enum PopulationKind : byte { Filler, Hero, Story }
public enum HeroSlotState : byte { Empty, Occupied, MovingOut, WaitingForNewHousehold }
```

```csharp
// Assets/_Scripts/Components/AI/SimulationTierComponents.cs
public struct UnitSimulationTier : IComponentData
{
    public SimulationTier current;
    public SimulationTier wanted;
    public float secondsWantedTierHasHeld;
    public float bakedThinkIntervalSeconds;   // ThinkRate.interval as baked; Puppet overrides it, Full restores it
}

// Enabled exactly while current == Crowd.
public struct CrowdAgent : IComponentData, IEnableableComponent
{
    public CrowdActivity activity;
    public float3 destination;
    public Entity spotEntity;                 // same-tile handle, re-resolved from spotId when Null
    public int spotId;
    public float secondsUntilNextDecision;
}

public struct TierPromotionRequest : IComponentData, IEnableableComponent
{
    public TierPromotionReason reason;
}

// Singleton. Absent means normal view (strategicMix01 = 0).
public struct SimulationViewState : IComponentData
{
    public float strategicMix01;
}

// One-frame signal entity, destroyed by its consumer.
public struct CameraAttentionRequest : IComponentData
{
    public Entity focusUnit;
    public CameraAttentionReason reason;
}

// Singleton baked from SimulationTierSettingsSO. Field list and defaults: section 5.
public struct SimulationTierSettings : IComponentData { /* section 5 */ }
```

```csharp
// Assets/_Scripts/Components/AI/PopulationComponents.cs
public struct Citizen : IComponentData
{
    public PopulationKind kind;
    public byte roleIndex;                    // index into CitizenRoleLibraryBlob.roles
    public int districtId;                    // 0 = belongs to no district
}

public struct Resident : IComponentData       // zeroed on fillers
{
    public int homeSpotId;
    public int workSpotId;
}

public struct HouseholdMember : IComponentData
{
    public int householdId;                   // 0 = none. Kept through zombification
    public bool isPostHolder;
    public float moveOutAtWorldDay;           // 0 = staying
}

public struct HouseholdGrudge : IComponentData, IEnableableComponent { }
public struct Immortal : IComponentData { }
public struct Indoors : IComponentData, IEnableableComponent { public double untilWorldSeconds; }

public struct InteractionSpot : IComponentData
{
    public int spotId;                        // hash(tile coordinate, per-tile index), baked
    public ScheduleBlock scheduleBlock;
    public bool isLongStay;
    public bool hidesOccupant;
}

public struct District : IComponentData { public int districtId; public float radiusMetres; public int mobFullSize; }  // mobFullSize: 40 for a town, 100 or more for a city (owner); authored per district, default 40

public struct DistrictRoleQuota : IBufferElementData
{
    public byte roleIndex;
    public int wantedCount;
    public int liveCount;
}

public struct HeroPost : IComponentData       // on a work-post entity
{
    public byte roleIndex;
    public int homeSpotId;
    public int minimumFamilySize;
    public int maximumFamilySize;
}

public struct SpawnedForPopulationSlot : IComponentData
{
    public int slotKey;                       // HeroPost: the work spotId; filler door: 0
    public int districtId;
}

// Frame-local singleton list, cleared at the start of DamageEventSystem. Name and shape from Damage Reaction DR-D4.
public struct WitnessEvents : IComponentData
{
    public NativeList<WitnessEvent> events;
}
public struct WitnessEvent { public Entity victim; public Entity attacker; public float3 position; public int damageAmount; public bool wasLethal; }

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
```

`UnitSpawner` gains two fields, default 0: `public int populationSlotKey; public int districtId;`.
`SpatialHashRegistry` gains `NativeParallelMultiHashMap<int2, Entity> unitCells` (Wave 3) and
`NativeParallelMultiHashMap<SpatialScheduleKey, Entity> scheduleSpotCells` with
`SpatialScheduleKey { int2 cell; ScheduleBlock block; }` (Wave 5).

```csharp
// Assets/_Scripts/Utils/World/SimulationTierRules.cs  (pure, Burst-safe, no lookups)
public static class SimulationTierRules
{
    public static float RadiusScaleForStrategicMix(float strategicMix01, float mixAtWhichRadiiReachZero);
    public static SimulationTier WantedTier(float distanceMetres, SimulationTier currentTier,
        float fullRadiusMetres, float puppetRadiusMetres, float dropRadiusMultiplier);
    // Lower sorts first. Pinned < targeting the player < in a fight < by distance.
    public static float FullSlotRank(bool isPinned, bool isTargetingPlayer, bool isInFight, float distanceMetres);
    // What one Full unit of this brain spends from maximumFullBrainCost. 1 for the heaviest brain.
    public static float BrainCostWeight(int totalConsiderationCount, int largestTotalConsiderationCount,
        float minimumBrainCostWeight);
}

// Assets/_Scripts/Data/Structs/AIConfigBlobs.cs  (two fields added, task T1.10)
public struct BrainBlob        { /* existing */ public int totalConsiderationCount; }  // summed over its action defs
public struct BrainLibraryBlob { /* existing */ public int largestTotalConsiderationCount; }

// Assets/_Scripts/Utils/AI/ScheduleQuery.cs
public static class ScheduleQuery
{
    public static ScheduleBlock CurrentBlock(ref CitizenRoleLibraryBlob library, byte roleIndex, float timeOfDay01);
}

// Assets/_Scripts/Utils/CrowdLife/HouseholdRules.cs
public static class HouseholdRules
{
    public static float RefillWorldDay(float vacantSinceWorldDay, float delayDays, float randomExtraDays, uint seed);
    // Each survivor gets a different day, all before refillWorldDay.
    public static float MoveOutWorldDay(float vacantSinceWorldDay, float refillWorldDay, int survivorIndex, int survivorCount);
    public static int RollFamilySize(int minimumFamilySize, int maximumFamilySize, uint seed);
}
```

```csharp
// Assets/_Scripts/Data/Structs/CitizenRoleBlobs.cs
public struct ScheduleEntryBlob { public float startTimeOfDay01; public ScheduleBlock block; }
public struct CitizenRoleBlob
{
    public BlobArray<ScheduleEntryBlob> schedule;   // sorted by startTimeOfDay01
    public bool isHeroRole;
}
public struct CitizenRoleLibraryBlob { public BlobArray<CitizenRoleBlob> roles; }
```

## 5. Settings (`SimulationTierSettingsSO` → `SimulationTierSettings`)

| Field | Default | Meaning |
|---|---|---|
| `fullRadiusMetres` | 40 | At normal view. Keep at or above the longest gun range |
| `puppetRadiusMetres` | 90 | |
| `dropRadiusMultiplier` | 1.25 | A unit leaves a tier further out than it entered |
| `strategicMixAtWhichRadiiReachZero` | 0.6 | Past this zoom only promoted units are Full |
| `maximumFullBrainCost` | 40 | A budget, not a head count (owner 2026-12-08: brain complexity varies by unit and should be a factor). Each Full unit spends its brain's weight: the heaviest brain in `BrainLibraryBlob` weighs 1, a brain with a quarter of its considerations weighs 0.25, so 40 buys 40 humans or 160 of those |
| `minimumBrainCostWeight` | 0.1 | Floor on a brain's weight, so no unit is free |
| `tierChangeDelaySeconds` | 1 | Promotion requests skip it |
| `puppetThinkIntervalSeconds` | 1 | |
| `crowdDecisionIntervalSeconds` | 4 | How often a Crowd unit picks a new leg |
| `crowdPromotionScanIntervalSeconds` | 0.5 | |
| `hostilePromotionRadiusMetres` | 25 | |
| `talkApproachRadiusMetres`, `talkApproachChancePerScan` | 12, 0.01 | |
| `cameraPullInDamageFractionOfMaxHealth` | set by T3.4 | Damage taken by the player (or by the caravan, each counted on its own) inside the window, as a share of its `Health.healthAmountMax`. T3.4 reads the melee attack and gun `damageAmount` values and picks the default so three ordinary melee hits or one bullet cross it and two melee hits do not; if no value satisfies both, the bullet rule wins and the log says so |
| `cameraPullInDamageWindowSeconds` | 8 | Damage older than this is forgotten. The caravan is the entity with the `Caravan` component (`Components/Structures/CaravanComponents.cs`). Hits on minions never count |
| `pullInOnAttack`, `pullInOnTalkApproach` | true, true | |
| `fillerRecycleDelaySeconds` | 20 | Out of view and beyond the Puppet radius this long |
| `heroReplacementDelayDays`, `heroReplacementRandomExtraDays` | 2, 1 | |
| `householdWitnessRadiusMetres` | 8 | Damage Reaction's radius |

## 6. Rules the systems must keep

1. **Who is never touched by tiers:** enabled `PlayerUnitBrain`, enabled `Dead`, enabled `CutsceneActor`,
   enabled `AbstractSimulation`, `PinnedActive`, `TerrainNavFocus`. They are Full.
2. **Demotion to Crowd is two steps.** A unit with a live behaviour (`stateMachine.activeBehavior != None`)
   first gets `ActionInterruptRequest` enabled, so `BehaviorInterruptSystem` runs its cleanup (it releases
   the interaction). Only when the unit is idle is `UtilityBrain` disabled and `CrowdAgent` enabled.
3. **Promotion is one step and immediate:** enable `UtilityBrain`, disable `CrowdAgent`, restore
   `ThinkRate.interval`, set `ThinkRate.timeUntilNextThink = 0`.
4. **The cap holds every frame.** It is a budget of brain cost (`maximumFullBrainCost`), each Full unit
   spending its brain's weight. When Full is over the budget, the worst-ranked Full unit drops to Puppet
   without the delay. The units in rule 1 hold no slot and are not counted: 56 minions (enabled
   `PlayerUnitBrain`) under an order all stay Full and the 40 slots are still all there for citizens and
   enemies.
5. **A Crowd unit never writes `StateMachine`.** It moves by issuing one `PathRequest` per leg, the same way
   `Utils/BehaviorCommands/MovementCommands.cs` does for Approach, and never re-requests every frame.
6. **Story NPCs:** `Immortal` refuses damage in `DamageEventSystem` beside the `DodgeInvulnerable` check, and
   they are baked `PinnedActive`.
7. **Fillers never go abstract.** A filler whose tile unloads is despawned to its pool.
8. **Entity handles are never saved.** Spots are found by `spotId` through `InteractionSpotRegistry`.

## 7. Waves

Each task: at most two files, named. `[P]` = parallel-safe with every other `[P]` task in its wave. A task
with a fixture keeps it only if the fixture fails with the fix reverted. Gate once at the end of each wave,
then commit with explicit paths.

### Wave 0. Measure (orchestrator, Editor)

- **M1.** In `Assets/Scenes/Sandbox/TestArea.unity`, Play mode, clone citizens to 300 through `execute_code` (the
  crowd recipe in `Terrain.md`, "Big World performance run"). Record at `StrategicZoomState.Mix01` 0 and 1:
  `UtilityAISystemGroup`, `ActionSelectionSystemGroup`, `StateMachineSystemGroup`, every awareness system,
  `MovementSystemGroup`, `UnitMoverJob (Burst)`, `UnitGravityJob (Burst)`, `PhysicsSystemGroup`,
  `AnimationToolkitSystemGroup`, `SimulationSystemGroup`. Use the `ProfilerRecorder` recipe in
  `Performance.md`. Write the table into `Performance.md` and into section 9 here.
- **M1b.** Repeat M1's AI groups with 300 of the simplest-brained hostile in the unit library (fewest
  considerations in `BrainLibraryBlob`). Log the per-unit AI time ratio against the citizen beside the ratio
  of consideration counts. If they differ by more than two times, say so in section 9: the weight in
  `BrainCostWeight` is then a poor stand-in and needs a measured table instead.
- **M2. Decide Wave 4** from M1: build it only if `UnitMoverJob` summed across workers is over 1.0 ms at 300
  units. Otherwise mark Wave 4 "not built, measured" in section 9.
- **M3. Decide tasks T3.7 and T3.8** the same way: convert `EnemyAwarenessSystem` and `SocialAwarenessSystem`
  to unit cells only if either is over 0.5 ms at 300.

### Wave 1. Surfaces (all `[P]`)

| Task | Files | Fixture |
|---|---|---|
| T1.1 | new `Data/Enums/PopulationEnums.cs` | none (enums) |
| T1.2 | new `Components/AI/SimulationTierComponents.cs` | none (data) |
| T1.3 | new `Components/AI/PopulationComponents.cs` | none (data) |
| T1.4 | new `Data/SOs/SimulationTierSettingsSO.cs`, new `Authoring/AI/SimulationTierSettingsAuthoring.cs` (skill `dots-authoring-baker`) | none |
| T1.5 | new `Utils/World/SimulationTierRules.cs`, new `Tests/SimulationTierRulesTests.cs` | zoom scale reaches 0 at the setting; a unit between enter and drop radius keeps its tier; rank order pinned < targeting < fight < distance; `BrainCostWeight` is 1 for the largest brain, 0.25 for a quarter of it, and never below the minimum |
| T1.6 | new `Utils/CrowdLife/HouseholdRules.cs`, new `Tests/HouseholdRulesTests.cs` | refill day is at least `delayDays` later; every survivor's move-out day is distinct and before the refill day; family size inside the range |
| T1.7 | edit `Utils/Presentation/UnitBakingUtil.cs` | none. Bakes on every brain unit, next to the abstract components (:132): `UnitSimulationTier` (with `bakedThinkIntervalSeconds`), `CrowdAgent` disabled, `TierPromotionRequest` disabled, `Citizen`, `Resident`, `HouseholdMember`, `HouseholdGrudge` disabled, `Indoors` disabled, `SpawnedForPopulationSlot` |
| T1.8 | edit `MonoBehaviours/StrategicRigDriver.cs` | none. Each frame writes `SimulationViewState.strategicMix01 = StrategicZoomState.Mix01` into the default world, creating the singleton once (copy how `AudioManager` writes `CameraView`) |
| T1.9 | edit `Components/Spawners/SpawnerComponents.cs`, edit `Systems/SpawnSystemGroup/UnitSpawnerSystem.cs` | PlayMode: a unit spawned from a spawner with `populationSlotKey = 7` carries `SpawnedForPopulationSlot.slotKey == 7`. Mirror how `SpawnedByMarker` is stamped (grep it) |
| T1.10 | edit `Data/Structs/AIConfigBlobs.cs`, edit `Systems/PostBakingSystemGroup/BrainLibraryBakingSystem.cs` | none (bake data; T2.1 reads it). Where the baker allocates `actionDefIndices` (:150) it also writes `totalConsiderationCount`, the sum of `considerations.Length` over that brain's action defs, and after the loop `largestTotalConsiderationCount`. A blob layout change: recompile and re-run before trusting the first EditMode run |

Orchestrator after the wave: create the settings asset and put `SimulationTierSettingsAuthoring` in
`TestArea`'s subscene and `CampLoop_Sub`.

### Wave 2. Tier core

| Task | Files | Fixture |
|---|---|---|
| T2.1 | new `Systems/TerrainSystemGroup/SimulationTierAssignmentSystem.cs`, new `Tests/PlayMode/SimulationTierAssignmentTests.cs` | manual `World`: (a) 60 units of the heaviest brain inside the Full radius with budget 40 gives exactly 40 Full, and 60 units of a brain weighing 0.25 are all Full (weight read from `BrainLibraryBlob.brains[(int)utilityBrain.unitType]`, no per-unit field); (b) a Crowd unit with `TierPromotionRequest` is Full with `UtilityBrain` enabled after one update; (c) a busy unit wanted at Crowd gets `ActionInterruptRequest` and keeps its brain that update; (d) `strategicMix01 = 1` leaves only promoted units Full |
| T2.2 `[P]` | edit `Systems/CombatSystemGroup/CombatReactionSystemGroup/DamageEventSystem.cs` | PlayMode if a `DamageEventSystem` fixture exists to copy (grep `Tests/PlayMode`), else static review logged: a hit enables `TierPromotionRequest` on victim and attacker; `Immortal` target takes no damage; the hit is appended to `WitnessEvents` |
| T2.3 `[P]` | new `Systems/PresentationSystemGroup/SimulationTierDebugMarkerSystem.cs`, new `Editor/Diagnostics/SimulationTierDebugMenu.cs` | none. Menu `Stitch Punk/Diagnostics/Toggle Simulation Tier Markers` creates or destroys a `SimulationTierDebug` singleton; while it exists the system draws a 2 m `Debug.DrawLine` above each unit: green Full, yellow Puppet, grey Crowd, and logs the three counts once a second |

`SimulationTierAssignmentSystem`: `[UpdateInGroup(typeof(TerrainSystemGroup))]`,
`[UpdateAfter(typeof(AbstractArrivalSystem))]`. Single-threaded job. Promotion requests every frame; the
distance pass gives each unit a turn every 10th frame by `entity.Index` (the `AbstractTransitionJob`
pattern). Focus position: the `TerrainNavFocus` entity's `LocalTransform`. Puppet sets
`ThinkRate.interval = max(baked, puppetThinkIntervalSeconds)`.

Orchestrator: Editor pass, then capture the Game view at Mix01 0, 0.5 and 1 with markers on
(`Captures/SimulationTiers/`).

### Wave 3. Crowd, promotion, camera

| Task | Files | Fixture |
|---|---|---|
| T3.1 | edit `Components/AI/SpatialHashRegistry.cs`, edit `Systems/GameManagerSystemGroup/InteractionSpatialHashSystem.cs` | PlayMode: a living unit at a known position is found in `unitCells` under `GetCell(position)`; a dead one is not. This is `CrowdScaleAwareness_System.md` phase 1 |
| T3.2 `[P]` | new `Systems/CrowdLifeSystemGroup/CrowdActivitySystem.cs`, new `Tests/PlayMode/CrowdActivityTests.cs` | a Crowd unit with `StandStill` issues no `PathRequest`; one with `WalkToDestination` issues exactly one over 100 updates and picks a new waypoint from `waypointCells` on arrival |
| T3.3 `[P]` | new `Systems/UtilityAISystemGroup/UtilityAwarenessSystemGroup/CrowdPromotionScanSystem.cs`, new `Tests/PlayMode/CrowdPromotionScanTests.cs` | a Crowd unit whose `AttackFaction` holds `Player` inside `hostilePromotionRadiusMetres` gets `TierPromotionRequest { HostileNearPlayer }`; one outside does not; a friendly one never does at chance 0 |
| T3.4 `[P]` | new `Systems/CrowdLifeSystemGroup/CameraAttentionSystem.cs`, new `Tests/PlayMode/CameraAttentionTests.cs` | damage on the player below the threshold creates no `CameraAttentionRequest`; crossing it inside the window creates one `{ PlayerAttacked }`; the same damage spread wider than the window creates none; the caravan (`Caravan`) is counted on its own and gives `{ CaravanAttacked }`; any damage to minions creates none. `WitnessEvent` gains `public int damageAmount;` |
| T3.5 `[P]` | edit `MonoBehaviours/StrategicRigDriver.cs` | none. Consumes `CameraAttentionRequest`: sets the strategic target off through the same call the zoom input uses (find the writer of `StrategicZoomState.IsStrategicTarget`), honouring the two settings, then destroys the entity |
| T3.6 `[P]` | edit `Code/Systems_AI.md`, edit `Code/Contracts.md` | none. Tier section, the two new requests, the `WitnessEvents` list |
| T3.7, T3.8 `[P]` | `EnemyAwarenessSystem.cs` / `SocialAwarenessSystem.cs`, one each | only if M3 says so; A/B per `CrowdScaleAwareness_System.md` section 10 |

T3.1 lands first inside the wave (T3.3 reads `unitCells`); the rest code against the surface.

### Wave 4. Mover cut (only if M2 says so)

| Task | Files | Fixture |
|---|---|---|
| T4.1 | package `Runtime/Components/MovementComponents.cs`, `Runtime/Systems/MovementExecutionSystemGroup/UnitMoverSystem.cs` | new `Tests/PlayMode/CrowdWallInvariantTests.cs`: 200 units with `Movement.usesNavGridCollisionOnly` walk random targets in a walled grid for 2,000 updates; none is ever in a cell where `PathfindingUtils.IsWalkable` is false. Must fail with the step check removed |
| T4.2 | edit `SimulationTierAssignmentSystem.cs` | sets `usesNavGridCollisionOnly` true on demotion to Crowd, false on promotion; one assert added to the T2.1 fixture |

`Movement` gains `public bool usesNavGridCollisionOnly;` (default false, so nothing changes for other users).
When true `UnitMoverJob` skips `CastCollider` and the turn check, and refuses a step whose end fails
`IsWalkable`. Follow the package's own version and changelog rule in its README.

### Wave 5. Interactions, spots, schedules

| Task | Files | Fixture |
|---|---|---|
| T5.1 `[P]` | edit `Data/SOs/InteractionSO.cs`, edit `Data/Structs/InteractionBlobs.cs` | none. Adds `ScheduleBlock scheduleBlock; bool isLongStay; bool hidesOccupant; string farViewPoseClipName` (blob: a hash, resolved the way named playback resolves clip names, see `Systems_Animation.md`) |
| T5.2 | edit `Systems/PostBakingSystemGroup/InteractionLibraryBakingSystem.cs` | none; after T5.1. Copies the four fields |
| T5.3 `[P]` | edit `Authoring/AI/InteractionAuthoring.cs`, new `Systems/GameManagerSystemGroup/InteractionSpotRegistrySystem.cs` | PlayMode: two baked spots register under distinct `spotId`s and resolve back to their entities; a destroyed spot stops resolving. The baker adds `InteractionSpot` with the id |
| T5.4 `[P]` | role library through skill `dots-blob-library` (five files; split across two workers): `Data/SOs/CitizenRoleSO.cs`, `Data/Structs/CitizenRoleBlobs.cs`, `Components/EntityLibraries.cs` pair, `Authoring/EntityLibraries/CitizenRoleLibraryAuthoring.cs`, `Systems/PostBakingSystemGroup/CitizenRoleLibraryBakingSystem.cs` | covered by T5.5 |
| T5.5 `[P]` | new `Utils/AI/ScheduleQuery.cs`, new `Tests/ScheduleQueryTests.cs` | a three-entry schedule returns the right block at each boundary, wraps past midnight, and returns `None` for an empty role |
| T5.6 `[P]` | edit `Data/Enums/AiEnums.cs` | none. Appends to `ActionType`, in this order: `WorkAtPost, GoHome, EatAtTable, Loiter, PassThroughGate, Fish, RestAtCampfire` |
| T5.7 | edit `SpatialHashRegistry.cs`, edit `InteractionSpatialHashSystem.cs` | PlayMode: a spot with `scheduleBlock = Work` is found under `(cell, Work)` |
| T5.8 | new `Systems/UtilityAISystemGroup/UtilityAwarenessSystemGroup/ScheduleAwarenessSystem.cs`, new `Tests/PlayMode/ScheduleAwarenessTests.cs` | a hero in the Work block gets one `UtilityActions` entry targeting its work spot at `AIPriorityTier.Ambient` with a valid `actionDefIndex`; outside the block it gets none; a hero whose brain lacks the action gets none |
| T5.9 | edit `CrowdActivitySystem.cs` | extends the T3.2 fixture: a Crowd hero in the Work block walks to its spot and switches to `StandAtSpot`; a Crowd filler picks a free spot of the block's kind from `scheduleSpotCells` or a waypoint |
| T5.10 | new `Editor/ContentAuthoring/WorldInteractionSetup.cs` | none. Menu `Stitch Punk/Content/Create World Interaction Assets`, safe to run twice. Per new `ActionType`: an `InteractionSO`, a `BehaviorSO` cloned from the Sit behaviour (approach, play clip, wait, release), a utility action wired into the citizen brain, and a prefab with `InteractionAuthoring`. Clips are placeholders (idle or sit); list them in section 9 for the art lane. Roles: factory worker, shopkeeper, old person, idler, child, night worker, shopper, fisherman |

Orchestrator: run the T5.10 menu, rebake, confirm a citizen in `TestArea` walks to a stall and stands.

### Wave 6. Population

| Task | Files | Fixture |
|---|---|---|
| T6.1 `[P]` | new `Authoring/AI/DistrictAuthoring.cs`, new `Authoring/AI/HeroPostAuthoring.cs` | none. `DistrictAuthoring` bakes `District` + the `DistrictRoleQuota` buffer; door and gate prefabs carry `UnitSpawner` (disabled) so they can spawn |
| T6.2 `[P]` | new `Systems/SpawnSystemGroup/FillerPopulationSystem.cs`, new `Tests/PlayMode/FillerPopulationTests.cs` | a district wanting 10 shoppers and holding 4 enables a door spawner for the shortfall with `districtId` set; at quota it enables none; `wantedCount` follows the role's schedule (0 while the role sleeps) |
| T6.3 `[P]` | new `Systems/SpawnInitSystemGroup/CitizenRoleInitSystem.cs`, new `Tests/PlayMode/CitizenRoleInitTests.cs` | a `NewlySpawned` filler takes the most under-filled role of its district and has `RandomizeDesign` enabled before `DesignRandomizeSystem` runs, on a first spawn and on a reclaim |
| T6.4 `[P]` | new `Systems/DespawnSystemGroup/FillerRecycleSystem.cs`, new `Tests/PlayMode/FillerRecycleTests.cs` | a filler at a `hidesOccupant` spot gets `Despawn { ReturnToPool }`; one in view does not; a hero, a `Dead` unit and a minion never do. Model on `DeliveredUnitDespawnSystem` |
| T6.5 | new `Systems/SpawnSystemGroup/HeroHouseholdSystem.cs`, new `Tests/PlayMode/HeroHouseholdTests.cs` | an `Empty` slot spawns a household at once; killing the post-holder sets `MovingOut` and gives each survivor a `moveOutAtWorldDay`; a survivor past its day gets `Despawn`; at `refillAtWorldDay` a new household spawns with a different `householdId`; killing a non-post-holder changes nothing |
| T6.6 `[P]` | new `Systems/SpawnInitSystemGroup/HeroHouseholdInitSystem.cs` | covered by T6.5. Stamps `Citizen.kind = Hero`, `Resident`, `HouseholdMember` on arrivals whose `SpawnedForPopulationSlot.slotKey != 0`; first arrival is the post-holder |
| T6.7 `[P]` | edit `Systems/TerrainSystemGroup/AbstractTransitionSystem.cs`, edit `Tests/PlayMode/Terrain/AbstractTransitionTests.cs` | a unit with `Indoors` enabled and `untilWorldSeconds` in the future is parked on a loaded tile and is not materialised; once the time passes it is. Existing tests stay green |
| T6.8 `[P]` | new `Systems/CombatSystemGroup/CombatReactionSystemGroup/HouseholdWitnessSystem.cs`, new `Tests/PlayMode/HouseholdWitnessTests.cs` | a lethal `WitnessEvent` whose attacker is the player or has `PlayerUnitBrain` enabled gives `HouseholdGrudge` and an `AttackFaction { Player }` entry to same-household units within the radius; other households and units outside it get nothing. `[UpdateAfter(typeof(DamageEventSystem))]` |
| T6.9 `[P]` | edit `Systems/UtilityAISystemGroup/UtilityAwarenessSystemGroup/FleeAwarenessSystem.cs` | add a case to the existing flee fixture (grep `Tests` for `FleeAwareness`): a threat that is `Undead` with the unit's own `householdId` forces `FLEE_CRITICAL_PRIORITY` at full health and full bravery |
| T6.10 | new `Systems/SaveSystemGroup/PopulationSnapshotSystem.cs`, new `Tests/PlayMode/PopulationSnapshotTests.cs` | hero slot records survive a write and a read; a restored `Occupied` slot respawns its household with the stored `designSeed` and `householdId`. Read `Code` save notes first; model on how `TradeBoardSnapshot` is written and restored |

`HeroHouseholdSystem` owns `PopulationSnapshot.heroSlots`. It reads world days from
`WorldClock.totalWorldSeconds / secondsPerDay`. A zombified post-holder (enabled `PlayerUnitBrain`) counts as
gone. Hero identity across a reload is the `designSeed`; if `DesignRandomizeSystem` cannot be seeded per
unit, stop that part, log it in section 9, and leave heroes re-rolled on load.

### Wave 7. Shepherds (may be cut; log it if so)

| Task | Files | Fixture |
|---|---|---|
| T7.1 | new `Authoring/AI/CrowdGroupAuthoring.cs`, new `Systems/SpawnInitSystemGroup/CrowdGroupInitSystem.cs` | PlayMode: a group of 6 becomes one `Horde` with 6 `HordeMemberBuffer` entries through `HordeUtils.CreateHorde` and `JoinHorde` |
| T7.2 | edit `CrowdActivitySystem.cs` | a shepherd's new destination is written to `Horde.targetPosition` with `needsPathUpdate`; members with `FollowShepherd` issue no `PathRequest` of their own |

### Wave 7b. Angry mobs (design doc 5.4a; does not need Wave 7)

Pinned for this wave (paste into every brief):

```csharp
// Data/Enums/UnitType.cs: append `MobMember` to UnitType (append only, assets serialize the int)
// Components/AI/PopulationComponents.cs
public struct DistrictOutrage : IComponentData { public float outrage; public float3 lastIncidentPosition; public Entity mobHordeEntity; public int largestMemberCount; public float secondsPlayerHasBeenOutside; }
public struct MobMember : IComponentData, IEnableableComponent { public Entity districtEntity; public UnitType unitTypeBeforeMob; public bool wasGivenWeapon; }
public struct MobJoinRequest : IComponentData, IEnableableComponent { public Entity districtEntity; }  // the one way into a mob, for recruits and for spawned reinforcements
// Utils/AI/MobRules.cs  (pure)
public static class MobRules
{
    public static float OutrageAfterIncident(float outrage, bool wasLethal, float outragePerKill, float outragePerHit);
    public static float OutrageAfterDecay(float outrage, float deltaSeconds, float outrageDecayPerSecond);
    public const int MobReinforcementSlotKey = -2;  // UnitSpawner.populationSlotKey of a unit spawned to join a mob
    public static int ReinforcementsToSpawn(int membersAlive, int spawnsPending, int mobFullSize);
    public static bool ShouldBreak(int membersAlive, int largestMemberCount, float breakWhenFractionDead);
}
```

Settings added to `SimulationTierSettingsSO`: `mobFormsAtOutrage` 3, `outragePerKill` 1, `outragePerHit` 0.1,
`outrageDecayPerSecond` 0.01, `mobRecruitRadiusMetres` 30, `maximumMobSize` 30 (recruited from people already there; the rest reach `District.mobFullSize` by spawning,
owner: "people should spawn in to join the mob to make it large", "Towns 40 city more maybe 100+ if
possible"), `mobFullSizeCeiling` 100 (no district's mob grows past this; the Wave 7b check sets it),
`mobReinforcementsPerSecond` 2, `mobTargetRefreshSeconds` 2,
`mobDisbandAfterPlayerOutsideSeconds` 20, `mobBreakWhenFractionDead` 0.5, `mobJoinFactions`
(`Citizens`, `Army`), `mobImprovisedWeaponItems` (list of item SOs; the owner wants improvised weapons, on placeholder art).

| Task | Files | Fixture |
|---|---|---|
| T7b.0 | `verifier`, no edits | Reports with file:line, for section 2: what `SwapBrainSystem` changes besides `UtilityBrain.unitType` and whether swapping back is lossless; how a unit is handed and equipped with an item at run time (grep how `Bandit` gets its weapon; `ItemAttachSystem`), and if no run-time path exists, the smallest one to add; how T6.8 added and can remove an `AttackFaction` entry; whether `HordeUtils.LeaveHorde` restores solo pathing. A finding that blocks a task below is logged and that task is re-scoped, not guessed |
| T7b.1 `[P]` | edit `Data/Enums/UnitType.cs`, edit `Components/AI/PopulationComponents.cs` | none (data). `MobMember` and `MobJoinRequest` are baked disabled by T7b.3 |
| T7b.2 `[P]` | new `Utils/AI/MobRules.cs`, new `Tests/MobRulesTests.cs` | a kill adds `outragePerKill`, a hit `outragePerHit`; decay never goes below 0; `ReinforcementsToSpawn` is 0 at `mobFullSize` counting pending spawns and never negative; `ShouldBreak` is true at exactly half dead with 0.5 |
| T7b.3 | edit `Data/SOs/SimulationTierSettingsSO.cs` (+ its authoring blob fields), edit `Utils/Presentation/UnitBakingUtil.cs` | none. Bakes `MobMember` and `MobJoinRequest` disabled beside `HouseholdGrudge`; `DistrictOutrage` is added in `DistrictAuthoring`'s baker by the orchestrator |
| T7b.4 | new `Systems/CombatSystemGroup/CombatReactionSystemGroup/MobFormationSystem.cs`, new `Tests/PlayMode/MobFormationTests.cs` | `[UpdateAfter(typeof(HouseholdWitnessSystem))]`. Reads `WitnessEvents` whose attacker is the player or has `PlayerUnitBrain` enabled and whose position is inside a `District`. Fixture: two kills leave no mob, a third forms one and enables `MobJoinRequest` on the recruits; the same system then joins every unit with `MobJoinRequest` enabled (a recruit or a spawned reinforcement) and disables the request; a request for a district with no mob is dropped; recruits are only units of a `mobJoinFactions` faction inside the radius, never `Immortal`, `Dead`, enabled `PlayerUnitBrain`, or already `MobMember`; never more than `maximumMobSize`; each member has `MobMember` enabled, `SwapBrainRequest { MobMember }`, an `AttackFaction { Player }` entry, `TierPromotionRequest { HostileNearPlayer }`, and is in one `Horde` made with `HordeUtils.CreateHorde` and `JoinHorde` (these take an `EntityManager`: do the structural part on the main thread after the job, as Wave 7's T7.1 does) |
| T7b.5 `[P]` | new `Systems/CrowdLifeSystemGroup/MobSteeringSystem.cs`, new `Tests/PlayMode/MobSteeringTests.cs` | every `mobTargetRefreshSeconds` writes the `TerrainNavFocus` position to the mob's `Horde.targetPosition` with `needsPathUpdate`; no member has a `PathRequest` of its own enabled by this system; outrage decays only while the district has no mob |
| T7b.6 `[P]` | new `Systems/CrowdLifeSystemGroup/MobDisbandSystem.cs`, new `Tests/PlayMode/MobDisbandTests.cs` | player outside `District.radiusMetres` for the setting disbands; half the members `Dead` disbands; on disband every living member has `MobMember` disabled, `SwapBrainRequest { unitTypeBeforeMob }`, the `AttackFaction { Player }` entry removed unless `HouseholdGrudge` is enabled, has left the horde, and the district's `outrage` is 0 and `mobHordeEntity` is `Entity.Null` |
| T7b.7 | per T7b.0's finding: edit `MobFormationSystem.cs` plus at most one item-system file | required (owner 2026-12-08), not optional. A joining member with no `AvailableAttack` entry is given one random item from `mobImprovisedWeaponItems`, equipped so its attack is usable, and `wasGivenWeapon = true`; an armed member is left alone; on disband (T7b.6) a given weapon is removed. If T7b.0 found no run-time equip path, this task first adds the smallest one and the orchestrator splits it in two briefs. Fixture in `MobFormationTests` |
| T7b.8 `[P]` | new `Systems/SpawnSystemGroup/MobReinforcementSystem.cs`, new `Tests/PlayMode/MobReinforcementTests.cs` | while a district has a mob below `min(District.mobFullSize, mobFullSizeCeiling)`, enables door and gate `UnitSpawner`s of that district at `mobReinforcementsPerSecond`, with `populationSlotKey = MobRules.MobReinforcementSlotKey` and `districtId` set, choosing spawners by the same out-of-view test T6.4 uses and nearest the mob first; none once full, none with no mob. `largestMemberCount` rises as the mob grows, so the break rule is half of its peak |
| T7b.9 `[P]` | new `Systems/SpawnInitSystemGroup/MobReinforcementInitSystem.cs`, new `Tests/PlayMode/MobReinforcementInitTests.cs` | a `NewlySpawned` unit whose `SpawnedForPopulationSlot.slotKey` is `MobReinforcementSlotKey` is `PopulationKind.Filler` with `RandomizeDesign` enabled and gets `MobJoinRequest` for its district; it takes no role and is not counted in `DistrictRoleQuota.liveCount`. After a disband it is an ordinary over-quota filler: it walks to the nearest `hidesOccupant` spot and T6.4 recycles it |

Orchestrator after the wave: create the `MobMember` brain asset (three actions copied from the Bandit brain:
approach the target, ranged attack, melee attack; no need, talk or flee actions) and register it in the brain
library; placeholder rock, torch and pitchfork items by duplicating an existing thrown or ranged item and an existing
melee item, set on `mobImprovisedWeaponItems`. Check with the tier markers, in a district authored with `mobFullSize` 40 and again with 100 and with 150,
that the mob is all green (Full), and note for each its summed brain cost and the frame time with it on
screen in section 9. Set `mobFullSizeCeiling` to the largest of the three that holds the frame budget (the
owner wants 100 or more for a city if possible) and log the number.

### Wave 8. Market street, verify, retire (orchestrator)

1. Scene: copy the `CampLoop` scene pair to `Assets/Scenes/Sandbox/MarketStreet.unity` + subscene. One street with
   walls, 6 hero posts with home doors, 2 gates, benches, a tavern table, one story NPC (`Immortal`,
   `PinnedActive`), one district wanting about 60 fillers across four roles. `WorldClock.secondsPerDay = 240`.
2. Counted checks from the design doc section 8, numbers into section 9 here.
3. Full suites once: `StitchPunk.Tests`, `StitchPunk.Tests.PlayMode`, and the movement package's if Wave 4
   ran. `python Tools/devloop/devloop.py lint`.
4. `git mv` both spec files to `Verification/`, write `verify-simulation-tiers.md`, fix the
   `Plans/README.md` links, update `Systems_AI.md`, `Systems_Movement.md`, `Terrain.md`, `Contracts.md`,
   `Gotchas.md`. Commit with explicit paths, push.

## 8. What this run does not build

- Hiding or fading far units (ST-Q5), a talk-approach prompt (ST-Q4), deriving the Full radius from weapon
  data (it is a typed setting).
- Role-specific look tags; every role rolls from the unit's existing `RandomTagOption` list.
- Real clips for the new spots (placeholders), town generation placing spots (hand placed in the test scene).
- For mobs: real torch, pitchfork and rock art and clips, crowd sound, soldier and police unit types (the join
  rule is a faction list, so they join once they exist), a mob leaving its district.
- The rest of Damage Reaction. Only its `WitnessEvents` list is introduced, in its own shape.

## 9. Build log

### Wave 0, measured 2026-12-08

Full table and setup: `Code/Performance.md`, entry "2026-12-08, TestArea, 300 cloned citizens". The
Editor stayed in the background (owner rule), 19 job workers, safety checks on.

| ms a frame, 300 citizens | Mix01 0 | Mix01 1 |
|---|---|---|
| `SimulationSystemGroup` (main thread) | 11.73 | 10.74 |
| Thirteen AI jobs, summed over workers | 6.07 | 7.03 |
| `UtilityAISystemGroup` + `ActionSelection` + `StateMachine` (main thread) | 1.10 | 0.89 |
| `UnitMoverJob` / `UnitGravityJob` | 1.42 / 1.05 | 1.75 / 1.36 |
| `AStarPathJob` | 9.01 | 3.81 |
| `MovementSystemGroup` / `PhysicsSystemGroup` / `AnimationToolkitSystemGroup` (main thread) | 2.60 / 1.13 / 1.00 | 2.19 / 0.83 / 0.97 |
| `SocialAwarenessJob` / `CombatAwarenessJob` (Enemy) | 0.59 / 0.41 | 0.75 / 0.59 |

- **M2: Wave 4 is built.** `UnitMoverJob` is 1.42 ms summed at 300, over the 1.0 line.
- **M3: T3.7 and T3.8 are not built.** `SocialAwarenessJob` reads 0.59, over the 0.5 line, but both systems
  were already moved onto `FactionSpatialIndex` on 2026-12-07 (`Systems_AI.md`), which is the conversion those
  tasks describe, and 0.33 ms of every job here is the cost of scheduling it on 19 workers (a job matching no
  entity, `MinionSelfDefenceAwarenessJob`, reads 0.35).
- **M1b: the consideration count is a poor stand-in for brain cost** (raised for the owner). The simplest
  hostile brain is MaleRotter (3 considerations; citizen 21; Bandit is the heaviest at 25). There is no
  MaleRotter prefab in the unit library, so the measure was the same 300 citizen bodies with
  `UtilityBrain.unitType` set to MaleRotter. Thirteen AI jobs: 5.71 ms against 6.07. Above the scheduling
  floor (about 4.3 ms) that is 1.4 against 1.8: a cost ratio of 1.3 for a consideration ratio of 7. Reason:
  most awareness jobs run their scan before they look at what the brain can do. `BrainCostWeight` is built as
  pinned (it is one function and one setting), but with these numbers a Rotter is charged 0.12 of a slot
  while costing about 0.75 of one. A measured weight per `UnitType` would replace it; not built.
- **What the tiers can and cannot win.** About 4.3 of the 6.07 ms of AI jobs is thirteen jobs being
  scheduled, whatever they match. Turning brains off wins back the rest (about 1.8 ms) plus the Crowd units'
  share of `AStarPathJob` (9 ms, the known every-frame re-request). The design doc's check "AI groups at
  full pull-back under a tenth of normal view" cannot be met on summed job time without merging jobs; it is
  checked on the main-thread group time and on the job time above the floor, and both are logged in Wave 8.

### Deviations

- **T3.1 (`unitCells`) is not built.** `FactionSpatialIndex` (2026-12-07) already is the per-frame index of
  living units by cell, and nothing in this run needs a second one: `CrowdPromotionScanSystem` only asks
  "how far is this Crowd unit from the player", which is one distance per unit and no index at all.
- T1.1 to T1.3 (enums and data, copied from section 4) and T1.8 (the zoom value into ECS, 19 lines) were
  written by the orchestrator, not by workers.
- **The CampLoop scenes no longer exist** (the owner removed them in `4d6c660b9`). The settings authoring goes
  into `DOTSTestScene` (TestArea's subscene) only, and Wave 8 copies the TestArea pair, not CampLoop.
- **`UnitSimulationTier` gained two fields** beyond section 4: `promotionHoldSecondsRemaining` (a promoted
  unit stays Full for 10 s whatever the zoom, else the next distance pass would drop it mid-fight) and
  `lastPromotionReason` (the request is consumed the frame it is read; the talk approach needs the reason
  later).
- **T1.11 added: `PopulationSpawnResetSystem`** (`SpawnInitSystemGroup`, after `SpawnStateInitSystem`). Units
  are pooled, and a reclaimed body kept the `Citizen`, `Resident`, `HouseholdMember` data and the tier and
  mob bits of its previous life. The spec had no task for it.
- The Wave 7b data (`UnitType.MobMember`, `DistrictOutrage`, `MobMember`, `MobJoinRequest`, the mob settings
  and their bake in `UnitBakingUtil`) landed with Wave 1, so the unit archetype changes once, not twice.
  `mobJoinFactions` bakes to a bit mask and `mobImprovisedWeaponItems` to a `MobImprovisedWeapon` buffer on
  the settings entity.

### Wave 1, built 2026-12-08

Gate green on Systems, Authoring, MonoBehaviours, Tests, Tests.PlayMode. Fixtures: `SimulationTierRulesTests`
(6), `HouseholdRulesTests` (4), `UnitSpawnerPopulationSlotTests` (2), `PopulationSpawnResetTests` (2), all
pass, and each fixture was watched to fail with its fix broken (Burst off for the run).

### Waves 2, 3 and 4, built 2026-12-08

Gate green (Systems, Tests.PlayMode, MonoBehaviours, Editor, the movement package). Fixtures, all passing and
each watched to fail with its fix broken (Burst off for that run): `SimulationTierAssignmentTests` (4),
`DamageEventTierHookTests` (3), `CrowdActivityTests` (2), `CrowdPromotionScanTests` (4), `CameraAttentionTests`
(5), `CrowdWallInvariantTests` (2).

- **Tier assignment** is three chained single-threaded jobs: release (a Crowd unit that died, was revived,
  pinned or cast in a cutscene leaves the tier system), scan (promotion requests and the budget list every
  frame, the distance pass every 10th frame per unit), budget (sort by rank, spend `maximumFullBrainCost`; a
  unit that does not fit is Puppet and a lighter brain further down may still fit).
- **A promoted unit is held Full for 10 s**, and for as long as it targets the player or is in a combat
  action. Without the hold the next distance pass would send a far-view attacker straight back to Crowd.
- **`cameraPullInDamageFractionOfMaxHealth` = 0.2.** Player health is 100. Claw is 8 (three cross at 24, two
  do not at 16), a one-hand shot is 25. Punch and Swing are 5 (three do not cross) and Slash is 15 (two do
  cross), so "three ordinary melee hits" is true for the zombie claw only. The caravan has 200 health, so a
  one-hand shot (25) does not cross its 40; a two-hand shot (40) does. No single fraction satisfies the
  bullet rule for both; the caravan would need its own setting.
- **The talk approach** (T3.3/T3.4): a Crowd unit that rolls it is promoted, a small awareness job offers it
  a walk to the player (the Wander action aimed at the player, tier Ambient), and `CameraAttentionSystem`
  raises `TalkApproachArrived` within 3 m. What happens then is the player's (pressing E); nothing opens a
  dialogue by itself.
- **The producer honours `pullInOnAttack` and `pullInOnTalkApproach`**, not the camera bridge (T3.5), so the
  bridge only consumes.
- **Wave 4's invariant test runs the step rule, not the system.** `NavGridStep.Resolve` is one pure function
  the mover calls; the test walks 200 walkers 2,000 steps through it. Running `UnitMoverSystem` in a bare
  test world needs a physics world. `Movement.usesNavGridCollisionOnly` follows the `CrowdAgent` bit through
  one small job (T4.2), not through the transitions. Package 0.3.0.
- A flagged unit already standing in a wall cell may walk out (else it could never leave); the rule refuses
  entering a wall, and a blocked step tries X-only, then Z-only, so walkers slide along walls. Layer 0 only.
- T3.6 (notes) is done with the Wave 8 notes pass. The Wave 2 Game-view captures are taken after Wave 3, so
  they show crowd units walking as well.

### Editor pass after Wave 4 (TestArea, 300 citizens over 190 x 190 m, markers on)

Numbers: `Performance.md`, entry "300 citizens with simulation tiers on". Captures:
`Captures/SimulationTiers/01_markers_mix_0.png` and `02_markers_mix_1.png` (the markers are
`Debug.DrawLine` posts, so the Game view needs Gizmos on; at the far view they are a few pixels and the count
log is the evidence, not the picture).

- Normal view: 47 Full, 253 Puppet, 0 Crowd; 47 citizens at weight 0.84 spend 39.5 of the 40 budget.
- Far view: 0 / 0 / 300 Crowd within two seconds, every brain off, every unit on the nav-grid step check, 275
  of 300 walking a leg.
- **Found in play, fixed:** TestArea has no `TerrainNavFocus` entity (only terrain worlds bake one), so the
  tier systems did nothing. They now fall back to the `Player` entity.
- **Found in play, fixed:** with a crowd round the player the talk approach fired every few seconds and
  pulled the far camera straight back in. It is now ONE roll a scan for the whole crowd
  (`talkApproachChancePerScan` 0.05) and a new `talkApproachCooldownSeconds` (60).
- **The design doc's check "AI groups at full pull-back under a tenth of normal view" is NOT met**, and
  cannot be by tiers alone. Thirteen AI jobs: 4.2 ms at normal view, 4.5 ms with every brain off. A
  `ScheduleParallel` job that matches nothing still costs about 0.35 ms summed over 19 workers. What the far
  view does win: `AStarPathJob` 6.8 to 0.05 ms, `UnitMoverJob` 1.15 to 0.53 ms, and a third off the main
  thread inside one session (19.0 to 12.7 ms). To make the far view cheap in job time the awareness systems
  must schedule on one thread (or not at all) when few units think. Not built; raised for the owner.
- **Pre-existing, not from this run:** the unit layout ratchet logs "root is 5,658 bytes (limit 4,400), chunk
  capacity 2" on entering Play. The tier and population components are 125 bytes of that; the root was
  already over before Wave 1.

### Waves 5 and 6, built 2026-12-08

Gate green on every game assembly. Fixtures, all passing and each watched to fail with its fix broken:
`ScheduleQueryTests` (5), `ScheduleSpotCellsTests` (1), `InteractionSpotRegistryTests` (2),
`ScheduleAwarenessTests` (3), `CrowdActivityTests` (4), `HouseholdWitnessTests` (3), `FillerPopulationTests`
(5), `CitizenRoleInitTests` (3), `FillerRecycleTests` (5), `IndoorsSystemTests` (4), `HeroHouseholdTests` (5),
`HeroHouseholdInitTests` (2), `HouseholdPanicRuleTests` (1).

Deviations and cuts:

- **No far-view pose.** `farViewPoseClipName` was not added to `InteractionSO`: a Crowd unit at a spot simply
  stands. The clips are placeholders anyway (section 8); the field would have been unread data.
- **One shared behaviour for the seven new spot actions.** The behaviour library is indexed by `BehaviorType`,
  so "a `BehaviorSO` cloned from Sit per action" would have cost seven enum values. One `BehaviorType.UseSpot`
  (approach, wait 12 s, release) serves all seven actions.
- **Spot ids are a hash of the baked world position and the action type** (`InteractionAuthoring.SpotIdFor`),
  not of a tile coordinate and a per-tile index: it needs no tile and survives a re-bake as long as the spot
  does not move. Two spots of one kind on the same 10 cm get the same id; the registry keeps the first and
  logs a warning.
- **`InteractionSpot`'s schedule fields are filled at run time** by `InteractionSpotRegistrySystem` from the
  interaction library (the baker has no library to read). The registry rebuilds only when the set of spots
  changes.
- **Indoors does not use the abstract tier (T6.7 re-scoped).** `AbstractTransitionSystem` only runs in
  terrain worlds and does not hide a unit. `IndoorsSystem` (`CrowdLifeSystemGroup`) instead: a hero at its own
  door in its Sleep block gets `Indoors` enabled until its next schedule entry, its `MaterialMeshInfo` bits
  switched off and its brain off; it steps out as a Crowd unit, or at once when hit. No edit to the tested
  abstract system. Limits: the body's collider is still there (a stray bullet can hit an indoor unit, which
  then steps out), and other units' awareness still sees it.
- **Fillers spawn only at doors within the Puppet radius of the player**, preferring doors out of view, and
  are recycled when out of view and beyond that radius for `fillerRecycleDelaySeconds`, or at once on walking
  into a door or gate. Without the radius rule a far district would spawn and recycle its whole population
  every 20 s for nobody.
- **A household moving out is despawned, not walked to the gate.** Each survivor gets its own day
  (`HouseholdRules.MoveOutWorldDay`) and is returned to the pool on that day.
- **A zombified relative bypasses the flee health gate.** `FleeAwarenessJob` returns early for units above 60%
  health; that early return now lets a threat that is an undead member of the unit's own household through,
  so the panic holds at full health as the owner asked. Only a relative that is already the unit's threat
  (it attacked) triggers it; there is no scan for nearby undead relatives.
- **`DistrictRoleQuota` gained `authoredCount`**, `HeroPost` gained `familyRoleIndex`, `districtId` and
  `homeDoorEntity`, `Citizen` gained `secondsOutOfSight`; new `PopulationDoor`, `InteractionSpotRegistry`,
  `PopulationSlotKeys`. `PopulationDoorAuthoring` is a third authoring file beside the two in T6.1.
- **T6.10 (saving the hero slots) is not built.** The progress save holds the Player and GameData only, and
  `DesignRandomizeSystem` seeds from time and query index, so a hero's look cannot be restored either. After a
  load every post gets a fresh household. `PopulationSnapshot` is shaped for the save (flat, `IPersist`); it
  lives on its own entity until the save pass is built.
- **Crowd units do not check spot occupancy**: two Crowd fillers may stand at one stall. Full and Puppet units
  go through the normal reservation filter.

### Wave 7b (angry mobs), code built 2026-12-08

T7b.0 (verifier) findings that re-shaped the wave:

- **`SwapBrainSystem` is not a brain swap only.** It rewrites `UnitData.unitType`, `Faction`, and clears and
  rebuilds `AttackFaction`, `AvailableAttack` and `Motivation` from the unit library entry of the new type. So
  a mob member's hostility to the player comes from the MobMember unit entry (its attack factions), the swap
  back gives the unit its library defaults again (needs are reset; that is accepted), and it also wipes a
  household grudge's Player entry. `HouseholdWitnessSystem` therefore re-adds the Player entry for grudge
  holders once a second. The swap needs a `UnitSO` and a `BrainSO` for `UnitType.MobMember` in the libraries.
- **There is no `ItemType` to prefab map and no "give item" function.** `mobImprovisedWeaponItems` (item SOs)
  became `mobImprovisedWeaponPrefabs` (item prefabs, baked to entity handles in the `MobImprovisedWeapon`
  buffer), and `MobWeaponUtils` (T7b.7, a new Utils file and fixture) hands one out the way
  `StartingWeaponSpawnSystem` does and destroys it on disband. "Unarmed" means holding nothing: equipping
  never touched `AvailableAttack`.
- **`HordeUtils` is main-thread and structural**, and the `HordeRegistry` is created by `HordeSystem` at run
  time (none is baked). The three mob systems that call it are not Burst-compiled.

Fixtures, all passing and each watched to fail with its fix broken: `MobRulesTests` (4), `MobFormationTests`
(5), `MobSteeringTests` (3), `MobDisbandTests` (4), `MobReinforcementTests` (5), `MobReinforcementInitTests`
(3), `MobWeaponUtilsTests` (3).

- A reinforcement is a filler with `PopulationSlotKeys.NoRoleIndex` (255): no schedule, counted in no role
  quota. After a disband it wanders and is recycled by the out-of-sight rule, not by walking to a door.
- An enabled `MobMember` keeps its unit Full (`SimulationTierScanJob`), spending its small brain's weight.
- Disband also clears `MobMember` on dead members, destroys the horde entity (`DisbandHorde` only marks it
  inactive) and removes only the Player entry from `AttackFaction`.

### Wave 7 (shepherds), built 2026-12-08

Not cut: the horde API behaved once the mob wave had used it. `CrowdGroupAuthoring` bakes a `CrowdGroup` and a
disabled spawner; `CrowdGroupSpawnSystem` spawns the members once with `PopulationSlotKeys.CrowdGroup`;
`CrowdGroupInitSystem` (not Burst) makes one `Horde` and joins them, the first arrival as shepherd
(`HordeMembership.priority == 1`). In `CrowdActivitySystem` a follower does nothing and the shepherd writes
its leg to `Horde.targetPosition` instead of asking for a path. Fixtures `CrowdGroupInitTests` (2) and three
new cases in `CrowdActivityTests`, each watched to fail. Group members are fillers of district 0, so they
are never recycled. Live: 5 of 6 members read `FollowShepherd` from the far view.

### Wave 8: market street, live checks, suites (2026-12-08)

Scene: `Assets/Scenes/Sandbox/MarketStreet.unity` + `SubScenes/MarketStreet_Sub.unity`, built by the menu
`Stitch Punk/Content/Build Market Street Test Scene` (`MarketStreetSceneBuilder`, safe to re-run): a copy of
the TestArea pair plus one district (60 fillers over four roles), six stalls with a house door each, two
gates, four benches, a tavern table, one story NPC, one shepherd group of six, two walls, a `WorldClock` at
240 s a day (TestArea had no clock at all) and the role library. Content assets come from
`Stitch Punk/Content/Create World Interaction Assets` (`WorldInteractionSetup`).

Counted, driven from `execute_code` in Play with the Editor in the background:

| Check (design doc section 8) | Result |
|---|---|
| AI groups at full pull-back under a tenth of normal view | **Not met.** See "Editor pass after Wave 4": the awareness jobs cost the same with every brain off (scheduling floor). Pathing and the mover are what get cheaper |
| Full never exceeds the cap | Held in every sample: 46 or 47 citizens Full (0.875 each after the spot actions made the citizen brain 28 of 32) plus units that hold no slot |
| A promotion reaches a thinking Full unit within two frames | One update, by fixture (`SimulationTierAssignmentTests`) |
| No Crowd unit in a wall cell | `CrowdWallInvariantTests`, on the step rule (200 walkers, 2,000 steps) |
| A hero at 10:00 is at or walking to its post; at 23:00 it is absent and its door is occupied | 6 of 6 post holders within 3 m of their stall from 08:00 to 19:00, at normal view and as Crowd units at the far view. From 22:00 they walk home and go indoors (3 of 10 by midnight in the sample; the rest were on their way) |
| Every role within 10% of its quota through a day | Exactly at quota from 11:00 to 20:00 (30 / 15 / 10 / 5). Each role's count falls to 0 within about two hours of its Sleep start, as its people reach a door |
| ... and through killing a third of the street | 20 of 60 fillers killed at 14:00: every role back at quota by 16:00 |
| A recycled filler never returns with the look it left with (200 recycles) | **Not checked.** `CitizenRoleInitSystem` enables `RandomizeDesign` on every arrival (fixture), but nobody compared designs |
| Far view | 78 of 79 units Crowd with their brain off (the story NPC is pinned Full): 44 standing at a spot, 26 walking, 5 following the shepherd |
| Hero replacement | Post holder killed on day 0.24: slot `WaitingForNewHousehold`, refill day 2.50; after a three-day clock skip the slot is `Occupied` by household 7 (was 5) |

Mobs, live (outrage set by hand to 4 at the street centre; disband switched off for the measure):

| Mob size (`District.mobFullSize`) | Members Full | Mob's brain cost (of 40) | `PlayerLoop` | `SimulationSystemGroup` (main thread) | AI jobs |
|---|---|---|---|---|---|
| 40 | 40 of 40 | 4.0 | 23.9 ms (includes the spawn burst) | 13.9 ms | 2.0 ms |
| 100 | 100 of 100 | 10.0 | 17.7 ms | 10.4 ms | 2.3 ms |
| 150 | 128 of 150 (fixed afterwards, see below) | 15.0 | 21.7 ms | 13.3 ms | 2.8 ms |

Editor, background, safety checks on; only good for comparing rows. **`mobFullSizeCeiling` is set to 150**,
the largest of the three; the frame did not move outside noise between 40 and 150. A build on the target
hardware has not been measured.

- Formation: 30 recruited on the spot, the rest spawned at doors; every member on the `MobMember` brain
  (3 considerations, weight 0.1), holding a rock, in the horde, hostile to the player; the player went from
  100 to 40 health while it stood.
- Disband (player outside for the delay): 0 members, 0 mob brains, nothing held, nobody hostile, horde gone,
  outrage 0.

Found in play during this wave and fixed:

- **`SwapBrainRequest` alone never ran.** `SwapBrainJob` only matches a unit whose `ActionInterruptRequest`
  is enabled too. The first live mob had 40 members with the swap pending for ever. `MobFormationSystem` and
  `MobDisbandSystem` now enable both (asserted in `MobFormationTests`; that one new assert was not separately
  watched to fail).
- **A pooled body resumed its old behaviour.** `PopulationSpawnResetSystem` now resets `StateMachine` to idle
  (new test, watched to fail). Without it a recycled filler was recycled again the frame it spawned at a door
  and the district could not refill.
- **Thinking fillers never left at night.** `FillerRecycleSystem` also recycles a Full or Puppet filler within
  1.75 m of the `hidesOccupant` spot its behaviour is aimed at (new test, watched to fail).
- **Mob members rank with the promoted for a Full slot** (at 150, 22 far members had lost theirs to citizens
  standing nearer the player). Not re-measured after the change.
- **A body with no role is always in the Travel block** (`ScheduleQuery`), so the 120 reinforcements left over
  after a disband head for a gate and are recycled there. Tested as a rule; not watched in play.
- `InteractionSpotRegistrySystem` registers schedule spots only (every unit is an `InteractionSpot` too).
- Mob outrage must be above the threshold when it is checked: it decays every frame, so setting it to exactly
  3.0 by hand forms nothing.

Known limits, not fixed:

- **Mob members in a combat behaviour path on their own.** `AStarPathJob` stayed at 2.4 to 3.5 ms with a mob
  up and `CalculateFlowFieldJob` at 0: the melee and ranged behaviours issue their own `PathRequest`, so the
  shared flow field only moves members that are not attacking. The owner's "move with a flow field in a
  group" needs mob attack behaviours without an approach step.
- (Closed the same day, see "Torch and pitchfork" below.) Improvised weapons were the rock only.
- The tier settings, the clock and the role library are authored in `DOTSTestScene` and `MarketStreet_Sub`
  only. Another world gets tiers by adding `SimulationTierSettingsAuthoring` (and, for schedules, a
  `WorldClockAuthoring` and `CitizenRoleLibraryAuthoring`) to its subscene.
- Placeholder content to replace (art lane): seven spot prefabs in `Prefabs/Interactions/` (a cube each), no
  clips for any spot action (units stand), `MobMember.asset` is a copy of the Bandit unit with the citizen
  prefab.

Suites, once: PlayMode `StitchPunk.Tests.PlayMode` 278 of 278. EditMode `StitchPunk.Tests` + the movement
package 638 of 639; the failure is `GroundPlantSetTests.TryGetRowFindsTheRowOfTheMatchingCoverOnly`, a terrain
test this run does not touch (not checked whether it failed before today). `devloop lint` passes.

New in this run: 30 fixture files holding 111 tests (plus cases added to existing fixtures), and 45 new source files.

### Torch and pitchfork stand-ins (2026-12-08, after the owner asked where they were)

The owner had asked for placeholder torches and pitchforks; the first pass shipped the rock only. Added:
`ItemType.Torch` and `ItemType.Pitchfork` (appended), `Items/Torch.asset` and `Pitchfork.asset` (copies of the
rock with no ranged use, so they are held and never thrown), `Prefabs/Items/Torch.prefab` and
`Pitchfork.prefab` (the rock prefab with a thin box: 0.9 m and 1.8 m long), both in `_ItemLibrary` and in
`mobImprovisedWeaponPrefabs` beside the rock. A member holding one fights with its own melee attack; nothing
about the item changes the damage. Live on the market street, mob of 40: 12 rocks, 15 torches, 11 pitchforks
(2 members not yet handed one at the sample), 36 of 38 items within 2.5 m of their holder. Nobody has looked
at how they sit in the hand.

### Completion pass (2026-12-08, owner: "do whatever is left to complete what we planned")

Closes the "Not built" and "never watched in play" lists above. Suites after it: PlayMode 286 of 286, EditMode
638 of 639 (the same `GroundPlantSetTests` failure).

- **Torches and pitchforks are melee weapons that hit harder than fists (owner).** `ItemSO.meleeUsesWeaponAttack`:
  while a unit holds such an item, its melee swings (`MeleeContinuous`, `MeleeSingle`, `Swing`; never a brawl)
  use the item's `weaponAttack` (`RequestCommands.RunRequestAttack`). Torch = `Slash` (15), pitchfork = a new
  `Stab` attack asset (20, reach 1.8 m), fists = `Punch` (5); the mob unit's own attack was a copied zombie
  claw and is a punch now. No fixture (the interpreter fixture cannot reach `RequestAttack` cheaply). Live,
  one mob of 40 against the player: 245 hits of 15, 30 of 20, 47 of 5; every torch holder's last swing was
  `Slash`, every pitchfork holder's `Stab`, every empty-handed member's `Punch`.
- **T6.10, hero slots are saved.** `PopulationSaveSyncSystem` / `PopulationLoadSyncSystem` (the Trade pattern:
  a copy of `PopulationSnapshot` on the GameData entity (moved off the Player 2026-12-08: the Player had no room and the player build crashed), written on a save request, applied after a load when it
  differs from live). A restored `Occupied` slot gets `respawnHouseholdAfterLoad`; `HeroHouseholdSystem` then
  walks the same household id back out of its door, unless its members are still in the world. The look is
  still re-rolled (see the next point). Because two entities now carry the snapshot, nothing may read it as a
  singleton; the live one is the entity without `Player`. Fixture `PopulationSnapshotTests` (5), watched to
  fail. Not run through a real save file.
- **The mob rides the horde's field.** `MovementCommands.RunApproach` issues no path of its own for an enabled
  `MobMember` further than 8 m from its target, and `MobSteeringSystem` sends every far member a
  `FlowField`-mode `PathRequest` to the player on each refresh (a horde's field only moves members that ask to
  follow it; with the first half alone the mob stood still). Inside 8 m a member paths alone to close and
  swing. **Not shown in the profile:** on the market street every approach is under the package's 20 m
  short-trip rule, which keeps a request on A* whatever mode it asks for, so `CalculateFlowFieldJob` still
  read about 0 and `AStarPathJob` about 3 ms. It needs a mob that starts more than 20 m away to see the field
  used. No fixture.
- **Leftover reinforcements leave.** A body with no role looks four cells out for a gate and takes it at the
  Engage tier, above wandering (`ScheduleAwarenessSystem`). Live: 12 leftovers all on `PassThroughGate`
  within an in-game hour of the disband and gone within three. Before this, 2 of 20 had left in three hours.
- **Kill in front of family, end to end.** `HouseholdKillChainTests` (3, watched to fail) puts a real
  `DamageEvent` on the bus and runs `DamageEventSystem` then `HouseholdWitnessSystem`: the victim dies, the
  relative 4 m away gets the grudge and the Player entry, the other household gets nothing.
- **Camera pull-in, watched.** From the far view (mix 1.00) the zoom target flipped back to the normal view on
  the frame the player's health went from 100 to 80 (one thrown rock).
- **The recycled look cannot change today (found while counting it).** Every citizen on the market street has
  zero `RandomTagOption` entries on its design entity and an empty `CharacterPalette`, so
  `DesignRandomizeSystem` has nothing to roll: all 79 units are the same person. The recycle path does enable
  `RandomizeDesign` on every arrival (fixture); the options are missing from the citizen's content. Raised for
  the owner; not fixed (it is art content on the citizen, not this system).
- **Tiers in the other worlds:** menu `Stitch Punk > Content > Add Simulation Tier Objects To Open Subscenes`
  (`SimulationTierSceneSetup`) adds the settings, the role library and a world clock (only where none exists)
  to every open subscene that holds the game libraries. Not run on any world yet: that belongs with the build
  the optimisation session makes.

Still open after this pass: the zombified-relative panic has only its rule test and has not been seen in a
running world; fists (reach 0.8 m) were never seen to land before the player was moved inside the street
walls, and the mob could not path round the 100 m wall to a player standing behind it in the time watched.

