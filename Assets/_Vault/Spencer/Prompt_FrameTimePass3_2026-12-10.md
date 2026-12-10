Run the Frame Time Pass 3 spec: `Assets/_Vault/Tasks/Plans/FrameTimePass3_Run.md`. You are the director; the work is done by smaller agents (Opus for diagnosis, Sonnet for edits and checks, Haiku for greps), in parallel wherever the spec marks a task `[parallel-safe]`. State the tier in every spawn.

**Read first:** the spec in full, ledger entries 26 and 28 in `Tasks/Plans/BigWorldPerformance_Run_Ledger.md`, `Memories/Code/RULES.md`, `Gotchas.md`.

**Order:**
1. Phase 0: write the wait attribution report and run it on the two captures named in the spec. Show me the two tables and a short list of what you will change and what you will not.
2. Phase 1: spawn the changes the tables point at in one message; gate once for the wave; play-check each changed system in `TestArea`.
3. Phase 2: close Unity, build headless and run the alternating benchmark set (you have my go-ahead for the build), keep or revert by the rule in the spec, write ledger entry 29, and give me the frame rates for every view and crowd size.

**Rules that matter:** never bring Unity to the front; only you touch Unity, git and builds, agents never do; no two agents edit one file in a wave; a change that does not move its number is reverted; commit by explicit paths and leave my staged Captures deletions alone; launch the build detached as the spec says; do not close Rider. Stop when the goal is met or the spec's "done when" is reached; do not start the zoom-in menu.
