---
status: BUILT as far as the Terrain Workbench run took it (truth pass 2026-12-06). B1-B7, C1-C6 (world canvas, per-tile reroll re-runs water, roads, cover, props, decals) and the B3 biome gaps are merged: third biome in a tile, far-view border mask, the neighbour palette's real ground and plants drawn inside a lobed border, and (2026-12-06) the plant ground tone following the biome under the pixel. Open and listed in Tasks/Verification/verify-terrain-workbench.md: canvas gestures by hand, a tile shows at most two neighbour biomes, ink and fringe fallback paths ignore Special 1 and borders. Ready to retire to Verification after the owner's pass.
task list: Tasks/Plans/TerrainWorkbench_Run.md (this file is a decision and findings archive)
owner answers: Spencer/Prompt_WorldGeneration_Handoff_2026-11-29.md (section "Owner answers 2026-11-30") and the chat of 2026-11-30
read first: Memories/Code/Terrain.md section "World generation"; Tasks/Plans/MovableCliffs_System.md MC-D11; Tasks/Plans/WorldLook_WorldBuilder_Run.md sections 6-7
captures: Tasks/Captures/WorldBuilder_<date>/NN_<what_it_shows>.png
names verified against: main at 5c7c54f2 (2026-11-30). If a name has drifted, grep and note it in the log at the bottom.
---

# World Builder

## Context

The generators already build a world with plateaus, ramps, ponds and a rock-banked river (`TerrainRandomWorldBuilder.BuildRandomWorld(5, 20261132)`),
and the plateau brush makes ordinary `TerrainPlateau` objects under the owner's height rule. The owner tested both on 2026-11-30.
This spec is everything that came out of that test plus the three tool areas the owner asked for: plateau handles, biomes and the
world canvas.

Rules that hold for every phase:
- The cliff look accepted at round 37 (scene `Edges2`) is the standard. Do not restyle it. Judge any wall change by a zoomed crop
  from above AND a low side camera.
- Everything a generator makes stays an editable object with a `TerrainGeneratedMarker`; a hand edit locks it; a locked object
  survives regeneration.
- Editor UI follows `Docs/AnimationToolkit/EditorStyleGuide.md` (audit R01-R22). The owner points at the world first, panels
  second. Every UI task has a before and after capture of the affected tab; a task without a capture is not done.
- A capture taken right after a stroke or rebuild can show holes where walls are. Wait a few seconds with Unity focused, then capture.
- This is editor tooling. There are no new ECS systems, so the usual entry-pattern and system-group questions do not apply.

## Skills Needed

