# Stitch Punk — CLAUDE.md

## Game

**Stitch Punk** — a 2.5D real-time strategy game set in the 1900s industrial revolution. The player is a **necro engineer** who reanimates corpses as minions, manages a factory, and navigates a murder mystery. Core loop: RPG-style missions + factory building + trade management.

The world runs on **necromancy-based engineering** — "stitched together tech." Minions are Frankenstein constructs: layered, sewn-together parts. Let this steer naming and design calls.

## Folder → context note

Notes live in `Vault/Code/` and are named after the folder: `Authoring`, `Components`, `Systems`, `Data`, `Core`, `MonoBehaviours`, `Editor`, `Shaders`, `Utils`, plus `RULES` (hard conventions), `Contracts` (cross-feature request/event index), and `Gotchas` (silent-failure traps). Anything under `Systems/` not listed below reads `Systems.md`.

| Area | Note |
|---|---|
| `Systems/UtilityAISystemGroup/`, `MinionActionSelectionSystemGroup/`, `ActionSelectionSystemGroup/`, `StateMachineSystemGroup/` | `Systems_AI.md` |
| `Systems/AnimationSystemGroup/` | `Systems_Animation.md` |
| `Systems/MovementSystemGroup/` | `Systems_Movement.md` |
| `Shaders/` | `Shaders.md` (+ the `shader-edit` skill) |

Coding rules are in `RULES.md` and the root `CLAUDE.md` — not restated here.

## `Vault/`

An [Obsidian](https://obsidian.md) vault; start at `Vault/Home.md`.

- `Code/` — the per-folder notes above. `Design/` — design thinking. `Marketing/` — copy and tone.
- `Specs/` — approved specs awaiting a build. `Verification/` — built, awaiting a play-test. `Archive/Completed/` — done. `Claude/` — audits and handoffs.
- `Raw/` — unprocessed ideas; drop pasted ideas here.
- `Spencer/` — owner-only tasks and the next-session prompts still to run; spent prompts go to `Archive/Spencer/`.

**Status lives in the vault note or the task file, never in a CLAUDE.md.** This file previously carried a per-system status section that drifted 211 commits out of date and contradicted `Systems_AI.md`; do not reintroduce one.

## Where the work is

- **Active:** the DOTS Animation Toolkit — `Packages/com.dotsanimationtoolkit`, specs in `Vault/Specs/AnimationPackage/` (built amendments A55–A81 in `Vault/Archive/AnimationToolkit/`), user docs in the package's `Documentation~/`. The game runs on it: `MaleCitizen` is the one toolkit actor (`_Scripts/Editor/ContentAuthoring/`), the legacy stack is deleted, `Systems_Animation.md` is the seam note.
- **Built:** dialogue + narrative events; the AI decision/execution split with interrupts, self-defence, flee, talk, sit, pickup, minion move orders, and sound. **Camp Loop Phases 1–2** (2026-10-13, `Specs/CampLoop_System.md`): player resource ledger, revival-round field revives, deployable/mountable workstation with furnace, crafting, repair and summoning; playtest scene `Scenes/CampLoop.unity`, play checks in `Verification/verify-camp-loop.md`, never played yet. Cutscene integration (`CutsceneSystemGroup`, `Specs/CutsceneIntegration_System.md`, G1) is code-complete — start/end/camera/sound/triggers all gate a bound actor off AI and movement — but nobody has watched one play in the game yet; a ⏸ owner checkpoint is open.
- **Parked:** the factory production loop — the data layer bakes, but `ProductionSystem` and `FactoryLibraryBakingSystem` sit commented out in `Core/Unused/`; `BuildingsSystemGroup` now holds only the camp workstation systems.
