# Grass Carpet + Weather Seam

Status: ✅ spec ready, not built. Written 2026-12-02 at commit `fcd9aac0`.
Run prompt: `Assets/_Vault/Spencer/Prompt_GrassWeather_Run.md`. Ledger (created by the run): `Verification/GrassWeather_Run_Ledger.md`.

## 0. Context

The owner wants a full grass carpet in the style of Dylearn's "3D Pixel Art Grass" demo, redrawn as rounder flat
vector art, with the wind and cloud parts built as a weather seam that wheat and later plants plug into.

**References. Open them before anything else and again at every look round.**

| What | Where |
|---|---|
| Target look | `Assets/_Vault/Tasks/References/GrassFeature/Screenshot 2026-12-02 163254.png` |
| His explanation | `Assets/_Vault/Tasks/References/GrassFeature/VideoTranscript.txt` |
| His source (outside the repo) | `C:\Users\spenc\Desktop\Dylearn-3D-Pixel-Art-Grass-Demo-main\` : `Shaders/Grass.gdshader`, `Shaders/clouds.gdshaderinc`, `Scripts/CharacterManager.gd` |

Licence: his code is MIT, his art is CC BY 4.0 (his Waterfowl logo is not licensed: never copy it). Ported shader
maths carries the MIT notice in a header comment. The two placeholder sprites carry the credit line
"Grass assets by Dylearn (CC BY 4.0)" in a `CREDITS.md` beside them.

**What takes from the reference, in one sentence:** the grass is the ground with a jagged silhouette. Every card is
one flat colour that matches the ground under its root and takes one light value from its root, so the carpet reads
as painted ground with a soft broken edge, never as separate objects.

### Owner calls (2026-12-02, settled, do not re-ask)

- Placeholders: his two sprites are fine until the owner draws rounder vector ones.
- Full carpet wherever the ground is grass. Switch is the budget.
- Hand-animated: wind steps at **3 fps**. 
- Card shapes come from a **texture array**, one slice per card, one fragment sample.
- Clouds fall on everything.
- Wheat is the same system standing on the wheat ground fill. Its trample trail recovers slowly so the player can
  make crop circles. A flattened card stops animating.
- Weather must be a seam other plants plug into.
- Hordes must bend grass. The method is ours to choose (GW-D5).

### Facts found while planning (verified in the tree, do not rediscover)

- **Cameras.** `Assets/Prefabs/SetUp/FollowCamera.prefab`: perspective, FOV 15, pitch about 26 degrees, world-space
  binding (no yaw), about 18 to 70 m from the target over the zoom range of `CameraZoomController`. 
  `FollowZoomedInCamera`: FOV 50, about 7 m, pitch about 15 degrees (sees far across the ground). `VehicleCamera`:
  FOV 15, about 57 m. `StrategicCamera` (in `RandomWorld.unity`, `BiomeWorld.unity`): FOV 20, about 900 m, drawn
  over a baked proxy. Cutscene cameras can yaw.
- **Visible ground is small.** At FOV 15 the follow camera sees roughly 400 m² at default zoom and roughly 1,400 m²
  at the far end (estimates from the prefab numbers, not measured). Vertex count is not the risk. Alpha-clip
  overdraw is.
- **Clouds already exist.** `Assets/Shaders/Terrain/Include/PaintedGroundCore.hlsl`: `StitchCloudSunMultiplier` and
  `StitchCloudAmbientMultiplier` (procedural value noise, globals `_TerrainCloudDapple`, `_TerrainCloudWind`), both
  applied inside `PaintedLightingCore`. `TerrainGradeApplier.cs` pushes those globals. Any shader that calls
  `PaintedLightingCore` already has cloud shadow. Shaders with their own `GetMainLight` call may not
  (`PaintedCard`, `PaintedDecal`, `PaintedWater`, `PaintedStrategic`, `PaintedFog`, `PaintedCliff`,
  `PaintedCliffFace`, `StitchGlass`, `Nodes/Lighting/CelShadedCommon.hlsl`): W3 inventories them.
- **Shared look dials** live in the same include: `_StitchShadowBandHardness`, `_StitchShadowSoftening`,
  `_TerrainAmbientColor`. Grass uses `PaintedLightingCore`, never his toon bands.
- **Only existing sway** is a private sine in `PaintedCard.shader` (`_SwayAmount`, `_SwaySpeed`). No wind global
  exists. `PaintedEdgeTuft.shader` and `PaintedTreeCard.shader` do not move.
- **Ink outlines read depth.** `PaintedEdgeTuft.shader` sits at `Queue = AlphaTest+51` so its cards stay out of the
  depth copy; otherwise the ink pass outlines every card. Grass needs the same queue.
- **Tiles.** `TerrainTileData`: 100 m tiles, heights at 1 m, surface offsets at 0.5 m, masks `baseMask`,
  `paintOverlay`, `surfaceOverlay`, `areaMask`, `compositeSdf`. Wheat is the palette's Special 1 slot
  (`TerrainPalette.special1`, ground keyword `_GROUND_SPECIAL1`), laid as straight-edged fields via `areaMask`.
- **Budgets** live in `TerrainPlatformProfile` (tiers PC, SteamDeck, Switch). Disk per wilderness tile is capped at
  1.5 MB, which rules out baking a carpet mesh into every tile.
- **Card precedent:** `Assets/_Scripts/Utils/Terrain/TerrainEdgeTuftPlacement.cs` (pure static placement, EditMode
  tested) and `PaintedEdgeTuft.shader` (card data in `uv1`).

## 1. Skills needed

`shader-edit` (before anything under `Assets/Shaders/`), `dots-feature-group` (WeatherSystemGroup),
`dots-system-scaffold`, `dots-authoring-baker`, `dots-blob-library` (weather presets), `dots-test`, `worktree-run`.
Context notes to read first: `Memories/Code/Shaders.md`, `RULES.md`, `Gotchas.md`, `Contracts.md`.

## 2. Design

### 2.1 Decisions (settled by the planner; the run does not reopen them)

- **GW-D1 Runtime chunks, nothing baked per tile.** A pooled set of 8 m chunk meshes follows the camera. A Burst job
  fills a chunk from tile data (height, ground layer, area mask) with a jittered grid of cards. Zero disk, bounded
  memory, and the owner sees grass in the Scene view because the renderer is `[ExecuteAlways]`.
- **GW-D2 One card = four vertices sharing the root position.** The vertex shader expands the quad on the camera's
  right and up axes (view-plane billboard, so cards do not fan out at screen edges). Vertex layout: `position` =
  root, `uv0` = corner (x -0.5..0.5, y 0..1), `uv1` = (array slice, size scale, random 0..1, plant kind),
  `color` = ground tint at the root (rgb) and unused (a).
- **GW-D3 One fragment sample.** Fragment = one `Texture2DArray` sample for shape and alpha clip. Colour, wind,
  cloud, trample and lighting are evaluated per card, at the root. Lighting goes through `PaintedLightingCore` at
  the root position with the ground's up normal, so a card is lit exactly like the ground it stands on.
- **GW-D4 Zoom handling is one rule, by distance.** For a card at distance `d` from the camera:
  `scale = clamp(d / referenceDistance, 1, maxScale)`. A card survives if its random value is below
  `1 / scale²`, and survivors grow by `scale`, so coverage stays constant while the card count falls. A card whose
  random value is near the threshold shrinks to zero across a band instead of popping. Past `fadeOutDistance` the
  whole carpet scales to zero; the ground underneath is the same colour, so nothing is seen to vanish. In the
  strategic view the carpet is off.
- **GW-D5 Trample field, not a position array.** A 256 x 256 render texture covers a 64 m window that follows the
  camera focus, snapped to whole texels. Every unit with a stamp component draws one small instanced quad into it
  (one draw call for a whole horde). Channels: RG = bend direction on XZ, B = fast press, A = slow press. A decay
  pass lowers B and A at their own rates and never touches RG. Grass reads B, wheat reads A, chosen by a material
  vector. The field updates at a stepped rate (8 fps to start), which gives the trail the same hand-animated beat.
- **GW-D6 Stepped time.** Wind time is quantised to the wind frame rate with a per-card phase from its random
  value, so cards never all tick on the same frame. Dials: wind 3 fps, trample 8 fps.
- **GW-D7 Weather seam = one include plus one singleton.** `Assets/Shaders/Terrain/Include/StitchWeather.hlsl`
  declares the wind globals and two functions: `StitchWindAt(float2 worldXZ, float steppedTime)` returning a signed
  gust value -1..1, and `StitchTrampleAt(float2 worldXZ)` returning direction and both press values. Clouds stay
  where they are in `PaintedGroundCore.hlsl`. A plant's material owns only its response: max bend, stiffness,
  frame rate, which press channel. `PaintedCard`, `PaintedEdgeTuft` and `PaintedTreeCard` move onto the seam in W4.
- **GW-D8 ECS side.** New top-level `WeatherSystemGroup` after `WorldTimeSystemGroup`. Singleton `WeatherState`
  (wind direction, wind strength, gustiness, cloud cover, cloud speed). Entry pattern: a one-frame signal entity
  `WeatherChangeRequest` (preset id, blend seconds). Presets are `WeatherPresetSO` baked through a `WeatherLibrary`
  blob. A hybrid bridge `WeatherShaderBridge` (MonoBehaviour, `[ExecuteAlways]`) pushes the globals, including the
  cloud globals `TerrainGradeApplier` pushes today; the grade keeps supplying the look values and the weather state
  scales them. Rain, snow and lightning gameplay are out of scope.
- **GW-D9 Wind maths is his, in world space.** Two scrolling samples of one noise with diverging directions,
  mismatched speed and scale, multiplied, biased, mapped to -1..1. The card bends its up axis toward the wind
  direction by `gust × maxBendAngle`, scaled by `1 - press` so a flattened card is still. A small per-card sine
  sway stays on top. The fake-perspective width squish is kept as a dial (`_FakePerspective`), since real
  foreshortening at these distances is a few percent.
- **GW-D10 Where grass grows comes from the palette.** `TerrainPalette` layers gain an optional `GrassCoverSettings`
  reference (card shape set, density, card size, colour tones). A layer with none grows nothing. Farmland's
  Special 1 slot points at the wheat settings. No new editor window in this spec; the settings are plain assets.
- **GW-D11 No shadow casting, no depth copy.** `Queue = AlphaTest+51`, alpha clip, depth write on, no ShadowCaster.

### 2.2 Starting dials (tuned at the look gate, recorded in the ledger)

| Dial | Grass | Wheat |
|---|---|---|
| Cards per m² | 6 | 8 |
| Card width x height (m) | 0.7 x 0.55 | 0.5 x 1.1 |
| Max bend (degrees) | 60 | 35 |
| Press channel, recovery | B, 1.5 s | A, 90 s |
| Accent chance | 1 in 60 cards | none |

Shared: chunk 8 m, reference distance 40 m, max scale 3, wind 3 fps, trample 8 fps, trample window 64 m.

### 2.3 Open decisions (the run proceeds on the default unless the owner edits this file first)

- **GW-Q1 Card colour source.** ← DECISION. Default: P0 spike picks whichever matches the ground best in a capture:
  (a) vertex-sample the ground layer texture at a high mip at the root, or (b) flat palette tones chosen by patch
  noise, with the same tones tinting the ground under the carpet (his method).
- **GW-Q2 Crop circle lifetime.** ← DECISION. Default: flattened wheat lasts while it stays inside the 64 m window
  and for 90 s. Upgrade (phase 6, only if asked): a per-tile press texture so circles survive leaving and
  returning, and optionally the save file.
- **GW-Q3 What stamps.** ← DECISION. Default: every unit, the player, vehicles and the caravan (radius from the
  unit's size). Corpses and ragdolls press once where they land.
- **GW-Q4 Placeholder art in a public repo.** ← DECISION. Default: commit the two CC BY sprites with `CREDITS.md`.

## 3. File manifest

New unless marked. Verify every existing name with grep before editing.

| File | Purpose |
|---|---|
| `Assets/Shaders/Terrain/Include/StitchWeather.hlsl` | Wind and trample globals and functions (GW-D7, GW-D9) |
| `Assets/Shaders/Terrain/PaintedGrass.shader` | The card shader (GW-D2..D4, D6, D9, D11) |
| `Assets/Shaders/Terrain/StitchTrampleStamp.shader`, `StitchTrampleDecay.shader` | Field passes (GW-D5) |
| `Assets/_Scripts/Data/Terrain/GrassCoverSettings.cs` | SO: shape set, density, size, tones, response |
| `Assets/_Scripts/Data/Terrain/GrassCardShapeSet.cs` | SO: source sprites and the built `Texture2DArray` |
| `Assets/_Scripts/Editor/Terrain/Grass/GrassCardShapeSetBuilder.cs` | Builds the array sub-asset from same-size sprites |
| `Assets/_Scripts/Utils/Terrain/GrassCardPlacement.cs` | Pure static placement and the fill job |
| `Assets/_Scripts/Utils/Terrain/GrassTrampleWindow.cs` | Pure static window snap and scroll maths |
| `Assets/_Scripts/MonoBehaviours/Terrain/GrassCarpetRenderer.cs` | Chunk pool, job scheduling, draw |
| `Assets/_Scripts/MonoBehaviours/Terrain/GrassTrampleFieldRenderer.cs` | Field render texture, stepped update |
| `Assets/_Scripts/MonoBehaviours/Terrain/WeatherShaderBridge.cs` | Pushes weather globals |
| `Assets/_Scripts/Components/Weather/WeatherComponents.cs` | `WeatherState`, `WeatherChangeRequest`, `GrassTrampleStamp`, stamp buffer singleton |
| `Assets/_Scripts/Data/Weather/WeatherPresetSO.cs` + blob files | Per `dots-blob-library` |
| `Assets/_Scripts/Systems/WeatherSystemGroup/WeatherBlendSystem.cs` | Request to state blend |
| `Assets/_Scripts/Systems/WeatherSystemGroup/GrassTrampleCollectSystem.cs` | Gathers stamps inside the window |
| `Assets/_Scripts/Authoring/Weather/WeatherAuthoring.cs`, `GrassTrampleStampAuthoring.cs` | Bakers |
| `Assets/_Scripts/Editor/Terrain/Grass/GrassSandboxSceneBuilder.cs` | Builds `Assets/Scenes/GrassSandbox.unity` |
| `Assets/Textures/Terrain/Grass/Placeholder/` | `grassleaf.png`, `accentleaf.png`, `CREDITS.md` |
| `Assets/_Scripts/Tests/Terrain/GrassCardPlacementTests.cs`, `GrassTrampleWindowTests.cs`, `Tests/PlayMode/WeatherBlendSystemTests.cs` | The only fixtures |
| existing `SystemGroups.cs`, `TerrainPalette.cs`, `TerrainPlatformProfile.cs`, `TerrainGradeApplier.cs`, `PaintedGroundCore.hlsl`, `PaintedCard.shader`, `PaintedEdgeTuft.shader`, `PaintedTreeCard.shader` | Edited in the phase that names them |

## 4. How the run is organised (manager pattern)

Context is the scarce resource. Every rule here keeps the director small.

| Tier | Who | Model | Does | Never does |
|---|---|---|---|---|
| 0 Director | The pasted session | Fable | Holds this spec and the ledger, starts leads, drives Unity through one scripted call per round, looks at one contact sheet per round, gives the verdict | Reads source, writes code, tunes values, re-derives a lead's work |
| 1 Lead | A fresh `spec-lead` (worktree phases) or `round-lead` (look rounds) per phase or round | Sonnet | Reads the brief and the named line ranges, cuts worker tasks, spawns them, runs `python Tools/devloop/devloop.py gate <assembly>`, reports in 30 lines or fewer | Touches Unity MCP, runs a second phase, gets resumed |
| 2 Worker / verifier | Spawned by a lead | Sonnet; Haiku for greps and inventories | One or two named files per worker, one question per verifier | Spawns agents, edits outside its files |

- All of the root `CLAUDE.md` delegation rules hold: two-file briefs, snippets pasted into the brief, gate before
  the report, stop editing at turn 30, never resume a capped agent.
- **Peers.** `ListAgents` first. A biome session works on `main`; this run lives in a worktree through
  `/worktree-run`, agrees Editor time and merges with the peer by message, and follows the notes
  "Worktree When Peer Busy" and "Broker Stuck on New Shader" (this run adds shaders: after a gate, restore trunk
  by hand and hand new `.meta` files to the worktree).
- Only the director calls `mcp__UnityMCP__*`. Unfocused Unity stops ticking: run `Tools/devloop/unity_focus.ps1`
  then `unity_dialogs.ps1` before a capture.
- **Ledger.** After every phase and every look round the director appends to `Verification/GrassWeather_Run_Ledger.md`:
  phase, commit, verdict per rubric row, the single biggest difference from the reference, every dial changed
  (name, old, new), every decision taken on a default, the next step. After a context summary the director
  re-reads sections 0, 2 and 4 to 6 of this spec and the last three ledger entries, nothing else.
- **Oscillation rule.** A dial that has moved in both directions is frozen at its midpoint and the structure is
  questioned instead.
- **Tests.** Three fixtures only, each proven by reverting the fix and watching it fail. Touched fixtures per
  phase, full suites once before the final merge.

## 5. Phases

Tasks marked `[parallel-safe]` may run as simultaneous workers. Each task names its files; a task is one worker.

### P0 Spikes (one lead, one worker each, results written to the ledger, no production code kept)

- **S1 [parallel-safe] Root lighting.** In a throwaway shader, call `PaintedLightingCore` (a) in the vertex stage at
  the root and (b) in the fragment stage with a `nointerpolation` root position. Report which compiles on the
  Forward+ path with shadows and additional lights, and the cost difference. Default if (a) fails: (b).
- **S2 [parallel-safe] CPU ground source.** Find the cheapest CPU-readable answer to "which palette layer and which
  area is at this XZ, and what height" at runtime and in edit mode. Candidates: the masks on `TerrainTileData`
  (are they readable at runtime?), the nav height field from `TerrainTileHeightFieldBaker`, the scatter
  generator's own lookup. Report the function to call and its cost for 400 lookups.
- **S3 [parallel-safe] Colour match (GW-Q1).** One flat 8 m patch of cards over the meadow fill, both colour
  options, one capture each beside the ground. The director picks by eye.
- **S4 [parallel-safe] Billboard match.** Read `VisualBillboardComponents.cs` and its system; report how units
  face the camera (full view plane or yaw only) so cards and units agree.

Exit: four ledger entries with a chosen default each.

### P1 Weather seam (worktree, `spec-lead`)

- **W1 `StitchWeather.hlsl`** with the wind globals and `StitchWindAt`; MIT header. File: the include.
- **W2 [parallel-safe] ECS.** `dots-feature-group` for `WeatherSystemGroup`; `WeatherComponents.cs`,
  `WeatherBlendSystem.cs`, presets through `dots-blob-library`, `WeatherAuthoring.cs`. Two workers: components
  plus system, then library plus authoring. Fixture `WeatherBlendSystemTests`.
- **W3 [parallel-safe] Cloud coverage.** A Haiku verifier lists every shader and lighting include that lights
  with the main light and does not go through `StitchCloudSunMultiplier`. One worker per pair of files adds it.
  One worker adds light-direction projection to `StitchCloudSunMultiplier` (sample at
  `xz + lightDir.xz × (cloudHeight - y) / lightDir.y`) so shadows line up across plateau tops and feet.
- **W4 [parallel-safe] `WeatherShaderBridge.cs`** and the hand-over in `TerrainGradeApplier.cs`.
- **W5 [parallel-safe] Move existing sway onto the seam:** `PaintedCard.shader` (replace the private sine),
  `PaintedEdgeTuft.shader`, `PaintedTreeCard.shader`. One worker per shader. Stepped time included.

Exit: gate green, one capture of an existing scene showing cloud shadow on ground, cliff, unit and water, and
tufts stepping in the wind. Commit.

### P2 Carpet (worktree, `spec-lead`)

- **C1 [parallel-safe] `GrassCardShapeSet.cs` + `GrassCardShapeSetBuilder.cs`** and the placeholder folder.
- **C2 [parallel-safe] `GrassCoverSettings.cs`** and the optional reference on `TerrainPalette` layers.
- **C3 [parallel-safe] `GrassCardPlacement.cs`** (jittered grid, mask exclusion, accent roll, deterministic per
  chunk coordinate and seed) + `GrassCardPlacementTests.cs`: same seed gives the same cards; no card on a layer
  without settings; card count within the density budget.
- **C4 `PaintedGrass.shader`** (after W1 and S1): expansion, distance rule GW-D4, wind bend, stepped time, array
  sample, root lighting. No trample yet.
- **C5 `GrassCarpetRenderer.cs`** (after C3): chunk pool around the camera, job scheduled into a handle and
  applied when complete, padded bounds, `[ExecuteAlways]`, off in the strategic view.
- **C6 `GrassSandboxSceneBuilder.cs`**: a flat meadow, a slope, a plateau edge, a wheat field, a road, twenty
  units, the follow camera.
- **C7 Budgets:** `TerrainPlatformProfile` gains `maxGrassCardsPerSquareMetre` and `grassFadeOutDistanceMetres`
  per tier; the renderer reads them.

Exit: gate green, grass visible in `GrassSandbox.unity` in edit mode and play mode. Commit.

### P3 Look gate (trunk Editor time agreed with the peer, `round-lead` per round)

One scripted call captures `GrassSandbox.unity` from the follow camera at near, default and far zoom, the
zoomed-in camera, and a six-frame strip one third of a second apart (to see the 3 fps step). A script builds one
contact sheet with the reference beside ours. The director reads only that sheet.

Rubric, each row PASS or FAIL with evidence; the gate is every row passing two rounds running:

| Row | Passes when |
|---|---|
| G1 Carpet | No bare ground shows through on grass layers at any of the four views |
| G2 Melt | A card cannot be told from the ground by colour or light at its root; only silhouettes read |
| G3 Patches | Colour patches run across cards and ground together, as in the reference |
| G4 Silhouette | Tops read as soft jagged rows, not as a grid, not as separate quads |
| G5 Accents | Sparse, lighter, taller accent cards, about the reference's frequency |
| G6 Step | The strip shows cards changing on different frames, at about 3 changes a second each |
| G7 Zoom | Near to far, coverage holds and no card pops; the far view has no shimmer or sparkle |
| G8 Edges | The carpet ends cleanly at roads, water, rock margins and plateau rims; no card hangs over a rim |
| G9 Units | Units sink into the grass to about ankle or shin, never hidden to the waist |

Per round: three verifiers in parallel (near, default, far) fill the rubric and name the three most obvious
differences at 500 px width. The director's own look decides; a verifier's pass is a hypothesis.

### P4 Trample (worktree, `spec-lead`)

- **T1 [parallel-safe] `GrassTrampleWindow.cs`** + `GrassTrampleWindowTests.cs`: the window snaps to whole
  texels; a camera move maps old texels to new without drift.
- **T2 [parallel-safe] `GrassTrampleStamp` + `GrassTrampleStampAuthoring.cs` + `GrassTrampleCollectSystem.cs`**
  (stamp buffer singleton, only units inside the window).
- **T3 [parallel-safe] `StitchTrampleStamp.shader` + `StitchTrampleDecay.shader`**.
- **T4 `GrassTrampleFieldRenderer.cs`** (after T1 to T3): ping-pong targets, stepped update, one instanced draw.
- **T5 `StitchTrampleAt` in `StitchWeather.hlsl` and its use in `PaintedGrass.shader`**: bend along the stored
  direction, flatten by press, wind scaled by `1 - press`, fake-perspective dial.

Exit: one capture strip of a unit walking through grass and of 200 units crossing; gate green. Commit.

### P5 Wheat and budget (worktree, then one look round)

- **H1** Wheat `GrassCoverSettings`, wheat slices in the shape set, the wheat material reading press channel A.
- **H2** Farmland palette's Special 1 points at the wheat settings; cards stop at the field's straight edges.
- **H3** Look round: wheat field capture, a walked circle held for 60 s, G2, G6 and G8 re-judged for wheat.
- **H4** Budget pass on the Switch tier of `TerrainPlatformProfile`: frame time in `GrassSandbox.unity` with the
  carpet on and off at the far zoom with 500 units; an overdraw view capture. If the carpet costs more than
  2 ms on the development machine at the Switch tier settings, lower density first, then add a second chunk
  density ring. Record the numbers. No device is available: say so in the ledger, do not claim a Switch result.

### P6 Close

Merge, full EditMode and PlayMode suites once, retire this file to `Tasks/Verification/` with
`verify-grass-weather.md`, update `Plans/README.md`, `Memories/Code/Shaders.md` (new section: weather seam, grass
card layout, the queue rule), `Contracts.md` (`WeatherChangeRequest`, `GrassTrampleStamp`), `Gotchas.md`.

## 6. Verification (what the owner checks, written into `verify-grass-weather.md` at close)

- `GrassSandbox.unity`, play: the meadow reads as the reference screenshot does; zoom in and out with no popping.
- Stand still: grass steps at about 3 fps, cloud shadows drift over ground, cliffs, units and water together.
- Walk through grass: it parts and springs back in about a second and a half. March a horde across: a wide trail.
- Walk a circle in the wheat: it stays flat for about a minute and a half and lies still while flat.
- Change the weather preset from calm to storm: grass, wheat, tufts and trees all respond, clouds speed up.

## 7. Out of scope

Rain, snow, lightning gameplay, wind affecting units or projectiles, a grass paint brush in the Terrain Editor,
cutting or burning grass, saving trample state (see GW-Q2), the owner's final vector sprites.

## 8. Open-decisions checklist

- [ ] GW-Q1 Card colour source (default: spike S3 decides)
- [ ] GW-Q2 Crop circle lifetime (default: window only, 90 s)
- [ ] GW-Q3 What stamps (default: every unit, player, vehicles, caravan)
- [ ] GW-Q4 Placeholder art committed with credit (default: yes)
