# Prompt: build Unit Part Sheets (start with U0 and Phase 1)

You are the orchestrator for `Assets/_Vault/Tasks/Plans/UnitPartSheets_System.md`. Read it in full first.
Decisions UPS-D1 to UPS-D7 are settled; do not re-ask them. Section 12 is the build log: add to it after
every phase.

## What exists

- `Assets/Shaders/Units/MergedHead.shader`, `Assets/_Scripts/Editor/ContentAuthoring/MergedHeadBuilder.cs`,
  `Assets/Models/Units/MergedHead/`, `Assets/Materials/Units/MaleMergedHead.mat`: the fixed one-view head,
  live on `Assets/Prefabs/Units/MaleCitizen.prefab` (15 entities a citizen). History: section 9 of
  `Tasks/Plans/CitizenEntityLayout_System.md`. Shader note: `Memories/Code/Shaders.md`, last section.
- Art source: `Assets/Prefabs/Units/Visuals/MaleHead.prefab` and the sheets in
  `Assets/Textures/Units/Arrays/`. **Open the sheets and look at them before designing anything** (spec 4.0).
- Tools: `UnitMotionCapture` (motion sheets), `UnitEntityLayoutDump`, the 500-citizen profile recipe (in the
  Citizen Entity Layout log).

## Do, in this order

1. `ListAgents`; if a peer is on main, work in a worktree and agree Editor use.
2. **U0 probe.** Open the Flipbooks and Assemblies tabs as built, capture both at docked size, read their
   code. Write one page in the build log: can Assemblies hold the part list and per-view posing, or is a
   sibling tab in that position needed. No UI code before this is logged.
3. **Phase 1 + U1.** `PartSheet.shader`, `PartSheetSet`, the builder, the layout table (settle UPS-Q3 with
   a probe), and the sheet description UI in Flipbooks. Gate: the citizen head picture matches today's
   within the measured 1.3%; motion sheets unchanged.
4. Stop and report before Phase 2. Phase 2 needs me to pose views, and UPS-Q1, Q4, Q5, Q7 answered.

## Rules for this run

- The workflow is the product (UPS-D7, spec 7A). Every authoring step lives in a toolkit tab in
  left-to-right order. Thumbnails, not slice numbers. Direct manipulation first, panels second.
- Editor UI is built to `Docs/AnimationToolkit/EditorStyleGuide.md` (R01-R22): brief names the rule ids,
  before and after captures of every touched tab, and you judge by reading the captures.
- The six views use the same quads, moved, flipped or hidden. Each part has its own number of drawings.
  Slice = look, state, drawing (spec 4.2). Never assume four views a part.
- Root `CLAUDE.md` rules apply: read the folder note before editing; Sonnet `worker` / `verifier`
  subagents only, at most two named files each, none on Unity MCP; compile gate after every `.cs` change;
  no `.cs` edits in Play; never run a player build; commit with explicit paths and push after each phase.
- Do not merge the body groups (Phase 6) and do not fold Eyes, Mouth or eyebrows into the head yet
  (Phase 4, needs the A116 toolkit spec first).
- After each phase: layout dump, profile, motion sheets, log, commit, push.
