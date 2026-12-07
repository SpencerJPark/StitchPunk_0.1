# Hand-off: Big World performance run (closed 2026-12-06)

For the next session that picks this up. Read this, then ledger entry 9, then start.

- Run spec: `Tasks/Plans/BigWorldPerformance_Run.md` (status line says closed; sections 2 and 7 still hold as rules and traps)
- Ledger: `Tasks/Plans/BigWorldPerformance_Run_Ledger.md` (entries 1 to 9; entry 9 is the close)
- Captures and tables: `Tasks/Captures/BigWorldPerf_2026-12-06/`
- Recipes and traps: `Memories/Code/Terrain.md`, section "Big World performance run"
- Parent spec: `Tasks/Plans/BigWorldTest_System.md` (BW-Q1 camera limit and BW-Q4 ridge or island are still unanswered)
- Last commit of the run: `0423f389` on `main`, pushed

## 1. Where it stands

World `_BigWorld` (11 x 11 tiles, seed 20261206, git-ignored). Editor play, 1920 x 1080, focus at the centre. SetPass / draw calls / triangles.

| View | Start of run | Now | Target | Met |
|---|---|---|---|---|
| Full zoom-out, Switch tier | 100 / 702 / 2.18 M | 60 / 289 / 0.63 M | 60 / 300 / 1.5 M | yes |
| Full zoom-out, PC tier | 98 / 801 / 2.35 M | 60 / 289 / 0.63 M | 80 / 600 / 4 M | yes |
| Default zoom, Switch tier | 76 / 408 / 0.79 M | 72 / 378 / 0.79 M | no worse; 0.5 M triangles | 0.5 M not met |
| Worst of the zoom, Switch tier | 99 / 666 / 2.51 M | 101 / 618 / 1.77 M (mix 0.1) | 75 / 375 / 1.88 M | triangles only |

No Switch hardware was measured: these are Editor counts under the Switch profile, and the targets are a first guess for a 33 ms frame.

## 2. What was built (all on `main`)

| Thing | File | What it does |
|---|---|---|
| Streaming fix | `Editor/Terrain/Strategic/TerrainStrategicBaker.cs` (`EnsureSubScenes`) | The far-view bake no longer sets every tile to auto-load. This was the whole Phase 0 "far view costs 12 to 15 M triangles" result. |
| Ground and shadow gate | `Systems/PresentationSystemGroup/FarViewRealGroundGateSystem.cs` | Once the stand-in fully covers the real ground (`_StrategicLayerFade` x 1.6 >= 1, about mix 0.63): real ground passes off, decals off, cliff walls stop casting. Restores below the threshold and on shutdown. |
| Cascades by pull-back | `MonoBehaviours/ZoomedShadowRange.cs` | 4 cascades, then 2 past twice the authored shadow distance, then 1 past five times. |
| Far copies of trees and ponds | `Editor/Terrain/Strategic/TerrainStrategicFarProps.cs`, `Components/Terrain/FarViewProp.cs`, `Authoring/Terrain/FarViewPropAuthoring.cs`, `Systems/TerrainStreamingSystemGroup/FarViewPropVisibilitySystem.cs` | The strategic bake copies every renderer 4 m or larger from each tile into its `Strategic_*` scene; a copy draws only while its tile is not `Loaded`. |
| Far wheat | `MonoBehaviours/Terrain/GrassCarpetRenderer.cs` (`farViewMeshSet`, `BuildFarViewMeshForTile`, `DrawFarViewMeshes`), `Data/Terrain/GrassFarViewMeshSet.cs`, `Shaders/Terrain/PaintedGrass.shader` (`_FarViewMesh`, `_FarViewShareOfPresence`), `Editor/Terrain/Grass/GrassFarViewMeshBaker.cs` | Per-tile meshes of the wheat cards kept far out, placed by the carpet's own rule, drawn outside the close ring. |
| Ring hand-over | same renderer and shader (`ringRetiredWhenPulledBackMetres`, `_StitchGrassZoomOut.z`) | The close grass ring cross-fades into the far wheat and stops drawing at 450 m of pull-back. Only when a far mesh set is assigned. |
| Size rule | `Systems/PresentationSystemGroup/FarViewSmallThingCullSystem.cs` | While zoomed out, anything under 2 px on screen is not submitted. It re-enables only what it hid. |
| Harness | `Editor/Terrain/BigWorld/BigWorldCostProbe.cs`, `BigWorldZoomStrip.cs`, `BigWorldZoomHold.cs`, `Tools/devloop/zoom_strip_report.py`, `TerrainPlatformProfile.SetMeasurementOverride` | Per-mix cost table under any tier, zoom strip with per-region pop report. |

## 3. How to measure (Editor open on `Assets/Scenes/_BigWorld.unity`)

1. Keep Unity focused or it stops ticking: run `Tools/devloop/unity_focus.ps1` in a loop while measuring, and stop the loop afterwards.
2. Enter play, wait about 200 frames, then from `execute_code`:
   - `BigWorldCostProbe.Begin("label", "Switch")` (or `"PC"`, `"SteamDeck"`). Result: `Tasks/Captures/BigWorldPerf_<date>/label_Switch.tsv` plus pictures at mix 0, 0.5, 1. About a minute.
   - `BigWorldZoomStrip.Begin("label", 30)` after `TerrainPlatformProfile.SetMeasurementOverride(TerrainPlatformProfile.CreatePreset(TerrainPlatformTier.Switch))`. Frames land in `Logs/BigWorldZoomStrip/label_strip/`.
   - `python Tools/devloop/zoom_strip_report.py Logs/BigWorldZoomStrip/label_strip --sheet out.png --ignore-rect 0.82,0.05,1,0.4 --ignore-rect 0,0,0.3,0.13`
