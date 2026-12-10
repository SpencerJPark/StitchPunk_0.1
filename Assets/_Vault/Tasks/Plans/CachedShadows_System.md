---
title: Cached Sun Shadows
status: built 2026-12-09 and shipped OFF. In the Editor it costs about half a millisecond of GPU and the on/off pictures are the same, so it fails the owner's bar ("as long as it doesn't cost anything") until a build says otherwise. Turn on with cachedShadowRingCount = 4 or -benchmark-on-cached-shadows. Section 12
created: 2026-12-09
area: Rendering, Performance, Terrain, Shaders
---

# Cached Sun Shadows

## 1. Context

**The idea (owner, 2026-12-09, from a video on pushing URP shadows to 150 km).** URP redraws every shadow
caster into the cascades every frame. That is needed where things move and wasted everywhere else. The video's
four steps: cache the distant shadows and redraw them only when the camera moves or the sun turns; split them
into four rings, each covering more ground at less detail; update far rings less often; spread a redraw over
16 frames so it never spikes.

**What this project already does, and where it still pays.**

- `ZoomedShadowRange` stretches the shadow distance with the zoom (2.4 x the camera-to-focus distance, up to
  `TerrainPlatformProfile.maxZoomedShadowDistanceMetres`, 1,500 to 2,500 m) and drops the cascades 4, 2, 1.
