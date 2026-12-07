---
status: RUN CLOSED 2026-12-06 (ledger entry 9). Switch and PC far-view targets met; open: default-zoom triangles on Switch, mid-zoom draws, tile-load hitches, L4 units. Written 2026-12-06 from the owner's direction after the Big World Test Phase 0. One goal only (section 1).
start prompt: Spencer/Prompt_BigWorld_Performance_Run.md
ledger: Tasks/Plans/BigWorldPerformance_Run_Ledger.md (append only; resume from its last two entries)
parent spec: Tasks/Plans/BigWorldTest_System.md (decisions BW-D1 to BW-D14; its section 9 is the baseline)
captures: Tasks/Captures/BigWorldPerf_<date>/NN_<what_it_shows>.png
names verified against: main at 7c1660c1 (2026-12-06). If a name has drifted, grep and note it in the ledger.
---

# Big World performance run

## 1. The one goal

Owner, 2026-12-06:

> I want to set this up in a new session with the sole goal of making it performant but visually still good to look at with
> a clean transition between zoomed in and out. For now let's fade units when they get too far.

And the same day, after the baseline:

> The goal is still switch, so keep that in mind. Understand if something is so small from far away no reason to render. But
> this view still needs to look nice and be performant. It will be one of the main ways the player will move through the world

Three things follow, and they outrank everything below where they conflict:
- **The Switch tier is the pass mark** (answers BW-Q3). Every measurement is taken with the Switch profile active first, PC second.
- **The zoomed-out view is a main way of playing, not a map screen.** It gets the same care as the close view: it is judged at
  the speed the player travels in it, for minutes at a time, not as a still.
- **Nothing too small to see is drawn.** Size on screen decides, not kind: a tree, a prop, a unit part or a shadow that covers
  less than a pixel or two at the current zoom is not rendered, and it leaves by fading, never by popping.

So, on the 11 x 11 test world `_BigWorld`:
1. **Performant**: the counted costs in section 3 meet their targets at default zoom, at full zoom-out and through the zoom.
2. **Still good to look at**: every saving is judged by a capture pair; a saving that makes the far view read worse is not taken
   without saying so plainly in the ledger.
3. **A clean transition**: zooming in and out shows no pop, no flicker, no shadow jump, no unit or tree appearing at once.

Nothing else is in this run. Not in it: the sea, the horizon ridge, the camera limit (they wait for the owner's answers BW-Q1 and
BW-Q4), new biomes, editor work. If a task does not make the big world cheaper or its zoom cleaner, it is out.

## 2. Rules

- **Measure first, every time.** No lever is built on a guess. The run's history has two wrong guesses already (the far-view cost
  was resident tiles and loose decals, not the carpet; the straight biome border was a draw fault, not generation).
- **Counts are the truth, Editor frame time is not.** SetPass, draw calls, triangles, vertices, entity count, graphics memory.
  Editor frame times include Editor-only work (the Entities Hierarchy window was 28 ms of a 70 ms frame): close that window, and
  report frame time only as a secondary number.
- **Tiers** as in `CLAUDE.md`: the session is the director and the only caller of Unity MCP; code goes to `worker` agents (one or two
  named files, a pasted brief), checks to `verifier`. A worker on the trunk checkout can run `devloop.py gate game`; a worktree cannot.
- **No owner checkpoints.** Take the default here, log it in the ledger as "decided in place of an owner call", keep going. If a
  lever cannot pass its proof after three honest attempts, log what was tried, park it, go on.
- **The owner is remote.** `Tools/devloop/unity_focus.ps1` before anything that needs the Editor to tick; no `.cs` edits during play;
  never run a player build. Restart the Editor before a long build if it has been open all day (it reached 69 GB on 2026-12-06;
  exit with `EditorApplication.Exit(0)` only when nothing is unsaved, relaunch `Unity.exe -projectPath`).
- **Other worlds must not change.** RandomWorld holds the owner's hand edits: never rebuild it. Every lever is either gated on zoom
  mix, on a `TerrainPlatformProfile` value, or proven look-neutral at default zoom by a capture pair in `GrassSandbox` and `BiomeWorld`.
- Commit by path, push after each lever that passes; check `git diff --cached` first. `_BigWorld` is git-ignored: never add it.
- `ListAgents` first: a peer session may ask for Editor slots; agree them by message and hand back clean.

## 3. Baseline and targets

