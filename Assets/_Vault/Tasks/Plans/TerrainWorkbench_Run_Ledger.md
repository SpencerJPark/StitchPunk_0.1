# Terrain Workbench run: ledger

Append only. One entry per phase step or merged track: date, what was done, proof (captures, counters, fixtures), decisions
taken in place of an owner call, next step. After a context compaction, re-read `TerrainWorkbench_Run.md` sections 2 to 5 and
the last three entries here.

## Entry 0 (2026-12-05): spec written, run not started

Inputs gathered while writing the spec, so Phase 0 does not repeat them (re-verify before relying on any line):
- Carpet today: two plant kinds, one material and one card array each, up to 400 chunks x 2 `Graphics.RenderMesh` calls.
  Meadow array 24 x 24 x 2 slices, wheat array 64 x 192 x 4 slices. `maxRingChunkCount` 400 is on the renderer, not tiered.
- Trample: one 128 m mask at 512 texels since c88a9cec (interim; Ground Plants Phase 1 replaces it with two masks).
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
Track E), `MovableCliffs_System.md` (archive), `Memories/Code/Terrain.md` (ribbon roads are built).

**Baselines**, all in `Tasks/Captures/TerrainWorkbench_2026-12-05/`:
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
- Slot sizes, folders and import rules of the art contract (table in `Docs/Terrain/ArtContract.md` section 3), including ground
  fills at 1024 and one folder per slot under `Assets/Textures/Terrain/`.
- The channel packer for packed bake sets follows the Texture Packer's byte-exact source decode but is its own small baker
  (`TerrainBakeSetBaker`): the package's baker is keyed to its node graph request and cannot write arrays or atlases.
- Edge tufts, tree cards and decals keep today's compressed, bilinear import in the slot table, because A4 must not change the look.

Trap hit: the first `execute_code` of the session returned `success: false` with null data while the Editor was unfocused and
importing; the call had in fact run (the capture files appeared). Check the disk before re-sending a call that returns null.

Next: Phase 1, Track A (A1 contract doc written; A2, A3, A5 code in progress on trunk; then A4 migration).

## Entry 2 (2026-12-05): Phase 1 done, Track A (art contract) merged on trunk

**Built** (`Assets/_Scripts/Editor/Terrain/Art/`, commits a66c5865 and the A4 commit after it):
- A1 `Docs/Terrain/ArtContract.md`: the texture-kind rule, one sheet per slot, tool-owned data, what the checker says.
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

**Track G, Ground Plants phases 1 and 2** (lead `tw-g1`, merge 72f8a80d, verified 41e9131b)
- Phase 1: close trample mask 64 m / 256 texels and far mask 256 m / 256 texels, both stepped, cross-faded in `StitchTrampleAt`.
- Phase 2: `GroundPlantSet` (cap 16) with one atlas, rows carry `sliceStart`, slice counts and `uvScale`;
  `Assets/ScriptableObjects/Terrain/GroundPlantSet_Default.asset` built by `Stitch Punk/Terrain/Grass/Build Default Ground Plant
  Set` (4 covers, 12 slices of 64 x 192); covers point at it through `GrassCoverSettings.plantSet`.
