Run the Frame Time Pass 2 spec: `Assets/_Vault/Tasks/Plans/FrameTimePass2_Run.md`. You are the director; the work is done by smaller agents (Opus for diagnosis, Sonnet for edits and checks, Haiku for greps), in parallel wherever the spec marks a task `[parallel-safe]`. State the tier in every spawn.

**Read first:** the spec in full, ledger entries 19 to 24 in `Tasks/Plans/BigWorldPerformance_Run_Ledger.md`, `Memories/Code/RULES.md`, `Gotchas.md`, and `Spencer/BuildPerformanceTest.md`.

**Order:**
1. Section 3: merge `spec/main-thread-waits` into main and play-check it. Revert any single system that misbehaves.
2. Wave 1: spawn D1 to D6 in one message. Read the reports; tell me in a short list what you will change and what you will not.
3. Wave 2: spawn E1, E2 and the accepted changes together; gate once for the wave.
4. Wave 3: ask me for the go-ahead before the build, then build headless, run the benchmarks, and write the ledger entry.

**Rules that matter:** never bring Unity to the front; only you touch Unity, git and builds, agents never do; no two agents edit one file in a wave; a change that does not move its number is reverted; commit by explicit paths and leave my staged Captures deletions alone. If memory runs short, stop the idle Unity import workers; do not close Rider.
