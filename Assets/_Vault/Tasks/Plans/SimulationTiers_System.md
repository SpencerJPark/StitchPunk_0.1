---
title: Simulation Tiers + World Interactions
status: design settled 2026-12-08; build from SimulationTiers_Build.md (start prompt in Spencer/Prompt_SimulationTiers_Build_2026-12-08.md); ST-Q1, Q2, Q4 built as settings, ST-Q5 not built
created: 2026-12-08
area: AI, Movement, Terrain, Interactions
---

# Simulation Tiers + World Interactions

## 1. Context

The owner's idea (2026-12-08): the further a unit is from the player and the further the camera is pulled out,
the less of it is simulated. From the far view a unit only needs to move as part of a crowd, stand at a post
(a vendor at a stall), run up to the player to talk, or attack the player. The last two pull the camera back
to the normal view. Towns, a city and the wild all use it. At extreme zoom units may pass through each other
and skip other physics, but never walk through walls.

Reference, researched the same day:

- **Assassin's Creed Unity** ("Massive Crowd: AI Recycling", GDC 2015). Three tiers by distance: Autonomous
  under 12 m (full AI, **capped at 40**), Puppet 12 to 40 m, Low res beyond 40 m (no physics, fixed paths, a
  bump only pushes the unit aside). A "shepherd" carries the AI for its group. Cost per unit: 0.5 to 5 ms,
  under 0.15 ms, under 0.025 ms.
- **Assassin's Creed Origins** ("Meta AI"). Virtual (no body, updates every 5 to 15 s), Bulk, Real (within
  80 m, chosen from the longest bow range). Every NPC keeps a schedule in all three states.

What the game already has, so this spec builds on it instead of beside it:

| Exists | Where | Use here |
|---|---|---|
| Off-screen tier: a unit on an unloaded tile turns off brain, movement, gravity and keeps a route or a rest anchor | `AbstractTransitionSystem`, `AbstractSimulation`, `AbstractSavedState` (`Terrain.md`, "Streaming and the abstract tier") | This is the Virtual tier. Not rebuilt; given a second reason to park a unit (indoors) |
| Per-unit think timer | `ThinkRate`, `ThinkScheduleSystem` | The Puppet tier is a longer interval |
| Brain on/off bit that cuts every awareness and scoring system | enableable `UtilityBrain` | The Crowd tier turns it off, as the abstract tier already does |
| World clock with monotonic seconds | `WorldClock` | Schedules read it |
| Interaction assets with capacity | `InteractionSO`, `TargetReservationUtils` | Extended in section 5 |
| Groups that share one formation and one flow field | package `Horde`, `HordeMembership`, `FormationOffsetSystem` | A shepherd's group |
| Opt-outs | `PinnedActive`, enabled `PlayerUnitBrain`, `CutsceneActor` | Always Full |

