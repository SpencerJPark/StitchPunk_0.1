---
status: BUILT in the Terrain Workbench run 2026-12-05: phases 1 to 5 and GP-D9 (45 fixtures green). Owner checks in verify-ground-plants.md. GP-Q2 to GP-Q4 stayed on their defaults.
read first: Memories/Code/Terrain.md section "Grass and weather in a world scene"; Tasks/Verification/verify-grass-weather.md ("Known open items", budget line)
captures: Tasks/Captures/GroundPlants_<date>/NN_<what_it_shows>.png
names verified against: main at c88a9cec (2026-12-05). If a name has drifted, grep and note it in the log at the bottom.
---

# Ground Plants: one table, one atlas, one material

## Context

The carpet draws two hard-coded plant kinds (`GrassPlantKind { Grass, Wheat }`, `PlantKindCount = 2` in `GrassCarpetRenderer`).
Each kind has its own runtime material, its own card texture array and its own submesh per chunk, so a frame costs up to
`maxRingChunkCount` (400) x 2 `Graphics.RenderMesh` calls and two material set-ups. The renderer keeps only the first cover per
kind, so a second grass variant or a flower cover cannot have its own size, bend or far-view behaviour, and one carpet reads one
palette (`Palette_Farmland` for every world). Zoom scaling is two per-kind dials (`farViewKeepShare`, `farViewGrowth`) that were
tuned separately for wheat and grass.

The owner's goal (2026-12-05): grass, grass variants, flowers and wheat coexist, draw together, share one zoom-in and zoom-out
scaling rule, and look good both close and far.

Rules that hold for every phase:
- The close-view look does not change. Every phase ends with a before and after capture pair of `GrassSandbox` at default zoom,
  mid zoom and full zoom-out, compared side by side. A visible difference that the phase did not intend is a failure.
- Owner decisions already settled stay settled: wheat 1.5 to 2 m on brown soil and lying flat along the walker's direction, grass
  tone = the game's grass fill tone, 3 fps stepped wind, roads cut the carpet (see memory `project_grass_weather_spec`).
- This is rendering and editor tooling. The only ECS piece is the existing `GrassTrampleCollectSystem`; no new systems or groups,
  so the entry-pattern and group-placement questions do not apply.
- Acceptance is counted, not timed: the existing budget probe's ranges all cross zero ("a hint, not a pass"). Use
  `ProfilerRecorder` counters ("SetPass Calls Count", "Draw Calls Count", "Vertices Count") with the carpet on and off.

## Skills Needed

`shader-edit` for `PaintedGrass.shader` and the includes. `dots-test` for EditMode fixtures in `Assets/_Scripts/Tests/Terrain/`.
No `dots-*` scaffolding skills.

## Data model

**GP-D1 A plant is a row in a table, not an enum value.** `GrassCoverSettings` stays the authored asset for one plant (it already
holds size, tones, bend, press and far-view fields). A new `GroundPlantSet` ScriptableObject lists the covers a world can grow
(cap 16) and owns the built atlas. A plant's index in the set is its plant id. `GrassPlantKind` stays only as a behaviour preset
that fills defaults (the `Effective*` getters), not as an array index.

**GP-D2 One atlas.** `GroundPlantSet.builtAtlas` is one `Texture2DArray` holding every plant's shape and accent sprites.
Slice size = the largest sprite width x the largest sprite height in the set (today 64 x 192). A smaller sprite is copied at
native pixels into the bottom centre of its slice, never rescaled (point filtering stays crisp); the plant row carries the
`uvScale` that maps the card to the used part of the slice. Each plant row also carries `sliceStart`, `shapeSliceCount`,
`accentSliceCount`. Built in the editor by extending `GrassCardShapeSetBuilder`; `GrassCardShapeSet` stays the per-plant list of
sprites the builder reads. Cost at 32 slices: about 2 MB with mips.

**GP-D3 Per-plant numbers leave the material.** Everything `ApplyMaterialSettings` sets per kind today (`_CardSize`,
`_MaxBendDegrees`, `_WindFrameRate`, `_PressChannel`, `_PressShade`, `_PressedHeightKeep`, `_PressKnee`, `_PressLieFlat`,
`_PressLieSpreadDegrees`, `_AccentSliceStart`, far-view dials) moves into global `Vector4` arrays of length 16 indexed by plant
id, pushed next to the existing tone arrays (which grow from 2 to 16). The vertex shader reads its row with `cardData.w`, which
already carries the kind. One material, one `UnityPerMaterial` block, nothing per plant in it.

