---
status: SPEC DRAFT 2026-12-05. Nothing in this file is built. Open questions GP-Q1 to GP-Q4 are the owner's; GP-D calls are made.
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
in one draw. Mix lists only if GP-Q1 says so.

**Phase 6 (only if Phase 3's counts say it is needed): one draw call for the whole ring.**
Replace the per-chunk meshes with one card buffer drawn by a single `Graphics.RenderPrimitivesIndexedIndirect`. This gives
literally one draw call but loses per-chunk culling, so off-screen cards still cost vertex work. `← DECISION GP-Q3`.

## Verification

Retire to `Tasks/Verification/` with `verify-ground-plants.md`: the three-zoom capture pairs, the counter table before and after,
the trample trail check, four plants visible in one scene, and the Switch-tier counts.

## Open decisions

- [ ] **GP-Q1** Flowers and variants: separate painted covers plus accents (recommended), or weighted mixes inside one cover?
- [ ] **GP-Q2** One far-view presence for all plants, or keep wheat standing out more than grass (recommended: wheat 0.25, others 0.12)?
- [ ] **GP-Q3** Is "one material, at most one call per visible chunk" enough, or is a literal single draw call a requirement?
  Recommended: decide from the Phase 3 counts on the Switch tier.
- [ ] **GP-Q4** Which platform sets the budget: Switch tier (3 cards a square metre, 60 m fade) or Steam Deck tier?

## Log

(empty)
