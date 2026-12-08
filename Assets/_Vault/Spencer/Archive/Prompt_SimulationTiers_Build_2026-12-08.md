# Prompt: build Simulation Tiers + World Interactions (next session)

Paste this into a fresh session.

---

You are the orchestrator for `Assets/_Vault/Tasks/Plans/SimulationTiers_Build.md`. Read its section 1 list in
order first; the design and the owner's words are in `SimulationTiers_System.md` beside it.

**State on 2026-12-08:** nothing is built. Both documents are written and every type and file name in the
build spec's section 2 was checked against the code that day.

**The owner has settled:** tiers by zoom and distance with a capped number of full brains; story NPCs
(immortal, mostly still), a few hero units with a home and a job, everyone else recycled filler with a
re-rolled look; roles such as shopper and fisherman with per-district quotas the city fills by itself; a dead
hero is replaced after about two days and its family moves out and is replaced whole; a family member who
sees you kill one of theirs turns hostile; a zombified relative makes them panic; the camera pulls in only for damage to the player or the caravan (about three melee hits or one bullet), never minions; the cap on full brains is a budget weighted by brain complexity and minions hold no slot; humans can form an angry mob (one horde on a flow field with a small swapped-in brain) that storms the player out of town (Wave 7b). "It doesn't need to be a
perfect simulation." Do not re-ask any of it. The remaining open questions are built as settings on the
recommended values (build spec section 3).

**Work, in order:**

1. `ListAgents`. If a peer session is on main or using the Editor, agree Editor use and work in a worktree
   (`/worktree-run`).
2. **Wave 0, measure.** 300 citizens, normal and far view, per-system times into `Performance.md` and the
   build log. This decides whether Wave 4 and tasks T3.7 and T3.8 are built. No game code in this wave.
3. **Waves 1 to 7b** as written (7b, angry mobs, opens with a `verifier` task whose findings can re-scope it). One `worker` per task, at most two files each, the pinned surface from
   section 4 pasted into its brief, `python Tools/devloop/devloop.py gate <assembly>` before its report. Every
   `[P]` task in a wave is spawned together. Gate once per wave, run the wave's fixtures, prove each new
   fixture fails with its fix reverted, commit with explicit paths, push.
4. **Wave 8.** Build the market street scene, run the counted checks, full suites once, retire both specs to
   `Tasks/Verification/` with `verify-simulation-tiers.md`.
5. After every wave add to the build log (section 9): numbers, deviations, anything cut. Wave 7 may be cut if
   the horde API fights back; say so in the log.

**No owner stops.** Everything the owner should look at (tier markers while zooming, a vendor at a stall from
the far view, a hostile running in and the camera easing back, a family moving out) goes into the verify
checklist at the end.

**Standing rules:** root `CLAUDE.md`; read the folder note in `Assets/_Vault/Memories/Code/` before editing;
Sonnet `worker` and `verifier` subagents only, none on Unity MCP; never bring Unity to the front; no `.cs`
edits while Unity is in Play mode; never run a player build; a spec and code conflict is logged and raised,
not quietly re-specced.
