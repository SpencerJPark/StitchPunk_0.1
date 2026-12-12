# Performance — measurements and how to take them

Measurements only, newest first. Each one names its scene and unit counts, because a number without its setup means nothing. The plan these feed is `Specs/GamePerformancePass_System.md`.

## How to measure from the MCP (no Profiler window needed)

`execute_code` can run `ProfilerRecorder`s across calls. Keep them in `AppDomain.CurrentDomain.SetData`, wait for a few hundred frames, then read them back with `GetSample`. The Editor must be focused or frame times are throttled (`InternalEditorUtility.isApplicationActive`).

Traps that cost time on the first run:
- **System marker names are `Default World <System>`**, with the namespace for package systems (`Default World DotsMovementToolkit.DStarLiteSystem`). A bare system name gives an invalid recorder.
- **A Burst-compiled `ISystem` reports its time under the `Burst Jobs` category.** Its `Scripts`-category marker reads ~0. Record both and use whichever is non-zero. A system that is *not* Burst-compiled shows its time under `Scripts`.
- Job markers are `<JobName> (Burst)` in `Burst Jobs`, summed across worker threads.
- List the real names with `ProfilerRecorderHandle.GetAvailable` + `GetDescription` instead of guessing.
- `Main Thread` includes Editor overhead. Compare `PlayerLoop` and `SimulationSystemGroup` between runs.

**Reading the Profiler window instead:** while the window still holds frames (paused or stopped, same Editor session), `ProfilerDriver.firstFrameIndex..lastFrameIndex` plus `ProfilerDriver.GetHierarchyFrameDataView(frame, 0 /*main thread*/, ViewModes.MergeSamplesWithTheSameName, columnTotalTime, false)` reads every frame. 1,300 frames take about 2 s. To keep a capture, save it from the Profiler toolbar as a `.data` file under `Library/` (never `Assets/`). `ProfilerDriver.LoadProfile(path, false)` loads it back for the same read.

## 2026-12-08 — MarketStreet, an angry mob at 40, 100 and 150

Setup: `Scenes/Sandbox/MarketStreet.unity` in Play, Editor in the background, 19 workers, safety checks on. About 50 townspeople besides the mob. The mob was formed by setting the district's outrage by hand; members are on the `MobMember` brain (3 considerations, weight 0.1) and all Full. 90 to 230 frames a row.

| Mob size | `PlayerLoop` | `SimulationSystemGroup` (main thread) | Thirteen AI jobs | `AStarPathJob` | `MovementSystemGroup` (main thread) |
|---|---|---|---|---|---|
| 40 | 23.9 (includes the spawn burst) | 13.9 | 2.0 | 2.4 | 2.1 |
| 100 | 17.7 | 10.4 | 2.3 | 3.5 | 2.0 |
| 150 | 21.7 | 13.3 | 2.8 | 3.5 | 2.3 |

What it shows:
- A mob of 150 costs about what a mob of 40 does at this scale; the differences are inside the Editor's noise.
- `AStarPathJob` is still there with a mob up and `CalculateFlowFieldJob` reads 0: members that are attacking path on their own, so the horde's flow field is not what moves a fighting mob.

## 2026-12-08 — TestArea, 300 citizens with simulation tiers on (after Waves 1 to 4)

Setup: as the Wave 0 entry below (TestArea, Editor in the background, 19 workers, safety checks on), but the 298 clones are scattered over 190 x 190 m and the tier systems are running. Same Play session for both columns, 144 and 224 frames. Tier counts from `SimulationTierDebugCounts`.

| ms a frame | Normal view: 47 Full, 253 Puppet, 0 Crowd | Far view: 0 / 0 / 300 Crowd | Wave 0, no tiers (normal) |
|---|---|---|---|
| Thirteen AI jobs, summed over workers | 4.18 | 4.53 | 6.07 |
| `AStarPathJob` | 6.81 | 0.05 | 9.01 |
| `UnitMoverJob` / `UnitGravityJob` | 1.15 / 0.97 | 0.53 / 1.02 | 1.42 / 1.05 |
| `UtilityAISystemGroup` + `ActionSelection` + `StateMachine` (main thread) | 1.35 | 0.96 | 1.10 |
| `SimulationSystemGroup` (main thread, this session) | 19.0 | 12.7 | 11.7 (a fresh session) |
| Tier systems: `SimulationTierScanJob` + `FullSlotBudgetJob` + `CrowdReleaseJob` + `CrowdMoverCollisionModeJob` | 0.40 | 0.68 | |
| `CrowdActivityJob` / `CrowdPromotionScanJob` | 0.02 / 0.00 | 0.08 / 0.02 | |