Two older specs overlap and are folded in: `SchedulesWaypoints_System.md` (its clock is built; its schedule
model is replaced by section 5.3) and the reserved follow-up of `CrowdScaleAwareness_System.md` ("LOD-ing
awareness frequency"). `CrowdScaleAwareness` phases 1 to 3 (unit spatial cells) are still wanted and are a
prerequisite of Phase 2 here.

## 2. Skills needed

`dots-system-scaffold`, `dots-authoring-baker`, `dots-blob-library` (the schedule library), `dots-test`.

## 3. The four tiers

| Tier | When | Brain | Movement | Looks like |
|---|---|---|---|---|
| **Full** | Near the player at normal view; always for minions, fighters, cutscene actors, anyone targeting the player | Today's pipeline | Today's mover | Today |
| **Puppet** | On screen, mid distance or mid zoom | Same brain, long think interval, only the cheap awareness systems | Today's mover | Finishes what it chose, reacts late |
| **Crowd** | Far view, or far from the player | `UtilityBrain` off. One small job picks: walk my route, stand at my post, follow my shepherd | Cheap mover (section 4.4) | A body in a crowd |
| **Abstract** | Tile not loaded, or indoors | None | Position is a function of `WorldClock.totalWorldSeconds` | Nothing |

**ST-D1. Tier comes from zoom and distance together.** The camera's pull-back shrinks the Full and Puppet
radii; at full pull-back both are zero except for the promoted units in ST-D4.

**ST-D2. Full is capped.** `maximumFullBrainCost` is a fixed budget of brain cost, not a head count. Owner,
2026-12-08: "between units their own ai decision and action complexity varies, I feel like this should also
be a factor"; some enemies only walk to the caravan or player and attack, humans carry the complex brains.
So each Full unit spends its brain's weight: the heaviest brain weighs 1 and a simpler one weighs its share
of that brain's consideration count, worked out at bake, not typed. Minions spend nothing (they have no
utility brain). When more is wanted than the budget allows, slots go by rank: pinned, then targeting the
player, then in a fight, then nearest. A unit that loses its slot drops to Puppet. This is the Ubisoft pool, and it makes worst-case AI cost a setting instead of a
consequence of city size. ← DECISION ST-Q1 (the numbers).

**ST-D3. The Full radius is sized to reach**, as Origins sized it to bow range: the longest gun range in the
item library, or the minion order range, whichever is larger. It is computed at bake, not typed.

**ST-D4. Promotion triggers.** A unit jumps straight to Full, whatever the zoom, when:

- it takes or deals damage (both ends of a hit are promoted, so no fight is ever half-simulated);
- it is hostile and within its aggro radius of the player or a minion;
- it rolls "go and talk to the player" (a cheap timed roll on Crowd units near the player);
- it is the target of a player order, a cutscene, or `PinnedActive`.

**ST-D5. Hysteresis.** A unit changes tier only after the new tier has been the right answer for
`tierChangeDelaySeconds`, and the radii for dropping are wider than for rising. Promotion triggers skip the
delay.

**ST-D6. One function says what a unit is doing.** `ScheduleQuery.CurrentBlock(scheduleArchetype,
timeOfDay01)` is read by the Full brain (as an offered action), the Crowd job (as its activity) and the
abstract tier (as its rest anchor). A unit promoted from any tier is therefore already where its schedule
says, doing what its schedule says. This is the answer to "promotion must look seamless".

## 4. Data model and systems

### 4.1 Camera state (new)

`SimulationViewState` singleton: `float pullBack01` (0 normal view, 1 fully out), `float3 focusPosition`. Written
each frame by the existing camera MonoBehaviour bridge. No ECS component carries zoom today (the existing `CameraView` singleton carries only centre and radius).

### 4.2 Tier state (new)

```csharp
public enum SimulationTier : byte { Full, Puppet, Crowd }

public struct UnitSimulationTier : IComponentData
{
    public SimulationTier current;
    public SimulationTier wanted;
    public float secondsWantedTierHasHeld;
}

// Enabled exactly while current == Crowd. Queries for the crowd job use it; everything else is cut by the disabled UtilityBrain.
public struct CrowdAgent : IComponentData, IEnableableComponent
{
    public CrowdActivity activity;      // WalkRoute, StandAtPost, FollowShepherd
    public int interactionSpotId;       // the post, by stable id (section 5.2)
}

public struct TierPromotionRequest : IComponentData, IEnableableComponent
{
    public TierPromotionReason reason;  // TookDamage, DealtDamage, HostileNearPlayer, ApproachingPlayerToTalk, PlayerOrder
}
```

`SimulationTierSettings` singleton, baked from one settings asset: radii, pull-back curve, the cap, think
intervals per tier, `tierChangeDelaySeconds`. Abstract stays its own enableable `AbstractSimulation`; this
spec does not fold it into the enum, because its restore logic (`AbstractSavedState`) is built and tested.

