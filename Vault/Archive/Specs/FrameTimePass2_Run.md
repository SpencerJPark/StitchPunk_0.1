# Frame Time Pass 2 (run spec)

status: done 2026-12-10 (ledger entry 26); archived 2026-12-14. The 16.7 ms goal moved to Frame Time Pass 3.

**Run 2026-12-09 to 12-10: done, results in ledger entry 26.** 1,000 citizens at mid zoom went from 23.7 to about 17.5 ms; the 16.7 ms goal is still open and what is left is per-unit job work (entry 26, "Open").

Written 2026-12-09 from the player build of the 4-entity citizen (ledger entry 23). One Fable session directs; the work is done by smaller agents in parallel. Results go in `BigWorldPerformance_Run_Ledger.md` as entry 25 onward.

## 1. Where the frame is today

Build `C:\Users\spenc\StitchPunkBuilds\BigWorldBench_Body` (tree b4ec24ea), development build, 1920x1080, vsync off, `-job-worker-count 6`, Unity closed, two runs averaged (`benchmark_2026-12-09_17-50-00`, `_17-57-42`).

| Leg | Median fps | Mean ms | 95th ms | Misses 60 fps | Main thread ms | GPU ms | Job wait ms | Fixed steps a frame |
|---|---|---|---|---|---|---|---|---|
| Up close, no crowd | 116 | 8.9 | 11.5 | 0.1% | 8.0 | 3.3 | 0.9 | 0.5 |
| Held at zoom mix 0.30 | 66 | 15.1 | 16.7 | 0% | 8.3 | 11.2 | 0.9 | 0.9 |
| Zoom transition out | 76 | 13.4 | 19.9 | 16% | 11.7 | 6.3 | 1.3 | 0.8 |
| Travel up close | 103 | 10.8 | 16.4 | 4% | 10.1 | 4.3 | 1.2 | 0.6 |
| 250 up close | 85 | 13.3 | 21.3 | 15% | 13.2 | 5.1 | 3.6 | 0.8 |
| 500 mid zoom | 60 | 18.2 | 25.1 | 20% | 16.5 | 13.6 | 5.0 | 1.1 |
| 1,000 up close | 58 | 19.5 | 29.6 | 35% | 19.4 | 5.8 | 8.4 | 1.2 |
| 1,000 mid zoom | 50 | 22.3 | 33.3 | 82% | 22.1 | 13.0 | 8.9 | 1.3 |
| 2,000 mid zoom | 38 | 29.6 | 43.8 | 100% | 29.6 | 12.7 | 15.1 | 1.7 |

Goal of the pass: 1,000 citizens at mid zoom under 16.7 ms mean, and the 95th percentile within 1.4 times the median on every crowd leg.

## 2. What the build showed

1. **The benchmark hitches itself.** Thirteen frames of 300 to 700 ms a run, 13.4 s apart, at the end of each leg where `BenchmarkAutopilot` saves a screenshot and a 2 s profiler capture. Yesterday's baseline has them at the same seconds. They are not inside the sampled legs, but they fill the `worst_frames` list of `PlayerBuildFrameTimeRecorder`, so a real hitch cannot be seen there.
2. **With a crowd the main thread is the frame, and about 40% of it is waiting on jobs.** 8 to 9 ms at 1,000 units, 13 to 15 ms at 2,000.
3. **Mid zoom is bound by the GPU.** 11 to 13.5 ms at zoom mix 0.30 against 3 to 8 ms at every other zoom level, with or without a crowd.
4. **Spiky up close with a crowd.** The 95th percentile is 1.5 to 1.8 times the median (250 units: 11.8 median, 21.3 at the 95th).
5. **More than one fixed step a frame from 500 units** (1.1 rising to 1.8), which feeds itself.
6. **The player ends with a segmentation fault** after `# finished` is written and every module has cleaned up. New on `BigWorldBench_Body`; not seen on `BigWorldBench_MainThread`.
7. **The crowd hides in wheat.** The clones copy one citizen and clump in a field, so the crowd legs measure movement and under-measure drawing.

## 3. Job waits branch

**Measured 2026-12-09 (ledger entry 24): faster with a crowd, not yet merged.** Build `BigWorldBench_Waits` (branch `spec/main-thread-waits` at 099314b5, which holds current main) against `BigWorldBench_Body`, runs alternated.

- Crowd legs up close 20.2 to 17.2 ms (-15%), far out 25.2 to 19.1 ms (-24%). Job wait down by a quarter to a third (1,000 up close 7.9 to 6.2 ms; 2,000 mid zoom 20.0 to 10.8 ms).
- Mid zoom is unreadable in this set: in the last two runs of the evening (one of each build) every mid-zoom leg sat near 27 ms whatever the crowd size, on both builds. That is finding 3 (the GPU) getting worse over the session, probably heat. Task D1 must say whether it is.
- No-crowd legs: no change beyond noise.

