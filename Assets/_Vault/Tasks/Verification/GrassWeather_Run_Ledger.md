# Grass Carpet + Weather Seam: Run Ledger

Spec: `GrassWeather_System.md`. Appended by the director after every phase and look round.

## 2026-12-02 Run start

- Director session `stitch-punk-9d`, trunk at `5c375f90`.
- Peers: `stitch-punk-90` (wrote the spec, idle, no conflict). It warned of a biome build session on `main`; none
  was listed by `ListAgents` at start. The Editor's play state and dirty scenes are checked before every reload.
- Trunk carries a peer's staged and unstaged files: every commit of this run is a pathspec commit.
- P0 spike files are throwaway and untracked in `Assets/_Spikes/GrassWeather/`; deleted at P0 exit.

## 2026-12-02 P0 Spikes: exit

Trunk `5c375f90`, no production code kept. One Sonnet `round-lead`, four Tier 2 agents. Spike folder deleted.
Sheet kept at `Logs/GrassWeather/P0_S3_sheet.png` (not tracked).

### S1 Root lighting. Default: (a) vertex stage at the root.
- Both throwaway shaders imported with `ShaderUtil.ShaderHasError = false` on this Editor (Forward+ keywords copied
  from the PaintedGround ForwardLit pass). That proves the default variant only: variants compile lazily.
- Known risk: the `_MAIN_LIGHT_SHADOWS_SCREEN` path in `PaintedLightingCore` samples the screen shadow texture
  without a LOD, which cannot run in a vertex stage. C4 must sample with an explicit LOD or strip that keyword.
- `_SHADOWS_SOFT*` are `multi_compile_fragment`, so a vertex-lit card gets a hard shadow value. Accepted: one
  light value per card is the look (GW-D3).
- Fallback if a variant fails in C4: (b) fragment with a `nointerpolation` root position.
- Cost is reasoned, not measured: 4 calls per card (about 10k to 34k a frame) against per-pixel under overdraw.

### S2 CPU ground source. Default: bake a cover grid; no runtime layer or area lookup exists today.
- Tile masks are GPU only (`TerrainSplatCodec.cs:90` sets `isReadable = false`).
- Height at runtime: `TerrainHeightSampler.TrySampleGroundHeight` (`Utils/Terrain/TerrainHeightSampler.cs:11`),
  Burst friendly, about 10 to 20 microseconds per 400 lookups (estimate).
- Layer and area exist in edit mode only (`Editor/Terrain/TerrainTileSampler.cs:25`, managed, PNG decode).
- **Decision (director, adds to the manifest):** P2 bakes a per-tile grass cover grid at 0.5 m, two bytes per cell
  (dominant palette layer, area id), about 80 KB a tile against the 1.5 MB cap. It is stored where an
  `[ExecuteAlways]` MonoBehaviour can read it in edit mode and at runtime, and copied to a `NativeArray` per
  loaded tile for the fill job. The P2 lead picks the host (`TerrainTileData` bytes or beside `groundHeights`).

### S3 Colour match (GW-Q1). Default taken: (b) flat patch tones, with the same tones tinting the ground.
- The capture was a weak test: the runner picked the Edges1 palette (`Fill_BlueGround`, white tint), not a green
  meadow, and option B's tones were derived from the tint, not authored.
- What it did show: in B a card over a same-tone ground patch cannot be seen at all (G2 by construction) and the
  patches run across cards and ground together (G3). In A a flat card over a textured fill reads lighter than the
  ground and shows as a rectangle of leaves.
- The reference is flat tone patches with no ground texture, so only B can reach it.
- Consequences for P2: tones live on `GrassCoverSettings` (GW-D10 already lists them); `PaintedGround` gains a
  grass-tone overlay driven by the same world-space patch noise, kept in one shared include so card and ground
  cannot drift. Real tones and thresholds are tuned at the P3 look gate against the reference.

### S4 Billboard match. Default: keep GW-D2 (view plane), add a lean dial.
- Units are yaw only (`VisualBillboardSystem.cs:31,45`); pitch comes from a separate `CameraWorldLean`.
  `PaintedTreeCard.shader` is yaw only too.
- GW-D2 is settled, so cards expand on camera right and camera up. `PaintedGrass` gets `_CardLean` (0 = world up,
  1 = camera up, default 1) so G9 can be judged both ways at the look gate without a shader change.

### Notes
- The spike runner had one compile error (`ShaderMessage` is in `UnityEditor`, not `UnityEditor.Rendering`); the
  director fixed the two-word slip directly rather than respawn.
- `devloop gate` cannot check `Assembly-CSharp-Editor` (exit 2, unknown assembly).
- The Editor had `BiomeWorld_Sub.unity` dirty during the spike. It was not saved, switched or closed.

Decisions on defaults: GW-Q1 = (b). GW-Q2, Q3, Q4 unchanged in the spec file, so they run on their defaults.
Next: P1 weather seam in a worktree through `/worktree-run`.

## 2026-12-02 P1 Weather seam: merged, exit capture NOT obtained

Branch `spec/grassweather-p1` at `60dcf79c`, fast-forwarded into `main` (owner approved a merge at every phase
exit). Sonnet `spec-lead`, offline gate only (the stage has 225 dirty tracked files, so no broker gate).

