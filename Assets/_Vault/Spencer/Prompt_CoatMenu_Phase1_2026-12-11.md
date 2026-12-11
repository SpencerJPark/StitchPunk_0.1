# Prompt: build the Coat Menu, Phase 1 (2026-12-11)

Paste everything below the line into a new session.

---

Build Phase 1 of the Coat Menu spec: `Assets/_Vault/Tasks/Plans/CoatMenu_System.md`. Read the whole spec first, section 5a before anything else: another session is working on NPC caravan driving in this repo, so check `ListAgents` and `git status`, use a worktree on `spec/coat-menu` if a peer is on `main`, and commit only by named paths.

Phase 1 is the spike only: a grey-box `CoatStage` prefab (one flat-coloured quad per item in the spec's table), the `CoatCamera`, `CoatMenuController` with the open and close sequence (camera blend, the world slowing from 1 to 0 on unscaled time, input handed to the `Menu` map and back), the `CoatMenuOpen` component, the `OpenCoat` input action on foot and in Control Units, and the `CoatMenuMath` test fixture. No items react yet.

Keep your own token use low: you orchestrate, subagents write the code. Follow the Subagent Delegation section of `CLAUDE.md`: every edit goes to a `worker` (at most two named files each, snippets pasted into the brief, the compile gate run before its report), checks go to a `verifier`, never `general-purpose`. Run independent workers in parallel. Your own context is for the brief, the gate result and reading the captures.

All settled decisions (CM-D1 to D8) stand; do not ask about them again. Open ones (CM-Q2, Q3, Q6, Q7) use the defaults in the spec.

Done means: the compile gate passes, and there are play-mode captures of closed, mid-open and open, with the paused world visible past the coat edges, saved under `Assets/_Vault/Tasks/Captures/CoatMenu_Phase1/`. Stop there and show me the captures; they decide CM-Q2 before Phase 2 starts. Record what was built in a build log section at the end of the spec.