**Entry pattern:** an enableable request on the unit (`TierPromotionRequest`), matching `ActionRequest` and
`ActionInterruptRequest`. The camera pull-in is a one-frame signal entity (4.5).

### 4.3 Systems and placement

No new top-level group.

| System | Group | Does |
|---|---|---|
| `SimulationTierAssignmentSystem` | `TerrainSystemGroup`, after `AbstractArrivalSystem` | Reads `SimulationViewState`, distances and `TierPromotionRequest`; writes `UnitSimulationTier`, the `UtilityBrain` and `CrowdAgent` bits and `ThinkRate.interval`. Single-threaded, each unit gets a turn every 10th frame (the `AbstractTransitionSystem` pattern); promotion requests are handled every frame. Early in the frame so a promoted unit thinks the same frame |
| `CrowdPromotionScanSystem` | `UtilityAwarenessSystemGroup` | The only awareness Crowd units get: hostile-near-player and the talk roll, from the unit spatial cells. Enables `TierPromotionRequest` |
| `ScheduleAwarenessSystem` | `UtilityAwarenessSystemGroup` | Full and Puppet: offers "go to my post for this block" at `AIPriorityTier.Ambient` |
| `CrowdActivitySystem` | `CrowdLifeSystemGroup` | Crowd: sets `Movement.targetPosition` from route, post or shepherd; plays the post's far-view pose |
| `CameraAttentionSystem` | `CrowdLifeSystemGroup` | Counts hits on the player, watches talk approaches arrive; spawns `CameraAttentionRequest` |
| Damage hook | existing `DamageEventSystem` | Enables `TierPromotionRequest` on both ends of a hit |

Puppet awareness: `ThinkScheduleSystem` already gates every awareness system through `ActionRequest`, so a
longer interval is the whole change. Which awareness systems a Puppet skips entirely is decided from Phase 0
numbers, not guessed here.

### 4.4 Movement and physics at the Crowd tier (the owner's "walk through each other" idea)

`Systems_Movement.md` records that the unit capsule already ignores the Units layer, so units very likely
pass through each other today at every zoom. Phase 0 confirms it. The physics a Crowd unit still pays for,
and the cut for each:

| Cost today | Cut at Crowd tier | Walls still hold because |
|---|---|---|
| `UnitMoverJob` casts the unit's collider through the whole physics world every frame | `Movement.collisionMode = NavGridOnly`: the mover refuses a step into a nav-grid wall cell and does no cast (package change, default unchanged) | Routes come from the nav grid and road graph, and the step check reads the same cost map |
| `UnitGravityJob` ray every frame | Ray every Nth frame, staggered by entity index; height held between | Ground height changes slowly along a walked path |
| Turn-into-wall check | Skipped | No collider cast means nothing swings into a wall |
| The body sits in the physics broadphase | Kept in v1. Bullets and swept hits must still find it, and a hit is what promotes it | n/a |

← DECISION ST-D7 (mine, after Phase 0): build only the cuts whose measured cost at 300 units is worth it.

**Invariant test (PlayMode):** 200 Crowd-tier units walk random routes in a walled test grid for 2,000
steps; no unit's cell is ever a wall cell. This is the "never through walls" guarantee, and it must be
watched to fail with the step check removed.

### 4.5 Camera pull-in

`CameraAttentionRequest` (one-frame signal entity): `Entity focusUnit`, `CameraAttentionReason reason`. The
camera bridge eases back to the normal view on it. Sources:

- a unit that approached to talk arrives within talk range of the player;
- the player has been attacked "enough". ← DECISION ST-Q2.

← DECISION ST-Q4: whether the pull-in is automatic or a prompt the player accepts.

## 5. World interactions

### 5.1 What an interaction gains

`InteractionSO` and `InteractionBlob` gain:

