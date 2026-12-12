---
status: BUILT in the Terrain Workbench run 2026-12-05: Look tab phases L1 and L2, menu clean-up (E4), biome noise bands (B1) with a meadow test biome. Not built: Apply to biome. Owner checks in verify-terrain-look.md. TL-Q3, TL-Q5, TL-Q6 stayed on their defaults.
read first: Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md (R01-R22); Specs/TerrainEditorRedesign_System.md (TE-D1 to TE-D10); Specs/WorldBuilder_System.md (B7); Code/Terrain.md
captures: Captures/TerrainLook_<date>/NN_<what_it_shows>.png
names verified against: main at c88a9cec (2026-12-05). If a name has drifted, grep and note it in the log at the bottom.
---

# Terrain Look: swap the art from inside the editor, without AI

## Context

The Terrain Editor window (tabs World, Sculpt, Plateaus, Paint, Features, Roads, Water, Decals, Props, Generate, Nav) never edits
a palette. Its only palette code is a read-only tint lookup for the Paint swatches (`TerrainPaintPanel.cs`). Today, to change how
the ground looks, a person must find the right asset in the Project window and know which of about 47 menu items to run after:

| To change | Where it lives today | What must run after |
|---|---|---|
| A ground layer's texture or tile size | `TerrainPalette` asset, Inspector | `ApplyToMaterial` (only runs on generate or composite) |
| A layer's colour | `TerrainPalette.tint`, which never reaches the ground material (it only colours the Paint swatches) | nothing works |
| Which plant grows on a layer | `TerrainPaletteLayer.grassCover`, Inspector | `Grass/Rebake Grass Cover On Open Tiles` |
| A plant's size, density, tones, wind, far view | `GrassCoverSettings` asset, Inspector | carpet refreshes itself |
| A plant's sprites | `GrassCardShapeSet` asset | `Assets/Stitch Punk/Rebuild Grass Card Shape Set Array` |
| Cliff texture, edge tufts, fringe | `TerrainPalette` asset, Inspector | regenerate or composite |
| Which palette a tile wears | set by the generator from the biome | regenerate |
| Wind and weather | `WeatherAuthoring` in the gameplay subscene, presets in `_WeatherLibrary.asset` | re-enter play |

Neither existing editor plan covers this. `WorldBuilder_System.md` B7 ("making a biome is easy": name it, pick or duplicate a
palette, drag spawnables) is the closest and is not built.

The owner's goal (2026-12-05): swap textures and get creative with how things move from inside the editor; the builder feels
cohesive and universal; it can be handed to a level designer who builds new things without AI help.

Rules that hold for every phase:
- Built to `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`, audited against R01 to R22. Every task has a before and after capture of
  each affected tab (recipe: `Code/AnimationToolkit.md`, "A session CAN see the editor UI"; repaint about 20 times before
  `GrabPixels`). The orchestrator judges the captures, never a green gate. No capture, not done.
- Point at the world first: every change shows in the Scene view as it is made. No tab that is only a form; list on the left,
  big detail with thumbnails on the right (memory `feedback_readable_editor_panels`).
- **No menu item is ever a required step.** If an art change needs a rebuild, the window does it or shows one button for it.
- Symbols over words, one palette, Clip Editor layout leads (memory `feedback_editor_visual_language`).
- Editor tooling only: no ECS systems, so the entry-pattern and group questions do not apply.
- Depends on `GroundPlants_System.md` only in Phase 3 (plants); Phases 1 and 2 can be built first.

## Skills Needed

`ui-uitk` for the tab. `dots-test` for EditMode fixtures in `Assets/_Scripts/Tests/Terrain/`. No `dots-*` scaffolding skills.

## What the designer sees

**TL-D1 A new `Look` tab** in the Terrain Editor. `← DECISION TL-Q2` on its place in the tab order (recommended: right after
Paint, because painting a layer and changing what that layer looks like are one thought).

Left column, a list with thumbnails:
1. Palette picker at the top: the palette of the tile under the Scene view centre, a dropdown of every palette in the project,
   `+ Duplicate` and `+ New`.
