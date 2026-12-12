---
title: Seamless Editor (how close to 1,000x faster can the edit loop get)
status: active
created: 2026-12-12
area: code
---

# Seamless Editor — spec

Status 2026-12-12: specced from measurements only, offline. The Editor was in use by another session, so every number
below comes from `Logs/Editor.log`, `Logs/Editor-prev.log`, the import-worker logs, `Library/Artifacts` and the
`TerrainEditorStreaming_System.md` runs earlier today. Nothing is built. Follows `TerrainEditorStreaming_System.md`
(ES0-ES2, commit `3d356f33`). Editor-only, like that spec: Play-mode game behaviour changes only where a decision below
says so.

## 1. The ask (owner, 2026-12-12)

> "Increase the speed of everything and make it feel more seamless by 1,000%. I'm looking for 1,000x that speed, if we
> can get it. See how close you can get, and if you can't, tell me the reasons why. Give me evidence."

"Everything" here means the waits in the edit loop on a world scene: a recompile, entering and leaving Play, opening a
scene, a cold re-import, and launching the Editor. Every number is measured on `_BigWorld` (121 tiles) unless it says
TerrainWorld (49 tiles).

## 2. The short answer

**1,000x is reachable for one thing: how long the Scene view stays empty after the Editor can draw again.** Today that
is 7.9 s (stand-in) and 27.8 s (real tiles) after a recompile. A renderer that never unloads the ground (SE1) would
draw it on the first frame, about 16-50 ms. That is roughly 500x-1,700x, depending on frame time.

**1,000x is not reachable for the total time from pressing save to seeing the change.** The best case is about
10x-20x. Unity's own fixed work costs more than the 1,000x budget, and none of it is our code:

| Wait (today, `_BigWorld`) | Today | 1,000x budget | Realistic floor after this spec | Gain | Why 1,000x is impossible |
|---|---|---|---|---|---|
| Ground on screen after the Editor's first frame (recompile) | 7.9 s stand-in, 27.8 s tiles | 28 ms | **1 frame (16-50 ms)** with SE1 | **~500x-1,700x** | Reachable. The floor is one rendered frame. |
| Save → ground drawn (recompile) | ~55 s (compile 1-32 s, domain reload 10-33 s, tiles 27.8 s) | 55 ms | **~4-6 s** | ~10x | Unity's Mono domain teardown and rebuild (`BeginReloadAssembly` + `LoadAllAssembliesAndSetupDomain`) cost **0.7 s at the very best and 3-6 s typically** across 40 logged reloads (§3.2), and the compiler (`bee`) never took under 0.7 s. That is 25x-100x the budget before any of our code runs. Only skipping the domain reload altogether (SE6, method-body hot reload) gets under it, and only for some edits. |
| Leave Play → ground drawn | 10.4 s scene restore + 8.4-10.8 s tiles | ~20 ms | **~0.5-2 s** if SE3 holds, else ~10 s | ~10x-40x | Leaving Play has to destroy the Play world and build the edit world. Unity reloads the scene from its backup (8.7-9.6 s integration today) unless scene reload is off, and whether "off" also skips the exit restore is unproven (P3). |
| Enter Play | 10.0-11.0 s scene backup load, then game streaming | ~10 ms | **~1 s** with SE3 | ~10x | Same scene-reload cost, plus the Play world's own startup, which this spec does not measure. |
| Open `_BigWorld` | 7.4 s blocking load (0.77 s deserialize + 6.66 s integration) + 11.0 s tiles | ~18 ms | **~1 s** + 1 frame | ~15x-20x | Deserializing the 1 MB scene alone takes 0.77 s, 40x the budget, and 126 SubScene objects still have to come up. |
| Cold re-import (any `[BakingVersion]` bump) | 229 s | 0.23 s | **~30-60 s** of full tiles, but SE1 shows real ground at once | ~4x-8x full, ~1,000x visible | 125 subscene imports at a 3.5 s mean is 443 s of work. Entities re-imports every subscene on any version bump (`TypeDependencyCache.cs:255-282`). Even 8 workers and 2x cheaper imports leave ~30 s. |
| Launch the Editor | not measured | — | — | — | SE1's preview has to load the ground meshes once per Editor session from 1.38 GB of tile YAML (§3.6). That cost is unknown until P6. |

