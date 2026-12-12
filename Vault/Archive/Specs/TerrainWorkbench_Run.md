---
status: CLOSED AS FAR AS IT CAN GO WITHOUT THE OWNER (2026-12-06, ledger entry 11 is the closing report). Built: Phases 0-3, G1-G5 with GP-D9, K1, K2, L1, L2, E1, E2, E4, B1, B2 (on the shipped edge path), B3, B4, C, rail, R2, P1, P2, P6 measured. Not built: K3 dropped, K4 parked, P5 not re-measured, ET-D11 hand edge corners. Open owner checks: Verification/verify-terrain-workbench.md.
start prompt: Spencer/Prompt_TerrainWorkbench_Run.md
ledger: Archive/Specs/TerrainWorkbench_Run_Ledger.md (append only; resume from its last three entries)
detail specs this run builds: Specs/GroundPlants_System.md, Specs/TerrainLook_System.md
captures: Captures/TerrainWorkbench_<date>/NN_<what_it_shows>.png
names verified against: main at 7ff0fb4a (2026-12-05). If a name has drifted, grep and note it in the ledger.
---

# Terrain Workbench: one combined run

## 1. What this is

On 2026-12-05 the owner asked for the terrain work to be pulled into one plan that can run in the background:
- every ground plant in one atlas, one draw, one zoom rule (optimise it now);
- clear rules and templates for how terrain art is built: what is a single texture, a packed texture, a texture array, an atlas;
- swap art and motion from inside the editor; make biomes by shaping noise, with a test;
- a builder that feels like one tool and can be handed to a level designer who works without AI.

Fourteen older documents each hold a piece of this, most with stale status tables. Section 7 says what happens to every one of
them. This file is the only task list; the older documents are decision and findings archives.

**The goal test for the whole run:** a person who has not worked on the project follows `Vault/Reference/Terrain/DesignerGuide.md` and,
with no menu items and no help, changes a ground texture, adds a cliff texture from a template, adds a flower, makes a new
biome from noise bands, and sketches a small world on the canvas. The counted costs in Track P do not get worse while doing so.

## 2. Rules for the run

**Tiers** (reused from `WorldLook_WorldBuilder_Run.md` section 2; state the tier in every prompt):
- Director (this session, Fable): holds this file and the ledger, is the only caller of `mcp__UnityMCP__*`, judges captures,
  merges. Does not write feature code.
- Spec leads (Sonnet, `spec-lead` through `/worktree-run`): one per track that is marked parallel, in its own worktree.
- Workers and verifiers (Sonnet; Haiku only for greps): one or two named files, a pasted brief, `devloop.py gate` before the
  report, never resumed after a cap. Briefs follow the root `CLAUDE.md` checklist.

**No owner checkpoints.** Where a question is open, take the default written here, log it in the ledger as "decided in place of
an owner call", and move on. Never stop to ask, never write "needs painted art": make a placeholder from the template and go on.
Everything only the owner can judge is collected in the closing report (section 8).

**Proof.**
- Editor UI: `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`, audit R01 to R22, before and after capture of every affected tab,
  judged by the director from the capture. No capture, not done.
- Look-preserving work (Tracks A and G): capture pairs at close, mid and far zoom in `GrassSandbox` and `Edges2`. An unintended
  visible difference is a failure. `Edges2` at round 37 is the cliff standard and is not restyled.
- Cost: counted, not timed (`ProfilerRecorder` SetPass, draw calls, vertices, texture memory), per platform tier.
- Tests: only real logic; each fixture is named in its phase; revert the fix to watch it fail or delete the test.

**Standing traps** (from the memory notes; do not rediscover):
- `ListAgents` before trunk work; a busy peer means a worktree. Check `git diff --cached` before each commit; commit by path.
- The Editor stays open. The owner is remote: run `unity_focus.ps1` in a loop, `unity_dialogs.ps1` for modal dialogs, no `.cs`
  edits while in play. Never run a player build.
- A branch that adds a shader leaves the gate broker stuck: run fixtures and restore trunk by hand, hand new metas to the worktree.
- Rebuilding the grass sandbox deletes the owner's hand-edited road: use the in-place refresh. Check `git status` outside the
  sandbox after any builder run.
- Never regenerate the Rim or Foot sets. No feature `OnValidate` may bypass `ShouldRaiseForValidate` (startup rebake fix).
- A capture right after a rebuild can show holes: wait a few seconds with Unity focused. Open tiles before capturing a built world.

