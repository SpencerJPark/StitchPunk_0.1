# Terrain Workbench run: ledger

Append only. One entry per phase step or merged track: date, what was done, proof (captures, counters, fixtures), decisions
taken in place of an owner call, next step. After a context compaction, re-read `TerrainWorkbench_Run.md` sections 2 to 5 and
the last three entries here.

## Entry 0 (2026-12-05): spec written, run not started

Inputs gathered while writing the spec, so Phase 0 does not repeat them (re-verify before relying on any line):
- Carpet today: two plant kinds, one material and one card array each, up to 400 chunks x 2 `Graphics.RenderMesh` calls.
  Meadow array 24 x 24 x 2 slices, wheat array 64 x 192 x 4 slices. `maxRingChunkCount` 400 is on the renderer, not tiered.
- Trample: one 128 m mask at 512 texels since 26ba0b8b (interim; Ground Plants Phase 1 replaces it with two masks).
- Terrain shaders: 18 in `Assets/Shaders/Terrain/`. The only texture array is `_CardShapes`. `PaintedGround` reads five layer
  textures as separate samplers plus fringe, cliff, macro, blend noise, margin cluster, edge band slab and talus, and the
  per-tile maps. `PaintedCliffFace` reads face atlas, rim transition, three rock relief maps, margin cluster, formation atlas
  (already packed: R tone, G ink, B lip, A foot) and cap edge atlas.
- Palette textures are mixed: 512 fills uncompressed, 1024 fills compressed, none packed. No terrain art guide exists.
- The Terrain Editor window never edits a palette; `TerrainPalette.tint` never reaches the ground material.
- Stale tables found: `TerrainCompletion_Plan.md`, `TerrainEditorRedesign_System.md`, `TerrainEdgeTiles_System.md` header,
  `WorldBuilder_System.md` line 289, `Terrain.md` note that ribbon roads are not built.

Next: Phase 0.

## Entry 1 (2026-12-05): Phase 0 done (truth pass and baselines)

**Headers fixed** (status lines only, bodies untouched): `WorldBuilder_System.md` (B1 to B6 built, B7 moved to Track B1),
`TerrainEdgeTiles_System.md` (P0 and the shader path exist, Phase T dead), `WorldFeatures_System.md` (WF-1 to WF-4 built;
WF-5-1, 5-2, 5-4, 5-6 dead), `FeaturePlacement_System.md` (FP-3, FP-4 superseded by the trample field), `TerrainCompletion_Plan.md`
(table re-read against code: E3, S1, S2, S3, W1 built), `TerrainEditorRedesign_System.md` (phase table replaced by a pointer to
Track E), `MovableCliffs_System.md` (archive), `Code/Terrain.md` (ribbon roads are built).

**Baselines**, all in `Captures/TerrainWorkbench_2026-12-05/`:
- `00_baseline_editor_tabs/` (11 tabs at 760 x 900). Read by the director: Decals, Props, Water, Generate, Nav and World are
  still the old form layout (label + field stacks, grey filled buttons, no cards); footer text is clipped on every tab (R01);
  Props rule rows and the Water body name are clipped (R01); Water has three loose headings with no list (R09, R13).
- `01_baseline_texture_memory.txt`: 66 unique textures bound to `Painted/*` materials, 456 MB in the Editor.
- `02_baseline_counters_GrassSandbox.txt`, `02_baseline_counters_RandomWorld.txt`: whole-frame Editor render counters, Game view
  1920 x 1080, mean of 40 frames, three tiers x two zooms x (all, carpet off, ground only, cliffs only).

| Scene | Tier | Zoom | SetPass all / carpet off | Vertices | Triangles all / carpet off | Carpet cards | Chunks |
|---|---|---|---|---|---|---|---|
| GrassSandbox | PC | default | 77 / 76 | 460 k | 390 k / 370 k | 16,655 | 45 |
| GrassSandbox | PC | far | 85 / 80 | 867 k | 1,355 k / 982 k | 186,689 | 400 |
| GrassSandbox | Deck | far | 85 / 82 | 867 k | 1,215 k / 982 k | 116,495 | 396 |
| GrassSandbox | Switch | default | 75 / 74 | 460 k | 377 k / 369 k | 6,483 | 45 |
| GrassSandbox | Switch | far | 88 / 89 | 906 k | 1,063 k / 1,007 k | 28,304 | 175 |
| RandomWorld | PC | default | 91 / 90 | 316 k | 342 k / 324 k | 11,455 | 35 |
| RandomWorld | PC | far | 592 / 589 | 5,000 k | 4,489 k / 4,268 k | 110,675 | 400 |
| RandomWorld | Switch | default | 89 / 88 | 316 k | 331 k / 324 k | 4,298 | 35 |
| RandomWorld | Switch | far | 595 / 593 | 4,777 k | 4,132 k / 4,086 k | 23,036 | 194 |

  What the table says: the carpet costs 1 to 5 SetPass, so its material count is not the problem; its cost is triangles at far
  zoom (up to 373 k on PC). The far view of a real world is the heavy case and it is NOT the carpet: 590 SetPass and 5 million
  vertices in RandomWorld with the carpet off, the same on every tier. That is Track P and Track K work (tile draw count, ground
  mesh weight, far-view stand-in), and the number P7 must beat. "Draw Calls Count" and "Batches Count" read 0 under Entities
  Graphics in the Editor, so SetPass, vertices and triangles are the counters this run uses. Carpet vertices do not show in
  "Vertices Count" (RenderMesh path); triangles do.
- `03_slot_inventory.md`: every texture each terrain shader reads, re-verified against the Properties blocks (input of A1).
- `04_baseline_look_GrassSandbox/`: near, default, far (camera offset -50), vehicle, wheat edge, plateau rim, road edge.
- Still owed, taken at the start of the track that needs them: full strategic zoom-out capture of GrassSandbox (Track G's
  "before"), Edges2 at three zooms (Track K's "before"; taken once Track A's code has compiled, a reload closes tile subscenes).

**Ground Plants Phase 0 question answered** (written into `GroundPlants_System.md`, Log): `PaintedGround` does not read a cell's
plant; kind 0 tints by palette layer 1 and kind 1 by the Special 1 layer, from scene-wide globals of length 2. Phases 3 and 5
therefore need a per-material layer-to-plant-id vector written with the palette.

**Owner note received during the run (2026-12-05), recorded as GP-D9:** plants thin out too early when the character gets into
the caravan, and fewer plants show at full zoom-out from the caravan than on foot. Rule: same plant level on foot and in the
caravan, close and far. Built in Track G Phase 4 with the one scaling rule; proof is four captures and matching card counts.

**Decided in place of an owner call:**
- Slot sizes, folders and import rules of the art contract (table in `Vault/Reference/Terrain/ArtContract.md` section 3), including ground
  fills at 1024 and one folder per slot under `Assets/Textures/Terrain/`.
- The channel packer for packed bake sets follows the Texture Packer's byte-exact source decode but is its own small baker
  (`TerrainBakeSetBaker`): the package's baker is keyed to its node graph request and cannot write arrays or atlases.
- Edge tufts, tree cards and decals keep today's compressed, bilinear import in the slot table, because A4 must not change the look.

Trap hit: the first `execute_code` of the session returned `success: false` with null data while the Editor was unfocused and
importing; the call had in fact run (the capture files appeared). Check the disk before re-sending a call that returns null.

Next: Phase 1, Track A (A1 contract doc written; A2, A3, A5 code in progress on trunk; then A4 migration).

## Entry 2 (2026-12-05): Phase 1 done, Track A (art contract) merged on trunk

**Built** (`Assets/_Scripts/Editor/Terrain/Art/`, commits 09e6b2e9 and the A4 commit after it):
- A1 `Vault/Reference/Terrain/ArtContract.md`: the texture-kind rule, one sheet per slot, tool-owned data, what the checker says.
- A2 `TerrainArtTemplateWriter`: one template PNG per slot in `Assets/Textures/Terrain/_Templates/` (size, channel legend with a
  labelled ramp per channel, row bands, cell numbers and example blobs, tiling edges marked). Written by the tool, never hand-kept.
