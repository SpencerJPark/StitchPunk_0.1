---
title: Terrain Editor Streaming (no white Scene view)
status: active
created: 2026-12-12
area: code
---

# Terrain Editor Streaming — spec

Status 2026-12-12: ES0 T0.1, ES1 T1.1-T1.2 and ES2 T2.1-T2.4 built and measured the same day (§10). Play exit and scene open now meet A2; recompile (27.8 s) and cold (229 s) do not, so ES4 and ES6 are triggered, plus the new F10. T1.3 owner look still open. Follows `TerrainLoadTime_System.md` (pass 1, 2026-11-26),
which cut opening a world from 5+ minutes to 360 ms *to the first editor frame*. That number never covered the wait that
matters now: **time until the ground is actually drawn.** Editor-only work. Nothing in Play mode or the shipped game may
change (ES-D4).

## 1. Problem (owner, 2026-12-12)

> "Sometimes I'm just staring at empty white because it hasn't loaded in yet. It takes a long time to load in and show."

Owner answers to the planning questions:
- **When:** after a code recompile, after leaving Play mode, and when opening a world scene. Moving the camera across the
  world is *not* the complaint.
- **World:** `_BigWorld` (121 tiles, `Assets/Scenes/Sandbox/_BigWorld.unity`, tiles in `Assets/Terrain/_BigWorld/`). Every
  acceptance number below is measured there.
- **Placeholder:** draw the far-view ground (the strategic stand-in) wherever a real tile has not arrived yet (ES-D1).

## 2. How a closed tile reaches the Scene view today

Tiles are subscenes with `AutoLoadScene` off (121 of them in `_BigWorld`). In edit mode nothing draws them except
`TerrainClosedTilePreview` (`Assets/_Scripts/Editor/Terrain/TerrainClosedTilePreview.cs`, 175 lines), which calls
`SceneSystem.LoadSceneAsync` on each closed tile's cached entity scene. Its loop, `PollWhileEditing`, runs from
`EditorApplication.update` but returns early until `nextPollTime` (`POLL_SECONDS = 0.5`). It keeps **one** tile in flight,
gives up on it after `IN_FLIGHT_TIMEOUT_SECONDS = 10`, and starts the next tile. The default world is rebuilt after
every domain reload and every Play exit (`world.SequenceNumber` changes → `ForgetRequests()`), so **all 121 tiles start
from blank each time.** Tiles the user had open are reopened by `TerrainOpenTilesSessionRestore`
(`Window/TerrainTilesPanel.cs:556-651`), one per update, through a live bake.

## 3. Findings (each one is evidence, not a guess, unless it is marked hypothesis)

