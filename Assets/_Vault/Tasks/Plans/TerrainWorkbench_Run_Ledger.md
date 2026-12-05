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