| Check | Result |
|---|---|
| Offline gate `game`, lint | exit 0, PASS (lead, in the worktree) |
| Unity script compile on trunk | clean (`scriptCompilationFailed = false`) |
| Shader import: Glass, Card, Decal, EdgeTuft, Fog, TreeCard, Water, Ground, Cliff, CliffFace, Strategic | no errors on any |
| `WeatherBlendSystemTests` (PlayMode) | **NOT RUN.** `BiomeWorld_Sub.unity` is open and dirty with someone else's work; a PlayMode run would prompt to save it |
| Exit capture (cloud shadow on ground, cliff, unit, water; tufts stepping) | **NOT OBTAINED.** Three scripted edit-mode renders of the open `BiomeWorld` drew only the active scene's own objects (one tree, three null-material quads); none of the tile scenes' renderers were drawn, through the main camera or the Scene view camera. Not shown to be a P1 regression: unrelated URP/Lit and Shader Graph renderers were missing too. Folded into P3, which captures in play mode in the sandbox |

Task state: W1, W2, W4, W5 done. **W3 partial:** cloud sun shadow added to Card, Decal, Fog, Water, Glass, and
light-direction projection added behind `_TerrainCloudHeight` (off while unset; nothing sets it yet). Not covered:
`PaintedStrategic` (including the core would redefine three of its globals) and the Cel includes
(`CelShadedCommon.hlsl`, `CelShadedLightingDebug.hlsl`: units; the edit was reverted because it pulls the core
into the Shader Graph include chain unchecked). So **clouds do not yet fall on units**, which the owner asked for.
Carried into P2 as task C8.

Names the later phases must use:
- Globals: `_StitchWind` (xy direction, z strength, w gustiness), `_StitchWindNoise` (x metres per cell 12,
  y scroll speed 3, z wind fps 3), `_StitchTrampleWindow` (stub), `_TerrainCloudHeight` (x plane height, y max shift).
- HLSL: `StitchSteppedTime(timeSeconds, framesPerSecond, cardRandom01)`, `StitchWindDirection()`,
  `StitchWindAt(worldXZ, steppedTime)`, `StitchTrampleAt(worldXZ)` (stub, zero),
  `StitchCloudSunMultiplier(positionWS, lightDirectionWS)`.
- Material: `_WindResponse`, `_WindFrameRate` (Card); `_WindBend`, `_WindFrameRate` (EdgeTuft, TreeCard).
- C#: `WeatherShaderBridge`, `TerrainGradeApplier.WeatherCloudScale`, `WeatherState`, `WeatherChangeRequest`,
  `WeatherBlend`, `WeatherLibrary`, `WeatherPresetType`, `WeatherPresetSO`, `WeatherLibrarySO`.

Found and noted:
- No scene holds a `WeatherShaderBridge` yet, so `_StitchWind` is zero everywhere and nothing sways. P2's sandbox
  builder places one; real scenes need one wherever the grade is applied (P6 checklist).
- `BiomeWorld` has no `TerrainGradeApplier`; its terrain globals are whatever was last pushed in the session.
- `StitchGlass.shader` included a path that does not exist; fixed in passing by the lead.
- PaintedCard keeps only a quarter-strength sine when no wind is set (verifier caveat): look at it in P3.
- The spec-lead's worktree is left in place (`agent-a468bda91ba2f8fa1`); removal goes through `worktree.py remove`.

Next: P2 carpet in a worktree, with the S2 cover grid, the S3 ground tone overlay and C8 added to its scope.

## 2026-12-02 P2a + P2b merged (P2 split into three leads; P2c running)

P2 was split because the P1 lead ran to 145k tokens on five tasks: P2a data/placement/cover grid and P2b shaders
in parallel worktrees, then P2c renderer + sandbox builder on top.