| # | Finding | Evidence |
|---|---|---|
| F1 | **The edit-mode world ticks about twice a second while tiles stream.** An idle edit-mode world updates only when something asks it to. The preview calls `EditorApplication.QueuePlayerLoopUpdate()` only inside the 0.5 s poll. One scene load needs several world updates (resolve the scene, create sections, async read, then move the entities in), and `SceneSectionStreamingSystem.m_MaximumWorldsMovedPerUpdate = 1` moves in one section per update, so even a cached tile waits seconds. *Hypothesis on the exact count of updates per tile; ES0 measures it.* | `TerrainClosedTilePreview.cs:65-68, 160-164`; `Library/PackageCache/com.unity.entities@e30ad8d00609/Unity.Scenes/SceneSectionStreamingSystem.cs:71` |
| F2 | **Ticking stops before the tiles arrive.** `anyPreviewStillStreaming` is true only while a tile is in flight. Once every tile has been *requested* (including ones that timed out), nothing queues player-loop updates, so tiles still loading sit white until the mouse moves over the Scene view. | same file, lines 106-146 |
| F3 | **"Nearest first" is a no-op.** Distance is `subScene.transform.position` minus the camera, but every tile SubScene GameObject sits at the origin (`TerrainTileCreator.ConvertToTileScene` parents it with `SetParent(worldRoot, false)` and never moves it). All distances are equal and tiles load in hierarchy order. The log order is identical across reloads (`Tile_3_-1, Tile_1_0, Tile_0_3, ...`). `Tile_0_0` comes near the end. | `TerrainTileCreator.cs:318-322`; `Logs/Editor.log` lines 581-1163 vs 2321+ |
| F4 | **A timed-out tile is never asked for again.** It stays in `requestedSceneGuids`, so the "next tile" scan skips it. Its first request may never reach its sections (the trap noted in `Terrain.md`, "right after a domain reload the scene entity exists but its sections are unresolved"), and then it stays white for the session. | lines 98, 116-121, 129-138 |
| F5 | **Every tile timed out today.** `Logs/Editor.log` (2026-12-12) has 180 `did not load within 10 s` warnings, which is every tile of TerrainWorld (49) on each of several reloads. `Editor-prev.log` (2026-12-11) has 303. With one tile in flight that is 49 × 10 s ≈ 8 minutes of serial waiting per reload. Whether the Editor had focus then is unknown: an unfocused Editor does not tick at all (`Terrain.md`, LT-D8). | `grep -c "did not load within" Logs/Editor*.log` |
| F6 | **The tile caches are thrown away often.** Import-worker logs hold 672 tile subscene imports for `_BigWorld` (121 tiles, so about 5.5 full re-imports) and 212 for TestWorld. Median 1.5 s per tile, max 20.2 s, total 1,371 s of worker time. Cause: Entities keys **every** subscene on one global hash of all `[BakingVersion]` values (`TypeDependencyCache.cs:255-282`, `RegisterCustomDependency(SystemsVersion, hash)`) and on the `StableTypeHash` of every component type. 29 commits since 2026-11-28 added or bumped a `[BakingVersion]` (`git log -G'BakingVersion\('`), and each one re-imports every terrain tile. This cannot be scoped per subscene. The fix has to make re-imports parallel and cheap, not rarer. | `Logs/AssetImportWorkerHW*.log`; parse recipe in §9 |
| F7 | **Tiles are heavy text.** `_BigWorld` tile data averages 11.4 MB of YAML (1.38 GB for 121); the worst, `Tile_-5_-3_Data.asset`, is 43 MB: `TerrainMesh` with 112,753 vertices, `TerraceWallsMesh` with 99,140, and a 91k-line `TerrainTileData` body. Tile scenes hold 500-600 GameObjects (2.3 MB). The ground `MeshCollider` uses the full `TerrainMesh` (`TerrainTileBuilder.EnsureMeshCollider`), so every tile import also cooks a 100k+ vertex Unity Physics mesh collider. *Hypothesis: the collider cook and the YAML parse dominate the 1.5 s median. ES4 measures it first.* | `ls -l`, `grep vertexCount` on the asset |
| F8 | **A stand-in for unloaded tiles already exists, but only in Play mode.** `PaintedGround`'s `_StrategicProxy` path fills any tile that `_TerrainTileResidency` marks not resident (`StrategicStandInFillsTile`, `PaintedGround.shader:290-310`). The only writer is `TerrainTileResidencyShaderSystem`, a game system that does not run in edit mode. With no texture published (`_TerrainTileResidencyGrid.z == 0`), the stand-in follows `_StrategicLayerFade` only, which is 0 in edit mode, so nothing fills the holes. The four `Strategic_*` chunk subscenes of `_BigWorld` are among its 5 auto-load subscenes, so they are already loaded in edit mode. | `TerrainTileResidencyShaderSystem.cs`; `_BigWorld.unity` (`AutoLoadScene: 1` ×5) |
| F9 | Domain reload itself takes a median of **22.6 s** (27 reloads in the two logs, max 41 s). In one breakdown, `ProcessInitializeOnLoadAttributes` took 5.4 s and `AwakeInstancesAfterBackupRestoration` 3.3 s. Terrain owns 22 of the project's 58 `[InitializeOnLoad]` classes and 34 `[ExecuteAlways]` MonoBehaviours. Not measured per class. During a reload the Editor is frozen, which the owner may also read as "white". | `grep "Domain Reload Profiling" Logs/Editor*.log` |