| Field | Meaning |
|---|---|
| `ScheduleBlock scheduleBlock` | None, Work, Eat, Sleep, Leisure, Travel. Which part of the day this spot serves |
| `farViewPoseClip` | The one looping clip a Crowd unit shows here (stand, sit, work). No behaviour runs |
| `bool isLongStay` | The occupant keeps the spot for the whole block (a vendor) instead of `duration` seconds (a chair) |
| `bool hidesOccupant` | A door: the unit arrives, goes Abstract on the spot, and comes back out when its block ends |

`hidesOccupant` is what lets a town hold more residents than bodies. It reuses the abstract tier, with
"indoors" as a second reason to park beside "tile not loaded".

### 5.2 The six kinds to author

| Kind | Spots | Block |
|---|---|---|
| Work posts | Market stall, forge, loom, dock crane, factory bench | Work, long stay |
| Homes | Bed, house door (hides occupant) | Sleep |
| Food and drink | Tavern table, food cart, well (extends `Bar`) | Eat |
| Leisure | Bench, street performer, notice board, church pew (extends `Chair`, `Gramophone`) | Leisure |
| Travel | Town gate, road waypoint, cart or tram stop | Travel |
| Wild | Campfire, hunting blind, forage patch, shrine | Any; used by travellers, bandits, hermits |

Each is an `InteractionSO` asset plus a prefab with `InteractionAuthoring`. New `ActionType` values are added
only where an existing one (Sit, Interact) cannot carry the behaviour; the build checks the enum first.

**Stable ids, not entity handles.** A hero's home and post live on tiles that load and unload, and a
moment save replaces unit entities. Each spot bakes an `InteractionSpotId` (hash of tile coordinate and a
per-tile index) and registers in a `InteractionSpotRegistry` singleton on load. Heroes store ids; fillers
find spots through the existing interaction spatial hash and store nothing.

### 5.3 Three kinds of people (owner, 2026-12-08)

The owner's words: "a few hero units with actual homes and then a lot of filler ones"; fillers "just walk
around and are recycled behind the scenes getting their designs randomized before being dropped back in";
story NPCs "will be immortal and honestly might not move so much on their own"; "think gta citizens not super
complex ones, you are meant to be able to kill and zombify most. It doesn't need to be a perfect simulation."

| Kind | How many | Home and post | Persistent | Can die |
|---|---|---|---|---|
| **Story** | A handful | Hand placed, mostly stays put | Yes | No. `Immortal` tag; damage is refused |
| **Hero** | A few per town: shopkeepers, people with jobs | Owns one home door and one work post, hand placed or generated | Yes, including dead or zombified | Yes. The stall stays empty afterwards |
| **Filler** | Everyone else | None. Uses any free spot of the right kind, or walks | No. Recycled | Yes. A killed or zombified filler leaves the pool; a fresh one replaces it |

```csharp
public enum PopulationKind : byte { Filler, Hero, Story }

// On every citizen. Heroes and story NPCs also carry Resident.
public struct Citizen : IComponentData
{
    public PopulationKind kind;
    public byte scheduleArchetype;   // index into ScheduleLibrary
}

public struct Resident : IComponentData
{
    public int homeSpotId;
    public int workSpotId;
}
```

**Schedules are archetypes, not per-person plans.** `ScheduleSO` → `ScheduleLibrary` blob (the five-file
pipeline): per archetype, an ordered list of `{ startTimeOfDay01, ScheduleBlock }`. To start: factory worker,
shopkeeper, old person, idler, child, night worker. `ScheduleQuery.CurrentBlock` is a pure static function
with an EditMode test. A hero goes to *its* post for the block; a filler drifts to any free spot of that
block's kind. The Sims-style need scoring stays as it is on Full units and picks between spots.

This replaces the "time-of-day curves on action SOs" recommendation in `SchedulesWaypoints_System.md`: a
curve can only be read by running the scorer, and the Crowd tier exists to not run it.

