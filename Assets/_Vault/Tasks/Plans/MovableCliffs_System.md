---
status: ARCHIVE of decisions MC-D1 to MC-D14 (and later) and findings. The cliff look was accepted by the owner at round 37 (Edges2 is the cliff standard). No tasks are taken from this file. Wave 3 look items for Edges1 and Edges3 are not in the Terrain Workbench run. The task list is Tasks/Plans/TerrainWorkbench_Run.md. Supersedes the generated-plateau half of Verification/NaturalCliffs_System.md.
owner calls: section 0 (do not re-ask). Open: MC-Q1 to MC-Q5 (section 10); none blocks waves 0 to 2, MC-Q1 blocks wave 3.
references: Tasks/References/Edges1.png, Edges2.png, Edges3.png. THEY are the standard, not this text.
look target: the three references themselves, all three weighted equally. Acceptance is one recreation scene per reference (MC-L13, A0).
offline attempts: Tasks/Captures/EdgeRecreations_2026-11-28/sheet_edges1-3.png (script Tools/terrain_edge_mock/edge_recreations.py). They FAIL A0; they are traced layouts and a rule sketch, never a judging image.
---

# Movable Cliffs: plateaus and ramps as objects, cliff look to the Edges recipe

## 0. What the owner wants (2026-11-28, do not re-ask)
- Plateaus and ramps are **things I can grab**: move, reshape, raise, lower, stack another on top. They must still
  look fused with the ground, never like a model set on it.
- Ramps must **walk smoothly**. Today a character "keeps teleporting up" on them.
- The cliff edges are "closer" but **the bevel is weird**, and **trees must not be outlined** the way they are.
- **Edges1-3 are the standard** for shape and for mood (dark, graded, limited hues). Judge harshly against them.
- **1:1 recreations of those three scenes** are the goal (owner, 2026-11-28): "the edges of the references are the
  standard, they look natural for that world". Edges2 and Edges3 count as much as Edges1; the owner noticed the work
  kept leaning on Edges1 only. An invented scene is not a look target (the first offline one was rejected).
- Scope of this spec: the look + movable plateaus and ramps. Biomes and the paint-a-grid world canvas are the next
  two specs (section 9 holds their outline so nothing here blocks them).
- Run it with the observer pattern: a smart orchestrator that judges, cheaper subagents that edit.

## 1. Diagnosis (from the references and the wave 5 captures; do not re-derive)

### What the references do that the build does not
| # | References (Edges1, Edges2) | Built (sheet_05_round2, 05_tall_gameplay) |
|---|---|---|
| 1 | The **face is the subject**: 5 to 9 m tall, dark, most of the cliff's screen area | 3 m wall, a thin band between two stripes |
| 2 | Outline is **faceted**: straight runs, hard corners, small notches. Only dirt banks and shores curve | One smooth wavy curve everywhere, constant width: reads as a ribbon or a road kerb |
| 3 | Each facet has its own flat tone, with an ink crease at the corner | One tone, evenly spaced vertical stripes |
| 4 | **No rim stripe.** The top ground runs to the edge; a thin uneven ink line; a chipped lighter lip that belongs to the face | A uniform cream line plus a uniform brown band: the "weird bevel" |
| 5 | Grass, moss or snow **hangs over the rim** in clumps and **grows up over the foot** | Nothing crosses the rim or the foot |
| 6 | Lit top, dark face, **cast shadow** and a dark contact shadow at the foot | Top and face close in value, no contact shadow |
| 7 | Ground is quiet: big soft value shapes, sparse brush marks | High-contrast voronoi cobble on stone tops, the busiest thing on screen |
| 8 | Large soft cloud shadows and one colour grade tie everything together | Flat, even light |
| 9 | Trees carry their ink **in the sprite** | A post-process line traces the card rectangles |

### Two causes found in code
- **Tree outlines.** `RobertsCrossRenderFeature` redraws layers 7 to 10 (mask 1920) with an override normal material
  (`NormalCapturePass`), so nothing alpha-clips. `TerrainAreaFiller` puts the tree card root on `PathfindingWalls`
  (layer 8) for nav. The line therefore traces the union of the card quads. `Painted/TreeCard` itself clips correctly in
  its own DepthOnly and DepthNormals passes.
- **Ramps are a separate object over a notched ground**: own mesh, own `MeshCollider`, double-sided skirts
  (`TerraceTileAssembly`, `TerraceRampMeshBuilder`). Units ground themselves with one ray from 0.5 m above the feet
  (`UnitGravityJob`, `GravityStep.PROBE_HEIGHT`) and snap to the hit with no smoothing. `TerrainTileHeightField` is
  built from `TerrainTileData.HeightAt`, which knows nothing about terraces, so `TerrainFloorSafetySystem` compares
  against the wrong height on any terraced ground (a unit in a sunken pit is "0.5 m under the field" every frame).
  Which of these produces the pop is **not yet measured**: task R0 measures it before anything is changed.

### Why nothing can be moved
Plateaus are thresholds of a noise field written into per-cell level bytes (`baseTerraceLevels`). There is no object.
Stacking, reshaping and the tile-seam wall gap (old A8) are all symptoms of that.

## 2. The design in one picture
```
TerrainPlateau (scene object, world space)      TerrainRamp (child of a plateau)
  outline polygon, 6-12 points you drag           snaps to one outline edge
  heightMetres, cliffStyle, optional parent       widthMetres, runMetres
            \                                       /
             v                                     v
        TerrainSurfaceField (pure, Utils): offset(x, z) in metres above the base terrain
             |                         |                         |
     tile mesh builder          TerrainTileHeightField      nav baker (wall where the
  (ground, faceted walls,        (what units stand on)       offset jumps, open at ramps)
   tufts; ramp IS ground)
```
One function answers "how high is the ground here". The mesh, the units and the nav all read it, so they cannot disagree.

## 3. Decisions (MC-D, final unless the owner overrides)

### Objects
- **MC-D1 `TerrainPlateau`** (`MonoBehaviours/Terrain/`, persistent scene, same family as `TerrainArea`): closed
  polygon of control points in world XZ, `heightMetres`, `TerrainCliffStyle cliffStyle`, `TerrainPlateau parent`.
  It raises the existing `TerrainTerraceEvents`. Its `OnValidate` goes through `TerrainRebakeGate` (startup rebake trap).
- **MC-D2 Stacking is parenting.** A plateau whose parent is set sits on the parent's top; its outline is clamped
  at bake to stay `ledgeMetres` (default 3) inside the parent. Depth limit 3. Negative `heightMetres` is a pit.
- **MC-D3 `TerrainRamp`**: child of a plateau, stores the outline edge index + position along it, `widthMetres`,
  `runMetres`, `protrudes` (earth wedge outside the outline, default) or cut in. Moving the plateau moves its ramps.
  Grade above the caravan limit (15 degrees) shows a warning colour on the handle; it is not forbidden.
- **MC-D4 Few points in, many facets out.** The owner drags 6 to 12 points. At bake the style adds detail
  deterministically from the plateau's own seed: edge subdivision, small in/out offsets, notches (step in, run, step
  out). `TerrainCliffStyle.roundness01` 0 = hard corners (rock), 1 = rounded corners and soft bends (dirt bank, shore).
  Detail is generated in plateau-local space so **moving a plateau never changes its shape**.
- **MC-D4b Rocky, never round (owner, 2026-11-28, pointing at Edges3).** No plateau, ledge or rock shelf outline is
  a smooth curve or an even blob. The outline is built from rock-like pieces: straight runs of uneven length (1 to
  8 m), corners that turn by uneven angles, bites and jutting blocks, and the odd slab that has broken away and sits
  just off the edge. Look at the rock bank and the underwater shelf around the sand in Edges3, the outcrop in Edges2
  and the rim in Edges1. Rounding is allowed only on soft materials (sand, dirt), and even there the line wanders.
  The detail generator's defaults must produce this without the owner placing extra points.
- **MC-D5 A plateau may cross tile borders.** Every tile bakes the part inside its own rect from the same world-space
  polygon, so both sides of a seam compute the same wall. No lock band, no per-tile roll.
- **MC-D6 The ramp is ground.** Inside a ramp footprint the surface field blends linearly from the lower offset to
  the upper. The tile ground mesh covers it, with the ground material and a worn-dirt paint stamp. No ramp mesh, no
  skirt, no ramp collider. The wall is emitted only where the offset jumps by more than 0.25 m across the outline, so
  a ramp opens the wall by itself and the side cheeks are ordinary wall.
- **MC-D7 `TerrainSurfaceField`** (`Utils/Terrain/`, pure, no Unity objects): input = plateau polygons after
  detail + ramps; output = offset and "which plateau top" at any world XZ. EditMode-tested.
- **MC-D8 Units stand on the field.** `TerrainTileHeightField` is baked from base height + surface field at 0.5 m
  spacing (201 x 201). `TerrainFloorSafetySystem` then holds on plateaus, pits and ramps.
  **Amended by R0 (section 8):** `UnitGravityJob` keeps its ray. The pop was the ramp collider sitting outside
  `groundLayerMask`, so a ramp that is part of the tile ground mesh and collider (MC-D6, layer Ground) fixes it.
  Unit capsules collide with no terrain layer, so **tall wall faces (offset jump of 1.5 m or more) are also emitted as
  a separate wall collider on `PathfindingWalls` (layer 8)**. The capsule collides with layer 8, so the mover slides
  along the face, and the nav baker's `CheckSphere` sees it. Low ledges get no wall collider: units step up them
  through the 0.5 m probe. No Y smoothing is built in wave 2; the owner judges the ledge step at the wave 2 ⏸.
- **MC-D9 Generate places objects.** The plateau pass of `TerrainGenerateTool` emits `TerrainPlateau` and
  `TerrainRamp` objects under a `Generated` root carrying `TerrainGeneratedMarker`; a hand edit locks one (existing
  `TerrainGeneratedLockWatcher`). "Regenerate tile" replaces only unlocked objects centred in that tile.
  Every tall plateau gets at least one ramp; low ledges (0.5 to 0.7 m) get none.
- **MC-D10 Removed in the same wave that replaces them:** `baseTerraceLevels`, `handTerraceLevels`, both step-kind
  arrays, `rollIndex`, `TerraceRamp` + `TerraceRampMeshBuilder`, the noise plateau field and
  raster, the lip and foot ribbons. No migration: generated worlds are regenerated (RandomWorld, TerrainWorld).
- **MC-D14 One rock formation for every wall (owner, 2026-11-29).** Owner: "in the references it's the same rocky
  formation for how all the walls are shaped... it's not specialized per region, only difference per region is texture,
  but the mesh is same rocky pattern." Every wall mesh (cliff, outcrop, sand step, bank) is the same formation built in
  `TerrainSurfaceTileMeshBuilder`: subdivided grid, bulging relief columns with some stepped blocks, a rounded rim
  shoulder, a flared foot skirt. Wall height is the only input that scales it (`SharedRockFormation(height)`, calibrated
  at 7 m: relief 1.0, column 1.6, shoulder 0.6, skirt 0.8 m). Per region only textures differ: face atlas, lip/foot
  colours, what the shoulder carries (snow, moss, sand), the grade preset. Style assets do not change shape. Round 11
  folded the rest in: lean is `FaceLeanDegreesForWallHeight` (63 degrees at <= 1 m, 8 at >= 2.5 m), every plateau uses
  `TerrainOutlineDetailSettings.Shared` + the crumble pass, and a style carries only `wallSkin` (Rock / EarthBank, texture only).
- **MC-D15 Plan raggedness is independent of wall height and of tracing density (observer, round 13).** A 0.4 m sand step and
  a 7 m cliff with the same seed get the same plan outline character (runs, corners, bites, jutting chunks); only the vertical
  relief profile scales with height. Detail is laid by arc length (`TerrainOutlineDetail.AddArcLengthChunks`), not per control edge.
  Round 14: chunks are rare, large and asymmetric (`LayArcChunkSpans`, heavy-tailed gaps), never a periodic tooth row.
  Round 15: chunk sides slant about 45 degrees or gentler (juts depth <= 0.35 x width, sides >= 0.9 x depth; bites depth <= 0.3 x
  width, sides >= 1.0 x depth); a near-vertical chunk side draws a side wall that reads as a merlon. Short hand-traced outlines
  (Edges3 shelves, ~38 m) get only ~3 chunks, so their raggedness lives in the trace.
- **MC-D16 Relief is evaluated per grid column at the outline point; wall uv follows post-displacement arc length (round 14).**
  A relief column follows the leaned face instead of changing Voronoi cell part-way down it, and texture no longer stretches over
  column flanks. uv0.y on a displaced wall is arc length, not exact height above the foot.

### Tools (EditorStyleGuide.md applies; audit R01, R02, R07, R12 at minimum; captures before and after)
- **MC-D11a The brush stays, and it makes objects (owner, 2026-11-28: "I draw the plateau with the brush but can
  later adjust it with 3D effects").** The plateau brush is the main way to create and reshape. Painting on bare
  ground starts a new `TerrainPlateau` on mouse-up; painting from inside a plateau grows it; the erase modifier
  carves it; painting on a selected top starts a stacked one. The stroke is never stored as level bytes: on mouse-up
  the painted footprint is traced and simplified into the plateau's control points (one point per 6 to 10 m of
  outline), so the result is an ordinary object and every gesture in MC-D11 works on it afterwards. Brush size,
  height snap and cliff style come from the panel. Two brushed plateaus of the same height and style that touch
  merge into one; a carve that cuts one in two makes two objects. Only the brush's storage is removed by MC-D10
  (`handTerraceLevels`, step-kind bytes); the gesture is kept and re-pointed. Rocky detail (MC-D4b) is applied to
  the traced outline exactly as for a hand-placed one, so a round brush dab still bakes rocky.
- **MC-D11 Scene view first (the 3D adjustments).** Plateaus tool in the Terrain Editor rail (replaces Terraces):
  click selects; drag the top moves; drag a point reshapes; click an edge adds a point; Delete removes it; drag the
  rim handle up or down sets height with snaps (0.7, 3, 6, 9 m); draw on a selected top = new stacked plateau;
  drag outward from an edge = new ramp, with width and run handles. Pattern: `TerrainRoadTool`; gate on
  `TerrainEditorVisibility.ToolsLive`; hints through `TerrainToolOverlay`.