- A3 `TerrainArtSlot` (the contract as data, 20 slot ids), `TerrainArtValidator` (plain-words problems with a fix each),
  `TerrainArtImportPostprocessor` (import settings from the slot folder on every import).
- A5 `TerrainBakeSet` + `TerrainBakeSetBaker` (texture array, atlas with gutter, packed channels; sources stay separate PNGs;
  baked asset keeps its guid; stale when a source's bytes change), `TerrainArtSlotField` and `TerrainBakeSetRow` (the slot row and
  `Bake` button the Look tab will host; also the bake set's Inspector), `TerrainArtPreviewWindow` (dev, for captures).
  First real set: `_BakeSets/BakeSet_RockRelief` packs normal x, normal y, cavity and top wrap into one texture (1.3 s). K2 uses it.
- A4 migration: 34 files moved with `AssetDatabase.MoveAsset` into `GroundFills/`, `CliffFaceStrips/`, `CliffFormations/`,
  `RockRelief/`, `RimTransitions/`, `CapEdges/`, `EdgeFringes/`, `EdgeTufts/`, `NoiseSources/`; the four 512 fills upscaled 2x
  (wrap-padded bilinear) so every fill is 1024; seven C# path constants and eight tool scripts repointed.

**Proof:**
- Fixtures: `TerrainArtValidatorTests` (7) and `TerrainBakeSetBakerTests` (6, incl. the round trip: replace one source, only its
  slice changes, same guid): 13 of 13 green. Two of them failed first against real bugs in the tiling check (it compared the
  wrong pair of columns), which is the proof they can fail.
- UI capture: `10_trackA_ui/` (slot catalogue, rock relief bake set, stale state). Read by the director: R01 no clipped text
  (file name ellipsis carries a tooltip), R15 no literal greys, R16 the only colour is the warning hue on problems and the stale
  badge, R17 disabled clear button dimmed. Defects carried to L1, where the row gets its real home: file name shares the meta
  line with the size and is cut to "RockRel..."; the row sits on the bare window tone (the style guide wants cards and a darker
  list body); a packed set names every source after one slot, so Cavity and Top wrap get the Normal slot's wording.
- Look: Edges2 before and after A4 at three zooms (`05_look_Edges2/`): mean difference 0.001 to 0.003 of 255, under 0.01% of
  pixels over 8. Unchanged. GrassSandbox pairs (`04_...` against `11_afterA4_GrassSandbox/`) are NOT pixel-comparable: they are
  play-mode captures and the camera, shadows and units had drifted between runs (mean 1 to 35). Read side by side by the
  director: dirt, grass and road fills look the same. From here on a sandbox "before" is taken at play start, straight before
  the "after", by the same call.
- Template sheet read by the director: readable at every size after one rework. Known defects, to fix with the designer guide:
  labels overlap on the two narrow strips (rim transition, edge fringe) and the legend covers cell 1 of the tuft template.

**Decided in place of an owner call:**
- Not migrated, each with its reason in `ArtContract.md` section 6: `Grass/` sprites (Track G moves them with the one-atlas
  work; the importer must then keep them as Sprites), `EdgeTiles/T_EdgeAtlas_*` (B2 rebuilds the sets), `EdgeBands/` (K3 measures
  first), `Decals/T_DecalAtlas` and `Cards/` (no separate sources exist), the mesh height maps, the look-test art.
- `Assets/EdgesTest2.png`, the fringe strip most palettes use, is tagged as colour but holds data. Retagging it changes the look,
  so it was left alone. Owner item for the closing report.
- Slot folders `NoiseSources/` and `DecalPictures/` instead of `Noise/` and `Decals/`: the importer acts on a folder name, and the
  first compile had already re-imported four existing textures before any capture (reverted).

**Traps:**
- A new `AssetPostprocessor` keyed on folder names acts on existing folders the moment it compiles. Check `git status` for
  changed `.meta` files right after the first compile of any importer.
- `git checkout` of a `.meta` while the old assembly is still loaded re-imports with the old rule; compile first, then revert.
- New tool `Tools/devloop/capture_diff.py before after`: mean, p99, worst and share of pixels over 8.

Next: Phase 2. Director adds the shared fields on trunk, then Tracks G, K and L1 run in parallel worktrees.

## Entry 3 (2026-12-05): Phase 2 merged (G phases 1-2, K1, L1)

How the parallel work actually ran: no gate broker was running and the offline gate cannot run inside a worktree (no
`Library/Bee`), so each lead worked blind (lint + a verifier reading its whole diff) and the director did the real checks after
merging each branch into main, one at a time: offline gate, Editor compile, `ShaderUtil.GetShaderMessages`, fixtures, captures.
All three branches compiled first time. Leads take 4 to 9 minutes each.

**Track G, Ground Plants phases 1 and 2** (lead `tw-g1`, merge b80a4148, verified 7ae5241d)
- Phase 1: close trample mask 64 m / 256 texels and far mask 256 m / 256 texels, both stepped, cross-faded in `StitchTrampleAt`.
- Phase 2: `GroundPlantSet` (cap 16) with one atlas, rows carry `sliceStart`, slice counts and `uvScale`;
  `Assets/ScriptableObjects/Terrain/GroundPlantSet_Default.asset` built by `Stitch Punk/Terrain/Grass/Build Default Ground Plant
  Set` (4 covers, 12 slices of 64 x 192); covers point at it through `GrassCoverSettings.plantSet`.
- Proof: `GrassTrampleWindowTests` + `GroundPlantSetTests` 13 green; grass and trample shaders compile with no new messages;
  `30_trackG1/` close-view pairs (default, wheat edge, zoomed in) read as identical by the director; trample stats alive on both
  masks (fast press decays in 2 s, slow press holds: 0.69 at 4.5 s against 0.87 before, a different read-back window, not a look
  change). Not proven by capture: the 100 m trail in the far view (owner's eyes; the capture harness does not walk a line).

**Track K1, ground layer array + colour** (lead `tw-k1`, merge 78cda2c4, verified 4d463151)
- Bake set arrays now go through the importer: a PNG sheet with `TextureImporterShape.Texture2DArray`, so arrays are
  per-platform compressed. `PaintedGround` samples ONE array `_GroundLayers` (dirt, grass, forest, stone, special 1) in place of
  five textures; `TerrainPalette.groundLayerArray`; `TerrainPaletteGroundArray` bakes one set per palette.
- TL-D2: `_LayerTint0..4` reach the shader; every palette tint was reset to white first (they held swatch colours).
- Migration done in the Editor by the director: 12 arrays baked (9 palettes + 3 "custom" sets for materials whose five
  textures match no palette, among them BiomeWorld's border tiles), all 158 `Painted/Ground` materials and far-view sub-materials
  re-pointed by their exact five-texture set.
- Measured: ground layer samplers 5 -> 1. Memory per array 3.4 MB (DXT1, 5 x 1024 with mips) after two fixes made at the gate:
  normal compression instead of BC7 (13.6 MB, double the old singles for no visible gain) and no alpha channel (one empty
  slice had turned an array into DXT5, 6.8 MB). Honest reading: memory does not go down. Five shared singles cost about
  3.4 MB once; arrays cost 3.4 MB per palette in view. What the array buys is four samplers and a free second palette in a tile.
  The old textures are still referenced by the materials until K2's follow-up clears them.
- Proof: Edges2 at three zooms against the A4 set: mean difference 0.28 to 0.45 of 255, under 0.06% of pixels over 8 (slice
  order confirmed by this too). GrassSandbox taken at play start both times: road edge 0.3, default 0.6, plateau rim 0.6.
  `TerrainBakeSetBakerTests` 7 green after the round-trip test was rewritten to read the baked sheet from disk (its GPU read-back
  of a non-readable imported array failed silently).

**Track L1, Look tab phases 1 and 2** (lead `tw-l1`, merge 9a18f5b2, verified 12d6da51)
- The tab: palette picker (follows the active tile), eight rows (five ground layers, cliff, edge fringe, edge tufts), detail
  cards (Texture through the art slot field with `Save template`, Size and colour, Plant), `TerrainLookApplier` (debounced,
  open tiles applied at once, closed tiles listed as stale and updated by one button), health rows with `Fix`, palette per tile
  (sets `TerrainTileData.handAuthored`, the lock the generator already respects), stale badge on the World tab.
- Proof: `TerrainLookApplierTests` + `TerrainLookHealthStripTests` 8 green. Functional probes in the Editor: a colour edit reaches
  the open tile's material (`_LayerTint0` 1,1,1 -> 1,0.21,0.21 -> back); a texture swap re-bakes the palette's array in 3.6 s
  (it did NOT before a fix: the applier only re-applied the material, and the ground samples the array); `Update look` on 8
  stale tiles took 7 s. Captures `21_`, `22_` (380 pt) and `23_look_tab_L1_rework`. Audit by the director: R01 holds at both
  widths; R09 list on its own surface with flat rows; R14 health rows moved from the middle of the tab to under the picker;
  R18 selected row's meta was unreadable on blue, fixed. Open: the window footer clips at 380 pt (Track E); the list surface is
  only slightly darker than the window on this skin; the plant card is read-only until L2.
- Left out, decided in place of an owner call: `Apply to biome` (needs the region's generation profile, which the tab does not
  hold; B1 owns biomes). TL-Q3 default taken: an edit changes every world that wears the palette.

**Decided in place of an owner call:**
- Ground arrays use normal compression (DXT1), as the fills did before, not the contract's "high quality". Contract to be corrected.
- Materials that matched no palette got their own custom bake set rather than being forced onto a palette (63 materials share
  one: TestWorld and the default `M_PaintedGround`).
- Paint tab swatches now read white (they showed the palette tint): Track E replaces them with the fill's average colour.

**Traps:**
- A subagent lead that leaves a background `sleep` running keeps waking the director with empty notifications; stop the task.
- The play-mode capture harness sometimes misses its zoom on the "far" pose (the pair then differs by 35 of 255 with no look
  change): read the pair, never the number alone.
- First `Graphics.CopyTexture` from an imported array into a render texture fails silently on a format mismatch.

Next: Phase 3 in progress: `tw-g2` (plant table, one material) merged and being verified; `tw-k2` (relief pack, retire the old
layer textures) and `tw-e1` (six old panels) ready to merge; then G phase 4 with GP-D9, L2, K3.

## Entry 4 (2026-12-05): Phase 3 merged (G phases 3-4 with the caravan rule, K2, E1, L2) and rail R1 started early

**Ground Plants Phase 3** (lead `tw-g2`, verified b22f3baa): one carpet material; per-plant tables of length 16 indexed by plant
id (`_StitchPlantSize`, `_StitchPlantPress`, `_StitchPlantPressLie`, `_StitchPlantAtlas`, `_StitchPlantTone*`); one index range
and one `RenderMesh` per chunk. The ground still reads the legacy length-2 tone globals (until Phase 5).
Counted (`32_trackG2/counters.txt`, GrassSandbox, PC tier): carpet SetPass 1 at default zoom (was 1) and 2 at far zoom (was 5);
cards and triangles equal the Phase 0 baseline; wheat-edge and default pairs read as identical. A fixture written blind
(`FillChunk_TwoPlantsInOneChunk...`) failed in Unity: the test's split column fell outside the chunk it filled; test fixed.

**Ground Plants Phase 4 + GP-D9** (lead `tw-g3`, verified a20382a6): `StitchPlantScale.hlsl` + C# mirror `GroundPlantScale`
(`GroundPlantScaleTests`, 14 green with the placement fixtures); `farViewKeepShare` renamed `farViewPresence`, `farViewGrowth`
deleted; chunk cap now `TerrainPlatformProfile.maxGrassRingChunkCount` (400 / 400 / 200).
The caravan rule, measured in play (`33_trackG3_caravan/four_cases.txt`):

| Case | Close camera | Reference | Zoomed out | Cards | Chunks |
|---|---|---|---|---|---|
| On foot, close | 36 m | 40 m | 0 | 16,655 | 45 |
| On foot, full zoom-out | | 40 m | 1 | 186,689 | 400 |
| Caravan, close | 91 m | 91 m | 0 | 57,026 | 135 |
| Caravan, full zoom-out | | 91 m | 1 | 188,127 | 400 |

  Full zoom-out differs by 0.8% between the two (rule: within 2%). The caravan's close view is not thinned any more: its camera is
  91 m from the focus (the code comment said 57), far past the old fixed 40 m reference, which is why the owner saw it cull.
  The four captures read by the director: full grass in the caravan close view, the same carpet at full zoom-out in both.
  On foot the close view is unchanged (same 16,655 cards as the baseline). Owner's eyes: whether the caravan close view now has
  the density he wants, and the far look (wheat 2.0x, grass 2.9x by the one rule).

**K2** (lead `tw-k2`, verified dcca8a83): `PaintedCliffFace` samples one packed relief texture (`_RockReliefPacked`) in place of
three; `TerrainPalette.ApplyToMaterial` no longer writes the five old layer textures and 158 ground materials were cleared of
them; the far-view builder and the recreation scenes read layer art from the palette. Edges2 after K1 + K2 is pixel-identical
to the pre-array look (mean 0.001 to 0.004 of 255): the K1 difference of 0.3 was the BC7 experiment, gone with DXT1.
Honest reading of K2: Edges2 uses the drawn-formation path, so the relief change is not visible there and no scene shows the
relief path alone; the saving is two samplers and one 2048 x 1024 texture.
**K3 dropped, K4 parked, decided in place of an owner call:** the tiling noises are three 512 textures (about 4 MB together)
on two or three samplers; packing them saves almost nothing and risks the ground look, which is the spec's rule for dropping a K
task. Edge tufts joining the plant atlas (K4) needs the tuft mesh to carry plant ids; parked behind Ground Plants Phase 5.

**E1** (lead `tw-e1`, verified dcca8a83): Decals, Props, Water, Generate, Nav and World on the shared skeleton (pane header with
one primary action, cards, flat lists on the list surface, segmented controls for modes, kit empty states); new
`TerrainUiLists.cs`. Captures `40_trackE1_760/` and `41_trackE1_380/`, read by the director: no clipped text at either width
(R01), one primary per tab (R12), lists flat (R09), empty states designed (R13). Defects kept for the polish pass: the World
map is wider than a 380 pt dock (scrolls sideways), Water's Create and Selected cards stack full-width buttons, the Props tab is
titled "Scatter". Window: Features rail icon made monochrome, footer keeps the full line in a tooltip.

**L2** (lead `tw-l2`, verified 35926c98): plants as rows of the world's plant set, `New plant` (name, grass-like or wheat-like,
drop sprites), plant detail (sprite strips that rebuild the atlas by themselves, size and density, tones, motion with `Blow`,
far view), a plant picker on every ground layer with a rebake status row, wind and weather presets with live preview and `Use
in this world`. 22 fixtures green. Captures `24_look_tab_L2/` (layer, plant, wind). Defects kept for the polish pass: two
plants named the same show twice with no way to tell them apart (sandbox and world covers share names), the walked-on dropdown
shows the raw enum name `PlantKindDefault`, preset rows show asset names (`Weather_Calm`), the wind row has an empty thumbnail.
Not yet looked at: `Blow` in the Scene view, creating a plant from sprites end to end (the designer-guide rehearsal does both).

**Rail R1, started ahead of its phase because it shares no files with Phases 3 and 4** (lead `tw-r1`, verified 2aa89fc4):
`TerrainRail` (same strip tool as roads and rivers), `TerrainRailProfile`, `TerrainRailConstraints` (too steep / too tight, in
plain words, shown on the line and in the Roads tab's Rail mode), bed carved through the road bake, `TerrainRailStation`,
rail graph with stations as nodes and `RailGraphQuery.TryFindRoute`, viaduct span planner. 39 fixtures green.
Left for a second rail lead: rail mask and the nav hookup (`TerrainSurface.Rail` exists but nothing sets it), rail ribbon and
sleepers, viaduct meshes, a capture of a drawn line. One compile error fixed at the gate (`ToolkitStatusTone.Success` does not
exist; it is `Ok`); a second "error" was the offline gate compiling against a stale `ref.dll` of another assembly (let Unity
compile once, then gate again).

**Traps:**
- A worktree's `devloop gate` is unavailable (no `Library/Bee`); leads work blind, so every lead's FIRST fixture run happens at
  the director's gate. Run every new fixture group at merge, even when the look is unchanged.
- `EntityQuery` built from an enableable component skips entities where it is disabled: query the always-present component.
- Boarding the caravan from a probe: enable `DrivingCaravan` on the player (with the caravan entity), `CaravanDriving` on and
  `CaravanParked` off on the caravan; `PlayerInputManager` then switches the camera.

In progress: `tw-g5` (per-tile plant palettes, tall grass and flowers), `tw-b1` (biome noise bands, test tile), `tw-p1`
(budgets enforced, flat-block quad merge, flow-field count); a verifier is tracing why the far view of RandomWorld costs 590
SetPass and 5 million vertices.

## Entry 5 (2026-12-05): STOPPED MID-RUN (usage limit). Resume from here.

**Unmerged branches, all built blind (never compiled in Unity), each needs the director's gate (merge, `devloop gate game`,
Editor compile, shader messages, fixtures, captures):**
- `spec/tw-g5` Ground Plants Phase 5 (per-tile palettes, ground tint by plant id, tall grass + flower plants). After merging run
  IN ORDER, with a world scene open: `GrassPlantSpriteGenerator.MoveExistingPlantSpritesIntoSlotFoldersAndReport()`,
  `GrassWorldSetup.AddTallGrassAndFlowerPlantsAndReport()`, `GrassWorldSetup.WritePalettesIntoTileDataOfOpenWorldAndReport()`,
  `TerrainPaletteGroundArray.WritePlantIdsOnEveryGroundMaterial()`, then rebake the grass cover. Check the ground tint by capture.
- `spec/tw-p1` P2 (budgets per tier, `TerrainBudgetCheckTests`), P3 (flat-block quad merge behind
  `TerrainSurfaceTileMeshBuilder.MergeFlatBlocks`, left TRUE by the lead although it never ran: A/B it on a flat tile and a
  cliff tile, look for cracks), P4 (already done before this run). The lead's own estimate: the merge only helps open flat
  ground; a 53k tile is mostly split cells and crack catchers, so 30k needs more than this.
- `spec/tw-b1` biome noise bands + test tile: the lead was STOPPED while waiting on its verifier. Read `git log main..spec/tw-b1`
  and its diff before merging; treat it as unreviewed and possibly incomplete.

**Uncommitted on main, saved to disk but NOT verified: `Assets/Scenes/Sandbox/RandomWorld.unity` and
`Assets/Scenes/SubScenes/RandomWorld_Sub.unity`.** Finding (`50_farview_streamed_RandomWorld.txt`): the far view cost is not
the carpet. (1) Every tile subscene is `AutoLoadScene` on in all four worlds, so all 25 tiles stay resident; with the tiles
streamed the far view drops from 5.0 M to 2.2 M vertices (0.58 M with sun shadows off: the zoomed shadow pass is the next
cost). (2) About 500 of the 590 SetPass are 500 legacy `GroundDecals` GameObjects left in the world's main scene by the camp
template, each drawn alone. Tried fix, saved in those two files: `GroundDecals` moved into `RandomWorld_Sub` (bakes to
entities, should batch) and the 25 tile subscenes set to streamed. It was NOT measured or captured afterwards. Next step:
play RandomWorld, re-run the far-view counters, capture default and far for holes and missing decals; keep and commit if good
(then do the same for BiomeWorld, TerrainWorld, GrassSandbox through one editor method), otherwise `git checkout` the two files
with the Editor on another scene.

**Not started:** Track B2 (ground edge tiles), B3 (biome gaps), B4 (farmland), Track C (world canvas), rail remainder (rail
mask + nav, ribbon and sleepers, viaduct meshes, a drawn-line capture), R2 (hamlet and fence proof), E2 (FP-L drape), E4 (menu
clean-up), P1 (cover grid in the tile subscene), P5/P6/P7 measurements, the Look tab polish list (entry 4), template label
overlaps, section 8 close (designer guide, hand-off rehearsal, verification files, document retirement, closing report).
Worktrees `tw-g5`, `tw-p1`, `tw-b1` still exist; `tw-g1` was not removed (one dirty entry).

## Entry 6 (2026-12-05): second sitting. Merged G5, P2, B1, C, rail 2, E4; far view fixed; close written. CLOSING REPORT.

Entry 5's three waiting branches were gated and merged, three more leads ran (world canvas, rail second half, menu clean-up
and polish), and the close (section 8) was done as far as it can be without the owner. What is NOT built is listed plainly below.

### What was built in this sitting

- **Far view cost** (the Phase 0 finding, Track P7's target). Two causes, both fixed in RandomWorld and TerrainWorld: every tile
  subscene was `AutoLoadScene` on, so all tiles stayed resident; and 500 legacy `GroundDecals` GameObjects from the camp template
  each drew alone. Tiles are now streamed and the decals bake through the world's gameplay subscene. Captures
  `51_farview_fix_RandomWorld/`, `52_farview_fix_TerrainWorld/`: no holes at default or full zoom-out. BiomeWorld and GrassSandbox
  were left auto-loading (small worlds; the sandbox capture harness relies on it).
- **Ground Plants Phase 5** (`tw-g5`): the carpet reads each tile's own palette; the ground tint follows the plant table through
  `_GroundLayerPlantIds` on each tile material; the legacy length-2 tone globals are gone; plant sprites moved to `PlantCards/`
  and `PlantAccents/`; two new plants (tall grass, flowers) with tool-made placeholder sprites. 45 fixtures green.
  Proof `34_trackG5/`: BiomeWorld grows plants on three palettes in one carpet. Two faults found and fixed at the gate:
  (1) `Palette_Forest` and `Palette_Grassland` had no plants at all (every tile used to borrow Farmland's through the single
  carpet palette), so they were given the meadow grass; (2) my first placement of flowers on Farmland's Stone layer grew flowers
  out of the camp paving in TerrainWorld, so flowers and tall grass moved to a new `Palette_Meadow` and Farmland and the sandbox
  palette went back to their original plants.
- **Biome noise bands and test tile** (`tw-b1`, TL-D8, TL-D9): a biome row in the Look tab opens a noise preview coloured by
  band, a draggable band strip, an outcome per band (a ground layer with its plant, or raised ground with a height), `Test this
  biome` and `Reroll`. Proof `25_look_tab_biomes/`: a meadow biome made from nothing (grass 55%, flowers 25%, raised 3 m 20%;
  measured shares 54 / 25 / 22%), its test world built in 123 s, and in play it shows grass, flower bands and band plateaus.
  One noise stack is read by the generator; the data holds a list for later stacks.
- **World canvas** (`tw-c1`, C1 to C6): `TerrainWorldMap`, biome chips, `Open | Paint | Select`, `Generate`, `Reroll`, `Lock`,
  `Unlock`, double-click to jump; the map scales to the tab width. 9 fixtures green. Not done: a reroll changes heights and
  biome only (roads, rivers, features, scatter and cover are not re-run for the tile); gestures untried by hand; reroll time
  not measured against the 15 s target; cells are not coloured by the seed-picked biome until painted.
- **Rail, second half** (`tw-r2`): ribbon with sleepers and rail strips, a rail mask PNG read by the nav bake
  (`TerrainSurface.Rail`), viaduct deck and piers, level crossings, the Rail card's plain-words lines. 62 fixtures green.
  NO rail line has been drawn and looked at: the look of sleepers, deck and piers is unseen.
- **P2** budgets per tier (PC, Deck, Switch) with plain messages; `maxGroundVerticesPerTile` 60k / 45k / 30k.
  **P3** flat-block merge measured and left OFF: 47 of 64,625 vertices on a cliff tile, 2,611 of 10,201 on a flat tile. Tile
  weight is the cliff relief grid, so the 30k target needs a look decision, not this merge. **P4** was already done.
- **E4** menu clean-up: only `Terrain Editor` and the four world-creation items remain at the top of `Stitch Punk/Terrain/`;
  everything else is under `Dev/`. Polish: friendly plant and weather names, plain words in the walked-on dropdown, Props
  title, Water button rows, template label fixes, per-source slot on bake sets.
- **Close:** `Vault/Reference/Terrain/DesignerGuide.md`, `Vault/Reference/Terrain/ArtContract.md` corrected, four `verify-*.md` checklists, Ground Plants
  and Terrain Look specs retired to Verification, World Look run closed to Completed, README and code notes updated.
  **Hand-off rehearsal:** a fresh agent given only the guide and the contract could NOT finish all five jobs and listed 18
  places it had to guess (weakest: sketching a world, then adding a flower). The guide and contract were then corrected from
  the code for every item that has a true answer; the rest went into the guide's "Not in the tool yet" list.

### Cost table, before and after (Editor play, 1920 x 1080 Game view; SetPass / vertices / triangles)

| Scene, tier, zoom | Before | After |
|---|---|---|
| GrassSandbox, PC, default | 77 / 460 k / 390 k | 78 / 460 k / 390 k |
| GrassSandbox, PC, far | 85 / 867 k / 1,355 k | 84 / 867 k / 1,355 k |
| GrassSandbox, Switch, far | 88 / 906 k / 1,063 k | 91 / 906 k / 1,063 k |
| RandomWorld, PC, default | 91 / 316 k / 342 k | 77 / 316 k / 342 k |
| RandomWorld, PC, far | 592 / 5,000 k / 4,489 k | 91 / 2,192 k / 2,000 k |
| RandomWorld, Switch, far | 595 / 4,777 k / 4,132 k | 95 / 2,213 k / 1,834 k |
| TerrainWorld, PC, far | not measured | 82 / 921 k |

Carpet alone: SetPass at far zoom 5 -> 2; cards and triangles unchanged on foot (16,655 close, 186,689 far).
Caravan: close view 57,026 cards (was thinned), full zoom-out 188,127 against 186,689 on foot.
**Texture memory bound to `Painted/*` materials went UP: 456 MB -> 562 MB in the Editor** (72 textures, was 66). Causes: twelve
ground arrays at 3.4 MB each on top of fills that other things still reference, and the packed relief texture (21 MB,
uncompressed 2048 x 1024) added while the three old relief maps are still referenced by the cliff material (its hidden
properties and `_RockReliefEnabled` still key off them). Samplers went down (ground 5 -> 1, cliff relief 3 -> 1); memory did
not. Debt: retire the three old relief maps (about 27 MB), then compress the packed relief if the look holds.

### Decisions taken in place of an owner call (all sittings)

1. Art contract: slot sizes, folders and import rules; fills at 1024; `NoiseSources/` and `DecalPictures/` folder names.
2. Ground arrays use normal compression (DXT1, as the fills did), not "high quality".
3. Materials whose textures matched no palette got their own custom bake set.
4. Palette tints were reset to white before the colour control went live.
5. K3 (noise packing) dropped, K4 (tufts in the plant atlas) parked.
6. Plant far-view presence: wheat 0.25, others 0.12 (GP-Q2); Switch tier sets the budget (GP-Q4); no single-draw phase (GP-Q3:
   the carpet is 1 to 2 SetPass).
7. GP-D9: the reference distance is the current mode's own close-camera distance, floored at 40 m.
8. `Palette_Forest` and `Palette_Grassland` grow the meadow grass on their grass layer.
9. Flowers and tall grass live on a new `Palette_Meadow`; no shipped palette grows them.
10. A look edit changes every world that wears the palette (TL-Q3); guide is markdown (TL-Q5); bands decide ground, plants and
    plateaus only (TL-Q6).
11. Biome test world: no automatic rebuild on edit (40 s to 2 min); it replaces the open scene with `_BiomeTest`.
12. Rail is a mode of the Roads tab; rail has its own mask PNG; a road beats rail at a level crossing.
13. Canvas reroll keeps seam points fixed (C5-a).
14. Far view: RandomWorld and TerrainWorld tiles are streamed, their legacy decals bake through the gameplay subscene.
15. The flat-block mesh merge stays off.
16. Rail started before its phase; canvas, rail and clean-up ran while biome work was still open (no shared files).

### Only the owner's eyes or hands can close (full lists: `Verification/verify-terrain-workbench.md`)

- The caravan close view's plant density and the far look under the one scaling rule (wheat 2.0x, grass 2.9x).
- A trample trail 100 m back in the far view (two masks).
- The Look tab by hand: swap a ground texture, `Blow`, create a plant from sprites, pick a weather preset, `Use in this world`.
- The band editor by hand (dragging handles) and whether the test-world wait is acceptable.
- The canvas gestures: paint, select, reroll, double-click.
- A drawn rail line: sleepers, viaduct deck and piers, a level crossing.
- The far view of RandomWorld and TerrainWorld after streaming: popping at the ring edge while driving.
- Placeholder plant art (tall grass, flowers with white heads) and every template's readability.
- `Assets/EdgesTest2.png` (the fringe strip) is tagged as colour but holds data: retag or leave.
- Whether the 30k ground vertex target should be met by thinning the cliff relief grid (a look trade).
- The real hand-off test: a person, not an agent, doing the guide's jobs.

### Not built in this run (each stays in its own spec)

B2 ground edge tiles; B3 biome gaps (far view of a border tile, cliff tint in hand mode, seam colour step, third biome in a
tile, ink and fringe paths ignoring Special 1); B4 farmland toward `Farm.png`; E2 floating-tree drape (FP-L); P1 cover grid
baked into the tile subscene (a player build still loads every tile's authoring data through the carpet); P5 tile load hitch
and wall-tile build time; P6 generator rebuild time; R2 hamlet and fence proof; canvas reroll of roads, rivers and features;
streaming for BiomeWorld and GrassSandbox; the Look tab has no control for the drawn cliff face, the strategic layer bake or
the tile index refresh; `Apply to biome`.

### Traps from this sitting

- A blind-built fixture can be wrong in its own scan (the 6 m "mismatch" was the test stepping the index buffer by 6): read the
  test before blaming the mesher, and run every existing fixture with a new flag both on and off.
- With per-tile palettes a palette layer with no plant grows nothing: check every palette a world wears before switching a
  world to per-tile palettes (`WritePalettesIntoTileDataOfOpenWorldAndReport`). RandomWorld and TerrainWorld have NOT had that
  step run; they still fall back to the carpet's palette.
- `GrassWorldSetup.AddGrassAndWeatherToOpenWorldAndReport` re-points the carpet at `Palette_Farmland`; restore the scene's own
  palette afterwards (done for GrassSandbox).
- A peer session may hold untracked files on main (`Assets/Shaders/Spikes/`, `Assets/Textures/Units/Sdf/`): never sweep
  untracked `.meta` files into a commit without excluding them.
- First frames after a new ground variant render cyan in play captures; wait or warm first.

Resume: nothing is half-merged. Worktrees for merged leads are removed (`tw-g1` remains, one dirty entry, safe to delete by
hand). Next work, in value order: P1 (pre-build debt), B3 gaps, B2 edge tiles, a drawn rail check, retire the old relief maps.

## Entry 7 (2026-12-05): owner correction after the closing report

Owner: "Grasslands are good for grass, not forests." Decision 8 of entry 6 is half reversed: `Palette_Grassland` keeps the meadow
grass on its grass layer; `Palette_Forest` grows NO grass (its grass layer's plant was removed; plant ids rewritten on the
materials). Where it shows today: BiomeWorld (per-tile palettes written). RandomWorld and TerrainWorld still fall back to the
carpet's single palette (Farmland), so their forest tiles keep growing grass until
`GrassWorldSetup.WritePalettesIntoTileDataOfOpenWorldAndReport()` is run in each: do that next sitting and capture a forest
tile before and after. Not captured this time (another session's scene is open in the Editor).

## Entry 8 (2026-12-05): third sitting, in progress

**Entry 7's next step was wrong and was NOT run.** It said to run `WritePalettesIntoTileDataOfOpenWorldAndReport()` in RandomWorld
and TerrainWorld so their forest tiles stop growing grass. Read from the tile scenes on disk:
- RandomWorld: all 25 tiles wear `TP_EdgeMock`, which has no plant on any layer. Writing per-tile palettes there would remove ALL
  grass from the world (entry 6's own trap). No tile wears `Palette_Forest`.
- TerrainWorld (`Assets/Terrain/TestWorld`): all 49 tiles have no palette, so the step would skip every tile.
- `Palette_Forest` is worn only by three BiomeWorld tiles (`Tile_-1_-1`, `Tile_0_-1`, `Tile_0_1`) and by `Biome_Forest`, where
  entry 7's change already applies. Any world generated with biomes from now on gets it too.
- In both older worlds the carpet's palette is `Palette_Farmland`, whose forest LAYER has no plant: forest ground there grows
  nothing already. Decided in place of an owner call: both worlds keep falling back to the carpet's palette (no visible change).

**Third sitting, merged and verified in Unity (all pushed):**
- **P1 cover grid in the tile subscene** (`tw-p1b`): `TerrainTileGrassCover` baked beside the height field; carpet prefers it. Fault found in
  play and fixed: the baker took `TerrainTile.palette`, so RandomWorld (TP_EdgeMock, no plants) grew nothing; it now takes only
  `TerrainTileData.palette`. `GrassCoverBakedMigration.MigrateOpenWorldAndReport()` run in all four worlds; cards before = after:
  BiomeWorld 18,318; RandomWorld 14,113 close / 114,295 far; TerrainWorld 10,955; GrassSandbox 11,713. Captures `81_cover_in_subscene/`.
- **Relief maps retired** (`tw-k2b`): three old properties gone from `PaintedCliffFace`, stale refs removed from `M_CliffFace_Rock`
  by the cleaner; Edges2 pair `80_relief_retire_Edges2/` differs less than two "before" frames do. Memory not re-measured;
  compressing the packed relief not tried.
- **Biome gaps B3** (`tw-b3`, `tw-b3b`, `tw-b3c`): two-channel mask (third biome), far-view chunk mask, and the border now draws the
  neighbour palette's REAL ground array (`_GroundLayersOther`, `_GroundLayersOtherSecond`); the colour-ratio tint is deleted. Seen in
  BiomeWorld `82_biome_gaps/*_realborder.png`: grassland and forest continue across the seam to the lobed line. Still open: plants
  inside a border use the tile's palette; the camp tile (0,0) is a hand-painted stamp and still meets its neighbours on a straight
  line; ink/fringe paths; far view of a border not judged (BiomeWorld keeps all tiles loaded, so the stand-in never shows).
- **Canvas reroll re-runs the tile** (`tw-c2`): water, roads + grass cover, props, decals after the generate. Measured 6.8 s for
  BiomeWorld tile (1,1). Roads/rivers are re-baked over new heights, not re-traced; decals placed 0 (unchecked); gestures untried.
- **FP-L drape** (`tw-e2`): merged, compiles, 26 fixtures green. FP-L-7 Editor pass NOT done; nothing seen on screen.
- **Rail:** a drawn line showed the project had no `TerrainRailProfile` asset, so a new rail had no profile, ribbon or sleepers.
  `TerrainRailProfileAssets.LoadOrCreateDefault()` now makes `RailProfile_Standard` (dirt-track ribbon style). A proof line was laid
  and baked in BiomeWorld (unsaved scene); captures written to `84_rail_line/` but NOT YET LOOKED AT. Sleepers share the bed material.
- **Hand-off rehearsal re-run:** all five jobs now "finish with guesses"; 15 guide defects listed in the session, NOT yet fixed in the guide.

**Stopped on the usage limit. Resume:** look at `84_rail_line/`; BiomeWorld tiles (-1..1, -1..0) are open with an unsaved proof rail
(discard or keep after judging); branch `spec/tw-b4` (farmland parcels) may be finished by its lead: gate it; then FP-L-7, R2,
B2 edge tiles, guide fixes, P5/P6, memory table, closing report.

## Entry 9 (2026-12-06): third sitting, second half. Rail seen, farmland parcels, hamlet proof, builders grow grass

**Merged, compiled, fixtures green (93 + 25 + 26), pushed:**
- **Rail, drawn and looked at** (`84_rail_line/`): bed carved, sleepers and two rail strips read as track (all in the dirt-track
  material: placeholder). Faults found by looking, fixed: scatter and grass cover now stay off the rail bed
  (`TerrainTileSampler` reads the rail mask; trees placed BEFORE a rail stay until `Regenerate`), and a road now carves after a
  rail at equal priority so a crossing has one height. NOT re-checked on screen after the fix: the level crossing (the first
  bake recorded 0 crossings and tore the road ribbon; cause of the 0 not found) and a viaduct (needs a valley deeper than
  `viaductWhenDropExceedsMetres` = 4 m under the smoothed deck; the proof route had none).
- **Farmland B4** (`tw-b4`, `85_farmland/`): `TerrainFieldPattern` is now irregular warped parcels, each with its own row direction
  and tone; wheat rows and tone ride in the cover grid's area byte (`GrassParcelCode`, bit 7 = parcel); walls follow parcel edges
  (a third stone wall, a third "hedge" hook, a third bare). Seen: turned strips of gold and green over the hills, wheat in the
  game camera, walls on edges. Against `Farm.png`, still off: parcels are long 84 m bands, not small fields; tone variety inside
  the gold is faint; no hedges; strip edges are saw-toothed (needs B2 edge tiles); the wheat ground fill still has drawn rows that
  cannot turn (swap `palette.special1` fill for a rowless soil); fields run up mountains.
- **R2 hamlet and fence proof** (`86_hamlet_fence/`): a `Hamlet` recipe (existing Along-path type, a placeholder house prefab) placed
  7 houses along a path and `WoodenFence` placed 57 pieces, all on the ground by data, no new code. Gaps: no levelled pad under
  a building; scatter already standing under a placement is not cleared.
- **World builds set up grass:** "Test this biome", Create Random World and BiomeWorld now end with per-tile palettes, the cover
  bake and the subscene migration (before, a biome test world grew nothing). BiomeWorld rebuilt through it in 121 s
  (`87_biomeworld_rebuilt/`), 15,285 cards close, 119,354 far. `Create Test World` and the world canvas `Generate` do NOT (unchecked).
- **Designer guide:** the 15 rehearsal defects answered from the code. Rehearsal not run a third time.

**Decided in place of an owner call:** baked cover uses only `TerrainTileData.palette`; RandomWorld and TerrainWorld keep the
carpet's palette; road beats rail in carve order; rail scatter block is at scatter time only (as roads); farmland wall mix by
thirds; BiomeWorld now includes `Biome_MeadowTest` (the builder loads every biome asset).

**Seen and still wrong / open, in value order:**
1. Plants at a biome border follow the TILE's palette: wheat stops on a straight tile edge although the ground now crosses it.
   Needs a per-cell palette choice in the cover grid / carpet.
2. Level crossing and viaduct unseen after the fix; rail strips need their own material.
3. Farmland look items above; B2 ground edge tiles not started.
4. FP-L-7 Editor pass (drape, Live/Baked, Edit points) not done: merged code is unseen.
5. Build log: `BC7 ... not valid with texture type 'Default'` once per generated tile (`TerrainSplatCodec.StampSignedDistanceFieldImportSettings`);
   no `TerrainDecalSet` asset exists, so generated worlds and rerolls place no decals.
6. The player draws as a white silhouette and a magenta bar shows top-left in every terrain world capture (not terrain; unchased).
7. Texture memory not re-measured after the relief retirement; packed relief compression untried; P5/P6 unmeasured.
8. Captures need Unity focused; the desktop refused focus all of this half (renders still worked, `delayCall` may not).
**Harness trap:** an asset passed from `execute_code` into a world build is unloaded mid-build unless pinned
(`Selection.activeObject` + `HideFlags.DontUnloadUnusedAsset`); the build then sees a dead biome and paints all dirt.

**Entry 9 addendum (same day, later):**
- **Level crossing seen clean** after the carve-order fix (`84_rail_line/rail_level_crossing_after_fix.png`): 1 crossing recorded, one
  height, road ribbon whole. **River crossing baked as an earth dam** (`rail_river_crossing.png`); fixed in code: an over-water run
  is now a viaduct span with a 6 m dry pad, carve and paint skipped inside it (3 fixtures green). NOT yet re-baked and looked at; the
  deck still follows the channel pit (unsmoothed across the span). A rail meeting a plateau wall is carved straight through
  (no ramp, no refusal): open.
- **FP-L-7 by data** (BiomeWorld, forest on a 28 degree slope): 11 instances, worst 0.000 m off the ground; moved 20.9 m and turned
  30 degrees, live plan kept its 36 points, re-bake gave 12 instances, none within 8 m of the old centre. A scripted feature that
  never went Live bakes nothing on its first `BakeFeature` (the tool starts features Live). Edit points, the card at 177 pt and the
  bake triggers (deselect, Play, save) were NOT exercised.
- **Plants per biome slot** (`tw-b3d`): the cover layer byte carries a 2-bit biome slot, each tile carries three palettes, the carpet
  picks the plant row per cell. Fixtures green; a cell 5 m inside a Meadow tile next to Farmland reads `biomeSlot 1` in play. By look
  the far view is unchanged: the farmland still ends on a straight tile edge, because a raised band plateau (Meadow's band outcome)
  is cut at the tile line and the wheat needs Special 1 ground that the neighbour tile does not have. Next: band plateaus and the
  ground mask at a biome border are decided per TILE centre somewhere; find it.
- **No change in the older worlds:** GrassSandbox 11,713 cards at the same camera pose as before. RandomWorld read 11,455 close
  / 110,675 far against 14,113 / 114,295, but its camera started at another zoom (35 chunks, not 45), so that pair is not
  comparable; re-measure at a fixed pose before trusting either.
- The machine ran short of memory (1.9 GB free of 32; Unity 6.5 GB, Rider 5.7 GB): a 2-minute build took 13, background waits were killed.

## Entry 10 (2026-12-06): fourth sitting, in progress

Briefs for this sitting: `Archive/Specs/TerrainWorkbench_Sitting4_Briefs.md`. A peer session (SDF unit sheets, its own worktree) shared
the Editor in three slots; every slot was handed back clean.

**Merged, compiled in the Editor, fixtures green (77 + 90 + 62), pushed. Seen on screen only where a capture is named.**
- **Cliff textures compressed** (`90_cliff_texture_compression/`): `CliffFormation_Drawn` 85.3 -> 21.3 MB, `CliffTransition_Drawn`
  42.7 -> 10.7 MB, `BakeSet_RockRelief` 21.3 -> 5.3 MB (RGBA32 -> BC7; 149 -> 37 MB). The CliffFormation and CapEdge slots are now
  `compressed` in `TerrainArtSlots`; the packed relief's importer was set by hand (its stamp is first-creation only). Edges2 pair:
  whole frame mean 0.012 of 255 against a 0.011 noise floor between two "before" frames; inside the wall crop 2.2% of pixels
  differ against 1.0% for the floor, mean 0.11 against 0.09. By eye the crop pair is the same.
  The whole-project number is not comparable with entry 6's 562 MB (that count's method is not recorded): counted over every
  `Painted/*` material in `Assets/` it was 669 MB across 269 textures before this change, most of it one 12.5 MB far-view
  colour texture per super-chunk per world.
- **Rail finish** (`tw-rail3` + one worker): viaduct deck is linear between the two pad heights; a rail that runs into a plateau
  wall is refused in plain words on the Rail card and the carve stops at the wall; the rail mesh is three submeshes (bed,
  sleepers, strips) drawn with `RailProfile_Standard`'s own `M_RailSteel` / `M_RailTimber` (flat tints through `Painted/Ribbon`).
- **Small debts** (`tw-rail3`): `TerrainDecalSetAssets.LoadOrCreateDefault()` used by generate and the test-world scatter;
  `TerrainTestWorldBuilder.AddGrassToOpenWorldAndReport()` ends `Create Test World` and the canvas `Generate`.
  The `BC7 ... not valid with texture type 'Default'` log line is NOT fixed (the lead would not guess without the Editor).
- **Biome border** (`tw-border`): Special 1 ground (wheat) is now borrowed from the second neighbouring biome too
  (`PaletteLendingSpecial1`). The lead read the generator and found NO per-tile cut: band plateaus are planned in world space,
  the ground mask asks `BiomeAt` per texel, the cover bake takes the biome slot per cell. So entry 9's guess (a plateau cut at
  the tile line) is not supported by the code; the straight farmland edge in `87_biomeworld_rebuilt/` is still unexplained.
  Suspect: biome cells are 100 m on the tile grid and the warp is only 18 m. Needs a data probe in BiomeWorld.
- **Edge tiles B2** (`tw-b2` + two workers). Truth pass: none of the 2026-11-25 spec's pinned names exist; the shipped path reads
  16-case corners from the splat SDF. Built on that path, not replaced:
  pair overrides (up to three, `TerrainEdgePairTable` on the scene's `TerrainLightingBridge`, upper layer over the dominant lower
  layer of the cell); `TerrainEdgeCornerCleanup` (islands, holes, buffer between forbidden pairs) applied to the GENERATED base
  mask on 2 m cells when `TerrainGenerationProfile.edgeCleanupTable` is set (null = today's output; the outer ring of cells is
  never changed so both sides of a seam agree); a `Snap to 2 m edge cells` toggle on the Paint tab; an `Edge pairs` row on the
  Look tab (row 8) with `Create pair table`, three pair slots limited to the six valid pairs, `Save template`.
  Edges2 with no table assigned: unchanged (`91_edge_pair_overrides/`, mean 0.004 of 255).

**Decided in place of an owner call:**
- BC7 for the three cliff textures (look held on the cliff standard).
- A rail meeting a cliff is refused, not ramped; a `TerrainRamp` crossing is flagged too.
- Edge pairs are keyed by ground layer and capped at three; the 2026-11-25 spec's corner texture, vote, packer and seam write
  are NOT built (they would duplicate the working path). `handEdgeCornerIds` and the live case preview are not built; the snap
  toggle rounds to world 2 m cells, and the shader's lattice is warped by about 1.2 m, so it is not corner-exact.
- Generation cleanup is opt-in per profile, so no existing world changes until it is regenerated with a table.

**Owner idea recorded, not in this run:** `Raw/TenByTenWorld_ZoomTest_2026-12-06.md` (10 x 10 world, ocean on three sides, horizon
behind, never see the edge, cost falling with distance).

**Not yet proven this sitting (the Editor queue):** new fixtures watched failing; Look tab row 8 and Paint tab captures; rail on
screen (materials, deck over water, cliff refusal); a pair override visibly changing an edge; decals on a canvas reroll; the
border data probe; FP-L-7 by hand; P5 / P6 measures; third hand-off rehearsal.

## Entry 11 (2026-12-06): fourth sitting, second half. Borders found and fixed, edge pairs usable, rail seen. CLOSING REPORT (replaces entry 6's)

Entry 10 listed what merged in the first half. Everything below was seen in the Editor; every capture is named.

### Found by looking, then fixed
- **Why biome borders ended on straight tile lines** (`93_biome_border_probe/`). Not generation: the base masks follow the lobed
  border across seams (each tile's border mask agrees 99.8% with `BiomeAt`), and band plateaus are world-space. The ground
  shader repainted every layer with the TILE's own plant tone, on top of the neighbour biome's ground inside the lobes. A tile
  with no plants (Forest) drew its lobes; every tile with plants drew none. Fixed in `PaintedGround` + `TerrainBiomeBorderBaker`
  (neighbour plant ids per border slot). Seen: forest rises into the meadow tile and meadow dips into the forest tile on one
  lobed line (`seam_before_left_after_right.png`, `world_before_left_after_right.png`); a fresh build draws it with no manual
  re-bake (`95_biomeworld_rebuilt_sitting4/`). Entry 9's "plateau cut at the tile line" was wrong.
  Left: a tile shows two neighbour biomes (a third borrows the first one's ground); faint straight tone steps between two
  green biomes; far view in play not captured (the far-view bake was re-run, 4 chunks).
- **The edge pair template was not what the shader reads** (`91_edge_pair_overrides/`, `92_edge_pairs_ui/`). The first writer copied a
  16-case picture; the shader reads an 8 x 4 data atlas. Now: `Save template` writes a drawn sheet generated in code (bakes
  as-is) plus a labelled guide; dropping a drawn sheet in a pair slot bakes the data atlas in the Editor
  (`TerrainEdgePairAtlasBaker`). Seen: the baked placeholder turns the stone-over-grass edge into straight chamfers while other
  edges keep their art. Look tab row captured empty and filled; Paint tab toggle captured.
- **Rail** (`94_rail_finish/after_sheet.png`). First look: steel strips invisible, sleepers in bed brown, an earth bed floating
  across the pond, the pond's bank reported as "a cliff 0 m high". Now: pale steel on dark timber (flat unlit materials, boxed
  strips), no bed inside a viaduct span, deck straight bank to bank, banks under 0.5 m and walls inside a span are not
  cliffs, the plateau wall is refused in plain words ("runs into a cliff 2.4 m high at 106 m") and the track stops at it.
- **An import fight I caused.** With the cliff slots marked compressed, the tile builder's `EnsureLinearMaskImport` still
  demanded Uncompressed and re-imported both 4096 px atlases on every tile: a 9-tile build went 121 s -> 520 s. Fixed
  (compression is the art slot's call): 268 s, then 256 s.

### Measured
- **Generator time (P6), BiomeWorld, 9 tiles, 256 s** (`TerrainBuildStageTimer`, now printed by every world build):
  creating tile scenes 57 s, grass and weather set-up 43 s + palettes 11 s, fast travel bake 27 s, cliff edges 25 s,
  per-tile generation 59 s in all (3 to 14 s a tile), water 10 s, props 5 s, nav 4 s. Yesterday's 121 s for the same world
  is not explained by imports (about 12 s); the stage rows are the place to start. Nothing was cut: measuring is done, the
  cut is not.
- **Cliff textures 149 -> 37 MB** (entry 10). The whole-project figure and the per-tier counter table were NOT re-measured
  this sitting; entry 6's table stands, with one known change in cost: a border tile now reads up to two more plant-id
  vectors (no texture taps added).
- **Fixtures:** 34 + 62 + 77 + 87 + 90 green across the sitting. Six of the new fixtures were watched failing with their fix
  reverted (lender, corner cleanup x2, base mask cleanup, atlas baker, deck heights); the wall-in-span fixture failed for real
  before its test value was corrected.
- **Hand-off rehearsal, third run:** six jobs, all "can finish with guesses", 13 guesses; all 13 answered in the guide from the
  code (four of the answers rest on partial reads: which generation profile to prefer, the press behaviour, the validator
  and guides, an untitled scene).

### Decisions taken in place of an owner call (this sitting; earlier ones in entry 6)
17. Cliff formation, cap edge and packed relief textures are BC7.
18. Edge tiles: build on the shipped SDF path; pair overrides keyed by ground layer, at most three, per scene (on the
    lighting bridge), not per palette. The 2026-11-25 corner texture, vote, packer and seam write are not built.
19. A drawn edge sheet: alpha is coverage, darker than the fill is ink, colour comes from the ground texture. Variant 2 is
    the mirrored sheet.
20. Generation clean-up is opt-in per profile (existing worlds unchanged).
21. A rail meeting a cliff is refused, not ramped; a wall under 0.5 m or inside a viaduct span is not a cliff.
22. Rail steel and timber are flat unlit colours (the ribbon shader cannot draw a thin opaque strip); they ignore night and grade.
23. The plant ground tone inside a border follows the neighbour biome by a hard pick at half coverage.
24. BiomeWorld was rebuilt three times (it is the test world); RandomWorld and TerrainWorld were not touched.

### Only the owner's eyes or hands can close (full list: `Verification/verify-terrain-workbench.md`, "Fourth sitting")
Biome borders in play and zoomed out; a three-biome corner; guide Job 9 by hand and real edge art; the Edge pairs card
layout; the snap toggle's worth; the rail's placeholder look and its unlit materials; the cliff look after compression;
everything in entry 6's list that needs a mouse (canvas gestures, band handles, Look tab jobs, FP-L Edit points); the real
hand-off test with a person.

### Not built or not done
Hand corner overrides and live case preview (ET-D11); pair table per palette; generation clean-up never seen on a world;
K3 dropped, K4 parked; P5 tile load hitch not re-measured; the generator's largest stages not cut; per-tier counter table
and whole-project texture memory not re-measured; the `BC7 ... not valid with texture type 'Default'` log line did not appear
in this sitting's builds (0 in the log) and was not chased; the player still draws as a white silhouette with a magenta bar
in terrain world captures (not terrain; unchased); the far view of a border in play.

### Owner idea recorded for after this run
`Raw/TenByTenWorld_ZoomTest_2026-12-06.md`: a 10 x 10 world, ocean on three sides, horizon behind, never see the edge, cost
falling with distance. Needs its own spec.

Resume: nothing is half-merged; main is pushed. Merged worker worktrees can be removed (`git worktree list`). Next in value
order: cut "creating tile scenes" and the grass set-up in the world build; the far view of a border in play; ET-D11 if the
owner wants hand-placed edge corners; then the 10 x 10 spec.

**Entry 11 addendum (same day): the far view of a border, in play** (`95_biomeworld_rebuilt_sitting4/far_view_in_play.png`, BiomeWorld,
strategic zoom at mix 1). The forest now meets the meadow on an irregular line, not the straight tile edge of
`87_biomeworld_rebuilt/far_view_plants_follow_border.png`. NOT fixed: the farmland's gold still ends on two straight lines (its
right and bottom tile edges). The ground under it does cross the seam (brown field strips continue into the meadow tile in
`world_top_down_fresh_build.png`), so what stops at the tile edge is the wheat itself: either the wheat cards in a neighbour
tile's farmland lobe (cover cell on Special 1 with the farmland biome slot) or the far-view gold tone. Next probe: count
wheat cards per cell on both sides of the (-1,1)/(-1,0) seam in play, then read the far-view chunk material's new
`_OtherGroundLayerPlantIdSpecial`. Also in that frame: the player and the camp still draw white specks and a magenta dot.
While the peer session held the Editor it replayed this session's last `execute_code` by mistake during play; the build
aborted at once and BiomeWorld's files were checked intact (no tracked change).
