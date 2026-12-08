---
title: Main Thread Frame Time
status: spec written 2026-12-08, decisions MT-D1 to MT-D4 settled by the owner the same day; not started
created: 2026-12-08
area: Performance, Movement, Physics, Systems
---

# Main Thread Frame Time

## 1. Context

The first player build of `_BigWorld` (ledger entry 17, `BigWorldPerformance_Run_Ledger.md`) showed that the
frame is the main thread everywhere. The GPU needs 5 ms up close and 21 ms at worst. The main thread needs
14 to 18 ms with nobody in the world and about 6 ms more for every 250 units.

| Leg | Frame, 19 job workers | Frame, 6 job workers |
|---|---|---|
| No crowd, up close | 17.0 ms | 15.1 ms |
| No crowd, far out | 24.8 ms | 17.9 ms |
| 1,000 units | 44.5 ms | 39.8 ms |
| 2,000 units | 78.1 ms | 71.5 ms |

This spec removes main-thread time that buys nothing: waiting, running the same step twice, and running
systems that have no work. It does not lower how much each unit simulates. That is
`SimulationTiers_System.md`, and the two specs stack: this one makes a unit cheaper to carry, that one makes
fewer units carry the full cost.

**Target:** main thread at or under 10 ms in the empty world and at or under 16.6 ms with 500 units, in a
development build on the benchmark laptop, before Simulation Tiers.

### Five causes, each read from the code on 2026-12-08

**A. Too many job workers.** The i9-13900H has 6 fast cores and 8 slow ones. Unity starts 19 workers. A job
that lands on a slow core finishes late, and the main thread waits for the slowest one. Six workers beat
nineteen on every no-crowd leg by 2 to 8 ms. Nothing in the game sets
`JobsUtility.JobWorkerCount` today (only the two benchmark scripts read it).

**B. Small main-thread systems that wait for big jobs.** A `foreach` over `SystemAPI.Query` on the main
thread first completes every scheduled job that writes one of its component types. Four one-entity systems
pay for this every frame:

| System | Its own work | What it waits for | Cost at 1,000 units |
|---|---|---|---|
| `PlayerMoveSystem` | Sets one `Movement.targetPosition` | Every job writing `Movement` (path following for the whole crowd) | 3.7 ms |
| `PlayerBodyBlockSystem` | One overlap sphere round the player | `UnitMoverJob`, which writes `LocalTransform` | part of movement 7.9 ms |
| `WorkstationMountPinSystem` | Pins a mounted player | Calls `state.CompleteDependency()` outright | same |
| `ItemAttachSystem` | Parents newly equipped items | Jobs writing `AttachedTo`; then an `EntityCommandBuffer` playback | 2.8 ms |

They are the visible four. The same shape exists elsewhere: 44 explicit `CompleteDependency()` /
`.Complete()` calls in `Assets/_Scripts/Systems` and the two toolkit runtimes, and 14 systems that play back
a temporary `EntityCommandBuffer` in the middle of the frame (a structural change completes **all** jobs).

**C. The fixed step runs more than once in a slow frame.** Physics lives in
`FixedStepSimulationSystemGroup`, which catches up: a 45 ms frame runs the step two or three times (Maximum
Allowed Timestep is 0.333 s, so up to about twenty). The measured 5.5 ms of fixed step at 1,000 units is
probably two or three steps of about 2 ms. This is a spiral: a slow frame buys more physics, which makes the
next frame slower. Not yet confirmed by a counter; Phase 0 counts the steps.

**D. Systems that run with nothing to do.** The empty world spends 8 ms in `SimulationSystemGroup` with no
system above 1.7 ms. There are 209 game systems in `Assets/_Scripts/Systems`; none uses
`[RequireMatchingQueriesForUpdate]`, and most have no `RequireForUpdate` beyond the group-level scene gate. A
system whose query is empty still runs `OnUpdate`, builds its job struct, schedules it, and adds a link to
the dependency chain that a later main-thread reader must walk.

**E. Two per-frame scans that should be per-event.**
- `TerrainSpawnSystem` copies every living `SpawnedByMarker` into an array and walks every spawn marker on
  the main thread **each frame**, reading `LocalTransform` (so it also waits on the mover). It has work only
  on the frame a tile finishes loading. This is why it grows with unit count.
- `GameManagerSystemGroup` (2.5 ms at 1,000) rebuilds its indexes each frame and completes them on the main
  thread: `InteractionSpatialHashSystem` and `WaypointRegistrationSystem` call `state.Dependency.Complete()`,
  `CorpseCellSystem` and `DamageBusSystem` complete their reader handles.

**Not in this spec:** the render loop's 6 to 7 ms on the main thread (draw submission; a separate look at
draw count and batching), and the animation toolkit's 4.5 ms at 1,000 units (already tracked in
`CitizenEntityLayout_System.md`).