2. The five ground layers (Dirt, Grass, Forest, Stone, Special), each row showing its texture and its plant.
3. Cliffs and edges (cliff texture, edge tufts, fringe strip).
4. Plants (every plant in the world's plant set).
5. Wind and weather.

Right column, the detail of the selected row:
- **Ground layer:** a large texture slot that takes a drag from the Project window or a click to pick; tile size slider; colour;
  a plant slot (pick from the plant list, or none); rim darken and foot hatch. Changes show on every open tile at once.
- **Cliffs and edges:** the same slot-and-slider pattern for `cliffTexture`, `edgeTuftAtlas`, `edgeFringeStrip` and their sizes.
- **Plant:** sprite strip (drag sprites in, drag to reorder, x to remove; the atlas rebuilds itself), size, density, tones, a
  `Motion` group (bend, sway, stiffness, wind frame rate, what happens when walked on) and one far-view dial. A `Blow` button
  runs a gust across the Scene view so motion can be judged without entering play.
- **Wind and weather:** the preset list from `_WeatherLibrary.asset`; picking one previews it in the Scene view; sliders for
  direction, strength and gust size edit the preset; `Use in this world` writes it to the world's `WeatherAuthoring`.

**TL-D2 Colour works.** `TerrainPalette.tint` reaches the ground material (`ApplyToMaterial` sets it, `PaintedGround` multiplies
by it), so the colour control does what it says. Existing palettes are set to white first so nothing shifts.

**TL-D3 Changes apply themselves.** A `TerrainLookApplier` in the editor assembly watches palette, cover and shape-set edits
made through the tab and, debounced, does the matching work for open tiles: `ApplyToMaterial`, grass cover rebake for the tiles
whose plant assignment changed, atlas rebuild. Closed tiles that wear an edited palette are marked stale; the World tab shows
them and one `Update look on N tiles` button fixes them (it opens and closes each, as `GrassWorldSetup` does today).

**TL-D4 A health strip.** Along the bottom of the Look tab, one line per thing that would make the look silently wrong, each with
a `Fix` button: no grass renderer in the scene, no weather bridge, a tile without a cover grid, a plant not in the plant set, a
far-view ground bake older than the palette, a palette layer with no texture. This replaces knowing which menu item to run.

**TL-D5 Switching a tile's palette is a click.** With a tile selected in the World tab, the Look tab's palette picker changes
that tile's palette (and locks it against regeneration, per the generated-marker rule). `Apply to biome` writes it to the biome
asset instead so regeneration keeps it.

**TL-D6 Menu clean-up.** Menu items the window now covers are removed. Spike, recreation and capture items move under
`Stitch Punk/Terrain/Dev/`. What stays at the top level: the editor itself and world creation.

**TL-D7 A written guide and a hand-off test.** `Vault/Reference/Terrain/DesignerGuide.md`: one page per job ("change the grass texture",
"add a new flower", "make a snowy palette", "make the wind stronger"), each a numbered list of clicks with a capture. The
definition of done for this spec: a person who has not worked on the project does all four jobs from the guide alone.

## Biome recipes: noise bands (owner idea 2026-12-05)

The owner wants to make a biome by shaping noise and saying what each level of it becomes: in a meadow, which parts are grass,
which are flowers, which are raised ground such as plateaus. This absorbs `WorldBuilder_System.md` B7 ("making a biome is easy").

What exists already, as data with no visual authoring: `TerrainBiome` holds `groundMix` (grass and forest shares plus a patch
size), `exactGroundRules` (`TerrainBiomeRule` with `noiseFrequency` and `noiseThreshold`, built by `TerrainBiomeGroundRules`),
`landformMix`, `scatterSet` and `spawnables`. The generator already turns noise thresholds into ground layers; nobody can see or
shape that noise.

**TL-D8 A biome is a stack of noise bands you can see.** A `Biome` row in the Look tab's list opens the recipe:
- A noise preview square (the actual noise the generator will use) with controls for patch size, stretch, roughness and seed.
- Under it, a band strip from low to high. Each band is dragged wider or narrower and is assigned one outcome: a ground layer
  (which brings its plant, so "flowers" is a band whose layer grows the flower cover), bare ground, or raised ground (a plateau
  of a chosen height). The preview square is coloured by band as the strip changes.
- More than one noise can be stacked (for example a broad one for plateaus and a fine one for flower patches); a later noise
  only decides inside the bands that are marked as open to it.
- Bands write the existing `exactGroundRules` and `landformMix` data where those can express the recipe, so the generator stays
  one code path. Where they cannot (plateau from a noise level), the rule type gains an outcome field.

**TL-D9 A test tile for every biome.** `Test this biome` builds a scratch world of 3 x 3 tiles of only that biome in a throwaway
scene, with the same generator as a real world, and frames it in the Scene view. `Reroll` changes the seed. Every recipe edit
regenerates the scratch tiles (debounced), so the designer sees real ground, real plants and real plateaus, not only the
preview square. The scratch scene is never saved into a world.

`← DECISION TL-Q6`: should a noise level also drive what is scattered (trees, rocks, props), or do those stay on the biome's
spawn list with their own density? Recommended: ground, plants and plateaus first; scatter by band as a follow-up, because the
spawn list already works.

## File manifest

| File | Change |
|---|---|
| `Assets/_Scripts/Editor/Terrain/Window/TerrainLookPanel.cs` | new tab: list and detail |
| `Assets/_Scripts/Editor/Terrain/Window/TerrainLookPlantDetail.cs` | new: plant detail, sprite strip, motion group |
| `Assets/_Scripts/Editor/Terrain/Window/TerrainLookHealthStrip.cs` | new: checks and fixes |
| `Assets/_Scripts/Editor/Terrain/TerrainLookApplier.cs` | new: debounced apply, stale marking |
| `Assets/_Scripts/Editor/Terrain/Window/TerrainEditorWindow.cs` | register the tab |
| `Assets/_Scripts/Editor/Terrain/Window/TerrainTilesPanel.cs` | stale-look badge and the update button |
| `Assets/_Scripts/Data/Terrain/TerrainPalette.cs`, `Assets/Shaders/Terrain/PaintedGround.shader` | tint reaches the material |
| `Assets/_Scripts/Editor/Terrain/Grass/GrassWorldSetup.cs` | its steps become callable fixes for the health strip |
| `Vault/Reference/Terrain/DesignerGuide.md` | new |

## Build phases

**Phase 0: probe.** One `execute_code` probe each for: does editing a palette asset and calling `ApplyToMaterial` on an open
tile's material update the Scene view without a rebuild; can the wind globals be driven in edit mode for the `Blow` preview;
how long a grass cover rebake of one open tile takes (it sets the debounce). Capture every current tab as the "before" set.

**Phase 1: ground layers, cliffs and edges (TL-D1 partly, D2, D3).** The tab, the palette picker, layer and cliff detail, live
apply on open tiles, colour working. Fixture: `TerrainLookApplier` picks the right work for each kind of edit (texture change
does not rebake grass; plant change does). Check by capture: swap the grass layer texture and a cliff texture in `GrassSandbox`.

**Phase 2: health strip, stale tiles, palette per tile (TL-D4, D5).** Fixture: each check reports and its fix clears it.
Check by capture: a fresh scene with nothing set up goes green by pressing `Fix` only.

**Phase 3: plants and motion.** Needs `GroundPlants_System.md` Phase 3 (plant table) so a new plant is a row, not a code change.
Plant list, sprite strip with automatic atlas rebuild, motion group, `Blow`, far-view dial, `+ New plant` (drop sprites, name
it, pick grass-like or wheat-like behaviour). Check by capture: add a flower plant from sprites and paint it, no menu item used.

**Phase 4: wind and weather.** Preset list, live preview, edit, use in this world.

**Phase 5: biome recipes and the test tile (TL-D8, D9).** Probe first: time a 3 x 3 scratch build (it sets how live the test
can be) and list what `TerrainBiomeRule` and `landformMix` can already express. Fixture: a band strip round-trips to rules and
back; band shares match the measured share of generated cells within a few percent. Check by capture: build a meadow with a
grass band, a flower band and a plateau band from nothing, and its test tile.

**Phase 6: menu clean-up, guide, hand-off test (TL-D6, D7).** The owner (or a tester) runs the guide jobs cold; "make a new
biome" is added as a fifth job.

## Verification

Retire to `Verification/` with `verify-terrain-look.md`: the capture pairs per tab, the four guide jobs as checkbox steps,
and a list of every menu item removed and where its function went.

## Open decisions

- [x] **TL-Q1** Answered 2026-12-05: the designer knows basic Unity (Project window, drag an asset).
- [x] **TL-Q2** Answered 2026-12-05: one new `Look` tab right after Paint.
- [ ] **TL-Q3** Does editing a palette change every world that uses it at once (recommended: yes, with the stale-tile button),
  or should the first edit in a world offer to duplicate the palette for that world?
- [x] **TL-Q4** Answered 2026-12-05: plants and wind first; water, clouds, trees and props are a later phase.
- [ ] **TL-Q6** Biome noise bands: ground, plants and plateaus only (recommended), or scatter (trees, rocks, props) by band too?
- [ ] **TL-Q5** Guide format: a markdown page with captures in `Vault/Reference/Terrain/` (recommended), or in-window help beside each control?

## Log

**2026-12-05 Phase 0 probes (Terrain Workbench run, GrassSandbox, tile 0,0 open):**
- `palette.ApplyToMaterial(tile ground material)` takes under 1 ms and writes the tile's own material asset
  (`M_Ground_Tile_x_z.mat`), so a palette edit can apply on every change with no debounce needed for cost.
- A grass cover rebake of ONE open tile (`GrassCoverGridBaker.BakeTile`) took 8.8 s. A plant assignment change therefore cannot
  rebake as you type: it needs a debounce, a visible "rebaking" state, and one rebake per tile, not per edit.
- The wind globals are live in edit mode (`WeatherShaderBridge` is `ExecuteAlways`; `_StitchWindNoise` read (12, 3, 3, 0)), so the
  `Blow` preview can drive them without entering play.
- Importer probe: a PNG sheet with `TextureImporterShape.Texture2DArray` and `flipbookColumns` imports as a real, per-platform
  compressed `Texture2DArray` (5 x 1024: BC7, 11 mips, 13.6 MB; max size applies per slice). Bake sets use this for arrays.