| F10 | **The `_BigWorld` main scene itself takes 6.7 s to load** (`EditorSceneManager.OpenScene`, measured 2026-12-12; TerrainWorld 0.38 s), and the Play-exit restore of it shows `Integration: 9619 ms` in `Editor.log`. The Scene view is white for that whole time and no edit-mode code can draw: `ExitingPlayMode` → `EnteredEditMode` took 10.4 s. The scene holds 126 `SubScene`, 129 `TerrainPlateau`, 157 `TerrainGeneratedMarker`, 55 `SplineContainer`. *Hypothesis: per-object `OnEnable` (SubScene scene-entity setup, terrain `[ExecuteAlways]` + `TerrainRebakeGate.RememberSerializedState`) dominates; not profiled.* Fold into ES6. | `Captures/TerrainEditorStreaming_2026-12-12/04`, `06`, `07` (white, inside the exit gap) vs `05` (stand-in up) |

What pass 1 already fixed and must stay fixed: no rebake from loading (`TerrainRebakeGate`), the open-tile list changes
only on user action, `[BakingVersion]` on every baker. Read `Terrain.md` "Startup rebake gate" before touching any of it.

## 4. Decisions (ES-D*)

- **ES-D1 (owner) Never white.** In edit mode, a tile that is neither open nor preview-loaded is drawn by the strategic
  stand-in. Edit mode publishes `_TerrainTileResidency` / `_TerrainTileResidencyGrid` itself, from the preview's state.
  The shader is not changed.
- **ES-D2 Tick while anything is wanted.** While any wanted tile is not loaded, every `EditorApplication.update` calls
  `EditorApplication.QueuePlayerLoopUpdate()` (no 0.5 s gate on ticking). Picking new tiles may stay on a short poll.
- **ES-D3 Parallel, nearest first, never abandon.** Up to `TerrainEditor.PreviewTilesInFlight` tiles in flight (an
  EditorPrefs int, default 4, which matches the 4 import workers in the logs) ← DECISION: 4, or "all wanted tiles at
  once"? Entities already caps concurrent section streams at 4 and moves one per update, so more in flight mostly queues
  more async imports. Nearest means the tile centre from the coordinate parsed from the SubScene name (`Tile_x_z` →
  `TerrainTile.CenterOfTile`), measured against the Scene camera on XZ. A tile past the timeout keeps its request, goes to
  the back of the queue, and is re-asked later. It logs once, with its `SceneSystem.GetSceneStreamingState` and whether its
  import artifact exists yet. **Settled 2026-12-12: 4** (the recommendation). Built: the artifact check is the scene entity's
  `ResolvedSectionEntity` count, because the artifact lookup is internal to Entities. Built addition: once every missing
  tile has timed out 3 times, ticking drops from every update to the 0.25 s poll, so one broken tile cannot pin the Editor
  at a repaint per update forever (it is still re-asked).
- **ES-D4 Editor only.** No file under `Assets/_Scripts/Systems/`, `Components/`, `Authoring/` or `Assets/Shaders/`
  changes in ES0-ES3. `TerrainTileResidencyShaderSystem` keeps owning the globals in Play. Edit mode writes them only
  while `!EditorApplication.isPlayingOrWillChangePlaymode`, and clears them on `ExitingEditMode`.
- **ES-D5 Measure "ground ready", not "first frame".** The headline number is the time from a trigger (domain reload done,
  `EnteredEditMode`, single scene opened) until every `Tile_*` subscene is open or preview-loaded. Two side numbers:
  time until the stand-in covers everything, and world updates per tile.
- **ES-D6 Heavier fixes need numbers first.** ES4 (cheaper import) and ES6 (reload share) start only if ES0-ES3 leave the
  acceptance unmet, and only on the cost that ES0 measured. The ground collider stays a mesh collider unless ES4 shows its
  cook is more than half the import ← DECISION: a heightfield ground collider changes gameplay collision. If it ever
  goes ahead it needs the 2026-11-11 equivalence check (physics ray against `TerrainTileHeightField` at about 3,000 points,
  seams included, under 1 cm).
- **ES-D7 Strategic first.** Tile requests wait until every auto-loaded `Strategic_*` subscene reports loaded, or 5 s
  pass, so the stand-in is not starved by tiles competing for the one-section-per-update move. **Settled 2026-12-12:
  keep** (the recommendation).

