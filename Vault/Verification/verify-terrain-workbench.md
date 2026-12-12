---
title: Verify Terrain Workbench
status: awaiting owner eyes
created: 2026-12-05
area: Terrain
---

## Goal
Index of what the Terrain Workbench run left for the owner (run spec: [TerrainWorkbench_Run.md](../Archive/Specs/TerrainWorkbench_Run.md), ledger: [TerrainWorkbench_Run_Ledger.md](../Archive/Specs/TerrainWorkbench_Run_Ledger.md)). The run stopped with part of its list unbuilt. Resume from the ledger.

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
- [ ] Open `Vault/Reference/Terrain/ArtContract.md`. The slot sizes, folders and import rules were decided for you (ledger entry 1). Accept or change.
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

## Fourth sitting, 2026-12-06 (ledger entry 10; captures 90_ to 95_)
- [ ] Biome borders: open `Assets/Scenes/Sandbox/BiomeWorld.unity`, play, zoom out. Forest, meadow, grassland and farmland should meet on lobed lines, not on straight tile edges (`93_biome_border_probe/world_before_left_after_right.png`). Faint straight tone steps between two green biomes may remain: say if they bother you.
- [ ] Known and still open: from far, the farmland's gold wheat still ends on straight tile edges although the ground under it crosses the seam (`95_biomeworld_rebuilt_sitting4/far_view_in_play.png`).
- [ ] A tile shows at most two neighbouring biomes; a third is drawn with the first one's ground. Look at a three-biome corner.
- [ ] Edge pairs: guide Job 9 by hand (Look tab, Edge pairs, Save template, draw, drop the sheet, Bake again). The placeholder template gives straight chamfers (`91_edge_pair_overrides/stone_patch_default_left_baked_template_right.png`); real art is yours to draw.
- [ ] The Edge pairs card: two stacked full-width buttons per pair and the field shows the baked file, not your drawn sheet. Say if you want it tightened.
- [ ] Paint tab, `Snap to 2 m edge cells`: paint a patch and judge whether it helps.
- [ ] Rail: draw a line over a pond and into a plateau (guide Job 8). Steel rails, timber sleepers, a deck over the water, the track stopping at the cliff with a plain message (`94_rail_finish/after_sheet.png`). The rail and sleeper materials are flat unlit colours: they do not darken at night or take the grade. The deck and piers are placeholder boxes.
- [ ] Cliff look after texture compression: open `Edges2`, compare with your memory of round 37 (`90_cliff_texture_compression/Edges2_wall_before_left_after_right.png`). Memory for the three cliff textures went from 149 MB to 37 MB.
- [ ] Generated-ground clean-up (no speckle, buffer between forest and stone) is built but OFF and unseen: it needs a clean-up table set on a generation profile.

## Not built in this run
Hand corner overrides and the live case preview for edge tiles (ET-D11); a pair table per palette; K3 dropped, K4 parked; tile load hitch (P5) not re-measured; canvas gestures, band editor, Look tab jobs and FP-L Edit points not driven by hand (they need a mouse). Built since this list was first written: B2 (on the shipped edge path), B3, B4, E2, P1, R2.
