# Prompt: build A115, merged VAT groups and ragdoll

Paste this into a new session with the Unity Editor open (any scene; restart the Editor first if it has been open all day).

---

Build `Assets/_Vault/Tasks/AnimationPackage/A115_MergedVatGroupsAndRagdoll_Spec.md`. You are the orchestrator.

The goal: a citizen built from separate cutout parts costs less alive and dead. Garment pieces that share a material
become one mesh driven by a baked bone texture; a ragdolling or dead unit stays merged and holds its pose in a row of a
small runtime texture; deaths over the live-ragdoll budget play baked death clips generated from the same ragdoll.

- Read the spec in full first. Sections 1 and 2 are settled: do not re-derive section 1 and do not re-ask any MV decision.
- Before editing a folder, read its note in `Assets/_Vault/Memories/Code/` (`AnimationToolkit.md` by section, never whole;
  `Systems_Animation.md`; `Gotchas.md`).
- Call `ListAgents` first. If a peer session is on trunk, work in a worktree and agree merges with it.
- **Start with Phase 0 (section 4.2) and stop at its gate.** Measure, run the seven probes, write the numbers and your
  recommendation in section 7, and report to me. Do not start Wave 0 until I answer the go or no-go (MV-Q2). Wave X
  (citizen content) may run while you wait, because the test needs it either way.
- After the go: fix any task row a probe answer changed, then run the waves exactly as section 4.1 says. One message of
  parallel workers per wave, the brief header pasted as is, only the signatures a task needs, package gate once per wave,
  only the fixtures that wave added. Sonnet `worker` and `verifier` only, Haiku for greps, no subagent on Unity MCP, a
  capped agent is never resumed.
- Editor UI (Wave 3) follows `Docs/AnimationToolkit/EditorStyleGuide.md`: before and after captures of every affected
  tab, judged by you from the captures, never by a green gate.
- Commit after each wave with explicit paths (`A115-<ids>:`), push when a wave is green. Never `git add -A`.
- Keep section 7 of the spec as the log: probe answers, numbers, anything a worker could not do, every deviation.
- Checkpoints I have not looked at close as accepted; only stop for me on the Phase 0 gate or something game-breaking.
- At the end do Wave 5 in full: Editor pass, the kill-frame captures, the repeated measurement, both test suites once,
  CHANGELOG and version, docs and vault notes, then `git mv` the spec to `Tasks/Verification/` with
  `verify-merged-vat-groups.md`, and move this prompt to `Spencer/Archive/`.

Settled since the spec was written: the test character is `Assets/Prefabs/Units/MaleCitizen.prefab` on filler clips and
filler garment sheets; the baked death set is 8 directions x 3 variants, 1.5 s each at 30 fps.
