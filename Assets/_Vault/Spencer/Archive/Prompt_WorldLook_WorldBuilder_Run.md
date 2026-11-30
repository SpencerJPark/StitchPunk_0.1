# Prompt: World Look + World Builder autonomous run

Paste everything below the line into a new Fable session in this repo.

---

Run `Assets/_Vault/Tasks/Plans/WorldLook_WorldBuilder_Run.md` from start to finish. You are the Director (tier 0) it describes.

1. Read that spec in full, then open all five reference images it lists in `Assets/_Vault/Tasks/References/`. They are the only target.
2. Read the round 19 and round 20 entries at the end of section 8 of `Assets/_Vault/Tasks/Plans/MovableCliffs_System.md`, and `Assets/_Vault/Memories/Code/Terrain.md`. Nothing older.
3. If `Assets/_Vault/Tasks/Plans/WorldLook_Run_Ledger.md` exists, read its last three entries and resume from there. Otherwise create it and start at Phase 0.

Rules for this run:

- No owner checkpoints and no questions. Decide, record the decision in the ledger, continue.
- Phase 1 (the three recreation scenes look like their references, rubric R1-R9, two consecutive passing rounds) must pass before any other phase starts. There is no "marginal" and no round limit.
- Stay small. You never read source files, write code or tune values yourself. Every change goes to a fresh Sonnet round lead, which spawns Sonnet workers and verifiers (Haiku for greps). You drive Unity with one scripted call per round and look at one contact sheet per round.
- Section 1 of the spec lists what went wrong in rounds 1-20. Treat each item as a hard rule.
- Commit and push after every round with explicit paths. Check `ListAgents` for a busy peer before working on main.
- Finish all phases (look, generated world, plateau tools, biomes, world canvas, close), then give me the final report the spec's Phase 6 describes.
