---
title: Verify Natural Cliffs
status: awaiting play-test
created: 2026-11-28
area: Terrain
---

## Goal
Confirm the Natural Cliffs build (spec: [NaturalCliffs_System.md](NaturalCliffs_System.md)) reads like the owner's references
(`Tasks/References/Edges1.png`, `Edges2.png`, `Edges3.png`) and plays. Compile, the five terrain fixtures (36 pass, 1 known
Inconclusive) and the ramp hole check (10 ramps, 0 holes) are green; the last look sheet is
`Tasks/Captures/NaturalCliffs_2026-11-27/sheet_05_round2.png`. This list covers what only the owner's eye or Play can show.

## Setup
- [ ] Open `Assets/Scenes/RandomWorld.unity` (3 x 3 tiles). Enter Play once so the tile subscenes rebake.

## Look (gameplay camera, then zoomed in)
- [ ] **Cliff profile (A4):** on a tall cliff, top to bottom: ragged biome edge, light lip, bright rim line, dark cracked face,
      dark apron, ragged lower biome. No floating cream stripe, no plain grass/stone band between the rim line and the lip.
- [ ] **Edge art (A5):** the ragged line is the owner's edge-set lobes, no spikes, no obvious repeat within 16 m.
- [ ] **Low ledges (A3, Edges2 left):** 0.7 m ledges read as walkable, with a thin dark line and a narrow apron, not a heavy black outline.
- [ ] **Face darker than the top (A6):** also on Stone tops (measured 0.17-0.51 of the top's luminance).
- [ ] **Biome borders (A9):** the 2 m blockiness of forest/grass borders belongs to the Edge Tiles spec, not to cliffs. Note it if it bothers you.

## Play
- [ ] **S2, ledges:** walk a citizen up and down a 0.7 m ledge away from a gap. It must not snag. (If it does, the spec's
      fallback is to widen both ledge bevels to 0.6 m.)
- [ ] **S2, caravan:** drive the caravan at a ledge face (it stops), then up a worn gap (it climbs, within the 15-degree grade).
- [ ] **Tree cards:** the thin vertical slabs near ledges in edit mode should billboard in Play. If they still stand edge-on, that is a scatter issue, not terrain.

## Tools
- [ ] **U1 reroll:** in the Terrain Generate tab, turn on Reroll tile, hover a tile (the Scene-view outline shows), press R.
      The tile changes visibly in about 2 s and its neighbours do not move (A10, G2). Undo brings it back.
- [ ] Reroll the same tile 3 times and look at its seams with both neighbours (A8).

## Known open (not bugs to report, already logged in the spec)
- **A8:** one wall gap at the 0_-1 / 1_-1 seam, world (50.0, 7.9, -60.2), on a sloped ledge: one tile's wall ends on the seam and the next starts at another height.
- **A7:** no big tall plateau away from a tile border exists on this 3 x 3, so it has no tall Straight or AlongCliff ramps.
  Tall regions that fit no ramp are demoted to Low ledges with worn gaps.
- **Sunken worn gaps** (gaps into pits) are parked: some candidates do not straddle the pit rim, and the ramp does not drop into the pit.
- **G2:** reroll timing was last measured at about 6.5 s per tile before the parallel generator (G2d); not re-timed.