**First step of this run, before wave 1:** merge `spec/main-thread-waits` into `main` (worktree `C:\Users\spenc\Documents\GitHub\Stitch_Punk_waits`; remove its `Library` junction before removing the worktree), open the Editor, and play `TestArea` and `CampLoop` once. The branch converts 18 systems from main-thread work to jobs and nobody has watched it play. Check: the player is blocked by a hostile and rolls through it, a mounted player stays on the caravan, an equipped item sits in the hand, citizens walk, fight, flee and die, minions take move orders. A system that misbehaves is reverted alone (one file each), not the branch. The baseline for wave 3 is then `BigWorldBench_Waits`, not `BigWorldBench_Body`.

## 4. How the session works

- **Director:** the Fable session. It alone touches Unity (MCP, play mode, tests, builds), git, and the ledger. It reads every agent report and decides; it does not redo an agent's work.
- **Agents, by tier.** Give the tier in every spawn (`model`), and say in the brief what tier it is.
  - **Opus** for diagnosis that needs judgement (section 5, tasks D1 to D3). Read-only: spawn as `verifier` with `model: opus`.
  - **Sonnet** for edits (`worker`) and for checking an edit (`verifier`). At most two named files an agent.
  - **Haiku** for inventories and greps (`Explore` with `model: haiku`). Read-only, returns a table.
- **Parallel by default.** Every task below marked `[parallel-safe]` is spawned in the same message as its wave-mates. A wave is gated once, when all its agents have reported: `python Tools/devloop/devloop.py gate game`, then `lint`, then the Editor compile and console.
- **Agents never use Unity MCP** and never run a build. Each `worker` runs the compile gate before its report. A capped agent is not resumed; read its diff and spawn a fresh one for the rest.
- **No two agents edit the same file in one wave.** The file lists in section 6 are disjoint on purpose; keep them that way if a task changes.
- If a second Claude session is busy on `main` (`ListAgents`), work in a worktree and agree the merge.

## 5. Wave 1: find out (all `[parallel-safe]`, read-only, spawn together)

The director first makes the inputs: open the Editor, run `ProfilerCaptureJobWaitReport.WriteReport` on `benchmark_2026-12-09_17-57-42_crowd_1000_up_close.raw` and `_crowd_1000_mid_zoom.raw` (in `%USERPROFILE%\AppData\LocalLow\DefaultCompany\StitchPunkv0\perf`), and note the report paths in the briefs.

| Id | Tier | Question | Reads | Report |
|---|---|---|---|---|
| D1 | Opus | What costs the GPU 11 to 13.5 ms at zoom mix 0.30 and not at 0.15 or 0.60? | The zoom profile and whatever switches on mix (`grep -rn "strategicMix\|zoomMix" Assets/_Scripts Assets/Shaders`), the grass and wheat far-view cards, `RenderFeatures/`, the screenshots `benchmark_2026-12-09_17-57-42_zoom_held_*.png` | Ranked suspects, and for each the one switch that would prove it in a build |
| D2 | Opus | At 1,000 units, which systems own the main thread, and which waits are left? | The two reports above, `Gotchas.md` (main-thread lookups), ledger entries 19 to 22 | Top ten systems by own time and by wait, each with file, the cause in one line, and the smallest change |
| D3 | Opus | Why is the 95th percentile 1.5 to 1.8 times the median up close with a crowd? | The per-frame times in the same captures, systems that run every Nth frame (`grep -rn "frameCount %\|EveryNth\|rateHz" Assets/_Scripts/Systems`), `UnitBodyLodSystem`, `SimulationTierAssignmentSystem`, the animation sample tick | Which work lands on the same frame, and how to spread it |
| D4 | Sonnet | Why does the player crash at exit? | `StitchPunkBuilds/bench_run18_body.log` against `bench_run17_main.log` (last 200 lines each), `%LOCALAPPDATA%\Temp\DefaultCompany\StitchPunkv0\Crashes`, anything that frees native memory in `OnDestroy` (`grep -rn "OnDestroy\|Dispose()" Assets/_Scripts/MonoBehaviours`) | The faulting module if a dump names one, else the three likeliest causes with how to test each |
| D5 | Sonnet | Why do fixed steps pass one a frame at 500 units, given the Phase 3 cap? | The fixed-step cap from Main Thread Frame Time Phase 3 (`grep -rn "FixedStep\|maximumDeltaTime" Assets/_Scripts`), ledger entry 20 | What the cap allows today and what a tighter rule would cost in simulation speed |
| D6 | Haiku | Which system files still read or write `LocalTransform` or `Movement` on the main thread? | `Assets/_Scripts/Systems` | One table: file, group, reads or writes, has `CompleteDependency` yes or no |

