---
title: Verify Terrain Look
status: awaiting owner eyes
created: 2026-12-05
area: Terrain
---

## Goal
Confirm the Look tab and biome noise bands built in the Terrain Workbench run (spec: [TerrainLook_System.md](TerrainLook_System.md), ledger: [TerrainWorkbench_Run_Ledger.md](../Archive/Specs/TerrainWorkbench_Run_Ledger.md)). Fixtures are green. This list is what only the owner's eyes or hands can close.

## What was built
- L1 and L2: the Look tab with a palette picker, eight rows, detail cards, plant rows, wind and weather presets, health rows with `Fix`, palette per tile, stale badge on the World tab.
- B1: biome noise bands, proven with a meadow test biome (grass band, flower band, raised band). Test world built in 123 s.
- E1 and E4: six old panels rebuilt on the shared skeleton; menu clean-up, every terrain item except the editor and world creation is under `Stitch Punk/Terrain/Dev/`.

## Look tab (Terrain Editor window)
- [ ] Open the Terrain Editor, Look tab. Swap a ground texture with the slot field. The open tile changes by itself and the palette re-bakes in a few seconds.
- [ ] Change a colour tint. It shows on the tile at once. Press `Update look` with stale tiles listed. About 7 s for 8 tiles.
- [ ] Check the tab at 380 pt and 760 pt wide. Captures: `Captures/TerrainWorkbench_2026-12-05/22_*`, `23_look_tab_L1_rework`, `24_look_tab_L2`.
- [ ] The window footer clips at 380 pt (ledger entry 3). Check whether it still does.
- [ ] The World map is wider than a 380 pt dock and scrolls sideways (entry 4). Decide if that is acceptable.
- [ ] Water tab: Create and Selected cards stack full-width buttons. Props tab is still titled "Scatter" in code.
- [ ] Wind and weather rows show friendly names and an icon after the polish pass. Look at both.
- [ ] Menu `Stitch Punk/Terrain/Dev/`: nothing you use daily was moved out of reach.

## Biome bands
- [ ] Open the meadow test world. Captures: `Captures/TerrainWorkbench_2026-12-05/25_look_tab_biomes/`. The grass band, flower band and raised band read as different ground, not noise.
- [ ] Change a biome recipe in the tab and rebuild. The change is visible in the world.
- [ ] Not built: `Apply to biome` (needs the region's generation profile). Say if you want it.

## Decided in place of an owner call
- [ ] TL-Q3 default: an edit changes every world that wears the palette. Accept or change.
- [ ] Carried defaults: TL-Q5, TL-Q6 stayed on defaults.
- [ ] Ground arrays use normal compression (DXT1), not the contract's "high quality". Accept.
- [ ] Palette tints were reset to white. Paint tab swatches now read white until they show the fill's average colour.
- [ ] `Assets/EdgesTest2.png` is tagged as colour but holds data. Left alone because retagging changes the look. Decide.

## Hand-off test
- [ ] Follow `Vault/Reference/Terrain/DesignerGuide.md` yourself, one job from the guide, with no help. The guide's rehearsal by a fresh agent is not the real test.
