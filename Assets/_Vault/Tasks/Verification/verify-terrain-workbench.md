---
title: Verify Terrain Workbench
status: awaiting owner eyes
created: 2026-12-05
area: Terrain
---

## Goal
Index of what the Terrain Workbench run left for the owner (run spec: [TerrainWorkbench_Run.md](../Plans/TerrainWorkbench_Run.md), ledger: [TerrainWorkbench_Run_Ledger.md](../Plans/TerrainWorkbench_Run_Ledger.md)). The run stopped with part of its list unbuilt. Resume from the ledger.

## Other checklists
- [ ] [verify-ground-plants.md](verify-ground-plants.md)
- [ ] [verify-terrain-look.md](verify-terrain-look.md)
- [ ] [verify-world-look.md](verify-world-look.md)
- [ ] Older owner lists still stand: [verify-terrain.md](verify-terrain.md), [verify-grass-weather.md](verify-grass-weather.md), [verify-ink-look.md](verify-ink-look.md).

## World canvas (Track C, C1 to C6)
- [ ] Open the World tab canvas and try each gesture by hand: select, reroll one tile, move, undo. Fixtures are green, gestures were not tried by hand.
- [ ] Time a tile reroll from the canvas. Never measured.
- [ ] Carried call C5-a stayed on its default.

## Rail
- [ ] Draw a rail line in the Roads tab, Rail mode, and look at it. No line has been drawn and looked at. 62 fixtures are green.
- [ ] A line that is too steep or too tight says so in plain words on the line.
- [ ] Not built: sleepers and ribbon art, viaduct meshes (only the span planner exists). Say if the placeholder is enough.

## Art contract
- [ ] Open `Docs/Terrain/ArtContract.md`. The slot sizes, folders and import rules were decided for you (ledger entry 1). Accept or change.
- [ ] Template sheets in `Assets/Textures/Terrain/_Templates/`: labels overlap on the two narrow strips (rim transition, edge fringe) and the legend covers cell 1 of the tuft template. Check whether they are fixed.
- [ ] Not migrated: `Grass/` sprites (moved by the plants work), `EdgeTiles`, `EdgeBands`, decals, cards. Reasons in `ArtContract.md` section 6.
- [ ] The contract says "high quality" for ground arrays but they use DXT1. Confirm the doc was corrected.

## Performance
- [ ] Far view, RandomWorld, play, zoom out. Was 590 SetPass and 5.0 M vertices, now 87 SetPass and 2.2 M. Check for holes and missing decals: capture default and far.
- [ ] Far view, TerrainWorld: 82 SetPass and 0.9 M vertices. Same check.
- [ ] Sun shadows cost the next big share (0.58 M vertices with shadows off). Decide if you want that pass.
- [ ] Budgets per tier are merged (400, 400, 200 grass chunks). Play on a Deck or Switch profile if you can.
- [ ] The flat-block mesh merge (P3) saved 47 of 64,625 vertices on a cliff tile and is left OFF. Say if you want it dropped.
- [ ] Carpet draw cost: 1 to 2 SetPass, triangles up to about 373 k on PC at far zoom.

## Not built in this run
B2 ground edge tiles, B3 biome gaps, B4 farmland, E2 floating-tree drape (FP-L), P1 cover grid in the tile subscene, P5 and P6 measurements, R2 hamlet and fence proof. K3 dropped, K4 parked. The designer guide hand-off rehearsal and closing report are not done either.