## 5. Skills Needed

None of the `dots-*` scaffolds. This is Editor code (`StitchPunk.Editor.Terrain`) plus an EditMode fixture (`dots-test`
conventions for the fixture only). No system, component, baker or group is added.

## 6. File manifest

| File | Change | Phase |
|---|---|---|
| `Assets/_Scripts/Editor/Terrain/TerrainLoadTimer.cs` | ground-ready stopwatch per trigger; per-tile request→loaded ms; world-update counter | ES0 |
| `Assets/_Scripts/Editor/Terrain/TerrainClosedTilePreviewQueue.cs` (new) | pure C# scheduler: wanted set, nearest-first order, N in flight, timeout requeue. No Unity Editor calls | ES2 |
| `Assets/_Scripts/Editor/Terrain/TerrainClosedTilePreview.cs` | uses the queue; ticks per ES-D2; reports loaded tiles to the residency publisher | ES2 |
| `Assets/_Scripts/Editor/Terrain/TerrainEditorTileResidency.cs` (new) | edit-mode R8 residency texture + the two globals (same layout as the game system: xy = min tile, zw = count, 255 = drawn) | ES1 |
| `Assets/_Scripts/Tests/Terrain/TerrainClosedTilePreviewQueueTests.cs` (new) | ordering, cap, requeue, parse | ES2 |
| `Vault/Code/Terrain.md`, `Vault/Code/Gotchas.md` | F1/F3/F6 traps, new menu and prefs | close |

The tile coordinate parse (`"Tile_-5_-3"` → `(-5,-3)`) lives in the queue file as `TryParseTileCoordinateFromName` and is
used by both new files. `TerrainTileAssets` builds these names (`TileScenePath`) but has no parser; grep once for another `Tile_` parser before
adding this one.

## 7. Phases and tasks

Protocol: `Vault/Specs/Cutscene_Roadmap.md` §4 (the parent compiles, runs tests and commits; subagents never touch
`mcp__UnityMCP__*`; per-task commits). Subagent briefs follow root `CLAUDE.md` "Subagent Delegation" (`worker`, at most
two files, gate `python Tools/devloop/devloop.py gate StitchPunk.Editor.Terrain` before reporting).
**Never bring Unity to the front** (root `CLAUDE.md`). Before any edit-mode timing, call
`BackgroundEditorPump.KeepAwakeForMinutes(30)` through `execute_code`. Without it an unfocused Editor does not tick and
every number is meaningless (F5).

**Read first:** this spec; `Vault/Code/Terrain.md` sections "Rebake cost, ground height data..." (the preview paragraph),
"Startup rebake gate" and "Big World performance run" (find them with `grep -n "^## " Vault/Code/Terrain.md`; the file is
141 KB, do not read it whole); `TerrainClosedTilePreview.cs` (whole); `TerrainTileResidencyShaderSystem.cs` (whole);
`TerrainTilesPanel.cs:556-651`; `PaintedGround.shader:280-310`.

### ES0 — Baseline (parent only, needs the Editor) ⏸ numbers recorded before ES1