**GP-D4 One submesh per chunk.** `GrassCardPlacement` writes every plant's cards into one index range. A chunk is one
`Graphics.RenderMesh` call. Worst case 400 calls sharing one material and one shader variant, instead of 800 across two.

**GP-D5 The carpet reads each tile's own palette.** The cover grid keeps storing a layer index per cell. The renderer builds a
layer-to-plant-id lookup per tile from that tile's palette, so biomes can grow different plants and the "one carpet = one
palette" limit goes away. A cover that is not in the world's `GroundPlantSet` is reported once and grows nothing.

**GP-D6 One far-view rule for every plant.** New include `StitchPlantScale.hlsl` holds the only distance and zoom function, used
by every plant:
- share of cards kept = `lerp(1, plant.farViewPresence, zoomedOut) / distanceScale^2` (the existing survive threshold);
- size of the ones kept = `distanceScale * sqrt(farViewCoverage / shareKept)`, so the ground covered stays constant by
  construction instead of by tuning a second dial.
Each plant has one dial, `farViewPresence` (share kept at full zoom-out). One global dial, `farViewCoverage` (1 = same cover as
close up), lives on the renderer. `farViewGrowth` is deleted. Starting values: wheat 0.25, grass 0.12, flowers 0.12, which gives
wheat 2.0x (was 2.25x) and grass 2.9x (was 2.5x) at coverage 1. `← DECISION GP-Q2` if the owner wants plants to differ more.

**GP-D7 Chunk cap is tiered.** `maxRingChunkCount` moves from the renderer to `TerrainPlatformProfile` beside
`maxGrassCardsPerSquareMetre` and `grassFadeOutDistanceMetres`.

**GP-D8 Two trample masks (owner approved 2026-12-05).** Today one 128 m mask at 512 texels (about 12 MB). Replace with a close
mask (64 m, 256 texels, 0.25 m a texel, as before 2026-12-05) and a far mask (256 m, 256 texels, 1 m a texel). Both take the same
stamps; `StitchTrampleAt` returns the close sample inside the close window and the far sample outside it, cross-faded over the
close window's edge band. About 6 MB, and a trail lasts about 128 m behind the focus.