None of the `dots-*` scaffolding skills. `ui-uitk` for the canvas window and biome inspector. Tests are EditMode fixtures in
`Assets/_Scripts/Tests/Terrain/` (see the `dots-test` skill for the project's test gotchas).

## Phase 1: fixes from the test pass

Each task is independent unless it says otherwise. [parallel-safe] marks tasks that touch disjoint files.

**F1 River runs dry on the mountain.** One stretch of RandomWorld's river coming down the mountain shows a channel with no water.
- Find it first: walk `TerrainRiver` points of the built world and log every point where the water level is under the bed or the
  ribbon is under the finished ground. The suspects are (a) the stretch before `FirstGentleRiverPointIndex`, where no bank channel
  is made and the profile's `leavesTerrainUncarved` means nothing carves a bed, and (b) a mountain stamp applied after
  `LowerIntoRiverValley` in `TerrainProceduralGenerator.AnalyticHeightAt`.
- Fix the cause found. If it is (a): the steep stretch gets a carved bed (do not leave it uncarved there) or the river's visible
  start moves to the first point where water can sit. ← DECISION F1-a (pick from the measurement; default: carve the steep stretch)
- Test: extend `FinishedGroundAlongEveryRiverNeverRisesDownstreamAndTheRiverReachesTheWorldEdge` so it also asserts water level is
  above the bed at every river point for seeds 20261132 and two others. Revert the fix and watch it fail.

**F2 Roads stop at both banks (owner, 2026-11-30).** Today `TerrainRandomWorldBuilder` leaves a 6 m level gap in the bank channels
at each road crossing (`crossingFractions`, `gapHalfLength`), so the road runs across on built-up land. The owner places bridges by hand.
- Remove the crossing gaps: bank channels run unbroken through a crossing.
- Split each generated road at a river: the road object ends `RoadEndClearanceMetres = 3` short of the bank's rim on each side.
  Two road objects (or one road with a break, whichever `TerrainRoad` already supports; grep before choosing). The road mask must not
  paint across the channel.
- `TerrainWorldRecipeBuilder` keeps recording where each crossing is (`recipe.riverCrossings`: world point + road direction) so a
  later bridge tool, and the owner, can find them. No bridge object is made.
- Test: for three seeds, no road polyline point lies inside a river bank channel outline or within the clearance of it.
- Capture: one crossing from above and from a low side camera.

**F3 Ramp sides.** A ramp's two side faces have no rim cap and show vertical streaks.
- The side faces of a protruding ramp are walls of varying height (0 at the foot to the plateau height at the top). Build them
  through the same wall path as plateau walls (`TerrainSurfaceTileMeshBuilder`: wall, rim cap, foot strip), so one rock runs from
  foot to over the edge of the ramp surface. Height varies along the side; the formation scales by height as on every wall
  (owner rule: one rock formation for all walls).
- Judge against Edges2 by rim zoom and low side camera. Capture before and after on RandomWorld's `Mesa_0` ramp.

**F4 Ramps that run along the plateau wall (owner: "those will actually be more common").** [depends on F3]
- New ramp kind on `TerrainRamp`: `TerrainRampKind { Outward, AlongWall }` (default Outward keeps every existing ramp unchanged).
  An AlongWall ramp starts at `alongEdge01` on `controlEdgeIndex`, hugs the plateau's detailed outline for `runMetres`, and climbs
  from the ground to the top over that run. It is `widthMetres` wide measured outward from the wall. Its outer side is a wall
  (F3); its inner side is the plateau's own wall.
- Direction along the outline: `runsClockwise` bool. The surface is ground (units and nav walk it), same as the outward ramp.
- `TerrainSurfaceField` gets the ramp's footprint as a strip offset from the outline; height at a point is the fraction along the
  run times the plateau height. Where the outline bends, the strip follows it; clamp the run so the strip never wraps past a
  concave corner tighter than the strip width (shorten and log).
- `TerrainWorldLandformPlanner`: mesas and tiers get an AlongWall ramp by default (`RampRunPerMetreOfRise` stays 2.5), LowPlateau
  and Shelf keep the outward ramp. ← DECISION F4-a (default as written; owner may want along-wall everywhere)
- Tests: field height is 0 at the ramp foot, plateau height at its top and monotone between; planner still places every ramp on
  the side facing the nearest road.
- Captures: one AlongWall ramp from above, low side, and looking up the ramp.

**F5 The brush edits river channels and ponds.** `TerrainPlateauBrushCommands.IsBrushEditable` refuses both today.
- Pond hollow: a raise or carve stroke reshapes the hollow like any pit; `TerrainPondWaterFitter` already re-fits the water. A
  stroke that removes the hollow entirely also deletes its `TerrainWaterBody` (same Undo group).
- River channel: a stroke edits the channel's outline and sets its marker `locked`, so `TerrainRiverBankChannelBuilder` stops
  re-tracing it. The panel shows a "Re-trace from river" button on a locked channel (unlocks and re-traces).
- Test: stroke over half a pond leaves a smaller hollow and a water box that still covers it.

## Phase 2: plateau handles (MC-D11)

The brush owns the plain left-drag. Handles appear only on the selected plateau (owner took this recommendation); a drag that
starts on a handle moves the handle, any other drag paints. Selection stays Ctrl+Click (built) plus a plain click on a plateau
when the click is not a drag (mouse up within 4 px of mouse down, nothing painted).

- **H1 Outline points.** A dot on each `controlPointsLocal` point of the selected plateau. Drag moves it on the ground plane;
  hovering an edge midpoint shows a ghost dot that inserts a point on drag; Del on a hovered point removes it (minimum 3). Live
  preview is the outline polyline only; the mesh rebuilds on mouse up (a tile rebuild is 0.3-0.85 s).
- **H2 Height.** One arrow handle at the plateau centre, at the top surface. Drag up or down changes `heightMetres` freely (no
  snapping; owner). A pit's arrow points down. The value is shown beside the handle while dragging. Uses
  `TerrainPlateauBrushCommands.ChangeHeight`'s rule: a plateau never crosses the ground. PgUp / PgDn stay.
- **H3 Ramp.** With a ramp selected, or its plateau selected: one handle slides the ramp along the outline (`controlEdgeIndex` +
  `alongEdge01`), one changes `widthMetres`, one changes `runMetres`. An "Add ramp" button in the panel places one on the edge
  nearest the Scene view camera; Del removes the selected ramp.
- **H4 Panel.** The Plateaus panel gains a "Selected" section: name, height field, top paint toggle and layer, ramp list, Delete.
  Empty state when nothing is selected. Key hints visible in the panel (today they are declared in `TerrainTerracesPanel.Hints`;
  confirm in the capture that they render).
- Handles are drawn in the Terrain Editor's own Scene tool code (`Assets/_Scripts/Editor/Terrain/Brushes/`), not in a package
  `Editor/` folder (the lint bans `Handles.` there).
- Every edit locks the generated marker, is one Undo step, and re-anchors ramps (reuse `ReanchorRamps`).
- Owner checkpoint: H1-H3 need the owner's hand. A session cannot drive Scene-view mouse gestures; verify the commands by code and
  say plainly that the gestures are untested.

## Phase 3: biomes

Owner calls: each biome has its own palette; palettes share the same layer slots; making a biome must be easy; biomes are placed
by hand and by seed; ground between biomes uses the texture edge transitions; a cliff face across two biomes blends softly.

- **B1 `TerrainBiome` (ScriptableObject, `Assets/_Scripts/Data/Terrain/`).** Fields: `displayName`, `TerrainPalette palette`,
  `Color mapColour` (canvas swatch), `List<TerrainBiomeSpawnable> spawnables` (`GameObject prefab` or scatter entry reference,
  `float densityPerHectare`, `TerrainSplatLayer[] allowedLayers`, `float minSpacingMetres`, `float clusterStrength01`),
  `TerrainBiomeGroundMix groundMix` (share of each slot + patch size), `TerrainBiomeLandformMix landformMix` (mesas, tiers, low
  plateaus, ponds per square kilometre). Assets in `Assets/Terrain/Biomes/`.
- **B2 Shared slots plus two spare.** `TerrainPalette` keeps `dirt, grass, forest, stone` and gains `special1, special2`
  (`TerrainPaletteLayer`, unused by default). `TerrainSplatLayer` gains the two values. Edge-transition sets exist per pair of
  slots, so a biome only needs art for pairs it uses. Check the splat encoding has room for six layers before starting
  (`TerrainSplatCodec`); if it does not, this is the first thing to solve. ← DECISION B2-a (if six does not fit: one spare slot, or widen the mask)
- **B3 First three biomes.**
  - Forest: what generation does today, moved into a biome asset. More spawnables can be added in its list.
  - Grassland: mostly grass, an occasional single tree, ponds likely, few plateaus.
  - Farmland: mostly grass fields, pockets of trees, pockets of wheat (yellow ground in `special1`, wheat spawnable), its own
    tree set when the owner supplies one (until then the Forest trees at low density).
- **B4 Where biomes are.** `TerrainWorldMap` (Phase 4) stores one biome per cell. Until the canvas exists, the seed picks: a
  low-frequency noise per tile chooses among the profile's biome list. Generation reads the biome at a world point through one
  function, `TerrainBiomeLookup.BiomeAt(worldXZ)`, with a blend weight toward the neighbouring biome inside
  `BiomeBlendBandMetres = 24` of a cell border; the border is warped by noise so it is a lobed line, not a straight tile edge.
- **B5 Ground across a border.** Each tile's material uses one palette today. Options: (a) a tile on a border bakes a second
  palette and a biome mask, the shader picks per texel and draws the existing edge transition along the mask boundary; (b) borders
  only ever fall on tile seams. The owner asked for edge transitions between biomes, and (b) gives straight seams, so (a).
  Measure the shader cost on the Switch budget first. ← DECISION B5-a (default (a))
- **B6 Cliff across a border.** The wall mesh carries the biome blend weight per vertex; the cliff shader lerps the two biomes'
  cliff textures by it over the blend band (soft blur; owner). Geometry does not change (one rock formation for all walls).
- **B7 Making a biome is easy.** (2026-12-05: absorbed by `TerrainLook_System.md` TL-D8/D9, noise bands and a test tile; build it there.) "New biome" in the Generate tab: name it, pick or duplicate a palette, drag spawnables into a
  list with a frequency slider each, see a 100 m preview tile regenerate. List on the left, detail on the right.
- Tests: `BiomeAt` is deterministic per seed; spawn density per biome lands within 20% of `densityPerHectare` on a flat test
  tile; a border tile's mask matches `BiomeAt` on both sides.
- Captures: one tile of each biome; one border from above; one plateau that straddles a border from a low side camera.

## Phase 4: world canvas

Owner calls: one cell per 100 m tile, a visible grid, paint biomes and drop features then Generate, click a tile to jump to it,
reroll and regenerate selected tiles, locked objects survive, world size is not fixed.

- **C1 `TerrainWorldMap` (ScriptableObject, one per world).** `List<TerrainWorldMapCell>`: `Vector2Int coordinate`,
  `TerrainBiome biome`, `uint seedOffset` (changed by a reroll), `bool exists`. Plus the feature list the recipe is built from:
  mountains, river source and exit, camp, locations. `TerrainWorldRecipeBuilder.Build` takes the map instead of inventing
  everything from the seed; with an empty feature list it behaves as today.
- **C2 The canvas.** The World tab of the Terrain Editor becomes the canvas: a top-down grid, one square per tile, coloured by
  biome, with roads, river, plateaus and locations drawn over it from the scene objects. Pan and zoom. Cells keep a readable size
  from one tile to the whole world.
- **C3 Gestures.** Paint a biome over cells with a brush. Click to select a cell, Shift or drag to select several. Drag in a
  mountain, river end, camp or location marker. Click-drag selected cells to move them (their tiles and objects move with them).
  "+" on any edge of the world adds a row or column of empty cells.
- **C4 Navigate.** Double-click a cell: open that tile and its eight neighbours for edit, close the rest, frame the Scene view on it.
- **C5 Generate.** Buttons act on the selection (or the whole world when nothing is selected): Generate (fill empty cells),
  Regenerate (rebuild unlocked generated objects, keep locked ones and all hand-made objects), Reroll (new `seedOffset`, then
  Regenerate). Per tile, with multi-select. A regenerated tile must still meet its neighbours: roads and rivers that cross the
  seam keep their seam points, and heights blend over the seam band. ← DECISION C5-a (how far a single-tile reroll may move a road
  or river that crosses it; default: seam points are fixed, the path between them is re-traced)
- **C6 Time.** A 5 x 5 world takes about five minutes today. Per-tile generation must not rebuild the world: measure one tile's
  regenerate and report it; target under 15 s.
- Tests: a reroll of one cell changes nothing outside it and its seam band; a locked object in a regenerated cell is unchanged;
  moving a cell moves its objects by exactly one tile.
- Captures: the canvas at one tile, 5 x 5 and 11 x 11; before and after a reroll of one cell.

## File manifest (new unless marked)

| File | Phase |
|---|---|
| `Editor/Terrain/TerrainRandomWorldBuilder.cs` (edit), `Editor/Terrain/TerrainWorldRecipeBuilder.cs` (edit) | F1, F2, C1 |
| `MonoBehaviours/Terrain/TerrainRamp.cs` (edit), `Editor/Terrain/Surface/TerrainSurfaceField.cs` + `TerrainSurfaceTileMeshBuilder.cs` (edit) | F3, F4 |
| `Editor/Terrain/Surface/TerrainPlateauBrushCommands.cs` (edit) | F5, H1-H3 |
| `Editor/Terrain/Brushes/TerrainPlateauHandles.cs` | H1-H3 |
| `Editor/Terrain/Window/TerrainTerracesPanel.cs` (edit) | H4 |
| `Data/Terrain/TerrainBiome.cs`, `Editor/Terrain/TerrainBiomeLookup.cs`, `Assets/Terrain/Biomes/*.asset` | B1-B4 |
| `Data/Terrain/TerrainPalette.cs` (edit), `Assets/Shaders/Terrain/PaintedGround.shader` + `PaintedCliffFace.shader` (edit) | B2, B5, B6 |
| `Data/Terrain/TerrainWorldMap.cs`, `Editor/Terrain/Window/TerrainWorldCanvasPanel.cs` | C1-C5 |
| `Tests/Terrain/*` one fixture per phase | all |

Paths are under `Assets/_Scripts/` unless they start with `Assets/`.

## Build order

1. F1, F2 [parallel-safe with F3]. Rebuild RandomWorld, captures.
2. F3, then F4. Rebuild RandomWorld, captures.
3. F5, then H1-H4. Owner checkpoint on the gestures.
4. B2 (slot check) before anything else in biomes, then B1, B3, B4, B5, B6, B7.
5. C1, C2, C4, then C3, C5, C6.

Commit after each numbered step with the full EditMode suite green. Update `Memories/Code/Terrain.md` as each step lands.

## Verification

At retirement write `Tasks/Verification/verify-world-builder.md` with, per phase, what to look at, in which scene, after which
action. The owner checks by hand: the brush and handle gestures, a road ending at both banks, an along-wall ramp walked by a unit,
a biome border on the ground and on a cliff, a reroll of one tile.

## Open decisions

- [x] F1-a default taken 2026-11-30: the steep stretch is carved (one channel from the source), plus the water no longer uses smoothed heights
- [x] F4-a owner 2026-11-30: along-wall everywhere, as a narrower footpath (3 m); the outward ramp is added by hand
- [x] B2-a owner 2026-12-01: six do not fit (mask is RGB, Dirt is black, only alpha is free). ONE spare slot, `special1`, in alpha: no extra
  texture or sample. `special2` waits until a biome needs it. Measure that BC7 with alpha keeps the 0.3 m edge accuracy.
- [x] B5-a owner 2026-12-01: borders run inside tiles (second palette + mask); measure the shader cost on the Switch budget first
- [ ] C5-a how far a one-tile reroll may move a crossing road or river (default seam points fixed)

Settled by the owner on 2026-11-30: roads stop at both banks; shared palette slots; own palette per biome; Farmland, Forest,
Grassland first; one cell per 100 m tile; handles on the selected plateau only; free height; locked objects survive; per-tile
regenerate with multi-select; world grows by adding empty tiles and tiles can be moved.

## Log

- [x] **Step 1 (F1, F2), 2026-11-30, commit d9e23e93.** Captures `Tasks/Captures/WorldBuilder_2026-11-30/01`-`05`.
  - F1 measured on the built world first: three dry causes. No channel for the first 38 m (water 0.5 m under uncut ground); water 0.4-0.7 m
    under the bed at 75-80 m, inside the channel, because `StampFromRiver` smoothed heights over 20 m and they fall early ahead of a steep drop;
    the road gap at 275-280 m. After the rebuild: 0 dry samples, 0.50 m of water at every sample along 448 m.
  - F2: `TerrainRoad` has no break, so a crossed road becomes two road objects. A piece shorter than 12 m is dropped (a location right on a bank
    keeps no stub). A road that only passes within 3 m of the rim without crossing is also cut there, with no crossing recorded.
  - Names drifted from the spec: `FirstGentleRiverPointIndex`, `crossingFractions`, `gapHalfLength` and `CreateChannels` are deleted
    (`CreateChannel` makes the one channel). The F1 test is a new fixture, `TerrainWorldBuilderRiverTests`, not an extension of the recipe test:
    it needs a river object and the stamp. Revert checks run for all three fixes (channel start, smoothing, road cut); each failed its test.
  - Not verified: Play mode (captures are authoring renders); the river from a gameplay camera on the steepest 40 m, where the channel is a
    straight chute and its source end is blunt with a slightly torn edge (capture 03, top); seeds other than 20261132 by eye. The rebuilt
    RandomWorld assets are not committed (the world's files were already uncommitted before this step).
- [x] **Step 2 (F3, F4), 2026-11-30, commit 497e9659.** Captures `Tasks/Captures/WorldBuilder_2026-11-30/06`-`13`.
  - F3: no code change. Ramp sides already go through the wall path (`EmitWallPiece` runs wherever the offset jumps): block relief, drawn
    formation, rim cap, foot skirt. Owner looked at captures 09 and 10 and said the ramp looks right.
  - F4: `TerrainRampKind { Outward, AlongWall }` + `runsClockwise` on `TerrainRamp`. The path is built on the plateau's own outline points
    and ends on a level landing of 4 m (not in the spec: without it the path meets the top at one point and nothing can step off).
    Planner gives EVERY landform with a ramp the along-wall kind, 3 m wide (owner). `GetRampFootprintCorners` became `GetRampFootprintOutline`
    + `AppendRampSplitEdges`.
  - Spec items not built: no "shorten and log" message (the field is built per tile, a log would repeat; `AlongWallPathLengthMetres` reports the
    real length instead). No test that a planner ramp faces the nearest road; the planner test checks the path hugs its wall, stays out of
    its own plateau and off the river.
  - Not verified: a unit walking the path in Play mode, and nav over it; a pit with an inside path (code path exists, never built in a world);
    a stacked tier whose path would overhang its parent; an outline corner tight enough to cut the path short.
- [x] **Step 3, F5 only, 2026-11-30, commit ab62fafa.** Captures 14 (pond before) and 15 (after a carve down its east half).
  - `IsBrushEditable` now refuses nothing. Tried live on `Pond_2`: the hollow halved, the water box shrank from x 207.5 to 200.4 and one
    Undo put all of it back, marker unlocked again. `TerrainPlateauBrushWaterTests` (carve half, carve all) fail with the old refusal restored.
  - Not built yet: the "Re-trace from river" button (the command `UnlockAndRetrace` exists; the button belongs to the H4 "Selected" section).
  - Not verified: a stroke on a river channel in the world (only the pond was tried); a raise stroke over a pond; a dig that merges with a
    pond; the owner's own mouse stroke. Capture 15 shows thin slivers of sky on the north-west rim, taken one call after the stroke (the
    known wall-draw delay), not re-checked after waiting.
- [x] **Step 3, H1-H4, built 2026-11-30, commit bfe63aa0. Owner tried every gesture by hand and reported "all worked" (2026-12-01): checkpoint closed.**
  - Built: `TerrainPlateauHandles` (H1 points + ghost midpoint + Del, H2 height arrow with the number beside it, H3 slide / width / run),
    `TerrainPlateauHandleCommands`, plain click selects, and the panel's Selected / Ramps / Keys cards (H4) with "Add ramp", ramp kind,
    turn-round, delete, "Re-trace from river" on a hand-edited channel, and Delete behind a confirmation.
  - UI audit against `Docs/AnimationToolkit/EditorStyleGuide.md`, captures `ui_before/`, `ui_after/` (420 pt) and `ui_after_narrow/` (250 pt asked,
    the window's own minimum applies). R01: first pass clipped the ramp row text and two key hints; fixed (ramp row is two lines, hints wrap).
    R09: three sibling cards, none nested. R12: no primary action added. R13: empty state when nothing is selected. R16: blue only on the
    hovered or dragged handle and the selected ramp row. Still failing R01 and NOT mine: the Brush and Outline number fields are cut at the
    right edge at the narrow width, and the footer status ellipsizes.
  - Verified by code only: the commands (`TerrainPlateauHandleCommandsTests`, two of them revert-checked: ramp re-anchoring and the height
    limit). NOT verified: anything drawn in the Scene view (a session cannot capture Scene-view handles or drive the mouse), hit-testing,
    drag previews, the click-to-select rule, Del on a hovered point, the ramp run handle's distance round a bend, pits.
- [x] **Owner feedback 2026-11-30, commit 25757f9b.** (1) "Along-wall ramps need a little flat part at the top": measured on `Mesa_0`, it is
  already there. The last 4 m of the 17.8 m path are level with the top (5.51 m on the path and on the plateau, in the field and in the
  baked `surfaceOffsetMetres`), with no collider between them. Capture 16. Nothing changed; waiting to hear which ramp looked wrong.
  (2) "Let me turn paint mode off": Paint / Select control at the top of the Plateaus pane (`TerrainTerraceBrush.PaintEnabled`). In Select
  every click selects, handles still drag, the brush circle is hidden and the Brush card is disabled. Capture `ui_after_select_mode/`.
  Not verified: the Select mode in the Scene view by hand.
- [x] **Pit ramps, owner 2026-11-30, commit 6a833705.** The ramp with no flat part was one added to a pit. There the path runs inside the pit
  and goes down, and the level stretch was at the far end (the pit floor). It is now at the start, level with the ground outside. Test
  `AlongWallRampIntoAPitStartsOnALevelLandingAtGroundLevelAndEndsOnThePitFloor` (revert-checked). The owner's own pit `Plateau (2)` was
  rebuilt: offsets along its path read 0, 0, 0, then down to -3.80. Captures 17, 18. Its path is 13.9 m, not the 15.7 m asked: the outline
  turns back on it, so it stops short (as designed, not reported in the UI). Not verified: a unit walking it in Play mode.
- [x] **Owner play feedback 2026-11-30, commit 9dde1b16.**
  - "The player cannot walk off every side of a plateau": the wall collider carried a 1.2 m fence above the rim on walls of 1.5 m or more
    (Movable Cliffs, an orchestrator decision). Removed: the collider now stops at the rim. Test
    `WallColliderStopsAtTheRimSoAUnitOnTopCanWalkOffAnyEdge`. RandomWorld's plateau tiles rebuilt.
  - "Zoomed right out, plateau tops and ramps disappear": the far-view stand-in was baked from every tile asset in the project, not this
    world's (the world build bakes it after closing the tiles). Under `Mesa_0` the stand-in stood at 13.4 / 8.7 / 5.6 m where the ground
    plus plateau is 9.2 m. Baker fixed and RandomWorld re-baked (21 plateau tiles rebuilt in 24 s, bake 10 s): the same seven
    stand-in vertices now read within 0.03 m of the real ground plus plateau.
  - Not verified: either one in Play mode. Units below a wall are assumed still blocked (the collider still reaches the rim); AI is
    assumed not to path off cliffs (nav cells along a wall are still wall cells).
- [x] **Before step 4, owner answers 2026-12-01, commit a89c93ab.** Handle gestures: all worked. Walk-off and far view in Play mode: not checked yet,
  still unverified. Ramps card now says when a path is cut short ("Path stops at 13.9 of 15.7 m: the outline turns back on it."), captures
  `Tasks/Captures/WorldBuilder_2026-12-01/ui_ramp_warning_wide` (420 pt) and `_narrow` (250 pt); the line wraps, nothing clips. No "before"
  capture was taken: the before state is yesterday's `ui_after/`. Far view bakes into `<world tile folder>/Strategic`; RandomWorld re-baked
  there (4 chunks, SubScenes re-pointed, no duplicates). `Assets/Terrain/Strategic` still holds RandomWorld's older bake as uncommitted changes.
- [ ] **Step 4 (biomes): B2, B1, B3, B4, B5 built 2026-12-01 (commits 5c4b4f99, 7fc8a8ac, 798100ef). B6 was built later the same day (see B6 entry below); B7 moved to TerrainWorkbench_Run.md Track B1.**
  - B2 (owner: one spare slot): `Special1` is white in the mask and inverted alpha in the distance texture, so no tile needs migrating. Drawn
    by the ground shader only when the palette has art in the slot. BC7 edge error with the slot in use 0.35 m worst / 0.02 m mean (0.28 m
    worst without). Captures 19, 19b (test patch). `special2` does not exist.
  - B1: `TerrainBiome` as specced, plus `scatterSet` + `scatterSetDensityScale` (the Forest biome is "what generation does today", which is a
    scatter set, not a spawnable list) and `exactGroundRules` (same reason). `spawnables` work but no asset uses them yet.
  - B3: Forest, Grassland, Farmland in `Assets/Terrain/Biomes/` with palettes `Palette_<name>`. Meadow and wheat ground are placeholders from
    `Tools/terrain_edge_mock/biome_fill_placeholders.py`. Farmland has NO wheat spawnable (no wheat prefab exists) and uses the forest trees.
  - B4: `TerrainBiomeLookup.BiomeAt`; seed picks one biome per cell. With seed 20261132 all three appear in the middle 3 x 3.
  - B5 (owner: borders inside tiles), measured first: a border tile costs four mask taps and one atlas tap, about +0.06 ms per 1080p frame on
    this PC (1.69 to 1.75 ms, 60 frames, full-screen ground); not measured on a Switch. Built as a mask plus a colour RATIO per slot
    (`TerrainBiomeBorderBaker`), not a second set of textures: the other biome's ground is this tile's texture scaled to the other palette's
    average colour. It borrows the other biome's Special 1 art when this palette has none. Captures 24 (test patch), 25, 26 (real border).
  - Tested in `BiomeWorld` (`BuildBiomeWorld(3, 20261132)`, 100 s), NOT RandomWorld: a rebuild would delete the owner's pit. RandomWorld has
    no biomes until it is rebuilt. BiomeWorld's scene and tiles are not committed.
  - Tests: 1347 green. Revert checks run for every new test; three that could not be made to fail were deleted.
  - Not verified / known gaps: Play mode; nav cost and tufts on Special 1 (code only); a spawnable that lists Special 1 (code only); the far view
    of a border tile (the stand-in copies the tile material, the composite has no biome mask, so zoomed out a border tile shows one biome);
    a faint colour step can show at a tile seam along a border (capture 25, left) because one side is real texture and the other a ratio;
    three biomes meeting in one tile draw the third as the second; ground shares hold over a few hundred metres, not inside one tile; the
    ink-look and fringe shader paths ignore Special 1 and biome borders (every current scene uses the edge-tile path); the Paint tab's fifth
    row reads "Special1" and has no capture; the first top-down capture shows tree cards with a thin outline box, not looked into.
  - B6 not built: all three palettes share one cliff texture, so there is nothing to blend yet and no way to judge it. B7 not built.
- [x] **Owner answers 2026-12-01 (second session).** Grassland, Forest and the border: accepted. Farmland: rework the wheat. Border stays the
  recolour (no second texture set). RandomWorld is not rebuilt; every current world scene is throwaway. Cliff art per biome: placeholders.
  Walk-off and far view in Play mode: still not checked.
- [x] **Farmland fields, 2026-12-01.** `TerrainBiomeGroundMix.special1FieldWidthMetres` (26 on Farmland) lays the wheat as rows of
  rectangles 1 x 1.7 with a 3 m track between, all on one heading per world (`TerrainFieldPattern`), instead of noise patches. The share
  still holds (test, revert-checked: 0.19 instead of 0.30 without the track correction). Captures 27 (above), 28 (low side).
  Not done: the field edges run through the 2 m edge-tile lattice, so a diagonal edge is stepped; no wheat spawnable.
- [x] **B6, 2026-12-01.** Not built as specced, because the wall has no texture to blend: the drawn formation is ONE atlas for every wall and
  a wall's colour is a single face colour. So a biome carries `cliffTint` (a multiplier on that colour, white = the rock as drawn) and
  `TerrainBiomeCliffTint` bakes it per vertex, already blended over the 24 m band, into the wall mesh and the foot-skirt mesh. Both cliff
  shaders multiply the face colour by it: no texture, no keyword, no extra sample. Geometry unchanged; Forest is white, so the Edges2 look
  is untouched; a world whose biomes are all white carries no colours. Grassland (cool grey) and Farmland (sandstone) tints are placeholders.
  - Checked on a 6 m test mesa (`BorderTestMesa`, left in the uncommitted BiomeWorld at 55, -90) across the Forest / Farmland border:
    captures 32 (low side), 33 (rim from above). A probe colour written into the wall mesh showed on the wall, so the path works; the
    real gradient is soft and in that scene's dim light it is hard to see. The owner should judge it in the scene, not from the capture.
  - Test `CliffTintChangesSoftlyAcrossABiomeBorderAndIsEachBiomesOwnAwayFromIt` (revert-checked: a 1.0 jump without the blend). 1349 green.
  - Not verified / gaps: Play mode and a built subscene; where three biomes meet the tint can step (the nearest neighbour changes);
    the ink lines are not tinted; a tile only gets its tint when it is rebuilt inside a procedural region (`ProfileCoveringTile`), so
    hand-mode regions stay untinted; the far-view stand-in is not tinted.
  - Seen in every capture, not fixed: a thin black box round each tree card (likely the outline pass reading the card's unclipped depth),
    and two magenta squares near the camp in capture 29 (a prop with a broken material; not a cliff).
  - B7 not built.
- [x] **Farmland toward `Tasks/References/Farm.png`, owner 2026-12-02 ("that is the goal"; the free version, no new shader work).**
  The scattered wheat rectangles are replaced. `TerrainFieldPattern`: 98 m square blocks on the world axes, each cut into seven 14 m strips
  running along X or along Z, every strip one crop, and the crop value steps by 0.618 per strip so neighbours differ. With
  `special1FieldWidthMetres` > 0 the WHOLE ground mix is laid this way (wheat 0.40, grass 0.42, forest 0.08, the rest ploughed earth).
  Furrow rows are drawn into the placeholder textures (`Fill_Wheat` ONLY: owner, same day, "lines should only be on wheat fields, not grass"; grass is the plain meadow and `Fill_Ploughed` is plain turned earth; Farmland palette
  grass = meadow, dirt = ploughed), colours muted toward the reference. `CreateFarmFieldWalls` lays the existing `StoneWall` recipe along
  about half the block lines, per stretch that lies in the biome, with a 7 m gateway, never across a pond, river or plateau.
  Captures 34, 35 (fields), 36, 37 (walls). Tests: shares hold, neighbouring strips differ (both revert-checked). 1350 green.
  - Short of the reference, by eye: the rows show as a V hatch, because the ground shader blends two samplings of each texture; field
    edges are wavy (edge warp), not crisp; the wall is the plain grey placeholder prefab and a block line can run through the middle of a
    field when both sides took the same crop; pines, no round trees, hedges, cottages or windmills (no art); the grid of blocks is regular.
  - Owner, same day: rows as generated dark bands that turn with each field would be the better answer, but real grass and crop plants
    are planned, so it waits for that work. It needs one more per-pixel read on farmland tiles (every per-tile texture is full and
    0.2 to 0.4 m per texel).