Baseline (2026-12-06, dev PC, Editor play, 1920 x 1080, focus at the world centre; `BigWorldTest_System.md` section 9):

| View | SetPass | Draw calls | Triangles | Entities |
|---|---|---|---|---|
| Default zoom | 77 | 341 | 0.79 M | 18 k |
| Full zoom-out | 95 to 110 | 1,800 to 2,025 | 12 to 15 M | 81 to 87 k |
| Full zoom-out, sun shadows off | 58 | 855 | 3.0 M | 81 k |

**What the Switch tier changes (read this before measuring).** `TerrainPlatformProfile` for Switch sets `maxVisualLoadRadiusTiles`
to 1 (PC: 3), so zoomed out the Switch shows the real 3 x 3 and the STAND-IN for everything else: the far view on Switch is
mostly the stand-in. It also sets a 1,500 m shadow reach, a 1,024 px stand-in texture and 24 MB for the whole far layer, 30,000
ground vertices a tile, 150 interactable props a tile, 200 grass chunks at 3 cards a square metre, and a 33.3 ms frame. The
baseline above was taken on the PC tier (49 real tiles in view) and so over-states the Switch's triangle count and
under-states its real problem: on Switch the stand-in has to look good on its own, with trees, fields, roads and shadows that
read, because that is what the player travels over. Nobody has looked at that view yet. Step 0 measures and captures it.

Targets for this run (decided in place of an owner call: real Switch hardware cannot be measured here, so these are counts
chosen for a 33.3 ms frame on that class of machine; say so in the report, and treat them as a first guess to tighten):

| View | SetPass | Draw calls | Triangles |
|---|---|---|---|
| Default zoom | no worse than 77 | no worse than 341 | no worse than 0.79 M |
| Full zoom-out, shadows on, PC tier | 80 or less | 600 or less | 4 M or less |
| Full zoom-out, shadows on, **Switch tier** | 60 or less | 300 or less | 1.5 M or less |
| Default zoom, **Switch tier** | measure first, then no worse | | 0.5 M or less |
| Anywhere in the zoom (mix 0 to 1, sampled every 0.1) | never above the full zoom-out target by more than a quarter | | |

And two that have no baseline yet and must be measured in step 0: the worst frame while a tile streams in during a crossing
(budget `maxTileLoadMainThreadMilliseconds`: 5 ms on PC), and the cost of a crowd (see lever L4).

## 4. Step 0: a harness, then the missing baselines

Phase 0's probes were hand-typed snippets. Build the two tools first, so every later number is one call:

- **`BigWorldCostProbe`** (`Assets/_Scripts/Editor/Terrain/BigWorld/`, Editor, play mode): `Begin(label)` samples N frames after a
  settle, at a list of zoom mixes (0, 0.1 ... 1), and writes one row per mix to `Tasks/Captures/BigWorldPerf_<date>/<label>.tsv` plus a
  screenshot per mix: SetPass, draw calls, triangles, vertices (from `UnityEditor.UnityStats`), entity count, loaded tile count
  (`TerrainTileEntry` buffer, `TerrainTileState.Loaded`), graphics memory, median and 95th percentile frame time. It also splits
  the far view once: sun shadows on and off, real tiles hidden and shown, so each row says what the shadow pass alone costs.
- **`BigWorldZoomStrip`**: drives `StrategicZoomState` from mix 0 to 1 and back in fixed steps with a fixed time step, captures
  every step, and reports the largest frame-to-frame image difference outside the expected smooth change (`Tools/devloop/capture_diff.py`
  on neighbouring frames). A pop shows as one step whose difference is several times its neighbours'. This is the proof for "clean
  transition"; the strip is also assembled into a contact sheet (`Tools/devloop/contact_sheet.py`) for the director to look at.
- **Moving the player.** Setting the player entity's `LocalTransform` does not work (it returns to the origin: something else owns
  its position). Find what does (grep the player's hybrid bridge in `MonoBehaviours/`), or drive the caravan (the Terrain note has
  the recipe: enable `DrivingCaravan` on the player, `CaravanDriving` on and `CaravanParked` off on the caravan). The crossing
  measurement needs one of them.
- **Switch tier first.** Find how the active tier is chosen (`TerrainPlatformProfile.Active` loads a Resources asset; there is a
  per-tier factory in the same file) and make the probe able to run the same measurement under the Switch, Deck and PC
  profiles in one go, restoring the tier afterwards. Capture the Switch far view at full zoom-out from the centre and while
  moving: that picture, not the PC one, is what the look gate judges.