## 3. Order

```
Phase 0  Truth pass and baselines
Phase 1  Track A  Art contract (rules, templates, validators)          trunk
Phase 2  Track G  Ground Plants            } parallel worktrees: the three touch
         Track K  Texture packing          } different shaders (PaintedGrass,
         Track L1 Look tab, ground + cliffs} PaintedGround + PaintedCliffFace, editor only)
Phase 3  Track L2 Look tab: plants, motion, weather, health strip      needs G phase 3
         Track E  Editor cohesion (old panels, floating trees)         parallel with L2
Phase 4  Track B  Biome recipes, test tile, ground edge tiles, biome gaps
Phase 5  Track C  World canvas            } parallel worktrees
         Track R  Rail, room for villages }
Phase 6  Track P  Performance and pre-build debts (measured from Phase 0 on; fixes land here)
Phase 7  Close: guide, hand-off rehearsal, verification files, document retirement, report
```

A phase starts when the one before it has merged and its proof is in the ledger. Inside a phase, tracks run in parallel.

**How the parallel work is kept safe.** There is one Unity Editor, so there is one director and everything that needs the
Editor (captures, play, bakes, fixtures) goes through it one track at a time. What runs in parallel is the code: at most three
spec leads at once, each in its own worktree, each owning the files below and touching nothing else. A track that needs a file
it does not own asks the director, who sequences that one edit on trunk. Tracks merge one at a time; the next track rebases
before its proof.

| Track | Owns |
|---|---|
| A | `Vault/Reference/Terrain/`, `Assets/Textures/Terrain/_Templates/`, new `Editor/Terrain/Art/` (contract, validator, bake set) |
| G | `PaintedGrass.shader`, `StitchPlantScale.hlsl`, `StitchGrassTones.hlsl`, trample shaders, `GrassCarpetRenderer`, `GrassTrampleFieldRenderer`, `GrassCardPlacement`, `GrassCoverSettings`, `Editor/Terrain/Grass/` |
| K | `PaintedGround.shader`, `PaintedCliffFace.shader`, `TerrainPalette.ApplyToMaterial`, the far-view ground bake |
| L | new `Window/TerrainLook*.cs`, `TerrainLookApplier`; the one-line tab registration in `TerrainEditorWindow.cs` goes through the director |
| E | the six old panels in `Editor/Terrain/Window/`, `Editor/Terrain/Features/` (drape) |
| B | `TerrainBiome*`, `TerrainBiomeGroundRules`, edge tile files, the generator's ground rules |
| C | new `TerrainWorldMap` and canvas window, `TerrainWorldRecipeBuilder` |
| R | rail files under `Editor/Terrain/Features/` and `Data/Terrain/`, nav cell rules |
| P | tile subscene bake, `TerrainBudgetCheck`, `TerrainDataReport`, `TerrainSurfaceTileMeshBuilder` (after K and B have merged) |

Shared files with more than one interested track (`TerrainPalette.cs` fields, `TerrainEditorWindow.cs`, `TerrainPlatformProfile.cs`,
`StitchWeather.hlsl`): field additions only, made by the director on trunk before the phase's worktrees are cut.

## 4. Phase 0: truth pass and baselines

1. Rewrite the status header of every document in section 7 marked "fix header" from its own log and from the code (grep the
   named symbol). Do not rewrite their bodies.
2. Baselines, recorded in the ledger: counter table (carpet on and off, ground only, cliffs only; default and far zoom; each
   tier) in `GrassSandbox` and `RandomWorld`; texture memory per terrain material; capture set of every Terrain Editor tab and
   of the two look scenes at three zooms.
3. Confirm how `PaintedGround` learns a cell's plant kind (Ground Plants Phase 0 question) and write the answer in that spec.

## 5. Tracks

### Track A: art contract (new; owner ask 2026-12-05)

Today there is no terrain art guide. Channel meanings live only in shader comments. Palette textures are mixed sizes (512 and
1024), some uncompressed, each ground layer is its own texture and sampler, and the cliff shader reads eight separate textures.

**A-D1 One rule for choosing a texture kind.** Written into `Vault/Reference/Terrain/ArtContract.md` and enforced by A3:

