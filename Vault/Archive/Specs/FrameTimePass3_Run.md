# Frame Time Pass 3 (run spec)

status: done 2026-12-10 (ledger entry 29 and the Pass 3b addendum); every change was measured and reverted; archived 2026-12-14.

Written 2026-12-10 after ledger entry 28. One session directs; smaller agents do the reading and the edits.
Results go in `BigWorldPerformance_Run_Ledger.md` as entry 29.

## 1. Goal and where the frame is

**Goal:** 1,000 citizens at mid zoom under 16.7 ms mean, 95th percentile within 1.4 times the median. Today:
17.7 ms mean, 16.7 median, 23.1 at the 95th (ratio 1.39). About 1 ms to find. When it is met in one alternating
set of three runs a build, the round of optimisation is closed and the owner moves to content.

Build `BigWorldBench_Pass2e` (7eca1a48). Capture `benchmark_2026-12-10_06-43-19_crowd_1000_mid_zoom.raw`
(in `%USERPROFILE%\AppData\LocalLow\DefaultCompany\StitchPunkv0\perf`), an 18.7 ms frame:

| Part of the frame | ms |
|---|---|
| Main thread waiting on jobs | 6.9 |
| Rendering on the main thread (`Inl_UniversalRenderTotal`) | about 3.2 |
| Simulation systems' own main-thread work | about 2.4 |
| MonoBehaviour updates | about 1.5 |
| Presentation systems | about 1.2 |
| The rest | about 3.5 |

**The fact this spec is built on.** Job work summed over the six workers is 38.6 ms a frame, and the workers
have 6 x 18.7 = 112 ms of time in that frame. They are two thirds idle. So the 6.9 ms of waiting is not a
shortage of worker time: it is the main thread reaching a system that needs a job finished before that job's
chain has run. Cutting job work in general buys about a sixth of what is cut. What buys a whole millisecond is
shortening or moving the specific chain a wait is stuck behind.

Systems that wait (ms a frame, same capture):

| System | Wait | File |
|---|---|---|
| `HordeSystem` | 1.33 | `Packages/com.dotsmovementtoolkit/Runtime/Systems/MovementCoordinatorSystemGroup/HordeSystem.cs` |
| `DamageResolutionSystem` | 0.86 | `Assets/_Scripts/Systems/CombatSystemGroup/CombatReactionSystemGroup/DamageResolutionSystem.cs` |
| `SolveAndIntegrateSystem` (Unity Physics) | 0.71 | package, not ours |
| `WorldMoodSystem` | 0.53 | `Assets/_Scripts/Systems/SoundSystemGroup/WorldMoodSystem.cs` |
| `FlowFieldSystem` | 0.49 | `Packages/com.dotsmovementtoolkit/Runtime/Systems/MovementRoutingSystemGroup/FlowFieldSystem.cs` |
| `RagdollCaptureSystem` | 0.45 | `Packages/com.dotsanimationtoolkit/Runtime/Systems/RagdollCaptureSystem.cs` |
| `EntitiesGraphicsSystem` | 0.45 | package, not ours |
| `PlayerRollStartSystem` | 0.45 | `Assets/_Scripts/Systems/PlayerSystemGroup/PlayerInputSystemGroup/PlayerRollStartSystem.cs` |
| `FarViewSmallThingCullSystem` | 0.33 | `Assets/_Scripts/Systems/PresentationSystemGroup/FarViewSmallThingCullSystem.cs` |
| `RagdollApplySystem` | 0.32 | `Packages/com.dotsanimationtoolkit/Runtime/Systems/RagdollApplySystem.cs` |
| `StairTransitionSystem` | 0.16 | `Packages/com.dotsmovementtoolkit/Runtime/Systems/MovementExecutionSystemGroup/StairTransitionSystem.cs` |

Jobs that run on one thread (ms a frame; every other job over 0.2 ms already runs on all six workers):

