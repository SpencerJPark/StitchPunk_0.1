---
status: checked 2026-12-14. Phase 0 DONE (section 9). The performance runs (`Archive/Specs/BigWorldPerformance_Run.md`, `FrameTimePass2_Run.md`) built the BW-D14 shadow cap, the BW-D8 unit fade (as `UnitBodyLodSystem`, not `UnitDetailTier`) and BW-D11 far props; BW-D12 mips dropped. Phases 1 and 2 code BUILT and fixture-proven 2026-12-14 on branch `spec/pbc-bw` (BW-Q1 today's rig, BW-Q4 ridge plus backdrop): Editor gate 22/22 (`StrategicFocusLimitTests` 7, `TerrainProceduralGeneratorTests` 15), every new test failed under a revert mutant. Merged to main 2026-12-14. Proof 5.1 RUN 2026-12-14 (world rebuilt in 32.5 min, sea level -15.78 m): all 72 edge samples 0 magenta; the probe reports FAIL only because two samples at the world centre see two root `Quad` objects with no material (Unity's magenta error colour) in `_BigWorld`, not a void (section 11). OWED: remove or fix those quads and re-run the probe for a clean PASS; owner items: sea and backdrop art (both placeholders), a look pass. Sea floor as a nav wall (Q-SEA) and no trees below sea level (Q-TREE) built and fixture-proven on `spec/pbc-sea` 2026-12-14 (Editor gate 22/22 at `001e2a06`, three mutants cover every new test); needs a big world rebuild (section 11). NOT BUILT: the route-based and look proofs (Phase 5); the zoom-in pass (Phase 6).
source: Raw/TenByTenWorld_ZoomTest_2026-12-06.md (the owner's words)
builds on: Archive/Specs/TerrainWorkbench_Run_Ledger.md entry 11 (state of the terrain tools), Code/Terrain.md
captures: Captures/BigWorldTest_<date>/NN_<what_it_shows>.png
names verified against: main at 99d2e0e4 (2026-12-06). If a name has drifted, grep and note it in the log.
---

# Big World Test: a world you can zoom all the way out of and never see the edge

## 1. Context: what the owner asked for

> After we get to a good point of optimization and balancing visuals, I'd like to do a proper test on a 10X10 world, the idea
> is that the front and sides are ocean so that's what you see and the back area is the horizon. [...] in the extreme zoom
> out you can see further. At no point do I want the player to see the edge of the world. I need it to be performant and look
> good, so maybe units outside the 3 by 3 fade, they use less animations like their faces don't need to update since they
> are so small, various other things should have lods and mips, this is the idea. Extreme zoom out and in

Three promises, each with its own proof:
1. **Never see the edge.** At every allowed camera position and zoom, no pixel shows the clear colour or the cut end of the ground.
2. **Performant.** Counted costs stay inside the platform budgets at close, default and extreme zoom, and while crossing the world.
3. **Looks good at both ends.** Extreme zoom-out reads as a land in a sea under a horizon; extreme zoom-in holds up on a unit's face.

What exists (do not rebuild): tile streaming in a ring round the focus (`TerrainStreamingSystem`, load 1 / unload 2, look-ahead);
the far-view stand-in (`Strategic_*` chunks, residency texture so a missing tile never shows sky); the zoom rig
(`StrategicZoomState`, `StrategicZoomProfile`: `visualLoadRadiusTiles`, zoomed scales for wanderers, hordes, vehicles, landmarks, the
player); abstract simulation for units on unloaded tiles (`AbstractTransitionSystem`: simulated, not drawn); the grass carpet's
thinning rule; budgets per tier (`TerrainPlatformProfile`); the world builder with a per-stage timer (`TerrainBuildStageTimer`).

What does not exist: any sea or coast in the generator, a horizon, a camera limit tied to the world's size, a detail rule for
units that are drawn but far, LODs for props, a route-driven cost test.

## 2. Skills Needed

`dots-system-scaffold` (unit detail tier system), `dots-authoring-baker` (world bounds authoring), `dots-test` (frustum and tier
fixtures), `shader-edit` (ocean and horizon), `urp-postprocessing` (distance haze, only if section 5.3 needs it),
`worktree-run` (Phases 1, 3 and 4 touch different files and can run in parallel).

## 3. Decisions on the shape of the world

- **BW-D1 Size: 11 x 11 tiles (1.1 km square), not 10 x 10.** ← DECISION. The builder only makes odd sizes so the camp sits on
  a centre tile (`TerrainTestWorldBuilder.BuildWorld` refuses an even side). 121 tiles is the nearest size and slightly harder.
- **BW-D2 "Front" is south.** ← DECISION. The gameplay camera looks north (the sun rule in `Terrain.md` already assumes it:
  shadows fall south, toward the camera). So: sea on the south, east and west edges; horizon on the north edge.
- **BW-D3 The land ends inside the world, the world does not end at the land.** The outer ring of tiles is coast and sea
  floor, not a cliff at the last tile. The generator gets a **coast falloff**: a height mask that pulls the ground under sea
  level over the last 150 m toward the south, east and west edges, with a beach band where it crosses the water line.
  The player cannot walk past the beach: the nav bake makes ground below the world's sea level deep water (built 2026-12-14, Q-SEA).
- **BW-D4 The sea is one object, not tiles.** One large water surface (the existing `Painted/Water` look, far-field variant)
  centred on the focus and snapped to a coarse grid, reaching past the far clip. It costs the same at any world size and has
  no edge to see. Tiles under it carry only the sea floor near the shore.
- **BW-D5 The horizon is terrain plus a backdrop.** ← DECISION. North edge: the generator raises a ridge across the last
  two tile rows (mountains the player cannot climb: slope is already a nav wall above 45 degrees), and behind it a backdrop
  ring of silhouette cards with distance haze closes the view. No skybox change. The alternative (sea on all four sides, an
  island) is simpler and is the fallback if the ridge reads badly; the owner's words ask for a horizon, so the ridge is first.
- **BW-D6 The camera is kept where the promise holds.** `StrategicRigDriver` gets a **focus limit**: the focus point may not
  leave a rectangle inset from the world's edge, and the inset is computed, not typed: from the rig's largest pull-back and
  field of view, the ground footprint of the view at full zoom-out must stay inside "land + sea + ridge". The player unit is
  already stopped by the beach and the ridge; the limit matters for the free camera and for the caravan near a shore.
- **BW-D7 The test world is generated and git-ignored** (`Assets/Terrain/_BigWorld/`, `Assets/Scenes/Sandbox/_BigWorld.unity`), like
  `_BiomeTest`. ← DECISION. 121 tiles are about 3 GB on disk and the repo is public; the seed in section 9 rebuilds it.

## 4. Decisions on cost falling with distance

One rule decides detail everywhere: **Chebyshev tile distance from the focus tile**, the same measure streaming uses.

| Ring | Tiles | Ground | Plants | Props and trees | Units |
|---|---|---|---|---|---|
| Near | the 3 x 3 | real tiles | full carpet | full | full |
| Mid | out to the visual load radius (`maxVisualLoadRadiusTiles`: 3 PC) | real tiles | thinned by the existing rule | card LOD, no small dressing | reduced (below) |
| Far | beyond | stand-in chunks | none, tone only | canopy and landmark cards baked into the stand-in | not drawn, except marks |

- **BW-D8 Units outside the 3 x 3: reduced, then gone.** ← DECISION (the owner said "maybe").
  A drawn unit in the Mid ring: no face or small-part updates, body animation sampled at a third of the rate, no shadow, no
  health bar, no foot dust; it fades out over the last half tile before its tile unloads, and fades in the same way. A unit on
  an unloaded tile is abstract and not drawn (as today). At strategic zoom the existing zoomed scales keep hordes, vehicles,
  landmarks and the player readable; a lone wanderer is allowed to vanish.
- **BW-D9 The tier is data on the unit, written by one system.** A `UnitDetailTier` component (byte: 0 near, 1 mid) on every
  brain unit, written by `UnitDetailTierSystem` in `TerrainSystemGroup` after `AbstractTransitionSystem` (it already knows each
  unit's tile and the focus tile). Consumers read it; nothing else decides distance. No request entity, no singleton: it is
  per-unit state that changes rarely, so the system writes only on change. ← DECISION (entry pattern and group placement).
- **BW-D10 The animation toolkit must not learn about the game.** The package cannot name game types, so the seam is a
  toolkit-side `AnimationDetailLevel` component the game writes from `UnitDetailTier` (data-shaped seam, as
  `Editor.md` describes for direction sets). Phase 3 starts with a probe of what the toolkit can already skip per actor.
- **BW-D11 Props and trees get two LODs, not a chain.** Near and Mid draw what they draw today; the Far ring draws nothing
  live: tree canopy and landmark silhouettes are baked into the stand-in when `Bake Strategic Layer` runs (WF-9 in
  `WorldFeatures_System.md` wanted this; it is pulled in here). ← DECISION.
- **BW-D12 Mips: measure before building.** Texture streaming and mip bias only if Phase 0 shows texture memory or sampling
  cost is the limit. The run's own history says to distrust guesses here (the far-view cost turned out to be resident tiles
  and loose decals, not the carpet).
- **BW-D13 Extreme zoom-in is a look pass, not a system.** A capture set at the closest camera on a unit, a cliff, grass and
  water, judged for texel density and edge quality, with fixes listed per asset. No new tech until that list exists.

## 5. Proofs (each phase ends on one of these, never on a green compile)

- **5.1 Edge proof (automatic).** `BigWorldEdgeProbe` (Editor, play mode): walks the focus limit's rectangle at 24 points and
  the centre, at zoom mix 0, 0.5 and 1, renders with a magenta clear colour and counts magenta pixels. Pass = 0 at every
  sample. The sample set and the worst frame are saved as captures.
- **5.2 Cost proof (counted).** `BigWorldCostRun` (Editor, play mode): a fixed route (caravan from the camp to the south
  beach, along it, north to the ridge, back), then three zoom cycles at the centre. Records per second: SetPass, draw calls,
  vertices, triangles, frame time, loaded tile count, resident texture and mesh memory, the worst frame in each tile
  crossing. Reports the worst and the median against `TerrainPlatformProfile` for PC, Deck and Switch. Counts are judged on
  every tier; frame time is only meaningful on the dev PC.
- **5.3 Look proof (captures).** Close, default and extreme zoom-out from the centre, from a beach and from under the ridge;
  the extreme zoom-in set of BW-D13. Judged by the owner; the director lists what looks wrong first.

## 6. Data model

- `TerrainGenerationProfile`: `coastFalloff` (enabled, sea level metres, falloff width metres, which edges are sea), `horizonRidge`
  (enabled, edge, height metres, depth in tiles). Empty = today's output, so no existing world changes.
- `TerrainWorldAuthoring` (already bakes the streaming singleton): add the world's land rectangle and sea level, baked as
  `TerrainWorldBounds`. The camera limit and the sea object read it.
- `UnitDetailTier : IComponentData { byte tier }` (Components), baked on brain units by `UnitBakingUtil.BakeRequirements`.
- Toolkit: `AnimationDetailLevel : IComponentData { byte level }` in the package runtime (level 0 = everything).
- `StrategicRigSettings`: `focusLimitInsetMetres` is computed at rig start from the bounds and the rig; no authored number.

## 7. Systems and tools

| Piece | Where | Notes |
|---|---|---|
| Coast falloff and ridge in the generator | `Editor/Terrain/TerrainProceduralGenerator.cs`, `Data/Terrain/TerrainGenerationProfile.cs` | world-space, so tile seams agree; after flat areas, before valleys (see the valley order trap in `Terrain.md`) |
| Sea object | new `MonoBehaviours/Terrain/TerrainSeaSurface.cs`, `Painted/Water` far-field variant | follows the focus on a coarse grid; one draw |
| Horizon backdrop | new `MonoBehaviours/Terrain/TerrainHorizonBackdrop.cs` + card art from the template writer | placeholder silhouettes made by the tools |
| World bounds bake | `Authoring/Terrain/TerrainWorldAuthoring.cs`, `Components/` | `[BakingVersion]` bump |
| Camera focus limit | `MonoBehaviours/` strategic rig driver | computed inset; fixture on the pure footprint maths |
| `UnitDetailTierSystem` | `Systems/TerrainSystemGroup/` | writes on change only; `[UpdateAfter(typeof(AbstractTransitionSystem))]` |
| Detail consumers | animation seam system (game side), shadow and health-bar presentation | each reads the tier; none measures distance |
| Canopy and landmarks in the stand-in | `Editor/Terrain/Strategic/` | baked, no runtime cost |
| `BigWorldEdgeProbe`, `BigWorldCostRun` | `Editor/Terrain/BigWorld/` | the two automatic proofs |

## 8. Phases

- **Phase 0. Build the world as the tools stand and measure.** No new code. Build 11 x 11 with the existing generator,
  record build time per stage, disk size, then in play: counters at close, default and full zoom-out at the centre and near
  an edge, loaded tiles, memory, and a capture of the edge as it looks today. Result: section 9. This decides the order below.
- **Phase 1. World shape** [parallel-safe]: BW-D3, BW-D5 in the generator; fixtures (the ground along the south, east and
  west edges is below sea level at every sample; the ridge row is above the nav slope limit; seams agree); rebuild; capture.
- **Phase 2. Sea, backdrop, bounds, camera limit**: BW-D4, BW-D5 backdrop, BW-D6; proof 5.1 must pass.
- **Phase 3. Unit detail tier** [parallel-safe]: toolkit probe first, then BW-D8 to BW-D10; fixture (tier follows the focus
  tile; written only on change); counted saving in a crowd scene reported before and after.
- **Phase 4. Far props** [parallel-safe]: BW-D11; stand-in memory re-checked against `maxStrategicLayerMegabytes`.
- **Phase 5. The proper test**: proofs 5.2 and 5.3 on the finished world; the report goes in section 9 and to the owner.
- **Phase 6. Extreme zoom-in pass**: BW-D13 list, then fixes by asset.
- **Build debt found on the way in** (do first if Phase 0 says the build is the blocker): the world build's largest stages
  (`TerrainBuildStageTimer`: creating tile scenes, grass set-up, fast travel bake) and the Editor's memory growth across builds.

## 9. Phase 0 results (2026-12-06, dev PC, Editor play, 1920 x 1080 Game view; captures `Captures/BigWorldTest_2026-12-06/`)

The world: `_BigWorld`, 11 x 11 tiles, seed 20261206, every biome asset, built with the tools as they stand (no sea, no ridge).

**Build**
| | 5 x 5 probe | 11 x 11 |
|---|---|---|
| Time | 519 s (20.8 s a tile) | 2,375 s = 39.6 min (19.6 s a tile) |
| Editor memory added | 0.6 GB | 2.2 GB |
| Disk | | 1.7 GB (far-view chunks 95 MB in 4 scenes) |

Cost is linear in tiles. Largest stages at 121 tiles: generating tiles 583 s, creating tile scenes 406 s, grass and weather
set-up 342 s (+107 s palettes), cliff edges 309 s, water 192 s, roads 111 s, far-view bake 102 s, nav 90 s.
Before the build the Editor had to be restarted: after a day of world builds and probes it held 69 GB and the machine had
17 MB free. One build alone does not do that (2.2 GB); the growth across a long session is unexplained.

**Play, focus at the centre**
| Zoom | SetPass | Draw calls | Triangles | Vertices | Loaded tiles (streaming) | Entities |
|---|---|---|---|---|---|---|
| Default (camera 20 m out) | 77 | 341 | 0.79 M | 0.65 M | 9 of 121 | 18 k |
| Full zoom-out, first sample | 110 | 2,025 | 14.7 M | 17.6 M | 9 | 87 k |
| Full zoom-out, second sample | 95 | 1,801 | 12.0 M | 13.3 M | 9 | 81 k |
| Full zoom-out, sun shadows off | 58 | 855 | 3.0 M | 3.0 M | 9 | 81 k |

- **Close up, the big world costs the same as a small one** (77 SetPass, as RandomWorld's 77): streaming holds the 3 x 3 and
  nothing else scales with world size.
- **Zoomed out, it costs six times a 25-tile world** (RandomWorld far: 91 SetPass, 2.2 M vertices). A 25-tile world never
  fills the view ring; this one does, so this is the true far-view cost.
- **About four fifths of the far-view geometry is the sun's shadow pass**: 12 to 15 M triangles with shadows, 3.0 M without.
  The zoomed shadow range (2.4 x the camera distance, up to 2,500 m on PC) redraws the whole visible ring into the cascades.
  This, not units or textures, is the first thing to fix (new decision BW-D14 below).
- Graphics memory 1.06 GB at default zoom, 1.48 GB zoomed out. Texture memory is not the limit, so BW-D12 (mips) stays
  "measure first".
- Frame time in the Editor: median 27 ms at default zoom, 75 to 93 ms zoomed out (the game runs at 4 x time scale there).
  One 58-second frame happened shortly after play started and was not reproduced or explained. Editor frame times include
  Editor-only work (the Entities Hierarchy window alone was 28 ms of a 70 ms frame), so only the counts above are trusted.

**The edge today** (a copy of the game camera at full zoom-out placed over five focus points; magenta = nothing drawn)
| Focus | Empty share of the frame |
|---|---|
| Centre | 0% (`05_probe_centre.png`) |
| South-west corner | 56% (`06_probe_south_west_corner.png`) |
| South edge | 35% |
| North edge | 35% |
| East edge | 32% |

The full zoom-out camera sits 887 m from its focus (417 m up, 780 m back), pitched 28 degrees, 20 degree field of view. On
flat ground its view reaches about 250 m toward the camera from the focus, 500 m beyond it, and 280 m to each side at the
focus (420 m at the far end). So with no sea the focus would have to stay inside a box about 250 m wide and 350 m deep on
a 1,100 m world: the sea (BW-D4) and the horizon (BW-D5) are not decoration, they are what makes the world usable.
The horizon must hide 500 m behind the north edge; the sea must reach 250 m south and 420 m to each side of the land.

**Not measured:** a crossing of the world (the player could not be moved by script: a direct move of its entity is
overridden and it returns to the origin; the cost run needs the caravan or the real input path), tile load hitches while
moving, the Deck and Switch budget tiers, units in number (the world has only the camp's few units).

**BW-D14 (new, from these numbers): far-view shadows are capped, not drawn in full.** ← DECISION. Past a zoom mix of about
0.5 the real tiles stop casting into the cascades and the stand-in alone casts the hill shadows it already knows how to
cast, with tree shadows as blob decals baked into the stand-in. Target: the far view under 4 M triangles with shadows on.
This goes ahead of the unit work: Phase order becomes 1 world shape, 2 sea, backdrop and camera limit, **2b far-view
shadow cap**, 3 unit detail tier, 4 far props, 5 the proper test, 6 zoom-in pass.

## 10. Open decisions (defaults above apply until answered)

- [x] **BW-Q1** How far may the camera pull out and tilt at the extreme? Today's rig is measured in section 9; if you want
      further, the sea and ridge margins grow with it. **Answered 2026-12-14 (PartlyBuiltCleanup run, Q-BW1): today's rig.**
      Note: today's rig pulls out 510 m (`StrategicRigSettings.minimumDistanceMetres`, since 2026-12-10), not the 887 m measured
      in section 9, so its footprint is about 144 m toward the camera, 287 m beyond the focus and 239 m to each side. The focus
      limit computes it from the live rig, so a later change to the rig needs no new numbers.
- [x] **BW-Q2** Answered 2026-12-06: "For now let's fade units when they get too far." BW-D8 stands; marks can come later.
- [x] **BW-Q3** Answered 2026-12-06: "The goal is still switch." The Switch tier is the pass mark. The owner added that the zoomed-out view "will be one of the main ways the player will move through the world", must look nice and be performant, and that anything too small to see from far away need not be rendered.
- [x] **BW-Q4** Horizon as a ridge with a backdrop (BW-D5), or an island with sea all round? **Answered 2026-12-14 (Q-BW4): ridge plus backdrop (BW-D5).**
- [x] **BW-Q5** Answered 2026-12-06: "11 by 11 feels right I think."
- [x] **BW-Q7** Answered 2026-12-06: cap shadows (BW-D14).
- [x] **BW-Q6** Answered 2026-12-06: the big world does not live in git; it is a test run (BW-D7 stands).

## 10b. Owner direction, 2026-12-06 (after Phase 0)

> The big world shouldn't live in git since this is a test run, cap shadows, see if you can make performance better. I want to set
> this up in a new session with the sole goal of making it performant but visually still good to look at with a clean
> transition between zoomed in and out. For now let's fade units when they get too far. 11 by 11 feels right I think.

So the next work is a performance run with one goal, in its own session: `Archive/Specs/BigWorldPerformance_Run.md` (start prompt
`Spencer/Prompt_BigWorld_Performance_Run.md`). It takes BW-D14 (shadow cap) and BW-D8 (unit fade) from this spec and the zoom
transition as its look gate. World shape (sea, ridge, camera limit: Phases 1 and 2 here) is NOT part of that run and waits
for BW-Q1 and BW-Q4; still open: BW-Q1 (how far the camera may pull out) and BW-Q4 (ridge or island). BW-Q3 was answered
later the same day: Switch. Note for section 9: the Phase 0 numbers were taken on the PC tier (view radius 3); on the Switch
tier the view radius is 1, so the zoomed-out picture there is mostly the stand-in and has not been looked at yet.

## 11. Log

- 2026-12-06: owner answered BW-Q2, Q5, Q6, Q7 and asked for a performance-only run in a new session (section 10b).
- 2026-12-06: spec written; Phase 0 run the same day (section 9). The builder makes the world in 39.6 min; close-up cost equals a small world; zoomed out 12 to 15 M triangles, four fifths of it sun shadows; the corner shows 56% void. BW-D14 added.
- 2026-12-14: Phases 1 and 2 built (PartlyBuiltCleanup run, track pbc-bw). Generator: `TerrainCoastFalloff` and `TerrainHorizonRidge` on the profile, with `landMinWorld`/`landMaxWorld`, applied in `AnalyticHeightAt` after flat areas, before valleys. `TerrainWorldAuthoring.bakesWorldEdge` bakes `TerrainWorldBounds` (BakingVersion 2). `TerrainSeaSurface` (one quad, camera-centred, far clip + 600 m) and `TerrainHorizonBackdrop` (two jagged rows, 300 m and 550 m beyond the north edge) are placeholder looks. `StrategicRigDriver` limits the zoomed-out camera's focus through a proxy, rectangle from `StrategicFocusLimit` (pure, fixture-tested); with the sea covering the far clip the rectangle is the land itself, pulled in on the north only if the backdrop stands closer than the 287 m the view reaches beyond the focus. `BigWorldBuilder.BuildBigWorld(seed)` builds `_BigWorld` with the edge on (sea level = lowest inland ground minus 3 m). `BigWorldEdgeProbe` is proof 5.1. Not built: the sea floor is not a nav wall (deep water comes from the painted surface overlay, which the sea does not write).
- 2026-12-14: pbc-bw Editor gate PASS at `7989d5ec`: compile clean, 22/22 (7 + 15, older generator tests included). Mutants A (`7c596808`, focus maths zeroed), B (`bb9e7c67`, footprint lopsided), C (`5bf860a7`, coast and ridge off, coast on by default) and D (`78d67df1`, coast too far inland, seam drift) each failed exactly their expected tests. Proof 5.1 NOT run. To run it: menu `Stitch Punk/Terrain/Dev/Build Big World (11 x 11, sea and ridge)` (about 40 min; or `BigWorldBuilder.BuildBigWorld(20261206)` via `delayCall`), open `Assets/Scenes/Sandbox/_BigWorld.unity`, enter Play (subscenes re-import: `TerrainWorldAuthoring` BakingVersion 2), menu `Stitch Punk/Terrain/Dev/Big World Edge Probe (play mode)`, poll `SessionState` `BigWorldEdgeProbe.Status`; pass = `done: PASS (0 magenta pixels at 75 samples)`, captures in `Logs/BigWorldEdgeProbe/<stamp>/` and `Captures/BigWorldTest_<date>/01_edge_probe_*`.
- 2026-12-14: proof 5.1 run by the director. `BigWorldBuilder.BuildBigWorld(20261206)` on trunk `12397e7e`: 1948.7 s, "World edge added, sea level -15.78 m". Play in `_BigWorld`, `BigWorldEdgeProbe.Begin()`: `done: FAIL (worst 1610 magenta pixels at mix 0.5 point 0 x 0.0 z 0.0; 2 samples above 0)`. All 24 edge points at all three zooms (72 samples) read 0 magenta with every tile loaded; the only hits are point 0 (world centre) at mix 0.5 (1610 px) and 1.0 (430 px). The capture (`Captures/BigWorldTest_2026-12-14/01_edge_probe_worst_mix050_p00.png`) shows two small magenta squares by the camp: two root-level `Quad` GameObjects with a null material saved in `_BigWorld.unity` at (-2.24, 2.66, 8.16) and (9.55, 1.19, 12.76), drawn in Unity's error colour. They are a false positive for the edge test, not a hole. Look notes for the owner pass: the south coast reads as sea with no void (`02_south_coast_zoom100.png`), but trees are planted in the shallow sea along the shore (tree spawning ignores the coast falloff); the north capture (`03_north_ridge_zoom100.png`) shows sea beyond the hills at the top of the frame and a bare cut terrain face on the right, worth a look against BW-D5. Full probe output: `Logs/BigWorldEdgeProbe/2026-12-14_1309/` (local, git-ignored).
- 2026-12-14: Q-SEA and Q-TREE built (PartlyBuiltCleanup run, track pbc-sea). Nav: `TerrainNavBaker.ComputeTileNav` takes a `float? seaLevelMetres`; a cell whose ground top is under it bakes as deep water (wall), by height, since the sea writes no surface overlay. The world build passes the coast falloff's sea level (the nav bake runs before `AddWorldEdgeToOpenBigWorld` turns `bakesWorldEdge` on); later bakes resolve it from a loaded `TerrainWorldAuthoring` (edge on), else the baked `TerrainWorldBounds`, else none. Planting: `TerrainBiomeScatter` wraps its sampler in `TerrainAboveSeaLevelSampler` when the profile's coast is on, so no tree or prop is planted where the ground is under the sea. Worlds with no coast and no edge bake and plant exactly as before. `CaravanWorldEdgeGuard` kept. No ECS baker changed (no `[BakingVersion]` bump): the nav bytes are editor-baked into `TerrainTileNavAuthoring`. Needs a big world rebuild (`BigWorldBuilder.BuildBigWorld(20261206)`, about 32 min) for both the walls and the trees; a nav-only refresh is `Bake Nav (Open Tiles)` with the world subscene loaded. Inland ground below sea level (a river bed or pond bottom deeper than the 3 m margin) becomes a wall too, consistent with the sea sheet drawing over it; a ford there still turns it shallow. Details: `Code/Terrain.md`, world edge section.
- 2026-12-14: pbc-sea Editor gate PASS at `001e2a06` (director hand gate, EditMode, Burst off): `TerrainNavCellRulesTests` plus `TerrainBiomeScatterTests` 22/22, console clean. Mutant `9a31624a` (sea check and planting filter unwired) failed exactly `NavBake_CellsBelowSeaLevelBakeAsDeepWaterWalls`, `SeaFilter_RejectsAPointBelowSeaLevelAndKeepsOneAbove`, `SeaFilter_PlannerPlantsNothingBelowSeaLevel`; `90536771` (comparison inverted) failed exactly its expected 5; `e889d724` (no sea read as sea level 0, filter ignores the coast flag) failed exactly `IsUnderSea_*`, `NavBake_WithoutSeaLevelBakesExactlyAsBefore`, `SeaFilter_WithoutCoastReturnsTheSamplerUntouched`. Owed: the big world rebuild, then a look at the south coast (no trees in the sea) and a Play check that units stop at the shore.
- 2026-12-14: proof 5.1 PASS (director, after the handover). Stray quads removed from the TerrainWorld template, RandomWorld and _BigWorld (`c2085fef`); world rebuilt on trunk `b0ca2f39` with pbc-sea and tc7: `BuildBigWorld(20261206)` 1567 s, sea level -15.78 m, caravan setup ran (6 roads, 4 stop zones with 2 camps, 6 caravans, 7 road stretches kept on land). Play in `_BigWorld`, `BigWorldEdgeProbe.Begin()`: "done: PASS (0 magenta pixels at 75 samples)". Six caravans live, three travelling; capture `10_caravans_zoomed_out_mix075.png` (two NPC wagons parked at a town stop, placeholder art against `Claude/ExampleZoomOutFasterTravel.png`). Q-TREE check by entity scan: no tree mesh below sea level; 807 `Cube` meshes (Painterly material, scale 1) sit 16 to 24 m down in a strip x -150..150, z -550..30 — not identified yet, owner item. `11_south_coast_mix1.png` faces inland and does not show the coast.
