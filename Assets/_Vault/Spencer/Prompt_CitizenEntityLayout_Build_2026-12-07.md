# Prompt: build the Citizen Entity Layout plan (next session)

Paste this into a fresh session.

---

You are the orchestrator for `Assets/_Vault/Tasks/Plans/CitizenEntityLayout_System.md`. Read it in full first.
Decisions D1 to D8 in section 8 are settled by the owner; do not re-ask them. Section 9 is the build log: add to
it after every phase (numbers, deviations, anything not done).

**State on 2026-12-07:** Phase 0 is done (dump tool, baseline, capacity experiment). Nothing else is built.

**What Phase 0 changed:** raising root chunk capacity from 1 to 2 did not change frame time, so Phase 1 (root
memory) is a memory saving only. Ask the owner once, before starting, whether Phase 1 is in this round or
deferred. If there is no answer, defer it and carry on.

**Work, in order:**

1. `ListAgents`. If a peer session is on main or using the Editor, agree Editor use and work in worktrees
   (`/worktree-run`).
2. Write a build spec for each phase before building it: exact file and member names, at most two files a
   worker, a fixture per task, `[parallel-safe]` markers. Phases 2 and 3 are independent and run in parallel
   worktrees.
   - **Phase 2, cheap sampling fixes** (S1, S2, S3, S5, S6): toolkit runtime only.
   - **Phase 3, cheap entity cuts** (E1 health bar on demand, E2 pooled selection ring, E3 collapse the empty
     transforms): prefab, bakers, one shader. Capture the bar and ring before and after.
3. **Phase 4, head on one texture array.** Starts with a one-citizen spike in `TestArea`, before any art moves.
   The spike must answer, in this order:
   - How does the design system apply a random ear, hair or mustache to a part entity today? (Not traced yet.
     Start at `DesignRandomizeSystem.cs`, `BodyPartInitSystem.cs`, `CharacterRigBakingSystem.cs`.) The merged
     head needs that choice as one slice number per slot on the head entity.
   - Do all variants of a slot fit one quad (same cell size and pivot)?
   - Does a two-array shader (tinted SDF shapes plus sampled colour) draw the head correctly in one call, with
     the baked depth order?
   - How is the bloody mouth switched on today?
   Then write the toolkit spec for "variant slots in a merge group" in `Tasks/AnimationPackage/` and build it.
4. After each phase: run `Stitch Punk > Diagnostics > Dump Unit Entity Layout (Play mode)` and the profiler
   recipe in the plan's section 6, log both, commit with explicit paths, push.

**Head rules already settled (D5, D6, D8):** head only, body stays four groups. Eyes and Mouth stay two
separate entities in the first pass. Three tints: hair (hair, eyebrows, facial hair), skin (head, ears, nose,
neck), bloody mouth. Every other colour is sampled from the textures. Texture arrays, not an atlas.

**Standing rules:** root `CLAUDE.md`; read the folder note in `Assets/_Vault/Memories/Code/` before editing;
Sonnet `worker` and `verifier` subagents only, none on Unity MCP; Editor UI is judged by captures; no `.cs`
edits while Unity is in Play mode; never run a player build.