## 2. Skills needed

`dots-system-scaffold` (jobs converted from main-thread loops), `dots-test` (one EditMode fixture for the
worker rule; PlayMode fixtures only where a converted system changes behaviour).

## 3. Design

### 3.1 Job worker rule (cause A)

A `RuntimeInitializeOnLoadMethod` (before the first scene) sets `JobsUtility.JobWorkerCount` once.

- **MT-D1 (owner, 2026-12-08): workers = this machine's fast cores, clamped 2 to 8, worked out on each
  machine at start-up.** No number for a particular CPU is written into the game.
- **Detection, one provider per platform behind one function** (`JobWorkerRule.FastCoreCount()`), so a new
  platform or a new kind of CPU is one more provider, not a change to the rule:
  - Windows: cores in the highest efficiency class, from `GetLogicalProcessorInformationEx`. A CPU whose
    cores are all one class reports them all as fast, which is correct.
  - Consoles and anything else with a known fixed layout: that platform's provider returns its own count.
  - Unknown platform, or detection fails: `min(SystemInfo.processorCount - 1, 8)`.
- The count leaves one fast core for the main thread when there are more than two.
- The chosen count and how it was found are logged once at start-up and written into the benchmark table.
- A command-line `-job-worker-count` still wins, so the benchmark can sweep it.
- The Editor is left alone (its own preference owns the count).

### 3.2 No main-thread waits in the movement and item path (cause B)

Rule for every system this spec touches: **a system that handles one entity must not touch a component type
a crowd job writes, unless it is a job itself.** Three fixes, in order of preference:

1. **Make it a job.** `PlayerMoveSystem` becomes an `IJobEntity` scheduled into `state.Dependency`. It then
   chains after the path jobs instead of stopping the main thread for them. Same for
   `WorkstationMountPinSystem`.
2. **Move it to where no job is outstanding.** `ItemAttachSystem` writes its commands into the group's
   existing `EndSimulationEntityCommandBufferSystem` buffer (or the nearest group-end buffer already used by
   the item systems) instead of playing back a temporary buffer mid-frame. One structural sync at a point
   that already has one, instead of an extra one.
3. **Read something no job writes.** `PlayerBodyBlockSystem` already reads unit poses from the collision
   world. Its player position can come from the same place, and its push-out can be written by a job.

`PlayerBodyBlockSystem` is the hard one: it reads `AttackFaction` and `Dead` through lookups and casts a
collider. It becomes one `IJob` holding the collision world, the lookups and the player entity.

Then the audit: each of the 44 forced completes and 14 mid-frame buffer playbacks gets one line in a table in
this file (system, what it waits for, cost in the capture, verdict: convert / move / keep). Keep is a valid
verdict for a system that runs rarely (`CaravanBoardSystem`, `MomentSnapshot`). Only those above 0.2 ms in
the 1,000-unit capture are converted.

**MT-D2 (owner, 2026-12-08): one frame of delay is accepted for item attach, not for body-block.** The
body-block job is scheduled after the mover and its result lands in the same frame.

### 3.3 Fixed step (cause C)

- **MT-D3 (owner, 2026-12-08): cap catch-up at two steps a frame.** Replace the group's rate manager with
  `FixedRateCatchUpManager` behaviour limited by `World.MaximumDeltaTime = 2 x Timestep`. Below 30 fps the
  simulation then runs slightly slow instead of spiralling. `StrategicLodDriver` already rewrites
  `Timestep` with the time scale; the cap must be set from the same place so they agree.
- Unit capsules are kinematic bodies moved by `UnitMoverJob`'s own sweeps, so a lower physics rate changes
  only real dynamic bodies (ragdolls, thrown items). Whether the step can drop to 30 Hz while a crowd is on
  screen is measured in Phase 0, not assumed.

### 3.4 Idle systems (cause D)

- Add `[RequireMatchingQueriesForUpdate]` to every game system whose `OnUpdate` does nothing but run queries
  (verified present for structs in `com.unity.entities`, `RequireMatchingQueriesForUpdateAttribute.cs`).
  It must **not** go on a system that does work with no matching entity: singleton writers, registries that
  clear a container when the last entity leaves, systems that react to a disabled enableable (an enableable
  component still matches while disabled, so those are safe, but a system that must run when its query
  *becomes* empty is not).
- This is a per-system read, not a search and replace. A `verifier` lists the candidates in batches of one
  group folder; a `worker` applies each batch; the PlayMode suite runs per batch.
- This overrides nothing in `RULES.md`: the rule against per-system `RequireForUpdate<GameSceneTag>` stays.

**MT-D4 (owner, 2026-12-08): all game systems, in group-sized batches (about 16).**

