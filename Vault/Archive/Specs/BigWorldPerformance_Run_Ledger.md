# Big World performance run: ledger

Append only. One entry per lever that passes or is parked. Resume from the last two entries.
Run spec: `Archive/Specs/BigWorldPerformance_Run.md`. Baseline: `Specs/BigWorldTest_System.md`, section 9.

## Entry 0 (2026-12-06): run written, not started

- Owner direction recorded in the run spec, section 1: performant, still good to look at, a clean zoom transition; units fade
  when far; shadows capped; the big world is a test and stays out of git; 11 x 11 is right.
- Baseline on `_BigWorld` (seed 20261206): default zoom 77 SetPass / 341 draws / 0.79 M triangles; full zoom-out 95 to 110 /
  1,800 to 2,025 / 12 to 15 M; with sun shadows off 58 / 855 / 3.0 M.
- Not yet measured: the zoom in between, a crossing with tile loads, a crowd, the Deck and Switch tiers.
- Nothing is built. First work: section 4 (the harness and the missing baselines), then lever L1.
- Two sweeps run ahead of the run (in the run spec under L1): shadow reach 2,500 -> 1,050 m gives 14.7 -> 9.9 M triangles; cascades 4 -> 2 -> 1 give 14.7 -> 9.7 -> 8.3 M; shadows off 3.0 M. One cascade still draws about 5.3 M triangles of casters: the lever is the casters, not the map. Profile cap and cascade count were restored (2,500 m, 4).
- Owner, later the same day: the goal is the Switch; the zoomed-out view is one of the main ways the player moves through the world and must look nice and be performant; nothing too small to see needs rendering. The run spec now makes the Switch tier the pass mark, adds a screen-size rule, and puts the stand-in's own look first on that tier (its view radius is 1). The baseline above is PC tier: the Switch far view has not been measured or looked at.

## Entry 1 (2026-12-06): the baseline was measured on a world that never streamed

- **Finding.** Every tile SubScene in `_BigWorld.unity` had `AutoLoadScene` on (126 of 126; BiomeWorld and GrassSandbox are the same, 14 of 14; RandomWorld is right). So all 121 tiles loaded at start and stayed: the streaming buffer said "9 loaded" while 121 tile sections held 85,151 entities. The Phase 0 "far view" (12 to 15 M triangles, 81 to 87 k entities, trees to the horizon) was 121 real tiles drawn into four cascades, not the view a streamed world gives. The "18 k then 87 k entities" was the tiles still loading, not the zoom.
- **Fix to the world (data only, scene is git-ignored):** `AutoLoadScene` off on the 121 `Tile_*` SubScenes, scene saved. The builder fault that left it on is being traced (verifier); the code fix follows as its own entry.
- **True numbers, dev PC, Editor play, 1920 x 1080, centre, hand probes (the harness is being built):**

  | View | SetPass | Draw calls | Triangles | Entities | Tile sections |
  |---|---|---|---|---|---|
  | Default zoom, PC tier | 76 | 354 | 0.79 M | 8.3 k | 9 |
  | Full zoom-out, PC tier (shadow reach 2,160 m) | 85 | 781 | 2.38 M | 8.3 k | 9 |
  | Full zoom-out, PC tier, sun shadows off | 69 | 554 | 0.80 M | | |
  | Full zoom-out, **Switch tier** (reach 1,500 m) | 88 | 707 | 2.18 M | 8.3 k | 9 |
  | Full zoom-out, Switch tier, grass carpet off | 86 | 528 | 2.13 M | | |

  Against the Switch target (60 / 300 / 1.5 M) the far view is over on all three, but by a factor of 1.5 to 2.4, not 10.
- **Two more facts the run spec had wrong.** (1) No runtime code reads `maxVisualLoadRadiusTiles` or `StrategicZoomProfile.visualLoadRadiusTiles`: the real ring is the streaming radius (1, so 3 x 3) on every tier. (2) No `Resources/TerrainPlatformProfile_Active` asset exists, so every run is the PC preset; the Switch rows above come from a preset swapped in for the measurement.
- **What the far view is made of (resident world, 6,697 drawn entities, 103 mesh and material pairs):** ground 9 tiles 320 k triangles; cliff walls 7 meshes 131 k; the stand-in 4 chunks 151 k; 4,900 decal cubes 59 k; 543 trees and 543 stump cards; 233 unit parts in 30 pairs for 8 units; grass 179 draws. Draw calls are roughly pairs x passes (forward, depth, up to four cascades): the shadow pass alone is 227 draws and 1.4 to 1.6 M triangles.
- **The look problem is now plain** (`BigWorldPerf_2026-12-06/01_far_view_streaming_fixed_pc_tier.png`): trees, ponds, cliff walls and roads exist only inside the real 3 x 3, an island in the middle of bare painted ground. That is the view the player travels in. L3 (the stand-in carries trees, cliffs, water and roads) is the first look lever on every tier, not only Switch.
- **Order decided in place of an owner call:** harness and baselines; builder fix; L1 shadow casters (real ground and walls stop casting far out, fewer cascades); L2 size rule (decals, stumps, unit parts: sub-pixel far out); L3 stand-in look; L4 units; L5 zoom defects.

## Entry 2 (2026-12-06): step 0, the harness and the baselines; the builder fault fixed

- **Builder fault (cause of entry 1):** `TerrainStrategicBaker.EnsureSubScenes` set `AutoLoadScene = true` on every SubScene under `TerrainWorld`, tiles included, after the tile creator had set it false. It now touches only the far-view chunk scenes. Worlds baked before this keep the fault until `Stitch Punk/Terrain/Dev/Refresh Tile Index` runs on them (BiomeWorld and GrassSandbox: 9 tiles each, so no cost there; left alone, other worlds must not change).
- **Harness (`Assets/_Scripts/Editor/Terrain/BigWorld/`), all called from `execute_code` in play:**
  - `BigWorldCostProbe.Begin(label, "Switch" | "SteamDeck" | "PC")`: holds the zoom at mix 0, 0.1 ... 1, settles 45 frames, takes the median of 30, then one more row at mix 1 with the sun's shadows off. Writes `Captures/BigWorldPerf_<date>/<label>_<tier>.tsv` and pictures at mix 0, 0.5, 1. Status in `SessionState` key `BigWorldCostProbe.Status`.
  - `BigWorldZoomStrip.Begin(label, stepsEachWay)`: a fixed 30 fps game clock, one captured frame per zoom step out and back, into `Logs/BigWorldZoomStrip/<label>_strip` (outside Assets on purpose). `python Tools/devloop/zoom_strip_report.py <folder> --sheet <png> --pop-map <png>` reports per-region pops (24 px blocks, each compared with its own four neighbouring steps) and builds the contact sheet.
  - `BigWorldZoomHold`: holds the mix by stretching the profile's transition time; restores it on leaving play.
  - `TerrainPlatformProfile.SetMeasurementOverride(profile)`: the tier switch the probe uses (there is no active profile asset in the project).
- **Baselines from the harness (Editor play, 1920 x 1080, centre; files `03_baseline_Switch.tsv`, `03_baseline_PC.tsv`):**

  | View | SetPass | Draw calls | Triangles |
  |---|---|---|---|
  | Default zoom, Switch tier | 76 | 408 | 0.79 M |
  | Worst of the zoom, Switch tier (mix 0.4) | 99 | 666 | 2.51 M |
  | Full zoom-out, Switch tier | 100 | 702 | 2.18 M |
  | Full zoom-out, Switch tier, sun shadows off | 74 | 389 | 0.63 M |
  | Default zoom, PC tier | 73 | 374 | 0.80 M |
  | Worst of the zoom, PC tier (mix 0.4) | 108 | 863 | 2.69 M |
  | Full zoom-out, PC tier | 98 | 801 | 2.35 M |
  | Full zoom-out, PC tier, sun shadows off | 75 | 566 | 0.81 M |

  The sun's shadow pass is 313 draws and 1.54 M triangles of the Switch far view: seven tenths of the triangles, nearly half the draws. It is the first lever.
- **Seen in the "before" strip (`04_zoom_strip_before_switch_tier_sheet.png`):** magenta squares beside the camp between mix 0.03 and 0.27 (something draws with a missing shader or as a debug mark); the trees stop at the edge of the 3 x 3. The report flags the first and last six steps, where near objects sweep past the close camera; nothing flagged between mix 0.25 and 1.
- **Frame time note (Editor, secondary):** median 45 ms close, 81 ms far, with the same or fewer triangles from mix 0.5 on. The far view runs the game at 4 x: check whether the fixed step runs four times a frame there before blaming drawing.
- Still to measure: a crossing with tile loads, a crowd.

## Owner direction received mid-run (2026-12-06)

> Grass doesn't have to show in far zoom, but wheat does on all of them or else it looks weird. One thing I will be hard on is wheat showing up, running it over and creating crop circles is part of the fun of the zoomed out view, I just want you to keep that in mind, it needs to be visually present on all visible chunks, not just the middle ones like it is right now

So: plain grass cards may go far out (a saving), wheat cards must stand on every tile in view, loaded or not, and must still take trample marks. This becomes its own lever (**L3w, wheat everywhere**) and outranks the draw-call target where they conflict.

## Entry 3 (2026-12-06): L1 shadows, PASS

- **Who cast (Switch far view, 1.54 M shadow triangles, 352 draws):** real ground 569 k, the stand-in 523 k, cliff walls 359 k, small things (units, props) 80 k but 271 of the draws, trees 14 k.
- **Built:**
  - `FarViewRealGroundGateSystem` (Presentation): once the stand-in fully covers the real ground (`_StrategicLayerFade` x 1.6 >= 1, about mix 0.63) the real ground's passes are switched off altogether (it was fully clipped per pixel yet still drawn and cast into every cascade) and the cliff walls stop casting; the stand-in already casts the same hills. Passes are put back below the threshold and on shutdown.
  - `ZoomedShadowRange`: the cascade count falls with the pull-back, 4 until the shadow reach is twice the authored 150 m, 2 until five times, then 1. Far out the whole view sits at one distance, so more cascades only redraw every caster.
- **Measured (`06_shadow_lever_Switch.tsv` against `03_baseline_Switch.tsv`):**

  | Switch tier | SetPass | Draw calls | Triangles |
  |---|---|---|---|
  | Full zoom-out before | 100 | 702 | 2.18 M |
  | Full zoom-out after | 81 | 473 | 0.63 M |
  | Worst of the zoom before (mix 0.4) | 99 | 666 | 2.51 M |
  | Worst of the zoom after (mix 0.1) | 102 | 630 | 1.76 M |
  | Default zoom | 79 | 399 | 0.79 M (unchanged: nothing acts at mix 0) |

- **Look:** capture pair at full zoom-out, gate on and off with the game clock stopped: mean difference 0.003 / 255 for the ground gate, 0.07 with one cascade. Strip against the baseline strip frame by frame: the difference falls smoothly from mix 0 to 1 with no step at the three hand-over points (4 to 2 cascades near mix 0.1, 2 to 1 near 0.32, the ground gate near 0.63). Pair at mix 0.13 and 0.33: `06_shadow_lever_before_left_after_right_mix_013_and_033.png`. Shadows soften slightly on trees between mix 0.1 and 0.3; nothing jumps.
- **Other worlds:** both changes act only above mix 0, so default zoom in every world is untouched.
- **Decided in place of an owner call:** cascade thresholds 2 x and 5 x the authored shadow distance; walls keep drawing but hand their shadow to the stand-in.
- Still over the Switch far target on SetPass (81 against 60) and draws (473 against 300); triangles are under (0.63 M against 1.5 M).

## Entry 4 (2026-12-06): L3 part 1, trees and ponds beyond the loaded tiles, PASS

- **Problem:** trees and ponds lived only in the tile scenes, so far out they stopped dead at the edge of the loaded 3 x 3 (`01_far_view_streaming_fixed_pc_tier.png`).
- **Built:** the far-view bake (`TerrainStrategicFarProps`, called from `TerrainStrategicBaker.WriteChunkScene`) copies every renderer of a tile that is at least 4 m along its largest side (about 14 pixels from the far camera) into that tile's `Strategic_*` chunk scene, same mesh, materials and transform, tagged `FarViewProp { tileCoordinate }`. Ground, cliff, decal, tuft and grass shaders are left out, and so are stumps (hidden until a tree is cut). `FarViewPropVisibilitySystem` (after `TerrainStreamingSystem`) switches a copy's `MaterialMeshInfo` off while its own tile is `Loaded` and on otherwise, only on frames where the set of loaded tiles changes. Copies share mesh and material with the real trees, so Entities Graphics instances them.
- **`_BigWorld`:** 7,527 copies (trees and 49 ponds; 3 URP/Lit props), 6,985 drawn with the centre 3 x 3 loaded. Stand-in re-baked in under two minutes.
- **Measured (`07_far_props_Switch.tsv`):** full zoom-out 80 SetPass / 496 draws / 0.69 M triangles (before the copies: 81 / 473 / 0.63 M). Entities 8.3 k to 15.8 k (render-only, static). Default zoom 76 / 420 / 0.79 M.
- **Look (`07_far_props_Switch_mix_10.png`):** trees and ponds now run to the horizon; the island is gone. Still island-like: wheat cards (next entry) and cliff walls (far plateaus are drawn by the coarse ground only).
- Roads were not copied because the ribbon roads are not in the tile scenes: they already draw at every distance.
- **Decided in place of an owner call:** the 4 m size cut for what is copied.

## Entry 5 (2026-12-06): L3w, wheat on every visible tile, PASS (crop circles far out: owner's eyes)

