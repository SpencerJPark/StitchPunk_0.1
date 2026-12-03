---
title: Verify Grass Carpet + Weather Seam
status: awaiting play-test
created: 2026-12-02
area: Terrain
---

## Goal
Confirm the 2026-12-02 grass carpet and weather seam run (spec: [GrassWeather_System.md](../Plans/GrassWeather_System.md), run ledger: [GrassWeather_Run_Ledger.md](../Verification/GrassWeather_Run_Ledger.md)). Every look judgement in the ledger came from still captures and numbers; this list covers what only a person in play mode can see.

## What was built
- A weather seam: shader globals for wind and cloud shadow, a weather preset library and a blend system, applied by `WeatherShaderBridge`.
- A grass carpet: millions of cheap billboard cards filled per chunk around the camera from a baked per-tile cover grid, tinted to match the ground so they melt into it.
- Trample: units press grass and wheat down through a stamp field, and the grass springs back.
- Tall wheat (about 1.5 to 2 m) with its own sprites, bend and recovery time.
- Roads as a dirt ground layer with a smooth drawn edge, plus a Bezier handle tool in road edit mode.

## Where to look
- Scene: `Assets/Scenes/GrassSandbox.unity`, play mode.
- Menu `Stitch Punk/Terrain/Grass Sandbox/Build GrassSandbox` rebuilds the sandbox. Warning: it deletes a hand-edited road.
- Menu `Stitch Punk/Terrain/Grass Sandbox/Refresh Wheat Assets` updates wheat in place and keeps your road.
- Menu `Stitch Punk/Terrain/Grass/Rebake Grass Cover On Open Tiles` re-bakes the cover grid.
- Roads re-bake from the Terrain window, Roads panel, button "Rebake all roads" (`TerrainRoadPanel`, code `TerrainRoadBaker.RebakeAllRoads`).
- `Tools/Terrain/Grass/Generate Wheat Sprites` regenerates the wheat art. `Tools/Terrain/Grass/Apply Wheat To Farmland Palettes` has not been run.

## Checklist

### Meadow look
- [ ] The meadow is the game's olive grass tones, broken by wide low bands with jagged rows and sparse yellow-green accents. By owner decision it does not match the reference's saturated greens.
- [ ] The leaf-fan sprite is a placeholder. Judge shape only as a placeholder.
- [ ] No bare brown ground shows between cards anywhere on grass.
- [ ] Units sink about ankle deep. Units draw flat white; the owner said to ignore that.

### Wind and step
- [ ] Stand still: the grass steps at about 3 frames a second and leans visibly (0.35 strength is about 14 degrees).
- [ ] The step reads as stepped motion, not smooth sway. Only the mean-level numbers (1.4 to 2.8) were checked.

### Zoom
- [ ] Zoom in and out across near, default, far and the 70 m follow distance. Watch for cards popping in or out and for shimmer. Neither can be judged from stills, so this is the owner's check.
- [ ] Coverage holds at every zoom (seen in stills at 18, 40, 57 and 70 m).

### Clouds
- [ ] Cloud shadow drifts over the ground. Never captured in play, so it must be checked.
- [ ] The same shadow falls on cliffs. Never captured.
- [ ] The same shadow falls on units. Never captured; the Cel includes were changed late (task C8).
- [ ] The same shadow falls on water. Never captured.
- [ ] The strategic proxy (`PaintedStrategic`) cloud pattern may sit differently from the main ground (ledger P2b).

### Walking and horde
- [ ] Walk through grass: it parts and springs back in about 1.5 seconds. The single-walker result is a number only (crop difference 2.1 to 2.6), never looked at.
- [ ] March a horde across: a wide lane of short dark leaning cards. Seen in a capture (difference 5.1 to 5.5); confirm in play.
- [ ] A single walker's lane in tall wheat is mostly hidden by the standing wheat in front from the follow camera. This is expected.

### Wheat
- [ ] Wheat stands 1.5 to 2 m with tall ragged golden stalks and a straight field edge.
- [ ] Walk a circle in the wheat: a flattened disc of small dark lying cards appears (seen at 30 s in a capture).
- [ ] Hold time: it should stay flat for about 90 seconds. Measured about 66 seconds (see open items).