| The art is | It ships as | Why |
|---|---|---|
| Tiling colour, several chosen between per pixel (ground layers) | **texture array**, all slices one size | one sampler, mips never bleed between layers, a second palette in one tile costs nothing extra |
| Cut-out cards of a batch drawn together (plants, edge tufts) | **texture array**, sprites at native pixels in the slice corner | one material for every plant |
| Mixed-size pictures placed one at a time (decals, tree and prop cards) | **atlas** on a grid with a gutter | sizes differ; a gutter of 4 px at full size keeps mips clean |
| Greyscale masks read at the same spot (relief cavity, top wrap, tone, ink, lip, foot) | **packed texture**: one mask per channel | four masks for the price of one |
| The same packed set repeated per variant (cliff formations, edge sets per ground pair) | **packed texture array** | variants without new samplers |
| Tiling greyscale noise (macro, blend, margin cluster, slab, talus, ripple, fog, grain) | **packed texture**, linear, shared by every terrain shader | no noise ever ships as its own RGB file |
| Data the tools bake per tile (splat, distance fields, wall field, biome mask, road distance) | tool-owned, never hand-made; formats listed in the contract (distance fields never DXT) | artists must not edit these |
| Colour grade | LUT strip, width = height squared | as today |

**A-D2 One sheet per slot.** For every slot a designer can swap, the contract has one row: what it is, pixel size, colour or
data, what each channel means, tiling or not, safe area, import settings, where the file goes, which builder consumes it. Slots:
ground layer fill, cliff face strip, cliff formation, rock relief, rim transition, cap edge, edge fringe strip, ground edge tile
set, edge tuft, plant card, plant accent, road surface, decal, tree card, prop card, water ripple, grade LUT.

**A-D3 Templates.** Each slot has a template PNG written by the tools (not hand-kept): correct size, channel legend, tiling
guides, safe area, a labelled example. The Look tab shows `Save template` beside every slot (amends `TerrainLook_System.md`
TL-D1). Templates live in `Assets/Textures/Terrain/_Templates/`.

**A-D4 Validation in plain words.** Dropping a file on a slot checks it against the sheet and says what is wrong and how to fix
it ("this cliff strip is 1000 x 500; it must be 1024 x 512", "this fill does not tile: the left and right edges differ"). Import
settings are applied by an `AssetPostprocessor` keyed on the slot folder, so nobody sets compression or sRGB by hand.

**A-D5 Sources stay separate; the tool bakes (owner ask 2026-12-05).** Nobody assembles an array, an atlas or a packed
texture in a paint program. Every baked texture is a small asset (a "bake set") that lists its source images, one per slice,
cell or channel. In the Look tab the set shows as a row of slots: drag an image onto a slot, press `Bake`, and the tool writes
the array, atlas or packed texture and points the materials at it. Swapping one ground tile, one plant sprite or one mask later
is replacing one source image and pressing `Bake` again. The sources are ordinary PNGs in the slot folder, the baked file is
marked generated and is never edited by hand, and a set whose sources are newer than its bake shows as stale in the health
strip with a `Bake` button. `GrassCardShapeSet` already works this way for plant cards; this makes it the rule for every kind.