- **Problem (owner):** wheat cards stood only in the grass ring around the focus (8 m chunks under a chunk cap: about 113 m across on the Switch tier), an island in bare gold ground.
- **Built:**
  - `GrassCarpetRenderer.BuildFarViewMeshForTile`: runs the renderer's own `GrassCardPlacement.FillChunk` over a tile and keeps the wheat cards whose roll is under `presence x farViewMeshShareOfPresence` (0.5): the same cards, in the same places, that the close carpet grows. `GrassFarViewMeshSet` holds one such mesh per tile.
  - The renderer draws those meshes whenever the zoom is in progress, with a copy of its own material in far mode (`_FarViewMesh`): `Painted/Grass` then sizes every card by the root of the share kept, fills exactly the ground OUTSIDE the close ring (the complement of the ring's own fade, so no card is drawn twice), and scales with the zoom-out amount, so the cards grow in as the camera pulls back and are absent at ground level. Trample, wind and tone come from the same shader path as the ring.
  - `GrassFarViewMeshBaker` (Editor): the bake runs in PLAY, because the renderer can only place cards on a tile whose baked cover and heights are loaded. It loads every tile once, builds, saves `<world tile folder>/Strategic/GrassFarViewMeshes.asset`, and an edit-mode call assigns it to the scene's renderer. Recipe: in play `GrassFarViewMeshBaker.BeginInPlayMode("Switch")`, poll `SessionState` key `GrassFarViewMeshBaker.Status`, leave play, `GrassFarViewMeshBaker.AssignToRendererOfOpenScene()`. Leave play after a bake before measuring: that session keeps every tile's entities.
- **`_BigWorld`:** 74 tiles hold wheat, 47,213 far cards, 8.4 MB of meshes, baked at the Switch tier's card density.
- **Measured (`08_far_wheat_Switch.tsv`):** full zoom-out 81 SetPass / 537 draws / 0.74 M triangles (before: 80 / 496 / 0.69 M). Default zoom 75 / 381 / 0.79 M, unchanged.
- **Look:** `08_far_wheat_Switch_mix_10.png` (wheat reads as fields across the whole view) and `08_zoom_nine_frames_mix_007_to_100_far_wheat_and_trees.png` (it grows in from about mix 0.13, no step). First attempt kept a quarter of the far presence at three times the size: stalks as tall as trees, rejected; a half at 1.4 times reads as a field.
- **Not proven here:** driving over far wheat and seeing the crop circle. The far cards use the ring's trample lookup, and the far trample window is 256 m about the focus, so marks should show near the player; nobody has driven it. On the PC tier the ring grows denser cards than the Switch-density far mesh, so a faint change of density at the ring's edge is possible there.
- **Decided in place of an owner call:** share 0.5 of the far presence; bake density is the Switch tier's; plain grass gets no far mesh (owner: grass need not show far out).

## Entry 6 (2026-12-06): L2 part 1, the close grass ring hands over to the far wheat, PASS

- **Measured first:** with the far wheat in, the ring of 8 m grass chunks was still about 180 of the far view's 537 draws for a patch in the middle.
- **Built:** `GrassCarpetRenderer.ringRetiredWhenPulledBackMetres` (450 m). Between the pull-back where the ring's cards have thinned (250 m) and 450 m the ring's cards shrink to nothing while the far wheat cards close the hole the ring leaves (`_StitchGrassZoomOut.z`, read by `Painted/Grass`); past it the ring is not drawn and no chunk job is scheduled, but its chunks are kept so zooming back in finds them built. Only when a far-view mesh set is assigned: a world without one keeps its ring exactly as before.
- **Measured (`09_ring_retired_Switch.tsv`):** full zoom-out 78 SetPass / 374 draws / 0.70 M triangles (before 81 / 537 / 0.74 M). From mix 0.5 on the draws are about 350.
- **Look:** `09_ring_drawn_left_retired_right_mix_05_top_10_bottom.png`: the two columns read the same; wheat stands in the centre as everywhere else. Plain grass cards are gone far out (owner: grass need not show). Strip: no new flagged step; the one flag near mix 0.4 is the HP bar corner where near wheat sweeps past, present before this change.
- **Magenta squares found:** two root objects named `Quad` with no material in the `_BigWorld` scene (at -2, 3, 8 and 10, 1, 13). Removed from `_BigWorld` only. If the world template carries them, new worlds will too: owner or a later pass should check the template.
- **What the remaining 374 draws are (hand probe, one kind switched off at a time):** unit parts 96, camp props 82, unit markers (health bars, selection, emotes) 33, trees 16, HUD 12, decals 4 (but 7 SetPass and 59 k triangles), far wheat about 40. Next: the size rule (nothing under two pixels is submitted) and decals joining the real-ground gate.

## Entry 7 (2026-12-06): L2 part 2 and L4 in part, the size rule, PASS; Switch far view on target

- **Built:** `FarViewSmallThingCullSystem` (Presentation). While the far-view layer is fading in (`_StrategicLayerFade` above 0, so never at ground level) every drawn entity's world bounds are projected to pixels (largest side over distance, times the lens), and anything under `SmallestDrawnSizePixels` (2) has its `MaterialMeshInfo` switched off: not submitted, not cast. It switches back on only what it hid itself (emotes, a rolling player and cutscene actors use the same bit). One rule for every kind: a unit's nose and hands, health bars seen edge-on, camp stools and pots all go by size, the unit's body and the caravan stay. Decals joined the real-ground gate (they are marks on ground that is no longer drawn, and the stand-in has none). `StitchPunk.Systems` now references `Unity.Mathematics.Extensions` (the bounds type lives there).
- **Measured (`10_size_rule_Switch.tsv`, `11_final_PC.tsv`):**

  | Full zoom-out | SetPass | Draw calls | Triangles | Target |
  |---|---|---|---|---|
  | Switch tier, start of run | 100 | 702 | 2.18 M | 60 / 300 / 1.5 M |
  | Switch tier, now | 60 | 289 | 0.63 M | met |
  | PC tier, start of run | 98 | 801 | 2.35 M | 80 / 600 / 4 M |
  | PC tier, now | 60 | 289 | 0.63 M | met |

- **Look:** `10_size_rule_before_left_after_right_camp_at_mix_10_top_05_bottom.png`: units, caravan and house read the same; nothing visible is missing. Strip: three more single-region flags mid-zoom, each one 24 px block just over the detector's threshold; I could not reproduce them with a second measure and treat them as noise, but small props do leave in one frame at two pixels rather than by a fade (owner asked for fades: at that size I judged a fade not worth a shader change per material; owner's eyes should confirm).
- **Not built from L4:** units outside the loaded 3 x 3 fading with distance, reduced animation rate, a `UnitDetailTier`. This world has no units outside the camp, and no crowd baseline was taken, so there was nothing measured to build against. The size rule already removes a far unit's small parts and its shadow draws.
- **Frame time (Editor, secondary):** this session ran 230 to 370 ms a frame at full zoom-out, with the cull system on or off and at 1 x or 4 x game speed alike, after two play-mode bakes that loaded all 121 tiles. Earlier sessions the same day ran 80 to 150 ms. The Editor degrades over a long session; no frame-time claim is made from it.

## Entry 8 (2026-12-06): the crossing baseline (measured, nothing built)

