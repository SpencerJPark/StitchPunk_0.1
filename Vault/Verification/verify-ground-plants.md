---
title: Verify Ground Plants
status: awaiting owner eyes
created: 2026-12-05
area: Terrain
---

## Goal
Confirm the Ground Plants work built in the Terrain Workbench run (spec: [GroundPlants_System.md](GroundPlants_System.md), ledger: [TerrainWorkbench_Run_Ledger.md](../Archive/Specs/TerrainWorkbench_Run_Ledger.md)). Counts and fixtures are green (45 fixtures). This list is what only the owner's eyes or hands can close.

## What was built
- Phases 1 to 5 and GP-D9: two trample masks (close 64 m, far 256 m), one plant table and atlas (`GroundPlantSet_Default`), one carpet material, one far-view scaling rule, per-tile palettes.
- Phase 5: ground tint by plant id, tall grass and flower plants on a new `Palette_Meadow`. Forest and Grassland palettes use the meadow grass.

## Caravan density (GP-D9)
- [ ] Scene `GrassSandbox` or a real world, play. Board the caravan. The close view has the plant density you want. The old complaint was plants thinning out when the character got into the caravan.
- [ ] Zoom all the way out on foot and in the caravan. The two views look equally full. Measured: 0.8% difference in cards, rule was 2%.
- [ ] Judge the far look. By the one rule, wheat is drawn 2.0 times larger and grass 2.9 times larger at full zoom-out. Is that right? Captures: `Captures/TerrainWorkbench_2026-12-05/33_trackG3_caravan/`.

## Trample
- [ ] Walk a line of 100 m. The trail stays visible when you pull the camera back. Never captured: the capture harness does not walk a line.
- [ ] A fast press recovers in about 2 seconds and a slow press holds longer. Seen as numbers only.

## Meadow palette (Phase 5)
- [ ] Open a world with `Palette_Meadow`. The ground under tall grass and flowers carries the matching tint and no seam shows between grass and ground.
- [ ] Tall grass and the flower plant read as plants, not as placeholders. The sprites were generated, not drawn.
- [ ] A tile with its own palette sits next to a tile with another palette without a hard colour edge.

## Plant editing (Look tab)
- [ ] Look tab, Plants: press `Blow` on a plant and watch it move in the Scene view. Not looked at.
- [ ] `New plant` from your own sprite strips, end to end, then place it on a ground layer. Not tried by hand.
- [ ] Two plants with the same name show twice with no way to tell them apart. Polish item noted in ledger entry 4. Check whether it still bites.

## Decided in place of an owner call
- [ ] Accept or change the carried defaults: GP-Q2, GP-Q3, GP-Q4 stayed on their defaults.
- [ ] Edge tufts joining the plant atlas (K4) is parked. Say if you want it.
