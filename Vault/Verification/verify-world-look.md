---
title: Verify World Look
status: awaiting owner eyes
created: 2026-12-05
area: Terrain
---

## Goal
The World Look run closed with the look accepted at round 37 (Edges2 is the cliff standard). Spec and ledger moved to `../Completed/`. This list carries what stayed open from the run and from [NaturalCliffs_System.md](NaturalCliffs_System.md) and [verify-natural-cliffs.md](verify-natural-cliffs.md). The look checks in those two files are closed as superseded.

## Seam gap A8
- [ ] World `0_-1` / `1_-1` seam at (50.0, 7.9, -60.2), on a sloped ledge: one tile's wall ends on the seam and the next starts at another height. Look at it in play and decide if it needs a fix.
- [ ] Reroll a tile 3 times (Terrain Generate tab, Reroll tile, hover, press R) and look at its seams with both neighbours.

## Ledge and caravan walks (S2)
- [ ] Walk a citizen up and down a 0.7 m ledge away from a gap. It must not snag. If it does, widen both ledge bevels to 0.6 m.
- [ ] Drive the caravan at a ledge face (it stops), then up a worn gap (it climbs, within 15 degrees).
- [ ] Low ledges (0.7 m) read as walkable with a thin dark line and a narrow apron.
- [ ] Tree cards near ledges billboard in play. If they stand edge-on, that is a scatter issue.

## Reroll time
- [ ] Time one tile reroll by hand. Last measured about 6.5 s before the parallel generator, never re-timed. Target in the spec was about 2 s.
- [ ] After a world canvas reroll in the new canvas (see `verify-terrain-workbench.md`), note the time.

## Open gates from the run
- [ ] **W4** `RandomWorld`, `CampLoop` and `TerrainWorld` rebuild with no holes (magenta check 0), no missing scripts, and units walk a ramp with zero pops. RandomWorld and TerrainWorld far views were measured (see the workbench file); a full rebuild of each was not rerun for this gate.
- [ ] **W5** Budgets: tile build 150 ms, one-tile rebuild under 1 s, Switch budgets in `TerrainBudgetCheck` green. Budgets per tier are merged with a fixture; the tile build and one-tile rebuild times are not re-timed.

## Known open, not bugs to report
- A7: no tall plateau away from a tile border on the 3 x 3, so no tall Straight or AlongCliff ramps.
- Sunken worn gaps (gaps into pits) are parked.
