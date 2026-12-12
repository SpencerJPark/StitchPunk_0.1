# Prompt: run the Terrain Workbench

Paste this into a new session with the Unity Editor open on `Assets/Scenes/Sandbox/GrassSandbox.unity`.

---

Run `Vault/Archive/Specs/TerrainWorkbench_Run.md` from where its ledger
(`Vault/Archive/Specs/TerrainWorkbench_Run_Ledger.md`) says it stopped, through to its close. You are the director.

- Read the run spec in full, then the ledger's last three entries, then `Code/Terrain.md`, `Editor.md` and
  `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`. Read `GroundPlants_System.md` and `TerrainLook_System.md` when their track starts.
- Follow section 2 exactly: tiers, no owner checkpoints, proof by capture and by counted cost, the standing traps.
- I am away. Do not stop to ask me anything. Where a decision is open, take the default in the spec, write it in the ledger as
  decided in place of an owner call, and keep going. If a phase cannot pass its proof after three honest attempts, log what was
  tried, park that task, and continue with everything that does not depend on it.
- Append to the ledger after every merged track. Commit and push as each track merges; commit by path, never `git add -A`.
- Finish with the closing report in section 8: what was built, the cost table before and after, every decision you made for me,
  and the list of things only my eyes can close.