**GP-D9 On foot and in the caravan cull the same (owner, 2026-12-05, said during the Terrain Workbench run).** Two faults the
owner sees today: (1) when the character gets into the caravan the camera only moves back a little, yet the plants thin out as
if zoomed out; (2) at full zoom-out, fewer plants show from the caravan than on foot. Rule: the same plant level in all four
cases. Close view on foot = close view in the caravan = every card; full zoom-out on foot = full zoom-out in the caravan = the
same kept share and size. So the zoom-out term in `StitchPlantScale.hlsl` must be 0 at the CURRENT mode's close view (the
caravan's wider close camera is a close view, not a pull-back) and 1 at full zoom-out in either mode; it must not be measured
from the on-foot close distance. Suspect (verify first): `GrassCarpetRenderer` remembers one close view and drives
`_StitchGrassZoomOut` from the camera's real pull-back distance, so the caravan's extra distance counts as zoom-out and adds to
the far view's. Built in Phase 4 with the one scaling rule. Proof: four captures (foot close, caravan close, foot far, caravan
far) plus the card counts for each pair, equal within 2%.
Cause, traced in code 2026-12-05 (verifier, not yet probed in play): the distance rule in `PaintedGrass.shader` (about lines
182 to 191) measures each card from the camera and divides by a FIXED `_ReferenceDistance` of 40 m (`GrassCarpetRenderer`
about line 861): `distanceScale = clamp(cameraDistance / 40, 1, 3)`, kept share = `1 / distanceScale^2`. On foot the camera is
about 16.5 m away, so the scale clamps to 1 and every card stays. The vehicle camera is further (a code comment says 57 m, the
prefab's follow offset is about 25 m), so in the caravan cards already thin by distance alone: that is fault 1, with no zoom-out
involved. At full zoom-out the shader measures from the REMEMBERED close camera (`closeViewCameraOffsetFromFocus`, overwritten
every frame while close), so the caravan's larger remembered distance divides the kept share again and brings the 120 m fade
closer: fault 2. Fix belongs in the one scaling rule: the reference distance must be the current mode's close-camera distance
(scale 1 at the close view of either mode), and the zoom-out term must run from that close view to full zoom-out. Probe to run
first, on foot and in the caravan, close and far: `closeViewCameraOffsetFromFocus.magnitude`, `zoomOutExtraDistanceMetres`,
`StrategicZoomState.Mix01`, `_StitchGrassZoomOut`, `ActiveChunkCount` against the chunk cap, `TotalBuiltCardCount`.

## Flowers and variants

A grass variant or a flower field is another `GrassCoverSettings` in the set, assigned to a palette layer like wheat is. Flowers
sprinkled inside grass stay as accent sprites on the grass plant (`accentChance`), as today.
`← DECISION GP-Q1`: is that enough, or should one painted cover be a weighted mix of plants (for example 85% grass, 10% tall
grass, 5% poppies), each with its own size and motion? The table design supports a mix; it adds a `mix` list on the cover and a
weighted pick in `GrassCardPlacement`. Recommended: build the mix in Phase 5 only if the first flower field looks too uniform.

## File manifest

| File | Change |
|---|---|
| `Assets/_Scripts/Data/Terrain/GroundPlantSet.cs` | new: covers list, built atlas, per-plant slice ranges |
| `Assets/_Scripts/Data/Terrain/GrassCoverSettings.cs` | `farViewPresence` replaces keep share + growth; kind becomes a preset |
| `Assets/_Scripts/Editor/Terrain/Grass/GrassCardShapeSetBuilder.cs` | builds the set's atlas; old per-set arrays removed in Phase 4 |
| `Assets/_Scripts/Utils/Terrain/GrassCardPlacement.cs` | plant id in `cardData.w`, one index range, per-tile layer lookup |
| `Assets/_Scripts/MonoBehaviours/Terrain/GrassCarpetRenderer.cs` | one material, plant table push, one `RenderMesh` per chunk |
| `Assets/_Scripts/MonoBehaviours/Terrain/GrassTrampleFieldRenderer.cs` | two masks |
| `Assets/_Scripts/Data/Terrain/TerrainPlatformProfile.cs` | chunk cap per tier |
| `Assets/Shaders/Terrain/PaintedGrass.shader` | reads the plant table; per-material plant properties deleted |
| `Assets/Shaders/Terrain/Include/StitchPlantScale.hlsl` | new: the one scaling rule |
| `Assets/Shaders/Terrain/Include/StitchGrassTones.hlsl` | arrays 2 to 16 |
| `Assets/Shaders/Terrain/Include/StitchWeather.hlsl`, trample stamp and decay shaders | far mask |
| `Assets/_Scripts/Tests/Terrain/` | fixtures named per phase below |

## Build phases

**Phase 0: measure and pin.** No behaviour change.
- Counter probe: `GrassLookCapture` gains a counted mode (SetPass, draw calls, vertices; carpet on and off; default zoom and full
  zoom-out; each platform tier). Record the numbers in this file's log.
- Reference captures of `GrassSandbox` at the three zooms, plus one trample trail close and far.
- Confirm how `PaintedGround` learns a cell's plant kind for `StitchGrassGroundToneAt`, and write the answer here. It must keep
  working when kinds become plant ids; if it reads the splat layer, the same per-tile lookup feeds it.

**Phase 1: two trample masks (GP-D8).** [parallel-safe with Phase 2]
Fixture: `GrassTrampleWindowTests` gains far-window origin and cross-fade cases. Check: walk a line in the far view, zoom in, the
trail is there at close detail near the walker and still visible 100 m back when zoomed out again.

**Phase 2: one atlas (GP-D2).** [parallel-safe with Phase 1]
`GroundPlantSet` asset for the sandbox and for the three worlds, built atlas, both existing materials sample it through
`uvScale` and `sliceStart`. Still two materials. Fixture: slice ranges and `uvScale` for a 24 x 24 and a 64 x 192 plant in one
set. Check: captures identical to Phase 0.

**Phase 3: plant table and one material (GP-D1, D3, D4).**
Per-plant arrays, one material, one submesh. Fixture: `GrassCardPlacement` writes the plant id and a single index range for a
chunk that has two plants. Check: SetPass for the carpet is 1; draw calls are at most the visible chunk count; captures identical.

**Phase 4: one scaling rule (GP-D6) and tiered chunk cap (GP-D7).**
`StitchPlantScale.hlsl`, delete `farViewGrowth`, delete the per-set arrays. This phase changes the far look on purpose (wheat a
little smaller, grass a little larger): the owner judges the full zoom-out capture. Fixture: the share and size maths in C#
mirror (`GroundPlantScale` in `Utils/Terrain`), coverage constant across presence values.

**Phase 5: per-tile palettes (GP-D5), a third and fourth plant.**
Tall grass variant and one flower field as real covers in `Palette_Farmland` and one other biome palette, to prove four plants
in one draw. No mix lists (GP-Q1).

**Phase 6 (only if Phase 3's counts say it is needed): one draw call for the whole ring.**
Replace the per-chunk meshes with one card buffer drawn by a single `Graphics.RenderPrimitivesIndexedIndirect`. This gives
literally one draw call but loses per-chunk culling, so off-screen cards still cost vertex work. `← DECISION GP-Q3`.

## Verification

Retire to `Tasks/Verification/` with `verify-ground-plants.md`: the three-zoom capture pairs, the counter table before and after,
the trample trail check, four plants visible in one scene, and the Switch-tier counts.

## Open decisions

- [x] **GP-Q1** Answered 2026-12-05: separate painted covers plus accents. No weighted mixes.
- [ ] **GP-Q2** One far-view presence for all plants, or keep wheat standing out more than grass (recommended: wheat 0.25, others 0.12)?
- [ ] **GP-Q3** Is "one material, at most one call per visible chunk" enough, or is a literal single draw call a requirement?
  Recommended: decide from the Phase 3 counts on the Switch tier.
- [ ] **GP-Q4** Which platform sets the budget: Switch tier (3 cards a square metre, 60 m fade) or Steam Deck tier?

## Log

**2026-12-05 Phase 0 answer (Terrain Workbench run): how `PaintedGround` learns a plant kind.** It does not read a cell. The
kind is hard-wired to two palette layers (`PaintedGround.shader` about lines 1295 to 1302): kind 0 (grass) tints by
`layerWeights.y` (palette layer 1), kind 1 (wheat) tints by `groundSpecial1Weight`, compiled only under `_GROUND_SPECIAL1`. The
tones are scene-wide globals of length 2 (`_StitchGrassToneDark/Base/Light`, `_StitchGrassTonePatch`, `_StitchGrassGroundTone`
in `StitchGrassTones.hlsl`), pushed by `GrassCarpetRenderer.PushToneGlobals` from ONE resolved palette; the renderer folds the
five layers into two slots, first layer of each kind wins. The baked cover grid (`TerrainTileData.grassCoverCells`, layer index +
area id per cell) is read only by card placement, never by a shader.
What Phases 3 and 5 must therefore change, together: (1) every `2` grows to the plant cap (`PlantKindCount` in
`GrassCarpetRenderer` and `GrassCardPlacement`, the `[2]` arrays in `StitchGrassTones.hlsl` and `PaintedGrass.shader`, the
`clamp(plantKind, 0, 1)`); (2) the ground tint becomes a loop over the five layer weights with a per-material
layer-to-plant-id vector (`_GroundLayerPlantIds`, written with the palette in `TerrainPalette.ApplyToMaterial`, -1 = no plant),
which is the "same per-tile lookup" the spec asks for: the tile material already carries its own palette, so per-tile palettes
need no texture; (3) the first-wins fold is replaced by the layer-to-plant map, so two layers of one kind keep their own tones.
The cover grid layout does not change (it stores a layer; the layer's cover gives the plant id per tile).

**2026-12-05 Phase 5 built (tw-g5), not played.** Per-tile palettes: TerrainTileData.palette (written by GrassCoverGridBaker.BakeTile and GrassWorldSetup.WritePalettesIntoTileDataOfOpenWorldAndReport); the carpet resolves layer-to-plant ids per tile (GrassCarpetRenderer.ResolvePlantIdPerLayer; tile palette, then tileData.palette, then carpet palette); layerSettings is tileSlot*5+layer. Legacy length-2 tone globals deleted; ground tint reads _GroundLayerPlantIds/_GroundLayerPlantIdSpecial plus the length-16 _StitchPlantTone* and _StitchPlantGroundTone tables. A cover must be in the set with a built atlas to tint the ground.