So the plan is: **make the waits invisible where they cannot be made short.** Keep the real ground on screen through
every reload (SE1). Delete the integration cost that dominates scene open, Play enter and Play exit (SE2, SE3). Trim
what is ours in the domain reload (SE4). Make cold imports parallel and cheaper (SE5). Offer method-body hot reload as
the owner's call (SE6).

## 3. Evidence

### 3.1 What a recompile costs today (24 logged recompiles, two Editor logs)

Parsed from the `Tundra build success`, `Domain Reload Profiling` and `ImportOutOfDateAssets` blocks
(recipe §9). Values in seconds.

| Part | Min | Typical | Max | Ours? |
|---|---|---|---|---|
| Compile (`bee`, `Tundra build success`) | 0.7 | 6-11 | 31.9 | Partly: which assemblies a change touches |
| `BeginReloadAssembly` (incl. `CreateAndSetChildDomain` 0.6-4.8) | 0.37 | 3-5 | 10.1 | No (Unity/Mono) |
| `LoadAllAssembliesAndSetupDomain` | 0.31 | 0.6-2.1 | 12.4 | No |
| `ProcessInitializeOnLoadAttributes` | 1.6 | 2.3-5.5 | 8.2 | **Yes**: 58 `[InitializeOnLoad]` classes, 22 of them terrain (F9 of the streaming spec) |
| `ProcessInitializeOnLoadMethodAttributes` | 0.7 | 1.0-1.8 | 3.0 | Mostly packages |
| `AwakeInstancesAfterBackupRestoration` | 0.9 | 1.8 (TerrainWorld) / 4.5-5.8 (`_BigWorld`) | 11.5 | **Yes**: the scene's own objects waking up (§3.3) |
| Domain reload total | 8.6 | 10.4 (TerrainWorld) / 19-25 (`_BigWorld`) | 33.4 | |
| Tiles real after first frame (streaming spec) | — | 7.7 (TerrainWorld) / 27.8 (`_BigWorld`) | — | Yes |

The domain reload is 2x-3x slower with `_BigWorld` open than with TerrainWorld. The difference is almost all
`AwakeInstancesAfterBackupRestoration` and `ProcessInitializeOnLoadAttributes`, which scale with the open scene.

### 3.2 The floor we cannot go under

Across 40 logged reloads (both logs, Play-mode ones included), `BeginReloadAssembly` + `LoadAllAssembliesAndSetupDomain`
cost 0.7 s at the very best (0.37 + 0.31, small reloads) and 3-6 s typically, and `CreateAndSetChildDomain` alone
0.6-4.8 s in the recompiles. That is Unity tearing down and rebuilding the Mono scripting domain
(`Project Asset Count: scripts=2537`). No project code runs during it. While Unity runs on Mono domains (the
`CreateAndSetChildDomain` marker shows 6.5 does), every assembly change pays it. **Even the best case is ~13x the
whole 1,000x budget for a recompile (55 ms); the typical case is 55x-110x.**

### 3.3 Scene "integration" is the biggest cost we own

Unity logs every scene load as Deserialize + Integration:

| Load | Deserialize | Integration | Log line |
|---|---|---|---|
| `_BigWorld.unity`, opened | 767 ms | **6,657 ms** | `Editor.log` 62150 |
| `_BigWorld` backup, entering Play | — | **9,992 / 10,999 ms** | 57733, 59943 |
| `_BigWorld` backup, leaving Play | 16 ms | **8,752 / 9,620 ms** | 57828, 60038 |
| `TerrainWorld.unity`, opened | — | **328 ms** | 64099 |