3. Take frame times only from a fresh play session. After a long session or a bake the Editor runs 250 ms a frame at the same counts.
4. Before trusting any number, check the world streams: the count of tile scene sections in memory must equal the buffer's `Loaded` count (9 at rest).

Re-bakes, when baked data changes:
- Far-view layer (ground stand-in, tree and pond copies): edit mode, `TerrainStrategicBaker.RebakeStrategicLayerOfOpenWorldReport()` inside `EditorApplication.delayCall`, then save the scene. About two minutes.
- Far wheat: in play `GrassFarViewMeshBaker.BeginInPlayMode("Switch")`, poll `SessionState` key `GrassFarViewMeshBaker.Status`, leave play, `GrassFarViewMeshBaker.AssignToRendererOfOpenScene()`. Leave play before measuring anything else.

## 4. Open work, in the order I would take it

1. **Tile-load hitches.** A 450 m crossing gave 8 load bursts of 60 to 160 ms (worst frame 281 ms) against a 5 ms budget (ledger entry 8). Not split by cause. Needs a profiler capture or a player build (the owner runs builds, never the session). Suspects: Editor entity-scene loading, the grass renderer regathering cover when tiles arrive.
2. **Mid-zoom draws on the Switch tier** (mix 0.1 to 0.4: about 600 draws, 100 SetPass). The grass ring (about 180 draws: one per 8 m chunk) and 4 or 2 cascades are still drawn there. Options: merge ring chunks into fewer meshes, start the ring hand-over earlier, drop to 2 cascades sooner.
3. **Units (L4).** No crowd baseline, no fade by distance, no reduced animation rate. Spawn a few hundred citizens first and measure; read `Systems_Animation.md` and `Systems_AI.md` before touching either. The size rule already removes a far unit's small parts.
4. **Default zoom on Switch: 0.79 M triangles against 0.5 M.** Tile mesh weight (35 k triangles a tile, cliff walls 19 k). A look trade the owner has not made.
5. **Far wheat bake is manual.** Make it a stage of the world build, or at least a menu item that chains the play-mode step and the assign.
6. **Cliff walls far out.** Only loaded tiles have walls; far plateaus are the coarse ground's slopes. Copying every wall mesh would cost about 0.9 M triangles in view: needs a simplified wall or a decision that slopes are fine.
7. **Other worlds.** BiomeWorld and GrassSandbox still have every tile auto-loading (9 tiles each, so harmless) until `Stitch Punk/Terrain/Dev/Refresh Tile Index` runs on them. BiomeWorld, RandomWorld and GrassSandbox each carry two material-less `Quad` objects (magenta squares near the camp); only `_BigWorld`'s were removed. RandomWorld holds the owner's hand edits: never rebuild it.
8. **Proof owed from the run spec:** default-zoom capture pairs in GrassSandbox and BiomeWorld against commit `05186c23`. Only reasoning and `_BigWorld`'s unchanged counts stand in for it.

## 5. Owner checks (nobody has looked or driven)

1. Far wheat while travelling: dense and tall enough on every tile? (`08_far_wheat_Switch_mix_10.png`)
2. Crop circles: drive over far wheat zoomed out. Unproven; the far cards use the ring's trample lookup and the far trample window is 256 m about the focus.
3. The zoom at real speed (strip sheets `04_zoom_strip_before_...` and `12_zoom_strip_after_...` are 30 steps each way).
4. Small props leaving at two pixels with no fade.
5. Whether far plateaus need real cliff walls.

Owner direction recorded mid-run: plain grass may vanish far out; wheat must stand on every visible chunk and take crop circles ("I will be hard on wheat showing up").

## 6. Decisions taken in place of an owner call (change any of them freely)

| Decision | Value | Where |
|---|---|---|
| Cost targets | section 3 of the run spec | run spec |
| Cascade thresholds | 2 x and 5 x the authored 150 m | `ZoomedShadowRange` constants |
| Size for a far copy | 4 m largest side | `TerrainStrategicFarProps.MinimumLargestSideMetres` |
| Far wheat share | 0.5 of the far presence, baked at Switch density | `GrassCarpetRenderer.farViewMeshShareOfPresence` (set on the scene object too) |
| Ring retired | 450 m of pull-back | `GrassCarpetRenderer.ringRetiredWhenPulledBackMetres` |
| Size cut | 2 px, a cut not a fade | `FarViewSmallThingCullSystem.SmallestDrawnSizePixels` |
| Decals | leave with the real ground | `FarViewRealGroundGateSystem` |

## 7. Traps met in this run (full list in the Terrain note)

- Adding a baker or baked component re-imports every subscene on the next play: the Editor title reads "Importing assets" and `execute_code` returns `success:false` with nothing. Wait on the window title.
- A probe that calls `SetShaderPassEnabled` on asset materials, followed by any `AssetDatabase.SaveAssets`, re-serialises them: 33 `.mat` files had to be checked out. Check `git status` after probes.
- A serialized field's new code default does not reach a component already in the open scene.
- The far wheat bake session keeps every tile's entities although the buffer says nine loaded: restart play before measuring.
- `StitchPunk.MonoBehaviours` does not reference Entities Graphics; renderer-type work belongs in `Systems/`. `StitchPunk.Systems` now references `Unity.Mathematics.Extensions` (for `AABB`).
- Bash `cd` into a subfolder moves the session's working directory: use absolute paths.