## 6. Wave 2: change (spawn together once wave 1 is read)

Fixed tasks, all `[parallel-safe]`:

| Id | Tier | Task | Files (only these) | Done when |
|---|---|---|---|---|
| E1 | Sonnet | The recorder ignores frames while the autopilot is saving a screenshot or a profiler capture. Add a static `BenchmarkCaptureWindow.IsOpen` set around `CaptureProfilerFrames` and `SaveScreenshot`; `PlayerBuildFrameTimeRecorder` skips those frames in every table and in `worst_frames`. | `Assets/_Scripts/MonoBehaviours/Debug/BenchmarkAutopilot.cs`, `PlayerBuildFrameTimeRecorder.cs` | A run's `worst_frames` holds no frame at a leg boundary |
| E2 | Sonnet | A second crowd layout for drawing: `-benchmark-crowd spread` places the clones on a grid over open ground in view of the camera, standing and walking in place of clumping. The clump stays the default so old tables still compare. | `Assets/_Scripts/MonoBehaviours/Debug/CrowdStressSpawner.cs`, `BenchmarkAutopilot.cs` is E1's, so the flag is read in the spawner | A screenshot of the 1,000 leg shows citizens across the view |
| E3 | Sonnet | Command-line switches the director can use to prove D1's suspects (one flag a suspect, read once at start, each turns one thing off). Written after D1 reports; the brief names the flags. | One new file `Assets/_Scripts/MonoBehaviours/Debug/BenchmarkFeatureSwitches.cs` plus the one file D1 names for each switch | Each flag changes the screenshot and nothing else |

Then one `worker` for each change the director accepts from D2, D3, D4 and D5. Rules for those:

- One system, one agent, at most two files. Two changes that touch the same file go to one agent or to separate waves.
- A job that replaces main-thread work is scheduled into `state.Dependency`, never `.Run()`. A Burst static entry point takes `in`, `ref` or `out` and returns nothing (the job-waits build failed on exactly this).
- Follow each wait to its end before claiming it is gone: removing one main-thread reader moves the wait to the next (ledger entry 22).
- Test only what can be shown to fail. Behaviour the change could break is checked in play by the director and written down as seen or not seen.

## 7. Wave 3: measure

1. Director: Editor compile and console clean, play `TestArea` once (a citizen walks, fights, dies and is knocked down: the topple now rides the body entity and has not been seen since the entity cut).
2. **Ask the owner for the go-ahead, then build.** Headless, no Editor window, Unity closed first:
   `Unity.exe -batchmode -quit -projectPath <repo> -executeMethod StitchPunk.Editor.Diagnostics.BenchmarkPlayerBuild.BuildFromCommandLine -benchmarkBuildFolder C:\Users\spenc\StitchPunkBuilds\BigWorldBench_Pass2 -logFile <log>`
   Start it as its own process (`Start-Process`), not as a background shell: a background shell is stopped when memory runs short. The result lands in `build_result_BigWorldBench_Pass2.txt`. A Burst error only shows here, in the build log.
3. Three runs of the new build and three fresh runs of the baseline, alternating, computer left alone, with two minutes idle between runs (mid zoom drifted upward across back-to-back runs on 2026-12-09):
   `StitchPunk.exe -benchmark -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -job-worker-count 6 -logFile <log>`
   Then the D1 switches one at a time at the mid-zoom legs.
4. Compare averaged rows only (single legs swing 5 to 10 ms). A change that does not move its number is reverted. Ledger entry with the table, what was kept, what was reverted, and what was not seen.

## 8. Rules

- Never bring Unity to the front. No `.cs` edits in play mode. No `var`, no single-letter names. Compile gate and lint after every `.cs` change; exit 2 from the gate is not a pass (after a player build the gate reports unavailable until the Editor has compiled once).
- A build queued from the Editor through `delayCall` does not start while Unity is in the background unless `BackgroundEditorPump.KeepAwakeForMinutes(30)` is called first. Prefer the headless build.
- Memory: the machine has 32 GB and Unity takes 10 to 12 after a few play sessions. Before a build, close the Editor or stop its two idle `AssetImportWorker` processes. Do not close Rider.
- Commit by explicit paths, never `git add -A`. The index holds the owner's staged deletions under `Vault/Captures/`; leave them.
- Out of scope: real body art, design parts on citizen pieces, toolkit editor UI. Those are tracked in `UnitPartSheets_System.md`.