Reading the file is not the problem. Waking its objects is. The scene is 1 MB of YAML with 1,553 objects:
- 157 `TerrainGeneratedMarker` (11 lines, no lifecycle code)
- 129 `TerrainPlateau` (`[ExecuteAlways]`; `OnEnable` calls `TerrainRebakeGate.RememberSerializedState`, which runs
  `EditorJsonUtility.ToJson` on the component and hashes it, then `RememberPoseAndTiles`)
- 126 `SubScene` (Entities: `OnEnable` sets up a scene entity and asset-dependency tracking per tile)
- 55 `SplineContainer` and 48 `TerrainPath` (`[ExecuteAlways]`, same `RememberSerializedState` in `OnEnable`)

*Hypothesis, not profiled:* `RememberSerializedState` on ~180 terrain features plus 126 SubScene `OnEnable`s make up
most of the 6.7-11 s. P1 profiles it. The same work shows up a third time inside every domain reload as
`AwakeInstancesAfterBackupRestoration` (4.5-11.5 s with `_BigWorld` open), so one fix lands in three places.

### 3.4 Why leaving Play is white for 10 s

On a Play exit today, `ExitingPlayMode` fired at 09:41:47.785 and `EnteredEditMode` at 09:41:58.236: **10.4 s**.
The log shows that gap is the backup-scene integration (9,620 ms). Captures
`Captures/TerrainEditorStreaming_2026-12-12/04`, `06` and `07` are white and fall inside it. `05` is taken after it,
with ground up. The edit world does not exist during the gap, so no edit-mode code (stand-in, preview, anything built
on Entities) can draw. `ProjectSettings/EditorSettings.asset` has `m_EnterPlayModeOptionsEnabled: 1`,
`m_EnterPlayModeOptions: 1`: **domain reload on Play is already off, scene reload is still on.** The log confirms it
("Entering Playmode with Reload Domain disabled", then `Loaded scene 'Temp/__Backupscenes/0.backup'`).

### 3.5 Why tiles take 0.2 s each after a recompile but not after a Play exit

Same 121 tiles, same machine, same day:
- After a recompile: 27.8 s, median 0.65 s per tile, 172 editor ticks.
- After a Play exit: 8.4 s, 581 ticks.
- After a scene reopen: 11.0 s.