- **MC-D12 Feel budget.** While dragging: outline + a flat extruded ghost only, every frame. On mouse-up: final
  rebuild of the touched tiles. Budget G1: mouse-up to final look in 1.5 s or less for a plateau inside one tile
  (today's full tile rebuild is about 6.5 s, so the builder must rebuild only walls, tufts and the touched ground cells).
- **MC-D13 Panel is small**: style picker (swatches), height, seed "reshuffle detail", ramp list. No form-only tab.

### Look (each maps to a row of the table in section 1)
- **MC-L1 Height.** Tall steps 5 to 9 m (style range), low ledges 0.5 to 0.7 m. Face leans back 6 to 10 degrees.
- **MC-L2 Facets.** (Amended by MC-D14: the wall is a relief grid, not flat facets; shading comes from its normals and
  the relief value channel, and every style shares it.) Wall vertices only at detailed-outline points; normals flat per facet; face tone quantised to
  three steps from facet-versus-sun; a 3 to 5 cm ink crease at every corner.
- **MC-L3 Face art = one strip atlas per style** (`CliffFace_<Style>.png`, tiles along the wall every 16 m): lip band
  (top 0.6 m, chipped, lighter), body (world-metre tiling, ink cracks of uneven length with forks), foot band (bottom
  1 m, darker). Bands are anchored top and bottom, so a 0.7 m ledge and a 9 m cliff both read. Placeholders are
  generated by exporting the crack routine of `cliff_look_target.py`; the owner repaints them (swap guide row).
- **MC-L4 No stripes.** The top biome's ground runs to the rim. One ink line, 2 to 5 cm, width varied by noise.
  **Amended round 12 (owner):** every wall carries two textured edge bands on the GROUND either side of it: a rock-slab
  band on the top running in from the rim and a rubble band on the lower ground running out from the foot, in the region's
  skin, 0.5-2 m on a tall wall (scaled by wall height), irregular in plan but crisp (hard cut, broken ink). This is not the
  rejected stripe (section 1 row 4: a uniform cream line plus an even brown band, flat colour of constant width).
- **MC-L5 Tufts.** Alpha-clipped cards from an `EdgeTufts_<Biome>.png` atlas along the rim (hanging 0.15 to 0.5 m)
  and the foot (rising 0.2 to 0.6 m over the face), clumped by world noise to 30 to 95 % coverage. Rim tufts use the
  top's biome, foot tufts the lower one; sand and bare stone have none. One dressing mesh per tile.
- **MC-L6 Shadow.** Walls cast real shadows. A contact shadow is drawn in the ground shader from distance-to-foot
  (0 to 1.5 m), not with decal projectors.
- **MC-L7 Cloud dapple.** One world-space scrolling soft noise multiplied in `PaintedLighting_float` (global strength
  and scale; 0 = off). It reaches ground, walls, ribbons and tree cards, since they share that function.
- **MC-L8 Quiet ground.** Stone tops lose the voronoi cobble: three-tone fill with sparse long slab cracks. Rule
  for every ground layer: luminance spread inside one biome 12 % or less at the gameplay camera.
- **MC-L9 Mood = the references.** `TerrainGradePreset` asset (palette tints, ambient, cloud strength, URP colour
  adjustments): `DuskOlive` (Edges2, default), `NightBlue` (Edges1), `RainGrey` (Edges3). Value order is a rule:
  lit top > lower ground > face, with face luminance 0.35 to 0.6 of its top.
- **MC-L10 Decals.** New rows in the existing `TerrainDecalSet`: brush-mark tufts, pebbles, fallen rock at cliff
  feet (within 2 m of a tall foot), worn dirt at both ends of every ramp. Density through the existing planner.
- **MC-L11 Trees.** Tree renderers leave the Roberts cross mask (corrected by T0, section 8). The traced trees are the
  interactable `Tree` prefab instances: `TerrainAreaFiller` calls `SetLayerRecursively(instance, navigationLayer)`
  (lines 283 and 455), which moves their `tree1` and `StumpCard` renderers to layer 8. Only GameObjects that carry a
  `Collider` get layer 8; renderers keep their prefab layer. `Cards_n` dressing meshes are already on layer 0.
  Their ink stays in the sprite.
- **MC-L12 Ground edges and the shore are in scope (Edges3, and the Edges2 dirt bank).** (MC-D14: the sand step and the
  bank are the same rock formation as the cliffs at a smaller height; only their skin differs.) One rule for every
  ground-to-ground and ground-to-water edge, sketched as `ragged` in `edge_recreations.py`: distance to the clean
  outline plus noise at three sizes (about 4 m, 1.2 m, 0.4 m), cut at zero. Then the dressing, each optional per
  edge set: a darker wet rim just inside, pebble or tuft islands just outside, an ink line that breaks and swells,
  a pale foam line following the waterline, and drawn underwater shelves (pale slabs with long ink striations).
  A low ledge (Edges2 left, Edges3 top right) is this edge plus a 0.3 to 0.7 m dark step and hatching.
  How this meets `TerrainEdgeTiles_System.md` (painted 16-case sets) is MC-Q5.
- **MC-L13 Recreation scenes.** (MC-D14: every rock wall in the three scenes uses one recreation style,
  `CliffStyle_RecreationRock`, so the outline generator is shared too; regions differ only by texture and grade.) `Assets/Scenes/EdgeRecreations/Edges1.unity`, `Edges2.unity`, `Edges3.unity`: terrain
  laid out from the outlines traced in `edge_recreations.py` (pixel coordinates at 2000 x 1125), camera matched to
  the screenshot, grade preset per scene (NightBlue, DuskOlive, RainGrey). Characters, creatures and fire are left
  out; trees, rocks and the cave arch are in, because they sell the edges. Every look round captures all three.

## 4. Execution protocol (observer pattern)
Use section 4 of `Tasks/Verification/NaturalCliffs_System.md` unchanged (roles, token rules, brief template, per-wave
loop). Read that section once. Differences for this spec:
- The orchestrator is the **strongest model available**; it writes briefs, runs every gate and every Unity MCP step,
  judges sheets, commits. It writes no feature code. Workers are `worker` on Sonnet (two named files at most);
  greps and inventories are `verifier` on Haiku; diff reviews are `verifier` on Sonnet.
- **Look iteration belongs to workers too.** The orchestrator opens one sheet per recreation scene per round: the
  reference on the left, the capture on the right, nothing else. Three sheets, never only Edges1.
- A look round names the failed row of section 1 in the worker brief and pastes the MC-L paragraph. Never "make it
  look like the reference".
- `ListAgents` first. A peer session on main means a worktree (Library junction for the gate).

## 5. Waves
| Wave | Tasks | Ends with |
|---|---|---|
| 0 Measure | **R0** ramp trace: PlayMode probe logs a unit's Y per frame walking each ramp kind and a 0.7 m ledge; name the cause. **T0** tree line: move one card off layer 8, capture before/after. **P0** [parallel-safe, Haiku] inventory every reader of the fields in MC-D10 and every `TerraceRamp` use. **B0** time a one-tile rebuild by stage. Baseline sheet. | Findings appended to section 8; R0 may amend MC-D8 |
| 1 Field | `TerrainPlateau`, `TerrainRamp`, `TerrainCliffStyle` [parallel-safe]; `TerrainSurfaceField` + detail generator + fixtures F1 to F4 [parallel-safe] | gate + fixtures |
| 2 Fuse | Tile mesh builder reads the field (ground, faceted walls, ramp as ground); `TerrainTileHeightField` at 0.5 m; nav baker walls from offset jumps; delete MC-D10; hand-place 3 plateaus + 2 ramps in RandomWorld | ⏸ owner walks a ramp and a ledge; hole check 0 |
| 3 Look | Build the three recreation scenes (L13) first, with what exists, as the baseline sheets; then L12 edge rule + shore; L2/L3 wall shader + placeholder atlas; L5 tufts; L6 contact shadow; L7 dapple; L8 stone fill; L9 presets; L10 decal rows; L11 trees [each parallel-safe, one shader or builder per worker] | sheet round 1 |
| 4 Tools | Plateau brush re-pointed at objects (D11a: `TerrainTerraceBrush` rewritten, footprint trace + simplify as a pure, tested function), Plateaus scene tool (D11), ghost + partial rebuild (D12), panel (D13), generator pass + regenerate tile (D9) | ⏸ owner gestures; UI captures per the style guide |
| 5 Rounds | Look rounds until every A item passes; swap guide rows; `Terrain.md`; retire to Verification with `verify-movable-cliffs.md` | commit |

## 6. Acceptance by look (the three recreation scenes, each side by side with its reference)
- **A0** Each recreation scene, at thumbnail size and at full size, reads as the same place as its reference: same
  silhouettes, same edge character, same value structure. All three must pass; a pass on Edges1 alone is a fail.
- **A14** (all three) No plateau or shelf outline reads as round, oval or evenly wavy. Laid over the reference, the
  recreation's rock outline has the same mix of straight runs, corners, bites and jutting blocks.
- **A12** (Edges3) The sand edge has a ragged outline, a wet rim, pebble islands, a broken ink line and a foam line.
- **A13** (Edges2) The dirt bank reads as a low step with hatching; the outcrop's grass cap droops over a paler lip.
- **A1** A tall cliff's face takes more screen height than its rim and foot dressing together.
- **A2** Rock outlines show straight runs, hard corners and at least one notch per 30 m; a dirt-bank style curves.
- **A3** Adjacent facets differ in tone; every corner has a crease line.
- **A4** No band of constant width anywhere along rim or foot.
- **A5** Tufts cross the rim and the foot in clumps with gaps; no even comb.
- **A6** Value order holds (MC-L9), measured from the capture.
- **A7** A cast shadow and a contact shadow are visible on the lower ground.
- **A8** No ground layer is busier than the cliff face (MC-L8 measure).
- **A9** No line traces a tree card; trees still read against the ground.
- **A10** A ramp reads as the same earth as the ground at both ends: no seam, no skirt, no hole (magenta check 0).
- **A11** A stacked plateau reads as rock on rock, with its shadow on the lower top.

## 7. Fixtures and guards (each must fail when its fix is reverted, or be deleted)
- **F1** Field: the offset is the same value from both tiles at 200 points on a shared seam.
- **F2** Moving a plateau by (dx, dz) moves every detailed outline point by exactly that.
- **F3** Across a ramp footprint the offset is continuous (max step between 0.25 m samples under the 0.25 m wall threshold).
- **F4** A stacked child clamps `ledgeMetres` inside its parent.
- **F5** PlayMode: a unit walked up a ramp has no frame-to-frame Y change above (speed x dt x 1.5 x max grade) + 2 cm.
- **F6** PlayMode: a unit standing in a pit and on a plateau top is not moved by `TerrainFloorSafetySystem`.
- **G1** Mouse-up to final look, one-tile plateau, 1.5 s or less. **G2** Tile rebuild no slower than B0's baseline.

## 8. Findings log (append; newest last)
- 2026-11-28 spec written. Editor was closed, so nothing here was measured in Play.
- 2026-11-28 offline recreation attempts (numpy + OpenCV, traced outlines, sampled colours). Verdict: **all three
  fail A0**. What held up: traced layout, sampled palettes, the value structure, the `ragged` edge rule (Edges3 sand
  is the closest result). What did not: every surface that is hand-drawn in the references (ringed snow dabs, the
  face's brushwork and cracks, fringe hairs, needle ground, water flecks, trees). Noise-made fills read as
  camouflage, not paint. Conclusion: geometry, edges-by-rule and lighting can be procedural; **the fills and
  dressing must be drawn art in atlases** (MC-Q1 is therefore the first decision of wave 3, not a detail).
- 2026-11-28 **wave 0** (Editor open, RandomWorld 3x3, evidence in `Tasks/Captures/MovableCliffs_Wave0_2026-11-28/`).
  - **R0 cause, proven by A/B.** The ramp `MeshCollider`s (`TerraceRamp_n`, created by `TerraceTileAssembly`) are
    on layer 0, and `NavGridSettings.groundLayerMask` is 136 (layers 3 and 7). Inside a ramp footprint the ground is
    notched, so the gravity ray hits nothing. The unit free-falls until it is 0.5 m under the height field, then
    `TerrainFloorSafetySystem` lifts it: +0.40 to +0.50 m every ~14 frames, the owner's "keeps teleporting up".
    Probe: MaleCitizen, AI off, 3 m/s, every ramp both ways. As-is, the 10 Straight ramps show 2 to 8 pops and
    23 to 101 airborne frames per pass. With layer 0 added to the mask at runtime: **0 pops, 0 airborne frames,
    largest rise 7.5 cm per frame**.
  - **R0, walls.** The unit capsule's `CollidesWith` is 0xFFFFF980 (it excludes layers 0 to 6, so Ground too). The
    mover therefore never meets terrain. A 0.7 m low ledge is climbed in two frames (+0.30, +0.18 m) through the
    0.5 m probe. Walking into a 3 m face goes straight through: inside the plateau the ray finds no ground and the
    field (base height, no terraces) holds the unit under the top with repeated 0.4 to 0.5 m pops. Both feed the
    MC-D8 amendment (wall collider on layer 8, field with terraces).
  - **T0.** The traced trees are the 1,442 interactable `Tree` prefab instances, whose renderers sit on layer 8.
    Moving those render entities to layer 0 at runtime (`RenderFilterSettings.Layer`) removes the polygon lines,
    and the trees still read through their sprite ink. MC-L11 corrected. Trap: a same-call `Camera.Render` after a
    `RenderFilterSettings` change draws the moved entities as missing; capture in a separate call.
  - **P0** inventory: `P0_inventory.md` (12 files touch 3 or more removal groups; wave 2 splits those first).
  - **B0.** On Tile_-1_-1 (45k verts, 4 ramps), one synchronous `TerrainTileBuilder.Rebuild` takes **0.69 s**:
    terraced mesh 0.19 to 0.26 s, `ApplyTerraceCornerLevels` 0.18 to 0.20 s, collider cook 0.02 s, ramp and
    dressing children 0.01 s, and about 0.25 s to persist and save the 10 MB data asset. 0.18 s of follow-up editor
    frames came after it, then none for 15 s. The 6.5 s in MC-D12 does not reproduce. G2's baseline is 0.69 s. The
    cost that matters for G1 is a scene save, which triggers the nav auto-bake (~1 min per tile), so D12's mouse-up
    must not save the scene.
  - **Startup rebake trap.** `TerraceRamp.Update` (ExecuteAlways) sees a pose "change" on its first tick after every
    load and raises `TerraceChanged` (104 startup events in `Logs/Editor.log`). Today that rebuilt and dirtied all
    nine RandomWorld `Tile_*_Data.asset` files. They are left uncommitted for the owner. MC-D3's `TerrainRamp` must
    seed its last pose in `OnEnable` and raise through `TerrainRebakeGate`.
  - **Baseline sheets** `sheet_baseline_edges1-3.png` (reference, reference-angle capture, gameplay capture). All
    three fail A0, as expected. Walls are a dark kerb ribbon under a constant cream lip (A1, A2, A4), outlines are
    smooth curves (A14), tiles -1,0 and 0,-1 have a flat mauve-brown plateau fill, tree hulls are traced (A9), and a
    thin light seam line runs from a ramp corner (A10). The 3x3 has no water (the river runs at x 170), so Edges3's
    shore has no baseline counterpart until the wave 3 recreation scene.

- 2026-11-28 **wave 1** built: `TerrainCliffStyle` + `TerrainOutlineDetailSettings` (Data; Rock/DirtBank/Shore presets),
  `TerrainOutlineDetail` (Utils, per-control-edge RNG, runs + jitter + notches/juts, self-intersection guard, Chaikin
  only from roundness), `TerrainSurfaceField` (Utils; ramps override inside their footprint, BuildForRect keeps
  ancestors), `TerrainPlateau` + `TerrainRamp` (MonoBehaviours; pose seeded in OnEnable). Fixtures F1-F4 + rock guard:
  8/8 green, and each of F1, F3, F4 and the rock guard was seen failing with its fix removed (two mutation cycles).
  Note: the self-intersection guard makes one edge's detail depend on earlier edges' accepted features.

- 2026-11-28 **wave 2** built (captures `Tasks/Captures/MovableCliffs_Wave2_2026-11-28/`). New mesher
  `Editor/Terrain/Surface/TerrainSurfaceTileMeshBuilder` (cells split along outline + ramp edges by
  `Utils/Terrain/TerrainCellArrangement`, walls where the offset jumps > 0.25 m), `TerrainSurfaceTileAssembly` (walls render
  child + `CliffWallColliders` on layer 8), `TerrainTileData.surfaceOffsetMetres` 201x201 baked into the height field,
  `TerrainHeightSampler.TrySampleGroundFloorHeight` (lowest of 4) for floor safety. MC-D10 deleted (15 files, tile-data
  fields, generator plateau pass, reroll UI). Plateau brush stubbed until wave 4 (MC-D11a). RandomWorld: 3 plateaus
  (6 m Rock, 3 m stacked, 0.7 m DirtBank across the x=50 seam) + 2 ramps under `Plateaus`; every other tile is flat now.
  - Walk probe (AI off, 3 m/s): tall ramp up/down 0 pops, 0 airborne frames, max rise 4.8 cm/frame; stacked ramp down 0
    pops; walking into a 6 m face or a 0.7 m ledge is blocked with no pop; a unit on a 6 m top is stopped by the rim
    fence. **Decision (orchestrator, MC-Q3 note): every wall gets a layer-8 collider, so units never climb a ledge; tall
    walls (>= 1.5 m) get a 1.2 m invisible fence above the rim; low ledges stay droppable.** F6 for pits not measured
    (no pit placed).
  - Bugs found and fixed on the way: (1) **pre-existing**: tile GameObjects carried BatchingStatic, so in Play a static
    batch baked the mesh into world space and Entities offset it again; every tile away from the origin drew at twice
    its position (the "mauve fill" in the wave 0 baseline was the clear colour). `TerrainTileBuilder.ClearStaticBatching`
    on create and rebuild; RandomWorld's 9 tiles fixed; other worlds fix on their next rebuild. (2) Wall end samples at
    acute corners read jump 0 (along-nudge). (3) A wall piece half under a ramp was decided at its midpoint (split at
    crossings, guarded by `WallCoversTheEdgeBeyondANarrowRamp`, seen failing without the split). (4) The 2 mm seam
    shift exceeded the 1 mm side nudge, so grid-aligned outlines lost every wall (shift now 0.2 mm). (5) Nudged offsets
    on ramps gave shared vertices different heights (exact value off discontinuities). (6) Wall top/foot vs bilinear
    ground edge slivers: walls overlap 8 cm above and below; a crack-catcher under-layer sits under every split cell.
  - **Hole check (magenta, 800x450, top + 8 yaws at 40 degrees): ledge 0 px; tall plateau 4 px in ~2.9 M (two
    stable sub-pixel spots on the 6 m rim, (95.2, -111.3) and (113.2, -97.4)). Not 0: open item for wave 5.**
  - B0 comparison: a surface tile rebuilds in 0.27 to 1.2 s (mesh 22 to 74 ms); G1 1.5 s met for one tile.
  - Look is untouched (flat wall tone, old cliff material); that is wave 3, blocked on MC-Q1.

- 2026-11-28 **wave 3 part 1** (captures `Tasks/Captures/MovableCliffs_Wave3_2026-11-28/`, sheets `sheet_edgesN_round0.png`).
  - Recreation scenes built by `Editor/Terrain/Recreations/EdgeRecreationScenes` (menu `Stitch Punk/Terrain/Edge Recreations`):
    each is a 3 x 3 world from the TerrainWorld template, the recreation on tile (1,1), traced outlines back-projected
    through `RecreationCamera` (pitch 52, FOV 30). **Camera distance is set by character scale: a 1.5 m character is
    ~110 px tall in the references (~73 px/m), so 30 m (Edges1, 2) and 26 m (Edges3); at 50-60 m a 7 m cliff read as a
    thin band.** At this scale MC-L1's 7 m face fills the reference's rim-to-foot span. Layout matches all three
    (outline pixels re-projected within ~15 px).
  - Round 0 verdict (harsh, all three fail A0 as expected): default green ground everywhere, placeholder striped wall
    material, pale water (Edges3), no grade, no tufts, no shadows, no trees/props; Edges2 dirt-bank pit reads only as an
    ink line. Next: L9 presets + L8 fills, L2/L3 wall shader + placeholder atlas, L5 tufts, L6 contact shadow, L12 shore.
  - Captures: copy the pose from `RecreationCamera`, render at 2000 x 1125. `BuildWorld` re-bakes the shared
    `Assets/Terrain/Strategic` layer for the new world: revert those files after a recreation build.
  - Landed with it: MC-L11 (`TerrainAreaFiller.SetLayerOnColliderObjects` + one-off repair
    `MoveTreeRenderersOffNavigationLayer(scene)`, not yet run on existing worlds; `TerrainPathBaker` and
    `TerrainScatterGenerator` keep their own `SetLayerRecursively`, check their props) and MC-L7 (cloud dapple in
    `PaintedLighting_float`, globals `_TerrainCloudDapple` / `_TerrainCloudWind`, off when unset; not yet seen on screen).

- 2026-11-28 **look round 1** (sheets `sheet_edgesN_round1.png`). Built: Painted/CliffFace + placeholder atlases
  (`cliff_face_atlas.py`), mesher wall uvs + ground contact-shadow distance (uv2), walls on Structures (inked creases),
  grade presets + applier, per-scene palettes + painted regions (`EdgeRecreationScenes.PaintGround`, fills from
  `ground_fill_placeholders.py`). Captures need a `UniversalAdditionalCameraData` with post-processing on, or the grade
  is missing. Measured luminance vs reference:
  - Edges1 (NightBlue): top .46/.60, face .14/.15, lower .24/.33. Value order holds; face reads as faceted slate with
    cracks, lip and creases. Missing: snow dabs (art), tufts (L5), visible cast shadow (A7).
  - Edges2 (DuskOlive): ground (83,71,51)/(84,75,55), face (73,64,49)/(77,70,61), bank (34,33,26)/(36,41,40): match.
    Missing: bank hatching + ink (A13), outcrop grass cap, trees.
  - Edges3 (RainGrey): FAIL, values inverted: water .51/.19 (water surface renders pale), sand .30/.51 (sand top took
    the shelf colour: PaintGround mapping for the sand plateau). Needs L12 water + shore.
  - MC-L8: the stone cobble is painted into T_Fill_Stone itself, not shader code; a quieter fill is an art swap.

- 2026-11-28 **look round 2** (sheets `Tasks/Captures/MovableCliffs_LookRound2_2026-11-28/sheet_edgesN_round2.png`). Built:
  `EdgeRecreationCapture` (Editor helper: `OpenRecreation(n)`, `RebuildAndPaint(n)` = rebuild, water, paint, rebuild,
  `Capture(n, folder, label)`, `CaptureAll`, works in edit mode), MC-L5 tufts (`Utils/Terrain/TerrainEdgeTuftPlacement`
  world-noise clumps; mesher exposes `wallEdges`; assembly `EdgeTufts` child, one submesh + material per palette layer,
  `Painted/EdgeTuft`; `TerrainPaletteLayer.edgeTuftAtlas`; placeholder atlases `edge_tuft_atlas.py`), wet rim
  (mesher uv2.y = distance to the high-side rim; ground `_RimDarken` per layer from `TerrainPaletteLayer.rimDarken`),
  water (`_SunInfluence`, `_LightingMax`, broken `_FoamLine*`; Edges3 has its own `WaterProfile_Edges3`), DirtBank hatching,
  trees (tree1 pine cards at traced positions, `ReplaceTreesInOpenScene`).
  - **Bug fixed (game too):** `TerrainWaterBaker` decided wet texels from base height only, so a plateau inside a water
    body was marked shallow and the compositor painted it river-bed dirt. It now adds `surfaceOffsetMetres`.
  - **Light trap:** the template's `View/Lighting1/Directional Light` is INACTIVE; round 1's scenes were lit by a second
    light. The recreation scenes now keep one light, active, set as `RenderSettings.sun`.
  - **Sun:** behind the cliff (yaw 160-200) casts the shadow toward the camera, but the face renders black (Edges1 face
    luminance 0.001; cast shadow x0.4 and facet step 0.78 do not explain 0; lead not chased). Settled on side-front
    sun (pitch 40-45, yaw 75): tree and outcrop cast shadows show on the ground (A7 partly), facets differ in tone.
  - **Capture traps:** a light or preset change and `Camera.Render` in the same `execute_code` call renders the OLD
    lighting; set in one call, capture in the next. After `OpenRecreation` or `RebuildAndPaint`, live baking lags: an
    early capture shows camera-background holes (blue ground, missing outcrop). Focus Unity, wait, capture again.
  - Verdict (harsh): **Edges3** close on value (sand 100 / water 28-41 / shelf 68-84 vs ref 121 / 40-55 / 77-85),
    wet rim and moss tufts read; fails A12 (no visible broken foam line offshore, sand wall band 0.15 m above water),
    A14 (sand outline smooth). **Edges2** best so far: pine forest, rim tufts droop over the outcrop, tree shadows; face
    .23 vs .26; bank hatching not readable (0.6 m bank), A13 open. **Edges1** fails: face 0.06 vs 0.18 because all
    styles share `M_CliffFace_Rock` and its `_FaceColour` is the Edges2 brown (round 1 retuned the material per capture);
    the grade's `_CliffFaceColour` globals are not read by the shader. Snow tufts hang over the rim (A5 partly: the right
    run reads as an even comb).
  - Next: face shader reads the grade wall colours (or one face material per style/scene); foam line visible + sand
    0.4 m; rocky sand outline; tuft clump contrast; then round 3 on all three sheets.

- 2026-11-28 **look round 3** (sheets `Tasks/Captures/MovableCliffs_LookRound3_2026-11-28/sheet_edgesN_round3.png`). Built:
  `Painted/CliffFace` reads the grade's `_CliffFace/Lip/FootColour` globals when `_CliffGradeColoursEnabled` = 1 (material
  values are the fallback); low walls shrink lip/foot bands to 30 % of the wall and show the whole body row once, squeezed.
  `TerrainGradeApplier` runs at `[DefaultExecutionOrder(100)]` and pushes its globals every Update. Tufts: clump noise
  contrast-stretched (x2.5), per-edge coverage from a 20 m world noise, Default clump 3.5 m / 1.5 m (fixture
  `TerrainEdgeTuftPlacementTests`). Water: signed horizontal shore distance baked into the water mesh as uv1 (x metres, y = 1
  valid), foam line drawn from it (`_FoamLineWobbleMetres`); a water cell is kept if any of its 3 x 3 ground samples is under
  water (bites smaller than a cell had no water). Shore style rocky (roundness 0.2, notch 0.3, jut 0.25, runs 1-6 m; fixture
  `ShoreOutlineKeepsHardCornersLikeRock` replaces `ShoreIsSmootherThanRock`, old settings fail 6/20 seeds). Sand 0.4 m.
  `RecreationLayer` takes a tint (Edges1 lower ground 1.5/1.7/1.75, snow 0.85).
  - **Black-face lead closed (one probe at a time):** not lighting. Probe 4 (`_ShadowStrength` 0) lifted the back-lit face
    0.000 -> 0.052; probe 6 (white albedo) gave 0.296. The brown material colour (0.19 sRGB = 0.026 linear) x shade 0.4 x a
    near-zero ambient lands under the 8-bit floor of the LDR grade. Ruled out on the way: tinted-glass feature (draws only
    `StitchTintedShadow` passes, clears to white), tonemapping (None). Found on the way: `TerrainLightingBridge` rewrote
    `_TerrainAmbientColor` every Update with strength 0, so no grade ambient tint ever applied (fixed by execution order).
  - **Water trap found:** `TerrainWaterBaker` updated the persisted mesh sub-asset with `EditorUtility.CopySerialized`; the CPU
    mesh had uv1 but the GPU kept the old layout and TEXCOORD1 received uv0 (debug colour proved it; `UploadMeshData` did not
    help, a Mesh API setter did). The baker now rewrites the mesh through the Mesh API.
  - **Capture trap:** cloud dapple scrolls with `_Time`; two captures 4 s apart differed 5-10 % per region. The three
    recreation presets now have cloud speed 0 (static dapple), so round 3 numbers are reproducible; earlier rounds' are not.
  - **Decisions (recorded, owner asleep):** Edges1 (NightBlue) sun behind the cliff, pitch 65 yaw 165 (cast shadow 3 m onto
    the lower ground, A7); Edges2 (DuskOlive) keeps the side-front sun 40/75 because the reference face (88,74,56) is brighter
    than its ground (53,51,39), which a back light cannot give; Edges3 keeps 45/75. NightBlue filter (1, .95, .85), exposure
    1.3, walls face (.42,.47,.66) lip (.55,.58,.70) foot (.37,.41,.58). DuskOlive walls face (.52,.45,.36) lip (.62,.55,.45)
    foot (.44,.38,.30). Foot colour about 0.85 of the face everywhere: a darker foot reads as a constant black stripe (A4).
  - Measured (capture / reference, sRGB luminance, static clouds):
    Edges1 face .15-.16 / .155, top .47-.54 / .44-.47, lower .20-.24 / .30-.32.
    Edges2 face .22-.27 / .30, ground .22-.25 / .20.
    Edges3 sand .39 / .50, water .14 / .17, shelf .31 / .30.
  - Verdict (harsh). **A0 fails on all three.** Edges1: face value and cast shadow now right, cliff reads as faceted slate,
    but the top is a flat grey with no snow dabs or slab cracks, the lower ground is a flat dark slate (.22 vs .31, the tint
    barely moved it: check whether the ground shader clamps `tint`), the right snow run is still close to an even comb, and
    with the sun behind all facets sit on the "away" tone step, so A3 fails. Edges2: outcrop faces now read brown with facets
    and creases; ground too warm and brown against the reference's olive grey; **A13: the bank face points away from the
    camera** (the pit is on the far side), so no face art can ever show; hatching must be drawn on the pit floor beside the
    foot (ground uv2 already carries distance-to-foot). Edges3: rocky sand outline and a broken foam line now read; missing the
    dark wet-sand band between the sand top and the foam line, pebble islands, a darker sand top with pebbles (.39 vs .50 but
    flat); the shelves are soft fuzzy blobs (A14 fails for shelves: they render under water through the depth fade, so their
    outline blurs); the water is blotchy noise, busier than the reference (A8); the foam line stops at tile seams.
  - Per item: A1 E1 PASS E2 PASS. A2 E1 FAIL (1 notch in ~60 m) E2 PASS E3 PASS. A3 E1 FAIL E2 PASS. A4 E1 PASS E2 PASS E3
    FAIL (uniform pale band on the sand edge). A5 E1 FAIL (right run) E2 PASS. A6 E1 FAIL marginal (face/top .30 vs .35 rule;
    the reference itself is .34) E2 FAIL (face ~ ground; the reference has face > ground, so MC-L9's rule and Edges2 disagree:
    judge Edges2 by the reference) E3 PASS on order, sand 22 % dark. A7 E1 PASS E2 PASS E3 FAIL. A8 E1 PASS E2 PASS E3 FAIL.
    A9 PASS all. A10/A11 not in any scene. A12 FAIL (pebbles, wet band). A13 FAIL. A14 E1 PASS E2 PASS E3 FAIL (shelves).