- [x] T0.1 `TerrainLoadTimer`: add `BeginGroundReadyWindow(string trigger)`, called on domain reload (existing static
  ctor), `EnteredEditMode` and single-mode `sceneOpened`. Add `RecordTileLoaded(string tileName, double requestToLoadedMs)`.
  Each window closes when no wanted tile remains and logs `[TerrainLoad] ground ready <trigger> <ms> tiles=<n> updates=<world updates>`.
  Count world updates with `World.DefaultGameObjectInjectionWorld.Time.ElapsedTime` / a frame counter read each editor
  update (any honest count). Stays behind the existing `Log Load Times` toggle. [parallel-safe with nothing: ES2 edits the
  preview's callers]
- [ ] T0.2 Measure `_BigWorld`, Editor kept awake, warm cache, **no tiles recorded open**: (a) recompile (touch a comment
  in a terrain editor file), (b) enter and leave Play, (c) reopen the scene. Then once **cold**: bump the `[BakingVersion]`
  number on one terrain baker, recompile, measure (a), and revert the bump. Record every line in §10 Log, plus the count of
  `did not load within` warnings per run and how the domain-reload time compares.
- [ ] T0.3 One run with one tile recorded open (`Tile_0_0`): log the `reopen tile` ms. This is the live-bake cost ES5
  would target.

### ES1 — Never white

- [x] T1.1 [parallel-safe with T2.1] `TerrainEditorTileResidency` (static, `[InitializeOnLoad]`, `#if UNITY_EDITOR`):
  `Publish(IReadOnlyCollection<Vector2Int> allTiles, ISet<Vector2Int> drawnTiles)` builds or resizes one
  `Texture2D(R8, linear, point, clamp, HideFlags.DontSave)` the way `TerrainTileResidencyShaderSystem.CreateResidencyTexture`
  does (cells with no tile start at 255), uploads only on change, and sets `_TerrainTileResidency` /
  `_TerrainTileResidencyGrid`. `Clear()` sets the grid to `Vector4.zero` and destroys the texture with `DestroyImmediate`.
  It is called on `ExitingEditMode`, on `beforeAssemblyReload`, and when the open scene has no `Tile_*` subscenes. It
  never writes while `isPlayingOrWillChangePlaymode`.
- [x] T1.2 Preview calls `Publish` every poll with every `Tile_*` coordinate, and as drawn the tiles that are open
  (`EditingScene.isLoaded`) or preview-loaded.
- [ ] T1.3 ⏸ owner checkpoint. Capture the Scene view of `_BigWorld` 0.5 s, 3 s and 10 s after leaving Play
  (`ScreenCapture` / `Tools/devloop/unity_capture.ps1`, unfocused). Expected: no white hole at 3 s, coarse ground where
  tiles are still coming in, and a dither handover as each one lands. Ask the owner whether the stand-in reads well
  enough up close. Also check: no far-view props or wheat (`FarViewProp`, `GrassFarViewMeshes`) show up in edit mode
  because of this change. They are driven by other globals and should not.

### ES2 — Scheduler

- [x] T2.1 [parallel-safe with T1.1] `TerrainClosedTilePreviewQueue` (pure C#, no `UnityEditor`): construct with
  `maxInFlight`, `timeoutSeconds`. Members: `SetWanted(IEnumerable<(Hash128 guid, Vector2Int coordinate)>)`,
  `IReadOnlyList<Hash128> TakeTilesToRequest(Vector2 cameraXZ, double now)` (nearest centre first, fills free slots),
  `MarkLoaded(Hash128)`, `IReadOnlyList<Hash128> TakeTimedOut(double now)` (moves them to the back, still wanted, never
  dropped), `bool AnyWantedNotLoaded`, `static bool TryParseTileCoordinateFromName(string, out Vector2Int)`.
- [x] T2.2 Fixture `TerrainClosedTilePreviewQueueTests` (EditMode, `Assets/_Scripts/Tests/Terrain/`):
  `NearestTileCentreIsRequestedFirst` (fails on today's origin-distance rule: build the old rule's distances and assert
  they tie), `NeverMoreThanMaxInFlight`, `TimedOutTileIsRequestedAgainAfterTheOthers` (fails on today's
  `requestedSceneGuids` rule), `ParsesNegativeCoordinates` (`Tile_-5_-3`). Revert-to-fail each per root `CLAUDE.md`; delete
  any that pass both ways.
- [x] T2.3 Rewire `TerrainClosedTilePreview.PollWhileEditing` onto the queue. Keep everything the current file gets right:
  re-ask an in-flight tile until `SceneSystem.IsSceneLoaded` (the post-reload trap), forget on world sequence change,
  forget a tile once it is opened for edit, keep the menu toggle `Stitch Punk/Terrain/Dev/Preview Closed Tiles`. Ticking
  per ES-D2: `QueuePlayerLoopUpdate()` + `SceneView.RepaintAll()` every update while `AnyWantedNotLoaded`, nothing once
  all have loaded. ES-D7 gate on `Strategic_*` subscenes. Timeout log per ES-D3, once per tile per window.
- [x] T2.4 Re-measure T0.2 (a)-(c) warm, and the cold run. Record in §10.

### ES3 — Cold-cache warm-up (only if T2.4 cold > A3)

- [ ] T3.1 Right after a reload, ask for the import artifact of every tile in parallel before the user looks there.
  `EntityScenesPaths.GetSubSceneArtifactHash(..., ImportMode.Asynchronous)` is `internal`
  (`Unity.Scenes/EntityScenesPaths.cs:67`), so either call it through reflection with a loud failure if the signature
  drifts, or rely on ES-D3's in-flight requests (each one triggers an async import) and raise `maxInFlight` while
  artifacts are missing. **Settled 2026-12-12: the bigger cap** (no internal API), built only if T2.4 cold misses A3.

### ES4 — Cheaper tile import (only if ES-D6 says so)

- [ ] T4.1 Measure on `Tile_-5_-3` (43 MB) and `Tile_0_0` (1.4 MB) separately: the YAML load of `TerrainTileData`
  (`AssetDatabase.LoadAssetAtPath` after `Resources.UnloadUnusedAssets`), the collider cook (import time with the
  ground `MeshCollider` disabled on a scratch copy vs enabled), and the whole subscene import (worker log). Record in §10.
- [ ] T4.2 Act on the biggest number only, with an owner decision for anything that touches collision or the on-disk
  format. LT-D6 rejected project-wide binary serialization. A per-asset binary mesh sidecar with a `ScriptedImporter` is
  a different question and needs its own decision.

### ES5 — Open tiles after reload (only if T0.3 > 5 s)

- [ ] T5.1 While a recorded-open tile live-bakes, keep its preview drawn (do not forget it until the live entities exist),
  so editing a tile never blanks it.

### ES6 — Reload share (optional, owner's call)

- [ ] T6.1 Time the terrain `[InitializeOnLoad]` static constructors and the `OnEnable` of terrain `[ExecuteAlways]`
  features across one reload (a Stopwatch per class behind `Log Load Times`; `TerrainRebakeGate.RememberSerializedState`
  serializes every feature with `EditorJsonUtility.ToJson`, so look there first). Report the terrain share of F9's 22.6 s.
  Fix only what is more than 0.5 s.

## 8. Acceptance (`_BigWorld`, Editor kept awake, dev machine)

- A1 After leaving Play, after a recompile, and after opening the scene, the Scene view shows no white hole in the
  terrain within **3 s** of the Editor's first frame. The time the reload itself takes is excluded and reported separately.
- A2 Warm cache: every tile is real ground within **20 s** of the first frame, for all three triggers.
- A3 Cold cache (one `[BakingVersion]` bumped): every tile is real ground within **90 s**, with the stand-in shown the whole
  time. For scale: 121 × 1.5 s spread over 4 workers ≈ 45 s.
- A4 Zero tiles abandoned. A slow tile arrives without the mouse moving.
- A5 The `[TerrainLoad]` per-tile lines show tiles arriving roughly nearest-to-camera first.
- A6 Play mode is unchanged: same SetPass and frame time on the `BigWorldCostProbe` default mix before and after
  (`Terrain.md`, "Big World performance run"), and no file outside `Editor/`, `Tests/` and `Vault/` changed in ES0-ES3.
- A7 The fixtures in `Assets/_Scripts/Tests/Terrain/` still pass (namespace `StitchPunk.Tests`, no category: run them by
  class name), plus the new fixture.

## 9. Recipes

- Tile import times from the worker logs (the F6 numbers):
  `awk '/Opening scene .Assets\/Terrain\//{match($0,/Assets\/Terrain\/[^ ]*\.unity/);s=substr($0,RSTART,RLENGTH)} /^Imported .GUID/{if(s!=""){match($0,/in [0-9.]+ seconds/);print substr($0,RSTART+3,RLENGTH-11),s;s=""}}' Logs/AssetImportWorkerHW*.log`
- Count abandoned previews: `grep -c "did not load within" Logs/Editor.log`. Use the project-relative log and check its
  mtime (root `CLAUDE.md`).
- Find what streams in a frame: `SceneSystem.GetSceneStreamingState(world.Unmanaged, sceneEntity)` per tile, from
  `execute_code`.

## 10. Log

- 2026-12-12 Spec written from the audit (findings F1-F9). Unity MCP was refused this session, so there is no live
  measurement yet; ES0 is the first job. Owner answers: §1.
- 2026-12-12 Built ES0 T0.1, ES1 T1.1-T1.2, ES2 T2.1-T2.3. Fixture 4/4, each test revert-to-fail checked (distance sort
  removed, slot check removed, timed-out tiles never re-asked, `NumberStyles.None`: all four failed, then green again).
  **Baseline (T0.2):** no live old-code run. The Editor compiled the new code on its first focus. The baseline is the
  old-code log: every TerrainWorld tile timed out on every reload (F5), about 8 min serial.
  **Two traps found while measuring, both fixed in the preview:**
  (1) After a reload, every request made before a scene's sections resolve is lost. That includes the
  auto-loaded `Strategic_*` chunks' own requests, so the stand-in never streamed in until something re-asked. The
  preview now re-asks them every poll until loaded.
  (2) An unfocused Editor ignores `QueuePlayerLoopUpdate`, so nothing streamed while the owner was tabbed away. The
  preview now calls `World.Update()` itself when `!InternalEditorUtility.isApplicationActive`. Running 8 updates per call
  inside a 20 ms budget made no difference (27.4 s vs 28.7 s), so it is back to one per call.
  **Numbers (T2.4), Editor unfocused + `BackgroundEditorPump`, times after the Editor's first frame:**
  - TerrainWorld (49 tiles), recompile, warm: stand-in 4.0 s, all tiles 7.7 s, 0 timeouts, strictly nearest first.
  - `_BigWorld` (121), recompile, warm: stand-in 7.9 s (A1 miss), all tiles 27.8 s (A2 miss). Reload itself
    13.5-14.2 s. Median 0.65 s per tile with 4 in flight. Every tile is deserialized from disk again after a domain
    reload, about 0.2 s of main-thread work each; tick count is not the limit. ES4 territory.
  - `_BigWorld`, Play exit: stand-in 0.26-0.97 s after `EnteredEditMode`, all tiles 8.4-10.8 s (A2 met). Before
    `EnteredEditMode`, Unity spends 10.4 s restoring the scene with the Scene view white (F10), so A1 fails on Play
    exit for a reason outside the preview.
  - `_BigWorld`, scene reopen: stand-in 0.56 s, all tiles 11.0 s (A2 met), after a 6.7 s blocking `OpenScene` (F10).
  - `_BigWorld` cold (today's PlayerCombat `[BakingVersion]` bumps): all tiles 229 s (A3 miss). 125 subscene imports,
    mean 3.5 s, 443 s of worker time on **2** import workers (not the 4 F6 assumed). Entities queues every subscene's
    import in hierarchy order as soon as the scene opens, so nearest-first cannot reorder imports: a tile 100 m away
    waited 99 s. Every tile with an artifact loaded in about 260 ms. The import worker count is an Editor
    Preferences setting (Asset Pipeline), so it is the owner's call; doubling it should roughly halve cold.
  - A4 met (0 abandoned; 67 cold timeouts all arrived later). A5 met. A6: no file outside `Editor/`, `Tests/`,
    `Vault/` changed (BigWorldCostProbe Play check not run). A7: the new fixture is green; the other Terrain fixtures
    were not re-run (no shared code touched).
  - Captures `Captures/TerrainEditorStreaming_2026-12-12/`: `03` = every closed tile unloaded, stand-in alone covers
    the view (ES1 works); `05` = after a Play exit, ground up.
  **Next, per ES-D6:** ES4 (per-tile load cost: the 43 MB `Tile_-5_-3` class of tiles), ES6 + F10 (scene load and
  reload share). ES3 is moot: Entities already requests every import at once.

## Open decisions

- [x] ES-D3 in-flight cap: 4.
- [ ] ES-D6 heightfield ground collider: only if ES4 shows the cook dominates, and then only with the equivalence check.
- [x] ES-D7 hold tile requests until the strategic chunks are loaded (or 5 s).
- [x] T3.1 cold warm-up: bigger in-flight cap, only if needed.