Ticking the world 8x per editor update changed nothing (27.4 s vs 28.7 s), so tick count is not the limit. After a
Play exit the tiles' Unity objects are still loaded. After a domain reload they are read from disk again (`Unloading
695 unused Assets / (130.0 MB)` appears after the world teardown). Each tile's baked output is ~2 MB: the 125 cold
imports wrote 257 MB to `Library/Artifacts`, p90 2.8 MB, max 5.7 MB. *Hypothesis:* the 0.2 s is main-thread
integration of each tile's object references (meshes up to 112,753 vertices, materials, the mesh collider blob), plus
a full Scene-view repaint per editor update (`TerrainClosedTilePreview` calls `SceneView.RepaintAll()` every update
while streaming). P5 profiles one tile load.

### 3.6 Where the ground could come from without Entities

Every tile already stores its ground as a plain Unity `Mesh` sub-asset (`TerrainMesh`, and `TerraceWallsMesh` on cliff
tiles) inside `Assets/Terrain/<World>/Tile_x_z/Tile_x_z_Data.asset`. Each tile has its own `M_Ground_Tile_x_z.mat`.
These are **source assets**: drawing them needs no subscene import, so they work on a cold cache too. They are YAML:
1.38 GB for the 121 `_BigWorld` tiles (`Tile_0_0_Data.asset` is 51,220 lines, the worst tile 43 MB). Loading them once
per Editor session is SE1's only real cost (P6). Native Unity objects outlive a domain reload unless
`Resources.UnloadUnusedAssets` collects them after it. `HideFlags.DontUnloadUnusedAsset` stops that, and an object's
id can be kept in `SessionState` across the reload. *Verified only as documented Unity behaviour, not in this
project; P2 checks it.*

### 3.7 Cold imports

From `TerrainEditorStreaming_System.md` §10, measured today:
- 125 `_BigWorld` subscene imports, mean 3.5 s, 443 s of worker time.
- Only **2** import workers active (`AssetImportWorkerHW2/HW3`). The machine has 20 logical cores.
- Entities queues every subscene import in hierarchy order the moment the scene opens.
- Any `[BakingVersion]` bump anywhere re-imports every subscene (Entities hashes all of them into one global
  dependency).

`AssetDatabase.DesiredWorkerCount` / `ForceToDesiredWorkerCount` exist in this Editor's `UnityEditor.CoreModule.dll`,
so the worker count can be read and set from code (P4).

## 4. Decisions (SE-D*)

- **SE-D1 The headline metric is "white time".** That means the time the Scene view shows no ground while the Editor
  is responsive, after any trigger. It is the metric where 1,000x is physically possible, and it is what the owner
  described ("staring at empty white"). Two side metrics are reported alongside: frozen time (Editor not responding)
  and full-fidelity time (every tile is a real Entities tile).
- **SE-D2 Never unload what is on screen.** SE1 draws each closed tile's real ground (`TerrainMesh` +
  `TerraceWallsMesh` + `M_Ground_Tile_*`) straight from the source assets. It keeps them alive across domain reloads
  and Play round trips, and stops drawing a tile the moment its Entities tile is drawn (the residency
  `TerrainEditorTileResidency` already publishes). Props, trees and grass still come from Entities and the strategic
  layer. ← DECISION: is ground + cliffs on screen at once (props popping in over ~10-30 s) "seamless enough", or must
  props be in the preview too? Recommend ground + cliffs first: that is the white. Props as preview meshes multiply the
  memory and draw cost.
- **SE-D3 Memory budget for SE1.** `_BigWorld` ground meshes held resident: estimated 0.3-0.8 GB of CPU+GPU memory,
  unmeasured (P2 measures it). ← DECISION: accept up to 1 GB on the dev machine, or build a decimated preview mesh per
  tile (smaller, but a second asset to keep in step, and the handover would show a visible change)? Recommend full
  meshes if P2 measures under 1 GB.
- **SE-D4 Scene reload on Play.** Turning it off (`EnterPlayModeOptions.DisableDomainReload | DisableSceneReload`)
  saves 10-11 s on enter and possibly 8.7-9.6 s on exit (P3). Risk: game code that assumes a freshly loaded scene on
  every Play (MonoBehaviour `Awake`/`Start` state, static caches) would keep stale state from the last session.
  ← DECISION (owner): try it after P3 shows the gain and a Play-mode smoke check (CampLoop + `_BigWorld`) passes, or
  keep scene reload? Recommend try, reversible in one setting.
- **SE-D5 Import worker count.** A per-machine Editor setting, not a project file. ← DECISION (owner): raise it to 8
  for this machine (P4 measures the cold gain first)? Recommend yes if P4 shows at least 2x.
- **SE-D6 Method-body hot reload.** Third-party tools patch changed method bodies into the running domain, so no
  domain reload happens. Candidates to evaluate: the open-source FastScriptReload, and the commercial Hot Reload for
  Unity. Compatibility with Entities source generators, Burst and `ISystem` is unverified for Unity 6.5. It is the only
  way under the ~3.4 s floor in §3.2. ← DECISION (owner): spend one spike (SE6) on it, or skip? It adds a dependency
  and a second edit model ("some edits hot-patch, some reload") to learn.
- **SE-D7 Measure before fixing (carried from ES-D6).** SE2, SE4 and SE5 act only on the cost their probe measured
  largest. Nothing is optimised on a hypothesis.

## 5. Skills Needed

None of the `dots-*` scaffolds: no system, component, baker or group is added. Editor code in
`StitchPunk.Editor.Terrain` (SE1, SE2) and `Assets/_Scripts/MonoBehaviours/Terrain/` (SE2, `OnEnable` paths). Fixtures
follow `dots-test` conventions. SE1 touches rendering: read `Vault/Code/Shaders.md` for `PaintedGround`'s keywords
before drawing it outside Entities Graphics.

## 6. File manifest (expected; probes may change it)

| File | Change | Phase |
|---|---|---|
| `Assets/_Scripts/Editor/Terrain/TerrainEditorGroundPreview.cs` (new) | Keeps every closed tile's ground meshes + material alive (`DontUnloadUnusedAsset`, ids in `SessionState`), draws the ones not yet resident via `RenderPipelineManager.beginCameraRendering` for Scene-view cameras, hands over per tile | SE1 |
| `Assets/_Scripts/Editor/Terrain/TerrainClosedTilePreview.cs` | Tells the ground preview which tiles are drawn; repaint on the poll instead of every update if P5 says so | SE1 |
| `Assets/_Scripts/Editor/Terrain/TerrainRebakeGate.cs` + `MonoBehaviours/Terrain/TerrainPlateau.cs`, `TerrainPath.cs` (and any other P1 names) | Remove or defer the `OnEnable` cost P1 measures | SE2 |
| `ProjectSettings/EditorSettings.asset` | `m_EnterPlayModeOptions: 3` only if SE-D4 says so | SE3 |
| `Assets/_Scripts/Editor/Terrain/TerrainLoadTimer.cs` | white-time metric per trigger: first frame with no ground → first frame with ground | SE0 |
| `Assets/_Scripts/Tests/Terrain/TerrainEditorGroundPreviewTests.cs` (new) | Handover rule: a resident tile is never drawn twice; a closed tile with no resident entity is always drawn | SE1 |
| `Vault/Code/Terrain.md`, `Vault/Code/Gotchas.md`, `Vault/Code/Editor.md` | Traps found by the probes | close |

## 7. Phases

Protocol as `TerrainEditorStreaming_System.md` §7: the parent runs every probe and Editor measurement (subagents never
touch `mcp__UnityMCP__*`). Workers get at most two files and run `python Tools/devloop/devloop.py gate
StitchPunk.Editor.Terrain` before reporting. **Never bring Unity to the front.** Call
`BackgroundEditorPump.KeepAwakeForMinutes(30)` before any timing. Check `ListAgents` and agree Editor time with any
busy peer first: the PlayerCombat session shared the Editor today.

### SE0 — Probes (parent only, Editor, ~1 hour; nothing is built until these are recorded in §10)

- [ ] P1 Profile one `_BigWorld` `OpenScene`. Use `manage_profiler` (UnityMCP `profiling` group): start a capture,
  `EditorSceneManager.OpenScene`, stop, list the top markers under the load by self time. Fallback: a temporary
  `Stopwatch` sum around `RememberSerializedState` and around `TerrainPlateau.OnEnable` / `TerrainPath.OnEnable`,
  printed once behind `Log Load Times`, then removed. Record the share of the 6.7 s that is `SubScene.OnEnable`, terrain
  `OnEnable`, `ToJson`, and everything else.
- [ ] P2 Persistent mesh across a domain reload. Load `Tile_0_0_Data.asset`'s `TerrainMesh`, set
  `hideFlags |= DontUnloadUnusedAsset`, put `GetEntityId()` in `SessionState` (Unity 6.5 dropped `GetInstanceID`, see
  memory `reference_unity65_getinstanceid_removed`), recompile. After the reload, resolve the id
  (`EditorUtility.EntityIdToObject`, check its signature in the Editor DLL first), check `vertexCount`, and time the
  resolve. Then draw it once with `Graphics.RenderMesh` from `RenderPipelineManager.beginCameraRendering` with
  `M_Ground_Tile_0_0` and capture the Scene view. Also load all 121 `_BigWorld` ground meshes and read
  `Profiler.GetRuntimeMemorySizeLong` for each, for SE-D3.
- [ ] P3 Scene reload off. In `execute_code`, set `EditorSettings.enterPlayModeOptions = DisableDomainReload |
  DisableSceneReload`, enter and leave Play on `_BigWorld` twice, and record `ExitingPlayMode` → `EnteredEditMode` and
  enter time. Check whether `Loaded scene 'Temp/__Backupscenes/0.backup'` still appears on exit. **Restore the
  setting to 1 afterwards** (it is a project file: `git diff ProjectSettings/` must be clean).
- [ ] P4 Read `AssetDatabase.DesiredWorkerCount`. With the owner's OK only (SE-D5), set 8 +
  `ForceToDesiredWorkerCount()`, bump one terrain `[BakingVersion]`, time the cold `_BigWorld` open, revert the bump,
  restore the count.
- [ ] P5 Profile one tile load after a recompile: capture the frames between a tile's request and its `IsSceneLoaded`,
  and list the top main-thread markers. Separately, rerun the recompile measurement with `SceneView.RepaintAll()` moved
  to the 0.25 s poll and compare 27.8 s.
- [ ] P6 Time `AssetDatabase.LoadAssetAtPath<TerrainTileData>` for `Tile_-5_-3` (43 MB) and `Tile_0_0` after
  `Resources.UnloadUnusedAssets()`, and extrapolate the per-session cost of loading all 121 for SE1.

### SE1 — Never white (white time → one frame)

- [ ] T1.1 `TerrainEditorGroundPreview` per §6 and SE-D2, built on P2's verified recipe. Draw order: the preview only
  draws tiles the residency marks not drawn, so a tile is never doubled and nothing z-fights. Strategic stand-in stays
  as the fallback while the preview's own assets load (first open in a session).
- [ ] T1.2 Fixture for the handover rule (pure C#, like `TerrainClosedTilePreviewQueue`). Revert-to-fail each test.
- [ ] T1.3 Measure white time for recompile, Play exit, scene open and a cold open. Target: ground on the first frame
  the Scene view draws after each trigger. Captures at the first and second responsive frame for each.
- [ ] T1.4 ⏸ owner checkpoint: does ground + cliffs with props arriving later read as seamless (SE-D2)?

### SE2 — Scene integration (6.7-11 s → under 1 s)

- [ ] T2.1 Fix the largest P1 cost only. If it is `RememberSerializedState`: the gate needs a baseline before the
  first real edit, or that edit's `OnValidate` counts as "first sight" and silently skips its rebake (`Terrain.md`,
  "Startup rebake gate"). So the baseline cannot just be dropped. Options: compute it lazily over the next editor
  updates (bounded per update), or hash a cheaper field subset. ← DECISION on the approach once P1 shows the share.
  If it is `SubScene.OnEnable` (Entities package code): fewer SubScene objects (one per region of tiles) is the only
  lever, and it changes streaming granularity in Play. That needs its own spec and an owner call.
- [ ] T2.2 Re-measure `OpenScene`, Play enter/exit integration and `AwakeInstancesAfterBackupRestoration`.

### SE3 — Play round trip (only if P3 shows the gain and SE-D4 says try)

- [ ] T3.1 Set `m_EnterPlayModeOptions: 3`. Smoke check Play in CampLoop and `_BigWorld`: the player spawns, AI
  runs, and a second Play behaves like the first. Record anything that kept stale state; fix it or revert the setting.

### SE4 — Domain reload share we own

- [ ] T4.1 = streaming spec ES6 T6.1: a `Stopwatch` per terrain `[InitializeOnLoad]` static constructor, behind
  `Log Load Times`. Fix only classes over 0.2 s (several are probably menu and pref registration that can go lazy).
  The expected ceiling is ~2-5 s off a 19-25 s reload. SE2 removes the scene part of `AwakeInstances…`.

### SE5 — Cold import (only after SE1 makes cold look seamless; then it is about full fidelity)

- [ ] T5.1 Worker count per SE-D5 / P4.
- [ ] T5.2 = streaming spec ES4: per-tile import cost (YAML parse vs the 100k-vertex mesh-collider cook), acting on
  the larger. LT-D6 (no project-wide binary serialization) still stands; a per-asset binary sidecar would be a new
  owner decision.

### SE6 — Hot reload spike (only if SE-D6 says spend it)

- [ ] T6.1 In a git worktree, install one candidate. Edit a method body in a terrain editor class, an `ISystem`
  `OnUpdate` (Burst on and off) and a MonoBehaviour. Record which patch without a domain reload, the edit-to-effect
  time, and anything that breaks. Report only; adoption is a separate owner call.

## 8. Acceptance (`_BigWorld`, Editor kept awake, dev machine)

- S1 White time ≤ **1 rendered frame** after the Editor is responsive again, for recompile, Play exit and scene open,
  warm cache, within an Editor session (SE1). This is the 1,000x line.
- S2 White time ≤ 1 frame on a cold cache too (SE1 draws source assets, so it needs no import).
- S3 `_BigWorld` `OpenScene` ≤ **1.5 s** (from 7.4 s; 0.77 s of it is deserializing) and Play-exit integration ≤ 1 s (from 8.7-9.6 s) (SE2, SE3).
- S4 Domain reload with `_BigWorld` open ≤ **12 s** (from 19-25 s), compile excluded (SE2 + SE4).
- S5 Full-fidelity cold `_BigWorld` ≤ **60 s** (from 229 s) (SE5).
- S6 Play mode unchanged unless SE-D4 was taken, and then the T3.1 smoke check is recorded.

## 9. Recipes

- Recompile breakdown table (§3.1):
  `awk '/Tundra build success/{match($0,/\(([0-9.]+) seconds/,m);bee=m[1]} /^Domain Reload Profiling:/{dr=$4} /AwakeInstancesAfterBackupRestoration/{match($0,/\(([0-9]+)ms/,m);aw=m[1]} /ProcessInitializeOnLoadAttributes \(/{match($0,/\(([0-9]+)ms/,m);iol=m[1]} /ImportOutOfDateAssets:/{if(dr!=""){print bee, dr, iol, aw; dr=""}}' Logs/Editor.log`
- Scene integration per load: `grep -n "Loaded scene\|Integration:" Logs/Editor.log`
- Play-exit gap: hook `playModeStateChanged` from `execute_code` and write `DateTime.Now` for `ExitingPlayMode` and
  `EnteredEditMode` into `SessionState` (as done 2026-12-12).
- Artifact sizes for an import window: `find Library/Artifacts -type f -newermt "<start>" ! -newermt "<end>" -printf "%s\n"`

## 10. Log

- 2026-12-12 Spec written from offline evidence (§3) while the Editor was in use by the PlayerCombat session.
  Nothing built, no probe run yet. SE0 is the first job.

## Open decisions

- [ ] SE-D2 ground + cliffs only in the preview (recommended), or props too.
- [ ] SE-D3 memory: full meshes up to 1 GB (recommended if P2 measures under), or decimated preview meshes.
- [ ] SE-D4 scene reload off on Play: try after P3 + smoke check (recommended), or keep.
- [ ] SE-D5 import workers to 8 on this machine if P4 shows ≥ 2x (recommended).
- [ ] SE-D6 hot reload spike: spend one (owner's call; no recommendation without the spike).
- [ ] T2.1 approach for the rebake-gate baseline, once P1 shows its share.