Tasks: A1 inventory to contract doc (from the 2026-12-05 slot inventory in the ledger; re-verify each shader's Properties block).
A2 template writer. A3 validator and importer presets, fixture per rule. A5 the bake-set asset, its slot row and `Bake` button, stale check (fixture: a set round-trips; one replaced source changes only its slice). A4 migrate the existing art into the slot folders
(sizes and settings normalised; look unchanged by capture).

### Track K: texture packing (the optimisation the contract implies)

Each task measures first, changes one shader, proves the look unchanged by capture, and records samplers and memory saved. A
task whose measured saving is nil is dropped and the contract row is corrected to what is actually built.
- K1 Ground layers: `_BaseTex`, `_LayerRTex`, `_LayerGTex`, `_LayerBTex`, `_LayerATex` become one array built per palette.
  Feeds the biome-border second palette (`WorldBuilder_System.md` B5) and the far-view bake.
- K2 Cliff: `_RockReliefNormalTex` (two channels), `_RockReliefCavityTex` and `_RockReliefTopWrapTex` become one packed texture.
- K3 Noise: the tiling greyscale noises become one shared packed texture.
- K4 Edge tufts join the plant atlas (after Track G phase 2).
Every K task is built on the bake set of A-D5, so each packed result keeps its separate, swappable sources. The existing
Texture Packer tab (`Packages/com.dotsanimationtoolkit/Editor/TexturePacker/`) is checked first as the packing tool; if it fits,
the bake set calls its recipe instead of new code.

### Track G: ground plants

Build `GroundPlants_System.md` phases 1 to 5 as written (two trample masks, one atlas, plant table and one material, one zoom
rule, per-tile palettes with a tall grass and a flower plant). Defaults taken: GP-Q2 wheat presence 0.25, others 0.12; GP-Q3
decide the single-draw phase from the Switch-tier counts; GP-Q4 the Switch tier sets the budget.

### Track L: the Look tab

Build `TerrainLook_System.md`. L1 = its phases 0 to 2 (ground layers, cliffs and edges, colour working, changes apply
themselves, health strip, palette per tile). L2 = its phases 3 and 4 (plants, motion, wind and weather). Its phase 5 is Track B
and its phase 6 is the close. Defaults taken: TL-Q3 an edit changes every world that uses the palette; TL-Q5 markdown guide;
TL-Q6 bands decide ground, plants and plateaus only.

### Track E: editor cohesion

- E1 The panels still on the old form layout (Decals, Props, Water, Generate, World, Nav) move to the shared skeleton
  (`TerrainEditorRedesign_System.md` TE-D3, TE-D8, TE-D9; `TerrainCompletion_Plan.md` E4, E5). One capture pair per tab.
- E2 Floating trees: `FeaturePlacement_System.md` FP-L (drape, local-space plans, live and baked preview, bake triggers).
- E3 Feature picker names truncate at 177 pt; fix by the style guide.
- E4 Menu clean-up (`TerrainLook_System.md` TL-D6) across all of the above.

### Track B: biomes

- B1 Biome recipes as noise bands and the test tile (`TerrainLook_System.md` TL-D8, TL-D9; replaces World Builder B7).
- B2 Ground edge tiles, ground half only: `TerrainEdgeTiles_System.md` P1 to P6 (corner votes, sets and template writer, pair
  overrides, cleanup, snap brush, cost check). Its Phase T (terrace edges) is dead. Sets follow the contract's packed-array row.
- B3 Biome gaps from the World Builder log: far view of a border tile shows one biome and no cliff tint; cliff tint in hand
  mode; colour step at a tile seam on a border; third biome in one tile; ink and fringe paths ignore Special1 and borders.
- B4 Farmland toward `Reference/Farm.png` (open the image first): fields are the wheat carpet, so `WorldFeatures_System.md`
  WF-5-4 and WF-5-6 (field mesh and `Painted/Field`) are not built; rows turning with each field come from the plant table.

### Track R: rail and room for villages (owner call 2026-12-05)

- R1 Rail: `WorldFeatures_System.md` WF-8-1 to WF-8-6 (rail as a drawable path, grade and curve constraints, nav cell rules,
  viaduct, rail graph and stations). Rideable trains stay in their own spec; the graph is built so that spec can use it.
- R2 Room for villages and fences, proven, not built out: the owner's position is that features are already swappable
  placeables, so a village or a fence line should need no new code. Prove it: make one "hamlet" feature (a few placeholder
  building prefabs on pads along a path) and one fence line along a farm field edge using only the Features tab and existing
  recipe types. Anything that needed code is a gap to fix in the feature system here. Village layout rules (WF-7) and breakable
  fence behaviour (FP-2) stay out; a fence placed now gains breaking later without being re-placed.

### Track C: world canvas

`WorldBuilder_System.md` Phase 4, C1 to C6: `TerrainWorldMap`, the canvas, gestures, navigate, generate and reroll, per-tile
regenerate under 15 s. Default taken: C5-a seam points fixed. The canvas paints biomes made in Track B.

### Track P: performance and pre-build debts

- P1 Grass cover grid baked into the tile subscene (today the carpet references every tile's authoring data; a build would
  load them all).
- P2 `TerrainBudgetCheck` and `TerrainDataReport` read `TerrainPlatformProfile`; the Switch budgets of `TerrainCompletion_Plan.md`
  TC-D2 are enforced with a plain message, not only recorded.
- P3 Tile weight: `TerrainLoadTime_System.md` LT-D5 second step (flat-block quad merge; 53k vertices against a 30k target).
- P4 `FLOW_FIELD_MAP_COUNT` becomes a `NavGridSettings` value (`Terrain_Spikes.md` S4).
- P5 Tile load hitch re-measured (`Terrain_System.md` P10-2) and tile build time on wall tiles (190 to 380 ms against 150 ms).
- P6 Generator rebuild time for RandomWorld (about 600 s): measure, then cut the largest cost.
- P7 Final counter table against the Phase 0 baselines, per tier.

## 6. Not in this run

Named so nobody builds them by accident; each stays in its own spec for a later run:
- Village layout rules, far-forest canopy and generator population (`WorldFeatures_System.md` WF-7, WF-9, WF-10) and
  rideable trains. Rail itself and a proof that villages and fences can be placed are in (Track R).
- Breakable fence behaviour (`FeaturePlacement_System.md` FP-2); placing fences is in.
- Fast-travel events, location registry and strategic HUD (`Terrain_System.md` P12), interiors (P13).
- New biome art beyond placeholders (snow, beach, ocean, badlands, mountains, city, trench): after this run the owner can make
  them with the recipe editor and the templates, which is the point.
- Movable Cliffs wave 3 look items for Edges1 and Edges3.
TW-Q1 answered 2026-12-05: rail pulled in; villages and fences need only be placeable as features, which Track R proves.

## 7. What happens to each older document

| Document | Fate |
|---|---|
| `Plans/GroundPlants_System.md` | built by Track G; retires to Verification |
| `Plans/TerrainLook_System.md` | built by Tracks L and B1; retires to Verification |
| `Plans/WorldBuilder_System.md` | fix header (B6 is built; B7 moved); C1 to C6 and the gaps built by Tracks C and B3; then retires |
| `Plans/TerrainEdgeTiles_System.md` | fix header (P0 and Phase T work exists); ground half built by B2; Phase T marked dead |
| `Plans/FeaturePlacement_System.md` | FP-L built by E2; FP-3 and FP-4 (trample cards and crush strokes) marked superseded by the grass carpet's trample field; FP-2 stays |
| `Plans/WorldFeatures_System.md` | fix header (WF-1 to WF-4 built); WF-5-1, 5-2, 5-4, 5-6 marked dead; WF-8 built by Track R; WF-7, WF-9, WF-10 stay for a later run |
| `NewPlans/TerrainCompletion_Plan.md` | fix table from its log and the code (road tool and far-view rig exist); E4, E5, S1b built here; S4 stays |
| `NewPlans/TerrainEditorRedesign_System.md` | decisions TE-D1 to D10 stay; its phase table is replaced by a pointer to Track E |
| `Plans/TerrainLoadTime_System.md` | LT-D5 built by P3; A2 and A3 measured; then retires |
| `Plans/MovableCliffs_System.md` | archive of decisions MC-D1 to D14 and findings; header says so; no tasks taken from it |
| `Plans/WorldLook_WorldBuilder_Run.md` + ledger | closed: look accepted at round 37; its open gates W4 and W5 are P5; retire with a short `verify-world-look.md` |
| `Plans/Terrain_Spikes.md`, `Plans/TerrainTiles_System.md` | records; untouched |
| `Verification/NaturalCliffs_System.md`, `verify-natural-cliffs.md` | look checks closed as superseded; seam gap A8, ledge and caravan walks, reroll time carried into `verify-world-look.md` |
| `Verification/verify-terrain.md`, `verify-grass-weather.md`, `verify-ink-look.md` | stay as owner checklists; new panels and plants added |

## 8. Close

1. `Vault/Reference/Terrain/DesignerGuide.md` (jobs with captures) and `Vault/Reference/Terrain/ArtContract.md`.
2. Hand-off rehearsal: a fresh Sonnet agent with no project context and only the guide writes, click by click, how it would do
   each job; every place it has to guess is a guide or tool defect to fix. (The real test, a person, is the owner's.)
3. Verification files for each retired spec, `Plans/README.md` links, `Code/Terrain.md`, `Editor.md`, `Shaders.md`.
4. Closing report in the ledger and to the owner: what was built, the counter table before and after, every decision taken in
   place of an owner call, and the list of things only the owner's eyes can close.

## Open decisions

- [x] **TW-Q1** Answered 2026-12-05: rail in; villages and fences only as placeable features (Track R); the rest of section 6 stays out.
- Carried, on defaults unless answered: GP-Q2, GP-Q3, GP-Q4, TL-Q3, TL-Q5, TL-Q6, C5-a.