What it shows:
- **The budget holds:** 47 Full citizens at a brain weight of 0.84 (21 considerations against the Bandit's 25) spend 39.5 of 40.
- **The far view wins on pathing and the mover, not on awareness.** `AStarPathJob` goes from 6.8 ms to 0.05 (a Crowd unit asks for one path a leg) and the mover halves. The thirteen AI jobs do not move: 4.5 ms with every brain off. That is the scheduling floor from Wave 0: a `ScheduleParallel` job that matches no enabled unit still costs about 0.35 ms summed over 19 workers. On three cores the same floor would be about a sixth of that. To make the far view cheap in job time, the awareness systems need to schedule single-threaded (or not at all) when few units are thinking; that is not built.
- `CrowdMoverCollisionModeJob` (0.28 to 0.46 ms) is the same floor: a parallel job that copies one bit. It should be `.Schedule`. (Gone 2026-12-08: `UnitBodyLodJob` writes the bit, single-threaded.)
- Main-thread figures between sessions are not comparable (the Editor's frame time grows inside a long session; 19.0 here against 11.7 fresh). Inside this one session the far view is a third cheaper on the main thread.

## 2026-12-08 — TestArea, 300 cloned citizens, normal and far view (Simulation Tiers Wave 0)

Setup: `Scenes/Sandbox/TestArea.unity` in Play mode, Editor in the background (never focused, `BackgroundEditorPump`), 19 job workers, safety checks on. 298 `EntityManager.Instantiate` clones of one baked MaleCitizen in a 25-wide grid 1.5 m apart beside the player, 300 enabled `UtilityBrain`, 4,449 entities. Normal view is 320 frames, far view (`StrategicZoomState.Mix01` = 1) is 39 frames. Job rows are summed over worker threads; group rows are main-thread time only, which hides the jobs.

| Marker (ms a frame) | Mix01 0 | Mix01 1 |
|---|---|---|
| `SimulationSystemGroup` (main thread) | 11.73 | 10.74 |
| `UtilityAISystemGroup` / `UtilityAwarenessSystemGroup` (main thread) | 0.81 / 0.68 | 0.63 / 0.53 |
| `ActionSelectionSystemGroup` / `StateMachineSystemGroup` (main thread) | 0.12 / 0.17 | 0.12 / 0.14 |
| `MovementSystemGroup` (main thread) | 2.60 | 2.19 |
| `PhysicsSystemGroup` / `AnimationToolkitSystemGroup` (main thread) | 1.13 / 1.00 | 0.83 / 0.97 |
| `UnitMoverJob` / `UnitGravityJob` | 1.42 / 1.05 | 1.75 / 1.36 |
| `AStarPathJob` | 9.01 | 3.81 |
| `BehaviorExecutionJob` / `ConsiderationScoringJob` | 0.84 / 0.55 | 0.95 / 0.64 |
| `SocialAwarenessJob` / `CombatAwarenessJob` (the job of `EnemyAwarenessSystem`) | 0.59 / 0.41 | 0.75 / 0.59 |
| `FleeAwarenessJob` / `SelfDefenceAwarenessJob` | 0.50 / 0.48 | 0.48 / 0.47 |
| `ItemAwarenessJob` / `InteractionAwarenessJob` / `NavigationAwarenessJob` | 0.45 / 0.43 / 0.40 | 0.72 / 0.71 / 0.59 |
| `RetreatAwarenessJob` / `RangedAttackAwarenessJob` / `DrunkAwarenessJob` | 0.37 / 0.36 / 0.35 | 0.43 / 0.37 / 0.32 |
| `MinionSelfDefenceAwarenessJob` (no minion in the scene) | 0.35 | 0.33 |
| Thirteen AI jobs summed | 6.07 | 7.03 |

What it shows:
- **Zoom changes nothing today.** Every figure is the same at the far view within noise; nothing reads the zoom yet.
- **A parallel job that matches no entity still costs about 0.33 ms summed over 19 workers** (`MinionSelfDefenceAwarenessJob`). So roughly 4.3 of the 6.07 ms of AI jobs is the price of scheduling thirteen jobs, not of thinking. Turning 260 brains off can only win back the part above that floor, about 1.8 ms here. The floor needs fewer or merged jobs, which tiers do not give.
- **`AStarPathJob` at 9 ms is the largest unit cost**, and it is the known every-frame re-request (`Systems_Movement.md`), made worse by 300 clones wandering to the same waypoints. A Crowd unit that requests one path a leg removes its share.
- **Brain size barely moves AI cost.** The same 300 bodies with `UtilityBrain.unitType` set to MaleRotter (3 considerations against the citizen's 21): thirteen AI jobs 5.71 ms against 6.07. Above the scheduling floor that is about 1.4 against 1.8, a ratio of 1.3 for a consideration ratio of 7. There is no MaleRotter prefab in the unit library, so this was a brain swap on citizen bodies, not a real Rotter.

## 2026-10-23 — CampLoop, after the spawn-init fix and A* (MCP recorders)

Setup: `Scenes/CampLoop.unity` in Play mode, Editor focused, about 590 frames. 7 `PathfindingAgent` units, all on A*. Compare with the owner's 69-frame capture earlier the same day (30–60 ms frames).

| Marker | before (capture) | after |
|---|---|---|
| SimulationSystemGroup | 16.6 | 3.4 |
| SpawnInitSystemGroup | 5.2 (two exceptions thrown per frame) | 0.09 |
| MovementSystemGroup | 3.55 | 0.65 |
| DStarLiteSystem | 2.1 | 0.005 (early exit, no D* agents) |
| AStarSystem (main thread) | — | 0.02 |
| AStarPathJob (worker threads, summed) | — | 0.19 |

What it shows:
- The spawn-init exceptions were the largest fixable cost (`Gotchas.md`, main-thread lookup writes). D* Lite's cost is gone because characters no longer use it.
- `AStarPathJob` runs on most frames because game code re-requests every frame (`Systems_Movement.md`). It is off the main thread and the same-goal reuse keeps it small.
- An early-exit `IsEmpty` on an enabled bit still waits for the jobs that write that bit. `DStarLiteSystem` measured 0.10 ms of pure waiting until `AStarSystem` moved to `OrderLast`.

## 2026-10-19 — CampLoop, zombies vs bandits (owner's capture)

Setup: the owner's Profiler window capture of a fight, 1,301 frames read through `HierarchyFrameDataView`. At pause: 30 `UtilityBrain` units (6 enabled), 30 D* Lite agents, 31 with `Dead` (2 enabled), 1,597 entities.

| Marker | avg ms | max ms | frames > 2 ms |
|---|---|---|---|
| PlayerLoop | 12.1 | 57.2 | |
| SimulationSystemGroup | 4.9 | 36.6 | |
| `JobHandle.Complete` (all main-thread waits, summed) | 1.17 | 17.7 | 105 (8%) |
| DStarLiteSystem | 0.97 | 2.5 | 9 |
| `DebugResourceMenu.OnGUI` (game debug IMGUI) | 0.85 | 6.0 | 10 |
| UtilityAISystemGroup | 0.39 | 2.0 | |
| ItemAttachSystem | 0.23 | 2.4 | 1 |
| PlayerKnockoutSystem (since replaced by PlayerDeathSystem) | 0.16 | 2.4 | 2 |
| NavGridDebugRenderSystem | 0.075 | **12.0** | 6 |
| NavGridSystem | 0.03 | **15.0** (waiting on jobs) | 2 |

What it shows:
- Simulation cost barely moved from 7 to 30 units (4.9 ms both times). The cost is fixed overhead, not per-unit scaling, so crowd-scale work (PP-P5) is not urgent.
- The worst frames (14–30 ms) are movement-toolkit grid work: `NavGridDebugRenderSystem` (a debug overlay, running in play) and `NavGridSystem` waiting on a grid rebuild. They are rare but are the visible hitches.
- `DebugResourceMenu.OnGUI` costs nearly as much as D* Lite. It is debug UI and should be off or toggleable outside debugging.

## 2026-10-19 — CampLoop, small scene (baseline)

Setup: `Scenes/CampLoop.unity` in Play mode, Editor focused, about 580 frames. 7 `UtilityBrain` units, 21 D* Lite agents, 697 entities.

| Marker | avg ms | max ms |
|---|---|---|
| Main Thread (incl. Editor) | 17.1 | 26.9 |
| PlayerLoop | 12.1 | 15.8 |
| SimulationSystemGroup | 4.9 | 8.2 |
| **DStarLiteSystem** (main thread, not Burst-compiled) | **1.10** | **2.88** |
| PresentationSystemGroup | 0.65 | 1.9 |
| UtilityAISystemGroup (all of AI) | 0.39 | 0.98 |
| ItemAttachSystem (not Burst-compiled) | 0.22 | 1.89 |
| InteractionSpatialHashSystem (incl. its `.Complete()`) | 0.14 | 0.35 |
| DamageResolutionSystem | 0.06 | 0.34 |
| EnemyAwarenessSystem | 0.04 | 0.24 |
| WaypointRegistrationSystem | 0.025 | 0.13 |
| FactionRegistrySystem | 0.017 | 0.17 |
| CorpseCellSystem / RagdollLaunchInitSystem | 0.007 | 0.05 |

What it shows:
- **D* Lite is the largest single system: about 23% of the simulation, at only 21 agents.** It runs on every one of the 580 frames (minimum 0.32 ms), even when no `PathRequest` was enabled. Its `OnUpdate` is not `[BurstCompile]` and loops over `PathRequest` + `LocalTransform` on the main thread. That likely forces the system to wait on every job writing `LocalTransform`, which would explain the fixed minimum cost. Each request also resets the whole grid and searches with a linear-scan open set. Found by measuring, missed by the code review.
- The AI and game-manager items from the review are all under 0.15 ms at this scale. They only grow with unit count, so they are worth re-measuring at a bigger crowd, not fixing first.