- 2026-11-28 **look round 4** (sheets and 50/50 overlays `Tasks/Captures/MovableCliffs_LookRound4_2026-11-28/sheet_edgesN_round4.png`,
  `overlay_edgesN_round4.png`; tool `Tools/terrain_edge_mock/recreation_compare.py <N> <capture> <label>` writes both and prints
  region luminance + spread for capture and reference).
  - **Observer corrections to round 3 (override its table):** Edges1 A14 FAIL (near-straight rim with one bend) and A0 (flat top and
    lower ground; reference top is dense snow dabs + slab cracks, lower has frost patches + grass). Edges2 A2 + A14 FAIL (even zigzag
    of equal panels, planks not rock; ground flat brown vs dark olive-grey). Edges3: stair-stepped sand outline, grey sand, blurry
    shelf blob, near-black water. Composition: no capture laid out like its reference; layout matching became work item 0.
  - **Built:** layouts retraced on a 100 px grid (`EdgeRecreationScenes`): Edges1 = 7 m main block + 1 m child `Edges1_LeftTier`
    (ledge 0.25 m) so the left face is taller and the jut corner at x 775 shows its east face; Edges2 outcrop closed at x ~1850
    (round 3 extended it 30 m right) with style `CliffStyle_Outcrop` (runs 3-10 m, jitter 0.2, juts 0.3-0.9 m); Edges3 water
    1.6 m, sand 1.75, shelves 1.35, needles 2.9, so shelves read as crisp slabs over a deep floor. `RelayoutOpenScene(n)` replaces
    only plateaus/water/trees (a full `Build` drops the hand-set light and grade). Busy 1024 px ground fills with per-fill (or per-
    channel) `FILL_GAIN` (`ground_fill_placeholders.py`); Edges1 snow repeats every 8 m. `notchSideSkewMaxDegrees` per style (Rock 22,
    DirtBank 30, Shore 55 with ragged non-parallel bite floors); Rock notch depth 0.4-1.4 m (was 0.6-2.5). Face shader: back-lit
    facets split by side (`_BackLitSideSteps`), per-scene face atlas via `TerrainGradePreset.wallFaceAtlas` (globals
    `_CliffGradeFaceAtlas`/`Enabled`); Edges2 uses generated `CliffFace_Strata.png`. Snow tufts are heavy drapes. Ground
    `footHatch` per palette layer (`_FootHatch*`). Water: `_WetBandColor/_WetBandWidthMetres` band inside the foam line, sparse
    glints `_GlintAmount`; shore distance also measured against exact plateau outlines (seam-free, sub-metre).
  - **Decisions (owner asleep, recorded):** MC-Q1 "placeholders now" includes ground fills. **MC-L8 amended:** a ground layer's
    luminance spread (p90-p10) matches the reference's same region within +-30 %; the 12 % rule contradicted the references
    (Edges1 snow .44, lower .21, both busier than its face .06). A8 is judged the same way. **MC-L3b:** until Biomes, the scene's
    grade preset may override the face atlas (one wall material serves every style). Traces carry control points only at real
    corners: every segment rolls its own notches, so a dense trace multiplied the notch rate into battlements.
  - **Leads closed:** palette `tint` never reaches the ground material (`ApplyToMaterial` ignores it; round 3's tints did nothing);
    the Edges3 sand "stair-steps" were rectangular notches with sides perpendicular to an east-west run (+-15 deg), not the paint mask.
  - Measured (capture / reference, sRGB luminance, static clouds; spread in brackets):
    Edges1 top .72 / .67 (.45 / .44), top-left .54 / .45, face .14 / .17, lower .29 / .32 (.19 / .21).
    Edges2 ground .184 / .185 (.08 / .11), rgb (48,47,35) / (47,47,38); pit side .14 / .15; face .25 / .27; outcrop top .16 / .16.
    Edges3 sand .58 / .57 (.13 / .20), wet band .35 / .34, shelf .33 / .32 (.06 / .13), water .135 / .170.
    Line offsets on the overlays (fraction of image width): Edges1 rim <= 1 % left and diagonal, 2 % right; foot 1 % left, 2 % right,
    4.5 % at x 1000 (the reference has a snow mound at the foot there). Edges2 bank 1 %, outcrop foot 2 %. Edges3 sand 1-2 % (one
    jut 3 %), foam 1 %, shelf top 1 %, shelf bottom 2-5 % (one jut).
  - **A13 probe (open):** with `_FootHatch` = 1 on every layer and width 6 m, strokes appeared on the outer (0 m) side of the Edges2
    bank line and none on the pit floor, although the mesher picks the low side by sampled offsets and the pit polygon is on the
    reference's left. Next: debug-colour uv2.x on the pit floor.
  - Verdict (harsh). **A0 FAIL on all three**, though silhouettes now line up within ~4.5 %. Edges1: dabs read as petal clusters,
    the lower ground has no pale frost dabs or foot snow mound, the face lacks the reference's heavy fissures, rim drapes are thin,
    the left tier shows a double ledge band. Edges2: the outcrop is a plain strata slab (reads planked masonry), no cave mouth, sparse
    grass cap, no bank hatching. Edges3: closest; water too dark, no pebble islands, faint shelf striations, needles bank a black wall.
  - Per item: A1 E1 PASS E2 PASS. A2 E1 PASS E2 PASS E3 PASS. A3 E1 PASS marginal (back-lit side steps) E2 FAIL (one plane).
    A4 E1 FAIL (constant ledge band) E2 PASS E3 PASS marginal (wet band 1.2 m everywhere, wobbled). A5 E1 FAIL (thin even drape
    line) E2 FAIL (cap only at the ends). A6 E1 FAIL marginal (face/top .19 vs reference .25) E2 PASS by the reference E3 PASS.
    A7 E1 PASS E2 PASS E3 FAIL. A8 PASS all (amended rule). A9 PASS all. A10 n/a. A11 E1 partial (stacked tier reads, ledge is a
    band). A12 FAIL (no pebble islands, ink line not broken). A13 FAIL. A14 E1 PASS marginal E2 FAIL marginal (too plain) E3 PASS.

- 2026-11-28 **look round 5** (sheets and 50/50 overlays `Tasks/Captures/MovableCliffs_LookRound5_2026-11-28/sheet_edgesN_round5.png`,
  `overlay_edgesN_round5.png`; intermediate captures round5a-c kept in the same folder for the A13 and paint probes).
  - **Observer corrections to round 4 (override its table):** every cliff face read as a wooden plank fence (regular equal-width
    vertical streaks in the atlas, equal-width facets, ruled rim and foot lines, an Edges1 double ledge band), so A3, A4, A14 FAIL on
    Edges1 and Edges2 and A0 FAILS on all three. Edges1 snow dabs were petals; the reference has round soft smudges in white masses
    and large cloud-shadow bands crossing top, face and lower ground (MC-L7). Edges2 outcrop was a thin pale slab; the reference is a
    dark grey-brown stone mass with trees on top and a cave mouth; pines are larger, khaki and blue-grey. Edges3 shelves were raised
    cardboard slabs (they sit under the water in the reference), the left arrow slab has no counterpart, the sand rim was polygonal,
    the foam a thick fuzzy rope, the water flat, the needles bank a black wall.
  - **Built:** face atlases regenerated (`cliff_face_atlas.py`: Rock = 15 bulging columns, widths 54-297 px, CV .55, forking
    fissures, frost dabs on bulges; Strata = uneven courses 72-169 px with slanted unaligned joints; ragged lip and foot bands).
    `PaintedCliffFace`: lip and foot band heights vary along the wall by noise (`_LipBandRangeMetres` .12-1.3, `_FootBandRangeMetres`
    .25-1.9) and every facet gets a hashed value jitter (`_FacetValueJitter` .12). Cloud dapple: `TerrainGradePreset.cloudStretchAlongWind`
    and `cloudAmbientShare` (pushed in `_TerrainCloudWind.zw`, now float4) stretch cells into bands and darken ambient too, so back-lit
    faces carry the bands (NightBlue 3.5 / .6, strength .5, scale 30). Tufts per palette layer: `edgeTuftSizeScale`, `edgeTuftCoverageMin`
    (0 = default; placement runs once per layer with the same seed). New atlases: `EdgeTufts_SnowPiles` (foot heaps), merged-silhouette
    `EdgeTufts_Snow`, drooping `EdgeTufts_ForestGrass` cap. Fills: round-smudge snow and frost, darker shelf striations, pebble sand,
    red-brown needles (gain (1.9,1.3,1.25)). Water: ripple dashes (flat 4-8x, torn ends, clustered streaks), kelp, pebble islands,
    pale + ink foam line; the old foam band and shore stroke switch off at width 0 (they did not before). Ground: foot hatch strokes run
    across the band from the foot (direction from the distance gradient, derivatives hoisted out of the branch), warm strip colour, and
    a ragged gradient wet rim (`_RimDarkenRaggedness`). Layouts: Edges1 tier is a sibling 8 m block (no double ledge); Edges2 outcrop
    4 m with a cave notch, cave arch card (`cave_arch_card.py`, `Edges2_CaveArch`), tinted pines; Edges3 shelves use the Shore style at
    0.25 m under water, the arrow slab became a ragged underwater shelf top-left, the lower shelf meets the foam line, needles a 0.6 m
    DirtBank ledge. `PaintGround` paints from `TerrainSurfaceField.Sample` (the mesher's source), not the clean outlines.
  - **A13 closed (diagnosis):** the hatch was never on the wrong side. uv2.x = 1.5 means "no wall in reach" but the shader read it as
    a distance, so round 4's probe width of 6 m hatched every vertex far from walls (the outer ground). Red-ink probe at the real width
    (0.8 m) put strokes on the pit floor and at the outcrop foot. The reference bank is a sloped hatched band on the pit side under a
    pale lip, so hatching the pit floor is the design. Fixed: band only where uv2 < 1.45, width capped at 1.4 m.
  - **Decisions (owner asleep, recorded):** Edges2 outcrop 4 m, not 8.5: measured at this camera 8.5 m spans 460 px, 4 m about 200 px
    (the reference wall); "thin slab" was mass and colour, not height. Tree tints are `_BaseColor` above 1 (khaki (1.9,1.75,1.25), blue-grey
    (1.4,1.55,1.75)) because the colour multiplies green card art; `PlaceTrees` rewrites them on every relayout. Edges3 sea floor is Grass
    and shelves Dirt (both shelf fill) because the stone-dirt pair drew a pale band inside the sand edge. Shore style runs .8-3.5 m, notch
    .15-.6 m, skew 35: runs of .4-2.2 m with skew 55 shredded the sand into glass shards.
  - **Found, open (next round):** edge-tile transitions are centred on the paint boundary; at a vertical wall both halves show, so the top
    layer bleeds onto the lower ground in front of the foot (Edges1 pale strip with an ink edge) and the lower layer onto the rim at juts
    (teal blobs). Field and paint agree exactly (probe at the foot: both say top plateau), so the fix is no blending across a wall edge in
    the composite, not the paint. Rim tuft cards at acute corners stick out as long white bars (Edges1 jut).
  - Measured (capture / reference, sRGB luminance; spread in brackets): Edges1 top .744 / .674 (.41 / .44), top-left .617 / .452, face
    .158 / .167 (.13 / .06), lower .289 / .318 (.17 / .21). Edges2 ground .169 / .185 (.08 / .11), outcrop top .162 / .156, face .326 / .274
    (region now crossed by pale tree cards; spread .35 vs .10 says contaminated). Edges3 sand .557 / .573 (.34 / .20), wet band .336 / .337,
    shelf .315 / .322 (.08 / .13), water .160 / .170 (.040 / .046).
    Line offsets (fraction of width): Edges1 rim <= 1 % everywhere, foot 2 % left, 4 % right (reference snow mound). Edges2 bank 1-2 %,
    outcrop foot ~2 %. Edges3 sand 1-2 %, foam 1 %, shelf top and bottom 1 %, needles edge ~2 %.
  - Verdict (harsh). **A0 FAIL on all three**, but the fence is gone. Edges1: the face now reads as rock columns with fissures and the rim
    drapes clump with gaps; it fails on the foot (snow piles merge into a flat white strip over a pale painted band), the teal blobs at the
    juts, a too-bright top-left, and dapple that reads as blotches, not the reference's big diagonal band. Edges2: composition matches
    (outcrop, cave mouth, drooping cap, pale khaki and blue-grey pines), but the outcrop face still reads as pale boards at thumbnail size
    and the pines are flat silhouettes with no frond ink (owner art). Edges3: closest; shelves under water with striations, ragged sand,
    broken foam, flat dashes; fails on a flat even shelf tone, almost invisible pebble islands and kelp, a residual pale band on the sand's
    left edge, and the needles meeting the sand as a dark wall rather than a soft dirt slope.
  - Per item: A1 E1 PASS E2 PASS. A2 PASS all. A3 E1 PASS E2 PASS marginal. A4 E1 FAIL (foot strip) E2 PASS E3 PASS marginal. A5 E1 rim
    PASS foot FAIL, E2 PASS. A6 E1 FAIL marginal (face/top .21 vs .25) E2 PASS by reference E3 PASS. A7 E1 PASS E2 PASS E3 FAIL (no cast
    shadow). A8 PASS all. A9 PASS all. A10 n/a. A11 n/a (the Edges1 tier is now a sibling). A12 FAIL marginal (ragged, wet rim, broken foam
    line all read; pebble islands barely visible). A13 FAIL marginal (cause fixed; the band reads thin from this camera, not judged at a
    crop). A14 PASS all.
- 2026-11-28 **look round 6** (sheets and overlays `Tasks/Captures/MovableCliffs_LookRound6_2026-11-28/sheet_edgesN_round6.png`,
  `overlay_edgesN_round6.png`; intermediates round6a/b kept).
  - **Observer corrections to round 5 (override its table):** Edges1 foot was a jagged flat white paper band (A4, A5 FAIL), rim drapes
    even white shark-teeth with a dotted line and long white bars at the right-hand jut, teal blobs on the jut rims. Edges2 outcrop read
    as a wooden shack (brown, grain lines, dark doorway; A0, A3 FAIL; face .326 vs .274), pines too pale, yellow-green, flat silhouettes.
    Edges3: an even-width grey ring around the sand (A4 FAIL), ripple dashes read as glyphs in rows, shelf striations across open water,
    foam line almost gone, sand speckle too dark and dense, the needles plateau meeting the sand as a dark wall line.
  - **Built:** `PaintedGround` edge-tile composite cuts hard at walls (within 1.0-1.4 m of a valid uv2 foot/rim distance it replaces the
    dual-grid transition with one splat tap 0.3 m away from the wall; ink and rim of the transition fade there). Foot drift
    (`_FootDrift` per lower layer, `_FootDriftWidth`, `_FootDriftSourceLayer`): the source layer's own fill dabs thin out with distance
    from the foot. `PaintedWater`: `_WetBandWidthVariation` (noise-varied gradient band, not a ring), `_RippleDabFlow`/`_RippleDabFlowAngle`
    (irregular flowing tapered blobs, no rows, no cuts), `_FoamLineWaveMetres`/`_FoamLineWaveScaleMetres`/`_FoamLineGapScaleMetres`
    (wavy line, long dashes). Tuft cards clamped to their wall segment (fixture `CardsNeverOverhangTheirWallSegment`, seen failing with
    the clamp removed: seed 1 overhangs 0.21 m), clump-scale sizes 0.55-1.5, foot cards lean their bottom edge out 0.25-0.6 x rise.
    `TerrainWaterBaker` re-rasterises the water masks inside plateaus at plateau height (3x3 max offset), so a plateau just above water
    no longer gets a 1 m band of river-bed Dirt along its rim. `EdgeRecreationScenes.ApplyRecreationMaterialValues` (run by PaintGround)
    owns every recreation ground and water value that was hand-set (Edges1 drift, Edges2 hatch 1.2/.6, Edges3 rim raggedness, hatch, all
    water values); Edges3 sea floor `Fill_SeaFloor`, sand foot-hatched at the needles bank, sand 1.66 m (6 cm over water, was a 15 cm
    kerb); Edges1 trees `M_Tree_Snow`, Edges2 trees placeholder layered-frond cards `Pine_Khaki`/`Pine_BlueGrey` (`pine_card.py`,
    PLACEHOLDER, the owner repaints). Atlases regenerated: Strata = rounded ink-outlined stone blocks, no grain, greyscale, body mean 118
    (was 140); cave arch = 11 rounded blocks round a dark arch; Snow drapes = dab clumps 34-54 % coverage; SnowPiles = wide low mounds;
    fills Sand (pale fine grain, 700 dark pebbles), Shelf (brown-grey, long striations, gain 1.4), SeaFloor, BlueGround gain 1.52.
    Presets: NightBlue cloud scale 40, wind (0,1), stretch 3, strength .6, ambient share .5, wall colours x1.25; DuskOlive wall colours
    grey-mauve (.63,.60,.76); RainGrey sun elevation 30.
  - **Found:** (1) NightBlue's cloud dapple never drew in the Edges1 frame in rounds 4-5: the stretched world noise put the frame in a
    cloud gap, and round 5's "dapple blotches" were the snow fill's own dark gaps. Placement is world-position luck, so tune it with a
    sweep (Terrain.md). (2) Every water-covered texel is Dirt river bed by design (`SurfaceWater_BeatsThePaintOverlay`), so shelf and sea
    floor cannot differ by layer; Edges3 keeps both on Dirt (`Fill_Shelf`) and hides the bed under open water with `_DeepColor` alpha 1.
    (3) The Edges1 foot strip, the jut blobs and the Edges3 sand's pale inner band were all the edge-tile transition straddling a wall.
  - **Decisions (owner asleep, recorded):** game compositor rule kept (deep or shallow water = bed); recreation-scoped opaque deep water
    instead. Needles bank: hatch band on the sand side, not a ramp (no ramp along a whole edge exists yet). Placeholder pine cards are
    owner art to repaint (swap guide row owed).
  - Measured (capture / reference): Edges1 top .677/.674, top-left .522/.452, face .173/.167 (spread .16/.06), lower .317/.318; face/top
    .256/.248. Edges2 ground .169/.185, ground-left .163/.148, face .241/.274 (rgb 66,60,52 vs 72,69,64; spread .28 vs .10, still crossed
    by pine cards), outcrop top .162/.156. Edges3 sand .616/.573 (spread .16/.20), wet band .288/.337, shelf .318/.322 (spread .13/.13),
    water .161/.170 (.036/.046). Line offsets (fraction of frame): layouts unchanged except Edges3 sand height; Edges3 sand 1-2 %, shelf top
    ~1 %, foam ~3 % high (it hugs the sand at 0.8 m, the reference line sits on the shelf edge) and it also runs up the sand's left side.
  - Verdict (harsh). **A0 FAIL on all three, marginal on Edges1 and Edges3.** Edges1: foot now buried in fading dabs, rim drapes clump,
    one dark band over top-left and face, snowy pines; fails on a foot band thinner than the reference's broad drift climbing the face,
    a thin vertical sliver at the jut and a top-left still .07 bright. Edges2: stone outcrop with a cave arch and darker layered pines;
    fails because the outcrop reads as a masonry ruin wall (blocks too regular and large, big black crevices) and the pines read as fern
    fronds; face .03 dark. Edges3: sand meets water directly, foam line visible, shelves striated under water, flowing ripple blobs;
    fails on the foam line's position, the top-left shelf reading as a pale raised slab, no visible cast shadow, a still-dark wet band.
  - Per item: A1 E1 PASS E2 PASS. A2 PASS all. A3 E1 PASS E2 PASS (stone blocks, facets differ). A4 E1 PASS marginal (jut sliver) E2 PASS
    E3 PASS (ring gone). A5 E1 PASS (rim clumps, foot dabs with gaps) E2 PASS. A6 E1 PASS (face/top .256 vs .248) E2 PASS E3 PASS. A7 E1
    PASS E2 PASS E3 FAIL (sun at 30 deg, still no readable cast shadow). A8 PASS all. A9 PASS all. A10 n/a. A11 n/a. A12 PASS marginal
    (ragged, wet rim, broken ink, visible foam; islands faint). A13 FAIL marginal (not crop-checked this round). A14 PASS all.
- 2026-11-28 **look round 7** (sheets and overlays `Tasks/Captures/MovableCliffs_LookRound7_2026-11-28/sheet_edgesN_round7.png`,
  `overlay_edgesN_round7.png`; intermediates round7a/b kept).
  - **Observer corrections to round 6 (override its table):** Edges1 face texel scale ~3x too coarse (few wide columns), a light/dark
    stripe pair at every crease (folded fabric), clean face (no snow specks), hard dark rim line with small caps; A0, A3 FAIL. Edges2
    pines flat pale fern fronds with gaps; outcrop a masonry ruin with a thin free-standing left slab. Edges3 shelf scratched-metal
    crossing lines, too pale with a hard outline on every side, a black blob in the left water, foggy sand, an ink seam at the sand,
    the needles meeting the sand as a dark wall; A0, A12 FAIL.
  - **Built:** Rock atlas = 45 thin columns per 16 m (12-110 px, bulge 5-12 instead of 40-65: the bulge was the curtain), 36-60 short
    fissures, foot a gentle darkening (the outlined foot mounds read as cave arches). Strata = 7 large warped rock forms, planar lit
    top band and dark underside, thin fading cracks, x1.7 contrast, vertical wrap (fixes the lip/foot seam rectangle). `Painted/CliffFace`:
    `_FacetToneSoftness` (continuous facet tone; recreations 0.85, jitter muted with it) and face snow from globals `_CliffSnowColour` /
    `_CliffSnowCover` (rim spill, body specks, foot climb; clumped soft dabs) pushed by `TerrainGradePreset.wallSnowColour/wallSnowCover`.
    Ground uv2 wall reach 1.5 -> 3.0 m (`WallDistanceReachMetres`; shader validity 2.95, band caps 2.9; edge-tile hard cut and contact
    shadow keep their 1.0-1.4 m / 1.5 m widths). `PaintedWater`: `_DepthSoftenMetres` (13-tap ring-averaged depth for colour only, shelf
    edges fade) and `_FoamLineMaxDepthMetres` (foam only over shallow shelves). Layout: Edges1 main front passes through the tier corner
    (sliver gone); Edges2 rim without the traced recess (its side walls read as slabs), cave arch on the straight run; Edges3 shelf runs up
    under the sand (`Edges3_AShelf` / `Edges3_ALeftShelf` sort before Sand so Sand wins overlaps), left shelf 1.2 m, needles step 0.35 m,
    props (`prop_cards.py`: rock piles, barrel, rock stack via the tree prefab) casting shadows. Pines: dense jagged drooping clump stacks
    (`pine_card.py`, 4th pass), `Pine_Snow` for Edges1 (tint white). Fills: shelf striations parallel, curving, never crossing; sand fine
    grain + blue-grey pebbles, no fog; new `Fill_MossTop` (Edges2 outcrop top) with moss drape tufts. `ApplyRecreationWallValues` writes
    the wall material and the NightBlue/DuskOlive preset values (dapple scale 30, wind 20 deg, stretch 2; DuskOlive wall colours
    scaled by measured ratio). Edges3 needles shed their fill onto the sand (`_FootDrift` stone, source Forest) instead of hatching.
    Kelp 1.2 m at alpha .3 (one 3 m kelp blob was the black hole), islands 0.3 m / 2 m reach. Fixture `TerrainWaterBakerPlateauTests`
    (2 tests): seen failing with the 3x3 max-offset loop reverted (shallow 255 at 0.3 m inside the rim), green restored. Swap guide
    `Docs/Terrain/MovableCliffsArtSwapGuide.md` (every placeholder incl. `Pine_*`, `Fill_SeaFloor`, `Prop_*`).
  - **Found:** (1) The first capture after a shader edit renders walls black (async shader compilation): always take a low-res warm-up
    capture first. (2) Sand 3 cm over the water z-fights in triangle-sized blocks; 6 cm is the floor. (3) The Edges1 diagonal line is a
    facet corner crease at world x 90.7 (vertical in world, slanted by perspective), not a tile-seam crack (W15 found no crack path).
    (4) Region means alone pick lucky dapple; a sweep scored on region error minus 0.3 x the 20x6 luminance-grid correlation of the top
    300 px picked scale 30 / 20 deg (err .103, corr .57 vs .118 / .43 before).
  - **Decisions (owner asleep, recorded):** continuous facet tone overrides MC-L2's three hard steps for recreations (minor creases read
    as fabric; juts still step). uv2 reach 3.0 m is global, not recreation-only. Snow on faces is a grade-preset property (one wall
    material serves every scene). Needles bank = fill drift band, not a ramp.
  - Measured (capture / reference): Edges1 top .703/.674, top-left .479/.452, face .177/.167 (spread .10/.06), lower .351/.318.
    Edges2 ground .169/.185, ground-left .176/.148, face .264/.274 (rgb 72,66,59 vs 72,69,64), open wall (1400-1600, 300-380)
    .311/.293 spread .08/.14, outcrop top .152/.156. Edges3 sand .572/.573 (spread .08/.20), wet band .324/.337, shelf .298/.322,
    water .172/.170. Line offsets: Edges1 unchanged (rim within ~1 %); Edges2 rim ~1-2 %, outcrop foot ~3 % short at x 1500-1700;
    Edges3 sand ~1 %, foam ~3 % (was 7.5 % at a 1.8 m offset; 1.0 m now).
  - Verdict (harsh). **A0 FAIL on all three; Edges1 and Edges3 marginal.** Edges1: one columnar rock mass with snow spill, foot drift
    climbing the face, snowy pines; fails on too little pale spill and dapple over the upper third, columns leaning with perspective,
    lower ground .03 bright, blocky snow caps on the pines. Edges2: one continuous wall with the arch, moss top, distinct blue-grey
    pines; fails because the outcrop reads as a low pale plastered wall (open wall flat, spread .08 vs .14; foot 3 % short), not a tall
    shaded rock mass, and the khaki pines read pale and washed out. Edges3: pale grainy sand with shadow-casting props, foam on the
    shelf, shelf fading into the water; fails on even sand (spread .08 vs .20), a 2 px ink seam (the 6 cm Shore face in the dark foot
    colour), invisible top-left ledges, no foam over the left half of the shelf, faint striations.
  - Per item: A1 E1 PASS E2 PASS. A2 PASS all. A3 E1 PASS (minor creases soft, juts step, corner creases) E2 PASS marginal. A4 PASS all
    (jut sliver gone). A5 E1 PASS E2 PASS. A6 PASS all (E1 face/top .25 vs .25; E2 matches the reference order). A7 PASS all (E3 props
    cast shadows). A8 PASS all. A9 PASS all. A10 n/a. A11 n/a. A12 PASS marginal (ragged, wet rim, faint islands, foam; seam ink line).
    A13 FAIL marginal (moss drape over the lip seen; bank not crop-checked). A14 PASS all.

- 2026-11-29 **look round 8** (sheets and overlays `Tasks/Captures/MovableCliffs_LookRound8_2026-11-29/sheet_edgesN_round8.png`,
  `overlay_edgesN_round8.png`; Edges2 intermediates round8a-c and Edges1/3 round8a kept).
  - **Observer corrections to round 7 (override its table):** Edges1 and Edges3 close (A0 marginal fair); **Edges2 regressed on A0**: outcrop
    a pale lavender concrete planter with thin flat walls, cave a culvert with a masonry arch, left wall a free-standing slab; pines washed
    out and translucent. Edges1 face snow read as hard paper stickers, faint vertical panel seams. Edges3 props pale mint pillows, sand
    bottom still inked.
  - **Built:** Edges2 rim retraced (left block falls to an inner corner at x 1470, bite, block jutting toward the camera, front rim y 252-292;
    foot meets the reference trace within ~10 px at x 1460-1560). Outcrop top = forest floor (`Fill_ForestFloor`, trees on it) with the rim
    lane used as a lighter rock lip (`_RimDarkenColor` (1.6,1.5,1.5) above 1 lightens; width 0.4 m ragged). New face atlas
    `CliffFace_Plateau` (`cliff_face_atlas.py --style Plateau`: Voronoi rock planes, contrast x0.38, ink on 22 % of seams) on DuskOlive with
    neutral-warm wall colours (face (0.56,0.54,0.55)). Cave = `CaveMouth.png` (irregular dark hole, moss ring, stippled shadow halo;
    `cave_arch_card.py`) on a 3.4 x 2.9 m quad turned to the local wall direction; arch prop gone. `CliffStyle_Outcrop` rolled detail
    nearly off (notch .05, jut 0). Pines (`pine_card.py`): 3 px ink on every clump, lit/mid/shadow/deep tiers, binary alpha; khaki tint
    (0.86,0.84,0.80); `Pine_Snow` soft blue-shaded dabs. Wall mesh (`TerrainSurfaceTileMeshBuilder`): normals smoothed across creases
    under `MinorCreaseMaxDegrees` 45 (`SmoothMinorWallCreaseNormals`) and uv.x made continuous across the same creases
    (`MakeWallAlongUvContinuousAcrossMinorCreases`), with fixtures for both (4/4). `Painted/CliffFace` snow: dabs fade from 35 % to 100 % of
    the radius, peak opacity .55-.85, deeper dabs fainter, blue ring shading; NightBlue cover (1.0, 2.6, 0.6, 1.6). `_FacetValueJitter` 0
    (its quantised-normal hash would stripe smoothed facets). Fill_BlueGround gain 1.38; Fill_Sand grey wet dapple + pebbles (blurred spread
    .204); props dark grey inked angular stones (`prop_cards.py`). RainGrey wall colours wet-sand grey; Edges3 sand rim 0.8 x 1.7 m ragged;
    left shelf 1.3 m. Every preview path in `Tools/terrain_edge_mock` now goes to a gitignored `previews/` folder next to the scripts.
  - **Found:** (1) Rolled notches put a vertical ink crease on every notch side: notch .35 / width 1.2-3.5 m gave thin fins, .1 still eight
    panel lines; trace corners give the bites. (2) Panel seams had two causes: per-piece normals (outline pass) and per-piece uv.x restarting
    at every corner (atlas columns break). Deriving the along-coordinate in the shader from world position x interpolated normal streaks
    (100 m positions x a rotating tangent); the fix belongs in the mesh. (3) Edges3's "ink seam" in round 8a was the black first-capture wall
    (strip pixels exactly 0,0,0; a red probe showed (128,50,50)), not the colour; a 1 px Roberts line stays on the sand edge. (4) Compressing
    the atlas contrast lifts the dark majority: face .287 -> .352 at the same colours. (5) A south-facing card on a diagonal wall half sinks.
  - **Decisions (owner asleep, recorded):** minor creases are smooth up to 45 degrees (MC-L2 "crease at every corner" now means corners over
    45 degrees; the references paint gentle bends as one face). The cave is a painted hole, not a framed arch (observer). Edges2 top is the
    forest floor, separated by the rim lip lane, not a moss fill.
  - Measured (capture / reference): Edges1 top .703/.674, top-left .479/.452, face .179/.167 (spread .10/.06), lower .324/.318.
    Edges2 ground .169/.185, face .268/.274 (rgb 73,67,54 vs 72,69,64), open wall (1400-1600, 300-380) .249 spread .143 (target .14),
    outcrop top .162/.156 (rgb 43,41,30 vs 35,40,39: ours warmer, not darker). Khaki pine p98 (203,173,128) / (211,184,135), p10 (15,3,3) /
    (17,10,5); pines are the frame's brightest objects (top 1 % = pine fronds; the reference's top 1 % is fire, out of scope). Edges3 sand
    .547/.573 spread .203/.204, wet band .328/.337, shelf .298/.322, water .173/.170. Line offsets: Edges1 rim within ~1 % (layout
    unchanged); Edges2 rim within ~1-2 %, foot ~1 % at x 1460-1560; Edges3 sand ~1 %, foam ~3 %.
  - Verdict (harsh). **A0: Edges1 MARGINAL (near pass), Edges2 FAIL (much improved), Edges3 MARGINAL.** Edges1: one continuous curving
    columnar face, soft blue snow dabs over the upper third, no panel seams; fails on the white rim tuft bars with dashed ink at x 1290-1500
    and the crisp rim ink line (stickers), sparse snow on the lower two thirds. Edges2: grey-brown rock band with a dark mossy cave hole,
    forest top with trees, inked bright pines; fails because the outcrop still reads as a low smooth banded wall, not a plateau mass (no
    thick broken lip, top warmer than the reference's cool dark top, west end a thin sliver), the khaki pines read as zigzag "lightning"
    fronds rather than drooping leaf clumps, and the dirt bank is a thin pale line. Edges3: grainy wet sand, dark inked rocks, faint
    top-left ledges, soft sand edge; fails on wet dapple spread evenly over the sand (camouflage) instead of gathering toward the water,
    the rock stack reading as four stepped slabs, and a 1 px outline on the sand edge.
  - Per item: A1 E1 PASS E2 PASS. A2 E1 PASS E2 PASS marginal (bites from traced corners only). A3 E1 PASS E2 PASS (corners over 45
    degrees crease and step). A4 PASS all. A5 E1 MARGINAL (even white rim bars) E2 MARGINAL (even grass fringe). A6 PASS all (E1 face/top
    .25 vs .25; E2 face > ground > top as the reference). A7 PASS all. A8 PASS all. A9 PASS all. A10 n/a. A11 n/a. A12 PASS marginal (ragged,
    wide wet rim, islands, foam, no black seam; 1 px outline). A13 FAIL (crop-checked: the reference bank is a 30-50 px brown dirt band
    with a pale top edge and hatching; ours a thin pale line). A14 PASS all.

- 2026-11-29 **look round 9** (sheets and overlays `Tasks/Captures/MovableCliffs_LookRound9_2026-11-29/sheet_edgesN_round9.png`,
  `overlay_edgesN_round9.png`; intermediates round9a-c kept).
  - **Observer corrections to round 8 (override its table):** Edges1 near pass (seams gone, face one mass). Edges3 marginal. Edges2 still
    fails A0 (six rounds): outcrop face smooth beige plaster with soft horizontal bands, no rock forms at this distance; the compare `face`
    box measured a pine in front of the wall (face visibly paler than .268); cave a smooth oval with a soft ring (stuck-on decal); pines
    zigzag lightning fronds over a near-black core. Edges3: even camouflage wet dapple, rock stack a staircase of four slabs, sand-edge
    rocks grey pyramids. Edges1: white rim tuft bars with dashed ink at x 1290-1500; no diagonal dapple band across the face.
  - **Built:** MC-L1 face lean in the mesher (`ApplyFaceLean`: feet out by height x tan(lean), coincident feet mitred, normals tilted; foot
    segments and `TerrainSurfaceWallEdge.footOutwardMetres` follow; collider stays vertical; fixture). `TerrainCliffStyle.faceLeanDegrees`
    range 0-70, plumbed through `TerrainSurfacePlateauInput` / `TerrainSurfaceField.FaceLeanDegrees`. Recreation leans: Rock 8, Outcrop 10,
    DirtBank 63, Shore 8. Wall shader: whole-face grade atlas mode (`wallFaceAtlasMetresTall`, row 0 = rim, 16 x 8 m isotropic, alpha =
    1 - warmth, `wallWarmPlaneTint`) and a low-bank look (`wallLowBankMaxHeightMetres` / `wallLowBankColour`: brown slope, pale top edge,
    ink line, broken hatching). `CliffFace_Plateau` regenerated three times: masonry courses (rejected) -> polygonal rock masses -> value
    spread 0.26-0.66 skewed dark, overhang occlusion, 10 % warm planes. Edges2: own `Fill_OutcropTop` (cool dark moss/needle), pit 1.0 m
    deep on a 63-degree DirtBank slope with the low-bank look, `Fill_DarkBank` cooler, wall colours bluer (0.53,0.53,0.62), cave card moved
    out and tilted with the lean (it had vanished inside the leaned face). Cave mouth: jagged opening, layered dark interior, 8 inked framing
    rocks, moss clumps and strands, no halo. Pines: hanging leaf "hands" (stem + 4-5 drooping rounded leaves), 10 overlapping tiers, front
    hands, foliage to ~95 % of the card (shells and pagoda versions rejected in between). Edges1: `EdgeTufts_Snow` soft overhang lobes (no
    ink), `Painted/EdgeTuft` queue `AlphaTest+51` (kills the Roberts ink around every tuft), snow spill 3.0 m with body specks 1.0, cloud
    ambient share 0.9. Edges3: `PaintedGround` `_RimWetDapple` (sand 0.6, reach 2.9 m), RainGrey low-bank look for the needles slope,
    rounded inked boulder pile and stone cluster props tinted 0.66. `recreation_compare.py` Edges2 `face` box -> (1420,300,1520,400).
  - **Found:** (1) Every style asset already serialised lean 8, so wiring lean tilted every wall in the game 8 degrees (MC-L1 intent;
    owner sees it at the wave 2 walk). (2) A wall-mounted card must follow the lean. (3) The Roberts outline inks wherever layers 7-10 have
    normal-capture coverage, and that capture draws the wall behind an alpha card, so every opaque-queue card's silhouette was inked; a
    material renderQueue set from execute_code does not reach Entities Graphics, the shader Queue tag does. (4) A flat cyan-blue wall in a
    capture is Unity's async-compile placeholder (as black is for a changed variant): capture again. (5) Rim wet dapple at strength 1 bleached
    the dry sand flat (.612 vs .573). (6) Shore lean 60 turned the 6 cm sand step into a grey ledge band; the 1 px sand-edge line is the
    Roberts normal crease of that step and needs either no wall below ~0.3 m or up-facing normals on tiny steps.
  - **Decisions (owner asleep, recorded):** MC-L1 lean is live for every style (default 8). A dirt bank is a 60-65 degree slope, not a
    vertical step (A13). Per-scene wall art rides on the grade preset (whole-face atlas, warm tint, low-bank look), never on a second wall
    material. Edge tufts render in the transparent queue and carry their own edges in the art.
  - Measured (capture / reference): Edges1 top .702/.674, top-left .476/.452, face .192/.167 (spread .12/.06), lower .384/.318 (falling-snow
    particles move this box run to run: .329-.384). Edges2 ground .169/.185, ground_left .168/.148 (rgb 44,42,34 vs 34,38,36), outcrop top
    .150/.156 (rgb 34,39,35 vs 35,40,39: hue now matched), face box .200/.311 (still polluted by pine foliage; the open wall reads mid grey
    with dark and lit masses). Edges3 sand .556/.573 spread .206/.204, wet band .336/.337, shelf .306/.322, water .169/.170. Line offsets:
    Edges1 rim within ~1 %, foot ~2-3 % lower (lean 8 on 7 m); Edges2 rim ~1-2 %, foot ~1-2 % (about 10 px lower at x 1450-1560 from the
    lean); Edges3 sand ~1 %, foam ~3 %.
  - Verdict (harsh). **A0: Edges1 MARGINAL (near pass), Edges2 FAIL (closest yet), Edges3 MARGINAL.** Edges1: soft snow overhang with no
    ink, dabs over the upper face; fails on a still-missing dark diagonal band crossing the face, face slightly bright, boxy right-hand juts.
    Edges2: grey rock masses with a dark framed cave, cool dark mossy top, a hatched brown bank slope, full drooping-leaf pines; fails because
    the face masses are big flat panels (flagstone, not broken rock), the lip is thin with no drooping grass cap, the east side wall still
    reads as a dark board at x 1890-1990, the bank band has constant width (a path), and the pines' values are off (blue-grey too pale,
    khaki too dull and brown, reference p98 cream (211,184,135)). Edges3: dapple heavier at the shore and fading inland, dark rounded
    stones, dark hatched needles slope; fails on residual camouflage dapple mid-beach, the 1 px sand-edge line, and the boulder pile reading
    as a three-stone cairn.

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL (near pass) | FAIL (closest yet) | MARGINAL |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS marginal (bites from traced corners) | PASS |
| A3 | PASS | PASS | PASS |
| A4 | PASS | MARGINAL (bank band constant width) | PASS |
| A5 | PASS (soft overhang, no ink) | MARGINAL (thin even grass fringe) | n/a |
| A6 | PASS (face/top .27 vs .25) | PASS (face > ground > top) | PASS |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | n/a | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | PASS marginal (1 px line) |
| A13 | n/a | MARGINAL (sloped hatched band, pale edge; even width; no drooping cap) | n/a |
| A14 | PASS | PASS | PASS |