- `FarViewRealGroundGateSystem` stops the real ground casting up close (it was 78% of the frame's triangles)
  and switches it off entirely far out, where the stand-in casts the hills.
- After those two, full zoom-out is cheap (0.63 M triangles on the Switch tier). **The cost that is left is the
  middle of the zoom**: 1.76 M triangles at mix 0.1 against 0.79 M at default zoom
  (`BigWorldPerformance_Run_Ledger.md`, entry 3), and the player build is bound by the GPU at mix 0.30
  (11 to 13.5 ms against 3 to 8 ms at every other zoom, `FrameTimePass2_Run.md` finding 3). Nobody has yet
  proved that shadows are that GPU cost. Phase 0 proves or disproves it before anything is built.

**How it differs here from the video.**

| The video | Stitch Punk | What follows |
|---|---|---|
| The sun moves | The sun's direction is fixed, day and night, and always will be (owner calls 2026-11-08 and 2026-12-09, `WorldAtmosphereDriver`); only colour and intensity follow the clock | A cached shadow of a thing that does not move is never wrong, so there is no sun-driven redraw schedule at all |
| First-person camera, rings by distance from the eye | The camera looks down at a focus point with a 20 degree lens and pulls back to zoom | Rings are squares of ground centred on the **focus point**, not on the camera. Zooming out moves the view to a larger ring, exactly like picking a smaller mip |
| The whole world is static | Units, the caravan, ragdolls and dropped items move every frame | Two sources: moving things stay in URP's cascades, still things go to the cache. A receiver takes the darker of the two |
| The world is all loaded | 100 m tiles stream in and out, 3 x 3 resident, with a stand-in and far props beyond | A tile arriving or leaving, the ground gate changing band, a building placed: each marks a patch of the cache dirty |
| Updates when the camera moves | The camera pans constantly in an RTS | Each ring covers twice the ground the view needs, so a pan redraws a ring only after half a view of travel, into a spare slot, then swaps |

**What the owner gets.**

1. The mid-zoom shadow pass shrinks to the moving things only (unit quads and the caravan).
2. Shadow detail no longer falls as the camera pulls back between mix 0.1 and 0.3 (today: two cascades, then
   one, "slightly softer" tree shadows).
3. Hills can cast onto valleys again at default zoom, for a one-off cost instead of a per-frame one
   (CS-D6).

**Considered and not chosen:** baking a shadow picture into each tile offline. With a fixed sun it would cost
nothing at run time, but it only darkens the ground (a unit walking under a cliff would stay lit), and it
goes stale when a building is placed or a tree is felled.

## 2. Skills Needed

- `shader-edit` before any file under `Assets/Shaders/` is touched.
- `validate-urp-render-graph-renderer-feature` on the capture feature before it is merged.
- `dots-system-scaffold` for the one invalidation system.
- `dots-test` for the two EditMode fixtures.

Read first: `Memories/Code/Shaders.md` ("Coloured shadows through glass": the same light-space technique,
already in the project as `TintedGlassShadowFeature`), `Memories/Code/Terrain.md`, `Gotchas.md` ("A leaned
camera view matrix drops shadows unless culling stays upright"; "Rendering-layer filtering matches on ANY
shared bit").

## 3. Design

### 3.1 Two shadow sources

| Source | Holds | Redrawn |
|---|---|---|
| URP cascades (unchanged pipeline) | Moving casters only, once the cache is live | Every frame, as today |
| Cached rings (new) | Still casters: ground, stand-in, cliff walls, trees, far props, buildings, camp props | Only when dirty |

Receivers compute `min(cascadeShadow, cachedShadow)`. Both come from the same sun, so while a caster is in
both (the hand-over, 3.4) the result is unchanged.

**Which casters are still** ← DECISION CS-D1. Recommended: a rendering layer, `StaticShadowCaster`, set on
the renderer at authoring or bake. The sun's `UniversalAdditionalLightData.customShadowLayers` is switched
on and its `shadowRenderingLayers` leaves that layer out, so URP's cascades skip those casters with no shader
change. Light layers are already on in `Game_RPAsset` (`m_SupportsLightLayers: 1`). The trap from `Gotchas.md`
applies: a caster is skipped only if it shares **no** bit with the sun's shadow mask, so a still caster carries
the static bit for shadows and the sun's shadow mask is "every layer except static"; lighting masks are left
alone. Phase 0 probes this. Fallbacks, in order: (b) a `StitchStaticShadow` pass on the hand-written terrain
shaders with their `ShadowCaster` pass switched off per material, as `FarViewRealGroundGateSystem` already
does; (c) a Unity layer.

### 3.2 The rings

Square, looking down the sun's direction, centred on the camera's focus point and snapped to whole texels so
nothing shimmers (the snap in `TintedGlassShadowFeature` is the model). Each ring is four times the width of
the one inside it.

| Ring | Width on the ground | Texel at 2048 | Texel at 1024 | Used at |
|---|---|---|---|---|
| 0 (Phase 6 only) | 64 m | 3 cm | 6 cm | Default zoom |
| 1 | 256 m | 12.5 cm | 25 cm | Mix about 0.05 to 0.15 |
| 2 | 1,024 m | 50 cm | 1 m | Mix about 0.15 to 0.5 |
| 3 | 4,096 m | 2 m | 4 m | Mix 0.5 to full zoom-out |

← DECISION CS-D2: ring widths and count. The widths above are a starting point; Phase 3 tunes them against
captures so a shadow texel is never larger than about 1.5 screen pixels at the zoom that uses the ring.

All rings live in one depth atlas (16-bit depth), plus **one spare slot**. A redraw goes into the spare slot
and the ring's matrix and slot swap when it is complete, so a half-drawn ring is never sampled.

| Tier | Ring size | Rings | Atlas memory |
|---|---|---|---|
| PC | 2048 | 3 (4 after Phase 6) | 32 MB (40 MB) |
| Steam Deck | 1024 | 3 (4) | 8 MB (10 MB) |
| Switch | 1024 | 3 (4) | 8 MB (10 MB) |

The three values go on `TerrainPlatformProfile` beside `maxZoomedShadowDistanceMetres`.

### 3.3 When a ring is redrawn

A ring, or a patch of it, becomes dirty when:

1. **The focus point has travelled** more than a quarter of the ring's width from the ring's centre (the ring
   is twice as wide as the view needs, so the view never reaches its edge first).
2. **A still caster changed inside it.** Callers spawn a one-frame `CachedShadowDirtyRequest` entity with a
   world box (the project's signal-entity pattern). Known callers: a terrain tile becoming resident or
   leaving, `FarViewRealGroundGateSystem` changing band, far props switching, a building or workstation
   placed or removed.
3. **The sun's angle was edited.** The sun never moves in play (CS-D8), so this is only a guard for someone
   changing `sunElevationDegrees` in the Editor: more than 0.25 degrees from the angle a ring was drawn at
   marks every ring dirty.

**Budget:** at most one redraw job a frame. The ring the current zoom is sampling goes first; outer rings
wait. A ring that is not being sampled at the current zoom and is not next in the zoom direction is not
redrawn at all until it is needed, so a session that never zooms out never pays for ring 3.

**Spreading over frames (Phase 5, only if Phase 4 measures a spike).** A ring is cut into a 4 x 4 grid of
slices. One slice is culled and drawn per frame into the spare slot; the swap happens after the sixteenth.
A dirty box then redraws only the slices it touches, which makes "a building was placed" a one-slice job.

### 3.4 Hand-over with the cascades

← DECISION CS-D3. Recommended for the first build: **up close nothing changes.** At default zoom every caster
stays in the four authored cascades (first cascade texels are about 2 cm; ring 1 cannot match that). As the
camera pulls back past the point where today's cascades fall from 4 to 2 (shadow reach twice the authored
150 m, about mix 0.1), ring 1 is already drawn; the cached term fades in over a short span of zoom, then the
sun's shadow mask drops the static layer and the cascades carry moving casters only. Zooming back in reverses
it. `ZoomedShadowRange` keeps growing the reach for the moving casters, and keeps its cascade rule.

Phase 6 (optional) adds ring 0 and takes still casters out of the cascades at default zoom too.

### 3.5 How a ring is drawn

← DECISION CS-D4. Recommended: a disabled orthographic **capture camera** owned by the cache, aimed down the
sun's direction, rendered on demand with URP's single-camera render request into the spare atlas slot, using
a second, minimal renderer asset whose only job is one feature that draws the `ShadowCaster` pass of
renderers on the static layer. A camera of its own is the point: the ring needs casters that the game
camera cannot see, and Entities Graphics culls per camera. (`TintedGlassShadowFeature` reuses the game
camera's cull results, which is why off-screen glass does not cast; that shortcut is not available here.)

Details the build must respect:

- The `ShadowCaster` pass needs URP's caster constants (`_ShadowBias`, `_LightDirection`). `ShadowUtils.
  SetupShadowCasterConstantBuffer` and `ShadowUtils.GetShadowBias` are public in the installed URP; the
  first takes a `CommandBuffer`, so check whether a raster pass can call it or the globals are set by hand.
- Depth range of the capture box comes from the ring's ground square plus the world's height range, measured
  along the sun's direction. Bias is per ring, scaled by texel size.
- The capture camera sets its own upright culling; it must not inherit `CameraWorldLean`.
- `Game_RPAsset` has one renderer today; the capture renderer is added as index 1 by hand in the Editor.

### 3.6 Receiving

One new include, `Assets/Shaders/Include/StitchCachedShadow.hlsl`, with one function:

```hlsl
// 1 = lit, 0 = in a cached shadow. Picks the smallest live ring that contains the point; fades across the last
// 10% of a ring into the next one out.
float StitchCachedSunShadowAmount(float3 positionWS);
```

Globals it reads: `_StitchCachedShadowAtlas` (depth, compare sampler), `_StitchCachedShadowWorldToRing[4]`,
`_StitchCachedShadowRingRects[4]` (atlas rect), `_StitchCachedShadowParams` (x = live ring count, y = fade,
z = strength). Unset globals read 0 rings and return 1, so a scene without the cache is unchanged.

Every place that reads the sun's `shadowAttenuation` takes the minimum with it **before** the cel banding
(`StitchBandedLightAmount` in `PaintedLightingCore`). List the call sites at build time, do not trust a list
written here:

```
grep -rn "shadowAttenuation" Assets/Shaders --include=*.hlsl --include=*.shader
```

`PaintedLightingCore` in `Terrain/Include/PaintedGroundCore.hlsl` covers the ground and every Shader Graph
that uses the painted lighting node. The hand-written shaders with their own main-light read (cards, decals,
grass, unit part sheets) are edited one by one. Additional lights are not touched.

## 4. Data model

| Type | Where | What |
|---|---|---|
| `CachedShadowDirtyRequest : IComponentData` | `Components/Rendering/` | One-frame signal entity: `float3 centreMetres`, `float3 halfExtentsMetres` |
| `CachedShadowRingState` (plain struct) | `Core/Rendering/` | Per ring: centre, width, atlas slot, sun direction when drawn, dirty slice mask, live flag |
| `TerrainPlatformProfile` additions | `Data/Terrain/` | `cachedShadowRingResolution`, `cachedShadowRingCount`, `cachedShadowSlicesPerFrame` |
| Rendering layer `StaticShadowCaster` | URP global settings | CS-D1 |

**Entry pattern:** a one-frame signal entity (`CachedShadowDirtyRequest`), consumed and destroyed by one
system. Reason: the callers are ECS systems in several groups and none should know the cache exists.
Add the row to `Contracts.md`.

**Group placement:** `CachedShadowInvalidationSystem` in `PresentationSystemGroup`, beside
`FarViewRealGroundGateSystem`. No new feature group.

## 5. Systems and classes

| Piece | Kind | Job |
|---|---|---|
| `CachedShadowRingMath` | static, pure | Texel snap, ring matrices, depth range from a height span, which ring a zoom samples, dirty box to slice mask |
| `CachedShadowRefreshScheduler` | plain class, pure | Given ring states, focus point, zoom, sun direction and the per-frame budget: which ring or slice is drawn this frame, and when a ring swaps |
| `CachedSunShadowCache` | MonoBehaviour on the rig (hybrid bridge) | Owns the atlas, the capture camera and the ring states; runs the scheduler in `LateUpdate`; publishes the shader globals; clears them on disable |
| `StaticShadowCaptureFeature` | `ScriptableRendererFeature` on the capture renderer | Draws static-layer `ShadowCaster` passes with the sun's caster constants into the bound slot |
| `CachedShadowInvalidationSystem` | `SystemBase`, Presentation | Reads `CachedShadowDirtyRequest` entities, hands the boxes to the cache, destroys them with one `DestroyEntity(query)` |
| `ZoomedShadowRange` (edit) | existing class | Tells the cache the zoom; flips the sun's shadow mask at the hand-over (3.4); restores it in `Restore` |
| `BenchmarkFeatureSwitches.CachedShadowsAreOff` | existing class | `-benchmark-off-cached-shadows`: cache never goes live, cascades behave as today. The A/B switch for every measurement below |

No editor window. The only debug view is a shader global, `_StitchCachedShadowDebugTint`, that tints each
ring's area a different colour in the Game view.

## 6. File manifest

New:

- `Assets/_Scripts/Core/Rendering/CachedShadowRingMath.cs`
- `Assets/_Scripts/Core/Rendering/CachedShadowRefreshScheduler.cs`
- `Assets/_Scripts/Core/RenderFeatures/StaticShadowCaptureFeature.cs`
- `Assets/_Scripts/MonoBehaviours/CachedSunShadowCache.cs`
- `Assets/_Scripts/Components/Rendering/CachedShadowDirtyRequest.cs`
- `Assets/_Scripts/Systems/PresentationSystemGroup/CachedShadowInvalidationSystem.cs`
- `Assets/Shaders/Include/StitchCachedShadow.hlsl`
- `Assets/Settings/StaticShadowCapture_Renderer.asset` (made in the Editor)
- `Assets/_Scripts/Tests/CachedShadowRingMathTests.cs`, `CachedShadowRefreshSchedulerTests.cs`

Edited: `ZoomedShadowRange.cs`, `StrategicRigDriver.cs`, `TerrainPlatformProfile.cs`,
`BenchmarkFeatureSwitches.cs`, `PaintedGroundCore.hlsl` and the shaders the grep in 3.6 names, the systems
that raise a dirty request (3.3, item 2), `Game_RPAsset.asset` (second renderer), the terrain tile builders
and prefabs that receive the static layer (re-bake needed), `Contracts.md`, `Shaders.md`, `Terrain.md`.

## 7. Build phases

**Phase 0: measure and probe. No game code is kept from this phase.**

1. *Is the shadow pass the mid-zoom cost?* Player build, held at mix 0.30 and 0.10, with and without
   `-benchmark-off-zoomed-shadows`, GPU ms and main-thread ms from `PlayerBuildFrameTimeRecorder`. In the
   Editor, `BigWorldCostProbe` rows for the same mixes with the sun's shadows off. If `FrameTimePass2_Run.md`
   task D1 has reported, use its answer.
2. *Probe CS-D1:* one `execute_code` call that switches on `customShadowLayers` on the sun, removes one
   layer, and checks that a subscene entity on that layer stops casting and is still lit.
3. *Probe CS-D4:* a throwaway orthographic camera aimed down the sun, rendered once by request into a depth
   texture; check that subscene terrain, a tree and the stand-in are in it, and that units can be left out.
   Read the texture back and save it as a picture.

**Stop rule** ← DECISION CS-D5. Recommended: build on if the shadow pass is at least 3 ms of GPU or 150 draw
calls at mix 0.30 on the benchmark laptop. Below that, record the numbers in the ledger, keep this spec in
`Plans/` marked "measured, not worth it", and stop.

**Phase 1: pure logic and tests.** `CachedShadowRingMath`, `CachedShadowRefreshScheduler`, both fixtures.
`[parallel-safe]` with Phase 2.

**Phase 2: capture.** The capture renderer and feature, the atlas, the cache MonoBehaviour drawing ring 2
only, whole ring in one frame, on a key press. Judge by the saved depth picture.

**Phase 3: receive.** The include, the call sites, the globals. Cache term on, cascades untouched (still
casters are in both). The look must not change: capture pairs, cache strength 0 against 1.

**Phase 4: hand-over and invalidation.** The static layer on real content and a re-bake; the sun's shadow
mask flip in `ZoomedShadowRange`; the dirty request, its system and its callers; rings 1 to 3 and the
scheduler live. Measure a ring redraw in the player build.

**Phase 5: spread over frames.** Only if a Phase 4 redraw costs more than 2 ms on the frame it lands on.
4 x 4 slices, one per frame, partial redraw from dirty boxes.

**Phase 6: the near field.** Ring 0; still casters leave the cascades at default zoom; real hills cast
again, kept only if it passes the cost test in CS-D6.

Each phase ends with `python Tools/devloop/devloop.py gate game`, `lint`, then the Editor compile and
console. Subagents: `worker` for edits (two named files each), `verifier` for checks; they never use Unity
MCP.

## 8. Verification

**Tests (each must fail with its fix reverted, or it is deleted):**

- Ring maths: moving the focus by less than one texel gives the identical matrix; a dirty box maps to the
  right slices; the depth range encloses a given height span at the 50 degree sun.
- Scheduler: never more than the budget per frame; the sampled ring goes first; a ring swaps only after all
  its dirty slices are drawn; an unsampled ring is not drawn.

**Captures (the look is judged from these, not from a green gate):** `BigWorldCostProbe`-style pairs with
the cache off and on at mix 0, 0.05, 0.13, 0.3, 0.63 and 1, clock stopped. Mean difference under 0.5 / 255
at every mix except where ring detail is deliberately finer than today's one or two cascades; there the
cached side must be the sharper one. A zoom strip, frame by frame, must show no step at the hand-over.

**Motion checks in play mode:**

- Pan steadily for 30 seconds at mix 0.3: no shadow pops, shifts or shimmers when a ring recentres.
- Drive until a tile streams in and one streams out: shadows on the new tile appear within a second; none
  are left behind on the departed one.
- Place and remove the camp workstation: its shadow appears and goes.
- A unit walks under a cliff shadow and a tree shadow while zoomed to mix 0.3: it darkens.
- Zoom in and out across the hand-over ten times: unit shadows never double or vanish.

**Numbers (player build, alternated runs, cache on against `-benchmark-off-cached-shadows`):** held at mix
0.10 and 0.30, zoom transition out, travel up close, 500 at mid zoom. Report GPU ms, main-thread ms, 95th
percentile, and the worst frame during a ring redraw. Entry in `BigWorldPerformance_Run_Ledger.md`.

**Owner pass:** `Scenes/_BigWorld` and `Scenes/CampLoop`, the motion checks above by eye.

## 9. Risks

- **Entities Graphics and a second camera.** If subscene batches do not draw for a request-rendered camera,
  CS-D4 falls back to an enabled camera with a manual `Render` cadence. Phase 0 probe 3 settles it.
- **Zoom-band material gates.** `FarViewRealGroundGateSystem` switches `ShadowCaster` off per material by
  zoom. A ring drawn in one band is wrong in another unless the band change raises a dirty request, or the
  capture ignores the gate (cleaner: the cache always wants the real ground where it is loaded and the
  stand-in elsewhere).
- **Alpha-clipped casters** (tree cards, wheat): the capture must run their real `ShadowCaster` pass, not a
  depth override material, or trees cast rectangles.
- **Memory on Switch:** 8 to 10 MB of depth atlas against the existing 2048 cascade atlas (8 MB at 16 bit).
- **Shader variants:** no new keyword; the cached term is switched by a global, so no variant doubling.

## 10. Open decisions

- [x] **CS-D1** Built: rendering layer bit 7 **instead of** Default (not as well as it), plus the sun's custom
  shadow layers. See 12.
- [x] **CS-D2** Built: four rings, 64 m, 256 m, 1,024 m, 4,096 m, 2,048 texels each (1,024 on Steam Deck and
  Switch). See 12.
- [x] **CS-D3** Built: the cache takes the still casters at every zoom, default zoom included. See 12.
- [x] **CS-D4** Built differently: no second renderer and no renderer feature. The ring is drawn directly in
  `beginContextRendering`. See 12.
- [x] **CS-D5** Stop rule after Phase 0: 3 ms of GPU or 150 draw calls at mix 0.30. Taken as recommended and
  applied 2026-12-09: measured 0.10 ms and 135 to 139 draw calls, so the build stops here (section 11).
- [x] **CS-D6** Answered by the owner 2026-12-09: **yes, if performant.** Hills cast onto valleys again at
  default zoom in Phase 6. The test: alternated player-build runs, up close with no crowd and with 250, hill
  shadows on against off. Kept only if the mean frame and the 95th percentile are both within noise of off
  (0.3 ms) and a ring 0 redraw never costs more than 2 ms on its frame; otherwise it stays off and the
  numbers go in the ledger.
- [x] **CS-D7** Answered by the owner 2026-12-09: unit shadows stay real, in the cascades, as today; the
  size rule already drops them when a unit is under two pixels.
- [x] **CS-D8** Answered by the owner 2026-12-09: **the sun will never move.** The sun check in 3.3 stays
  only as a guard for someone editing the sun's angle in the Editor: one tolerance for all rings, redraw
  everything. No per-ring sun schedule is built, and Phase 5 stays optional.

## 11. Phase 0 results (2026-12-09)

Editor play mode in `_BigWorld`, RTX 4060 laptop, PC tier, no crowd. Full table: `BigWorldPerformance_Run_Ledger.md`
entry 25. No player build was run (none has the switch, and a build needs the owner's go-ahead); the Editor's
whole-frame GPU time at mix 0.30 (10.5 ms) matches the build's (11.2 ms), so the reading stands.

**1. The shadow pass is not the mid-zoom cost. The stop rule applies; nothing is built.**

| Zoom mix | Shadow pass GPU | Shadow draw calls | Shadow triangles | Opaque pass GPU | Whole frame GPU, shadows on / off |
|---|---|---|---|---|---|
| 0.10 | 0.05 ms | 180 | 0.26 M | 3.8 to 4.1 ms | 5.6 to 6.1 / 5.4 to 6.7 ms |
| 0.30 | 0.10 ms | 135 to 139 | 0.46 M | 8.7 to 8.8 ms | 10.5 / 10.2 to 10.9 ms |

The cost at mix 0.30 is the opaque pass, which is Frame Time Pass 2's task D1, not this spec. Of the three gains
in section 1, the first (cost) is gone. The other two are about the look (sharper shadows between mix 0.1 and
0.3; hills casting at default zoom, CS-D6) and would have to be wanted for themselves.

**2. CS-D1 probe: a rendering layer works, with one correction to 3.1.** Sun set to `customShadowLayers` with
`shadowRenderingLayers` = every layer except bit 8; 7,053 subscene entities changed through
`RenderFilterSettings.RenderingLayerMask`:

| Entities carry | Shadow casters in view | Still lit by the sun |
|---|---|---|
| Default (as today) | 124 | yes |
| Default + static bit | 124 (still cast: the trap is real) | yes |
| Static bit only | 65 | yes |

So a still caster must carry the static bit **and not Default**. The project's shaders did not darken when the
sun's lighting mask left the static bit out, so no lighting mask had to change in this view; decals and
additional lights that filter by layer were not checked. Setting `customShadowLayers` rewrites
`Light.renderingLayerMask` to the shadow mask (it read -257), which is expected.

**3. CS-D4 probe: a request-rendered camera works.** A disabled orthographic camera aimed down the sun, 2,000 m
back from the focus point, drawn with `UniversalRenderPipeline.SingleCameraRequest` into a 1024 texture in play
mode: subscene ground, cliffs, trees, ponds, the building and the stand-in beyond the resident tiles were all in
the picture at 256 m and at 1,024 m wide, including ground the game camera could not see. The culling mask
removes entity batches by Unity layer (the real ground is layer 8). CPU cost of one request: 3.5 to 3.7 ms once
shaders were warm, 15.7 ms the first time. The risk "Entities Graphics and a second camera" in section 9 is
closed. Not probed: a `ShadowCaster`-only renderer feature and the depth read-back (the probe drew colour with
the game's renderer).

## 12. What was built (2026-12-09)

The owner asked for it after Phase 0 for the look gains, on the condition that it costs nothing. Where this
section and sections 3 to 7 disagree, this section is what the code does.

**Marking (CS-D1).** `CachedShadowInvalidationSystem` moves every still renderer (no `LocalTransform`, or
`LocalTransform` with `Static`) from the Default rendering layer to bit 7 (`CachedShadowSignals.StillCasterRenderingLayerMask`).
The sun's `shadowRenderingLayers` drops bit 7 once the ring under the view is drawn, and takes every layer back
when the cache lets go. It only marks while `CachedShadowSignals.CacheIsRunning`.

**Drawing (CS-D4).** `CachedSunShadowCache` (a plain class owned by `StrategicRigDriver`) draws one ring at most
a frame inside `RenderPipelineManager.beginContextRendering`: cull with a disabled orthographic camera, then a
renderer list of the real `ShadowCaster` passes filtered to bit 7, into that ring's own D16 texture. One frame,
whole ring, so there is no spare slot and no slicing (Phase 5 is not needed). A ring draw measured 1.0 to 2.0 ms
of CPU in the Editor.

**Rings (CS-D2, CS-D3).** Four rings, each four times the last. Three are kept fresh: the smallest the view
fits in, the one inside it (so shadows near the focus stay as fine as a near cascade) and the one outside it
(so zooming out lands on a drawn ring). Rings 0 and 1 draw the real ground and the cliff walls, so hills cast
at default zoom (CS-D6); rings 2 and 3 draw the stand-in ground.

**Receiving.** `Assets/Shaders/Terrain/Include/StitchCachedShadow.hlsl` (not `Assets/Shaders/Include/`), four
separate depth textures because a compare sample of a texture array does not compile inside the sprite Shader
Graph. `PaintedGroundCore.hlsl`, `PaintedCard.shader` and `PaintedDecal.shader` take
`min(cascade shadow, cached shadow)` before the cel bands.

**Switches. It is off by default.** `TerrainPlatformProfile.cachedShadowRingCount` is 0 (off); 4 is the tested
count. `cachedShadowRingResolution` sets the texels. In a build `-benchmark-on-cached-shadows` forces four rings
and `-benchmark-off-cached-shadows` forces none. In play, through `execute_code`:
`CachedSunShadowCache.IsSwitchedOnForComparison`, `.IsSwitchedOffForComparison`, `.Strength`, `.ShowRingTint`.
Off, nothing is marked and the sun keeps every layer, so the old path is exact apart from one branch in the
lit shaders.

**Checked in `_BigWorld`, Editor, PC tier.** Cache on against cache off at mix 0, 0.05, 0.13, 0.30, 0.63 and
1.00: same picture, no missing ground, no acne seen; close shadow edges as sharp as the cascades. Shadow casters
drawn each frame fall by 14 to 28, draw calls by 14 to 32, triangles by 8% (mix 0) to 30% (mix 0.13 to 1.00).

**Cost, and why it is off.** Editor, RTX 4060 laptop, cache off and on alternated four times a zoom, median GPU
milliseconds:

| Mix | Shadow pass off / on | Opaque pass off / on | Whole render graph off / on |
|---|---|---|---|
| 0.00 | 0.039 / 0.027 | 3.61 / 3.93 | 5.41 / 5.99 |
| 0.13 | 0.079 / 0.020 | 5.35 / 5.61 | 7.22 / 7.65 |
| 0.30 | 0.113 / 0.024 | 9.59 / 10.09 | 11.41 / 11.98 |

The shadow pass gets cheaper by under 0.1 ms and every lit pixel pays one more shadow sample, so the frame is
0.4 to 0.6 ms of GPU dearer. CPU frame time moved both ways inside the noise. And in every view captured the
picture was the same with it on, so no look gain was shown: there was no hill beside the player at default zoom
to show hills casting. It turns on when (a) a build A/B shows the fewer casters and draws pay for the sample,
or (b) the owner sees hills casting and wants it at that price.

**Not done.**
- Nothing sends `CachedShadowDirtyRequest` yet. A placed or removed still object is caught by the still-renderer
  count changing; an object that changes shape without changing the count is not.
- Tree wind sway does not move a cached shadow.
- Not looked at in motion by a person: panning across a recentre, tiles streaming in, zooming across rings.
- No player build. The Frame Time Pass 2 build is the first one with it in.
