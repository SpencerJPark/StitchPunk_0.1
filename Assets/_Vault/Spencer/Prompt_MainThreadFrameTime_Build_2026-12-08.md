Build the Main Thread Frame Time spec: `Assets/_Vault/Tasks/Plans/MainThreadFrameTime_System.md`. Use the `plan-system` skill's build half. All four decisions (MT-D1 to MT-D4) are settled in section 8; do not reopen them.

**Why:** the first player build of `_BigWorld` showed the frame is the main thread, not the GPU: 14 to 18 ms with nobody in the world and about 6 ms more per 250 units. The spec removes main-thread time that buys nothing (waiting on jobs, repeated physics steps, systems with no work). Numbers and method: entry 17 of `Assets/_Vault/Tasks/Plans/BigWorldPerformance_Run_Ledger.md`.

**Read first:** the spec in full, ledger entries 14 to 17, `Assets/_Vault/Memories/Code/RULES.md`, `Gotchas.md` (the section on main-thread lookups and `CompleteDependency`), `Systems_Movement.md`, and `Assets/_Scripts/MonoBehaviours/Debug/BenchmarkAutopilot.cs`.

**This sitting: Phases 0, 1 and 2, in that order.**

- **Phase 0, measurement only.** Add to `BenchmarkAutopilot`: fixed steps per frame, and main-thread time spent waiting on jobs per system. Then fill the audit table the spec asks for in section 3.2 from the 1,000-unit profiler capture (`.raw` files from the last run are under `persistentDataPath/perf`). This confirms or kills cause C (physics running more than once a frame); say plainly which.
- **Phase 1, job worker rule (MT-D1).** `JobWorkerRule` with one detector per platform behind `FastCoreCount()`, clamped 2 to 8, logged once at start-up and written into the benchmark table. `-job-worker-count` still wins. The Editor is left alone. One EditMode test for the clamp and the fallback.
- **Phase 2, the four systems.** `PlayerMoveSystem`, `PlayerBodyBlockSystem` and `WorkstationMountPinSystem` become jobs; `ItemAttachSystem` writes into a group-end command buffer. Body-block must still land in the same frame (MT-D2).

Stop after Phase 2 and report. Phases 3 to 6 wait for the benchmark numbers.

**Rules that matter here:**

- **Do not run a player build yourself.** Each phase ends with a benchmark build; tell me when one is due and what to run (`Spencer/BuildPerformanceTest.md` has the steps), or ask for a go-ahead. Until then, compare in the Editor with the crowd ladder from ledger entry 14 and say that those numbers only rank changes.
- A phase that does not move its number is reverted, not kept. Every phase gets a ledger entry with before and after.
- Check `ListAgents` before touching `Assets/_Scripts/Systems`: the Simulation Tiers build may be running in the same folders. If it is, work in a worktree and agree the merge.
- Never bring Unity to the front. No `.cs` edits while in Play mode. Never `.Run()` a job. No `var`, no single-letter names.
- Compile gate after every `.cs` change (`python Tools/devloop/devloop.py gate <assembly>`; if it reports unavailable, refresh through the Editor and read the console). Then `python Tools/devloop/devloop.py lint`.
- After Phase 2, check in play: the player is still blocked by a hostile and still rolls through it; a mounted player does not sink through the caravan floor; an equipped item appears in the hand.
- Commit by explicit paths, never `git add -A`. Leave my staged Captures deletions and `MaleHead_SheetAssembly.asset` alone.