- Then record: the per-mix table, the shadow split, a crossing of at least six tiles with the worst frame per tile load, and
  a crowd baseline (spawn a few hundred citizens through an existing `UnitSpawner` or spawn marker near the camp and outside the
  3 x 3).

## 5. Levers, in the order the numbers suggest

**Order on the Switch tier:** the stand-in comes first there (L3, then L2's far-ring half), because with a view radius of 1
the stand-in IS the far view; L1 still matters (the 3 x 3 casts into every cascade) but is a smaller share than on PC. Decide
the order from the step 0 Switch numbers, not from the PC baseline.

**The size rule (owner):** every kind of thing gets a screen-size cut-off, expressed once (projected size in pixels at the
current camera distance and field of view), not a hand-typed distance per kind. Below the cut-off it fades out and is not
submitted at all; the stand-in carries its colour or silhouette if it matters to the picture (a forest must still read as a
forest when its trees are gone).

Each lever: measure what it should save, build it, re-measure, capture pair at default zoom (must be unchanged) and at full
zoom-out (judge the look), zoom strip (no new pop), ledger row. Stop a lever when its measured saving is nil.

- **L1 Far-view shadow cap (BW-D14; the owner said "cap shadows").** Baseline says the shadow pass is about four fifths of the
  far-view geometry. Owner files: `MonoBehaviours/ZoomedShadowRange.cs` (grows the URP shadow distance to 2.4 x the camera
  distance, capped by `TerrainPlatformProfile.maxZoomedShadowDistanceMetres`), `MonoBehaviours/StrategicRigDriver.cs`,
  `Editor/Terrain/Strategic/TerrainStrategicBaker.cs` (the stand-in already casts hill shadows), `Data/Terrain/StrategicZoomProfile.cs`.
  First find out WHO casts: split the shadow pass by caster (real ground tiles, cliff walls, trees and props, the stand-in). Then
  the design, in order of preference: (a) past a zoom mix the real ground and walls stop casting and the stand-in's hill shadows
  carry the view; (b) trees cast a blob shadow baked into the stand-in instead of real geometry; (c) fewer or shorter cascades
  when zoomed out. The handover must be invisible in the zoom strip: shadows may soften, they may not jump. Remember the older
  owner call that shadows stay on all the way out (`Terrain.md`, "dark filter dropping from above"): capping is not removing.
  **Two sweeps already run (2026-12-06, full zoom-out at the centre, captures `Tasks/Captures/BigWorldTest_2026-12-06/10_*` and `11_*`):**

  | Shadow reach cap (`maxZoomedShadowDistanceMetres`) | Triangles | Draw calls |
  |---|---|---|
  | 2,500 m (today; the rig asks for 2,160 m) | 14.7 M | 1,640 |
  | 1,500 m | 12.6 M | 1,606 |
  | 1,250 m | 11.3 M | 1,542 |
  | 1,050 m (the far half of the view has no shadows) | 9.9 M | 1,393 |

  | Cascades (reach 2,160 m) | Triangles | Draw calls |
  |---|---|---|
  | 4 (today) | 14.7 M | 1,642 |
  | 2 | 9.7 M | 1,374 |
  | 1 | 8.3 M | 1,214 |
  | sun shadows off | 3.0 M | 855 |

  Reading: neither a shorter reach nor fewer cascades gets near the 4 M target. Even ONE cascade draws about 5.3 M triangles
  of casters, so the cost is what casts (real ground, walls and trees across the whole view ring), not how the shadow map is
  split. Design (a) or (b), removing or replacing the casters, is the lever; (c) is a helper worth about a third. The look of
  each setting is in the captures and has not been judged.
- **L2 What is drawn in the far view that cannot be seen.** Entities go from 18 k to 81-87 k on zooming out, and 855 draws remain
  with shadows off. Count by kind (props, trees, decals, edge tufts, walls, water, ribbons) at full zoom-out and cut what is
  smaller than a pixel or two: per-kind draw distance tied to zoom (`StrategicZoomProfile.scatterDistanceMultiplier` exists), tree
  cards merged per tile for the far ring, small dressing dropped. Trees must not pop: fade by the same dither the stand-in uses.
- **L3 The stand-in must look good on its own, then the view ring shrinks to it.** On Switch the ring is already 1. What the
  stand-in lacks today (no trees, no props, a 4 m mesh, its own shadow rules) is what the Switch player would see across most
  of the screen. Bake what reads from far into it: forest canopy and tree silhouettes as cards or a canopy layer (BW-D11), field
  rows and wheat tone, roads and rail, water, cliff lines, landmark shapes, and soft baked shadow under trees and cliffs. Check
  the far layer against `maxStrategicLayerMegabytes` (24 MB on Switch) and `strategicTextureSizePixels` (1,024). Then, on PC:
- **L3b The view ring itself.** `visualLoadRadiusTiles` (profile curve, capped by `maxVisualLoadRadiusTiles`: 3 on PC) decides how
  many real tiles are shown zoomed out; the stand-in exists so that fewer are needed. Measure the far view at radius 3, 2 and 1
  with the stand-in filling the rest, and take the smallest radius whose handover the zoom strip cannot see. If the stand-in's
  look is what forces a large radius (ground detail, missing trees), fix the stand-in, not the radius.
- **L4 Units fade when far (BW-D8, BW-D9, BW-D10; the owner said "for now let's fade units when they get too far").** Only after
  the crowd baseline says what a far unit costs. A drawn unit outside the 3 x 3: fades out with distance (dither, no pop), no
  face or small-part updates, no shadow, no health bar; body animation at a reduced rate. One `UnitDetailTier` component written
  by one system in `TerrainSystemGroup` after `AbstractTransitionSystem`; the animation toolkit learns only a toolkit-side
  `AnimationDetailLevel` (the package must not name game types). Read `Systems_Animation.md` and `Systems_AI.md` before touching either.
- **L5 The zoom itself.** Whatever the strip shows: a pop at the stand-in handover, grass ring edges, outline passes switching,
  depth of field stepping, the 4 x time scale kicking in. Each one is a named defect with a before and after strip.
- **L6 Only if the numbers ask for it:** texture mip streaming (graphics memory was 1.06 to 1.48 GB, not a limit on PC; check the
  Switch budget of 96 MB resident terrain for nine tiles before deciding), tile mesh weight (cliff relief grid, 53 k vertices
  against a 30 k Switch target: a look trade the owner has not made).

## 6. Proof at the close

- The section 3 table again, before and after, from the harness.
- One zoom strip contact sheet before the run and one after, same world, same focus, same time of day.
- Capture pairs at default zoom in `GrassSandbox` and `BiomeWorld`: unchanged.
- The closing report in the ledger and to the owner: what was cut and what it saved, every decision taken in place of an owner
  call, what looks different and whether it is better or worse, what only the owner's eyes can judge, what is still over target.
- Update `Memories/Code/Terrain.md` with what was learnt and the harness recipe; retire nothing (the parent spec stays open).

## 7. Known traps (from the Terrain note; do not rediscover)

- A capture right after a rebuild, a scene open or a shader change can be empty, cyan or black: render or capture again in a
  later call; set `ShaderUtil.allowAsyncCompilation = false` first.
- `execute_code` is CodeDom C# 6; a snippet that fails to compile can return `success:false` with no text: cut it down. Reflection
  on non-public members needs `safety_checks: false`. `ref` parameters for `in` methods.
- A world build blocks the Editor (39.6 min for 121 tiles) and must be queued with `EditorApplication.delayCall` and polled through
  a `SessionState` key. Do not rebuild `_BigWorld` unless a lever changes baked data; re-bake only what changed
  (`TerrainStrategicBaker.RebakeStrategicLayerOfOpenWorldReport()` for the stand-in).
- If `_BigWorld` is missing (it is git-ignored): build it from `execute_code` with a `TerrainTestWorldBuilder.TerrainWorldBuildTarget`
  (scene `Assets/Scenes/_BigWorld.unity`, folder `Assets/Terrain/_BigWorld`, subscene `_BigWorld_Sub` at
  `Assets/Scenes/SubScenes/_BigWorld_Sub.unity`) and `TerrainRandomWorldBuilder.BuildWorldOfBiomes(target, 11, 20261206, null)`.
- The zoomed-out view runs at 4 x time scale; a paused game runs no fixed step, so nothing streams while paused.
- Entities Graphics: a renderer toggled from a script does not reach subscene batches; a material property set on a shared
  material does. A global shader property declared as a material property breaks batching and draws pink.
