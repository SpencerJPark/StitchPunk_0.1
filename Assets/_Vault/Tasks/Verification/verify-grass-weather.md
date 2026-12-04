---
title: Verify Grass Carpet + Weather Seam
status: awaiting play-test
created: 2026-12-02
updated: 2026-12-03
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
- `Tools/Terrain/Grass/Generate Wheat Sprites` regenerates the wheat art.
- Real worlds (2026-12-03): menu `Stitch Punk/Terrain/Grass/Add Grass And Weather To Open World` was run on `BiomeWorld`, `RandomWorld` and `TerrainWorld`. It applies the farmland covers, bakes every tile's cover grid, and adds the weather bridge, weather presets and the carpet. Run it again after ground or road edits. `Add Weather Presets To Open World` does the weather part alone (run on the sandbox).
- Captures from the 2026-12-03 pass: `Tasks/Captures/GrassWeather_OpenItems_2026-12-03/`.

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
- [ ] 2026-12-04, far view keeps the road and the wheat (owner: both vanished): the sandbox road is in the far-view ground and drawn 1 m wider when far; wheat keeps a quarter of its stalks at 2.25 times the size over the whole field (`zoom6/3_far`). Grass still thins to nothing. Owner to judge in motion, and whether a quarter and 2.25 are the right amounts (`farViewKeepShare`, `farViewGrowth` on the wheat cover).
- [ ] 2026-12-04, zoom out to the far view (M; every scene now builds the camera rig on start, the sandbox has its far-view ground): grass and wheat thin out card by card and grow slightly as the camera pulls back (gone at 250 m, `cardsGoneWhenPulledBackMetres`), the wheat field turns gold on the ground so it still reads as wheat from far, and the grass colour patches merge into bigger ones (`farViewTonePatchScale` 6). The camera no longer stops part way on the way in. Checked by frame log and stills (`zoom4` run: camera home exactly when the zoom value hits 0); smoothness in motion is the owner's check.

### Clouds
- [ ] No scene shows cloud shadow yet, and that is a look call for the owner: cloud strength, size and base speed live on a `TerrainGradePreset`, the sandbox's `TerrainGrade` object has no preset, and no real world has a grade object at all. All three presets (`Grade_DuskOlive`, `Grade_NightBlue`, `Grade_RainGrey`) have cloud speed 0, so their clouds stand still whatever the weather says. Pick a grade for each scene and give it a cloud speed (about 2 m/s was used for the check).
- [x] 2026-12-03, play, with a play-only copy of DuskOlive (strength 0.6, speed 2 m/s), nothing saved: the shadow drifts over ground and grass (`clouds_wide_a/b`), and a same-frame on/off pair in RandomWorld shows the cloud term on the river water, the rock banks and tree cards. On the plateau wall face the change over 17 s was small.
- [ ] On units: not judgeable, units still draw flat white.
- [ ] The strategic proxy (`PaintedStrategic`) cloud pattern may sit differently from the main ground (ledger P2b).