| Job | ms | File |
|---|---|---|
| `RebuildFactionSpatialIndexJob` | 0.66 | `Assets/_Scripts/Systems/GameManagerSystemGroup/FactionSpatialIndexSystem.cs` |
| `RebuildFactionRegistryJob` | 0.63 | `Assets/_Scripts/Systems/GameManagerSystemGroup/FactionRegistrySystem.cs` |
| `GatherCrowdTargetsJob` | 0.28 | `Packages/com.dotsmovementtoolkit/Runtime/Systems/MovementCoordinatorSystemGroup/CrowdFlowFieldSwitchSystem.cs` |
| `IndoorsJob` | 0.26 | `Assets/_Scripts/Systems/CrowdLifeSystemGroup/IndoorsSystem.cs` |
| `SimulationTierScanJob` | 0.24 | `Assets/_Scripts/Systems/TerrainSystemGroup/SimulationTierAssignmentSystem.cs` |
| `CollectGrassTrampleStampsJob` | 0.16 | `Assets/_Scripts/Systems/WeatherSystemGroup/GrassTrampleCollectSystem.cs` |

The two faction rebuilds did not get cheaper when the citizen root went from two to four a chunk, so their cost
is per unit (about 0.65 microseconds each), not per chunk. Nobody has shown yet that any wait is stuck behind
them: their readers (`EnemyAwarenessSystem`, `SocialAwarenessSystem`, `AllyAlertSystem`, `DrunkAwarenessSystem`,
`RangedAttackAwarenessSystem`, `RetreatAwarenessSystem`, `MinionStandingOrderSystem`) take the singleton on the
main thread and none of them is in the wait table. Phase 0 settles it.

## 2. How the session works

Same as Pass 2 (`FrameTimePass2_Run.md` section 4): the director alone touches Unity, git, builds and the
ledger; agents are `worker` (Sonnet, edits, at most two named files), `verifier` (Sonnet or Opus, read-only) and
`Explore` with Haiku for greps; the tier is stated in every spawn; agents never use Unity MCP; each `worker` runs
`python Tools/devloop/devloop.py gate <assembly>` before its report; no two agents edit one file in a wave.
Never bring Unity to the front. No `.cs` edits while the Editor is in Play.

## 3. Phase 0: what is each wait waiting for (director, no game code)

**T0. Wait attribution report.** Add `public static string WaitAttributionReport(string rawPath, float
smallestWaitToListMilliseconds)` to `Assets/_Scripts/Editor/DevLoop/ProfilerCaptureJobWaitReport.cs`. For every
frame: walk the main thread with `RawFrameDataView` (it has sample start times; `HierarchyFrameDataView` does
not), find each job-wait sample the way `WriteReport` finds them, take its start and end time and its owning
system; then for each worker thread list the job samples that overlap that window and add the overlap to
(system, job). Output, per waiting system: wait ms a frame, then the jobs that were running during its waits,
ms a frame each, largest first. Verify the Unity API in `Library/PackageCache` and with one `execute_code` probe
before writing it (CodeDom, C# 6).

Run it on the capture in section 1 and on `benchmark_2026-12-10_06-43-19_crowd_1000_up_close.raw`. Paste the
two tables into ledger entry 29. **This table picks the tasks in section 4; do not start section 4 without it.**

Reading rules:
- A wait whose window is filled by one single-threaded job: shorten that job (make it parallel, or cheaper).
- A wait whose window is filled by jobs that are already parallel and belong to an earlier group: the system
  asks too early. Either it does not need the result on the main thread (schedule its own work as a job with the
  dependency instead), or it can move later in its group.
- A wait in a package we do not own (`SolveAndIntegrateSystem`, `EntitiesGraphicsSystem`): only the jobs it is
  waiting for can be changed.

## 4. Phase 1: candidate changes (spawn only the ones Phase 0 points at)

Each is one `worker`, files named, `[parallel-safe]` with the others unless marked.

**A. One walk for both faction indexes, without the Dead lookup.** `[parallel-safe]`
Files: `FactionSpatialIndexSystem.cs`, `FactionRegistrySystem.cs`.
Today two systems each walk every unit with `Faction` on one thread and call `EntityUtils.IsDead(in deadLookup,
entity)` per unit (a random lookup). Change: one job in `FactionSpatialIndexSystem` fills both maps in a single
walk and takes `Dead` as an enabled-state parameter of the same chunk (`EnabledRefRO<Dead> deadEnabled`,
`[WithPresent(typeof(Dead))]`; a unit with no `Dead` component must still be indexed, so check how
`EntityUtils.IsDead` treats a missing component and keep that behaviour, with a second query if needed).
`FactionRegistrySystem` keeps creating and disposing its singleton and stops scheduling. Keep
`[WithNone(typeof(AbstractSimulation))]`, the clear-before-rebuild jobs, and entity order (the comment in both
files says readers rely on the same order every frame; do not make the walk parallel in this task).
Fixtures to run: `SmartHumanAiTests`, `SmartHumanAiTacticsTests`, `SmartHumanAiGunTests`,
`MinionStandingOrderSystemTests` (PlayMode).
Expected: about 0.6 ms less single-threaded job work. Worth a frame gain only if Phase 0 shows a wait behind it.

**B. A waiting system that asks too early.** One task a system, `[parallel-safe]` across systems (one file each).
For the system Phase 0 names: find the call that completes the dependency (`CompleteDependency`, `.Complete()`,
`GetSingleton` on a component a running job writes, `EntityManager` access, `ToEntityArray`,
`ToComponentDataArray`, `SystemAPI.GetComponent` on the main thread) and remove the need for it: move the work
into a job that takes `state.Dependency`, or return early before the call when there is nothing to do (the
round 1 pattern in ledger entry 26). `HordeSystem` and `DamageResolutionSystem` already had the "nothing to do"
exit added in Pass 2 and still wait with a crowd, so for those read what they do when there IS work.
Each brief names the play check that proves the system still works (horde forming, a hit resolving, a roll
starting, mood music changing, a ragdoll death).

**C. A single-threaded job that Phase 0 shows inside a wait.** `IndoorsJob`, `SimulationTierScanJob`,
`GatherCrowdTargetsJob`, `CollectGrassTrampleStampsJob`: make it `ScheduleParallel` if it writes only its own
entity's components, or run it every Nth frame if its result is allowed to be a frame or two old (say which in
the report; the owner decides anything that changes behaviour).