- The streaming focus was moved 450 m along a diagonal at 20 m/s at default zoom (about seven tile borders, 40 load bursts), in a fresh play session: frame median 28.9 ms (27.5 standing still), 95th percentile 105 ms, worst 281 ms. Worst frame per load burst: 32 bursts between 21 and 31 ms (no hitch), 8 bursts of 60, 66, 93, 116, 132, 147, 158 and 160 ms.
- So a tile streaming in costs up to 160 ms in the Editor against a 5 ms budget. Not split: the Editor loads entity scenes from its own cache, and the grass renderer regathers its cover when tiles arrive; a player build may differ a lot. This is the first thing to measure next, and it needs a build or a profiler capture, which this run could not take.
- One 4.4 s frame happened while standing still shortly after play started (the same kind as Phase 0's unexplained 58 s frame).

## Entry 9 (2026-12-06): CLOSE

**Cost table, `_BigWorld`, Editor play, 1920 x 1080, centre (harness TSVs `03_baseline_*`, `10_size_rule_Switch`, `11_final_PC`).** "Start" is the first true measurement, after the streaming fault was fixed; the Phase 0 baseline (12 to 15 M triangles) was that fault.

| View | Start | Now | Target | |
|---|---|---|---|---|
| Full zoom-out, Switch tier | 100 / 702 / 2.18 M | 60 / 289 / 0.63 M | 60 / 300 / 1.5 M | met |
| Full zoom-out, PC tier | 98 / 801 / 2.35 M | 60 / 289 / 0.63 M | 80 / 600 / 4 M | met |
| Default zoom, Switch tier | 76 / 408 / 0.79 M | 72 / 378 / 0.79 M | no worse; 0.5 M triangles | no worse: yes; 0.5 M: NOT met |
| Default zoom, PC tier | 73 / 374 / 0.80 M | 70 / 371 / 0.80 M | no worse than 77 / 341 / 0.79 M | SetPass yes, draws 30 over the Phase 0 figure (it was 374 before any lever) |
| Worst of the zoom, Switch tier | 99 / 666 / 2.51 M (mix 0.4) | 101 / 618 / 1.77 M (mix 0.1) | 75 / 375 / 1.88 M | triangles met; SetPass and draws NOT met between mix 0.1 and 0.4 |
| Worst of the zoom, PC tier | 108 / 863 / 2.69 M | 95 / 738 / 1.86 M | 100 / 750 / 5 M | met |
| Entities resident | 86.7 k (every tile loaded) | 15.8 k (8.3 k + 7.5 k far copies) | | |

(SetPass / draw calls / triangles.) The targets themselves are counts chosen for a 33 ms frame on Switch-class hardware; no Switch was measured.

**What was cut or changed, and what it saved (Switch far view, in order):**
1. Streaming fault (far-view baker set every tile to auto-load): 121 resident tiles to 9; 12 to 15 M triangles to 2.2 M.
2. Shadows: hidden real ground not drawn or cast, walls hand their shadow to the stand-in, cascades fall 4, 2, 1 with the pull-back: 2.18 M to 0.63 M triangles, 702 to 473 draws.
3. Trees and ponds copied into the far-view layer: +23 draws, +60 k triangles, bought for the look.
4. Wheat on every visible tile: +41 draws, +55 k triangles, bought for the look (owner direction).
5. Close grass ring hands over to the far wheat: 537 to 374 draws.
6. Size rule (nothing under two pixels) and decals leaving with the real ground: 374 to 289 draws, 78 to 60 SetPass.

**What looks different, and whether it is better or worse:**
- Better: trees, ponds and wheat now cover the whole far view instead of an island in the middle (`07_far_props_Switch_mix_10.png`, `08_far_wheat_Switch_mix_10.png`, strip sheets `04_..._before` and `12_..._after`).
- Same: shadows at full zoom-out (pair difference 0.07 / 255), the ground, units, caravan, buildings.
- Slightly softer: tree shadows between mix 0.1 and 0.3 (two cascades, then one).
- Gone far out, on purpose: plain grass cards (owner: grass need not show), ground decals, unit parts and camp props under two pixels, the two magenta squares (stray material-less quads in the scene).
- Not improved: cliff walls still exist only on loaded tiles; far plateaus are the coarse ground's slopes.

**Decided in place of an owner call:** the cost targets; lever order; cascade thresholds (2 x and 5 x the authored shadow distance); 4 m as the size at which a thing is copied into the far layer; far wheat share 0.5 of the far presence, baked at Switch density; ring retired at 450 m of pull-back; two pixels as the size cut, applied as a cut, not a fade; decals leave with the real ground; removing the two stray quads from `_BigWorld`.

**Only the owner's eyes can judge:**
1. Wheat far out: is it dense and tall enough, on every tile, while travelling? (`08_far_wheat_Switch_mix_10.png`)
2. Crop circles: drive over far wheat zoomed out. The far cards use the ring's trample lookup; nobody has driven it.
3. The zoom in motion: the strip is 30 steps each way; pops between steps, and the feel at real speed, need a person.
4. Small props leaving at two pixels without a fade.
5. Whether the far plateaus need real cliff walls.
6. The same two material-less `Quad` objects are in BiomeWorld, RandomWorld and GrassSandbox (not touched).
7. I closed the Editor's Hierarchy window at the start to keep it out of the frame times and reopened it at the end through the menu; it may not sit where it was docked.

**Still over target or not done:** default zoom on the Switch tier is 0.79 M triangles against 0.5 M (tile mesh weight, L6: a look trade nobody has made); SetPass and draws between mix 0.1 and 0.4 on the Switch tier (the grass ring and four or two cascades are still drawn there); tile-load hitches up to 160 ms (entry 8); no crowd baseline and no unit fade by distance (L4); worlds built before today keep every tile auto-loading until their tile index is refreshed; the far wheat bake is a manual play-mode step, not yet part of the world build.

**Resume from here:** hitch split with a profiler or a build; the mid-zoom draw count; L4 with a crowd.

**Section 6 proofs not taken:** the default-zoom capture pairs in `GrassSandbox` and `BiomeWorld`. No "before" picture of those worlds was taken at the start, so there is no pair. What stands in for it: every lever acts only above zoom mix 0 or only when a far-view mesh set is assigned (neither world has one), the `Painted/Grass` far-mode lines reduce to the old arithmetic when `_FarViewMesh` and `_StitchGrassZoomOut.z` are 0, and `_BigWorld`'s own default-zoom counts did not move (76 / 408 / 0.79 M to 72 / 378 / 0.79 M). That is reasoning plus one world's numbers, not the proof the spec asked for; a capture pair of those two worlds against commit `143c4b72` would close it.

## Entry 10 (2026-12-06, evening): profiler pass after the close (owner asked for 60 fps)

The run measured draw counts; nobody had read the profiler. Doing so found four faults, three of them made by the run itself.

**Faults found and fixed (all on `main`):**
1. `FarViewSmallThingCullSystem` left its job running into the render step. While zoomed out, Entities Graphics' culling threw a job-safety exception every frame and leaked its TempJob memory; the Editor reached 83 GB in a nine-hour session. Fix: `CompleteDependency()` in the same `OnUpdate` (commit `e9672bac`). Check: 75 s zoomed out, 0 exceptions, flat memory.
2. `FarViewRealGroundGateSystem` called `GetAllUniqueSharedComponentsManaged` and read every shader name every frame while zoomed out: 145 ms and 68 k allocations a frame. Fix: classify each material once, rescan only when the shared component count changes (`2bd79886`). Now under 2 ms for the whole `PresentationSystemGroup`.
3. Fast travel sets `Time.timeScale` to 4, which multiplied the fixed steps: physics and `TerrainStreamingSystemGroup` ran 4 to 19 times a frame (a spiral: slow frames add steps). Fix: `StrategicLodDriver` stretches `FixedStepSimulationSystemGroup.Timestep` by the time scale, so one step a frame (`2bd79886`). Fixed group 22.7 ms to 1.8 ms. NOT play-checked: physics steps are 1/15 s at full zoom-out.
4. The Game view had VSync on, so every frame time the run recorded at default zoom was pinned to 16.6 ms. Turn it off before timing (it is a per-window Editor setting).

**Shadow casters up close:** at default zoom 625 k of 800 k triangles were the ground casting shadows (real ground about 180 k, the invisible stand-in about 440 k), for no difference in the camp captures (`15_shadow_a_baseline.png` against `15_shadow_b_ground_does_not_cast.png`). `FarViewRealGroundGateSystem` now has three bands: up close neither ground casts; from the first step of the zoom the stand-in casts; once it covers, the real ground is not drawn. `RealGroundCastsShadowsUpClose` (static, default false) puts it back. Cost of the cut: hills no longer shadow valleys at default zoom. Cliff walls, trees, buildings and units still cast.

**Owner look fixes:** ground under wheat keeps its soil colour at every zoom (`StitchPlantGroundToneAt` no longer blends to the card tones); wheat `farViewPresence` 0.25 to 0.5 and `_BigWorld`'s `farViewMeshShareOfPresence` 0.5 to 1, so kept cards grow 1.4 times instead of 2.8. Far wheat re-baked: 189,642 cards, 33 MB, +170 k triangles in the far view.

**Frame times, Editor play, VSync off, PC tier, fresh session (`16_ground_no_cast_timestep_PC.tsv`; real-ground cut only, stand-in cut not yet in):**

| Mix | Before tonight (`13_`) | After |
|---|---|---|
| 0.0 | 16.3 ms (pinned) | 8.7 ms |
| 0.2 | 25.7 | 14.3 |
| 0.4 | 34.2 | 16.7 |
| 0.6 | 42.7 | 13.1 |
| 0.8 | 103.0 | 11.5 |
| 1.0 | 89.1 | 12.5 |

Counts after: default zoom 72 / 374 / 0.62 M; worst (mix 0.3) 71 / 715 / 1.57 M; far 51 / 299 / 0.80 M.

**What the profiler says is left, default zoom, about 7 units in the world:** main thread about 17 ms with the profiler on, of which simulation 10.9 ms spread thin over every group (physics 2.6, movement toolkit 2.2, the rest 0.2 to 0.7 each), rendering 5.7, Editor 5.8. Halving render scale or switching Entities Graphics off did not move the frame: it is main-thread bound, not GPU bound. Editor frame times vary 25 to 36 ms between identical runs and are far worse for some minutes after any recompile (Burst): compare counts and per-system profiler times, not frame times.

**Stand-in cut measured (`17_stand_in_no_cast_up_close_PC.tsv`, counts only: frame times in that file were taken while Burst recompiled after a merge and mean nothing):** default zoom 65 / 238 / 0.15 M (was 73 / 394 / 0.80 M at the start of the evening); mix 0.3 68 / 681 / 1.50 M; far 48 / 269 / 0.80 M. The default-zoom camera sat closer in that run than in `15_`, so part of the triangle drop is the view; the like-for-like figure from the `15_` test is 0.18 M.

**A trap met building it:** `frameCount - int.MinValue` overflows, so a "frames since last scan" check seeded with `int.MinValue` never passes. Seed with minus the interval.

**Not done:** mid-zoom draws (mix 0.1 to 0.4, about 700: the grass ring and four cascades); a crowd (the A115 session measured `DStarLiteSystem` at 169 ms a frame with 500 wandering units, and a unit archetype with chunk capacity 1); tile-load hitches; any build.

**Owner checks added:** wheat size at mid and far zoom (`14_gate_fix_PC_mix_05.png`, `13_wheat_size_soil_ground_PC_mix_10.png`); soil colour against crop circles; hills without shadows at default zoom; driving and the caravan while zoomed out (the stretched physics step).

## Entry 11: mid zoom explained, first crowd in `_BigWorld` (2026-12-07, small hours)

Editor play, PC tier, VSync off, taken after the A115 merge had settled. Frame times in the Editor still swing 2x between runs: read counts and per-system times.

**Mid zoom is no longer a draw problem.** Counts by zoom (`setpass / draws / triangles`, cascades): mix 0.1 110 / 647 / 1.03 M (4); 0.2 91 / 701 / 1.47 M (2); 0.3 91 / 730 / 1.57 M (2); 0.4 81 / 666 / 1.48 M (1); 0.5 70 / 296 / 1.04 M (1). `ZoomedShadowRange` already drops to two cascades from twice the base shadow distance and to one from five times, so there is no cascade cut left to make. At mix 0.3: sun shadows off removes 150 draws and 0.46 M triangles; the grass ring off removes 350 draws and 0.31 M triangles. A settled profile at mix 0.3 reads simulation 11.0 ms, rendering 6.3 ms, the same as default zoom (10.9 and 5.7): removing either did not move the frame. The ring's 350 draws are the only thing left to merge there, and it would buy under a millisecond in the Editor. Left alone.

**Crowd: 300 citizens cloned beside the player (`EntityManager.Instantiate` of a baked citizen, 307 agents, 23,139 entities).** Before: main thread 200 ms a frame, 168 ms of it `DStarLiteSystem` waiting on 29 `CalculateFlowFieldJob` a frame (3.4 ms each, a search of the whole 500 x 500 grid). Cause: `CrowdFlowFieldSwitchSystem` moves an agent to a flow field once 8 agents have targets within 4 m, but `FlowFieldSystem` only reused a field built for the exact same cell, so every unit in a milling crowd got its own whole-grid field, and the 50-slot ring was overwritten under units still following it. `DStarLiteSystem` is only where the wait lands (its `IsEmpty` on an enabled bit waits for the jobs chained behind that bit).

**Fix (movement toolkit, `FlowFieldSystem.cs`, `FlowFieldFollowerSystem.cs`):** a crowd request shares the nearest live field within `crowdTargetRadius`; at most two new fields are searched a frame and the rest wait in the queue (a crowd request that waited is dropped if its unit has a newer order); a follower standing on the field's own cell walks the last metres to its own target directly. Horde requests still need the exact cell.

**After, same 300:** main thread 27 ms with the profiler on (median frame 33 ms), simulation 17.7 ms, `MovementSystemGroup` 7.8 ms (was 170.7), 0.7 field searches a frame, rendering 4.6 ms, animation toolkit 1.0 ms, physics 2.5 ms. The clones walked from the spawn grid to the citizens' home ground, so routing still works; nobody has watched them.

**Still open for a crowd:** the unit root archetype holds one unit per 16 KB chunk (139 component types, 7,744 bytes: `PlaybackLayer` buffer 784, `ChangeDesignRequest` 648, `CharacterPalette` 584, `RandomTagOption` buffer 528, `BodyPart` buffer 528, `PersistedDesign` 512). Two would fit under about 7,000 bytes, four under about 3,900. The flow-field ring is 8 slots in every scene (24 MB on this grid), so a crowd with more than 8 distinct fields alive overwrites the oldest. A wandering crowd still pays 0.7 whole-grid searches a frame for fields it leaves at once when it has line of sight.

**Build test path.** `PlayerBuildFrameTimeRecorder` (development builds always, Editor behind the debug toggle "Frame time record") writes frame times by zoom band and the 15 worst frames to `persistentDataPath/perf/frame_times_<date>.tsv`. Owner steps: `Spencer/BuildPerformanceTest.md`. Checked in the Editor only; no build exists yet. `Frame Timing Stats` is off in Player Settings, so the main-thread and GPU columns read `-` in a build until it is ticked.

**Tile-load hitches split (profiler over the entry 8 crossing: 450 m at 20 m/s, 678 frames, median 26.6 ms, worst 141 ms, 75 frames over 55 ms).** Mean of those 75 frames: `EditorLoop` 43.9 ms and `Unity.Entities.Editor.UpdateHierarchySystem` 9.1 ms, both Editor only; `GrassCarpetRenderer.Update` 9.0 ms; `SceneSectionStreamingSystem` 0.4 ms; everything else at its usual size. So about 53 of a typical 83 ms hitch does not exist in a build, and the game's own share is the grass: `RebuildSharedData` runs whenever the set of loaded tiles changes, completes every chunk job, reallocates the cover arrays, rebuilds the materials and bumps `dataVersion`, which makes every ring chunk rebuild over the following frames. Not changed tonight. The fix is to keep chunks that touch no arriving or leaving tile; judge it after the first build run shows what the hitch really is there.

**Crowd at 500, from the A115 session (TestArea, 500 merged citizens, AI and movement on, zero job workers so every figure is whole CPU, Editor).** `MovementSystemGroup` 5.61 ms (Execution 3.03, Routing 1.21, Coordinator 0.79, Follower 0.43); 7.39 ms once the crowd had spread out (Routing 2.89). So the flow-field fix holds at 500. Same run: `SimulationSystemGroup` 28.6 ms, of which `UtilityAwarenessSystemGroup` 11.4 ms, animation toolkit 3.2, transforms 2.4. Awareness is now the largest crowd cost in CPU terms. With 19 workers it hides (`UtilityAISystemGroup` read 0.48 ms on the main thread at 300 in `_BigWorld`), so it matters for the three-core tiers, not for PC. Not profiled per system yet. The same session found that taking the unit root from one to two units a chunk did not move frame time: root capacity is a memory saving, not a CPU one (`Specs/CitizenEntityLayout_System.md`, section 9).

## Entry 12: crowd AI and gravity (2026-12-07 morning)

TestArea, 500 cloned citizens (25-wide grid, 1.5 m apart), AI and movement on, zero job workers so each job's time is its whole CPU cost, Editor, 300 frames each, taken once Burst had finished compiling (a recording taken during it showed `ExecuteJobFunction.Invoke` at 8.5 ms and means nothing).

| | Before | After |
|---|---|---|
| `SimulationSystemGroup` | 25.85 ms | 17.94 ms |
| `UtilityAwarenessSystemGroup` | 5.84 | 1.14 |
| `SocialAwarenessJob` | 4.67 | 0.14 (plus `FactionSpatialIndexSystem` 0.15) |
| `UnitGravityJob` | 2.02 | 0.46 |

**Social and enemy awareness** scanned every unit of a faction per thinking unit, with a `Dead` and a `LocalTransform` lookup for each (about 90 ns a candidate). `FactionSpatialIndexSystem` (GameManager group) now keeps living units by faction and 5 m cell with their positions; both searches walk cell rings outward and stop once no farther ring can hold a nearer unit. After the change 261 of the 500 were in `Talk`, so partners are still found. `EnemyAwarenessSystem` got the same search and compiles and runs, but no scene has a hostile crowd, so its saving is unmeasured.

**Gravity** cast one physics ray per unit per frame. A unit standing exactly where it last touched ground now probes every 8th update, staggered by entity; anything that moves it or clears `isGrounded` (a throw) probes again at once.

**Left for a crowd, whole CPU at 500:** `ComputeHierarchyLocalToWorldJob` 2.1 ms (the citizen layout plan's), `AStarPathJob` 1.5, `UnitMoverJob` 1.4 to 3.1 (one collider sweep per moving unit; cutting it changes how units collide), `FrustumCullingJob` 1.4, flow-field searches 0.8. Still whole-faction scans: `RetreatAwarenessSystem`, `DrunkAwarenessSystem`, `AllyAlertSystem`, `RangedAttackAwarenessSystem` (they count or test allies rather than take the nearest; three of them are driven by PlayMode fixtures that build a `FactionRegistry` by hand, so converting them means giving those fixtures the index too).

**Seen once:** the first Play session after two branch checkouts logged a Burst `NullReferenceException` from `ZombifySystem` every frame (3.3 ms a frame of logging). It was gone in the next session after a recompile.

## Entry 13: the tile-load hitch in the grass, and a crowd across the zoom (2026-12-07 evening)

All of it was run with Unity in the background (see root `CLAUDE.md`, "Never bring Unity to the front"): frame times from an unfocused Editor are slower and noisier than a focused one, so only counts and per-call times are claimed.

**Tile-load hitch, the game's share (commit `3f20d641`).** Entry 11 blamed the ring refilling its chunks. Timing `RebuildSharedData` by itself showed the cost was somewhere else: 40.2 ms a call with 21 tiles resident, almost all of it `GrassCoverGrid.CopyPreferringBakedCellsIntoSlot` copying 80,000 cover bytes a tile one byte at a time through the blob reference. It is one `MemCpy` now: 1.05 ms a call at 9 tiles. The rebuild also keeps every chunk that sits over no changed tile (per-tile placement hash; a 2 m margin for wheat row snapping): over a 300 m crossing the old path refilled 232 to 283 chunks, the new one 0. `GrassCarpetRenderer.RefillEveryChunkWhenTilesChange` (static, default false) puts the old refill back for a comparison.
- Profiler over a 180 m crossing after the fix: `GrassCarpetRenderer.Update` at most 3.8 ms in any frame (it was the third item of every hitch frame at 6 ms mean, with single calls of 40 to 50 ms). What is left in a hitch frame is `EditorLoop` (63 ms) and `UpdateHierarchySystem` (7 ms), neither of which exists in a build.
- Look: `Captures/BigWorldPerf_2026-12-07/02_grass_after_tile_crossings.png`, three stops along the crossing; wheat, grass and flowers are all there after the tile set changed under the ring.

**300 cloned citizens, the zoom held at five mixes (`01_crowd_300_zoom_mix_0_015_03_06_10.png`), PC tier:**

| Mix | SetPass | Draws | Triangles |
|---|---|---|---|
| 0.00 | 69 | 387 | 0.21 M |
| 0.15 | 81 | 648 | 1.45 M |
| 0.30 | 71 | 793 | 2.45 M |
| 0.60 | 67 | 391 | 1.81 M |
| 1.00 | 55 | 350 | 1.10 M |

Entry 11's figures without a crowd were 730 draws / 1.57 M at mix 0.3 and about 0.80 M far out, so the crowd, or something else that changed since, adds up to 0.9 M triangles at mid zoom. Not split: no run without the crowd was taken today. Main thread at mix 0.3 with the crowd: nothing of the game's above 3 ms (`WaitForJobGroupID` 2.7, `GrassCarpetRenderer.Update` 1.5, physics broadphase 1.1).

**Seen in the captures, not fixed:** every citizen's body draws flat white (faces are drawn), so the crowd reads as a white patch at every zoom. This is not a fault: they are the A115 filler garment sheets, white by design until real art replaces them (owner call MV-Q4). The player's health fell from 100 to 50 during the test (cause not looked at).

**Traps:** reading 200 profiler frames with 23 k entities through `HierarchyFrameDataView` in one `execute_code` call froze the Editor for over a minute and the reply was lost; read 30 frames. `ProfilerRecorder` on a `[Invoke]` script marker returns 0 unless the Profiler is recording. A camera target moved by hand needs the ground height (`TerrainHeightSampler.TrySampleGroundHeight`), or the camera ends up inside a hill.

**Open:** split the mid-zoom triangles with and without the crowd; a build run to see the hitch that is left.

## Entry 14: crowd ladder to 2,000, and a crowd key for the build (2026-12-07 night)

`_BigWorld`, PC tier, Editor in the background, clones of one baked citizen (15 entities each now, after A115). Frame medians are from an unfocused Editor with safety checks and are only good for comparing rows. The clones all walk to the source citizen's home and stand in one clump about 30 m across, so this is the dense case: hard on movement, easy on drawing.

| Units | Entities | Frame median, mix 0 | mix 0.3 | mix 0, 3 job workers | Draws / triangles, mix 0 | mix 0.3 |
|---|---|---|---|---|---|---|
| 0 | 15,511 | 31.7 ms | 32.0 | 21.8 | 325 / 0.18 M | 682 / 1.57 M |
| 300 | 20,011 | 41.1 | 46.5 | 33.3 | 403 / 0.21 M | 716 / 1.61 M |
| 600 | 24,511 | 43.7 | 54.4 | 40.8 | 358 / 0.24 M | 703 / 1.64 M |
| 1,000 | 30,511 | 51.2 | 63.7 | 52.0 | 361 / 0.27 M | 721 / 1.68 M |
| 2,000 | 45,511 | 83.4 | 90.1 | 76.2 | 398 / 0.37 M | 736 / 1.79 M |

- **Entry 13's open split is answered.** A crowd adds about 0.1 M triangles and 40 draws at mid zoom per 1,000 units. The 2.45 M read in entry 13 was not the crowd (a different camera spot; not chased).
- **Drawing is not what limits a crowd; the simulation's main thread is.** Three job workers ran as fast as nineteen at every size, so the frame is waiting on the main thread, not on job throughput.
- **Where the main thread goes at 2,000 (12 profiler frames, total time, of a 75 ms `PlayerLoop`):** `SimulationSystemGroup` 61.9; `MovementSystemGroup` 28.8 (routing 15.5, of which `DStarLiteSystem` 11.2 and `FlowFieldSystem` 4.2; execution 12.1, of which `PlayerBodyBlockSystem` 9.2 and `WorkstationMountPinSystem` 2.4); physics 9.9; `ItemAttachSystem` 3.9; animation toolkit 2.8 + 2.6 + ragdoll 2.4; rendering 5.7. `EditorLoop` was another 30.
- **Read those names with care.** `DStarLiteSystem`, `PlayerBodyBlockSystem`, `WorkstationMountPinSystem` and `ItemAttachSystem` do almost no work of their own. Each is the first main-thread query after a big job (`CalculateFlowFieldJob`, `UnitMoverJob`), so the wait for that job lands on it. The costs are the two jobs: `UnitMoverJob` (one collider sweep per moving unit, 6.6 ms of it run on the main thread while it waits at 2,000) and the flow-field searches (5 to 7 ms on the main thread from 300 units up, flat with crowd size). Moving these four systems off `LocalTransform` on the main thread would let the jobs overlap the rest of the frame.
- **Empty world:** 14 of the 32 ms at zero units is `EditorLoop`.

**Crowd key for the build (`CrowdStressSpawner`, development builds and Editor):** `[` clones 250 citizens in front of the player and writes frame times per crowd size to `persistentDataPath/perf/crowd_<date>.tsv`. Checked in the Editor (two batches, 508 units, file written). Owner steps added to `Spencer/BuildPerformanceTest.md`.

**Open:** the build run (no-crowd, then crowd); then, judged on its numbers, the four sync points above, `UnitMoverJob`'s sweep, and the flow-field search rate.

## Entry 15: crowd routing made cheaper (2026-12-07 late)

Same ladder as entry 14 (same clones, same spot, Editor in the background), after two changes in `com.dotsmovementtoolkit`:

1. **A trip under 20 m stays on A\*** (`NavGridSettings.crowdMinimumTravelDistance`, new, 0 = off). The crowd switch was sending every short wander through a whole-grid flow-field search.
2. **`AStarSearch.FindNodePath` pays for the nodes it visits.** Turning (1) on alone made things far worse, 193 ms a frame at 300 units with 130 ms in the follower group, and that exposed it: each request allocated and cleared three arrays the size of the grid (250,000 nodes). It keeps visited nodes in a hash map now. Same algorithm, same paths; the package's 19 EditMode tests pass.

| Units | Frame median before | After | `SimulationSystemGroup` before | After | Movement before | After |
|---|---|---|---|---|---|---|
| 300 | 41.1 ms | 25.9 | - | 14.4 | - | 2.8 |
| 1,000 | 51.2 | 42.8 | - | 28.9 | - | 9.6 |
| 2,000 | 83.4 | 67.4 | 61.9 | 57.5 | 28.8 | 26.6 |

- Routing at 2,000 went from 15.5 ms to 1.2 ms. Part of that moved into the follower group (11.4 ms), which is now where the wait for `AStarPathJob` lands.
- Also in the commit: the flow-field search's inner loop without a normalize and vector bounds test per relaxed cell (same field out; not measured by itself).
- Tried and dropped: skipping `UnitMoverJob`'s turn check for a collider that is round about its vertical axis. The unit capsule lies along Z, 0.67 m ahead of the pivot (owner change, see `Systems_Movement.md`), so it never applies to a citizen.

**What is left at 2,000, and why the Editor cannot rank it.** Summed over threads, `UnitMoverJob` is 6.8 ms, `AStarPathJob` 5.6 and `UnitGravityJob` 2.3 a frame, yet the main thread waits 13.6 ms on the first and 11.4 on the second. Jobs of that size should finish in a millisecond or two across 19 workers. My reading, not proven: Windows runs a background process's worker threads on the efficiency cores at low priority, so every parallel wait measured with the Editor unfocused is inflated. That would also explain entry 14's "3 workers as fast as 19". The build run decides it.

**Not watched:** nobody has looked at how a crowd on A* moves compared with one on a shared field; the clones did leave the spawn grid and walk off.

**Open:** the build run; then `UnitMoverJob`'s sweep, how often a wandering unit asks for a new path, and the four sync points from entry 14, in whatever order the build's numbers give.

## Entry 16: the unit capsule stood upright (2026-12-07 late, owner call)

The unit collider was a capsule lying along Z that reached 1.6 m ahead of the feet. It is now upright: radius 0.5, height 1.7, centre (0, 1.07, 0), the same 0.22 m off the ground, in `BaseUnit.prefab` and in `MaleCitizen.prefab`, which holds its own copy (Bandit and the zombies are variants of it; `PlayerUnit` is a variant of `BaseUnit`). Checked live: every `Unit` collider reads min (-0.5, 0.22, -0.5), max (0.5, 1.92, 0.5). `UnitMoverJob` now skips its turn check (two overlap queries a turning unit) for a capsule or sphere centred on the vertical axis.

Same ladder as entries 14 and 15:

| Units | Frame median, entry 15 | Now | `SimulationSystemGroup` | Now | Movement | Now |
|---|---|---|---|---|---|---|
| 300 | 25.9 ms | 27.5 | 14.4 | 14.7 | 2.8 | 2.2 |
| 1,000 | 42.8 | 35.3 | 28.9 | 26.1 | 9.6 | 5.1 |
| 2,000 | 67.4 | 44.9 | 57.5 | 32.5 | 26.6 | 7.0 |

At 2,000, summed over threads: `UnitMoverJob` 6.8 to 1.1 ms, `AStarPathJob` 5.6 to 1.2, `UnitGravityJob` 2.3 to 1.1. Not a like-for-like state: 1,232 agents were active at the sample against 1,969 before. My reading is that the forward capsule kept units wedged against trees and each other's destinations and asking for new paths, and that upright ones arrive and stop; nobody watched it, the camera was not on the crowd. From entry 14 to here the 2,000-unit frame went 83 to 45 ms and movement 28.8 to 7.0.

**Changes with the shape, none checked in play:** melee and thrown-item hits, mouse picking and anything else that tests the unit capsule now meet a body 1 m across standing over the feet, where it used to be a 1.9 m bar pointing forward. Units pass 0.5 m from a wall on every side. `PlayerBodyBlockSystem` and `CaravanCrashSystem` probe at 0.9 m height, which the new capsule still covers.

**Largest items left at 2,000 (main thread):** physics 5.1, movement 7.0, `ItemAttachSystem` 3.0 (a wait, see entry 14), `EditorLoop` 27. **Open:** the build run.

## Entry 17: the first player build, benchmarked by an autopilot (2026-12-08, owner away, owner's go-ahead)

**The build.** Development build of `_BigWorld` alone, Windows, Mono, to `C:\Users\spenc\StitchPunkBuilds\BigWorldBench` (outside the repository). First build 787 s and 908 MB; a rebuild after a script change is about 90 to 140 s. `BuildPipeline.BuildPlayer` was run from `execute_code` inside `EditorApplication.delayCall`; the scene list in Build Profiles was not touched.

**Three things only a build shows, all fixed:**
1. It did not compile: `MergedBoneLayoutBuilder.Build` read `RigAsset.sourcePrefab`, which exists only under `UNITY_EDITOR`. Guarded (baking never runs in a player).
2. No grass, outlines or trample: `Painted/Grass`, `Hidden/SilhouetteOutline`, the two `StitchTrample` shaders and `Custom/ViewSpaceNormalsCapture` are found by name and nothing references them, so the build stripped them. Added to Always Included Shaders.
3. Still no grass: a build holds two copies of each `GrassCoverSettings` and `GroundPlantSet` (one loaded with the scene, one with the baked tiles' content archive), and `GroundPlantSet.TryGetPlantId` matched covers by object. It falls back to the asset name now. Grass and wheat draw in the build (`Captures/BigWorldPerf_2026-12-08/04` to `06`).

**The autopilot.** `BenchmarkAutopilot` (development builds, started with `-benchmark`): vsync off, five held zoom levels, the real zoom transition both ways, 300 m of travel up close and far out, then a crowd in steps of 250 to 2,000 (`CrowdStressSpawner`), a row per leg in `persistentDataPath/perf/benchmark_<date>.tsv`, screenshots, and four 2-second profiler captures (`.raw`, open with `ProfilerDriver.LoadProfile`). It quits by itself after about six and a half minutes. `-job-worker-count N` is Unity's own switch. Frame Timing Stats is now on in Player Settings, which is what fills the main-thread and GPU columns.

**Results, 1920 x 1080, PC tier, RTX 4060 laptop, i9-13900H, medians (tables in `Captures/BigWorldPerf_2026-12-08`):**

| Leg | 19 workers: frame / main thread / GPU | 6 workers |
|---|---|---|
| No crowd, up close | 17.0 / 17.7 / 5.1 ms | 15.1 / 13.8 / 5.0 |
| No crowd, mix 0.3 | 23.5 / 23.8 / 11.4 | 17.5 / 15.6 / 13.5 |
| No crowd, far out | 24.8 / 25.6 / 6.4 | 17.9 / 16.9 / 7.2 |
| Travel up close (worst frame) | 24.2 (75) | 17.3 (36) |
| Travel far out (worst frame) | 26.5 (68) | 19.6 (31) |
| 250 units, up close | 28.5 / 29.7 / 6.6 | 23.0 / 22.3 / 6.3 |
| 500 | 33.7 / 35.1 / 8.1 | 30.6 / 30.8 / 8.5 |
| 1,000 | 44.5 / 46.3 / 9.1 | 39.8 / 39.9 / 10.5 |
| 2,000 | 78.1 / 78.6 / 12.4 | 71.5 / 69.4 / 11.1 |
| 2,000, mix 0.3 | 74.8 / 76.6 / 20.7 | 76.7 / 75.9 / 21.0 |

- **The GPU is not the limit anywhere.** 5 ms up close, 11 to 13 at mid zoom, 21 at mid zoom with 2,000 units. The frame is the main thread.
- **The world with nobody in it is already at the edge of 60 fps** (13.8 to 17.7 ms of main thread), and every 250 units add about 6 ms.
- **Fewer job workers is faster.** Six beat nineteen on every no-crowd leg by 2 to 8 ms, and three (run before the grass fix, so not comparable row for row) beat nineteen without a crowd as well: 11.8 against 16.1 ms. The 13900H has 6 fast cores; with 19 workers the main thread waits on jobs that landed on the slow ones. Capping `JobsUtility.JobWorkerCount` at start-up is a free win on this class of CPU. Not done: it wants a rule (fast-core count), not a constant.
- **Tile loading in a build:** worst frame during 300 m of travel was 31 to 36 ms with six workers. The hitch entries 8 to 13 chased is gone.
- **Profile of the build with no crowd (20 ms frame while recording):** `SimulationSystemGroup` 8.1 ms, the render loop on the main thread 6.3, presentation 1.2, MonoBehaviour updates 1.9. No single system in the 8.1 is above 1.7 ms (fixed step 1.7, movement 1.4, items 0.8, late simulation 0.8, terrain 0.5): it is the sum of a few hundred systems each doing a little, mostly waiting on a small job.
- **At 1,000 units (45 ms while recording):** simulation 28.9: movement 7.9 (follower 3.8, `PlayerMoveSystem` 3.7), fixed step 5.5 (physics solve 3.0), items 3.9 (`ItemAttachSystem` 2.8), presentation 2.7, `GameManagerSystemGroup` 2.5, late simulation 2.2, animation toolkit about 4.5 across its three groups, terrain 1.8 (`TerrainSpawnSystem` 1.3, which should not grow with units). The render loop stays at 7.

**Read with care.** One run each; a run made while the compile gate was running read 20 to 40% slower and was thrown away, and the very first run (before any fix) read 110 ms at 2,000. The crowd is clones of one citizen that walk into two clumps. The citizen's head is the SDF part sheet; body garments are the white filler sheets.

**Open:** a job-worker rule; the per-unit main-thread waits (`PlayerMoveSystem`, `ItemAttachSystem`, `PlayerBodyBlockSystem`); why `TerrainSpawnSystem` and `GameManagerSystemGroup` grow with units; the empty-world 8 ms of simulation (system count); a Rive `NullReferenceException` at start-up in the build (`RiveCanvasRenderer.LogInputErrorWarningsIfNeeded`).

## Entry 18: Main Thread Frame Time, Phases 0 to 2 (2026-12-08)

Spec: `MainThreadFrameTime_System.md`. No player build was made in this sitting, so nothing below is a benchmark result: the Phase 0 numbers are read from entry 17's captures, and the Phase 2 numbers are from the Editor and only rank changes.

**Phase 0, measurement.**
- `BenchmarkAutopilot` writes two more columns, `fixed_steps_per_frame` and `job_wait_ms` (main-thread time inside `JobHandle.Complete`), and the header says how the worker count was found. Not yet run in a build.
- `ProfilerCaptureJobWaitReport.WriteReport(rawPath)` (Editor, from `execute_code`) turns any of the autopilot's `.raw` captures into `<capture>_job_waits.tsv`: wait and total per system on the main thread, and fixed steps per frame.
- **Cause C is confirmed.** 6-worker captures: 0.95 steps a frame with no crowd (15.7 ms frames), 2.34 at 1,000 units (38.1 ms; 47 of 53 frames ran two or three), 3.6 at 2,000 (58.5 ms; 24 of 35 frames ran four). A step is about 1.4 ms at 1,000, so capping at two is worth about 0.5 ms there and 2.5 ms at 2,000.
- **The main thread waits on jobs for 17.65 of 38.1 ms at 1,000 units**, 34.2 of 58.5 at 2,000 and 1.9 of 15.7 with no crowd. The four named systems hold 8.7 ms of it (`PlayerMoveSystem` 3.95, `ItemAttachSystem` 1.96, `PlayerBodyBlockSystem` 1.71, `WorkstationMountPinSystem` 1.06). The full table is in the spec, section 3.2.

**Phase 1, job worker rule.** `JobWorkerRule` (`Assets/_Scripts/Core`): fast cores from Windows' efficiency classes, one left for the main thread, clamped 2 to 8; `-job-worker-count` wins; the Editor is left alone. On the benchmark laptop the detector reads 6 fast cores, so the build gets **5 workers**, one fewer than the 6 entry 17 measured. Before: 19. After: not measured, it only acts in a build.

**Phase 2, the four systems.** `PlayerMoveSystem`, `PlayerBodyBlockSystem` and `WorkstationMountPinSystem` schedule a job each; `ItemAttachSystem` is a job that writes to the end-of-simulation command buffer. Editor, `_BigWorld`, 1,008 units, 19 workers, medians over about 350 frames:

| | Before | After |
|---|---|---|
| `PlayerLoop` | 33.8 and 34.4 ms (two reads) | 35.1 |
| `SimulationSystemGroup` | 22.8 and 22.1 | 24.8 |
| The four systems together | 5.3 | 0.2 |
| `MovementSystemGroup` | 5.2 and 5.6 | 6.6 |
| `ItemSystemGroup` | 2.5 | 3.5 |

- **The frame did not move.** The four systems are gone from the profile, and the same waits sit on the next system that touches the same component on the main thread: `FlowFieldFollowerSystem` 3.14 ms (it calls `CompleteDependency()`), `SetupUnitMoverDefaultPositionSystem` 3.12, `ThrownItemSystem` 2.00. All three read 0.00 to 0.10 ms in the build capture. A sync point removed in the middle of a chain buys nothing until the chain is clear to its end.
- **Not reverted yet, and that is a call for the build.** The rule is that a phase that does not move its number goes; the number is the benchmark's, and the Editor only ranks. The Editor's ranking says no gain. Phase 2 is one commit so it reverts cleanly.
- A first "after" read taken 45 s after the spawn was 52 ms with 4.5 fixed steps a frame; a second, a minute later, was 35.1. Editor reads of a crowd that is still spreading out are not comparable.
- Checked in play by writing components from `execute_code` (no keyboard, nobody watching the screen): a player placed 0.3 m inside a hostile is pushed out and one walking into it gets no closer than 0.85 m (block radius 1.0); a roll from 1.3 m in front of a frozen hostile ends 2.75 m behind it; a mounted player sits exactly on the mount point, 1.93 m above the caravan's origin, with no fall speed; an item given a socket and an attach request is parented at the socket origin with the request off.

**Closed by entry 19:** the benchmark build ran; Phase 2 was reverted and the worker rule kept.

## Entry 19: the benchmark build for Phases 0 to 2, with Simulation Tiers on main (2026-12-08, owner's go-ahead)

**Two builds from the same tree** (`775be203`, which holds the whole Simulation Tiers run): `BigWorldBench` with Phase 2 and `BigWorldBench_NoPhase2` with only commit `46f56289` taken out. Unity was closed for every run (owner's idea); it was open for entry 17. One run each, about six and a half minutes.

**Two faults only the build showed, both from the Simulation Tiers run, both fixed first:**
1. It did not compile: `HeroHouseholdSystem.OnCreate` is Burst-compiled and called `CreateEntity(typeof(PopulationSnapshot))`, a managed array (BC1028). `f70607d9`.
2. It crashed in the first seconds inside `EntityManager.AddComponent`. The saved hero slots put a 4 KB `PopulationSnapshot` on the Player, which already carries the trade board (4.6 KB) and the cut-tree ledger (4.1 KB): 13,440 + 4,672 bytes against a 16,320 byte chunk. The Editor only logs an exception for it. The saved copy is on the GameData entity now (`775be203`); `Gotchas.md` has the trap.

**Mean frame, ms (job wait on the main thread in brackets):**

| Leg | Phase 2, 6 workers | No Phase 2, 6 workers | Phase 2, rule (5 workers) | Phase 2, 19 workers | Entry 17, 6 workers |
|---|---|---|---|---|---|
| No crowd, up close | 8.3 (0.8) | 8.6 (1.0) | 10.0 (1.1) | 14.3 (2.9) | 14.0 |
| No crowd, far out | 10.9 (1.3) | 11.3 (1.3) | 10.1 (0.9) | 16.4 (3.2) | 17.2 |
| Travel up close | 11.4 | 12.4 | 9.7 | 16.9 | 17.1 |
| 250 units | 16.3 (4.8) | 16.1 (4.8) | 13.6 (4.0) | 24.6 (7.5) | 22.5 |
| 500 | 20.0 (7.6) | 20.3 (7.9) | 19.1 (7.3) | 27.5 (10.3) | 30.8 |
| 1,000 | 26.2 (12.8) | 27.0 (13.1) | 28.1 (14.2) | 34.9 (17.3) | 39.9 |
| 1,500 | 34.2 (18.9) | 32.5 (17.9) | 38.2 (21.1) | 36.1 (18.4) | 46.1 |
| 2,000 | 38.2 (22.5) | 39.2 (22.9) | 37.9 (22.5) | 42.5 (23.8) | 69.6 |

Fixed steps a frame at 6 workers: 0.5 to 0.9 with no crowd, 1.6 at 1,000 units, 2.3 at 2,000 (2.6 at mid zoom).

- **Phase 2 does not move its number: reverted.** With and without it the sixteen crowd legs differ by 3% on average and swap sign from leg to leg; job wait is the same. The Editor's reading (entry 18) was right: the four waits pass to `FlowFieldFollowerSystem`, `SetupUnitMoverDefaultPositionSystem` and `ThrownItemSystem`. The job versions stay in commit `46f56289` for Phase 5 to re-apply with those three.
- **Phase 1 is kept.** Left to Unity (19 workers) the same build is 5 to 6 ms slower with no crowd and 7 to 9 ms slower at 1,000 units than with 5 or 6. Five (the rule) against six is inside the noise: five reads better with no crowd and at 250, six at 1,000 and 1,500.
- **Every row is far below entry 17** (1,000 units 39.9 to 26.2 ms, 2,000 units 69.6 to 38.2, same worker count). The cause was not separated. The likeliest is Unity being closed: with it open the machine had 0.4 GB of 31.7 free. So entry 17's absolute numbers are not a baseline any more; compare against this entry, with Unity closed.
- **Where the frame is now:** at 1,000 units the main thread spends 12.8 of 26.2 ms waiting for jobs, and at 2,000 it is 22.5 of 38.2. No crowd is inside 60 fps on every leg (8 to 14 ms); 250 units is the edge (16.3).
- **Simulation Tiers cost nothing here because it does not run here.** `_BigWorld` bakes no tier settings, district or world clock objects, so nearly all the new systems are gated off. Its always-on edits (mover, approach command, damage events, 125 bytes a unit) did not make any leg slower than entry 17.

**Read with care.** One run per column; legs next to each other differ by 1 to 3 ms between identical builds. The player build crashes on quit, after the table is written (not looked into). Tables: `persistentDataPath/perf/benchmark_2026-12-08_14-48-19` (Phase 2, 6), `_14-55-35` (no Phase 2, 6), `_15-02-14` (rule), `_15-08-54` (19).

**Open:** Phases 3 to 6. A tiers benchmark needs the tier objects added to `_BigWorld`'s subscenes first (`SimulationTierSceneSetup`). The wait chain is longer in a tier scene: `HouseholdWitnessSystem`, `MobFormationSystem`, `FillerPopulationSystem` and `MobReinforcementSystem` read positions on the main thread after movement.

## Entry 20: detail by distance and zoom, and the wander re-path fault (2026-12-08, owner's "run free" pass)

**Read from the entry 19 capture first** (1,000 units, 6 workers, job work summed over workers 70.5 ms a frame): `AStarPathJob` 9.95, `UnitMoverJob` 7.33, `UnitGravityJob` 5.31, `ComputeHierarchyLocalToWorldJob` 4.07, `FrustumCullingJob` 2.63, then a long tail under 2 ms each. `ProfilerCaptureJobWaitReport.WorkerJobReport(rawPath, count)` prints this list for any capture.

**Built (commit `32843279`):**
1. **Wander re-pathed every frame.** `MovementCommands.RunApproach` scattered the waypoint with a seed that included the time, so the goal moved every frame and every wandering unit ran a full path search every frame (93,259 goal changes in 120 frames, about 780 searches a frame). The seed is the unit and the waypoint now. `AStarPathJob` 9.95 to 0.47 ms.
2. **One level of detail per unit** (`UnitBodyLodSystem`, rules in `UnitBodyLodRules`): the less detailed of distance to the focus (25 / 50 / 90 m) and strategic zoom (0.15 / 0.45 / 0.8). It writes `AnimLod.level` (animation rate), `Gravity.groundProbeEveryNthUpdate` (1, 2, 4, 8; new field in the movement package) and `Movement.usesNavGridCollisionOnly` (from level 1; the Crowd tier keeps it on). The player is never touched. `MaleCitizen` has `addDistanceLod` on. `UnitMoverJob` 7.33 to 0.62 ms, `UnitGravityJob` 5.31 to 1.68.
3. **Fixed-step cap, MT-D3** (Phase 3 of the Main Thread spec): `World.MaximumDeltaTime` is two fixed steps, set in `StrategicLodDriver`. 2,000 units at mid zoom 2.61 to 2.0 steps a frame.
4. `_BigWorld_Sub.unity` has the tier objects now (`SimulationTierSceneSetup`), so tiers run in this benchmark. The file is git-ignored; a regenerated world needs them added again.

**Benchmark, Unity closed, 6 workers, mean ms (job wait in brackets). After = mean of two runs.**

| Leg | Before (entry 19, no Phase 2) | After |
|---|---|---|
| No crowd, up close | 8.6 (1.0) | 8.3 (0.9) |
| No crowd, far out | 11.3 (1.3) | 11.1 (1.3) |
| Zoom out, moving | 24.7 | 11.8 |
| Travel up close | 12.4 | 11.3 |
| 250 units | 16.1 (4.8) | 16.4 (4.6) |
| 500 | 20.3 (7.9) | 21.3 (7.5) |
| 1,000 | 27.0 (13.1) | 22.8 (9.8) |
| 1,500 | 32.5 (17.9) | 28.4 (13.7) |
| 2,000 | 39.2 (22.9) | 32.7 (16.5) |

All sixteen crowd legs averaged: 30.9 to 27.7 ms (10%), job wait 15.1 to 11.6 ms (23%), 95th percentile 45.5 to 36.9. Job work at 1,000 units: 70.5 to 39.7 ms summed over workers.

- **Kept.** The gain is from 1,000 units up and in the zoom moves. At 500 and below nothing changed: the frame there is not job work.
- **Not separated:** the four changes and the tiers switching on were measured together. The capture attributes the job time (path, mover, gravity) cleanly; the zoom-out gain was not traced to one cause.
- **Run-to-run noise is large on single legs** (500 up close read 23.7 and 18.9 on the same build; 750 mid zoom 36.1 and 25.4). Judge by the averaged rows or by captures, never by one leg.

**Tried and reverted: three units a chunk instead of two.** A unit is 4,368 bytes over 114 sized component types, and each type's array is padded to 64 bytes, so three units need 17,088 of 16,320 bytes. Shrinking five half-empty buffers (`RigPartRef` 16 to 8, `AnimationCommand` and `AnimEventOutput` 4 to 1, `AStarPathWaypoint` 8 to 4, `ThreatEntry` 4 to 1) gave capacity 3 (505 chunks to 339). Crowd legs 27.1 ms against 27.3 and 28.0 for the two runs without it: no gain, reverted. Chunk density is not the lever at this size; `PlaybackLayer` (784 bytes, always 6 of 8 used) and `BodyPart` (272, always full) would have to leave the chunk to reach four.

**Where the frame is now (1,000 units, 20.7 ms in the capture):** main thread waits 8.4 ms for jobs; job work 39.7 ms summed, led by `ComputeHierarchyLocalToWorldJob` 2.9, `FrustumCullingJob` 2.2, `UnitGravityJob` 1.7, `EmitDrawCommandsJob` 1.6, `ResolveBillboardRootsJob` 1.4, `SocialAwarenessJob` 1.2, three animation sample jobs 3.3 together. No single job is over 3 ms: what is left is the count of jobs and of entities (each unit is 14 entities), not one hot loop.

**Next levers, largest first (none built):**
1. **Fewer entities a unit.** 14 linked entities a unit feed the hierarchy, culling, draw-command and bounds jobs (about 9 ms summed at 1,000). At level 2 and 3 a unit could draw as one merged quad. This is the A115 finding again (prefab child entities are the cost left).
2. **A simpler brain = fewer jobs, not fewer considerations.** Measured in the tiers run: a 3-consideration brain costs 0.75 of a 21-consideration one, because 4.3 of 6.1 ms is thirteen awareness jobs being scheduled and scanning before they look at what the brain can do. Options: (a) a per-unit capability mask baked from the brain, tested as the first line of every awareness job and used as a query filter so a job with no takers is not scheduled; (b) one merged "simple brain" job for units whose brain is only wander / flee / attack-nearest, with `UtilityBrain` off for them; (c) think less often by level (level 1 half rate, level 2 quarter), which is one multiply in `ThinkScheduleJob`.
3. **Main-thread waits still in the chain:** `ItemAttachSystem` 2.2, `TerrainSpawnSystem` 1.4, `PlayerAimSystem` 1.2, `SelectedVisualSystem` 1.1 ms at 2,000 units (Phase 5 of the Main Thread spec).

**SDF status in `_BigWorld`:** the citizen head draws the SDF part sheet. The body garments draw 8 and 16 px filler sheets through `2DPaintedShader`, eyes and mouth draw `2DArrayShader`: there is no SDF art for them to swap to, so nothing was changed. Texture memory is not what this scene is short of.

**Simulation Tiers on main:** yes, through `a306a168`; no tiers branch is unmerged (the only unmerged branches are two terrace art branches).

Tables: `benchmark_2026-12-08_16-34-21` and `_17-04-35` (after), `_17-11-43` (three a chunk). Builds: `StitchPunkBuilds/BigWorldBench_Lod` matches the tree; `BigWorldBench_Density` holds the reverted experiment.

## Entry 21: per-view captures, off-screen units, five main-thread systems (2026-12-08, same pass)

**The benchmark now captures every held zoom and, at 1,000 and 2,000 units, the mid and far views** (`BenchmarkAutopilot`; new legs `crowd_N_far_out`, captures `no_crowd_zoom_X`, `crowd_N_mid_zoom`, `crowd_N_far_out`).

**Where a 25.7 ms frame goes at 1,000 units up close (capture before this entry):** main thread waiting for jobs 10.6 ms; 336 systems' own main-thread work 7.3 ms; rendering and everything outside the systems about 8 ms. Job work is 50 ms summed over six workers and no job is over 4 ms. By view, the leading jobs are: close `ComputeHierarchyLocalToWorldJob` 3.7, `UnitMoverJob` 3.3, `UnitGravityJob` 3.2, `FrustumCullingJob` 2.6; mid and far `EmitDrawCommandsJob` 4.1 to 4.9, `FrustumCullingJob` 3.5 to 3.8, `ComputeHierarchyLocalToWorldJob` 3.5 (all three scale with entities drawn: 14 a unit).

**Built:**
1. **Five systems that walked every unit on the main thread each frame, 3.0 ms together.** `FactionSpatialIndexSystem` 0.70 and `FactionRegistrySystem` 0.59 rebuild their maps in single-threaded jobs now (a clear job, then a fill job; a reader's `GetSingleton` waits if the job is still running). `StartingWeaponSpawnSystem` 0.62, `ThrownItemHitSystem` 0.57 and `DeathTierSelectionSystem` 0.50 ask a query's enabled bits first and return when there is nothing to arm, nothing in flight, nobody revived.
2. **Off-screen units were never switched off.** `AnimVisibleMirrorJob` took `EnabledRefRO<CameraVisible>` with `[WithAll(AnimVisible)]`, so it only visited units where both were already on and could not turn either way: every unit animated always. It is `[WithPresent]` on both now (`CameraVisibilityTests`).
3. **Visibility is the camera's four side planes, not the view circle** (`CameraSidePlanes`, written by `AudioManager` beside `CameraView`; `CameraView` is unchanged for its simulation users). The circle is clamped to 120 m around the point under the camera, which in the far views is 240 m from the player: with the mirror fixed, the circle alone froze every unit from mid zoom out. Margins are 2 m to become visible and 3 m to stay, measured square to the plane (4 and 7 m kept 990 of 1,000 "on screen" because the close view's top and bottom planes lie shallow to the ground).
4. `FaceCameraJob`, `WindUpFlashJob` and `WindUpSwellJob` skip off-screen units; the flash job stops at its first already-clear part when the unit is not aiming (one lookup a unit instead of sixteen).

Checked in play with Burst on: close view 206 of 1,007 units animate (98 truly in view), mid and far all 1,007; no unit in view was frozen in any reading.

**Benchmark, Unity closed, 6 workers, mean ms; two runs each.**

| Rows averaged | Entry 19 | Entry 20 | Visibility only | This entry |
|---|---|---|---|---|
| Eight crowd sizes, up close | 28.8 | 25.5, 26.6 | 24.1, 27.2 | 22.2, 22.7 |
| Eight crowd sizes, mid zoom | 33.0 | 29.1, 29.5 | 30.9, 30.8 | 26.9, 28.3 |
| 1,000 up close | 27.0 | 21.5, 24.2 | 23.1, 25.7 | 22.2, 21.6 |
| 2,000 up close | 39.2 | 32.2, 33.2 | 32.4, 34.1 | 27.0, 30.1 |
| 750 up close | 26.8 | 28.5, 30.8 | 20.4, 23.7 | 19.4, 19.8 |

- **Kept.** About 3.5 ms up close and 1.5 ms at mid zoom over entry 20. The main-thread wait did not move (10.6 to 11.0 ms): the gain is the five systems' own work.
- **The visibility fix on its own did not move the frame** (middle column: built with the 4 and 7 m margins, where almost nothing was culled). It is kept as a correctness fix and for the job time at the close view; its own frame gain with the 2 and 3 m margins was not measured separately.
- No crowd and the held zooms are unchanged (8.2 to 16.8 ms). `zoom_held_0.30` is the slowest no-crowd view at 16 ms; its capture is in this run's files and has not been read.

**Trap met:** after editing a Burst job's body the Editor kept running the old compiled job until it was restarted (the live counts matched the previous code exactly; with Burst off they matched the new). A player build is not affected. Check a changed job's behaviour with Burst off before believing an Editor reading.

**What is left, largest first:**
1. **Main-thread waits, 10.6 ms at 1,000 units.** `ItemAttachSystem` 1.8, `TerrainSpawnSystem` 1.1, `SolveAndIntegrateSystem` 0.9, `PlayerBodyBlockSystem` 0.8, `SelectedVisualSystem` 0.7, `PlayerAimSystem` 0.7, then a tail. Phase 2 showed that turning one of these into a job only passes the wait to the next reader; the chain has to be cut at the systems that read positions after movement (Phase 5).
2. **Entities drawn per unit** (owner call, asked 2026-12-08): 14 entities a unit feed hierarchy, culling, draw commands and bounds, about 10 ms summed in the far views.
3. **Rendering outside the systems, about 8 ms**, not yet broken down.
4. **The long tail of systems**: 330 systems at 0.01 to 0.05 ms of scheduling each is about 4 ms.

Tables: `benchmark_2026-12-08_18-26-19`, `_18-33-50` (this entry), `_17-53-06`, `_18-00-30` (visibility only). Build: `StitchPunkBuilds/BigWorldBench_MainThread`.

## Entry 22 (2026-12-09): main-thread job waits tried on a branch; eyes and mouth folded into the head

**Job waits (branch `spec/main-thread-waits`, commit dedf0aa8, not on main).** 13 systems changed so they stop touching transforms on the main thread. Two Editor benchmark rounds (`benchmark_2026-12-09_14-08-46`, `_14-21-15`). No job-safety errors to 2,000 units.

- The changed systems stopped waiting, but each round the wait moved to the next main-thread reader. Round 1 moved it to ThrownItemHit, WorkstationSummon, PlayerRollStart, WorkstationSummonSpawn, TerrainSpawnDespawn. Round 2 moved it to FormationOffsetSystem 2.21 ms, DoorSystem 1.08, CaravanBoardSystem 0.65, SpawnStateInitSystem 0.51, SimulationTierAssignmentSystem 0.37.
- Total wait at 1,000 units in the Editor: 13.83 to 12.92 ms. That is inside Editor noise (legs swing 5 to 10 ms).
- About 75 system files still read transforms or movement on the main thread. Estimate: 4 to 6 ms at 1,000 units, and only once nearly all are handled.
- Traps found: `SystemAPI.GetBuffer<T>` registers the system as a writer (use a read-only `BufferLookup`); a job that writes an enabled bit makes every later `IsEmpty` on that bit wait, so ThrownItemSystem and PlayerAimSystem stay on the main thread with an early-out.
- **Verdict: unproven.** Needs a player-build A/B against `StitchPunkBuilds/BigWorldBench_MainThread` (owner go-ahead per sitting). Not played on that branch: body-block, mount pin, item attach, thrown items, summon.

**Entities a citizen (main, commit after 01abe8d0).** A116 slot frame tracks: eyes and mouth are slots of the head. 14 to 12 entities. No benchmark run yet; run one after the remaining cuts (empty transforms, neck into torso, bulge into trousers, body as one draw).


## Entry 23 (2026-12-09): citizen at 4 entities with a one-draw SDF body, player build A/B

**What changed between the builds.** Baseline `StitchPunkBuilds/BigWorldBench_MainThread` (tree 01abe8d0, citizen 14 entities, body 4 draws plus head, eyes, mouth). New `StitchPunkBuilds/BigWorldBench_Body` (tree b4ec24ea, citizen 4 entities: main, design, body, head; body one draw with SDF layers and twelve packed tints; no `Visual`, `MaleUnitVisual` or merged root). Nothing else of weight differs. Both development builds, 1920x1080, vsync off, `-job-worker-count 6`, Unity closed.

**Runs.** Baseline `benchmark_2026-12-08_18-26-19`, `_18-33-50` (made yesterday). New `benchmark_2026-12-09_17-50-00`, `_17-57-42`. Two runs averaged each side.

| Crowd legs, mean ms | Baseline | 4 entities | Change |
|---|---|---|---|
| Up close (all sizes) | 22.5 | 20.3 | -10% |
| Mid zoom (all sizes) | 27.6 | 23.7 | -14% |
| Far out (1,000 and 2,000) | 32.0 | 24.1 | -25% |
| 1,000 up close / mid / far | 21.9 / 29.5 / 27.6 | 19.5 / 22.3 / 22.1 | -11% / -24% / -20% |
| 2,000 up close / mid / far | 28.5 / 36.6 / 36.4 | 24.9 / 29.6 / 26.2 | -13% / -19% / -28% |
| Job wait at 1,000 mid, 2,000 mid | 13.0, 20.1 | 8.9, 15.1 | |

- No-crowd legs (zoom, travel) did not move: differences of -8% to +17% with single runs swinging as much (`travel_up_close` 11.97 then 9.69 on the same build). Few citizens are on screen there.
- One outlier: the second new run read 31.1 and 38.2 ms at 1,500 units where the first read 22.6 and 26.3, so that size shows +3%. Every other crowd size from 500 up improved by 7 to 28%.
- Limits of this reading: two runs a side, and the baseline runs are a day old. The crowd clones one citizen into a tight clump, which favours drawing and stresses movement.
- The player process ends with a segmentation fault at shutdown on the new build (after `# finished` is written and all modules have cleaned up). The tables are complete. Not looked into.
- **Verdict: kept.** The entity cut is worth about a tenth of the frame up close and a fifth to a quarter zoomed out with a crowd on screen.

**Still open:** `spec/main-thread-waits` has no build A/B yet (it needs its own build from that branch against `BigWorldBench_Body`).

## Entry 24 (2026-12-09): job waits branch, player build A/B

**Builds.** Baseline `BigWorldBench_Body` (main, b4ec24ea), three runs: `benchmark_2026-12-09_17-50-00`, `_17-57-42`, `_18-52-29`. New `BigWorldBench_Waits` (`spec/main-thread-waits` at 099314b5 = main plus 18 systems moved off the main thread), two runs: `_18-44-40`, `_18-59-55`. Same settings as entry 23. Both built headless through `BenchmarkPlayerBuild.BuildFromCommandLine`.

The first build of the branch failed: Burst BC1064, a `[BurstCompile]` static helper in `SimulationTierAssignmentSystem` returned an `Entity` by value. The Editor and the offline gate do not catch this; only the player build does. Fixed with an `out` parameter (099314b5).

| Crowd legs, mean ms | Baseline | Job waits | Change |
|---|---|---|---|
| Up close (all sizes) | 20.2 | 17.2 | -15% |
| Mid zoom (all sizes) | 26.7 | 24.7 | -7%, not trustworthy, see below |
| Far out (1,000 and 2,000) | 25.2 | 19.1 | -24% |
| 1,000 up close: frame / job wait | 18.6 / 7.9 | 15.9 / 6.2 | |
| 2,000 up close: frame / job wait | 28.6 / 15.2 | 21.9 / 11.7 | |

- **Mid zoom drifted during the evening.** In the last baseline run and the last job-waits run every mid-zoom leg read about 27 ms from 250 units to 2,000, and `zoom_held_0.30` with no crowd read 24.9 against 15.7 an hour before. Both builds, so it is the machine (the GPU is the limit at that zoom; heat is the likely cause), not the branch. Mid-zoom rows of this entry are not evidence either way.
- The 250 up close leg read 23.2 then 11.3 on the new build; one bad run, no pattern.
- No-crowd legs unchanged beyond noise.
- **Verdict: keep, merge after a play check.** Nobody has watched the branch play. The merge and the check are the first step of `Plans/FrameTimePass2_Run.md`.


## Entry 25 (2026-12-09): Cached Sun Shadows, Phase 0: the shadow pass is not the mid-zoom GPU cost

Spec `Plans/CachedShadows_System.md`. Editor play mode, `_BigWorld`, 1920x1080 Game view, RTX 4060 laptop, default (PC) tier, no crowd, zoom held with `BigWorldZoomHold`, sun shadows switched `Soft` / `None` in alternation, medians over 90 to 100 frames, three rounds for counts and five for GPU time. No player build was made: none exists with `-benchmark-off-zoomed-shadows`, and a build needs the owner's go-ahead.

| Zoom mix | Sun shadows | Draw calls | Triangles | Shadow casters | Shadow pass GPU ms | Opaque pass GPU ms | Whole render graph GPU ms |
|---|---|---|---|---|---|---|---|
| 0.10 (reach 292 m, 4 cascades) | on | 557 to 559 | 1.03 M | 178 to 182 | 0.05 to 0.06 | 3.8 to 4.1 | 5.6 to 6.1 |
| 0.10 | off | 377 to 379 | 0.77 M | 0 | 0 | 3.8 to 4.7 | 5.4 to 6.7 |
| 0.30 (reach 707 m, 2 cascades) | on | 659 to 665 | 1.57 M | 135 to 139 | 0.10 | 8.7 to 8.8 | 10.5 |
| 0.30 | off | 515 to 526 | 1.11 M | 0 | 0 | 8.7 to 9.3 | 10.2 to 10.9 |

- **The shadow pass costs 0.10 ms of GPU at mix 0.30**, and switching the sun's shadows off moves the whole frame by 0.2 to 0.3 ms at most (inside the noise of the last round). It is 135 to 139 draw calls and 0.46 M triangles. Both are under the stop rule (3 ms or 150 draw calls), so Cached Sun Shadows is not built.
- **The mid-zoom GPU cost is the opaque pass**: 8.8 ms at mix 0.30 against about 4 ms at mix 0.10, with or without shadows. The Editor's 10.5 ms for the whole graph matches the player build's 11.2 ms at the same zoom (Frame Time Pass 2, finding 3), so the Editor reading can be trusted for this. This narrows task D1 of `FrameTimePass2_Run.md` to what is drawn in `DrawOpaqueObjects` at that zoom (pixels shaded more than once is the likely kind of cost: the triangle count rises by half and the time more than doubles).
- **How the GPU time was read.** `UnityEngine.Profiling.Recorder.Get(name)` with `enabled = true`, then `gpuElapsedNanoseconds` each frame. Names that return time under the render graph: `MainLightShadow`, `DrawOpaqueObjects`, `ExecuteRenderGraph`. `FrameTimingManager.gpuFrameTime` reads about 0.8 ms in the Editor whatever is drawn and is of no use there.
- Probes of the two technical decisions (static shadow layer, capture camera) both worked; the results are in the spec's section 11 for whoever picks it up for the look.

## Entry 26 (2026-12-09 to 12-10): Frame Time Pass 2, four build rounds

Spec `Plans/FrameTimePass2_Run.md`. Same machine and settings as entry 23 (1920x1080, vsync off, PC tier, 6 job workers, development build), Unity closed during every run, 120 s idle between runs, builds alternated in one sitting. Every number below is a mean over the runs named; mid-zoom means zoom mix 0.30. Every run still ends with the exit crash (code -1073741819, `UnityPlayer.dll` offset `0x1dd029`, in every build since 2026-12-08); the tables are complete before it.

**Builds and tables.**

| Build | What it is | Tables (`benchmark_...`) |
|---|---|---|
| `BigWorldBench_Waits` | Baseline: main before this run (entry 24's branch) | `2026-12-09_21-09-56`, `_21-28-14`, `_21-46-27` |
| `BigWorldBench_Pass2` | Round 1, main at 091576f4 | `_21-00-31`, `_21-19-05`, `_21-37-21`, `_22-04-38`, `_23-08-24` |
| `BigWorldBench_Pass2b` | Round 2, main at 387834dd | `_22-58-52`, `_23-17-31`, `_23-35-41`, `2026-12-10_00-12-04` |
| `BigWorldBench_Pass2c` | Round 3: early ring hand-over | `2026-12-10_00-28-52`, `_00-47-24`, `_01-15-13`, `_01-37-59`, `_02-17-08`, `_02-35-43`, `_02-54-16` |
| `BigWorldBench_Pass2d` | Round 4: outline passes off by mix 0.25 | `2026-12-10_01-28-41`, `_01-47-17`, `_01-56-36`, `_02-07-24`, `_02-26-24`, `_02-45-00` |

Switch runs: grass ring off `2026-12-09_21-55-32`; outlines off `_22-13-43` and `2026-12-10_01-05-57`; cached shadows on `2026-12-09_22-22-48`; spread crowd `_22-31-54`; early ring hand-over (on Pass2b) `_23-26-35`, `2026-12-10_00-03-00`; ground plants off `2026-12-09_23-44-46`, `2026-12-10_00-56-40`; one fixed step `2026-12-09_23-53-52`; late ring hand-over (on Pass2c) `2026-12-10_00-38-08`.

| Leg, mean ms (95th percentile) | Baseline | Round 1 | Round 2 | Round 3 | Round 3, late runs | Round 4, late runs |
|---|---|---|---|---|---|---|
| No crowd, mix 0.15 | 11.1 (12.8) | 11.4 (14.9) | 11.8 (16.3) | 10.2 (14.6) | 11.0 (12.5) | 11.4 (15.8) |
| No crowd, mix 0.30 | 13.5 (17.1) | 14.1 (17.1) | 14.2 (16.9) | 9.3 (12.1) | 9.4 (9.8) | 8.9 (12.7) |
| No crowd, mix 1.00 | 12.6 (16.7) | 10.1 (14.7) | 9.1 (12.2) | 9.7 (13.8) | 10.6 (15.4) | 10.9 (15.2) |
| Zoom out, real transition | 15.8 (22.8) | 11.9 (18.3) | 10.5 (17.6) | 11.0 (16.6) | 10.8 (15.5) | 11.1 (16.0) |
| No crowd, mid zoom, after the travel legs | not measured | not measured | not measured | 16.5 (17.1) | 16.7 (17.2) | **11.6** (16.6) |
| 250 mid zoom | 16.8 (17.5) | 16.7 (17.1) | 16.4 (16.9) | 16.7 (17.2) | 17.1 (17.5) | **12.6** (17.4) |
| 1,000 up close | 20.6 (31.1) | 17.1 (23.7) | 13.9 (17.0) | 14.9 (19.5) | 16.8 (25.7) | 17.2 (24.2) |
| **1,000 mid zoom** | 23.7 (29.9) | 20.7 (27.6) | 17.3 (18.7) | 17.4 (19.4) | 18.2 (21.4) | 19.5 (27.0) |
| 1,000 far out | 17.1 (23.7) | 17.8 (25.4) | 14.3 (18.2) | 14.6 (19.1) | 16.9 (23.4) | 18.2 (25.9) |
| 2,000 mid zoom | 26.5 (40.6) | 27.1 (37.9) | 23.1 (28.9) | 21.6 (29.2) | 25.4 (39.5) | 25.4 (34.3) |

**What was changed, and what each change did.**

- **Round 1 (58f682e2).** Three main-thread waits removed: `DamageResolutionSystem` completes only the damage producers and returns when the bus is empty; `HordeSystem` returns when no horde is active (the first gate, "no horde exists", never fired: `_BigWorld` has four inactive player hordes); the two player targeting scans became jobs. Crowd legs up to 1,000 improved, 1,250 and more did not. The worker timeline showed why: the targeting jobs gathered every candidate into lists each frame, 1.2 ms of worker time at 1,000 units (`GatherEntitiesJob` 0.8, `GatherComponentDataJob` 0.45), and at that size the main thread's wait is the length of the whole job chain, so added job work is added frame time.
- **Round 2 (387834dd).** Both targeting scans are now one single-threaded `IJobEntity` each, writing through a `NativeReference`, with no gathers. Job wait at 1,000 mid zoom 7.9 to 5.3 ms, frame 20.7 to 17.3, 95th percentile 27.6 to 18.7. Kept.
- **Round 3.** Proof first, on the round 2 build: ground plants off takes the mix 0.30 view from 11.7 to 6.1 ms of GPU, and handing the close ring over early takes it to 7.2. The close ring was still drawing every card inside 120 m at mix 0.30 while the far-view wheat meshes already covered the same ground. `GrassCarpetRenderer` now defaults to `cardsGoneWhenPulledBackMetres` 130 and `ringRetiredWhenPulledBackMetres` 150 (were 250 and 450; pull-back is 133 m at mix 0.15 and 277 m at mix 0.30). Mix 0.30 frame 14.2 to 9.3 ms. The wheat reads the same in the mix 0.15 and 0.30 screenshots; what goes is the small grass sprigs between those zooms. `-benchmark-late-grass-ring-handover` restores the old distances for a check. `_BigWorld.unity` is generated and not in git, so the code default is what carries this; the local scene file was edited by hand to match.
- **Round 3 also found the flat mid-zoom crowd cost.** Every mid-zoom crowd leg read 16 to 17 ms from 250 units up, plants on or off. The new leg `no_crowd_mid_zoom_after_travel` reads the same 16.5 ms with no crowd at all, against 9.3 ms for the same view at the start of the run. One outlines-off run reads 10.5 ms there and 11.3 at 250 units. The two outline features (`RobertsCrossRenderFeature`, `SilhouetteOutlineFeature`) each draw the scene again, and stayed on until mix 0.5; once the travel legs have loaded more tiles that redraw costs about 6 ms a frame at mix 0.30, where the outlines are 65% faded and cannot be told apart from off in the screenshots.
- **Round 4.** `StrategicZoomProfile.outlinesGoneAtMix01` (0.25) replaces `dofStartMix01` as the mix at which the outline passes stop. Judged on six runs alternated between the round 3 and round 4 builds from 02:07 to 03:03 (the two right-hand columns; the machine ran 1 to 2 ms slower on crowd legs than earlier in the night on both builds, and the first three round 4 runs at 01:28 to 02:05 are left out of the columns because one of them was slow on every leg). No crowd at mid zoom after travel 16.7 to 11.6 ms, 250 units 17.1 to 12.6, 500 units 17.3 to 15.4, 750 units 18.0 to 17.0. From 1,000 units up the main thread is the limit and the legs do not move (medians 17.7 and 18.1 at 1,000). Kept: it is what the frame costs in a normal mid-zoom view. The look between mix 0.15 and 0.5 changes slightly (outlines fade sooner); nobody has looked at it moving.

**Measured and not changed.**

- Outline passes at mix 0.30 before any travel: 0.2 to 0.4 ms. Cached sun shadows on: 1.0 to 1.9 ms of GPU dearer on mid-zoom crowd legs; stays off (reported to the Cached Sun Shadows session).
- One fixed step a frame (`-benchmark-one-fixed-step`, one run): 1,250 and 1,500 legs 3 ms better, 1,000 and 2,000 legs worse; no clear gain, and it slows the simulation under 60 fps. Not adopted.
- Spread crowd (`-benchmark-crowd spread`): 1,000 mid zoom 18.4 ms against 21.1 for the clump on the same build, one run. The clones walk off afterwards (a resident's home is a spot id, not a position).
- `gpu_ms` on legs where the main thread is the limit rises with frame time (4.8 ms at 250 units to 12 ms at 1,500, outlines off) and a few rows hold garbage values; it is only evidence on legs the GPU limits.
- The capture window (E1) removed the profiler-capture and screenshot hitches from the worst-frame lists. Two hitches of about 1.2 s remain in the first run after each build only.

**Not seen in play.** The merged job-waits branch and round 1 were checked in `TestArea` (body-block push, walking) and by PlayMode 287/287 after each round up to round 2. Not watched: roll-through, the mounted player pin, an item in hand, minion move orders, a death, a combat lock on an enemy (the reworked scan set `CombatTarget` to the nearest unit in a probe, but nobody played a fight). Rounds 3 and 4 were measured in the player build only; afterwards the Editor compiled them clean and PlayMode ran 287/287, but nobody has watched the earlier ring hand-over or the sooner outline fade while the camera moves.

**Open.** 1,000 at mid zoom is 17.3 to 18.2 ms mean (median about 17.5, 95th percentile 19 to 27 depending on the run) against the 16.7 ms goal. What is left at that size is job work: `EmitDrawCommandsJob`, `FrustumCullingJob`, `UnitGravityJob`, `SampleActorPosesJob` and `SampleFollowedBonesJob` together are about 10 ms of worker time a frame. The console line "Unit entity layout ratchet: root is 10298 bytes (limit 4400) with chunk capacity 1" in `_BigWorld` was noted and not looked into; one unit a chunk would explain much of the per-unit job cost.

## Entry 27 (2026-12-09): Cached Sun Shadows built, shipped off: about half a millisecond of GPU dearer in the Editor

(Entry 26 is left for Frame Time Pass 2.)

Built as `CachedShadows_System.md` section 12 describes. `_BigWorld`, Editor play, PC tier, RTX 4060 laptop,
cache off and on alternated four times a zoom, 60 frames a leg, medians:

| Mix | Shadow GPU off / on | Opaque GPU off / on | Render graph GPU off / on | Draws off / on | Casters off / on | Triangles off / on |
|---|---|---|---|---|---|---|
| 0.00 | 0.039 / 0.027 | 3.61 / 3.93 | 5.41 / 5.99 | 325 / 306 | 130 / 105 | 176 k / 162 k |
| 0.13 | 0.079 / 0.020 | 5.35 / 5.61 | 7.22 / 7.65 | 537 / 509 | 132 / 104 | 1.24 M / 0.87 M |
| 0.30 | 0.113 / 0.024 | 9.59 / 10.09 | 11.41 / 11.98 | 661 / 631 | 135 / 105 | 1.57 M / 1.13 M |

One ring redraw: 1.0 to 2.0 ms of CPU, on the frame it happens only. Pictures with it on and off matched at
mix 0, 0.05, 0.13, 0.30, 0.63 and 1.00.

**Reading.** The triangles and casters it removes were in a pass that already cost 0.1 ms, so there was almost
nothing to win back, and the extra shadow sample in every lit pixel costs more than that. Default is off
(`cachedShadowRingCount = 0`). A build leg with `-benchmark-on-cached-shadows` against the plain build is the
number that decides it; the Editor cannot see the CPU side of culling 25 fewer casters.

## Entry 28 (2026-12-10): citizen root four a chunk, grass ring sort skipped once retired; Editor memory

**Builds.** `BigWorldBench_Pass2e` (7eca1a48) against `BigWorldBench_Pass2d` (round 4 of entry 26), three runs
each, alternating, Unity closed, 06:05 to 07:00. Tables `benchmark_2026-12-10_06-05-47`, `06-24-44`, `06-43-19`
(new) and `06-15-26`, `06-34-02`, `06-52-36` (old). The machine was slower than overnight: the old build read
20.0 ms at 1,000 mid zoom here against 18.6 at 02:45, so compare within this set only.

**What changed.** Eleven inline buffers on the citizen root sized to their live lengths (root 4,340 to 3,156
bytes, chunk capacity 2 to 4; `UnitEntityLayoutRatchet` now measures a citizen and holds 3,200 bytes and 4).
`GrassCarpetRenderer` no longer gathers and sorts its 400 wanted chunks a frame while the ring is retired
(0.5 ms of main thread at mid zoom in the Editor, 1.2 ms for the whole `Update` in the build capture). The two
changes are in one build, so their shares are not separated.

| Leg (mean ms, mean of three runs) | Old | New | New fps | New median | New p95 |
|---|---|---|---|---|---|
| No crowd, mid zoom after travel | 10.2 | 10.2 | 98 | 9.7 | 13.7 |
| 500, mid zoom | 13.7 | 13.5 | 74 | 12.0 | 19.0 |
| 750, mid zoom | 16.3 | 16.2 | 62 | 16.3 | 21.0 |
| 1,000, up close | 16.8 | 16.7 | 60 | 15.5 | 24.1 |
| 1,000, mid zoom | 20.0 | 17.7 | 56 | 16.7 | 23.1 |
| 1,000, far out | 17.9 | 15.9 | 63 | 14.5 | 22.3 |
| 1,500, mid zoom | 21.8 | 21.1 | 47 | 18.9 | 28.8 |
| 2,000, mid zoom | 26.2 | 22.8 | 44 | 21.3 | 33.2 |
| 2,000, far out | 24.4 | 20.9 | 48 | 18.9 | 28.9 |

1,000 mid zoom per run: new 16.0, 18.2, 19.0; old 20.1, 19.3, 20.4. Goal (16.7 ms mean, p95 within 1.4 times
the median): mean not met (17.7), median on it (16.7), p95 ratio 1.39. Below 1,000 units the two builds read
the same.

**Where the 1,000 mid zoom frame went before this entry** (capture of 2d, 18.0 ms): job wait 6.8, rendering on
the main thread 3.2, systems' own work 2.4, MonoBehaviour updates 1.8 (grass 1.2), presentation 1.2. No job is
hot: the per-unit jobs run on all six workers at about 0.4 ms on the busiest thread. Single-threaded jobs are
about 2 ms together (`RebuildFactionSpatialIndexJob` 0.60, `RebuildFactionRegistryJob` 0.52, `IndoorsJob` 0.29,
`SimulationTierScanJob` 0.28, `GatherCrowdTargetsJob` 0.23); the two faction rebuilds are the next candidate.
The "root is 10,298 bytes" console line of entry 26 was the player (two save snapshots, 8.7 KB), not a citizen.

**Streaming and memory in the player.** New table columns `allocated_mb`, `graphics_mb`, `loaded_meshes`. Meshes
324 at ground level, 588 zoomed out, 323 after zooming back in, 327 after both travel legs; allocated 723 to
about 950 MB over the run. Streamed tiles release their meshes in the player.

**Editor memory (not a frame-time matter).** Entities never removes entries from
`AsyncLoadSceneOperation.s_UnityObjectsRefs`, so after `_BigWorld` 221 terrain meshes (1.2 GB) stayed loaded;
`SubsceneAssetPinRelease` now empties it on scene open and on leaving Play. Import workers capped at 2 desired,
0 standby (was 5 and 2, 1.6 GB each). A headless build was killed for memory once at the old setting.

**Not seen.** PlayMode 594 of 595: `BakingAnActor_ProducesTheSection52RootArchetype` expects 18 components and
finds `RigSlotRef` (from A116, not this entry). No fight, death or minion order was watched with the smaller
buffers; a buffer over its inline size moves to the heap, it does not fail.

## Entry 29 (2026-12-10): Frame Time Pass 3

Spec `Plans/FrameTimePass3_Run.md`.

**Phase 0: what each wait is waiting for.** `ProfilerCaptureJobWaitReport.WaitAttributionReport(rawPath, 0.1f)` walks the
main thread's raw samples, takes every `JobHandle.Complete` window with its owning system, and adds up the job samples on the
six workers that overlap it, plus the jobs the main thread ran itself inside the wait. "Workers busy" is worker job time inside
the waits divided by the wait: about 1 means the wait sat behind one single-threaded job, 4 to 6 means behind parallel work.
Full tables are beside the captures as `<capture>_wait_attribution.tsv`.

1,000 at mid zoom (`benchmark_2026-12-10_06-43-19_crowd_1000_mid_zoom.raw`, build Pass2e):

| System | Wait ms | Workers busy | Jobs running during the wait (ms a frame; "on main" = run by the main thread while it waits) |
|---|---|---|---|
| `HordeSystem` | 1.33 | 2.11 | BehaviorExecutionJob 0.85, ConsiderationScoringJob 0.21, BehaviorInterruptJob 0.21, ItemAwarenessJob 0.18, TargetReservationJob [on main] 0.18 |
| `DamageResolutionSystem` | 0.86 | 3.98 | UnitGravityJob 2.39, UnitGravityJob [on main] 0.40, UnitMoverJob 0.29, UnitFloorSafetyJob 0.17, TerrainSurfaceSpeedApplyJob 0.13 |
| `SolveAndIntegrateSystem` | 0.71 | 1.97 | RebuildFactionRegistryJob 0.41, BuildBranchesJob 0.20, RebuildFactionSpatialIndexJob 0.14, PrepareStaticBodyDataJob 0.14, Jobs:CreateRigidBodies 0.12 |
| `WorldMoodSystem` | 0.53 | 4.01 | SampleFollowedBonesJob 1.39, SocketFollowPartJob 0.62, SampleFollowedBonesJob [on main] 0.22, SocketFollowPartJob [on main] 0.10 |
| `FlowFieldSystem` | 0.49 | 2.69 | CrowdFlowFieldSwitchJob 0.28, GatherCrowdTargetsJob 0.27, PathRequestJob 0.21, IndoorsJob 0.18, ConversationJob 0.17 |
| `RagdollCaptureSystem` | 0.45 | 5.44 | SampleActorPosesJob 0.48, WindUpFlashJob 0.41, EmitAnimationEventsJob 0.39, AdvancePlaybackJob 0.33, RebuildEventWindowsJob 0.23 |
| `EntitiesGraphicsSystem` | 0.45 | 2.35 | ExecuteGpuUploads 0.34, UpdateOldEntitiesGraphicsChunksJob 0.21, RenderBoundsUpdateSystem:BoundsJob 0.18, UpdateDrawCommandFlagsJob 0.13, ExecuteGpuUploads [on main] 0.10 |
| `PlayerRollStartSystem` | 0.45 | 3.35 | ComputeHierarchyLocalToWorldJob 1.22, ComputeHierarchyLocalToWorldJob [on main] 0.20, CollectGrassTrampleStampsJob 0.15, AbstractTransitionJob [on main] 0.14 |
| `FarViewSmallThingCullSystem` | 0.33 | 0.32 | HideWhatIsTooSmallToSeeJob [on main] 0.29, MatrixPreviousSystem:UpdateMatrixPrevious 0.10 |
| `RagdollApplySystem` | 0.32 | 4.38 | SampleActorPosesJob 1.01, SampleActorPosesJob [on main] 0.16, ResolveBillboardRootsJob 0.14, CaptureRagdollJob 0.13 |
| `StairTransitionSystem` | 0.16 | 3.92 | AStarPathJob 0.63, AStarPathJob [on main] 0.10 |
| `AbstractTransitionSystem` | 0.10 | 0.57 | none over 0.1 |

1,000 up close (`benchmark_2026-12-10_06-43-19_crowd_1000_up_close.raw`):

| System | Wait ms | Workers busy | Jobs running during the wait (ms a frame; "on main" = run by the main thread while it waits) |
|---|---|---|---|
| `HordeSystem` | 1.32 | 2.12 | BehaviorExecutionJob 0.85, BehaviorInterruptJob 0.22, ConsiderationScoringJob 0.21, TargetReservationJob [on main] 0.16, WinnerSelectJob 0.16 |
| `DamageResolutionSystem` | 0.95 | 4.02 | UnitGravityJob 2.44, UnitMoverJob 0.63, UnitGravityJob [on main] 0.42, UnitFloorSafetyJob 0.19, LocomotionStanceSyncJob 0.12 |
| `SolveAndIntegrateSystem` | 0.74 | 1.92 | RebuildFactionRegistryJob 0.42, BuildBranchesJob 0.23, PrepareStaticBodyDataJob 0.13, RebuildFactionSpatialIndexJob 0.13 |
| `FlowFieldSystem` | 0.53 | 2.64 | CrowdFlowFieldSwitchJob 0.32, GatherCrowdTargetsJob 0.23, PathRequestJob 0.23, IndoorsJob 0.17, ConversationJob 0.15 |
| `PlayerRollStartSystem` | 0.46 | 3.28 | ComputeHierarchyLocalToWorldJob 1.24, ComputeHierarchyLocalToWorldJob [on main] 0.20, AbstractTransitionJob [on main] 0.17, CollectGrassTrampleStampsJob 0.16 |
| `EntitiesGraphicsSystem` | 0.42 | 2.31 | ExecuteGpuUploads 0.25, UpdateOldEntitiesGraphicsChunksJob 0.22, RenderBoundsUpdateSystem:BoundsJob 0.20, UpdateDrawCommandFlagsJob 0.10 |
| `RagdollCaptureSystem` | 0.35 | 4.67 | EmitAnimationEventsJob 0.44, AdvancePlaybackJob 0.36, RebuildEventWindowsJob 0.28, EmitAnimationEventsJob [on main] 0.13, ApplyRagdollTriggersJob 0.12 |
| `FarViewSmallThingCullSystem` | 0.21 | 0.51 | HideWhatIsTooSmallToSeeJob [on main] 0.16 |
| `StairTransitionSystem` | 0.15 | 3.40 | AStarPathJob 0.50 |
| `WorldMoodSystem` | 0.15 | 2.72 | SocketFollowPartJob 0.27 |
| `AbstractTransitionSystem` | 0.11 | 0.63 | none over 0.1 |

### Phase 1: what was built (commit a47c622f, build `BigWorldBench_Pass3a`)

Seven changes, one build:

| Wait | Change |
|---|---|
| `HordeSystem` | `CrowdActivityJob` stopped writing `Horde`; shepherd target orders applied on the main thread next frame |
| `DamageResolutionSystem` | `AttackRequestJob` read `LocalToWorld` in place of `LocalTransform` |
| `PlayerRollStartSystem` | `LocalTransform` read only when a roll starts |
| `FlowFieldSystem` | requests collected in a job, built one frame later |
| `StairTransitionSystem` | stair buffer read as read-only |
| `RagdollApplySystem` + `RagdollReleaseSystem` | two `IsEmpty` syncs deleted; the job raises the pose-row dirty flag |
| `FarViewSmallThingCullSystem` | scan made parallel; set cleared at ground level |

Not built, and why: the faction job merge (the faction jobs are not in the physics chain, a merged walk would be slower, and `WithPresent(Dead)` would drop the workstation); `WorldMoodSystem` (the wait moves to `VoiceSelectionSystem`); `RagdollCaptureSystem` (pose-row allocator ownership); physics and `EntitiesGraphicsSystem` (package code).

PlayMode 594 of 595 (the known `BakingAnActor_ProducesTheSection52RootArchetype`). Play in `TestArea` found one fault the gate cannot see: `in PathRequest` beside `EnabledRefRW<PathRequest>` in an `IJobEntity` throws an aliasing error at run time; the parameter must be `ref`.

### Phase 2: measured, all seven reverted

Two alternating sets, three runs a build. The first set is void: two runs (one of each build) ran 30 to 70% slow at every crowd size while the Editor-side work of this session touched the machine. The second set ran with nothing else running. Mean ms:

| Leg | Pass2e (old) | Pass3a (new) |
|---|---|---|
| 250 up close / mid zoom | 11.4 / 11.8 | 10.8 / 11.8 |
| 500 up close / mid zoom | 11.8 / 12.5 | 12.1 / 13.2 |
| 750 up close / mid zoom | 12.8 / 14.2 | 13.9 / 15.8 |
| 1,000 up close / mid zoom / far out | 15.8 / 17.3 / 16.7 | 16.4 / 17.2 / 15.4 |
| 1,250 up close / mid zoom | 17.2 / 19.1 | 17.8 / 18.1 |
| 1,500 up close / mid zoom | 18.7 / 20.6 | 18.5 / 19.9 |
| 1,750 up close / mid zoom | 19.9 / 23.9 | 19.7 / 20.5 |
| 2,000 up close / mid zoom / far out | 21.4 / 21.7 / 20.7 | 20.1 / 21.3 / 20.5 |

1,000 mid zoom by pairing (old, new): 16.80 / 17.01, 17.05 / 17.46, 17.96 / 17.17. The new build is lower in one of three. Median 16.2 / 15.8, 95th percentile 22.9 / 24.2, job wait 6.5 / 6.4 ms. 500 and 750 mid zoom are worse by 0.7 and 1.6 ms. By the rule in the spec the wave is reverted; a split build was not run because the total wait did not move at all, so no subset of the seven can have moved it.

Why it did not move: `WaitAttributionReport` on the new build's 1,000 mid zoom capture (`benchmark_2026-12-10_10-07-12_crowd_1000_mid_zoom.raw`). Every removed wait came back at the next main-thread reader of the same data, with the same jobs inside it:

| Before | ms | After | ms | Jobs inside |
|---|---|---|---|---|
| `HordeSystem` | 1.33 | `HordeSystem` | 0.92 | BehaviorExecutionJob 0.64 and the AI jobs |
| `DamageResolutionSystem` | 0.86 | `FakeRagdollDeathSystem` | 0.74 | UnitGravityJob 2.02 over four workers |
| `PlayerRollStartSystem` | 0.45 | `WorkstationPlacementSystem` | 0.37 | ComputeHierarchyLocalToWorldJob 0.92 |
| `FlowFieldSystem` | 0.49 | `DStarLiteSystem` | 0.47 | CrowdFlowFieldSwitchJob, GatherCrowdTargetsJob, PathRequestJob |
| `WorldMoodSystem` | 0.53 | `WorldMoodSystem` | 0.57 | SampleFollowedBonesJob 1.01, SocketFollowPartJob 0.46 |
| `SolveAndIntegrateSystem` | 0.71 | `SolveAndIntegrateSystem` | 0.57 | faction jobs co-running, physics tree build |

What this says: these are not stray sync points. The main thread reaches the end of its own work before the workers finish theirs, so it waits for the job work wherever the first reader stands. Moving the reader does nothing; only less job work, or the same work started earlier in the frame, shortens the wait. The largest pieces inside the waits are `UnitGravityJob` (2.0 ms of worker time), `BehaviorExecutionJob` with the AI scoring jobs (about 1.3 ms), `SampleFollowedBonesJob` with `SocketFollowPartJob` (1.5 ms) and `ComputeHierarchyLocalToWorldJob` (0.9 ms).

Reverted: all seven changes and the `PoseRowStore.dirty` comment. Kept: `ProfilerCaptureJobWaitReport.WaitAttributionReport` (ae24ecca). Standing numbers are unchanged from entry 28: 1,000 mid zoom 17.3 ms mean, 16.2 median, 22.9 at the 95th percentile. The goal of 16.7 mean is still open.

Not watched in play before the revert: a hit dealing damage, stairs, a ragdoll death, horde movement.

Next, if another round is wanted: cut the job work named above (gravity first: skip units standing on flat ground that did not move), not the readers.

### Pass 3b: less job work in gravity and the faction rebuilds, measured and reverted

Built (commit 779f696e, build `BigWorldBench_Pass3b`): a grounded walker follows the stored ground slope between probes, probes halved at every detail level (every 2nd, 4th, 8th, 8th update); the two faction rebuild jobs read `Dead` per chunk instead of through a lookup. Play check before the build: 1,022 units all grounded, worst 2 mm off the ground.

Diagnosed and not built: world mood and voice (the wait would land in the Despawn group and end at the end-of-frame command playback; also a standing fault, `VoiceSelectionSystem.cs:82` reads a transform lookup on the main thread before any sync; fixed 2026-12-10 with `CompleteDependencyBeforeRO<LocalTransform>()` ahead of the one-shot loop, the same wait the loop query below it already made); ragdoll capture (`liveMergedRagdollQuery.IsEmpty` syncs every frame; a real fix means three systems as jobs and `PoseRowTextureSystem` moved to presentation, with a pose-row leak risk).

Three alternating pairs, Unity closed, machine idle (mean ms, new first):

| 1,000 mid zoom | Pass3b | Pass2e |
|---|---|---|
| pair 1 | 17.55 | 16.74 |
| pair 2 | 17.04 | 15.66 |
| pair 3 | 16.46 | 15.83 |
| mean of three | 17.0 | 16.1 |
| job wait | 6.3 | 5.6 |

The new build lost all three pairings, so by the keep rule both changes are reverted. Legs under 750 units were also not better (500 mid zoom 14.5 against 13.5, though run `pass3b_2` was disturbed from 500 to 750 units: 750 mid zoom 21.6 in that run against 14.9 and 15.7 in the other two). At 2,000 units the new build was ahead (mid zoom 21.5 against 23.7, job wait 10.6 against 11.9), which fits fewer ground probes mattering only when the workers are saturated; it was not split out with a second build.

Caveats: the Pass3b build also carries the chunky far-view wheat (e2a10bd5), Pass2e does not. The old build measured 16.1 ms at 1,000 mid zoom in this set against 17.3 in the entry 28 set, so the machine drifts by about a millisecond between sittings; only same-set pairs mean anything.

Standing after Pass 3b: code is back to the entry 28 state. Goal of 16.7 ms mean at 1,000 mid zoom: met in this set by the old build (16.1), missed in the previous set (17.3); call it at the line, not safely under.

## Entry 30 (2026-12-14): Main thread Phase 6, idle-system attribute, measured and reverted

Builds `PBC_Mt6_Main` (main `035e820a`) and `PBC_Mt6_Combo` (`spec/pbc-mt6-combo` `503e61d0`: main of that morning plus `[RequireMatchingQueriesForUpdate]` on 37 game systems, the only ones not already gated by `RequireForUpdate`; see `Gotchas.md`). Both are development builds of the local `_BigWorld` rebuilt the same day (seed 20261206, caravans added), at 6 job workers, run in three alternating pairs with the Phase 6 build first in each pair (`StitchPunkBuilds/progress_mt6.tsv`, compare with `Tools/devloop/benchmark/compare.py`).

| 1,000 mid zoom, mean ms | Phase 6 | main |
|---|---|---|
| pair 1 | 23.7 | 23.2 |
| pair 2 | 21.6 | 21.7 |
| pair 3 | 22.1 | 23.2 |
| mean of three | 22.5 | 22.7 |
| job wait | 10.1 | 10.2 |

Phase 6 did not win all three pairings, so by the keep rule it is reverted (never merged; the branch stays as the record). Mean over all crowd legs: 22.8 against 23.8 ms, but the runs overlap (Phase 6 23.4, 23.2, 21.9 against main 24.3, 23.2, 24.1). The largest leads were 1,250 to 2,000 up close (1.6 to 3.9 ms), and those are also the noisiest legs: main's 1,500 up close spread from 23.8 to 31.9. Zoom held 0 to 0.6 read about 1 ms worse in all three Phase 6 runs (5.6 to 7.0 against 4.5 to 4.8 at zoom 0), and zoom 1.0 2.3 ms better. Neither direction has a mechanism, since a skipped system can only cost less, so both are read as the first-in-pair position. In a live camp scene 31 of the 37 attributed systems kept running (Editor play check), which fits there being no clear gain.

**New baseline, much worse than entry 29.** Both builds read about 22.5 ms at 1,000 mid zoom, against 16.1 to 17.3 in entries 28 and 29. This sitting's world is a fresh rebuild with caravans, and 136 commits landed since entry 29, so the cause is not known. Next step: bisect one build of the entry 29 tree against the same rebuilt world (separates world content from code), before any further frame-time work.

## Entry 31 (2026-12-15): the "22.5 ms" baseline was the machine and a guard pile-up, not a code regression

One sitting, Unity closed, PC idle, three alternating runs each of: `BigWorldBench_Pass2e` (Dec 10 code, Dec 10 world), `PBC_Mt6_Main` (Dec 14 code `035e820a`, rebuilt world) and `BigWorldBench_Dec10Code` (Dec 10 code `7eca1a48` built against today's rebuilt world; the build needed the scene path moved to `Assets/Scenes/Sandbox/_BigWorld.unity`, not committed). Plan `StitchPunkBuilds/plan_regress.txt`, results `progress_regress.tsv`.

| mean ms | Dec 10 build | Dec 14 build | Dec 10 code, new world |
|---|---|---|---|
| 1,000 up close | 13.8 | 15.0 | 12.3 |
| 1,000 mid zoom | 16.0 | 17.9 | 16.4 (GPU-bound, 12.7 GPU) |
| 2,000 up close | 19.8 | 23.7 | 18.7 |
| job wait, 1,000 mid zoom | 5.4 | 8.3 | 4.2 |

**Machine drift, about 4.6 ms.** The Dec 14 build read 22.5 ms at 1,000 mid zoom in entry 30's sitting and 17.9 in this one. Only same-sitting pairs mean anything (entry 29 already saw 1 ms; this was 4.6).

**The benchmark crowd changed.** `CrowdStressSpawner` clones the first living non-player unit. In the rebuilt world that is a bandit-camp guard (`GuardPost`, leash 25 m), so the "crowd" became 1,000 guards packed around one post: in an Editor reproduction 1,005 of 1,031 units were guard clones, 187 in one 2 m cell. Every unit carries a static capsule (layer 64), so each ground ray from `UnitGravityJob` walked about 37 capsules in the broadphase before the ground filter rejected them: a world ray cost 9x a ray straight at the terrain tile. Worker time at 1,000 up close (Dec 10 build / Dec 14 build): `UnitGravityJob` 1.9-2.2 / 7.0, `SocialAwarenessJob` 0.2 / 1.2, `ComputeHierarchyLocalToWorldJob` 1.0 / 1.8, `PrepareStaticBodyDataJob` under 0.15 / 0.65; `UnitMoverJob` fell 0.7-0.9 / 0.3 (the pile does not walk). Gravity code, `UnitBodyLodRules` and collider baking are unchanged across the range.

**Fixed:** the spawner now copies a `Citizen` without `GuardPost` (Editor check: 250 clones, guard count stayed at the camp's 5).

**Not measured:** the code-only difference with like-for-like crowds. Likely 1 ms or less; owner chose (2026-12-15) to fold it into the next perf pass rather than spend another idle sitting now. Next pass: rebuild main with the fixed spawner and pair it against `BigWorldBench_Pass2e`; bisect the 81 code commits only if it loses by more than about 1 ms.

**Standing lesson:** densely packed units are expensive mainly through ground rays crossing each other's capsules (and social awareness). If raids or sieges pack dozens of units, consider giving the gravity ray a broadphase that skips unit capsules (units in their own physics world or layer-split tree) before tuning anything else.