**ST-D8 (owner). Only heroes and story NPCs own a home and a post.**
**ST-D9 (mine). Schedules run on the shared `WorldClock`.** Nothing else keeps time.

### 5.3a Roles and the self-balancing city (owner, 2026-12-08)

The owner's words: "Units get shopper or fisher men ext... Cities become self balancing then trying to fill
their archetypes. Hero ones stay the same for consistency until killed, the rest are loose."

An archetype is a **role**: shopper, fisherman, factory worker, old person, vendor. A role is one
`CitizenRoleSO` (baked into the `ScheduleLibrary` blob beside its schedule): the schedule, the kinds of spot
it prefers (a fisherman wants fishing spots, a shopper wants stalls), its look tags for the random design,
and whether it is a hero role.

A district lists the roles it wants and how many of each. One system counts who is alive in each role and
fills whichever role is furthest below its quota. That is the whole balancing rule.

```csharp
public struct DistrictRoleQuota : IBufferElementData
{
    public byte roleIndex;
    public int wantedCount;        // scaled by time of day (the role's schedule) and by the platform tier
    public int liveCount;          // rebuilt by FillerPopulationSystem each pass
    public int heroWorkSpotId;     // hero roles only: the post this slot is tied to, else 0
}
```

- **Filler roles are loose.** Who fills a slot does not matter and changes all day through recycling.
- **Hero roles hold one fixed person.** A hero slot is a quota of one tied to a post. While its hero lives,
  the slot is full and nothing touches it; the same face runs the same stall every day and is saved.
- **A killed or zombified hero opens its slot, a couple of days later** (owner). The post stands empty for
  `heroReplacementDelayDays` (default 2, with a random extra day so two deaths do not refill together), then a
  new person (new design, new save record) takes it over.
- **Story NPCs are outside the quotas.** They are placed by hand and never replaced.

**Households (owner, 2026-12-08).** "If they have a family those should also eventually be remixed by
'moving out' so it doesn't feel like it's just the dad or mom swapping."

A hero may head a household: the people who share its home door. Family members are persistent like the
hero (same faces every day) but hold no post; they use the child, old person or idler roles.

```csharp
public struct HouseholdMember : IComponentData
{
    public int householdId;        // shared by everyone behind one home door
    public bool isPostHolder;      // the hero whose post the household exists for
}
```

- **A household is replaced whole, never one person at a time.** No family member is ever swapped
  individually. A dead child or spouse simply leaves the household smaller.
- **When the post-holder is gone the household moves out.** Over the replacement delay the surviving members
  leave one at a time, each on a different day: they walk to the town gate and are removed there (removed
  silently if nobody can see them). The home door stands empty until the last one has left.
- **A new household moves in remixed.** The new post-holder arrives with a freshly rolled family: size
  (alone, couple, with children, with a parent), ages and designs are all rolled again, so the new household
  is not the old one with one face changed.