- 2026-11-29 **look round 10** (sheets and overlays `Tasks/Captures/MovableCliffs_LookRound10_2026-11-29/sheet_edgesN_round10.png`,
  `overlay_edgesN_round10.png`; intermediates round10a-d kept; game check `GameLeanCheck_RandomWorld_Tile_1_-1.png`).
  - **Observer corrections to round 9 (recorded):** Edges2 pines all one orange-tan, near-identical copies (half should be
    blue-grey/teal with navy shadow, khaki pale cream-olive); Edges2 bank reads as a raised kerb/road of even width; Edges1
    upper face over-frosted, blown-out white blob on the lower ground at sheet x 1450 y 490; Edges3 needles bank met the
    sand as a grey stone slope band (should be brown dirt with needle litter).
  - **Owner, mid-round (reprioritised the round):** (1) "the rock formations are really the issue still, the bevels seem
    off along with the shapes of the cliffs and textures." (2) "3 is off too if you look at the hard edge and water, the
    edges should be the focus." (3) "in the references it's the same rocky formation for how all the walls are shaped...
    it's not specialized per region, only difference per region is texture, but the mesh is same rocky pattern." -> MC-D14.
    Pines, props and dapple were parked; edges first on all three scenes.
  - **Built:** (a) **Shared rock formation** (MC-D14) in the mesher: every wall piece is a grid (columns every
    clamp(column/4, 0.08, 0.35) m, 16 end-concentrated rows); `ApplyWallRelief` displaces along the coincident-averaged
    outward direction by shoulder (quarter-circle roll, width noise, chips) + skirt (concave flare) + relief (cellular
    columns blended 0.4 toward stepped blocks), all from the vertex's own wall height and world position (watertight
    across tiles), recomputes normals, writes uv1.y = 1 + relief fraction. Collider untouched. Fixtures:
    `FormationDisplacesTheFaceButNotTheCollider`, `FormationDisplacementScalesDownWithWallHeight`,
    `FormationWallsStayWatertightAcrossATileSeam` (shown to fail with tile-local coordinates: 32 border vertices),
    `ShoulderRollsTheRimAndKeepsTheTopEdge`, `EveryWallOfALeanedPlateauLeans`. (b) **Lean normal bug fixed:**
    `SmoothMinorWallCreaseNormals` zeroed normal y, so round 9's leaned walls (game included) were lit as vertical.
    (c) Wall shader: `_ReliefShade` (recess dark, column lift, relief walls only), shoulder rows carry dense rim snow dabs
    and the lip colour (upper half only), low-bank skin gated on lean (normal y > 0.5) and below the top 12 cm, bank v2
    via `_CliffWallShape` (ragged visible width, needle litter, pale-edge strength), snow dab size scale.
    (d) `CliffFace_Plateau` atlas: broken sub-masses, ledges, chipped edges, contrast compressed (screen spread .624 ->
    .243), lip one ragged band. (e) Edges1: face snow sparser/smaller (`wallSnowCover` (0.75,1.6,0.45,1.6), dab scale
    0.6); white blob = foot drift blowing out in a sunlit cloud gap -> drift 0.55 at 1.8 m. (f) Edges2: east side
    retraced edge-on; per-tree colour from the reference (13 of 28 blue-grey), 4 card variants per colour, size jitter
    0.75-1.25, cards repainted (khaki p98 (207,183,135), blue-grey (146,156,154), dark interiors), tints for the dusk
    light; moss-cap rim tufts `EdgeTufts_MossCap`. (g) Edges3: needles slope is brown dirt with litter (it is a 2.17 m
    wall to the sea floor, not 0.35 m), moss blobs off the needles rim, rock stack one squat mossy block.
    (h) `recreation_compare.py`: Edges2 `face` is wall-only (reads `<capture>_notrees.png`).
  - **Found:** walls measure from the base terrain (uv1.x is the truth); the grade applier pushes globals on an editor tick,
    so capture in a later call than the preset change; relief alone barely reads on a back-lit face (round 10b), value
    has to come from the relief channel too; relief opens a crack where two plateaus' walls meet at a T-junction (Edges1
    left tier, sheet x ~1380); an acute wedge tip in RandomWorld shows a sky sliver (pre-existing, also in the old mesh).
  - **Decisions (owner asleep for part, recorded):** MC-D14 (above). Face lean stays per style for one more round (the
    Edges2 bank and Edges3 needles read only as leaned slopes; round 11 makes lean a function of height). Bank skin is
    selected by lean + height until a per-plateau skin id exists. The game's Rock/DirtBank outline settings are left
    untouched this round (RandomWorld uses them); recreation styles Outcrop/Shore are no longer used.
  - **Game-scene check (brief item 3):** RandomWorld `Tile_1_-1` rebuilt in memory through `TerrainTileBuilder.Rebuild`
    (then reverted from git, scene not saved): leaned walls with the shared formation show no holes along runs or at
    obtuse corners and no floating dressing; foot tufts sit at the lean foot and are partly buried by the skirt; one sky
    sliver at an acute wedge tip predates round 10. Saved RandomWorld meshes still hold the old flat walls until rebuilt.
  - Measured (capture / reference): Edges1 top .702/.674, top-left .476/.452, face .187/.167 (spread .146/.061), lower
    .281/.318. Edges2 ground .169/.185, ground_left .155/.148, face(wall) .279/.311 (spread .201/.120; round 9 .200 with
    trees in), outcrop top .150/.156. Edges3 sand .540/.573, wet .363/.337, shelf .307/.322, water .166/.170.
  - Verdict (harsh, edges first). **A0: Edges1 MARGINAL (closest yet), Edges2 FAIL, Edges3 FAIL.** Edges1: columns bulge,
    snow drifts over a rolled shoulder in dabs, foot scalloped; fails on the T-junction crack at the left tier, a hard
    inked foot line, the dapple band still missing. Edges2: rolled lip and block relief read as rock, but the face is pale
    crazed plaster (ink cracks too heavy, too light and pink), the shoulder a cream band where the reference lip is grey
    and mossy, the bank still an even brown band. Edges3: the sand edge is still a crisp polyline with a thin pale lip and
    an even wet ring (owner: "the hard edge and water"); no crumble, chunks, islands or shallow translucency yet.

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL (closest yet) | FAIL | FAIL (hard sand edge) |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS | PASS |
| A3 | PASS (relief creases) | MARGINAL (crack ink too heavy) | PASS |
| A4 | PASS | FAIL (bank band even width) | MARGINAL (even wet ring) |
| A5 | PASS (dabs over the shoulder) | MARGINAL (moss cap thin) | n/a |
| A6 | PASS (face/top .27 vs .25) | PASS | PASS |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | n/a | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | FAIL (no crumble, islands or translucency; owner) |
| A13 | n/a | FAIL (bank reads as a band; lip cream not mossy) | n/a |
| A14 | PASS | PASS | PASS |