**Not in this spec:** splitting the citizen root, moving ragdoll or minion data off the root (memory work, see
the component review in the 2026-12-10 session), the exit crash in `UnityPlayer.dll`, the player's 8.7 KB save
snapshots.

## 5. Phase 2: build and measure (director)

Scripts are in the repo now: `Tools/devloop/benchmark/` (`build_then_run.ps1`, `run_benchmarks.ps1`,
`compare.py`).

1. Editor: compile clean, console clean, PlayMode tests (594 of 595 is the standing result; the failure is
   `BakingAnActor_ProducesTheSection52RootArchetype`, from A116). Play `TestArea` once and watch what the
   changed systems do.
2. Commit by explicit paths. Close Unity (`CloseMainWindow`), check free memory is over 12 GB.
3. Plan file: three runs of the new build alternating with three of `BigWorldBench_Pass2e`
   (`label|build folder|extra args`, labels `pass3a_1`, `pass2e_4`, ...).
4. Launch `build_then_run.ps1` **detached** (`Start-Process powershell -WindowStyle Hidden ...`, see the header
   of that file) and watch the progress file with `Monitor`, re-arming every 30 minutes. About 75 minutes.
5. `python Tools/devloop/benchmark/compare.py <progress.tsv> mean_ms,median_ms,p95_ms,job_wait_ms`.
6. **Keep or revert:** a change stays if 1,000 mid zoom mean is lower in the new build in at least two of the
   three pairings and no leg under 750 units got worse by more than 0.3 ms. Otherwise revert it. If more than
   one change went into the build and the result is mixed, split them with a second build before reverting.
7. Reopen Unity minimised. Write ledger entry 29: builds, tables, the attribution tables, what was kept, what
   was reverted, what was not watched in play. Report frame rates for every view to the owner.

Traps already paid for (ledger entries 26 and 28): compare only within one alternating set, the machine drifts
by 1 to 2 ms across a day; a run slow on every leg is noise, drop it; every run exits with -1073741819 after
`# finished`, that is the known exit crash; the compile gate reports CS1061 or "GATE UNAVAILABLE" after a player
build until the Editor recompiles; import workers are capped at 2 desired and 0 standby, leave them; after a
change to a component's layout the first Play in `_BigWorld` re-bakes every tile subscene, wait for it.

## 6. Done when

- The attribution tables are in the ledger.
- 1,000 mid zoom is under 16.7 ms mean with the 95th percentile within 1.4 times the median in one alternating
  set, **or** every change the tables pointed at has been built and measured and the entry says what is left
  and why it does not move.
- Everything kept is committed and pushed; everything reverted is named in the entry.