**P2b shaders** `84bb606d` (fast-forward). `Painted/Grass`, `StitchGrassTones.hlsl`, the ground tone overlay in
`PaintedGround`, and C8: clouds split into `StitchClouds.hlsl` and applied to the Cel unit includes and
`PaintedStrategic` (closes P1's partial W3).
- Unity: all 41 shaders under `Assets/Shaders` import with no errors; `Painted/Grass` found and supported.
  Default variants only. No look seen.
- Lighting is per card in the vertex stage; `#define GRASS_LIGHT_IN_VERTEX` at the top of ForwardLit flips it to
  the fragment fallback. `_MAIN_LIGHT_SHADOWS_SCREEN` is not declared.
- Tone globals (arrays of 2, index 0 grass, 1 wheat): `_StitchGrassToneDark`, `_StitchGrassToneBase`,
  `_StitchGrassToneLight`, `_StitchGrassTonePatch` (x patch metres, y dark threshold, z light threshold,
  w ground overlay strength). Strength 0 leaves the ground as it was.
- Open: the ground overlay skips wall-foot and rim handling; cloud pattern may shift on the strategic proxy.

**P2a data** `a52327e8` (rebased, fast-forward). Shape set + builder, `GrassCoverSettings`,
`TerrainPaletteLayer.grassCover`, `GrassCardPlacement` + `FillChunkJob`, platform budgets, placeholder sprites
with `CREDITS.md` (GW-Q4 default taken: committed).
- Cover grid host chosen by the lead: `byte[] TerrainTileData.grassCoverCells`, 200 x 200 cells of 0.5 m, two
  bytes a cell, null on every existing tile. Bake is `GrassCoverGridBaker.BakeTile(TerrainTile)`; no existing tile
  was baked, so **no existing world grows grass until its tiles are baked** (P6 checklist).
- Unity: script compile clean; `GrassCardPlacementTests` 3 of 3 pass (EditMode).
- Owed: none of the three tests has been proven able to fail by reverting; the budget test does not prove the
  thinning step (P2c tightens it). Burst compile of `FillChunkJob` not yet exercised.
- Budget defaults: cards per m² PC 8, Deck 5, Switch 3; fade-out 120, 90, 60 m.

Still blocked on the owner: `BiomeWorld_Sub.unity` is open and dirty with unknown work. Until the owner says save,
discard or leave, no PlayMode run and no scene switch. P2c's sandbox builder is therefore required to build its
scene additively and save only what it creates.

## 2026-12-02 P2 exit: carpet visible in the sandbox in play mode

P2c `39c00f8b` (renderer, chunk ring, sandbox builder, thinning test tightened), then two fix rounds on trunk
(one `round-lead`, one direct Sonnet `worker`) before the builder produced a usable scene.

| Check | Result |
|---|---|
| Unity compile | clean after each merge and fix |
| `GrassCardPlacementTests` (EditMode) | 3 of 3 pass (before the thinning tightening; rerun owed) |
| `WeatherBlendSystemTests` (PlayMode) | 3 of 3 pass (owner said discard the dirty `BiomeWorld_Sub`; it was reloaded) |
| Builder self-check | sprites 2, slices 2, array built, 9 tile scenes, 9 tiles findable, world authoring 1, no foreign scene dirty |
| Grass in play mode | **seen**: `Logs/GrassWeather/P3_first_look.png` |
| Grass in edit mode | not looked at yet |

Builder faults found by running it, all fixed:
1. Placeholder PNGs imported as Default textures, so the shape set had no sprites. The builder now sets Sprite import.
2. Nothing loaded the ground. The sandbox is now a stripped copy of `Scenes/TerrainWorld.unity` with its own
   `GrassSandbox_Sub.unity` and nine tile subscenes.
3. Tone globals were never pushed when no chunk could fill. Now pushed on enable and on every settings rebuild.
4. `TerrainTileCreator.ConvertToTileScene` (`TerrainTileCreator.cs:296-305`) makes its temporary scene active and
   closes it, so the SubScene object lands in whichever scene Unity falls back to. That put a tile in the host
   scene and is the likely reason `BiomeWorld` went dirty on the first run. The builder now moves the object into
   the sandbox and cleans foreign scenes. **Gotcha for `Gotchas.md` at P6.**
5. A new scene cannot be added additively while the only open scene is untitled: run the builder with a saved
   non-world scene open (`Scenes/SubScenes/DOTSTestScene.unity` works).

Not done, carried: wheat draws with the grass response (one draw per chunk; split per plant kind is P5). The
renderer is about 560 lines. Real worlds need `coverTileData` filled and tiles baked (P6 checklist).
Sandbox output (`Assets/Terrain/GrassSandbox/`, 27 MB, plus two scenes) is committed once, at P3 exit, because
every look round rebuilds it.

First look against the reference (director, one frame, default zoom):
- Works: tone patches run across cards and ground together; accents show at a plausible rate; props sink in.
- Biggest difference: **brown bare ground in bands** where cards stand on untinted ground (G1, G2 fail).
- Tones read lighter and yellower than the reference's mid greens.
- Units draw as flat white silhouettes. Cause unknown: must be checked against C8 (cloud multiplier in the Cel
  includes) before anything else.
- Magenta quads at the top are null-material objects from the template scene (also in `BiomeWorld`), not grass.

Next: P3 look round 1 (`round-lead`): capture tool with contact sheet, bare bands, tones, white units.

## 2026-12-02 P3 look round 1: FAIL (sheet `Logs/GrassWeather/P3_round1_sheet.png`)

Trunk, one Sonnet `round-lead`. Changes: ground tone weight now also follows the splat grass value
(`PaintedGround.shader`), new `GrassLookCapture.cs`, `TotalBuiltCardCount` on the renderer. 58,021 cards built.
The three per-view rubric verifiers were skipped this round to save tokens; the director's look decides anyway.

Dials: cardsPerSquareMetre 6 -> 8; cardWidthMetres 0.7 -> 0.5; cardHeightMetres 0.55 -> 0.4;
toneDark #3f7a1c -> #2f5e14; toneBase #5a9a22 -> #3d6e18; toneLight #7fb62e -> #4c7d1d.

| Row | Verdict | Evidence |
|---|---|---|
| G1 Carpet | FAIL | a brown band with sparse cards on it; it is most likely the road, so cards grow on the road |
| G2 Melt | PASS | inside a patch a card cannot be told from the ground at all |
| G3 Patches | PARTIAL | patches cross cards and ground together, but they are large round blobs; the reference is many low wide bands |
| G4 Silhouette | FAIL | silhouettes only exist on patch borders and there are few borders, so most of the meadow is a flat fill |
| G5 Accents | PARTIAL | present and sparse; only 15 percent lighter, not the reference's yellow-green |
| G6 Step | FAIL | six strip frames over two seconds are identical; nothing visibly moves |
| G7 Zoom | NOT JUDGED | near, default and far were captured from the same camera position (tool fault) |
| G8 Edges | FAIL | cards on the road band |
| G9 Units | NOT JUDGED | units are flat white silhouettes; feet sink about ankle deep, which looks right |

Biggest difference from the reference: **ours is a pale flat field with a few big blobs; the reference is a
saturated mid green broken everywhere by jagged rows.** Two causes: (1) the rendered colour is about twice as
bright and much less saturated than the authored tone (base authored 0.24, 0.43, 0.09 reads near 0.56, 0.73, 0.36
on screen), and darkening the authored tones barely helped, so the lift is in lighting or post, not the tones;
(2) patch shape: silhouettes only appear where a near patch's cards overlap a far patch, so the look needs many
low wide bands, not round 6 m blobs.

White units: not the cloud change (`StitchClouds.hlsl` returns 1 when unset; every use multiplies by at most 1).
MaleCitizen uses `2DPaintedShader.shadergraph`. Cause still unknown.

Next: round 2. Banded anisotropic patches, colour lift measured and corrected, wind made visible, cards off the
road, capture tool zoom fixed with a strip-difference number, white units traced.

## 2026-12-02 P3 look round 2: FAIL, large step forward (sheet `Logs/GrassWeather/P3_round2_sheet.png`)

Owner input during the round (2026-12-02): (1) white units "just look like that right now, please ignore":
G9 is judged on how deep units sink only; (2) **the brighter parts of the grass must be the tone of the game's
normal grass texture** (replaces matching the reference's greens); (3) grass disappeared on entering the caravan.

Causes found and fixed this round:
- **Colour lift:** the project is Linear and the renderer pushed sRGB tones through `SetGlobalVectorArray`
  unconverted. Now `.linear`. This was the "twice as bright, washed out" fault.
- **Tones:** `toneLight` is derived at build time from the mean of the palette grass fill (`Fill_Meadow.png`,
  sRGB 105, 129, 67); base and dark are the same hue at saturation x1.1, value x0.85 and x0.70.
- **Wind invisible:** strength was applied twice (in `StitchWindAt` and again in `PaintedGrass`). Fixed; 0.35
  strength now leans about 14 degrees. Sway tripled (lead's addition).
- **Caravan:** the chunk ring was a fixed 48 m ring centred on the camera position, so at the vehicle camera
  (about 57 m) and the follow camera's far zoom (70 m) it missed the screen. The ring now follows the view's
  ground footprint, nearest-first, capped at 400 chunks; a null `Camera.main` keeps the last good camera.
- **Roads:** the cover grid baker now reads the tile road mask and blocks water, ramps and wall clearance, dilated 0.5 m.
- **Capture tool:** zoom views are real now (posed by hand at 18, 40, 70 m); strip motion numbers added.

Dials: patchSizeMetres 6 -> 2.2 (now band depth; X stretch constant 3.0); darkThreshold 0.35 -> 0.38;
lightThreshold 0.65 -> 0.62; tones -> derived from the fill; `_AccentBrightness` 1.15 -> 1.0 with a new
`accentTone` (0.62, 0.78, 0.30); chunkRadius 6 -> removed, `maxRingChunkCount` 400 new.

| Row | Verdict | Evidence |
|---|---|---|
| G1 Carpet | FAIL | brown ground shows between cards in streaks across the meadow (3x crop and every strip frame) |
| G2 Melt | FAIL | same streaks; and cards in the wagon's cast shadow draw near black while the ground under them does not |
| G3 Patches | PASS | low wide bands cross cards and ground together; the far view reads like the reference |
| G4 Silhouette | PARTIAL | jagged rows everywhere now, but each card reads as a broad lobed leaf, not a spiky tuft; sprite may be upside down |
| G5 Accents | PASS | sparse yellow-green accents at about the reference's rate |
| G6 Step | PASS (number) | consecutive strip frames differ by 2.1 to 2.7 mean levels (was identical); the eye sees leaves shift |
| G7 Zoom | PARTIAL | coverage holds at 18, 40 and 70 m; popping and shimmer cannot be judged from stills |
| G8 Edges | NOT JUDGED | no road or rim clearly in frame this round |
| G9 Units | PASS | units sink to about the ankle |

Biggest difference from the reference now: **brown ground showing through the carpet**, which makes the meadow
read muddy where the reference is one clean family of greens.
Caravan fix is inferred from the 70 m frame showing full carpet; not checked from inside the caravan.

Next: round 3. Brown show-through root cause, card shadow matching the ground's, sprite orientation and tuft
shape, a frame that shows the road and the plateau rim.

## 2026-12-02 P3 look round 3: FAIL on the road only (sheet `Logs/GrassWeather/P3_round3_sheet.png`)

Owner input (2026-12-02): "the brown is the road, we will need to change how it works." Open question put to the
owner: what the road should become. Until answered the run follows rubric G8 (carpet ends cleanly at roads).

Fixed this round: the ground tone overlay read splat `.g` (Forest); grass is `.r` (`PaintedGround.shader:1266`).
Card lighting moved to the fragment fallback with a `nointerpolation` root so the card takes the ground's soft
shadow (`GRASS_LIGHT_IN_VERTEX` 1 -> 0, shadow sample lifted 0.05 m). Capture tool gained road edge, plateau rim,
wheat edge and vehicle (57 m) views.
Dials: overlay smoothstep (0.1, 0.4) -> (0.0, 0.15); cards grow where splat grass > 0 -> >= 0.15.

| Row | Verdict | Evidence |
|---|---|---|
| G1 Carpet | FAIL | brown road shows between cards in the default, near and strip frames |
| G2 Melt | PASS off the road | cards in the wagon's shadow now match the ground; FAIL on the road band |
| G3 Patches | PASS | second round running |
| G4 Silhouette | PARTIAL | rows everywhere; the placeholder sprite is a leaf fan, not a tuft (owner accepted placeholders) |
| G5 Accents | PASS | second round running |
| G6 Step | PASS (number) | strip differences 1.9 to 2.9 mean levels |
| G7 Zoom | PASS on coverage | 18, 40, 57 and 70 m all carpeted; popping not judgeable from stills |
| G8 Edges | SPLIT | plateau rim clean, nothing overhangs; wheat edge straight; **road: cards stand all over it** |
| G9 Units | PASS | ankle deep |

Suspicious: `grass cards built` is 23,065 in rounds 2 and 3 although the baker threshold changed. Either the count
is ring-limited or the new threshold and road mask remove nothing where the road is drawn.
Vehicle distance (57 m) shows full carpet: the caravan fault is fixed as far as a still at that distance shows.
Tuft shape verdict (verifier): sprite is not flipped; `grassleaf.png` is itself a leaf fan, and the card is not
square while the sprite is.

Biggest difference from the reference now: the road band. Next: round 4, cards off the road's real drawn
footprint, square cards.

## 2026-12-02 P3 look round 4: meadow PASS, road not visible (sheet `Logs/GrassWeather/P3_round4_sheet.png`)

Owner decisions this round (2026-12-02), replacing the earlier "clean cut" answer:
- **A road is dirt: a strip of the palette's dirt ground layer, with the same drawn edge the terrain makes between
  any two ground textures.** Not the soft brown ribbon.
- **Road width must be adjustable.**

Done: the sandbox no longer makes a `TerrainRoad`. `PaintDirtRoadAlongPolyline(tile, points, widthMetres)` paints
dirt into `paintOverlay` and re-composites (the wheat field's path); `RoadWidthMetresDefault = 4f`. The baker now
dilates every not-grass cell by 0.5 m. Grass cardHeightMetres 0.4 -> 0.5 (square, like the sprite).
Why cards stood on the old road: the visible road was a `Painted/Ribbon` decal mesh with a 2 m shoulder beyond
the 4 m mask, drawn outside the ground shader, so the mask never covered what was seen.

| Row | Verdict | Evidence |
|---|---|---|
| G1 Carpet | PASS | no bare or brown ground in default, near, far, vehicle, zoomed-in or the strip |
| G2 Melt | PASS | cards only read at band borders; shadowed cards match the ground |
| G3 Patches | PASS | third round running |
| G4 Silhouette | PASS for placeholders | jagged rows at every band border; shape is the leaf-fan placeholder |
| G5 Accents | PASS | third round running |
| G6 Step | PASS (number) | 1.8 to 2.5 mean levels between strip frames |
| G7 Zoom | PASS on coverage | 18, 40, 57, 70 m |
| G8 Edges | FAIL | **the dirt road cannot be seen at all** (brown fraction 0.0000): green bands run straight across it. Also the road-edge and plateau-rim views show smooth band edges, i.e. no cards there |
| G9 Units | PASS | ankle deep |

Two faults to find: (1) painted dirt is either not reaching the ground or the grass tone overlay paints over it;
(2) views posed far from the player show ground tone but no cards, so either the capture does not wait for the
chunk ring to refill or the ring does not follow the camera there.

Follow-up for the owner to schedule (not built in this run): **roads everywhere as dirt layer with drawn edges and
adjustable width.** Creation is `TerrainRoad` (`MonoBehaviours/Terrain/`), baking is `TerrainRoadBaker`,
`TerrainRoadRasterizer`, `TerrainRoadRibbonBaker`. Width is one value per road today
(`TerrainRoad.widthOverrideMetres`, else `TerrainRoadProfile.widthMetres`, default 4) and cannot vary along a
road. The road mask is also read by `TerrainNavBaker.cs:172-214` (`onRoad`), `TerrainSurfaceTileAssembly.cs:439`,
`TerrainFeatureBaker.cs:343` and `TerrainPaintBrush.cs:103`, so a rework must keep a mask for those.

Next: round 5, make the dirt road show with its drawn edge and no cards on it; capture waits for the ring.

## 2026-12-02 P3 look rounds 5 and 6: road still FAIL, cause narrowed to a misalignment

Round 5 (`round-lead`): the tone overlay read `_SplatMap` as coverage, but it holds signed distances (0.5 = border,
about 8 m range), so green tone reached 2.8 m past any grass edge and hid a 4 m road. Overlay weight is now the
grass layer's final blend weight (`layerWeights.y`). The dirt strip now draws. The capture tool hung (a pose flag
reset every tick). Fingerprint of the cover grid is now a full checksum.
Round 6 (two direct Sonnet workers): baker blocks cells whose painted layer is dirt (`blockedByPaintedLayer`),
sampler takes the base mask the way the compositor does; capture tool is a phase machine with hard timeouts,
ring-settle wait after every pose, strip gaps measured (0.33 to 0.35 s).

Round 6 sheet `Logs/GrassWeather/P3_round6_sheet.png`: meadow rows G1 to G7 and G9 hold as in round 4.
G8 road: FAIL. Brown dirt shows between cards across the road in the default, near, strip and road-edge frames
(road-edge brown fraction 0.0976).

Director's probe of the baked grid (tile 0,0, row-major z x 200 + x, 0.5 m cells, tile spans -50..50):
- the grid blocks a band at rows 82 to 106 across the tile, i.e. z about -9 to +3: where the builder's road centre
  line is (z about -6 at x = -28). Layer histogram: grass 30,947, wheat 3,584, blocked 5,469.
- `grass cards built` reads 23,065 in every round since round 2: consistent, because the road cells never held
  cards (they were dirt layer 0, which has no cover settings, before they were 255).
- In the strip crops there is a smooth card-free green band just beyond the brown, and leaves over the brown.
So the cards are missing from a band that sits a few metres away (in z) from the dirt the ground draws. Either the
drawn paint overlay is offset or flipped relative to world, or the renderer's world-to-cell mapping is.
The plateau rim is clean on both sides, which argues the renderer mapping is right there.

Next: round 7, find and fix the offset; add a top-down check view.

## 2026-12-02 P3 look gate: PASS (rounds 8 and 9, sheets `Logs/GrassWeather/P3_round8_sheet.png`, `P3_round9_sheet.png`)

Round 7 (`round-lead`) found no mapping fault by reading and added a top-down road view. That view showed the
dirt road drawn exactly where painted, with the terrain's drawn grass edge on both sides.
The director then read real card roots in play mode (`DescribeNearestCards`): 60 to 69 roots per metre straight
across the road centre. So the job was reading the wrong grid.

**Root cause of every "cards on the road" round:** `TerrainTileData.coordinate` is (0, 0) in all nine sandbox tile
assets, and `GrassCarpetRenderer` keyed its tiles by that field, so nine tiles collapsed onto one slot. Points in
tile (0,0) read some other tile's grid; points elsewhere found no slot. Fix: `ResolveTileCoordinate` (the field if
non-zero, else the `Tile_X_Y_Data` name, else the live tile's position). `DescribeCoverAt` now shows the job's
byte and the asset's byte for a point; they agree (255 on the road, 1 beside it, 9 slots).
**Gotcha for P6:** whatever creates tiles leaves `coordinate` at zero; the name parse is a patch, the field should
be written by tile creation.

| Row | Round 8 | Round 9 | Evidence |
|---|---|---|---|
| G1 Carpet | PASS | PASS | no bare ground on grass in any of the eleven views |
| G2 Melt | PASS | PASS | cards read only at tone borders and at the road, wheat and rim edges |
| G3 Patches | PASS | PASS | bands cross cards and ground together |
| G4 Silhouette | PASS | PASS | jagged rows; placeholder leaf-fan sprite, accepted by the owner until redrawn |
| G5 Accents | PASS | PASS | sparse yellow-green |
| G6 Step | PASS | PASS | strip differences 1.4 to 2.8 mean levels at 0.33 to 0.35 s gaps (round 8's numbers were inflated by the unit walking) |
| G7 Zoom | PASS on coverage | PASS on coverage | 18, 40, 57, 70 m. **Popping and shimmer cannot be judged from stills: owner check** |
| G8 Edges | PASS | PASS | dirt road clear of cards with a jagged carpet edge; plateau rim clear on top and foot; wheat edge straight |
| G9 Units | PASS | PASS | ankle deep (units draw white: owner said ignore) |

Differences from the reference that remain, by owner decision or scope: tones are the game's olive grass fill
tone, not the reference's saturated greens; card shape is the placeholder. The road is stepped in 2 m blocks
(edge-tile grid). Wheat cards use the grass response until P5.
Not checked: grass in edit mode (Scene view); the capture tool's top-down blocked-cell overlay (reads 0 rows).
`GrassCardPlacementTests` 3 of 3 pass after the thinning test was tightened. Revert-to-fail proof still owed.
Sandbox scene and assets committed at this exit (27 MB).

Next: P4 trample in a worktree (`spec-lead`).

## 2026-12-02 Owner-requested road fix + P4 trample merged (P4 exit NOT met yet)

**Roads (owner: "I can't stretch it; the one in the scene doesn't show up in road edit mode; I can't drag the
squares").** Trunk, one `round-lead`, commit `78248330`. Not tested by anyone: the owner tries the drag.
- Probable cause of "cannot drag" (read, not reproduced): `HandleDrag` in `Editor/Terrain/Roads/TerrainRoadTool.cs`
  returned silently when `TryGroundUnderMouse` found no loaded tile heightmap under the ray. Drag now falls back to
  a horizontal plane at the knot's height; re-bake on mouse-up; no bake mid-drag.
- Width handle squares at the selected knot, clamp 1 to 24 -> 1.5 to 12 m.
- `TerrainRoadProfile.surface` (`DirtLayer` default, `Ribbon` legacy): the road mask already composites as dirt
  ground, so dirt-layer mode just skips the ribbon decal. Existing profiles lose their ribbon on next bake unless
  set to `Ribbon`. Grass cover grid re-bakes for affected tiles after a road bake.
- The sandbox road is a real `TerrainRoad` (`Roads/SandboxRoad`, 13 knots, 4 m), so road edit mode sees it.
- Possible other drag-stealers if it still fails: `TerrainFeatureTool` with an area or path selected, the Terraces
  panel left enabled; tile subscenes must be open for the re-bake to run.

**P4 trample** `spec/grassweather-p4` rebased and fast-forwarded (`6eb7af67`), Sonnet `spec-lead`, offline gate.
- Unity compile clean; both field shaders import without errors.
- Baking error found on first play: duplicate `GrassTrampleStamp` on the player (`UnitAuthoring` and
  `PlayerControllerAuthoring` both added it). Fixed by a worker: exactly one baker adds it per object.
- Corpses do not "press once": a dead unit keeps its stamp where it lies (deviation from GW-Q3 default, recorded).
- Capture `Logs/GrassWeather/P4_p4_sheet.png`: the field works by the numbers: 7.4 to 7.5 steps a second,
  fast channel B 0.94 -> 0.39 at 1 s -> 0 at 2 s (grass springs back in about 1.5 s), slow channel A 0.94 -> 0.83
  at 8 s -> 0.61 at 20 s (wheat stays down), 1,608 stamps in one step for the horde.
- **But no trail can be seen in any frame**, grass or wheat. Either the shader does not respond to the field or a
  flattened card simply vanishes into same-tone ground. Exit capture not met.
- Real unit stamps in the window: 8 (the sandbox's 20 units are spread wider than the 64 m window, or not all baked).

Next: make the trail visible (prove the bend with a close crop; pressed cards need to read), then P5.

## 2026-12-02 Owner feedback rounds: road curves, grass at edges, plateaus, rounder roads; P5 code merged

Owner input (2026-12-02), in order:
1. Road dragging works after the fix. Wants vector-style curve controls ("drag the trajectories").
2. Grass should come closer to the edge line, at roads and at plateaus/cliffs. Grass does not grow on ramps.
3. After the next build: no grass on the ramp, none on the plateau, and grass showing through the rocky cliff edges.
4. "Let's make the roads rounder and less blocky."
5. Open question to the owner, unanswered: what "leap" meant in "explore other options like leap".

Built (all trunk, Sonnet leads/workers, offline gate; Editor checks by the director):
- `af3b773a` Road tool: mirrored tangent handles, Ctrl-drag to break, double-click corner/smooth, drag a segment to
  bend it, click the line to insert without changing shape. Roads were already `Spline`/`BezierKnot`. **No gesture
  has been tried by anyone but the owner.**
- Cover grid margins: road 0 (5-probe test, about 0.25 m precision), water 0.5 m, cliffs by rock footprint.
- `1682ae4e` Cliff rock footprint: cells within the rim cap width on top and lean + toe relief + foot skirt at the
  foot are blocked, plus 0.25 m. Re-baked tile (0,0): 1,462 cells blocked by rock, 2,736 on plateau tops, 156 on
  the ramp, card height max 2.97. The earlier 0.5 m step test left a band too thin to cover the rock (regression
  from the "closer to cliffs" change).
- **Plateau-top and ramp grass, root cause:** `TerrainTileData.coordinate` was (0,0) on all nine sandbox tiles.
  `TerrainTileHeightFieldBaker.cs:52` bakes the coordinate from that field, so every height field claimed tile
  (0,0) and `TerrainHeightSampler` read a flat neighbour: cards on the plateau were planted at -0.03 m inside the
  mesh. This is the same zero that made the renderer collapse nine cover grids in P3. Real worlds have correct
  coordinates (`BiomeWorld`, `RandomWorld` checked). The director patched the nine assets in place; in play the
  plateau top now reads `cardRootHeight 2.97`. **Why the builder leaves it zero is not found** (a worker found the
  normal `EnsureTileData` path does write it); the builder now reports `tileCoordinatesDistinct` and errors if it
  is not the tile count. The plateau-top "PASS" in P3 rounds 8 and 9 was a misread: those tops had tone bands but
  no cards.
- `f430f8e4` Rounder roads: the 2 m stair-steps came from `PaintedGround.shader:658-696` picking one of 16 edge
  tiles per 2 m cell. Roads are now left out of the ground SDF and drawn from their own `Tile_x_z_RoadSdf.png`
  (smooth iso-line, procedural tuft strip along it), `TerrainRoadProfile.edgeWobbleMetres` 0.2. The tuft strip is
  not the atlas edge art, so it will not match other drawn edges exactly: owner to judge.
- P5 code merged `0db6bebe`: one draw and material per plant kind, wheat shape set with a generated placeholder
  stalk, trample recovery times from the covers, `BeginWheat`, `BeginBudget`, overdraw keyword, `GrassWheatSetup`
  (would change `Palette_Farmland.asset` only; **not run**).

Seen by the director (`Logs/GrassWeather/P3_fix1_sheet.png`, after `RebakeAllRoads` and the cover re-bake):
road edge is a smooth curve with grass up to the line; top-down brown and blocked bands agree to 0.009 m; wheat
reads as tall golden stalks; plateau top shows cards and accents; no cards on the rock in the rim view. The ramp
was not in any frame. The owner's road is now about 16 m wide in the sandbox, which covers most of the default view.
Trample (`P4_p4b_*`): crop differences 0.5 to 2.3 mean levels on grass, 5.8 on wheat at 20 s; the horde crop shows
a darker lane of leaning cards at the grass edge, but the wide road covers most of the test area. Trail is
probably visible; not a clean exit capture.

Open: P4 exit capture on open meadow; P5 look round (wheat circle held 60 s) and budget numbers; P6 close.
Sandbox assets on disk include the owner's unsaved road state (masks baked from an unsaved scene).

## 2026-12-02 Tall wheat asset (owner: "wheat should be taller, 1.5 to 2 m"); session stopped on usage limit

- `GrassWheatSpriteGenerator.cs`: four generated vector wheat silhouettes, 64 x 192 (`Wheat_Stalks_A..D`), bolder
  second pass (first pass was 2 to 3 px stalks). Contact sheet `Logs/GrassWeather/wheat_sprites.png`.
- Shape set builder used `sprite.textureRect` (trimmed, differs per sprite); now `sprite.rect`.
- Wheat dials: cardsPerSquareMetre 8 -> 6; cardWidthMetres 0.5 -> 0.6; cardHeightMetres 1.1 -> 1.75 (x 0.85 to
  1.15 per card = 1.49 to 2.01 m); maxBendDegrees 35 -> 25.
- `GrassSandboxSceneBuilder.RefreshWheatAssetsAndReport()` updates wheat in place without a rebuild (the owner's
  hand-edited road survives). Run: 4 sprites, 4 slices, array built.
- Captures find their own all-grass / all-wheat rectangle from the cover grid.

`BeginWheat("p5")` sheet `Logs/GrassWeather/P5_p5_sheet.png`: the field reads as tall ragged golden wheat with
tone bands; the wheat edge is straight. Crop circle: slow channel A on the ring 0.87 at 6 s, 0.54 at 30 s, 0.18
at 60 s, so it fades faster than "flat for a minute and a half"; the ring is only faintly visible at 6 s and not
at 30 or 60 s. **H3 not met.** The "inside" motion number measured the untrampled centre of the ring, so "a
flattened card is still" is unproven.

Not done: clean P4 trample capture on open meadow (`BeginTrample` not rerun after the aim fix), wheat circle
readability and hold time, `BeginBudget`, `GrassWheatSetup` (not run), P6 close.

## 2026-12-02 P4 and P5 exit captures (after the hold-then-spring round, `716e189a`)

Changes: visual press = smoothstep(0, knee, stored) (`_PressKnee` wheat 0.3, grass 0.6); `_PressedHeightKeep` wheat
0.35 -> 0.15; wheat `_PressShade` 0.82 -> 0.7; pushed decay seconds = recoverySeconds / (1 - knee) (wheat 128.6,
grass 3.75); wind and sway scaled by 1 - visual press. Field target was already ARGBHalf.

| Check | Result | Evidence |
|---|---|---|
| Grass on the ramp | SEEN | `Logs/GrassWeather/P3_final1_ramp.png`: cards and accents on the ramp surface, none on the rock |
| Grass on the plateau top | SEEN | same frame: jagged bands on the top |
| Horde trail in grass (P4) | SEEN | `P4_p4c_hordeGrass_crop_2.0s.png`: a wide lane of short dark leaning cards beside standing grass; crop difference 5.1 to 5.5 mean levels |
| Single walker in grass (P4) | NUMBER ONLY | crop difference 2.1 to 2.6; not looked at |
| Crop circle in tall wheat (P5 H3) | SEEN at 30 s | `P5_p5b_disc_crop_30s.png`: a flattened disc of small dark lying cards inside 1.5 to 2 m standing wheat |
| Wheat hold time | SHORT | visual press 1.0 at 6, 30 and 60 s, 0 at 100 s. Stored value drains about 1.25x faster than configured (0.31 at 60 s against 0.53 expected), so wheat is flat for about 66 s, not 90. A worker is on the cause |
| "A flattened card is still" | NOT SHOWN | arc motion 14.2 against control 9.7 at 30 s; the arc rectangle includes standing wheat in front, so the number does not isolate flat cards |
| Real unit stamps | 9 in the window | the sandbox's 20 units are spread wider than 64 m, or not all present |
| Budget (H4) | NOT RESOLVED | `P5_p5_budget.txt`, Editor play mode, development machine, never a Switch result. Frame times 23 to 42 ms with p95 up to 67 ms; carpet on minus off: PC -10.5 ms, Deck -4.0 ms, Switch tier +1.9 ms. The noise is several times larger than the carpet's cost, so the 2 ms rule cannot be judged from this probe. No density change made. Cards at far zoom: PC 56,696, Deck 24,143, Switch 11,408 |

A single walker's lane in tall wheat is mostly hidden from the follow camera by the standing row in front (2 m
cards at a 26 degree pitch hide about 4 m of ground): expected, and the owner should know.
`GrassWheatSetup` still not run. Sandbox tile `coordinate` cause still not found (a second reader found the normal
path writes it; suggested hardening: `SaveAssetIfDirty` after `SetDirty` at `TerrainTileAssets.cs:214`).

Next: decay-rate fix, then P6 close.

## 2026-12-02 P6 close

Owner input late in the run (2026-12-02): soil under wheat should be brown ("more like a farmland"); wheat walked
over should not vanish but lie flat along the walker's direction (shrinking stays as an option for future cutting);
"doesn't need to be a perfect lean if that's more performant".

Built after the P4/P5 captures:
- **Wheat hold time fixed.** Cause: the ARGBHalf field rounded about 2^-12 off the stored value every step (a
  constant extra 0.0018 per second). Field is now ARGBFloat. Measured after: 0.92, 0.73, 0.50, 0.19 at 6, 30, 60,
  100 s (slope 0.0078 per second = 1/128.6). Wheat is visually flat to about 80 to 90 s.
  **Open for Switch:** filtering a 32-bit float target is not guaranteed there.
- **Brown soil under wheat.** `_StitchGrassGroundTone[2]` + `StitchGrassGroundToneAt`; `GrassCoverSettings`
  `groundToneMode` (PlantKindDefault / CardTones / OwnTone), `groundTone` soil brown (0.42, 0.29, 0.17). Wheat
  defaults to brown ground, grass keeps its own tones. Seen: `Logs/GrassWeather/P5_p5c_disc_crop_30s.png`.
- **Pressed wheat lies flat.** `_PressLieFlat`, `_PressLieSpreadDegrees` 18; `GrassCoverSettings.pressedMode`
  (PlantKindDefault / Shrink / LieFlat): wheat lies flat by default, grass keeps leaning. The stamp direction is
  the unit's movement (`GrassTrampleCollectSystem.cs:57-60`). Seen: `P5_lie1_disc_crop_30s.png`, full-length
  stalks lying in a swirl along the spiral, brown soil between.
- Wheat asset: generated sprites, 1.49 to 2.01 m cards (see the previous entry).

**Damage found and repaired:** the sandbox builder's early runs (17:45) rewrote seven tile data assets of the
template world, `Assets/Terrain/Tiles/Tile_*_Data.asset`, flat (bounds y 9.2 -> -0.03): `CreateTile` reuses a
tile at the same coordinate in any loaded scene, and the template copy's own tiles were loaded. All seven were
restored from git (`git checkout HEAD --`). Later builds did not touch them (root folder override + guard). Host
scenes carry no stray sandbox objects. If the owner had unsaved edits to those tiles before 17:45 they are lost.

Final gates: EditMode 1,356 of 1,356 passed; PlayMode 453 of 453 passed (one run each, at close).
Docs: `Tasks/Verification/verify-grass-weather.md`, `Memories/Code/Shaders.md`, `Contracts.md`, `Gotchas.md`,
`Plans/README.md`. Spec and this ledger retired to `Tasks/Verification/`.

Still open (also in the checklist): budget cost unresolved by the Editor probe; "a flattened card is still" not
isolated by a number; clouds on ground/cliff/unit/water never captured; weather preset change never exercised in
play; grass in the Scene view outside play never checked; popping and shimmer on zoom; `GrassWheatSetup` not run
and no real world has a cover grid or `WeatherShaderBridge`; corpses do not press once; sandbox tile `coordinate`
zero cause not found; revert-to-fail proof of the three fixtures never done; road tufts are generated, not atlas
art; a lying card at far zoom against chunk bounds not checked; the owner's "leap" question unanswered.