### 3.5 Per-event instead of per-frame (cause E)

- `TerrainSpawnSystem`: `RequireForUpdate` a query of markers whose `TerrainSpawnMarkerHandled` is disabled,
  and run the living-unit count only inside that. It then runs on tile-load frames only. Re-arming a marker
  for respawn already disables the bit, so respawn still works.
- `GameManagerSystemGroup`: each index is rebuilt only when its sources changed (a change-filter or an
  order-version check on the source query), and readers take the build job's handle as a dependency instead
  of the builder completing itself. `FactionSpatialIndexSystem` is rebuilt every frame by design (units
  move); it stays, but as a job that is not completed on the main thread.

## 4. File manifest

| File | Change |
|---|---|
| `Assets/_Scripts/Core/JobWorkerRule.cs` (new) | 3.1 |
| `Assets/_Scripts/Systems/MovementSystemGroup/MovementFollowerSystemGroup/PlayerFollowerSystem.cs` | job |
| `Assets/_Scripts/Systems/MovementSystemGroup/MovementExecutionSystemGroup/PlayerBodyBlockSystem.cs` | job |
| `Assets/_Scripts/Systems/MovementSystemGroup/MovementExecutionSystemGroup/WorkstationMountPinSystem.cs` | job |
| `Assets/_Scripts/Systems/ItemSystemGroup/ItemEquipSystemGroup/ItemAttachSystem.cs` | group-end buffer |
| `Assets/_Scripts/Systems/TerrainSystemGroup/TerrainSpawnSystem.cs` | per-event |
| `Assets/_Scripts/Systems/GameManagerSystemGroup/*.cs` (four named in cause E) | no self-complete |
| `Assets/_Scripts/MonoBehaviours/StrategicLodDriver.cs` | fixed-step cap |
| `Assets/_Scripts/MonoBehaviours/Debug/BenchmarkAutopilot.cs` | fixed-step count and sync-wait columns |
| About 200 system files | one attribute each (3.4) |

List the systems with `grep -rl "ISystem" Assets/_Scripts/Systems`; do not copy the list here.

## 5. Build phases

Each phase ends with the same benchmark (`-benchmark`, default workers and 6) and a row in the ledger. A
phase that does not move its number is reverted, not kept.

0. **Measure, no game code.** Add to `BenchmarkAutopilot`: fixed steps per frame, and main-thread time in
   job waits per system (profiler markers under each system in the `.raw` captures the autopilot already
   writes). Fill the audit table of 3.2 from the 1,000-unit capture. Confirms or kills cause C.
1. **Job worker rule** (3.1). Smallest change, largest known gain.
2. **The four named systems** (3.2). Expected: most of the 6.5 ms they hold at 1,000 units.
3. **Fixed-step cap** (3.3), if Phase 0 showed more than one step a frame.
4. **Per-event scans** (3.5).
5. **Audit conversions** (3.2 table, everything above 0.2 ms).
6. **Idle systems** (3.4), batch by batch.

Phases 1 to 4 are independent of each other and of Simulation Tiers. Phase 6 touches nearly every system
file, so it runs when no other spec is mid-build on `Assets/_Scripts/Systems`.

**The owner runs the build.** A session does not run a player build by itself; each phase's benchmark is an
owner step (or an explicit go-ahead), as in `Spencer/BuildPerformanceTest.md`.

## 6. Verification

- Benchmark rows before and after each phase, same legs as ledger entry 17.
- Behaviour that must not change, checked in play after phases 2 and 3: the player is still blocked by a
  hostile and still rolls through it; a mounted player does not sink through the caravan floor; an equipped
  item appears in the hand on the frame it is equipped (or one later, per MT-D2); ragdolls and thrown items
  still land at 20 fps.
- After each batch of phase 6: the PlayMode suite, then five minutes in `CampLoop.unity` covering spawn,
  fight, death, pickup and summon. A system wrongly given the attribute shows as something that never
  switches off.

## 7. Out of scope

Render-thread and draw-submission cost; per-unit simulation cost by distance (`SimulationTiers_System.md`);
entity count per citizen (`CitizenEntityLayout_System.md`); IL2CPP (the benchmark build was Mono, and IL2CPP
alone may move every number here, so it is worth one benchmark run before Phase 2 is judged).

## 8. Decisions

- [x] **MT-D1** job worker rule: fast cores clamped 2 to 8, detected per machine, one provider per platform.
- [x] **MT-D2** one frame of delay: accepted for item attach, not for body-block.
- [x] **MT-D3** fixed-step catch-up capped at two steps a frame.
- [x] **MT-D4** idle-system attribute on all game systems, in group-sized batches.

Still open, decided by Phase 0's numbers and not by the owner: whether cause C is real (steps per frame), and
which audited systems clear the 0.2 ms bar.