- Proof: `GrassTrampleWindowTests` + `GroundPlantSetTests` 13 green; grass and trample shaders compile with no new messages;
  `30_trackG1/` close-view pairs (default, wheat edge, zoomed in) read as identical by the director; trample stats alive on both
  masks (fast press decays in 2 s, slow press holds: 0.69 at 4.5 s against 0.87 before, a different read-back window, not a look
  change). Not proven by capture: the 100 m trail in the far view (owner's eyes; the capture harness does not walk a line).

**Track K1, ground layer array + colour** (lead `tw-k1`, merge 79469ccb, verified a953057c)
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

**Track L1, Look tab phases 1 and 2** (lead `tw-l1`, merge c643750b, verified 412c1147)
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

**Ground Plants Phase 3** (lead `tw-g2`, verified 8c2ceedb): one carpet material; per-plant tables of length 16 indexed by plant
id (`_StitchPlantSize`, `_StitchPlantPress`, `_StitchPlantPressLie`, `_StitchPlantAtlas`, `_StitchPlantTone*`); one index range
and one `RenderMesh` per chunk. The ground still reads the legacy length-2 tone globals (until Phase 5).
Counted (`32_trackG2/counters.txt`, GrassSandbox, PC tier): carpet SetPass 1 at default zoom (was 1) and 2 at far zoom (was 5);
cards and triangles equal the Phase 0 baseline; wheat-edge and default pairs read as identical. A fixture written blind
(`FillChunk_TwoPlantsInOneChunk...`) failed in Unity: the test's split column fell outside the chunk it filled; test fixed.

**Ground Plants Phase 4 + GP-D9** (lead `tw-g3`, verified 7f31d948): `StitchPlantScale.hlsl` + C# mirror `GroundPlantScale`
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

**K2** (lead `tw-k2`, verified 2c99f6bd): `PaintedCliffFace` samples one packed relief texture (`_RockReliefPacked`) in place of
three; `TerrainPalette.ApplyToMaterial` no longer writes the five old layer textures and 158 ground materials were cleared of
them; the far-view builder and the recreation scenes read layer art from the palette. Edges2 after K1 + K2 is pixel-identical
to the pre-array look (mean 0.001 to 0.004 of 255): the K1 difference of 0.3 was the BC7 experiment, gone with DXT1.
Honest reading of K2: Edges2 uses the drawn-formation path, so the relief change is not visible there and no scene shows the
relief path alone; the saving is two samplers and one 2048 x 1024 texture.
**K3 dropped, K4 parked, decided in place of an owner call:** the tiling noises are three 512 textures (about 4 MB together)
on two or three samplers; packing them saves almost nothing and risks the ground look, which is the spec's rule for dropping a K
task. Edge tufts joining the plant atlas (K4) needs the tuft mesh to carry plant ids; parked behind Ground Plants Phase 5.

**E1** (lead `tw-e1`, verified 2c99f6bd): Decals, Props, Water, Generate, Nav and World on the shared skeleton (pane header with
one primary action, cards, flat lists on the list surface, segmented controls for modes, kit empty states); new
`TerrainUiLists.cs`. Captures `40_trackE1_760/` and `41_trackE1_380/`, read by the director: no clipped text at either width
(R01), one primary per tab (R12), lists flat (R09), empty states designed (R13). Defects kept for the polish pass: the World
map is wider than a 380 pt dock (scrolls sideways), Water's Create and Selected cards stack full-width buttons, the Props tab is
titled "Scatter". Window: Features rail icon made monochrome, footer keeps the full line in a tooltip.

**L2** (lead `tw-l2`, verified b2d85c5a): plants as rows of the world's plant set, `New plant` (name, grass-like or wheat-like,
drop sprites), plant detail (sprite strips that rebuild the atlas by themselves, size and density, tones, motion with `Blow`,
far view), a plant picker on every ground layer with a rebake status row, wind and weather presets with live preview and `Use
in this world`. 22 fixtures green. Captures `24_look_tab_L2/` (layer, plant, wind). Defects kept for the polish pass: two
plants named the same show twice with no way to tell them apart (sandbox and world covers share names), the walked-on dropdown
shows the raw enum name `PlantKindDefault`, preset rows show asset names (`Weather_Calm`), the wind row has an empty thumbnail.
Not yet looked at: `Blow` in the Scene view, creating a plant from sprites end to end (the designer-guide rehearsal does both).

**Rail R1, started ahead of its phase because it shares no files with Phases 3 and 4** (lead `tw-r1`, verified 93b01f1c):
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

**Uncommitted on main, saved to disk but NOT verified: `Assets/Scenes/RandomWorld.unity` and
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