- 2026-11-29 **look round 11** (sheets, overlays and crops `Tasks/Captures/MovableCliffs_LookRound11_2026-11-29/`; crops by
  `Tools/terrain_edge_mock/recreation_crops.py`, reference left, capture right, 2x).
  - **Observer corrections to round 10 (override its table):** (1) the shoulder reads as a pillow or kerb on every rim (white snow
    band on Edges1, cream parapet on the Edges2 outcrop, planter-box edge on the Edges3 needles bank): a stripe (MC-L4), the "weird
    bevel" in a new form. (2) Outline character lost: Edges3 sand a polygon with long straight sides (ragged in round 9), Edges1 right
    rim a smooth gentle curve (A14 risk). (3) Low walls (Edges2 dirt bank, Edges3 needles bank) read as kerbs or logs: the formation
    goes smooth at small heights. (4) A hard ink line runs along the flared Edges1 foot. (5) A vertical crack and a bluish sliver at the
    Edges1 T-junction. (6) Edges3 shore unchanged from the owner's note: no crumble, chunks, islands, patchy wet margin, translucency.
  - **What the references do at the edge (2x crops, read before any change):**
    - Edges1 rim: **no shoulder at all.** The top's own snow dabs and slab cracks run to the edge, and the dabs smear 0-60 px down
      the face in soft vertical drips. The rim is defined by value only (lit top, dark face); there is no continuous ink line; ink appears
      only where a top slab crack meets the edge. The edge wanders in short straight runs with small steps.
    - Edges1 foot: buried in a white frost-grass fringe and snow dabs that climb 20-80 px up the face in clumps; no line at all.
    - Edges2 outcrop rim: a sharp corner, no rounding. The dark moss top hangs a few px of hair fringe over a thin chipped grey stone
      edge. The face is flat blocky masses (stepped blocks, one block's own mossy top a step lower), each block edge inked, with short
      diagonal hatching on the block edges. Foot: the ground's grass laps onto the face; no line.
    - Edges2 dirt bank: a 10-60 px brown band of wildly varying width with a pale lit top edge that breaks; grass hairs cross both edges.
    - Edges3 sand: the pale dry sand ends in a ragged, blotchy wet-sand margin on the top itself (dark blobs eat into the pale), then a
      dark sloping wet apron down to a wavy pale foam line. The left side is a thin inked step of straight runs with hard jogs. The
      underwater shelf is a pale slab with long ink striations and a lumpy rounded lip with a dark ink line.
  - **Found:** the rim and foot ink lines are the Roberts outline pass, not the wall shader: walls render on layer 7 (Structures), the
    ground on 3 is not in the normal capture, so every wall-to-ground boundary meets an empty normals texel and is inked whatever the
    geometry does (probe: line gone with the feature off, unchanged with SilhouetteOutline off). Round 10 forced the Edges1 traced-rim
    outline settings (runs 3-8 m, notch .08, no juts) on every recreation wall, which is what turned the Edges3 sand into a polygon.
  - **Built:** (a) **Ink mask**: `RobertsCrossRenderFeature` draws a second renderer list (`LightMode = OutlineNormals`, no override)
    after the override capture; `Painted/CliffFace` has an `OutlineNormals` pass writing its own ink mask in alpha (`WallInkMask`: 0 on
    walls < 0.3 m, 0 in the bottom max(0.45, 0.12 h) m, broken dashes along the top 0.3 m, 1 on the body). Rim line now dashed, foot line
    gone, sand step unlined. (b) **Shoulder** (`ShoulderWidthAt`): width x smoothstep(.55,.85) presence noise x 0.5-1.3 chunk factor (most
    of the run near zero), stepped 2-3 tread chipped profile (`ShoulderStairFraction`, riser centres clamped off 0 so the rim stays on the
    outline); the pale lip lerp on the shoulder is gone and the solid rim snow band covers < half the run. (c) **Low-wall formation**:
    relief max(0.143 h, min(0.18, 0.35 h)), column >= 0.45 m, blockiness 0.8 -> 0.4 over 1-4 m. (d) **Lean by height**
    (`FaceLeanDegreesForWallHeight`: 63 at <= 1 m visible, 8 at >= 2.5 m, smoothstep; per column); `faceLeanDegrees` removed from styles,
    field and plateau input. (e) **T-junction taper**: unpartnered wall ends (middle-row key shared with no other grid, not on the tile
    border) taper shoulder, skirt, relief AND lean to zero within max(1, column) / max(1, 1.5 x foot outward) m, distance measured on the
    outline. (f) **Shared outline**: `TerrainOutlineDetailSettings.Shared` for every plateau (game and recreation), `outlineDetail`
    removed from styles; `TerrainOutlineDetail` adds a two-level crumble (coarse 1-3 m runs pushed 0.1-0.45 m; fine 0.3-0.9 m runs on
    60 % of segments as a damped random walk, 1 in 5 breaks a skewed bite). (g) **Wall skin id**: `TerrainCliffStyle.wallSkin`
    (`TerrainWallSkin` Rock / EarthBank) -> `TerrainSurfacePlateauInput.wallSkinId` -> wall vertex uv2.x (walls child mesh now copies
    uv2) -> `Painted/CliffFace` picks the bank skin by id, with a broken pale edge and ink line. (h) Tread planar mapping in the wall
    shader (did not remove the stipple; see Found). (i) `PaintedGround` `_RimWetMargin` / `_RimWetMarginWidth` / `_RimWetMarginColor`:
    distance to rim minus noise at 4 m (scaled by width), 1.2 m (+-0.4 m) and 0.4 m (+-0.2 m), hard cut. (j) Values: Edges1 face
    (0.55,0.62,0.87), lip = face; Edges2 face x1.16, lip = face, moss cover dabs (wallSnowColour (0.17,0.20,0.15), cover
    (0.7,0.45,0,0.5)), rim lane 0.18 m at x1.22; Edges3 wet margin 0.6 m x0.62, RainGrey wall in the shelf grey (0.50-0.55), foam
    line soft (alpha .7, no ink, breakup .15, width .09), shallow (0.30,0.35,0.38,0.42), depth ramp 0.9. (k) `recreation_crops.py`.
    Fixtures (each shown to fail with its fix reverted): `ShoulderIsNearZeroAlongMostOfTheRunAndVariesHard` (0 of 400 near zero),
    `LowWallStaysLumpy` (0.090 < 0.10, narrow), `FaceLeanFollowsWallHeight` (0.116 < 0.819), `ReliefTapersToZeroAtATJunction`
    (0.25 m), `LowStepLeanReturnsToTheOutlineWhereItMeetsATallWall` (1.96 m), `OutlineCrumblesAtEveryScale` (0 short segments).
    `WallCoversTheEdgeBeyondANarrowRamp` now reads the top row only (lean moves the rest). Terrain fixtures 20/20.
  - **Found:** (1) The stipple / halftone on the upper face and the shoulders is NOT atlas aliasing (planar mapping left it), not the
    snow dabs (cover 0 keeps it), not the tuft cards' shadows (casting off keeps it): most likely shadow acne on relief facets at
    grazing sun; next probe is the wall ShadowCaster bias. (2) Lean by height turns every low wall into a 63 degree lip: the Edges3 0.4 m
    shelf walls drew long black bars through the water until RainGrey's wall colours moved to the shelf grey; the 2.17 m needles bank is
    now only ~15 degrees, a dark hatched wall instead of the reference's wide slope. (3) A low step meeting a tall wall (Edges1 left tier,
    63 vs 8 degrees) opened a hole until lean also tapers at unpartnered ends; measure the taper distance on the outline, not from leaned
    positions (a mid-row end point missed by 0.2 m). (4) The walls child mesh never copied uv2, so any uv2 channel read by
    `Painted/CliffFace` is undefined unless `BuildWallsMeshFromProfileSubMesh` copies it. (5) A capture right after a rebuild or a domain
    reload is the async-compile placeholder (flat blue face, cyan shore) even after warm-ups in the same call; capture in the NEXT
    execute_code call. (6) The face sits 100-150 px lower than the reference foot on Edges1: the formation only pushes outward (relief up
    to 1 m + skirt 0.8 m), so the visible foot moves out and down. (7) Game check (`GameCheck_RandomWorld_Tile_1_-1.png`, tile reverted):
    rocky walls, no kerbs, but two blue holes near the ramp / stacked plateau junctions (round 10 had one sliver at a wedge tip); tree
    card rectangles are still inked on the RandomWorld ground (pre-existing, A9 game side).
  - **Decisions (recorded):** lean is a function of visible wall height only (observer rule; supersedes MC-L1's per-style 6-10 degrees).
    One outline generator for every plateau (`TerrainOutlineDetailSettings.Shared`; the Rock / DirtBank / Shore presets remain only as
    generator test inputs). Wall skin is a style field (texture only, MC-D14); the bank look no longer keys on lean or height. Ink on
    walls is a per-pixel mask the wall writes, not a property of the outline pass.
  - Measured (capture / reference): Edges1 top .702/.674, top-left .459/.452, face .171/.167 (spread .093/.061), lower .260/.318.
    Edges2 ground .169/.185, ground_left .153/.148, face(wall) .319/.311 rgb (90,79,69)/(89,77,67), outcrop top .150/.156. Edges3 sand
    .594/.573, wet .326/.337, shelf .312-.398/.322 (varies run to run with ripple dabs), water .158/.170.
  - Verdict (harsh, edges first). **A0: Edges1 MARGINAL (closest yet), Edges2 FAIL, Edges3 MARGINAL (from FAIL).** Edges1: the kerb is
    gone, the rim is chipped short runs with a dashed ink line and snow dabs over it, the foot has no line; fails on the foot sitting
    100-150 px low, the stipple on the upper face, the flat lit side face at the left tier, the missing dapple band. Edges2: face value and
    hue now match and the lip is moss over face stone; fails because the face still reads as pale crazed plaster panels (heavy ink
    cracks, flat slabs, not stacked blocks), the stipple on the shoulder, and the bank is still an even brown band. Edges3: noise-cut wet
    margin with bites, a soft wavy foam line, translucent shallows and pale shelf lips; fails on the sand step's long straight runs at
    this camera, the needles bank reading as a dark hatched wall, and weak islands.

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL (closest yet) | FAIL | MARGINAL |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS | PASS |
| A3 | PASS | MARGINAL (crack ink heavy) | PASS |
| A4 | PASS (shoulder varies, mostly zero) | MARGINAL (bank band even width) | PASS (wet margin varies) |
| A5 | PASS | MARGINAL (moss dabs thin) | n/a |
| A6 | PASS (face .171 vs .167) | PASS | PASS |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | n/a | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | MARGINAL (ragged wet margin, soft foam, no 1 px line; islands weak) |
| A13 | n/a | MARGINAL (mossy lip; bank still a band) | n/a |
| A14 | PASS | PASS | MARGINAL (sand step long straight runs) |

- 2026-11-29 **look round 12** (sheets, overlays, crops and probes `Tasks/Captures/MovableCliffs_LookRound12_2026-11-29/`).
  - **Observer corrections to round 11 (override its table):** (1) Edges1 T-junction not closed: a blue slot rim-to-foot at sheet
    x ~1385-1410. (2) Edges1 relief reads cubist (big flat slabs); the reference has 3-5x more, narrower, softly shaded columns,
    one darker mass; foot 100-150 px low. (3) Edges2 face value measurement distrusted (pale beige by eye); thin free-standing
    left end; bank band of even width. (4) Edges3 A14 is a FAIL: long straight sand/shelf runs, white frothy crust instead of wet
    sand, pale concrete shelves, needles bank a dark wall, crumble invisible at the gameplay camera.
  - **Owner notes (round 12, awake):** "edges are still a little too sharp a bevel/wrong shape, also the textures don't end an
    edge nearly as cleanly as the examples. Especially in 3." and "for 3 the sand ends then turns to rock then has the rocky edge
    in the example, you have sand run right up to the edge in yours, these all seem to be missing the edge textures on their tops
    and bottoms of the walls." Meaning (recorded): a rounded shoulder with real radius (0.4-1 m on tall walls), never a knife edge,
    no repainted pale band; every surface ends at a crisp, slightly irregular line (the round 11 soft/noisy wet margin and froth are
    retracted); every wall gets a textured top band and foot band (MC-L4 amended). Relation to MC-Q5: the bands are the rule
    (distance + noise, crisp cut) carrying painted texture; a painted 16-case edge set can later replace the fills, not the rule.
  - **Found:** (1) The Edges1 slot was a lean wedge: `ApplyFaceLean` moves coincident feet by one shared mitre, then
    `ApplyWallRelief` undid lean near unpartnered (T-junction) ends along each vertex's OWN lower direction, so at a concave crumble
    corner within ~1.5 m of a T the two pieces' feet parted by (L2-L1) x foot outward: zero at the rim, ~1 m at the foot. The same
    flaw made the round 11 RandomWorld lower-wall slivers (gone now). (2) The remaining RandomWorld hole is a rim triangle at a
    crumble hairpin (outline points reversing direction, a spike a few degrees wide); no wall fits it. (3) The stipple is NOT shadow
    acne (shadows off, Roberts off, tufts and depth range all ruled out): `if (IN.reliefCode >= 1.0)` in `Painted/CliffFace`, where zero
    relief is exactly 1.0, flipped per pixel on interpolation rounding between no shade and the x0.56 recess shade. Renderer toggles
    from execute_code do NOT reach Entities Graphics subscene batches (round 11's tuft probe was void); probe with material assets or
    globals. (4) Ground rim distance (uv2.y) was measured to the LEANED foot line since round 9, offsetting every rim-side ground band
    by ~1 m on tall walls. (5) Edges3 white froth = `PaintedWater` `_FoamWidth` ragged shore foam band (default 0.7 m, never set by
    the recreation), plus flat pale islands. (6) Edges1 foot "too low" is height, not formation push: rim-to-foot spans ~520 px vs the
    reference ~430 (rim also 20-30 px low), so the 7 m cliff should be ~5.8 m. (7) Band ink borrowed the scene pen colour
    (`inkColorForView`, tinted green on Edges3).
  - **Edges2 face measured honestly (main capture, tree-free boxes, raw sRGB):** round 11 medians (100,89,77) / (105,93,81) /
    (95,85,74), p75 (120,107,94) / (109,97,84) / (112,93,78) at (1330,220,1390,280) / (1400,310,1460,370) / (1480,330,1520,380); the
    `_notrees` capture is identical there. Reference medians (103,86,73) at (1370,260,1450,330) and (77,73,69) at (1500,300,1560,360),
    p75 (106,94,79) / (82,78,71). The eye's (150-160,140,125) overshoots; the face was ~15 % too light in its upper quartile and too
    contrasty. x0.82 overshot to (69-80,62-70,52-62); final x0.9 of round 11: face .279 vs .311.
  - **Built:** (a) `TaperLeanNearUnpartneredWallEnds` runs on pre-lean positions before `ApplyFaceLean` and scales foot outward, so
    coincident feet share one mitre; relief takes the pre-lean outline distance; `leanUndo` deleted. (b) `TerrainOutlineDetail.RemoveSpikes`
    (min corner 35 degrees) after the crumble and again after `RemoveCloseNeighbours`. (c) Wall shader relief test at >= 0.5.
    (d) Rounded shoulder: `ShoulderWidthAt` = 0.1 h x lerp(.6,1.25,noise) x lerp(.85,1.15,chunk), quarter-circle profile with a 20 %
    stair chip; `ReliefRowCount` 22 (6 rows in each 10 % edge zone). (e) Ground band data: `WallFootSegment.rimStart/rimEnd` (rim
    distance from the outline) and new ground `uv3` = (nearest foot-side wall height, nearest rim-side wall height).
    (f) `PaintedGround` edge bands (`_EdgeBand*`): top slab band and foot talus band, width = clamp(h x perMetre) x noise + 0.9 m and
    0.35 m bite terms, hard cut at 1 px, broken ink in the band's own rock x0.25; the top band keeps snow dab cores (2.4x). Fills
    `EdgeBand_Slab.png` / `EdgeBand_Talus.png` from `Tools/terrain_edge_mock/edge_band_fills.py`. (g) Formation: columns 0.065 h
    (0.45 m), blockiness 0.12, relief 0.07 h, skirt 0.06 h, sin column profile, relief centred on the outline away from rim and foot,
    a vertex column every 0.3 x column. (h) `CliffFace_Plateau.png` regenerated as stacked inked blocks with diagonal hatching
    (`cliff_face_atlas.py --style Plateau`; old builder `--style PlateauLegacy`). (i) Values: bands per scene; Edges2 rim lane and
    Edges3 rim darken / wet margin / wet dapple off; Edges3 `_FoamWidth` 0, islands 0.18 / 0.9 m, ripple dabs .3 / .25, foam line .85,
    wet band 0.5 m at 0.3 variation, shallow alpha .58; Edges2 face (0.84,0.80,0.94); wall shoulder snow 0.45.
    Fixtures (each shown failing with its fix reverted): `LeanedWallsStayClosedAtACornerNextToATJunction` (701 rays missed),
    `DetailedOutlineHasNoHairpinSpikes` (29.9 degrees), `ShoulderIsRoundedAndNeverAKnifeEdge` (min 0.0),
    `GroundBandDataMeasuresFromTheOutlineAndCarriesWallHeight` (no uv3), `TallWallHasManyNarrowColumns` (old 11 vs new 16, bar 14).
    Terrain group 190/190.
  - **Decisions (recorded):** needles bank deferred to round 13, leaning to an EarthBank lean exception (EarthBank skin keeps the
    low-wall lean up to ~2.5 m) because the reference bank is 2+ m tall yet reads as a slope; lean stays height-only for Rock.
    Edges2 blocks come from the texture, not the mesh (MC-D14 keeps one columnar formation). Edge bands are ground-side
    (PaintedGround), not wall-side.
  - Measured (capture / reference): Edges1 top .664/.674, top-left .456/.452, face .175/.167 (spread .104/.061), lower .258/.318.
    Edges2 ground .169/.185, ground_left .151/.148, face(trees in) .279/.311, outcrop top .151/.156. Edges3 sand .537/.573,
    wet .296/.337, shelf .351/.322, water .150/.170.
  - Verdict (harsh, edges first). **A0: Edges1 MARGINAL, Edges2 FAIL, Edges3 MARGINAL.** Edges1: narrow columns, one dark mass,
    slot closed, stipple gone; fails on the top slab band hidden under snow, the rounded shoulder's snow still reading as a white roll,
    and the cliff ~20 % too tall (foot low). Edges2: crisp grey stone lip band along the outcrop rim, stacked inked blocks; fails on
    the face reading flat beige brick, the thin left end, the even bank band. Edges3: sand -> rock band -> edge with a crisp boundary,
    froth mostly gone, shelves darker; fails on long straight sand/shelf runs (A14), foam streaks on the shelf lip, the needles bank,
    shelves still paler and harder-edged than the reference.

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL | FAIL | MARGINAL |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS | MARGINAL (sand runs straight) |
| A3 | PASS | MARGINAL (flat beige blocks) | PASS |
| A4 | MARGINAL (shoulder snow roll) | MARGINAL (bank band even) | PASS (bands vary) |
| A5 | PASS | MARGINAL | n/a |
| A6 | PASS (.175 vs .167) | PASS (.279 vs .311) | PASS |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | n/a | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | MARGINAL (rock band + crisp edge; foam streaks, weak islands) |
| A13 | n/a | MARGINAL (stone lip band now; bank still a band) | n/a |
| A14 | PASS | PASS | FAIL (sand bottom and shelf edges long straight) |

- 2026-11-29 **look round 13** (sheets, overlays, crops `Tasks/Captures/MovableCliffs_LookRound13_2026-11-29/`).
  - **Observer corrections to round 12 (override its table):** (1) Edges3 A14 failed four rounds; suspected cause design, not
    tuning: outline raggedness must not scale with wall height. (2) The Edges3 rock band read as an even picture frame; width must
    vary ~0-2.5 m from low-frequency noise with an irregular inner boundary. (3) Edges3 foam streaks along the shelf lip; shelves pale
    straight slabs. (4) Edges1 shoulder snow a white roll, top band hidden under snow, cliff ~20 % too tall. (5) Edges2 untouched two
    rounds: beige brick face, thin left end, even bank, top/foot bands not showing.
  - **Decisions (recorded):** **MC-D15 Plan raggedness is independent of wall height and of tracing density; only the vertical relief
    profile scales with height** (observer, consistent with MC-D14). **Needles bank = a lower wall, not a skin lean exception:** a
    submerged foot plateau (`Edges3_ANeedlesFoot`, 1.0 m, outline offset 2 m out) makes the needles wall a ~1 m step that takes the
    shared 63 degree lean; MC-D14 stays one formation with no shape by skin. **Rim tuck:** a formation wall's top row sits 8 cm inside
    and 4 cm under the ground edge (replaces the +8 cm overlap curtain on the rim side). Edges3 top band takes a mottled wet-rock fill.
  - **Found:** (1) The outline generator never read height (`BuildDetailedOutline` takes control points + seed only); the A14 cause
    was detail rolled PER CONTROL EDGE (runs 2-8 m per edge, coarse crumble only on > 2 m segments), so the densely traced Edges3 sand
    and shelves (15-16 points over 38 m) got mean deviation 0.10 m vs 0.36 m on a sparse trace. A height fixture can never fail, so it
    was replaced by a spacing fixture (MC-D15 still recorded). (2) RandomWorld holes had three causes, all CPU-ray-cast verified:
    a ground corner's side picked by a 1 mm nudge toward the triangle centroid lands on the wrong side for sliver triangles and at
    concave piece corners on an outline vertex sitting on a grid corner (a 0.196 m2 top-ground triangle with one corner 6 m down);
    the round 12 shoulder rolled outward right under the top row, leaving a slit between the ground edge (g) and the top row (g+0.08)
    that grazing rays from the plateau side slipped through into the hollow rock; and a mid-round regression (piece-offset fallback)
    cracked ramp ground 27 cm. (3) A ray-cast fixture must take the NEAREST hit and require it front-facing: rays that slip into the
    hollow later hit the far side's lower ground and read as hits. A ray exactly on a shared edge can miss both triangles by a
    rounding hair (1e-5 barycentric tolerance). (4) Final recreation captures after `OpenRecreation` render flat blue or terrain-less
    until a `TerrainTileBuilder.Rebuild` live-bakes AND some editor time passes; new wall shader variants render cyan unless
    `ShaderUtil.allowAsyncCompilation = false`.
  - **Built:** (a) `TerrainOutlineDetail.AddArcLengthChunks`: bites (65 %) and juts laid by arc length (gap 1.5-5 m, width 0.7-2.6 m,
    depth 0.3-1.0 m capped 0.6 x width), slanted sides 0.5-1.4 x depth, a bent two-segment floor, 70 % of gaps straightened into one
    run when within 0.35 m; whole pipeline runs relative to control[0] (F2). (b) Mesher: per-corner side from the centroid of the
    corner's largest incident triangle (`OffsetOnPieceSide`: exact where continuous, else nudge/side probe); rim tuck
    (`RimTuckInwardMetres` 0.08, `RimTuckDropMetres` 0.04, tapered at T-junctions). (c) `PaintedGround` `_EdgeBandWidthShape`
    (wavelength, min/max fraction, inner raggedness) + `_EdgeBandDabCoreRatio`. (d) `PaintedCliffFace`: solid rim snow band removed,
    shoulder snow 0.45 -> 0.15, rim spill broken into clumps. (e) `cliff_face_atlas.py --style Plateau` = `build_plateau_stacked`
    (stacked rounded masses, mean 0.425, ink 1.4 %); old blocks kept as `PlateauBlocks`. (f) `edge_band_fills.py` writes
    `EdgeBand_Mottle.png` (Edges3 top band). (g) Layout: Edges1 5.8 m; Edges3 needles foot plateau. (h) Values: Edges3 foam line 4.5 cm,
    breakup .35, offset 1.2, max depth .3, shallow alpha .62, depth soften 2.0, band (0.50,0.52,0.54) x 0.5/m, shape (11,0,2.6,.35);
    Edges1 snow cover (.4,1.1,.45,1.6), band shape (9,.15,1.3,.35) ratio 3.4; Edges2 face (0.97,0.92,1.08), band shape (8,.1,1.5,.3).
    Fixtures, each seen failing with its fix reverted: `NoGroundTriangleSpansAWallWhereTheOutlineCrossesAGridCorner` (HEAD 6 m),
    `NoRayFallsThroughTheRimFromThePlateauSide` (HEAD 134/135 rays into the hollow), `SharedGroundVerticesAgreeWhereTheSurfaceIsContinuous`
    (side probe forced: 0.19 m), `OutlineRaggednessDoesNotDependOnControlPointSpacing` (pre-pass dense 0.10 m in scene; first run with
    a weak pass 0.290 < 0.296). `ShoulderRollsTheRimAndKeepsTheTopEdge` renamed `...AndTucksTheTopRowUnderTheGround`.
  - **Holes:** RandomWorld `Tile_1_-1` magenta 56 px -> 2 px (two single-pixel pinholes on wall faces at vertical corner creases,
    view yaw 0); tile reverted with git.
  - **G2 (FAIL):** recreation tiles rebuild in 0.56-0.73 s, but a wall-heavy tile takes 2.06 s (mesh build 847 ms, 104k vertices) vs
    B0 0.27-1.2 s (mesh 22-74 ms). The relief grid (22 rows, a column every 0.1-0.35 m) is the cost.
  - Measured (capture / reference): Edges1 top .651/.674, top-left .470/.452, face .148/.167 (spread .112/.061), lower .388/.318.
    Edges2 ground .169/.185, ground_left .146/.148, face(wall) .311/.311 rgb (88,77,66)/(89,77,67), outcrop top .150/.156.
    Edges3 sand .533/.573, wet .313/.337, shelf .331/.322, water .145/.170.
  - Verdict (harsh, edges first). **A0: Edges1 MARGINAL, Edges2 MARGINAL, Edges3 MARGINAL.** Edges1: right height, one dark
    columnar mass, rim snow in clumps (no roll); fails on the right rim reading as saw teeth, the top rock band still invisible under
    snow, lower ground too bright (.388). Edges2: face value matched and soft masses instead of brick, bank has bites and width change;
    fails on a smooth pale upper face (no stacked lumps visible at the gameplay camera), a thin chipped lip with no moss droop, the bank
    body still an even dark slope band, west end unchanged. Edges3: first round with ragged sand and shelf outlines (runs, corners,
    bites, chunks), one thin foam line, mottled band of varying width, shelves at the right value; fails on the sand reading smaller
    than the reference (band eats it), the left shelf's leaned walls showing through the water as pale debris bars, the sand fill's
    camouflage blotches, and weak islands.

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL | MARGINAL | MARGINAL |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS | PASS (runs, corners, bites) |
| A3 | PASS | MARGINAL (smooth pale upper face) | PASS |
| A4 | MARGINAL (top band hidden) | MARGINAL (bank body even) | PASS (band 0-2.2 m) |
| A5 | PASS | MARGINAL (moss thin) | n/a |
| A6 | PASS (.148 vs .167) | PASS (.311 vs .311) | PASS |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | n/a | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | MARGINAL (one thin foam line, crisp band; islands weak, left-shelf debris) |
| A13 | n/a | MARGINAL (bites + width change; lip thin, no droop) | n/a |
| A14 | MARGINAL (right rim saw teeth) | PASS | PASS (first time) |

- 2026-11-29 **look round 14** (sheets, overlays, crops `Tasks/Captures/MovableCliffs_LookRound14_2026-11-29/`).
  - **Observer corrections to round 13 (override its table):** (1) Edges1 A14 FAIL, not MARGINAL: arc-length chunks read as a
    periodic saw-tooth row (right rim) and square battlements (left); the reference has long gently irregular runs broken by a few
    large asymmetric corners and juts. (2) Face texture smeared on displaced relief (Edges1 columns read as hanging drapes; Edges2 a
    smooth pale curtain with no stacked rock at the gameplay camera). (3) Edges3 rock band wide all the way round (sand a small
    island in a dark ring); shelves pale slabs with long straight edges; sand fill camouflage blotches. (4) Edges1 lower ground
    .388 vs .318; top band hidden under snow. Wins kept: Edges3 A14 first pass, MC-D15, holes 56 -> 2 px, needles bank, foot rubble.
  - **Decisions (recorded):** **MC-D16** (section 3): relief evaluated per grid column at the outline point; wall uv follows
    post-displacement arc length per row (uv.x) and per column (uv.y), endpoints unchanged, so uv0.y on a displaced wall is no longer
    exact height above the foot (fixtures read it from a flat build). Relief grid 14 rows (4 edge rows at 2.5 %), column spacing
    0.45 x column width (min 0.12 m). Chunks rare, large, asymmetric: gap 3.5 + 26.5 u^4 m, width 0.8 + 4.2 u^2 m, depth 0.25-1.4 m
    capped 0.55 x width, one steep side (0.1-0.35 x depth) and one long side (0.9-2.5 x depth), 40 % bites; coarse crumble runs
    2-6 m, push 0.05-0.22 m. Edges1 snow rim tufts off (the cards lined up into a flat pale strip on the new long straight runs; the
    wall shader's rim snow dabs carry the turnover). `_ReliefShade` 0.8 -> 0.45 (grooves read as drapes and buried the atlas).
  - **Found:** (1) Mesh cost was not the relief alone: every pass grouped all 85k wall vertices in `Vector3Int` dictionaries, but only
    piece-end columns can coincide; `TaperLeanNearUnpartneredWallEnds` was O(wall vertices x unpartnered ends) (104 ms on Edges3);
    Unity.Mathematics on Mono costs a call per float2 op, so hot loops went scalar. The Editor already compiles Release. (2) The
    Edges1 "pale band" was rim tuft cards, not the shoulder (lip colour probed pure red: the red sat below the strip; cards off:
    strip gone). (3) The Edges2 stacked atlas had masses but ~20 % contrast; after light, relief shade and grade it was a curtain.
    Regenerated: tone spread +-0.10, top-lit masses, undercut shadow band, crevice darkening, broken 5 px ink (mean .418, ink 4.5 %).
    Face luminance is near LINEAR in the grade multiplier (x0.9 -> .395, x0.56 -> .234). (4) RandomWorld hole at a concave notch
    (95.5, -111): two wall pieces share an end on a cell boundary but sample wall heights 6.43 vs 6.47 m, so their rows never
    coincide in 3D and every end-column pass (outward sum, unpartnered detection, taper, crease smoothing) treats each end as
    unpartnered; one column stays on the outline, its partner sits 0.17 m out. Present with the formation disabled too
    (pre-existing; round 13's "2 px" was one wide view). Fix designed, not built: weld piece-end columns by outline XZ + row index
    right after emission (shared y, wall height, height above foot), so every later pass sees coincident vertices.
  - **Built:** mesh builder (rows/columns, end-column-only coincidence, per-column relief struct, arc-length uv remap, per-column
    taper with a 4 m end grid, scalar contact shadow with bbox cull, hoisted emit); `TerrainOutlineDetail.LayArcChunkSpans` (public,
    seeded, own RNG) + asymmetric chunks; `cliff_face_atlas.py` Plateau high-contrast stacked masses; `ground_fill_placeholders.py`
    sand dapple off, sand gain (0.91,0.89,0.85), blue ground gain 1.15. Values: Edges2 pit 0.75 m, bank colour (0.38,0.31,0.24), bank
    shape z .6, lip (0.95,0.95,1.07), face (0.70,0.66,0.78), moss cover (.8,.8,0,.5); Edges3 band per metre .4, shape (11,-1.4,2.4,.3)
    (a negative minimum gives long zero stretches), left shelf 1.22 m. Fixture `RimChunksAreRareAndIrregularNotAToothRow` (old
    constants simulated: CV .24 < .6, 2.04 chunks/10 m > 1.5, densest 20 m window 6 > 5; all three trip). Terrain fixtures 40/40.
  - **G2 (MARGINAL):** Edges2 `Ground_Tile_1_1` mesh build 847 -> 172 ms (104k -> 57k vertices; target 150), full tile rebuild
    2.06 -> 0.74 s; Edges3 wall-heavy tile 345 ms (80k vertices: cells 77, taper 44, relief 70, contact shadow 93). **G1 PASS**
    (one-tile rebuild 0.74 s). Contact shadow stays ~90 ms even scalar: candidate count, not math (1 m buckets x 7x7 made it 180 ms,
    reverted).
  - **Holes (FAIL):** RandomWorld `Tile_1_-1`, 64 views (4 yaws x 16 targets, pitch 50, 6 m border margin): 125 magenta px, all at
    the concave notch above; tile reverted with git.
  - Measured (capture / reference): Edges1 top .651/.674, top-left .477/.452, face .171/.167, lower .309/.318. Edges2 ground
    .169/.185, ground_left .176/.148, face(wall) .310/.311 rgb (87,77,67)/(89,77,67), outcrop top .150/.156. Edges3 sand .583/.573,
    wet band .307/.337, shelf .339/.322, water .153/.170.
  - Verdict (harsh, edges first). **A0: Edges1 MARGINAL, Edges2 MARGINAL, Edges3 MARGINAL (closest yet).** Edges1: long gently
    irregular runs, no tooth row, no pale strip, values matched; fails on one square merlon-like jut on the right rim, the face still
    regular vertical columns with long straight ink lines, the top rock band only faint. Edges2: face value matched and block courses
    visible; bank a thin curvy brown step with a pale edge; fails on a still-smooth face surface at full size, thin lip/moss droop,
    west end unchanged. Edges3: sand the right size, pale with pebbles; band thin on top/right, wider lower-left; left shelf faint;
    fails on the lower shelf a uniform pale slab, lacy dotted foam instead of one clean line, weak pebble islands, sand spread low
    (.063 vs .204).

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL | MARGINAL | MARGINAL |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS | PASS |
| A3 | MARGINAL (regular columns, straight ink) | MARGINAL (blocks read; smooth surface) | PASS |
| A4 | MARGINAL (top band faint) | PASS (bank width varies) | PASS (band 0-2 m, zero stretches) |
| A5 | MARGINAL (rim tufts off; dabs carry it) | MARGINAL (moss thin) | n/a |
| A6 | PASS (.171 vs .167) | PASS (.310 vs .311) | PASS |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | FAIL (RandomWorld notch slit, 125 px) | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | MARGINAL (lacy foam, weak islands) |
| A13 | n/a | MARGINAL (bank passes; lip/moss droop thin) | n/a |
| A14 | MARGINAL (one square jut) | PASS | PASS |

- 2026-11-29 **look round 15** (sheets, overlays, crops `Tasks/Captures/MovableCliffs_LookRound15_2026-11-29/`).
  - **Observer corrections to round 14 (override its table).** Wins kept: Edges1 rim reads as long irregular runs with no tooth
    row; mesh cost halved; Edges3 sand the right size and clean. Problems: (1) Edges3 A14 FAIL on the shelves: the lower shelf had a
    long straight vertical left side and a long straight bottom, the top-left shelf a straight lower edge, and the lower shelf was a
    uniform pale slab where the reference's is darker, with flowing striations, fading into deep water. (2) Edges1 foot rubble showed
    as pale blocky white bricks/teeth; the reference foot is soft snow dabs over dark rubble.
  - **Decisions (recorded):** (a) **Partner-end weld** (A10): wall piece-end columns are welded right after emission by outline XZ
    (1 mm) + row, only between partners of ONE wall (wall heights within 0.25 m, lower directions on the same side); a T-junction's
    coincident ends stay apart because the lean/relief taper owns them (observer review note 1: an interior column never coincides
    with a partner end of the same outline, since pieces are cut at outline vertices and cell boundaries). (b) **Chunk sides are
    slanted** (MC-D15 amended): juts depth <= 0.35 x width, steep side 0.9-1.4 x depth (capped at half the skew budget), tilted top;
    bites depth <= 0.3 x width, steep side 1.0-1.5 x depth. Near-vertical chunk sides draw side walls facing sideways at the camera,
    which read as merlons and battlement gaps whatever the plan ratio. (c) **Shelves carry their raggedness in the trace**: MC-D15
    chunks are laid by metre and a 38 m shelf outline gets ~3 of them (they were present: 45 detailed points, mean deviation 0.15 m),
    so the Edges3 shelf traces were redone by eye with a corner or bite every 50-100 px. (d) **Edges1 foot tuft cards off** (as the rim
    cards in round 14): the scalloped snow-pile cards were the white teeth; ground foot drift dabs (0.65) and a dark rubble band carry
    the foot; wall foot snow climb 1.6 -> 0.9 m (its dabs smeared over the flared skirt). (e) **Crease ink is broken** in the body of a
    wall (`WallInkMask`): unbroken full-height corner creases read as ruled lines. (f) **One formation, more variation** (MC-D14 kept):
    relief Voronoi lookup is domain-warped (2.4 columns over 4 m) so column widths vary along a run, column strength 0.3-1.3x by 6.5 m
    noise, and course ledges (jut top 25 %, undercut bottom 15 %, 60 % of cell-bands, 0.45 x relief) on walls above 3 m.
  - **Found:** (1) the lacy foam was the fine shore-distance wobble (0.3 m) plus fine `n2` gap noise; `_FoamLineGapScaleMetres` was
    only honoured with the ink line on. (2) `SmoothValueNoise` clusters near 0.5, so a warp's effective slope is about a third of
    amplitude x pi / cell. (3) The Edges1 right-rim "merlon" was a BITE between two outward runs (projected outline: rim above the
    control line), not a jut. (4) Edges2 moss droop renders (pure-red probe) but only as thin sparse streaks on the lip: the spill falls
    off linearly over its depth and is then cut into clumps; dark moss against the dark ground behind reads as nothing. (5) Edges3 is
    only ~25 % more zoomed than Edges1 (87 vs 70 px/m at screen centre), not a scale bug. (6) A fixture for column-width variation
    (`ReliefColumnWidthsVaryAlongARun`) passed with the warp off (Voronoi chord lengths already vary): deleted per the test rule.
  - **Built:** mesher `WeldPieceEndColumns` (packed-key intrusive lists), `ApplyFaceLean` groups only piece-end candidates, contact
    shadow registers segments in 1.5 m cells by reach-expanded bounds and scans the vertex's own cell, `LastBuildStageTimings`,
    `ShoulderRiserSoftHalfWidthFraction` hoisted (observer review note 2), relief warp/strength/course ledges;
    `TerrainOutlineDetail.RollArcChunk` + `SampleArcChunkShape`; `PaintedWater` `_FoamLineSmoothSource` (unwobbled source, gap noise
    without ink, 0.55-1.35x width swell); `PaintedCliffFace` body crease breakup; `cliff_face_atlas.py` Rock: uneven columns (CV .64),
    14 forked tapering cracks; `ground_fill_placeholders.py` `--only`, Fill_Shelf dark flow clusters (gain 1.2), Fill_Sand big value
    blobs (fill spread .09 -> .205). Values: Edges3 shelf traces, foam (smooth 1, width .06, gap 3 m), islands (.26 m, 1.3 m reach,
    grey .85), shelf rim fade (Dirt .6, 1.8 m, (0.55,0.66,0.74)), sand wet dapple .45; Edges1 tufts off, top band .28/m clamp 2.8,
    foot band (0.40,0.44,0.55), drift .65, foot climb .9; Edges2 moss cover (.95, 2.0 m), dab scale 1.8, moss cap tufts 4.0/.95.
    Fixtures `PieceEndColumnsWithDifferentWallHeightsAreWelded` (revert-checked: fails 6.47 vs 6.43 with the weld off),
    `TJunctionEndsAreNotWelded`, `JutsHaveSlantedSidesAndAreShallowerThanTheyAreWide`. Terrain fixtures 198/198.
  - **A10 PASS:** RandomWorld `Tile_1_-1` 68 views (4 yaws x 16 targets + the notch, pitch 50, 6 m margin): 0 magenta (round 14: 125).
    A ray that leaves the tile reads as inside on a single plane; count only where both the target-height plane and a plane 10 m lower
    land inside. Tile reverted with git (and its subscene `.unity`, which reopening another scene saved).
  - **G1 PASS** (one-tile rebuild 0.90 s). **G2 MARGINAL:** Edges2 `Ground_Tile_1_1` mesh build 171 ms (target 150): cells 50, relief
    54, contact shadow 19 (was ~90 on wall-heavy tiles), lean 12 (was 18), weld 9, uv 6, creases 6, collider 8, mesh 4.
  - Measured (capture / reference): Edges1 top .649/.674, top-left .464/.452, face .170/.167, lower .310/.318. Edges2 ground .169/.185,
    ground_left .155/.148, face(wall) .236/.311 (was .310: the new relief grooves darken the box), outcrop top .150/.156. Edges3 sand
    .604/.573 (spread .080/.204), wet band .286/.337, shelf .296/.322, water .151/.170.
  - Verdict (harsh, edges first). **A0: Edges1 MARGINAL, Edges2 MARGINAL, Edges3 MARGINAL (closest yet).** Edges1: forked uneven
    cracks, uneven columns, broken crease ink, no white teeth; fails on a wide flat-floored trough on the right rim (sides now slanted),
    a pale stepped shoulder tread under the rim that reads as a bench, the rim snow spill ending on a hard horizontal line, a faint top
    slab band. Edges2: unchanged in character; the upper face is still smooth pale plaster at full size (course ledges ~0.13 m are
    sub-pixel), moss droop invisible. Edges3: shelves dark, striated, broken-edged and fading; one clean broken foam line; grey shoals;
    fails on sand spread and the left shelf nearly invisible.

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL | MARGINAL | MARGINAL |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS | PASS |
| A3 | PASS (forked cracks, uneven columns, broken creases) | MARGINAL (smooth pale upper face) | PASS |
| A4 | MARGINAL (top slab band faint; hard spill edge) | PASS | PASS |
| A5 | MARGINAL (no cards; dabs only) | MARGINAL (moss droop invisible) | n/a |
| A6 | PASS (.170 vs .167) | MARGINAL (face .236 vs .311) | PASS (shelf .296 vs .322) |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | PASS (RandomWorld 0 px / 68 views) | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | MARGINAL (clean foam, shoals; sand spread .080 vs .204) |
| A13 | n/a | MARGINAL (bank passes; moss droop invisible) | n/a |
| A14 | MARGINAL (no merlon; flat-floored trough, shoulder bench) | PASS | PASS (shelves broken, retraced) |

- 2026-11-29 **look round 16** (sheets, overlays, crops `Tasks/Captures/MovableCliffs_LookRound16_2026-11-29/`).
  - **Observer corrections to round 15 (override its table).** Wins kept: A10 hole closed (0 px); Edges3 shelf dark, striated,
    fading; Edges1 face cracks and column widths vary. Problems: (1) Edges1 foot lost its snow (bare dark grey-teal strip; the
    reference foot is buried in soft dabs that climb the face a little and spill onto the lower ground). (2) Edges1 rim ends in bare
    rock; the top's snow dabs should run to the edge and spill a little over the shoulder, slab between dabs, ragged ending, no
    horizontal cut-off, no white roll. (3) Edges3 sand a flat white sheet (spread .080): find where the fill's spread is lost. (4) Edges2
    outcrop face unchanged for ~10 rounds (pale smooth plaster, a few long cracks): diagnose first, change the approach, record why.
  - **Why ten rounds of Edges2 face tuning did nothing (diagnosis, round 16).** (a) The Plateau atlas is top-anchored at 8 m per image
    with 1.6-2.6 m courses; its top 2.6 m has no horizontal joint, so the 4 m outcrop could show one course line at most, and every
    round only moved face colour multipliers (mean luminance), never structure. Capture vs reference spread was already wider
    (.146-.303 vs .250-.370): contrast was never the problem. (b) Geometry could not hold a ledge: 14 relief rows with 4 dense at each
    end leave ~6 middle rows ~0.5 m apart on a 4 m wall, so a 0.13 m course ledge with a 6 cm step became a gentle slope. (c) Even when
    steps exist, interpolated vertex normals (central differences across a joint) spread the step's normal over the whole course, and
    the back-lit, ambient-dominated face barely shades normals; ledges rendered as soft folded paper with no ink. The long black
    vertical lines were crease ink, not atlas cracks.
  - **Decisions (recorded):** (a) **Course joints are rows** (MC-D14 kept, one rule for every wall > 3 m): rows 0-3 cover the foot skirt,
    rows 10-14 the rim shoulder, rows 4-9 are three joints at 0.30 / 0.52 / 0.74 of height, two rows each 1.6 % of height apart, so a
    course boundary is a crisp step. Each course has one level per 1.8 m block (offset per course, 30 % flush, tilt 0.3 toward its top);
    amplitude 1.1 x relief (up to ~0.25 m on 4 m, ~0.45 m on 7 m). (b) **Ledge shade from the facet normal**
    (`normalize(cross(ddy(pos), ddx(pos)))`): undersides x0.3, treads x1.5 at `_LedgeShade` 0.6, body only. (c) **Rim/foot cover is
    decided per dab at its centre** (`RimAndFootDabGrid`): per-dab spill depth `rimDepth x lerp(.12, 1, h^2)`; the per-pixel coverage
    sliced dabs along a horizontal line (the Edges1 hard spill edge and the thin Edges2 moss streaks had this one cause). (d) **Moss
    droop is lobes, not dabs** (`TerrainGradePreset.wallSnowDroop` -> `_CliffSnowDroop`, `RimDroopLobeMask`): two layers (0.7 / 0.43 m
    cells), heavy-tailed lengths 0.3-1.2 m, lean and blunt-to-pointed tips, torn edge, 35 % gaps. (e) **Shoulder stair weight 0**
    (`ShoulderStairWeight`): the pale stepped tread under the Edges1 rim read as a bench. (f) **Bites always bend** (0.3-0.6 x depth,
    remapped from the existing roll so no other chunk changes). (g) **Foot snow is carried over the rubble band**
    (`_EdgeBandFootKeepDrift`, Edges1 1): the band was drawn after the drift and erased it; a denser drift core in the first 45 % of the
    width, gated on the same property. (h) **Edges3 sand**: the spread was lost to `_RimWetDapple` (it lifts every below-mean fill pixel
    to the mean away from the rim, erasing the fill's big blobs) and to the fill itself (its variation lived in 12 m-tile blobs; a
    5 x 2 m view window held .149). Not the grade (relative spread equal with post off), fog (off), sRGB import, the ink flatten (0),
    the second sample (patch swap) or mips (.149 -> .140 at mip 1). Wet dapple off everywhere; `Fill_Sand` big blobs .10 -> .03 plus
    0.5-2 m patches .13 (window spread .183). (i) Atlas sampled with `sampler_trilinear_repeat_aniso8`.
  - **Built:** mesher row layout + `CourseBlockLevel` + `CourseLedgeProfile` rewrite (old jut/undercut band constants deleted); relief
    loop speedups (packed long key, shared scratch arrays, scalar normals and arc lengths); cells/contact-shadow speedups (scalar
    triangle locals, no `BaseTerrainNormal` on ramps, insertion sort, list capacities 65536). Values: `_LedgeShade` .6, Edges2 face
    (0.90, 0.85, 1.00), DuskOlive droop (1, .3, 1.2, .7), Edges1 dab core ratio 3.4 -> 2.6, Edges1 keep drift 1. No new fixture (the
    ledges are judged by capture; a row-layout fixture would only restate the constants). Terrain fixtures 198/198.
  - **G2 PASS:** Edges2 `Ground_Tile_1_1` 142.9 ms best-of-6 (was 157 warm / 171 round 15): cells 45.4, relief 40.1, contact shadow
    13.1, lean 10.9, weld 8.3, collider 7.1. Next lever: ~20k `TerrainSurfaceField.OffsetAt` polygon tests in the cell loop (cache per
    grid vertex or per plateau in `TerrainSurfaceField`). A10 not re-run (bite bends changed outlines; re-run in round 17).
  - Measured (capture / reference): Edges1 top .650/.674, top-left .468/.452, face .173/.167, lower .308/.318. Edges2 ground .169/.185,
    ground_left .155/.148, face(wall) .325/.311 (spread .282/.120), outcrop top .150/.156. Edges3 sand .552/.573 (spread .191/.204),
    wet band .290/.337, shelf .300/.322 (spread .084/.127), water .148/.170.
  - Verdict (harsh, edges first). **A0: Edges1 MARGINAL, Edges2 MARGINAL (first structural change in ten rounds), Edges3 MARGINAL.**
    Edges1: foot snow back but sparse, hard-edged patches with bright wedges on the flared skirt; the right-rim trough is unchanged
    (the bite bend did not reach it: either it is not an arc chunk or the outline is cached; project `BuildDetailedOutlineWorld` vs
    `ControlOutlineWorld` first); a pale strip still under the rim in the trough (now the pure rolled shoulder, up-facing and lit);
    course ledges now cross the columnar face as horizontal lines the reference does not have. Edges2: stacked courses read; the face is
    still pale cream, lacking the reference's big rounded masses and dark recesses; moss lobes read as a pennant row. Edges3: sand
    grainy and close on numbers, mottling a little coarse; left shelf still faint.

| A | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| A0 | MARGINAL | MARGINAL | MARGINAL |
| A1 | PASS | PASS | n/a |
| A2 | PASS | PASS | PASS |
| A3 | MARGINAL (horizontal course lines across columns) | MARGINAL (courses read; pale, no big masses) | PASS |
| A4 | MARGINAL (dabs reach the slab; trough rim bare) | PASS | PASS |
| A5 | MARGINAL (foot snow back, sparse and hard) | MARGINAL (droop reads as pennants) | n/a |
| A6 | PASS (.173 vs .167) | PASS (.325 vs .311) | PASS (shelf .300 vs .322) |
| A7 | PASS | PASS | PASS |
| A8 | PASS | PASS | PASS |
| A9 | PASS | PASS | PASS |
| A10 | PASS (round 15; not re-run) | n/a | n/a |
| A11 | n/a | n/a | n/a |
| A12 | n/a | n/a | MARGINAL (sand .191/.204 PASS; left shelf faint) |
| A13 | n/a | MARGINAL (bank passes; droop pennants) | n/a |
| A14 | MARGINAL (flat-floored trough unchanged) | PASS | PASS |

- 2026-11-29 **look round 17, phase 0: where the edge tiles are lost** (debug captures `Tasks/Captures/MovableCliffs_LookRound17_2026-11-29/`
  `EdgesN_debug_phase0*.png`, `crop_edgesN_*_debug_phase0.png`, `probe_edges3_tiles_on_top_off_bottom.png`). Owner: "the texture edges
  are still very wrong. They do not have the texture edge tiles we made or the strips, so it is a harsh hard line". No look change
  this phase. Debug view: global `_GroundEdgeDebugView` 1 (Shader.SetGlobalFloat, never the shared material), flat tints over a grey
  base: green = edge-tile transition that survives, red = `wallCutAmount` (full strength in mixed cells, 0.35 elsewhere), blue =
  edge band mask; magenta = band over cut.
  - **Capture trap found first:** `TerrainLightingBridge` sets `_GROUND_EDGE_TILES` (and the ink look) only in its `[ExecuteAlways]
    Update`; `OpenScene` runs the old scene's `OnDisable`, which disables both, and an unfocused Editor does not tick edit-mode Update,
    so a capture straight after `OpenRecreation` renders the fringe fallback with no tiles at all (`*_keywordoff.png`). Round 16's
    captures did have the keyword (mean abs diff vs round 16: keyword on 4.1 / 2.3, off 6.9 / 5.9 on Edges1 / Edges3), so this is a
    trap, not the cause. Fixed: the bridge pushes its globals in `OnEnable` too.
  - **Per boundary, which mechanism draws it today (keyword on):**

| Boundary | Drawn by | Tile art reaches the screen? |
|---|---|---|
| Edges1 rim (snow top / rim) | wall hard cut in a 2 m cell-aligned strip along the whole rim + top slab band (noise cut) | no: green only in slivers > 1.4 m from the wall |
| Edges1 foot (wall / lower ground) | wall hard cut + thin talus band + foot drift dabs + wall snow; cut edge = `step(0.5)` of a bilinear splat | no |
| Edges2 outcrop rim | hard cut + top band | no (green corners only) |
| Edges2 outcrop foot | hard cut, no band | slivers beyond 1.4 m |
| Edges2 dirt bank | hard cut, no band | slivers beyond 1.4 m |
| Edges3 sand inner edge (sand / rock) | top slab band, procedural noise threshold + value-noise bites | no: identical with tiles on and off |
| Edges3 sand outer edge | plateau outline + 6 cm wall strip + water; mixed cells there are cut and lie under the band | no |
| Edges3 shelves | under water (`PaintedWater`) | n/a |

  - **Cause (stated first for the round 17 verdict):** the round 6 wall cut (`wallCutAmount`, 1.0-1.4 m, live: the uv2 reach is 3.0 m
    but the cut tests `< 1.45`) removes the dual-grid transition at every boundary that sits on a wall, and in these scenes every
    boundary the owner looks at sits on a wall. What replaces it is a hard `step(0.5)` tap of the bilinear SDF splat (straight
    segments along the splat texel grid) blended over 1.0-1.4 m (the "slices"), plus the round 12 edge band, which is a per-pixel
    noise threshold cut at 1 px: its value-noise bites read as glass shards and its inner edge is the "knife-cut" line on Edges3.
    The authored 16-case art never reaches a wall boundary; where it survives (Edges3 inner ring, cyan) the opaque band covers it.
    Also seen: the Edges3 sand top has blocky axis-aligned mixed-cell regions 3-5 m inside the rim (a splat channel hovering at 0.5
    under the sand); hidden under the band, left open.
  - **Phase 1 mechanism chosen (and why):** one-sided transitions by **mirrored corner taps**. Near a wall a pixel knows its own-side
    wall distance s and its world gradient (uv2, linear per triangle, so every pixel of a cell along a straight wall extrapolates the
    same s at each corner). A dual-grid corner with s < 0 lies across the wall; its splat tap is replaced by the tap at the corner
    mirrored onto the pixel's side, so no transition can straddle the wall (the round 5 bleeds) and the hard cut is deleted. The edge
    bands become a second dual-grid pass on a 1 m cell: corner "inside band" when its extrapolated s is under the band width
    evaluated at the corner, so the band's inner edge is drawn by the 16-case atlas (ragged silhouette + ink), not by a noise cut.
    Not chosen: an inward SDF threshold shift (shifts every flat boundary of that layer too); a baked wall-distance texture (new per-tile
    asset and bake cost; kept as the fallback if extrapolation seams show at wall corners).
  - **Attempt 1 (capture 17a) failed, approach changed:** the Edges3 sand edge ended in soft torn lobes (the right look), but the debug
    view showed mirroring active over most of the sand top in triangle-shaped patches, and hard axis-aligned cobble rectangles under
    the water. Plateau tops are meshed with large triangles, so the per-vertex uv2 wall distance is not a distance field there:
    interpolated values stay under the 2.95 validity across the whole top and the gradient is arbitrary, so neighbouring cells
    disagree about a shared corner. Any scheme that extrapolates uv2 to corners has this flaw. **Attempt 2:** the corner data must be
    consistent by construction. Every recreation puts its band-carrying top layer in the Stone slot (splat B, `_EdgeBandTop` =
    (0,0,0,1) in all three scenes), and the splat is an SDF (`0.5 + metres / 8`, `TerrainSplatCodec.SignedDistanceRangeMetres` 4), whose
    B boundary is the wall line. So the bands become the channel's own edge strips: on a 1 m dual grid, a corner is in the top band
    when its B value is under `0.5 + width / 8`, in the foot band when over `0.5 - width / 8`, width from world noise at the corner
    only (no per-pixel uv3); the top band composites where the pixel's own B >= 0.5, the foot band where it is below. The round 16
    transition and wall cut are restored unchanged (the game keeps its behaviour; for the band layer the cut only lands under the
    bands).
- 2026-11-29 **look round 17, result** (captures 17a/17b/17c, sheets `sheet_edgesN_round17.png` = Edges1/2 from 17b, Edges3 from
  17c; crops `crop_edgesN_*_round17{b,c}.png`; RandomWorld `RandomWorld_view{0,1}_{before,after}.png`).
  - **Cause (phase 0, first):** the round 6 wall cut removed the 16-case transition at every boundary that sits on a wall, and the
    round 12 band replaced it with a per-pixel noise cut, so no authored tile art reached any boundary the owner looks at.
  - **Built:** `PaintedGround` band edges are a 1 m dual-grid pass of `_GroundEdgeTileAtlasB` over the band layer's own splat SDF
    (`EdgeBandTileWidthAt` at the corner, fixed 4 m reference wall, cap 3.5 m); band branches run without uv2 when the tile path is
    on; debug view `_GroundEdgeDebugView` (global). `TerrainLightingBridge.OnEnable` pushes its globals. Edges3 band widths
    0.17 / 0.10 per metre (were 0.4 / 0.25 against the real 1.7 m step). Phase 2: no new edge sets; the band draws the StoneOverDirt
    set (a wiggly inked rock edge, no grass blades) and sand and snow already sit in the Stone slot. RandomWorld before/after
    identical (1 px over 12 of 1.44 M), terrain fixtures 232/232.
  - **Per boundary (crops):** Edges3 sand left/right: sand ends in torn dark rock lobes, then the step, then water: the owner's
    "sand, rock, rocky edge" order, no straight run on the sand/rock transition. Edges1 rim: the snow ends on slab patches with
    lobed tile edges, dabs kept on the slab. Edges1 foot: no cobble strip (the foot band now lies under the leaned face); soft dabs
    at the foot. Edges2 rim: grey slab band with a ragged inner edge under the moss. Edges2 foot and bank: no paint transition (same
    layer both sides); their lines are outline geometry.
  - **Still wrong:** (1) Edges1 foot: a long straight tone edge on the lower ground, from the uv2-driven foot effects (drift, contact
    shadow) interpolated over large mesh quads. (2) Edges3: the sand's bottom outline is a straight run (geometry, A14), the left band
    is wide where width noise peaks, the underwater talus still shows cobbles in patches, band ink barely reads. (3) The restored wall
    cut still draws uv2 rectangles under the bands (debug red); invisible in the normal capture.
  - **Verdict (harsh).** **A4: Edges1 PASS marginal** (rim lobes vary; the foot tone edge is straight), **Edges2 PASS**, **Edges3 PASS**.
    **A12 MARGINAL**: ragged edge, dark rock rim and foam line pass; pebble islands faint, broken ink barely visible, the bottom sand
    run straight. Not a full pass after three capture rounds.
  - **Next lead:** every remaining straight edge near a wall comes from uv2 interpolated over large plateau and ground quads (wall
    cut, foot drift, contact shadow, hatch). Either subdivide the ground mesh within ~3 m of a wall or bake a per-tile wall-distance
    texture and read it at corners, then delete the wall cut for good. Edges3 bottom run: outline detail (A14), not paint.
- 2026-11-29 **look round 18 (owner: "looks bad, still visually quite off"; relayed: "it's clearly not a clean transition... a weird,
  messy, disjointed thing. It looks unclean, like an AI made it").** Owner calls: every part is wrong (ground surfaces, cliff faces,
  edges, water and shelves); redo the art, judging each texture against a reference crop before shader work; all three scenes
  together. Method: subtract before adding; one transition per boundary. Target crops `Tasks/Captures/MovableCliffs_LookRound18_2026-11-29/targets/`.
  Measure: `Tools/terrain_edge_mock/boundary_profile.py N capture label` (luminance along lines across each boundary; pass = no more
  steps than the reference). Round 17 baseline: Edges3 +5 steps (the reference is one smooth ramp over ~0.7 m; ours drops at once,
  then spikes at the ink, the step ribbon and the cobble edges), Edges2 rim +11, Edges1 0 (its reference is itself full of dab steps,
  so the metric is weak there; judge by eye).
  - **Zones, reference vs capture (counts must match before tuning):**
    - Edges3 sand right. Reference 4: pale pebbled sand / sand greys and tears over 1-2 m / smooth dark wet-rock wash with a few
      cracks / shelf under water. Capture 6: sand / straight-ish tile tear / blotchy mottle band / striped wall ribbon with ink /
      cobble patches and pale blobs / shelf. Remove: ribbon stripes + ink, cobbles, blobs; make the band a wash; add the ramp.
    - Edges1 rim. Reference 2: snow dabs on big pale slabs / the same dabs continue over the shoulder onto the dark face, no line.
      Capture 4: snow / Voronoi slab cut by a hard edge / dashed rim ink on a straight rim / pale shoulder bench. Remove: rim ink,
      cell pattern; keep dabs over the shoulder.
    - Edges1 foot. Reference 2: dark face / soft dab drift climbing the face and thinning onto teal frost-ring ground. Capture 3:
      face / snow wedges on the skirt / dabs on scribble-grass ground with a straight tone edge. Fix the ground fill (rings).
    - Edges2 rim. Reference 3: dark moss top / moss droops over a thin chipped grey lip / dark brown-grey face. Capture 4: top /
      khaki slab band / dashed rim ink / pale plaster face. Remove rim ink; redo the face atlas.
  - **Built (round 18):** art redrawn against the target crops (`targets/compare_*.png`): `EdgeBand_WetRock` (smooth dark wash, few
    cracks) and `EdgeBand_SnowSlab` (big plates, no cell grid) in `edge_band_fills.py`; `Fill_BlueGround` (frost rings),
    `Fill_ForestFloor` (patchy dark olive + scribbles), `Fill_Sand` (outlined pebbles) in `ground_fill_placeholders.py`;
    `CliffFace_Rock` one soft mass with few forked cracks, `CliffFace_Plateau` soft masses (old stacked path kept as `PlateauStacked`).
    Shaders: `PaintedGround._EdgeBandTopRamp` (x width, y darken, z band pattern strength): the band layer darkens toward its band,
    driven by the splat SDF. `Painted/CliffFace` + `TerrainGradePreset.wallPaintedStepMaxHeightMetres/Colour` (rock walls this low draw
    one flat colour, no atlas, no ink) and `wallRimInkOff` (no dashed rim ink); all default off, RandomWorld identical (1 px).
    Values: talus cobbles, water islands and band ink off on all scenes; rim ink off on all three presets; RainGrey painted step 1.9 m.
  - **Result (captures 18a-c, sheets `sheet_edgesN_round18.png`):** Edges3 (18c): pale pebbled sand, torn edge, dark wet-rock wash; no
    cobbles, blobs, ribbon stripes or ink; profile +3 steps (was +5); sand too dark (.437 vs .573), the dark step and the underwater
    shelf walls read as dark straps. Edges1 (18a): one soft dark face mass, frost-ring lower ground, no rim ink; the reference face
    carries the same ring dabs as the top and a broad foot drift, ours a clean face and a white strip. Edges2 (18b): ground and outcrop
    top now match on value (.188/.185, .159/.156) and read patchy; the outcrop face still reads smooth pale plaster; rim +8 steps.
  - **Verdict (harsh). A0 FAIL on all three; the boundaries are cleaner but the scenes do not yet read as the references.** A4 PASS
    all. A12 MARGINAL (structure right, values off). The procedural placeholder art has reached its limit on two items: the Edges2
    face and the Edges1 face dabs need painted art (or ring-dab stamping in the wall shader), not another generator pass.
  - **Next:** Edges3 `Fill_Sand` gain x~1.35 and a painted-step colour matching the lit band; Edges1 face ring dabs from the top's
    snow fill in the same world projection (MC-L4 rim continuity); Edges2 face: owner paints the Plateau atlas, or a reference-matched
    atlas built by hand-placed planes.

- 2026-11-29 **look round 19 (owner: "is the art just bad?... the bottoms of the walls are being ignored for edges"; orchestrator ran
  small workers, judged by capture).** Sheets `Tasks/Captures/MovableCliffs_LookRound19_2026-11-29/sheet_edgesN_round19.png`.
  - **Causes found (debug view, do not re-derive):** (1) with edge tiles on, the FOOT band was tested against the band layer's splat
    SDF, i.e. the plateau's painted outline; the wall leans outward, so the band sat under the wall mesh and never showed. (2) uv2/uv3
    wall distances over big plateau quads are not a field (round 17 lead): masks came out as axis-aligned rectangles. (3) The wall
    mesh was doing texture work: full-strength relief, skirt wedges, ledge shade and outline notches/chunks read as chunky blocks.
  - **Built:** per-tile **wall field** (`TerrainSurfaceTileMeshBuilder.BakeWallFieldPixels`, 256x256 RGBAHalf sub-asset "WallField" of
    the tile data, bound by `TerrainTileBuilder.ApplyWallFieldTexture` as `_WallFieldTex` + `_WallFieldBounds`): r/g = unsigned metres
    to the nearest foot/rim line, b/a = that wall's foot/rim height; `PaintedGround.SampleWallField` picks the side from the pixel's
    own height (one-sided 8-bit values bled across the wall under bilinear filtering). Band tile corners, ramp and every former uv2/uv3
    read use it. Bake 45 ms -> 9 ms (scalar loop, squared minima, bounds skip). Formation scales `LookTuning*Scale` shipped at
    shoulder 1, skirt 0, relief 0.25; `_LedgeShade` 0, `_ReliefShade` 0.15. `RimAndFootDabGrid` reworked: coverage decided at the dab
    centre and thinning with depth (solid, clusters, dots), dabs 1.5x taller than wide, broken lip. Edges1 slab band lighter and
    continuous (top colour .62/.65/.78, min width fraction 0.7). `TerrainOutlineDetailSettings.Shared`: notches, juts, breakaway slabs
    and arc chunks off, jitter 0.15, crumble 0.35 (new `crumbleStrength01` / `arcChunkStrength01`; `Rock` keeps 1/1).
  - **Owner, mid-round:** "still missing the edges where the snowy top turns into the cliff side before it curves" (= the flagstone
    slab band beside the rim; shoulder restored to full size after I had shrunk it). `References/sheet_edges3_groundGeometry.png`:
    yellow lines mark the real geometry; outlines are smooth lobes and every torn/rocky edge is texture inside them. Edges3 sand, shelf
    and a new connector retraced from those lines (`Tools/terrain_edge_mock/trace_owner_geometry.py`). `References/wide-world.jpg` is
    the end goal for generated worlds.
  - **Verdict (harsh). A0 FAIL on all three.** Edges1 closest yet: top -> slab band -> snow over the shoulder -> calm face -> foot
    dabs + talus now reads in the right order; rim snow too bright and opaque on the lit side, rim outline straight-segmented, face
    lacks the dense vertical ink columns. Edges3: outline follows the yellow lines, but the sand step still reads as a dark strap,
    needles red leaks through the sand paint at the right, sand does not grey toward its edge. Edges2: face still pale banded plaster.
  - **Fixtures:** terrain group 197/197. `LowWallStaysLumpy` now pins the unscaled formation; the spacing-independence test uses `Rock`.
  - **Next:** Edges3 repaint the sand region from the new outline + wet-rock ramp inside it (texture, not a step wall); Edges1 rim
    snow as translucent ring dabs matching the top fill; smooth (spline) outline sampling so rims stop reading as polylines; Edges2
    face atlas (needs painted art). RandomWorld not rebuilt this round: rebuild and check before trusting the new defaults in game.

- 2026-11-29 **look round 20, Edges3 only (owner: "lower the water, that's what's making it hard to judge").** Captures
  `Tasks/Captures/MovableCliffs_LookRound20_2026-11-29/` (a low water, b rock walls, c curves).
  - Water 1.6 -> 0.75 m (`Edges3WaterBelowShelfMetres` 0.6 under the shelf; restore once the edges pass). With the shelves exposed:
    outlines were polylines, step walls a flat strap (RainGrey painted step 1.9 -> 0), needles ground leaking into the sand.
  - `TerrainOutlineDetailSettings.curveSmoothing01` (Shared 1, Rock 0): closed centripetal Catmull-Rom through the control points,
    sampled every 0.5 m, before jitter/crumble. Global default: every plateau outline is now a curve through its control points.
  - Result (20c): smooth lobed sand, shelf, connector and left shelf with shaded rock step walls; reads as rock formations for the
    first time. Open: a smaller needles leak remains on the sand's east side (the ANeedlesFoot-as-sand guess fixed part of it), the
    sand paint's torn inner edge and dark band still need judging against the yellow-line sheet, water values untouched.
  - Terrain fixtures 197/197. RandomWorld still not rebuilt on the round 19/20 defaults.

## 9. What comes next (outline only; each becomes its own spec)
**Biomes.** A `TerrainBiome` asset is the bundle a tile or region is painted with: ground palette + edge set, cliff
style and plateau rules (count, size, height range, stacking chance, ramp rule), scatter and decal sets, structure
recipes (existing `TerrainFeatureRecipe`), grade preset, base height shape. Biome borders blend over a band, not at
the tile line. This spec keeps every look value on `TerrainCliffStyle` / `TerrainGradePreset` / decal sets so a biome
only has to reference them.

**World canvas.** One `TerrainWorldMap` asset: a grid of cells (one cell = one 100 m tile) starting at the centre and
growing outward, each cell painted with a biome; strokes drawn across cells for roads, rivers, lakes, rail. It feels
like drawing: paint, stroke, erase, nothing is generated yet. **Generate** turns cells into tile scenes and strokes
into the existing road, water and feature objects; everything generated is an editable, lockable object (MC-D9 is the
first case of that rule). Double-click a cell opens that tile and frames the Scene view; closed tiles stay closed and
draw through the existing preview. It grows out of the Tiles panel's Painter2D map.

## 10. Open decisions
- [x] **MC-Q1** (owner, 2026-11-28): **placeholders now, the owner repaints.** Wave 3 builds on generated placeholder
      atlases (crack routine of `cliff_look_target.py`); the owner paints over them later through the swap guide, as with
      NatureAtlas. Look rounds judge geometry, value structure and edges now; drawn surfaces wait for the owner's art.
      Round 4 (orchestrator, recorded): "placeholders now" includes generated ground fills (`ground_fill_placeholders.py`).
- [ ] **MC-Q5** Edges by rule (MC-L12, noise-cut in the shader, any outline) or by the painted 16-case edge sets of
      `TerrainEdgeTiles_System.md`, or the rule for shape with painted dressing on top (assumed).
- [ ] **MC-Q2** Pits (negative plateaus): keep in this spec (assumed, they are free with the field) or defer?
- [ ] **MC-Q3** May units drop off a low ledge anywhere (assumed yes, 0.7 m) and never off a tall cliff? R0 adds: today
      they also step UP a 0.7 m ledge anywhere, in two frames (assumed kept; owner judges it at the wave 2 ⏸).
- [ ] **MC-Q4** Grade preset per scene for now (assumed), moving to per biome with the Biomes spec?
