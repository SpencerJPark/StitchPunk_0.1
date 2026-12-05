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