### Walking and horde
- [ ] Walk through grass: it parts and springs back in about 0.5 seconds (1.5, then 1, then 0.5 at the owner's request, 2026-12-04). The single-walker result is a number only (crop difference 2.1 to 2.6), never looked at.
- [ ] March a horde across: a wide lane of short dark leaning cards. Seen in a capture (difference 5.1 to 5.5); confirm in play.
- [ ] A single walker's lane in tall wheat is mostly hidden by the standing wheat in front from the follow camera. This is expected.

### Wheat
- [ ] Wheat stands 1.5 to 2 m with tall ragged golden stalks and a straight field edge.
- [ ] Walk a circle in the wheat: a flattened disc of small dark lying cards appears (seen at 30 s in a capture).
- [ ] Hold time: it should stay flat for about 90 seconds. Measured about 66 seconds on 2026-12-02; on 2026-12-03 the stored value read 0.94 at 10 s and 0.89 at 19 s, which is slower than configured, so time it by eye.
- [x] 2026-12-04: lying wheat keeps the direction it fell in when walked over again (owner report: it swung round). Field probe in play: a press along +X then a second press along +Z at the same spot left the held direction at (1, 0) while the grass direction became (0, 1). It lets go as it stands back up. Not yet watched on the wheat itself by the owner.
- [x] 2026-12-03: flattened wheat lies still. Two frames 9 s apart: lying wheat changed 0.00, standing wheat beside it 18.25 (`wheat_flat_0`).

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
- [x] 2026-12-03: grass draws in the Scene view outside play mode (168,258 cards in 360 chunks, `sceneview_editmode_grass`).

### Weather
- [x] 2026-12-03, play: a `WeatherChangeRequest` for Storm blended over 4 s and reached the shaders (wind 0.35 to 0.9, direction 20 to 60 degrees, cloud scale 2.5 / 3). It could not have worked before: there was no weather library asset, no `WeatherAuthoring` in any subscene, and `WeatherLibrarySO` shared a file with `WeatherPresetSO`, so its asset saved without a script. All fixed; presets are in `Assets/ScriptableObjects/Weather/` with starting values to tune.
- [ ] By eye: grass, wheat, tufts and trees all lean harder in Storm (`weather_1_breezy`, `weather_2_storm` show only a small change in the grass at the bottom of the frame).
- [ ] Nothing in the game asks for a weather change yet; there is no trigger, clock or debug key.

## Known open items
- Budget (H4) is still not resolved, with a better probe. `GrassLookCapture.BeginBudget` now alternates short carpet-on and carpet-off blocks, rotates the three tiers inside every round, and compares busy main-thread and render-thread time, because the Editor's whole frame is pinned to the display refresh (16.6 ms) and showed nothing. Result, Editor play on the development machine, 8 on/off rounds per tier, median [lowest .. highest]: at the default zoom (`P5_r4_tiers_interleaved_budget.txt`) PC tier 16,655 cards main thread +1.72 [-1.97 .. 4.18] ms and GPU +1.12 [-0.62 .. 1.99] ms; Deck 10,804 cards +1.00 [-2.30 .. 6.03] and +0.36 [-1.09 .. 2.75]; Switch tier 6,483 cards +0.71 [-1.72 .. 3.36] and +0.25 [-1.19 .. 1.89]; render thread under 0.25 ms on every tier. At far zoom (`P5_r3_busy_threads_budget.txt`, 56,696 / 24,143 / 11,408 cards, tiers run one after another so the machine's drift is in the numbers) the medians were 1.14, 0.74 and 2.58 ms main thread. The medians sit under the 2 ms rule at the default zoom and the cost falls with the card count as it should, but every range still crosses zero, so this is a hint, not a pass. r4 ran at the default zoom rather than far zoom (45 chunks on every tier); why the far zoom did not hold that run was not looked into. No density change was made. A device or a standalone build is the only way to close this.
- Switch float filtering: the trample field stays full float (half float cannot hold a 90 s recovery). `GrassTrampleFieldRenderer` now asks the GPU whether it can blend float texels and falls back to point sampling with one warning if it cannot (press edges go blocky at about 0.25 m instead of the press vanishing). Never run on a Switch.
- Corpses now press while they are thrown and once more where they come to rest, then let the grass stand (`GrassTrampleCollectSystem`, fixture `GrassTrampleCollectSystemTests`, shown to fail without the fix). Not watched in play: killing a unit by hand did not go through the real death path.
- Real worlds have grass, with three limits. One carpet reads ONE palette, so every biome grows the farmland covers (meadow on the grass layer, wheat on special 1). The carpet holds a reference to every tile's `TerrainTileData` (about 1.1 MB each), which is fine in the Editor and wrong for a streamed build: bake the cover grid into the tile subscene, like the height field, before a player build. Only `BiomeWorld` and `RandomWorld` were looked at in play (cards present, 18,318 and 14,113 around the camera).
- Sandbox tile coordinate zero: cause still not found. Tried 2026-12-03: delete a folder, recreate the asset at the same path, set the coordinate, import a PNG beside it, `Refresh`, force-import the asset itself; the coordinate survived every step. `EnsureTileData` now sets the coordinate before `CreateAsset`, so the first file on disk already has it, and the builder still errors if coordinates are not distinct. A rebuild also deletes the hand-edited road: use the in-place refresh and re-bake menu items.
- Road edge tufts are still generated, not the atlas edge art. Using the drawn art needs a coordinate ALONG the road edge (the road distance field only knows distance from it), so it is a baker and shader change, and the carpet's cards cover most of the strip anyway. Owner call whether it is worth it.
- Chunk bounds and a lying stalk: settled by reading the code. Bounds are padded by 3 times the largest card side on every axis (`GrassCarpetRenderer`), and a lying stalk reaches at most one card height.
- Popping and shimmer on zoom cannot be judged from stills. Still the owner's check.
- Test fixtures: the three `GrassCardPlacementTests` were shown to fail (seed ignored, disabled layer ignored, thinning removed, one failure each) and pass again.
- Two `Quad` objects in `GrassSandbox` have no material and draw magenta (at about (9.6, 1.2, 12.8) and (-2.2, 2.7, 8.2)). A magenta bar also sits at the top left of every game-camera capture in the sandbox and in BiomeWorld. Neither is from this work; not touched.
- The Editor log fills with `Assertion failed on expression: 'IsNormalized(dir, 0.0001f)'` while the sandbox is open (thousands of lines, from before this pass). Source not found.
- Capture tool limits: the top-down blocked-cell overlay reads 0 rows. The P1 edit-mode renders drew none of the tile scenes. Posed views far from the player show no cards until the ring refills.
- Open question to the owner, unanswered: what "leap" meant in "explore other options like leap".
- Roads: existing profiles lose their ribbon on next bake unless set to `Ribbon`. The roads-everywhere rework (variable width along a road) was not built; rivers have it (below).

## River handles (2026-12-03, logic checked in the Editor, no gesture tried by hand)
Terrain window, Water tab. Notes in `Memories/Code/Terrain.md`, "River handles".
- [ ] Click a river in the Scene view: it shows its line, its two bank lines, a dot at every knot and two square handles.
- [ ] Drag a knot: the river follows; the water and the rock banks re-bake on mouse-up, not during the drag.
- [ ] Click a knot, then drag a square: the river widens or narrows at that knot only (1 to 60 m), with the width in metres beside the handle while dragging.
- [ ] Shift-drag a square, or drag one with no knot selected: the whole river scales.
- [ ] Drag the line to bend it, click the line to add a knot, double-click a knot for corner or smooth, Ctrl-drag a tangent to break the pair, Shift+click the ground to extend, Del to remove a knot.
- [ ] Undo after a width drag and after adding a knot restores both the shape and the widths.
- [ ] "Use profile width" in the panel drops the per-knot widths.
- [ ] On `RandomWorldRiver` (13 knots, 448 m, rock banks): the channel plateau re-traces to the new width. Its tiles must be open, or they are listed as needing a rebake.
- [ ] The Water panel still uses the old plain layout, not the card layout of the Roads tab; only two rows were added (`waterpanel_before`, `waterpanel_after_river`).

## Not verified
- The ledger has no entry for a P6 close, a weather preset play test, or a `Gotchas.md` update for the tile-scene gotcha.