### Plateaus, ramps, rock
- [ ] Grass grows on the plateau top and on the ramp surface (seen in `P3_final1_ramp.png`).
- [ ] No grass stands on the cliff rock, and grass shows up to the rock edge.

### Roads
- [ ] The road is a strip of dirt ground layer with a smooth curved edge, not stair-stepped, and with a tuft strip along the edge.
- [ ] Grass comes right up to the road line with no cards on the dirt.
- [ ] Drag a knot: it follows the mouse and re-bakes on mouse-up (the owner confirmed dragging works after the fix).
- [ ] Tangent handles are mirrored by default. Ctrl-drag a handle to break the mirror.
- [ ] Double-click a knot to toggle corner and smooth.
- [ ] Drag a segment to bend it.
- [ ] Click the line to insert a knot without changing the shape.
- [ ] Width squares at the selected knot resize the road between 1.5 and 12 m.
- [ ] No gesture here has been tried by anyone but the owner.

### Caravan and cameras
- [ ] The carpet is present from inside the caravan and at the 57 m vehicle camera. Inferred from a 70 m still only; never checked inside the caravan.
- [ ] Grass in the Scene view outside play mode. Never checked.

### Weather
- [ ] Change the preset from calm to storm. Grass, wheat, tufts and trees should all respond and clouds should speed up. Never exercised in play.
- [ ] A scene needs a `WeatherShaderBridge` or `_StitchWind` stays zero and nothing sways. The sandbox builder places one; no real scene has one.

## Known open items
- Budget (H4) is not resolved. In `P5_p5_budget.txt`, taken in Editor play mode on a development machine and never on a Switch, frame time was 23 to 42 ms with p95 up to 67 ms. Carpet on minus off was PC -10.5 ms, Deck -4.0 ms, Switch tier +1.9 ms. The noise is several times the carpet's cost, so the 2 ms rule cannot be judged. Cards at far zoom: PC 56,696, Deck 24,143, Switch 11,408. No density change was made.
- Wheat hold time is short and not resolved in the ledger. Visual press is 1.0 at 6, 30 and 60 s and 0 at 100 s. The stored value drains about 1.25 times faster than configured (0.31 at 60 s against 0.53 expected), so wheat is flat for about 66 s, not 90. A worker was on the cause when the ledger ended; no fix is recorded.
- "A flattened card is still" is not shown. Arc motion was 14.2 against a control of 9.7, and the arc includes standing wheat.
- Corpses do not press once. A dead unit keeps its stamp where it lies, a deviation from the GW-Q3 default.
- `GrassWheatSetup` was not run, so no real palette has grass cover yet (it would change `Palette_Farmland.asset` only).
- No real world has a baked cover grid. Real worlds grow no grass until their tiles are baked and `coverTileData` is filled.
- Sandbox tile coordinate zero: `TerrainTileData.coordinate` was (0, 0) on all nine sandbox tiles. It collapsed the cover grids and the height fields onto one slot. The cause is not found; a worker found the normal `EnsureTileData` path does write it. The assets were patched by hand and the builder now errors if the coordinates are not distinct. Hardening suggestion, not in the ledger: call `SaveAssetIfDirty` at `TerrainTileAssets.cs:214` (not verified).
- Generated road tufts are not the atlas edge art, so they may not match other drawn edges. The owner judges.
- Revert-to-fail proof of the three `GrassCardPlacementTests` was never done.
- Capture tool limits: popping and shimmer cannot be judged from stills. The top-down blocked-cell overlay reads 0 rows. The P1 edit-mode renders drew none of the tile scenes. Posed views far from the player may show no cards until the ring refills.
- Open question to the owner, unanswered: what "leap" meant in "explore other options like leap".
- Roads: existing profiles lose their ribbon on next bake unless set to `Ribbon`. The roads-everywhere rework (variable width along a road) was not built.

## Not verified
- The ledger has no entry for a P6 close, a weather preset play test, or a `Gotchas.md` update for the tile-scene gotcha.