- **A zombified post-holder counts as gone.** The family still moves out; the minion stays the player's.
- Household state (members alive, moving-out day per member, the door's vacancy) is saved.

**Household reactions (owner, 2026-12-08).** A family that did not see anything leaves quietly. Two things
change that:

- **Seeing the player kill a family member turns the witness hostile.** When a household member dies to the
  player or a minion, every living member of the same `householdId` who witnessed it gets `HouseholdGrudge`
  (enabled, saved). "Witnessed" is Damage Reaction's rule, not a new one: a `WitnessedAttack` entry from its
  `WitnessSystem` (DR-D4: 8 m, no line of sight in v1). A grudge holder treats the player's faction as an
  enemy from then on: brave ones attack, the rest flee, through the existing Bravery balance. Unlike Damage
  Reaction's `Grudge` buffer it never decays. It still moves out on schedule if it survives.
- **A zombified family member coming at them makes them panic.** A household member whose attacker or nearby
  hostile is a minion carrying its own `householdId` (kept on the body through zombification) gets Flee
  bumped to `AIPriorityTier.Critical` and never fights back, whatever its bravery. This covers the moment
  without writing grief.

Both are checked only on Full-tier units, and both ends of the kill are already promoted by ST-D4, so no
extra tier work is needed; family members within the witness radius are promoted with them.

**Depends on `DamageReaction_System.md`** (spec ready, not built): the hostile rule needs its Phase 4
(witnesses). Both rules are inputs to its appraisal, a "victim is my household" factor and a "threat is my
household" override, and are built as part of Phase 6 here only after that phase lands. The panic rule alone
can ship earlier through `FleeAwarenessSystem`.

### 5.3b Filler recycling

- **Leaving:** a filler is recycled when it walks into a `hidesOccupant` door, passes a town gate, or has been
  outside the camera's view and beyond the Puppet radius for `fillerRecycleDelaySeconds`. It goes through the
  existing `Despawn` funnel into its pool. Fillers never use the abstract tier.
- **Returning:** `FillerPopulationSystem` (`SpawnSystemGroup`) finds the role furthest below its quota in each
  loaded district and respawns a pooled body into it at a door, gate or off-screen street end. Each return
  gets a fresh `ChangeDesignRequest` (random parts and palette from the role's look tags), so nobody
  recognises the same person twice.
- **At the far view** nothing is off screen, so doors and gates are the only places bodies come and go. That
  is why homes with doors are on the list in 5.2 even though fillers do not live in them.
- **Killed or zombified:** the body stays in the world as a corpse or a minion and no longer counts toward the
  district. The pool grows a replacement, which arrives through a door like any other.
- **No memory.** A filler the player wronged is gone once recycled. Grudges belong to heroes.

Heroes and story NPCs keep the abstract tier (5.1 doors, unloaded tiles) and are saved.

### 5.4 Shepherds

A group walking between districts is a package `Horde`: one shepherd at Puppet tier picks the destination
from its schedule, the members are Crowd tier with `CrowdActivity.FollowShepherd` and take formation offsets.
Designers place a `CrowdGroupAuthoring` (member count, schedule archetype, home district); town generation
places them too.

### 5.4a Angry mobs (owner, 2026-12-08)

Owner: "humans can form angry mobs (citizens and soldiers and police), they then should also drop down to
more simple ai and try to storm you out of town. They will move with a flow field in a group and throw rocks,
shoot, attack, wave torches and pitch forks... but they form a mob."

**ST-D10. A mob is one horde with one simple brain.**

- **Forming** (my call, the owner has not said what sets one off): each district keeps an outrage number.
  Witnessed violence by the player or a minion inside the district raises it (a kill far more than a hit), it
  drains over time, and when it crosses a threshold the humans near the last incident form a mob. Story NPCs,
  minions and anyone panicking at a zombified relative never join. Who can join is a faction list (Citizens,
  Army today), so soldiers and police join as soon as those units exist.
- **Simple AI.** A member's brain is swapped (`SwapBrainRequest`) to a small mob brain: close on the target,
  attack at range if it has a ranged attack, attack in melee. No needs, no schedule, no talk. Under ST-D2 the
  small brain weighs little, so a whole mob fits inside the Full budget.
- **Moving.** The mob is a package `Horde`. Its target is the player's position, refreshed on a timer, and the
  members follow the shared flow field. Nobody in it paths alone.
- **Weapons.** Soldiers and police use what they carry. An unarmed citizen is handed one improvised weapon on
  joining from a settings list (rock to throw, torch, pitchfork). Owner: "Improvised weapons should be added,
  yes use placeholders."
- **Growing.** Owner: "people should spawn in to join the mob to make it large." After it forms from the
  people already there, more spawn at the district's doors and gates out of view, through the filler spawn
  path with a fresh look, and run to join until the mob reaches its district's full size. Owner: "Towns 40 city more maybe 100+ if possible", so the
  size is set per district (40 for a town, 100 for a city) under one measured ceiling. After a
  disband they are ordinary fillers and are recycled at the next door.
- **Ending.** The mob wants the player out of town: it disbands when the player has been outside the district
  for a while, or breaks when enough of it has died. Members get their old brain back, leave the horde, lose
  their hostility and walk home; outrage resets.
- **Not here:** torch, pitchfork and rock art and clips (placeholders), chants and crowd sound, a mob that
  follows the player out of town, mobs fighting other factions.

### 5.5 Placement

Spots are placed by Feature Placement placers and by village generation in World Features, with hand
placement for story locations. A town needs hundreds; nothing here is placed one at a time by default.

## 6. File manifest

New, `Assets/_Scripts/`:

- `Components/AI/SimulationTierComponents.cs`, `Components/AI/ResidentComponents.cs`,
  `Components/Camera/SimulationViewState.cs`
- `Data/SOs/SimulationTierSettingsSO.cs`, `Data/SOs/ScheduleSO.cs`, `Data/Structs/ScheduleBlobs.cs`
- `Authoring/AI/SimulationTierSettingsAuthoring.cs`, `Authoring/AI/ScheduleLibraryAuthoring.cs`,
  `Authoring/AI/ResidentAuthoring.cs`, `Authoring/AI/CrowdGroupAuthoring.cs`
- `Systems/TerrainSystemGroup/SimulationTierAssignmentSystem.cs`
- `Systems/UtilityAISystemGroup/UtilityAwarenessSystemGroup/CrowdPromotionScanSystem.cs`,
  `.../ScheduleAwarenessSystem.cs`
- `Systems/CrowdLifeSystemGroup/CrowdActivitySystem.cs`, `.../CameraAttentionSystem.cs`
- `Systems/PostBakingSystemGroup/ScheduleLibraryBakingSystem.cs`
- `Systems/SpawnSystemGroup/FillerPopulationSystem.cs`, `Authoring/AI/DistrictPopulationAuthoring.cs`,
  `Components/AI/PopulationComponents.cs` (`Citizen`, `DistrictRoleQuota`, `HouseholdMember`, `HouseholdGrudge`, `Immortal`), `Data/SOs/CitizenRoleSO.cs`
- `Utils/ScheduleQuery.cs`, `Utils/SimulationTierRules.cs` (the pure rank and radius maths, tested)

Edited: `InteractionSO.cs`, `InteractionBlobs.cs` and its baking system, `InteractionAuthoring.cs`,
`AbstractTransitionSystem.cs` (indoors reason), `DamageEventSystem.cs`, `UnitBakingUtil.cs`, the camera
bridge, `EntityLibraries.cs`. Package: `Movement` (`collisionMode`), `UnitMoverSystem.cs`,
`UnitGravitySystem.cs`.

## 7. Build phases

0. **Measure.** 300 cloned citizens in a walled test scene at normal and far view. Per-group and per-job
   times for AI, movement (mover cast, gravity ray, pathing), physics broadphase and animation, through the
   `Performance.md` recorder recipe. Confirm whether units block each other. Results go in `Performance.md`
   and decide ST-D7 and which awareness systems the Puppet tier drops. No game code.
1. **Tier core.** `SimulationViewState`, `UnitSimulationTier`, settings, the assignment system with cap, rank and
   hysteresis. A debug tint by tier in the Game view so the owner can see the rings move with the zoom.
2. **Puppet and Crowd brains.** Think interval by tier; `CrowdAgent` with stand and walk; promotion triggers;
   the damage hook. Needs the unit spatial cells from `CrowdScaleAwareness` phases 1 to 3 first.
3. **Camera pull-in.** `CameraAttentionRequest` and the bridge.
4. **Movement cuts** chosen in Phase 0, with the wall invariant test.
5. **Interaction data.** The four new fields, `InteractionSpotId` and registry, `ScheduleLibrary`, `Citizen`,
   `Resident`, `ScheduleAwarenessSystem`, and the first assets of each of the six kinds.
6. **Roles and recycling.** `CitizenRoleSO`, `DistrictRoleQuota`, `FillerPopulationSystem`, door and gate recycling with a
   randomised design on return, the `Immortal` tag, hero replacement after the delay, households moving out and in, the two household reactions.
7. **Shepherds and hero doors.** `CrowdGroupAuthoring` on `Horde`; heroes parking indoors through the
   abstract tier.
8. **Market street test.** One street: one story NPC, about six heroes with homes and posts, about 60
   fillers, fast clock. Play a full day at normal and far view. Counted acceptance in section 8.

Phases 1 to 4 and phase 5 touch different files and can run as parallel worktrees after Phase 0.

## 8. Verification

Counted, in the Phase 8 scene and the 300-unit Phase 0 scene:

- At full pull-back the AI groups together cost under a tenth of their Phase 0 normal-view figure.
- The Full count never exceeds the cap (asserted every frame in a development build).
- A promotion trigger reaches a thinking Full unit within two frames.
- No Crowd unit ever stands in a wall cell (the invariant test).
- A hero promoted at 10:00 is at or walking to its work post; at 23:00 it is absent and its home door is
  occupied.
- Every role in a district stays within 10% of its quota through a full day, and through killing a
  third of the street.
- A recycled filler never returns with the design it left with (checked on 200 recycles).

Owner's eyes: the tier tint while zooming; a vendor standing at a stall from the far view; a hostile running
in and the camera easing back; a townsperson walking up to talk.

Tests worth writing: `SimulationTierRules` rank and hysteresis (EditMode), `ScheduleQuery` (EditMode), cap and
promotion (PlayMode, manual `World`), the wall invariant (PlayMode).

## 9. Out of scope

- How a far unit is drawn (fade, impostor, far-view body). That is Big World "L4 units and crowd".
- Fights between units nobody can reach. A fight promotes its members; there is no abstract combat in v1.
- A faithful simulation. Fillers have no memory, no family and no home; the owner's bar is "parts feel alive".
- Crowd reactions to events (a corpse, a gunshot). Damage Reaction owns witnessed attacks.

## 10. Open decisions

Mine, recorded:

- [x] ST-D9 schedules on `WorldClock`.
- [x] A dead or zombified hero stays that way in the save; its slot is refilled by a new person after a delay
  (section 5.3a).
- [ ] ST-D7 which movement cuts are built, after Phase 0.

The owner's:

- [ ] **ST-Q1** How many bodies should a city street hold on Switch, and what is the Full cap? *Recommend:
  300 bodies in view, 40 Full, re-set from Phase 0 numbers.*
- [x] **ST-Q2** answered 2026-12-08: only hits on the player or the caravan pull the camera in, never hits on minions, and by damage taken inside a short window (about three melee hits or one bullet). *Was: any hit on the player
  character, or three hits on minions inside five seconds.*
- [x] **ST-Q3** answered 2026-12-08 (ST-D8, section 5.3): story NPCs immortal and mostly still, a few heroes
  with homes and jobs, everyone else recycled filler with a randomised design.
- [ ] **ST-Q4** Is the camera pull-in automatic, or a prompt? *Recommend: automatic for an attack, a prompt
  for a talk approach.*
- [ ] **ST-Q5** Should units be hidden entirely at extreme zoom (the Big World answer "fade units when too
  far, for now"), which would make the Crowd tier there invisible? *Recommend: fade lone units, keep groups
  and vendors visible so a town reads as alive.*
- [ ] **ST-Q6** What sets a mob off, and how big is it? *Built as settings on: district outrage from
  witnessed kills and hits by the player or minions, threshold about three kills, 30 recruited on the spot,
  grown by spawning to 40 in a town and 100 or more in a city (owner).*
