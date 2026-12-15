# Shaders — Context

Folder: `Assets/Shaders/` — reorganized + migrated to reflection-API nodes 2026-07-04
(the old `Used/`/`Unused/`/`Subshaders/`/`CustomeNodes/` split and all `_float/_half`
custom-function files are gone):

| Folder | Holds |
|---|---|
| `Graphs/` | Production shader graphs (2D, 2D array/packed/SDF/view-switching variants, `2DPaintedShader`, `3DShader`, `PainterlyShader`) — all on painted lighting, see the 2026-11-11 section. `PainterlyPaletteShader`, `PainterlyZoneGradientShader`, `2DArraySdf*`, `2DPaintedArrayShader` and `MaleNPC` were unreferenced and deleted in the 2026-12-12 cleanup; the sections below that describe them are history |
| `RenderFeatures/` | Hand-written `.shader` passes driven by the renderer features: `ViewSpaceNormalsCapture`, `RobertsCrossEdgeDetection`, `SilhouetteOutline`. **This is the live outline pipeline** (`RobertsCrossRenderFeature` + `SilhouetteOutlineFeature` in `Game_Renderer.asset`) |
| `SubGraphs/` | Only `WorldSpaceSurfaceData` — bundles Position/Normal/View geometry-context nodes for the lighting inputs; correctly a subgraph (HLSL functions can't access geometry implicitly), used by all production graphs |
| `Nodes/` | **Reflection-API node library** — one Shader Graph node per `.hlsl` file (see below) |


**Deleted 2026-12-12 (unreferenced, recover from git history):** `Legacy/`, `Spikes/`, `ColorRampShader.shader`, the whole `Nodes/Lighting/` (cel-shaded nodes, superseded by painted lighting) and `Nodes/Screen/` folders, and the nodes `ColorRamp4`, `PainterlyColor`, `SdfPaletteRecolor`, `SpriteTint`, `SpriteTintMasked`, `IfAnyNonZero`. Shader Graph stores subgraph and texture GUIDs as escaped JSON (`\"guid\":\"…\"`), so a YAML-style `guid: X` grep misses them: check graph references with a plain GUID search.

## One lighting model everywhere — painted lighting (2026-11-11)

**Supersedes every "Cel Shaded Lighting/Uniform" wiring claim below.** All eight production graphs in
`Graphs/` were converted in place from the `Cel Shaded Uniform` node to the ground's own
`SG_Lighting` custom function (`PaintedGroundGraph.hlsl` → `PaintedLighting_float` in
`PaintedGroundCore.hlsl`), so ground, units and props share one light. Owner call: cohesion over a
separate cel look; a fullscreen cel render feature was rejected (Forward+ has no G-buffer, and
per-object response would need a material-ID buffer).

- **Converter:** `.claude/skills/shader-edit/scripts/convert_cel_to_painted_lighting.py <in> <out>`
  (clones the node, seven light keywords and four properties from `2DPaintedShader`; proven by
  converting `2DShader` and diffing against that hand-made oracle). Re-run it on any new cel graph.
  `2DPaintedShader` / `2DPaintedArrayShader` are now duplicates of `2DShader` / `2DArrayShader`.
- **Per-material shadow response = the four painted dials.** `_ShadowStrength` is "how much cast
  shadow lands on me", `_NdotLInfluence` is form shading, `_AmbientTint` is this material's shadow
  colour, `_PointLightBoost` scales point lights. **Eyes stay bright in shadow by setting
  `_ShadowStrength 0` + `_NdotLInfluence 0`** (`Materials/Units/Eyes.mat`) — no special shader.
- **Global dials** live on `TerrainLightingBridge`: ambient tint (shadow-side colour, existing),
  `shadowSoftening` (`_StitchShadowSoftening`) and `shadowBandHardness`
  (`_StitchShadowBandHardness`, 1 = hard cel edge on cast shadows and form shading, ground included).
  Unset globals read 0 = no change.
- **Coloured shadows through glass.** `Core/RenderFeatures/TintedGlassShadowFeature.cs` draws every
  shader pass tagged `LightMode = StitchTintedShadow` from the sun into a 1024² light-space texture
  (rgb = filtered light colour, multiply-blended; a = depth01 of the nearest glass, min-blended) and
  publishes `_StitchTintedShadowTexture` / `_StitchTintedShadowWorldToLight` /
  `_StitchTintedShadowParams`. `PaintedLighting_float` multiplies the sun by it for anything further
  from the sun than the glass. `Shaders/StitchGlass.shader` (`StitchPunk/Glass`) is the first caster;
  it has no ShadowCaster pass on purpose (an ordinary shadow would black out the colour).
  **The feature must be added to `Game_Renderer.asset` by hand**, and it uses the camera's cull
  results, so off-screen glass does not cast.
- `Nodes/Lighting/CelShaded*.hlsl` are now unreferenced by production graphs (parked, not deleted).
- **Not yet seen in the Editor as of writing** — if this note still says so, the look is unverified.

## Ink look experiment — ground ink detail, tile edges, hatched shadows (2026-11-18/19)

Spec + build log: `Verification/InkLook_System.md`; look pass `verify-ink-look.md`. Judge it against
`Claude/TextureInspo.png`, never against the spec text.
- **Global, ground only.** `TerrainLightingBridge.inkLookEnabled` turns on the global keyword `STITCH_INK_LOOK` and the
  `_Stitch*` ink globals; only `Painted/Ground` reads them. Per-material ink properties were removed on purpose: the
  zoomed-out stand-ins are baked material copies (`TerrainStrategicBaker`) and never picked them up.
- **Hatch shading was tried and removed (owner, 2026-11-20: "looks bad").** Texture hatch, then procedural world/object
  hatch on ground, objects and flat cards; all code deleted, `PaintedLighting_float` restored. Do not re-propose without a
  new owner reference.
- **Editor captures after a recompile render empty** (only plain GameObjects): the tile subscenes close and the
  Editor World does not tick while Unity is unfocused. `World.DefaultGameObjectInjectionWorld.Update()` ~20 times in
  `execute_code` rebuilds the renderables (after a scene reopen also call `EditorApplication.update.Invoke()` in the same loop, or
  live baking never runs: 49 renderables instead of ~390; shoot in a separate call after the count settles, or the first shots
  render black); then `Camera.main` (moved temporarily) + `Render()` into an RT works. A
  second `new Camera` + `CopyFrom` rendered the main camera's view regardless of its transform.
- **Checking a shader variant compiles:** `ShaderUtil.CompilePass(material, passIndex, true)` on a temp material with
  the keywords enabled, then `ShaderUtil.GetShaderMessages(shader)`. One variant per `execute_code` call: compiling
  every pass of several variants in one call timed out silently (null result).

## Reflection-API node convention (Unity 6.5+)

`.hlsl` files that `#include "ShaderApiReflectionSupport.hlsl"` (package-provided;
nothing under Assets) and mark **exactly ONE function per file** with
`UNITY_EXPORT_REFLECTION` + `///<funchints>`/`///<paramhints>` XML hints — the
importer turns each file into a real Shader Graph node. Hint rules: `<sg:Color/>`
only on float3/float4, `<sg:Range>` only on scalars, `<sg:Default>` =
comma-separated floats. Shared math lives in non-exported `*Common.hlsl` files
next to the nodes (no reflection include, no export macro). Texture ports work
via `UnityTexture2D`/`UnitySamplerState` parameters (`.Sample(sampler, uv)`).
Reference examples: `Vault/Tasks/Materials/*.hlsl`. **Confirmed working
in-Editor 2026-07-04** (production graphs run on these nodes).

## Node library — `Nodes/`

ProviderKeys are `StitchPunk.<Name>`; search the Create Node menu for "StitchPunk".

- `Nodes/Lighting/`, `Nodes/Screen/` and `Nodes/Utility/IfAnyNonZero` were deleted 2026-12-12
  (no graph used them; the outline pipeline is the hand-written `RenderFeatures/` passes).
- **Reflection nodes work from `Packages/`, not just `Assets/` (verified
  2026-08-19).** Shader Graph's function-reflection scanner picks up any `.hlsl`
  in the project, including inside a UPM package. This matters more than it
  sounds: it means a *package* can ship first-class Shader Graph nodes and stay
  self-contained, so its graphs work for a buyer who has none of this project's
  `Assets/`. Architecture §6.1 assumed the opposite and specified standard
  Custom Function nodes for the toolkit on portability grounds — that
  constraint was never real.

  The DOTS Animation Toolkit's nodes therefore live at
  **`Packages/com.dotsanimationtoolkit/Shaders/Nodes/`**, not under
  `Assets/Shaders/Nodes/`: `ToolkitBillboardVertex` (billboard displacement,
  **vertex stage**), `ToolkitVatBoneSkin` / `ToolkitVatVertexFetch` (VAT,
  **vertex stage**, point/clamp sampler or limbs melt), `ToolkitFlipbookSliceUV` /
  `ToolkitFlipbookSliceIndex` / `ToolkitFlipbookAtlasUV` (fragment). ProviderKeys
  are `DotsAnimationToolkit.*`, fully qualified: the package's own
  `Conformance_D` test forbids a bare `StitchPunk.` prefix inside the package,
  because a sellable package must not carry the host's namespace.

  The package's three graphs (`ToolkitSpriteUnlit`, `ToolkitSpriteUnlitArray`,
  `ToolkitVatCrowdUnlit`) are built from these, and the hand-written `.shader`
  files are gone (2026-08-19, amendment A46). They search under
  **StitchPunk/Animation** alongside the rest of the library, so the split
  location is invisible in the Create Node menu.

  **They are thin wrappers over the package's own includes, deliberately.** The
  maths stays in `Shaders/Includes/*.hlsl`, which any project can `#include`
  without Shader Graph at all; the node is a shell. Change the maths in the
  include, never in the node.

  Two traps worth knowing. `ToolkitBillboardVertex` reads the
  `_ToolkitCameraForward` global rather than exposing a port. **Nothing in this
  project writes that global any more** — `ToolkitCameraBinder` went with the
  demo folder on 2026-08-29, and the game's own `BillboardSystem` is a separate
  path that does not touch it. Anything using the toolkit's screen-aligned mode
  needs a host writer first. The reason it is a global: screen-aligned billboarding silently degrades to spherical
  when that forward is zero, and a port someone forgot to wire looks exactly
  like a working billboard that curves at the screen edges. And the wrapper
  unwraps `UnityTexture2D.tex` / `UnitySamplerState.samplerstate` before calling
  the include, because the include takes raw `Texture2D`/`SamplerState` to stay
  usable outside Shader Graph.
- **`Nodes/Sprite/`** — outline-safe multiply-tint for baked vector sprites
  (from `Vault/Tasks/Materials/info.md`). `SpriteTint` (single zone:
  `baseColor.rgb * tint.rgb`; black outline `0*tint=0` stays black) and
  `SpriteTintMasked` (up to 3 zones via an R/G/B mask baked on the same UVs,
  outline/detail pass through the free channel). Library/hand-wire nodes — the
  production 2D graphs already do the single-zone multiply via `_BaseColor`
  (see below), so these are for new graphs or the future multi-zone parts.
  `PackedChannelRecolor` (2026-07-11) — composites a channel-PACKED mask texture
  (Texture Channel Packer output) into a recolorable sprite: R = base fill,
  G = layer 2 on top, B = layer 3 on top, A = literal output alpha. Each layer's
  RGBA color input tints with its RGB; the color's **alpha is the layer's blend
  strength** (0 = layer off — e.g. hide the bloody mouth), base layer ignores its
  alpha. Unclaimed pixels composite black, so outlines survive recoloring.
  `PackedChannelSwitch` (2026-07-11) — TWO-VARIANT packed sprite: one slice
  carries two shape/alpha pairs; a switch picks the pair. Normal = R shape ×
  color, A alpha; alt = G shape × color, B alpha (repacked 2026-10-09 — was B/A). Built for hair-under-hats
  (alt = hat-hugging silhouette, same slice + rolled colour); wire Use Alt
  Shape to a per-instance float property so equipment code flips it per
  character (0–1 cross-fades). Built as `2DViewSwitchingPackedArrayShader`;
  `_UseAltShape` was a blackboard property with no PropertyNode wired to the
  switch (slot 3 sat on its literal 0) until 2026-10-09 — check the wire first if
  the alt shape ever stops responding.

## Packed-channel recolor graph — `2DPackedRecolorShader` (2026-07-11)

Duplicate of `2DTextureArrayShader` with the albedo path swapped: `Sample
Texture 2D Array (_Texture2D_Array, _ImageIndex)` → **Packed Channel Recolor**
(→ its Recolored Alpha drives the Alpha block) → `× Cel Shaded Lighting →
interactable Branch`. The old sample-tint Multiply is gone — **`_BaseColor` IS
the base (R) layer color**, so the existing per-instance `BodyPartTint`
component drives the base recolor with no new plumbing (its alpha is ignored:
base is always on). `_SecondaryColor` (G) and `_TertiaryColor` (B)
(ColorShaderProperty, **Hybrid Per Instance**) feed the top layers; toggle a
layer per unit by writing its color's ALPHA (0 = hidden). Test material:
`Materials/Units/PackedRecolorTest.mat` (binds `T_Packed2` — the 8×8 head
flipbook imported as a Texture2DArray). DOTS per-instance override components
for _SecondaryColor/_TertiaryColor are **not yet written** (follow the
`BodyPartTint` pattern in `Components/Animation/AnimationComponents.cs`).

## Per-instance sprite tint — `_BaseColor` (2026-07-05)

Both `2DShader` and `2DTextureArrayShader` already multiply their sprite by a
`_BaseColor` colour property (`texture sample × _BaseColor → Cel Shaded
Lighting → Base Color`) — that IS the outline-safe multiply-tint. `_BaseColor`
is now **Hybrid Per Instance** (`overrideHLSLDeclaration:true`,
`hlslDeclarationOverride:3`) in both graphs, matching `_ImageIndex` /
`_IsInteractable`. The DOTS override is `BodyPartTint : IComponentData`
(`[MaterialProperty("_BaseColor")]`, `float4 Value`) in
`Components/Animation/AnimationComponents.cs`, baked **white (1,1,1,1)** on every
rendering body part by `BodyPartAuthoring` (alongside `ImageIndexOverride`).
White = authored colour unchanged; a skin/design system writes per-part colours
and the crowd still batches into one draw call. **Gotcha:** because the part
carries a per-instance override, color-picking `_BaseColor` on the *material*
no longer drives baked parts (the component wins) — set the entity's
`BodyPartTint.Value` to tint a specific part. Bake the sprite atlas
**white-fill / black-outline** or the multiply muddies the colour.
- **`Nodes/Painterly/`** — single-RGB-mask painterly setup (recreation of the
  Unreal color-curve workflow in `Vault/Tasks/Materials/Transcript.md`; wiring
  guide: `Vault/Tasks/Materials/PainterlyShader_Guide.md`, migration checklist:
  `ShaderRework_SetupGuide.md`). `PainterlyCommon.hlsl` + nodes `SelectChannel`,
  `ValueContrast`, `ColorRamp4` (VARIABLE-stop ramp: Stop Count 1–4, every stop
  has its own position slider, positions self-clamp ascending; smoothness 0 =
  hard toon bands), `RampUVFromValue` (grayscale float → **inverted** ramp U,
  V fixed 0.5 — the live colour path on `PainterlyShader`, see the 2026-07-28
  section), `HueSatValue` / `SelectChannel` / `ValueContrast` (all void+out since
  2026-07-28), `ObjectRandom` (position-hash per-instance
  variation; feed from Object node — drives hue/value jitter AND the mask UV
  shift via the `_UVJitter` slider, so moving a prop re-rolls its strokes),
  `PainterlyColor` (combined node, same
  variable-stop ramp; Mask Value output feeds `HeightToNormal`), and
  `HeightToNormal` (ddx/ddy world-space bump from the mask height — plugs into
  Cel Shaded Lighting's Normal input, since the custom-lit graphs have no
  master-stack Normal block for tangent normal maps). Mask generator:
  `Assets/_Scripts/Editor/PainterlyMaskGenerator.cs` → **Stitch Punk ▸ Generate
  Painterly Mask Texture** → `Assets/Textures/Painterly/T_PainterlyMask.png`
  (tileable, linear, R/G/B = three independent stroke layers). Hand-painted
  masks: paint three plain grayscale PNGs (`Mask_R/G/B.png`, same folder), then
  pack them with the DOTS Animator's **Texture Packer** tab — wire each
  file's R channel into the output R/G/B slots, bake over `T_PainterlyMask.png`,
  and save a recipe beside it for one-click repacks. The bake overwrites in
  place, preserving GUID/import settings. (This replaced the fixed-purpose
  `PainterlyMaskPacker.cs` menu item, deleted 2026-07-09.) See [[Editor]].

## Cel shading collapsed to 4 artist dials — `CelShadedUniform` (2026-07-28)

`PainterlyShader` **only** so far. The other seven graphs still use `CelShadedLighting` — see the
rollout note at the end of this section.

The old node exposed **nine** per-material lighting dials, seven of which are band-shape values that
must NOT vary between objects if a scene is to read as one style. `Nodes/Lighting/CelShadedUniform.hlsl`
(`StitchPunk.CelShadedUniform`, guid `ad6e4220eb1d45b4834a8b3a36f18b87`) exposes four instead:

| Input | Property | Notes |
|---|---|---|
| Shininess | `_Smoothness` (reused) | tightens **and** strengthens the specular |
| Rim Strength | `_RimStrength` (new) | **decoupled** from shininess — matte objects can still rim |
| Shadow Lift | `_ShadowLift` (new) | how far shadows come up off pure black |
| Shadow Tint | `_ShadowTint` (new) | colour shadows settle toward |

- **The seven `kUniform*` edge constants are frozen at the top of `CelShadedCommon.hlsl`.** Tuning the
  look is a one-line edit there that moves every material at once. Do not re-expose them.
- **`CelShadedLighting` was NOT touched.** It is placed in 8 graphs and a signature change there
  renumbers slots in all of them — the single easiest way to break every shader in the project. The
  new node is a parallel addition; rollout is per-graph node-swap, not a signature edit.
- **Shadow Lift is genuinely new math.** `CelShadedLightingCore` bottoms out at literally zero
  (`color = lightColor * (diffuse + max(specular, rim))`), so a fully shadowed fragment multiplied
  albedo by 0 and went **pure black** — there was no way to say "dark but still coloured".
  `CelShadedUniformCore` ends with `color = shadowTint * lift + accumulated * (1 - lift)`.
  **lift 0 reproduces the old math exactly**; lift 1 is fully flat.
- **Why this was overdue:** `Painterly.mat` had `_EdgeSpecularOffset: -35.79`, `_EdgeSpecular: -2.63`,
  `_RimThreshold: 2` — far outside their declared 0–1 sliders. That makes the specular smoothstep
  `smoothstep(-36.6, -38.4, spec)` with edge0 > edge1, which saturates to **1 everywhere**: the
  "specular" was a flat `+0.7` constant being used as a fake ambient. Un-exposing/removing those
  properties snaps the look to the frozen defaults, so **the material will change visibly** — the
  previous state was accidental, not authored.
- `Painterly Color` (21 slots, only `maskValue` live) was replaced by **`Select Channel` →
  `Value Contrast`**, which is exactly what `maskValue` computed. 22 dead properties removed
  (`_ColorA-D`, `_PositionA-D`, `_StopCount`, `_RampSmoothness`, `_Saturation`, `_Value`,
  `_HueJitter`, `_ValueJitter`, `_RimThreshold`, the 7 `_Edge*`). Exposed properties: **20 → 15**.
- **`SelectChannel` and `ValueContrast` converted to `void`+`out`** (like `HueSatValue` before them),
  since no returning reflected node had ever been placed in a graph and the slot ids were unverified.
  Both were in zero graphs. The Painterly node library is now uniformly `void`+`out`.

### Rollout to the other 7 graphs — not done

`2DShader`, `2DArrayShader`, `2DPackedArrayShader`, `2DViewSwitchingPackedArrayShader`, `3DShader`,
`PainterlyPaletteShader`, `PainterlyZoneGradientShader`. Per graph: swap the `Cel Shaded Lighting`
ProviderNode for `Cel Shaded Uniform` (8 slots vs 13), re-point `_Smoothness`/Position/Normal/View,
add `_RimStrength`/`_ShadowLift`/`_ShadowTint`, delete `_RimThreshold` + the 7 `_Edge*` properties.
Deliberately deferred until the frozen constants are confirmed on `PainterlyShader` in-Editor —
tuning them after 8 graphs are converted is 8 graphs to redo.

### ⚠ Editing a graph while its Shader Graph window is open will clobber one side

During this change the on-disk graph twice diverged from what the surgery script wrote: an edge into
`Luminance Ramp UV` was re-sourced, `SurfaceDescription.Alpha` lost its input entirely (everything
renders opaque), `_IsInteractable` flipped exposed→hidden, and a stray `_Offset` PropertyNode
vanished. Replaying the identical script on the identical backup produced the **correct** result, so
the script was not at fault — an open editor was writing its in-memory copy over the file.
**Close the Shader Graph window before scripted surgery, and reopen it after.** Verify block inputs
(`BaseColor`, `Alpha`) after any edit — a disconnected Alpha block still validates ALL CLEAN.

## PainterlyShader colour = inverted-luminance gradient map through a baked ramp (2026-07-28)

**This supersedes the `_GradientLUT` / `_GradientRow` half of the 2026-07-27 section below for
`PainterlyShader` only.** The base graph no longer picks a colour by UV row — it does a true
gradient map: the stroke texture's luminance chooses a position along a single-ramp texture.

Albedo chain now reads:

```
_MainTex Sample .RGBA -> Select Channel (_Channel) -> Value Contrast (_Contrast) -+-> Height To Normal
                                                                                  |
                                            Ramp UV From Value <------------------+
                                                     |
                                            _RampTex Sample .UV
                                                     |
                        Hue Sat Value (_HueShift) -> lit Multiply.A -> Lerp -> Branch -> BaseColor
```

- **`Nodes/Painterly/RampUVFromValue.hlsl`** (`StitchPunk.RampUVFromValue`, guid
  `9fec3781418c4307ad718bc9f03c7716`) — takes the grayscale float and **inverts** it:
  value 1.0 (light) → U 0.0 (ramp start), 0.0 (dark) → U 1.0 (ramp end). **Author ramps
  left-to-right as highlight → shadow.** V hardwired to 0.5 (one ramp per texture, every row
  identical — no row to pick).
- **`Value Contrast`'s output is the single grayscale source of truth**, feeding BOTH the ramp
  lookup and `Height To Normal`. That is what makes `_Channel` and `_Contrast` shape colour and
  bump identically.
- ⚠ **Never drive a ramp lookup from a luminance of the raw `_MainTex` sample.** `_MainTex` is the
  packed stroke mask: R/G/B/A are four INDEPENDENT noise layers, not the channels of one colour.
  `dot(rgb, Rec.709)` averages all of them together, so the ramp ignores `_Channel` entirely and the
  slider appears to affect only the normal/bump path. This shipped briefly (a `LuminanceRampUV` node,
  deleted 2026-07-28) and is exactly the bug it caused. Extract one channel first, always.
- **`HueSatValue` signature changed** from `float3 HueSatValue(...)` to `void HueSatValue(...,
  out float3 outputColor)`, and its first param `color` → `inputColor`. It was placed in **zero**
  graphs at the time, so no slot renumbering fallout. Reason: no returning reflected node had ever
  been placed in this project, so return-value slot ids were unverified — void+out is the proven
  pattern. Slots: 1 inputColor, 2 hueShift, 3 saturation, 4 value, 5 outputColor.
- Only `hueShift` is wired (to the **re-exposed `_HueShift` property**, reusing the old painterly
  hue dial rather than adding a duplicate). `saturation`/`value` sit at their 1.0 slot defaults —
  wire them to properties if per-material sat/value is ever wanted.
- **`_RampTex` was broken**: serialized `m_GeneratePropertyBlock: false` +
  `hlslDeclarationOverride: 2` (**Global**), so it was not a material property at all and
  `material.SetTexture("_RampTex", …)` silently did nothing (`Painterly.mat` had it null). Now a
  normal per-material texture slot. **If a ramp ever "doesn't apply", check this flag first.**
- **Swept:** the dead `Vector 2` node + `_GradientRow` property (leftovers from the 64×64 LUT
  path — the Vector2's output was already connected to nothing). The graph's
  `m_CustomEditorGUI` hook was cleared.
- `Painterly Color` was replaced by `Select Channel` → `Value Contrast` in the same-day cel-shading
  pass (see the section above); `_Channel` and `_Contrast` drive **both** colour and bump.
- **Retired:** `Editor/RampShaderGUI.cs` (deleted). It baked a runtime `new Texture2D` that was
  never an asset, so the reference could not survive serialization or exist in a build — a second,
  independent reason the old setup could not have worked. `Shaders/ColorRampShader.shader` (a
  scratch UV-ramp test used by `Materials/Painterly 1.mat`) lost its `CustomEditor` line with it.

### Ramp authoring — `ColorRampSO` + `ColorRampGenerator` (2026-07-28)

- `Data/SOs/ColorRampSO.cs` — one asset per ramp: `Gradient gradient`, `width` (8–1024, default
  256), `sRGB`. Create via **Assets ▸ Create ▸ Colors ▸ Color Ramp**.
- `Editor/ColorRampGenerator.cs` — **Bake Ramp Texture** button on the SO's inspector (with a live
  gradient preview + the current on-disk texture), and **Stitch Punk ▸ Bake All Color Ramps**.
  Output: `Assets/Textures/ColorRamps/T_Ramp_<asset name>.png`, 8px tall (readable Project-view
  thumbnail; V is irrelevant), **sRGB / Clamp / Bilinear / no mips / uncompressed**.
  **Clamp is load-bearing** — a pure-white or pure-black pixel lands exactly on U 0 / U 1 and must
  hold the end colour, not wrap to the opposite end of the ramp.
- Bakes **overwrite the same path**, so the PNG's GUID and import settings survive and materials
  never lose their ramp. **Renaming the SO mints a new texture** and orphans the old one.
- Unlimited stops and Blend/Fixed mode come free from Unity's gradient editor — **Fixed mode is how
  you get hard cel bands**, no shader work involved.

## Painterly ramp is now gradient-LUT-driven, not an analytic 4-stop ramp (2026-07-27)

`PainterlyColor`'s built-in ramp (`ColorA-D`/`PositionA-D`/`StopCount`/`RampSmoothness`, plus its
post-ramp `HueShift`/`Saturation`/`Value`/`HueJitter`/`ValueJitter`) is **no longer the live colour
path** on any of the three production painterly graphs — those 15 properties still exist on the node
(its HLSL signature wasn't touched, to avoid a cross-graph slot-renumber) but are now hidden from the
material Inspector (`m_GeneratePropertyBlock: false`) because their computed `color` output is either
unused (`PainterlyPaletteShader`, `PainterlyZoneGradientShader` — always used only `maskValue`) or,
on `PainterlyShader`, has been rewired away entirely. Do not re-expose them; add real inputs to the
new gradient path below instead.

- **`PainterlyShader`** (the base "big general mix" graph — rocks/clutter/single-continuous-blend
  props) now samples the shared `_GradientLUT` instead of computing `Painterly Color`'s analytic
  ramp: `Painterly Color`'s `maskValue` output (channel-select + contrast, unchanged) feeds a
  hand-built **Vector 2** node's X; a new single-float property **`_GradientRow`** (0–1, same
  row-band convention as `PainterlyPaletteShader`'s mesh-UV.y) feeds its Y; the Vector2 Out feeds a
  new `Sample Texture 2D` on `_GradientLUT`, whose RGBA replaces `Painterly Color`'s old `color`
  output at the lit-colour Multiply. **`_GradientRow` is the one artist-facing "which gradient" dial**
  — the ramp itself is authored once as a `Gradient` entry in `PainterlyGradientLUTSO` (Blend or Fixed
  mode, unlimited stops via Unity's native gradient-key editor), not per-material colour/position
  fields. Hue-shift/jitter scrolling (discussed but not built) would be a future add-on — right now
  the ramp position is pure `maskValue`, no per-instance variation.
- **`Vector2Node`** had no live instance anywhere in the project to clone from, so it was hand-built
  from explicit, individually-templated slots (X/Y from a plain `Vector1MaterialSlot`, Out from a
  plain `Vector2MaterialSlot`) rather than relying on Unity to backfill a minimal stub — **this is the
  one piece of this change without an in-repo precedent to verify against; check Console after import**
  for anything referencing this node before trusting it further.
- **`PainterlyPaletteShader` / `PainterlyZoneGradientShader`** only got the property-hiding half of
  this (their `Painterly Color` ramp `color` output was already dead) — no wiring changed there.

## Painterly palette atlas — `PainterlyPaletteShader` (2026-07-04)

A UV-driven palette variant of `PainterlyShader`: the mesh UV samples a **64×64 gradient atlas**
(`_GradientLUT`) to pick a **base colour per part** (sword hilt → brown row, blade → grey row);
Cel Shaded Lighting does the shading. The stroke mask (`_MainTex`) no longer drives colour here —
it feeds **only** Height To Normal (the painterly surface). A material needs BOTH textures set.

- **Node:** `Nodes/Painterly/PainterlyGradientMap.hlsl` (`StitchPunk.PainterlyGradientMap`) —
  `saturate(uv)` sample of the LUT, colour out only. Thin, self-contained (no `PainterlyCommon`).
- **Graph:** `Graphs/PainterlyPaletteShader.shadergraph` — built by duplicating `PainterlyShader`
  and swapping the albedo source: a built-in **Sample Texture 2D** (`_GradientLUT`, mesh UV) feeds
  the albedo Multiply's A input in place of `Painterly Color`'s colour out. `Painterly Color`
  stays (its Mask Value out still drives Height To Normal). The graph uses the **built-in** sampler
  rather than the reflected node — cloning reflected texture/sampler slots has no safe same-file
  template; behaviour matches because the LUT imports **Clamp**. Swap the node in by hand if wanted.
- **LUT authoring:** `Data/SOs/PainterlyGradientLUTSO.cs` (a `List<Gradient>`, one per colour zone)
  → **Stitch Punk ▸ Generate Painterly Gradient LUT** (`Editor/PainterlyGradientLUTGenerator.cs`)
  bakes `Textures/Painterly/T_PainterlyGradientLUT.png` (gradient index 0 = top band; equal row
  bands give UV tolerance) + a `_rows.txt` reference sheet (UV.y band → zone). Importer: **sRGB on,
  Clamp, Point, no mips, uncompressed** — Point + Clamp keep colour zones crisp (no row bleed).
  Each `Gradient`'s own **Blend/Fixed mode** (Unity's built-in gradient editor) controls whether its
  row is a smooth ramp (Blend) or a hard-edged swatch strip with zero interpolation (Fixed) — a "car
  paint colours" row with 6 distinct picks is just a Fixed-mode gradient, no code involved.

## Zone-based item recolor — `PainterlyZoneGradientShader` (2026-07-27)

Multi-part item recolor (e.g. a car with independently-coloured body/trim/glass) built by combining
the packed-channel zone idea from `2DPackedRecolorShader` with the gradient-LUT palette idea from
`PainterlyPaletteShader`, so items pull colour from the same artist-authored, unlimited-stop gradient
resource characters and painterly props already use — no raw colour pickers.

- **Graph:** `Graphs/PainterlyZoneGradientShader.shadergraph` — duplicated from `PainterlyPaletteShader`
  then extended via scripted graph surgery (`shadergraph_lib.py`), not hand-wired in the Editor.
- **New texture property `_ZoneMask`** (separate from `_MainTex`, sampled at **plain, unjittered mesh
  UV** — zone identity must stay exact per copy, unlike the stroke mask's per-instance jitter): a
  channel-packed mask (Texture Channel Packer, same convention as character part masks) where R/G/B
  identify up to 3 colourable zones. Author its channels with real grayscale/brush variation, not flat
  0/1 fills — that variation is what reads as painterly shading once multiplied through.
- **Three `_ZoneXPaletteUV` Vector2 properties** (`_ZoneAPaletteUV/_ZoneBPaletteUV/_ZoneCPaletteUV`):
  each is a raw UV into the shared `_GradientLUT` (X = position along that row's gradient/swatch strip,
  Y = which row/family) sampled via a built-in Sample Texture 2D (same "no reflected-node texture
  clone" precedent as `PainterlyPaletteShader`) — NOT mesh-driven, these are per-material (or later,
  per-instance) picks into the curated palette.
- **`Packed Channel Recolor` node** (cross-graph-cloned from `2DPackedRecolorShader`, unmodified):
  `packedSample` = `_ZoneMask` sample, `baseLayerColor/secondLayerColor/thirdLayerColor` = the three
  LUT samples instead of literal `_BaseColor/_SecondaryColor/_TertiaryColor` properties. Its
  `recoloredColor` output replaces `PainterlyPaletteShader`'s single LUT-sample-by-mesh-UV as the input
  to the existing lit-colour Multiply — everything downstream (Cel Shaded Lighting, interactable
  Branch, BaseColor block) is untouched. `recoloredAlpha` is left unconnected; Alpha still comes from
  the stroke mask's alpha channel, same as `PainterlyPaletteShader`.
- Stroke mask (`_MainTex`) → `Painterly Color` → `Height To Normal` path is **fully unchanged** — zone
  colour and painterly surface detail stay decoupled, same as the palette shader.
- No new `.hlsl` node files — this is pure graph wiring reusing `PackedChannelRecolor` and the
  built-in `Sample Texture 2D` node exactly as they already work elsewhere.
- **Not yet done:** no test material, and no per-instance (DOTS) variant of the `_ZoneXPaletteUV`
  properties — those are plain material properties for now (fixed-per-item-type). Follow the
  `BodyPartTint` pattern in `Components/Animation/AnimationComponents.cs` if per-instance variation
  is needed later.

## Custom hand-authored mips (Texture Packer) — you set the count, no auto-fill (2026-07-07)

`Editor/TextureArrayBuilder.cs` (`TexturePackerBuilder` custom inspector on `TexturePackerConfig`)
builds a `Texture2D` or `Texture2DArray` from **explicitly assigned per-level textures** — so mips
are hand-authored (painterly/pixel control) instead of Unity's box-filter blur. How it works:

- **The mip count *is* your array length.** It allocates `new Texture2D(baseSize, baseSize, format,
  mips.Length, linear)` (array path: `mipCount = slices[0].mips.Length`, and every slice must match
  or it errors `inconsistent mip count`), `SetPixels(src.GetPixels(), m)` per level, then
  **`Apply(false)`** — the `false` means **do NOT auto-generate mips**. Unity never fills missing
  lower levels; the chain ends at your last provided one.
- **Stopping early is fine — sampling clamps to your smallest level.** You do *not* need to go down
  to 1×1. Mips only matter for **minification** (sprite drawn smaller than native); with our fairly
  fixed 2.5D camera, slices rarely render far below native, so a shallow chain is plenty.
- **Per-level requirements:** each `mips[m]` must be the exact halved dimension (mip0 = baseSize²,
  mip1 = (baseSize/2)², …) or `SetPixels` throws; every source needs **Read/Write enabled** (else
  `needs Read/Write enabled`). Output asset is written next to the config (`_Tex.asset` / `_Array.asset`).

**Decision (2026-07-07):** for the 256px unit slices we author the chain down to **32** only
(256 → 128 → 64 → 32 = 4 levels, mips 0–3) and stop. Below 32 is imperceptible at our on-screen
sizes and just clamps. Only add a 16 level if the most zoomed-out framing shrinks a unit to a few
pixels and shows shimmer.

## Outline features are incompatible with MSAA — use post-process AA (2026-07-06)

**Do not turn on MSAA in the URP asset (`Game_RPAsset.asset`, `m_MSAA`). Keep it at 1
(off).** The two outline renderer features (`RobertsCrossRenderFeature`,
`SilhouetteOutlineFeature` in `Core/RenderFeatures/`) fundamentally conflict with MSAA:

- Each capture pass renders normals/silhouette into an offscreen color RT while sharing
  the camera depth read-only via `SetRenderAttachmentDepth(activeDepthTexture, Read)`
  (so occluded outline-layer geometry isn't outlined through walls). Render Graph
  requires all attachments in a pass to agree on MSAA sample count.
- Turn MSAA on → the shared depth is multisampled → the capture throws
  **"Mismatch in number of MSAA samples ... Expected 2 but got None"** (the trailing
  `ZBinningJob`/`ForwardLights` error is just cascade noise — ignore it). This is *our*
  Normal Capture Pass, **not** SSAO/Decals/Depth-Priming (none of those are on the
  renderer — don't chase them).
- Matching the capture RT's `msaaSamples` to the camera makes it compile but then the
  outline shader (`RobertsCrossEdgeDetection.shader`, plain `TEXTURE2D` +
  `SAMPLE_TEXTURE2D`) can't sample a multisampled texture → *"A multisampled texture
  being bound to a non-multisampled sampler. Disabling ..."* → outline silently gone.
  Tried and reverted; would need a `Texture2DMS` shader rewrite or an extra resolve pass.

**Resolution (chosen): post-process AA instead of MSAA.** For flat 2.5D quads MSAA only
AAs geometry edges anyway — the visible aliasing is on shader-drawn outlines and sprite
alpha, which post AA handles and MSAA does not. The game camera prefab
`Assets/Prefabs/SetUp/Main Camera 1.prefab` is already configured this way:
`m_RenderPostProcessing: 1`, `m_Antialiasing: 2` (**SMAA**), `m_AntialiasingQuality: 2`.
So the config is already correct — just never raise `m_MSAA`. Switch-perf alt: FXAA
(`m_Antialiasing: 1`) is cheaper than SMAA if needed.

## Migration log (2026-07-04, complete)

- All `_float/_half` custom-function HLSL converted or deleted; the three
  production graphs rewired to **Cel Shaded Lighting** in-Editor and
  `LightingCelShaded.hlsl` deleted.
- Dead code removed after a usage audit: `PostProcessing.shadergraph` (referenced
  by nothing — the outline was never shader-graph in production), the six outline
  subgraphs (only consumer was the parked `Legacy/OutlineShader`),
  `GetCrossSampleUVs.hlsl`, and `Core/RenderFeatures/CelShadingFeature.cs`
  (not on the renderer; its `Shader.Find("Hidden/CelShading")` target never existed).
- Bug fixes made during conversion (live in the Screen nodes): the old
  `ComputeScreenSpaceNormal` never compiled (1-arg vs 2-arg signature mismatch)
  and used `_ScreenParams.zw` (= 1 + 1/res) as a texel size; the old debug
  lighting file always returned its light-count overlay.

## Painted-ground lighting on sprites — `2DPaintedShader` (2026-09-20)

`Assets/Shaders/Graphs/2DPaintedShader.shadergraph` (guid
`432967785a7b4b83a06852ad6975b31c`) is `2DShader` with the cel chain swapped for the
**ground's own** lighting function, so sprites and `Painted/Ground` sit in the same light.
Built by graph surgery (script kept in the session scratchpad; it is a straight
duplicate + node swap, re-derivable from this note).

What changed against `2DShader`, and why each one is load-bearing:

- **Lit → Unlit subtarget.** `PaintedLighting_float` runs its *own* main-light + cluster
  light loop and the result is multiplied into Base Color. On the Lit subtarget URP would
  then light that result a second time, so the sprite could never match the ground. The
  four 2D graphs are all `UniversalLitSubTarget` today and every Painted* shader is Unlit —
  that split is the whole reason a separate graph exists instead of an edit in place.
  Dropping the subtarget means dropping the Lit-only surface blocks (Smoothness, NormalTS,
  Emission, Occlusion, Specular, Metallic); BaseColor / Alpha / AlphaClipThreshold stay.
- **The seven URP keywords are declared on the blackboard** (`MAIN_LIGHT_SHADOWS`,
  `_CASCADE`, `_SCREEN`, `ADDITIONAL_LIGHTS`, `ADDITIONAL_LIGHT_SHADOWS`,
  `CLUSTER_LIGHT_LOOP`, `SHADOWS_SOFT`, all Boolean/Global/multi-compile). An Unlit target
  does not declare them, and without them the light loop compiles to ambient only — a flat
  wash with no shadow and no campfire pool, which looks *plausible*, not broken. Copy them
  with any future Painted graph.
- **`SG_Lighting (Custom Function)`** on `PaintedGroundGraph.hlsl`
  (guid `7f3a1c9e5b2d4e6f8a9b0c1d2e3f4a5b`), slots 0..6 =
  posWS, normalWS, ambientTint, shadowStrength, ndotlInfluence, pointBoost, out lighting.
  Deliberately the same node the ground graph uses, not the reflected `Painted Lighting`
  node (`Painted.Lighting`, in `PaintedGroundNodes.hlsl`): the custom-function wrapper
  computes screen UV from the world position internally, so no Screen Position node is
  needed, and "identical to the ground" is then true by construction. posWS/normalWS come
  from the existing `WorldSpaceSurfaceData` subgraph outputs [1] and [2].
- **Four per-material dials, cloned from the ground graph with its defaults and reference
  names**: `_AmbientTint` (white), `_ShadowStrength` (0.6), `_NdotLInfluence` (0.15),
  `_PointLightBoost` (1). Matching a scene = copying these four values from
  `M_PaintedGround`; they are not frozen constants, so they *can* drift.
- **Kept from `2DShader`**: `_MainTex` × `_BaseColor` (Hybrid Per Instance — the DOTS
  `BodyPartTint` override still works), the `_IsInteractable` / `_InteractableHighlight`
  branch, alpha clip, double-sided, cast shadows. The stray unused `_Float` property was
  dropped. Only the plain Texture2D variant was built; the array / packed-array variants
  are the same swap if the look lands.

## One ink width in the world (2026-12-11)
Owner goal: every outline reads as one thickness that exists in the world; zooming in only looks closer at it. Captures: `Captures/UnifiedInk_2026-12-11/`.
- **Measured before the change:** unit head sheet ink 1.85 texels = 12.3 mm (0.85 m quad, 128 texels); wheat `outlineWidthMetres` 11 mm; hair sheet ink 0.75 texels = 5 mm (the outlier, not fixed); the 3D ink pass was 1 screen pixel = 7.5 mm at the default 31 m camera at 1080p and half that at 4K.
- **`RobertsCrossEdgeDetection.shader` now sizes its line in metres** (`_InkWidthMetres` 0.012 on the shader default, `RobertsCross.mat` stores no override). Width in pixels comes from the pixel's eye depth and `unity_CameraProjection._m11`, clamped by `_InkThinnestPixels` (0: owner call 2026-12-11, the line keeps its world width at every zoom and fades when thinner than a pixel) and `_InkWidestPixels` (16). 0 metres falls back to `_OutlineThickness` pixels.
- **Shape of the pass:** the line is centred on the edge. A ring of eight taps at `floor(half width)` is solid, the ring one pixel further out carries the fractional rest, so width changes smoothly with zoom. Under 2 px of width the line fills the right-and-up side of the edge first and the other side only past 1 px: the same ink spread over two grey pixels read as a smudge beside the crisp head ink. From 3 px of half width a third ring at half radius fills the hole a wide ring leaves around thin parts. Cost is 14 texture reads at the default zoom (13 before) and up to 38 in close-ups; frame time not measured.
- **No C# changed.** `RobertsCrossRenderFeature` still pushes `_OutlineThickness`; the thresholds mean what they did (normal change across one tap, times root two).
- **Captures after a shader import:** the first `Camera.Render()` came back almost all black once. Render twice and keep the second.
- **Not done:** hair ink needs a per-slot `_OutlineGrow` (the material value moves head and hair together); a shared global so wheat, part sheets and this pass read one number; tree cards on the ink layers get a rectangle of ink round the whole quad because the normal capture overrides their material and skips the alpha clip (older fault, more visible with wider ink).

## Vertex-flattened meshes tried and rejected (2026-11-17)
Experiment: flatten a 3D prop onto a plane in the vertex shader (world Z, camera forward, object Z) so it reads as a 2.5D cut-out at any rotation. Owner verdict: plain 3D looked best; the code was deleted, and the kept cross gravestones (`Models/Props/CrossGravestone.asset`, `Materials/Objects/GravestoneStone.mat` on 3DShader) sit in `TerrainWorld_Sub` east of the caravan. If it is ever revisited:
- `RobertsCrossRenderFeature`'s normal capture uses `overrideMaterial`, which replaces the vertex shader, so it outlines the UNFLATTENED mesh. The fix that worked: give flattened renderers an exclusive rendering-layer bit, filter it out of the override list, and draw a second list of the shader's own normals pass. `SilhouetteOutlineFeature` draws the object's own passes, so it needs nothing.
- Rendering-layer filtering matches on ANY shared bit (so the exclusive bit must be the ONLY bit), and shadow casters are filtered by the light's rendering layers (so the sun needs that bit too).
- Camera-forward flattening is invisible at FOV 15 (only depth and shadows change) and shows shadow acne. Object-Z flattening goes edge-on at 90°.

## Weather seam and grass cards (2026-12)
Files live in `Assets/Shaders/Terrain/Include/` (weather, clouds, tones) and `Assets/Shaders/Terrain/PaintedGrass.shader`. Run history: `Vault/Specs/GrassWeather_Run_Ledger.md`.
- **`StitchWeather.hlsl`** holds the weather globals `_StitchWind` (xy direction, z strength, w gustiness), `_StitchWindNoise` (x metres per cell, y scroll speed, z stepped frames per second), `_StitchTrampleWindow` (xy origin, z size, w enabled) and the `_StitchTrampleField` texture. Its functions are `StitchSteppedTime`, `StitchWindDirection`, `StitchWindAt(worldXZ, steppedTime)` and `StitchTrampleAt(worldXZ)`, which samples the field at mip 0.
- **`StitchClouds.hlsl` is split out of `PaintedGroundCore.hlsl`** so a file can take the cloud shadow without the whole core. It carries `_TerrainCloudDapple/Wind/Height` and `StitchCloudSunMultiplier` / `StitchCloudAmbientMultiplier`. The core cannot be included everywhere: `PaintedStrategic` would get three of its globals redefined, and the Cel includes feed the Shader Graph include chain, where pulling the core in was tried and reverted. Result: clouds do not yet fall on units (ledger P1/W3, carried to C8; may be fixed since, not verified).
- **`StitchGrassTones.hlsl`**: `StitchGrassToneAt(worldXZ, plantKind)` picks dark, base or light from `StitchGrassPatchValue`, with per-kind arrays `_StitchGrassTone{Dark,Base,Light,Patch}[2]`. The grass card fragment and the ground tone overlay (`PaintedGround.shader`) must both call this one function, or the card and the ground under it drift apart in colour.
- **Card vertex layout** (`Attributes`): `corner` in TEXCOORD0, `cardData` float4 in TEXCOORD1, vertex colour. What each cardData channel means: not verified.
- **Lighting is per card, in the fragment stage.** `Varyings` carries `nointerpolation` slice, flatColour, fogFactor and `rootWS`, so lighting is evaluated once from the card root. Vertex lighting was dropped (`GRASS_LIGHT_IN_VERTEX` 1 to 0) because `_SHADOWS_SOFT` is a fragment-only variant: the vertex stage got one hard shadow tap and the cards did not take the ground's soft shadow.
- **Render rules.** `Queue = AlphaTest+51`. The shader has one pass (UniversalForward) and deliberately no ShadowCaster or depth pass: the ink outline features read depth, and grass must not draw outlines. Do not add one.
- **Tone colours are pushed with `.linear`.** The project is Linear and `SetGlobalVectorArray` does no conversion; pushing raw sRGB gave the "twice as bright, washed out" fault.
- **`_SplatMap` holds signed distances, not coverage** (0.5 = border). Reading it as coverage broke the tone overlay once; grass lives in `.r`, not `.g`. Threshold the distance.
- **Roads** are drawn from their own `Tile_x_z_RoadSdf.png` (`_RoadSdfMap`) and are left out of the ground SDF.
- **Trample field**: channel A is the slow decay, channel B the fast one (ledger P4 numbers). The visual press is hold-then-spring: `smoothstep(0, _PressKnee, stored)`, so a stored value above the knee reads fully flat and only springs back below it. Knee per material (wheat 0.3, grass 0.6 per ledger; the shader default is 0.3). Pushed decay seconds = recoverySeconds / (1 - knee).
- **Wet ground (Weather Phase 2, 2026-12-14, branch `spec/wx2`).** `Include/StitchWetness.hlsl` now owns `_StitchWetness` (x wetness01, y ground darkening, z road darkening, w desaturation, all at full wetness) and `StitchWetAlbedo(albedo, roadAmount01)`; `StitchWeather.hlsl` includes it, so the grass and tuft shaders still get it from there, while `Painted/Ground` includes only the wetness file (it must not take the wind and trample globals). `WeatherShaderBridge` pushes yzw from `wetGroundDarkening` 0.25, `wetRoadDarkening` 0.35, `wetDesaturation` 0.15 (tune on the bridge, no code). Applied before lighting: `Painted/Ground` just ahead of `PaintedLightingWallFootMuted_float` with the road's `roadFill` (roads only exist on the `_GROUND_EDGE_TILES` + `_SPLAT_WORLDTEXTURE` path, so `wetRoadAmount` is 0 elsewhere); `Painted/Grass` on the card's `baseColour` in the vertex stage with road 0, so a card and the ground tone under it darken alike; `Painted/EdgeTuft` on its albedo. Not applied: `PaintedStrategic.shader` (far stand-in chunks), `PaintedGround.shadergraph` (a graph, left alone), cliffs, decals, tree cards. Unseen in the Editor when written.
- **Lightning bolt shader** `StitchLightningBolt.shader` (`StitchPunk/LightningBolt`): flat vertex colour, `Queue Transparent+100`, ZWrite Off, Cull Off, Blend Off, no depth, shadow or normals pass (it draws its own ink outline; the outline features must not see it). `LightningBoltRenderer` makes its material at runtime with `Shader.Find`, so a player build needs the shader in Always Included Shaders or referenced by a material. Vertex colours are converted with `.linear` before upload (same rule as the tone colours). Mesh order is all outline strips, then all core strips, so cores draw over every outline without depth.

## SDF unit sheets — spike result (2026-12-05)

Question: can the packed unit mask sheets (`Textures/Units/Arrays/`) be stored as low-res per-channel signed distance fields? Answer: yes at half resolution. Not built into the game yet; nothing in production references the spike files.

- **Convention is unchanged.** Every channel of the existing packed sheet becomes its own SDF (0.5 = edge, 4 texels of spread). The shader sharpens each channel with `saturate((value - 0.5) / fwidth(value) + 0.5)` and then runs the same composite as `PackedChannelRecolor`. The black outline is still "inside alpha, outside every zone", so it needs no channel of its own.
- **Half resolution is safe, quarter is not.** Measured in the Editor (`Captures/SdfSpike_2026-12-05/`): 128 px SDF of the 256 px head and hair sheets matches the vector at 3x zoom, where the shipped sheet is visibly pixelated. At 64 px, interior ink lines thinner than one texel (skull teeth, mushroom gills, hair strand slits) break up. Rule: an ink line must be at least one SDF texel wide.
- **Compression decides the memory win.** Head array: 22.4 MB now (RGBA32) → 5.6 MB at SDF 128 RGBA32 → 1.4 MB at SDF 128 BC7. BC7 shows a faint wobble at 3x zoom; DXT5 is visibly lumpy, never use it for an SDF. The Switch override on `HeadArray` is ASTC 4x4, which is already 5.6 MB, so on Switch the saving exists only if the SDF is ASTC-compressed too — untested, BC7 is the proxy.
- **Needs Bilinear + mips** (the shipped arrays are Point). Texture arrays do not bleed between slices, so no cell padding is needed beyond the art's own margin.
- **Edge shift gives a free outline-width control**: raise the zone thresholds and lower the alpha threshold by the same amount (`_EdgeShift` in the spike shader).
- **Bake input is the artist's existing PNG export**: `python Tools/sdf_spike/sdf_bake.py <sheet.png> <grid> <cell> <out.png>` supersamples 4x, thresholds, runs an exact distance transform per cell per channel. A larger export gives a cleaner field (nose from the 64 px sheet scored 0.47 error, from the SVG 0.10).
- Spike files `Shaders/Spikes/SdfPackedSpike.shader` and `Tools/sdf_spike/` were deleted 2026-12-12 (the Texture Packer's Distance field option replaced them); `Textures/Units/Sdf/` remains.

### SDF unit sheets — lit comparison scene and full-colour parts (2026-12-05, branch `spec/sdf-unit-sheets`)

- `Scenes/SdfCompare.unity` shows now-vs-SDF pairs for nose, head, hair, eyes and mouths under the real unit graphs. SDF variants: `2DArraySdfShader`, `2DPackedArraySdfShader`, `2DViewSwitchingPackedArraySdfShader`, each the production graph plus one `SDF Channel Sharpen` node after the sample, and an `Outline Grow` slider.
- **Eyes and mouths are full-colour art, so channel-per-colour does not apply.** `Tools/sdf_spike/sdf_bake_color.py` splits each cell into ink plus up to SEVEN flat colours. Each colour gets a 3-bit code (ink = 0); R, G, B each store the SDF of one bit, A the silhouette, and the colours sit in an 8 x N palette texture (column = code) read with `Load` by `SDF Palette Recolor` (`2DArraySdfPaletteShader`). The bake picks codes per cell so touching colours differ in as few bits as possible; where an edge flips several bits the node pairs them by which way they rise (`ddx`/`ddy`) and blends straight between the two real colours, so no third colour shows on the edge. Same texture size as the earlier three-colour nested-zone version it replaced.
- **Anti-aliased source pixels must not be classified by nearest colour alone.** A grey pixel on a white-to-black edge is closest to tongue pink and baked a pink hairline along the lip. `label_pixels` only lets an edge pixel take a colour that exists as flat fill within 2 px.
- **Never BC7 a sheet that uses all four channels with fine detail.** The mouth sheet came out lumpy under BC7 and clean as RGBA32; head and hair (two or three smooth channels) survive BC7. So eyes and mouths cost about 1.4 MB a sheet uncompressed against 0.35 MB today: a quality upgrade, not a saving.
- **`Raw/MouthArray.svg` is a broken export**: 44 of its 95 `clip-path` references point at clip shapes the file never defines (every odd id), so a rasteriser draws teeth and tongues unclipped. Giving each missing `clipN` the shape of `clipN-1` reproduces the shipped `MouthArray.png` (`Tools/sdf_spike/MouthArray_clip_patched.svg`). Eye slices 50 and 51 also differ between SVG and shipped sheet (white against grey fill).
- The ink test is `max channel < 0.04`, so the near-black lip and iris shade (#141313, #121111) is kept as its own colour zone instead of merging into the outline.
- **Whole heads** (`SDF Compare - whole heads` in `SdfCompare.unity`): six `BodyParts/MaleHead.prefab` copies per side with every part swapped to its SDF graph (ear, eyebrow, facial hair, nose on `2DArraySdfShader`; eyes and mouths on the palette graph; head and hair on the packed graphs). Layering, tint and clipping match the shipped look; captures in `Captures/SdfSpike_2026-12-05/scene_whole_heads`. Ear, eyebrow and facial hair SVGs match their shipped sheets.

### SDF unit sheets — built for head and hair (2026-12-06, branch `spec/sdf-unit-sheets`)

Spec and checklist: `Verification/SdfUnitSheets_System.md`, `verify-sdf-unit-sheets.md`.

- **The bake is the Texture Packer tab's `Distance field` option** (toolkit 0.69.0, `SignedDistanceFieldMath`). It is a port of `Tools/sdf_spike/sdf_bake.py` and bakes the head and hair sources byte-identical to it. `HeadSdfRecipe` and `HairSdfRecipe` (1024 output, 8 x 8 cells, 2x source) write `Textures/Units/Sdf/HeadSdfArray.png` and `HairSdfArray.png`.
- **The spread is one number in two places:** `SignedDistanceFieldMath.SpreadInOutputTexels` and `bakedSpreadTexels` in `SdfChannelSharpen.hlsl`. Change both or the outline width drifts.
- **The tab stamps Bilinear, mips, Clamp, linear and high-quality compression on a first bake, but not the texture shape.** A flipbook sheet still needs `Texture Shape = 2D Array` and its columns and rows set once by hand (or by copying a sibling's `.meta`); the material slot reads black until then.
- **`HeadSdf.mat` and `MaleHairSdf.mat`** are `Head.mat` and `MaleHair.mat` on `2DPackedArraySdfShader` and `2DViewSwitchingPackedArraySdfShader` with `_OutlineGrow` 0. Both `MaleHead` prefabs (`Prefabs/Units/BodyParts/`, `Prefabs/Units/Visuals/`) hold them. The old materials, sheets and recipes are still in the repo (SDF-D3).
- **Nothing in the running game draws these prefabs.** Measured in play (GrassSandbox, 2026-12-06): the live citizens come from `Prefabs/Units/MaleCitizen.prefab` and draw `Materials/UnitsLegacy/BaseHead.mat` and `Hair.mat` on `2DPaintedShader` with no texture. The only user of the `MaleHead` prefabs is the unreferenced `Prefabs/MaleHead Variant.prefab`. So the swap is ready but not visible in play until the citizen visual is wired back to the `MaleHead` parts. Do not hunt for a shader bug when a unit looks unchanged.
- **Measured (Editor, `Profiler.GetRuntimeMemorySizeLong`):** `HeadArray` 44.7 MB to `HeadSdfArray` 2.8 MB while it was BC7 (now uncompressed, about four times that); `HairArray` (DXT5) 11.2 MB to `HairSdfArray` 1.4 MB. Editor figures count a CPU copy; the ratio is what carries over.
- **BC7 moves SDF edges on a packed sheet.** Measured 2026-12-06 by decoding Unity's own import: up to 2 source px on the blood channel and a notch where blood meets the outline, because three channels change inside one 4 x 4 block. `HeadSdfArray` is therefore uncompressed (about 5.6 MB on the GPU). `HairSdfArray` is still BC7. Suspect compression before the bake when an SDF shape looks wrong.
- **The bake fits the field to bilinear read-back** (`FitFieldToBilinearReconstruction`, mirrored in `sdf_bake.py`): corners land within about 0.5 source px at half resolution. A plain texel-centre sample rounds them by about 0.7 px.
- **A just-instantiated unit material draws cyan for a few seconds in the Editor** while its shader variant compiles. A capture or a frame-time sample taken then is not a result.

## Terrain shaders after the Terrain Workbench run (2026-12-05)
- **`Painted/Ground`** samples ONE `_GroundLayers` texture array (dirt, grass, forest, stone, special 1; `TEXTURE2D_ARRAY` + `SAMPLE_TEXTURE2D_ARRAY`) instead of five textures. Per-layer colour is `_LayerTint0..4`. The ground tint by plant reads `_GroundLayerPlantIds` (dirt, grass, forest, stone; -1 = none) and `_GroundLayerPlantIdSpecial` (x). All of these sit inside `CBUFFER_START(UnityPerMaterial)`; `TerrainPalette.ApplyToMaterial` writes them. The array is baked per palette (`TerrainPaletteGroundArray`), DXT1, no alpha.
- **`Painted/CliffFace`** samples `_RockReliefPacked` (R normal x, G normal y as n * 0.5 + 0.5, B cavity, A top wrap; linear) in place of three relief maps. Source is `BakeSet_RockRelief`.
- **`Painted/Grass`** reads per-plant tables of length `STITCH_PLANT_CAPACITY` (16) indexed by plant id: `_StitchPlantSize`, `_StitchPlantPress`, `_StitchPlantPressLie`, `_StitchPlantAtlas` (plus tone tables), pushed as globals by `GrassCarpetRenderer`. Size at distance comes from `Include/StitchPlantScale.hlsl` (C# mirror `GroundPlantScale`); keep the two in step.
- **Rule: globals outside the CBUFFER, per-material properties inside it.** A global (`SetGlobal*`, written by a bridge or renderer) is declared outside `UnityPerMaterial`. A property declared in `Properties` must be inside it. A material property left outside the CBUFFER draws pink under Entities Graphics with no shader error. Check with `ShaderUtil.GetShaderMessages` and a capture, not the console.

### Plant outline in `Painted/Grass` (2026-12-06)

Spec and checklist: `Verification/PlantOutline_System.md`, `verify-plant-outline.md`.

- **Keyword `_STITCH_PLANT_OUTLINE`** is set by `GrassCarpetRenderer` when the plant set holds `builtDistanceAtlas` (`_CardShapesSdf`, R8, bilinear, same slices as `_CardShapes`). A plant draws an outline only when `_StitchPlantPressLie[plant].w` (width in atlas texels, capped at 3.5) is above 0; every other plant takes the old `clip(texel.a - _Cutoff)` from the colour atlas.
- **The field's small mips thin the card.** A thin stalk's field never rises far above 0.5 while the outside saturates at 0, so a mip average sits below the edge and the card is clipped away. At full zoom-out an un-faded outline cost wheat 16% of its gold. `_PlantOutlineFadeBelowPixels` (0.4) fades the outline as the line gets thin and hands the card back to the colour atlas at half that width. Do not read a distance field for coverage when it is minified more than about four texels a pixel.
- **Two samples in a branch on a per-card value need explicit gradients** (`SAMPLE_TEXTURE2D_ARRAY_GRAD` with `ddx`/`ddy` taken before the branch) and `UNITY_BRANCH`, or the compiler flattens it and every pixel pays both.
- **A keyword switched on a live material compiles its variant in the background in the Editor, and the mesh is not drawn until it lands.** An A/B capture taken in the same frame as the switch compares against a frame with no grass at all. Set `ShaderUtil.allowAsyncCompilation = false` for the comparison, and confirm two "off" renders are identical before trusting a difference.
- **Cost:** about 8% of a GPU-bound, wheat-filled 4K frame on an RTX 4060 laptop, most of it the outline path itself and not the wider cards. Editor frame times cannot resolve it; render the view back to back at 4K with a one-pixel `ReadPixels` to sync.

## One-draw part objects — `Units/PartSheet.shader` (2026-12-07, replaces `Units/MergedHead.shader`)

Hand-written, DOTS-instanced. Spec and build log: `Specs/UnitPartSheets_System.md`. A part object (the
citizen head) is one mesh of unit quads with no positions; `UV1.x` on each quad is its slot. The vertex shader
places each quad from a table texture, so a facing change is one per-instance number.

- **The table is a texture, not a material array** (`_SlotLayoutTable`, RGBAFloat, point, 16 wide, a sub-asset of
  the `PartSheetSet`). Probe: `Material.SetVectorArray` values are not written to the material file, so an array
  would need a runtime push on every load. The shader reads the table with `Load`. Row meanings are listed in the
  shader's include block and mirrored by `PartSheetLayoutTable` in `Data/Units/PartSheetSet.cs`; change both.
- **Slice rule in two places:** `PlacePartQuad` in the shader and `PartSheetSet.SliceFor` in C#
  (variant x layers per variant + frame x drawings per variant + drawing).
- **Flip and mirror never negate a size.** The centre is mirrored and U is flipped; the corner offset keeps its
  sign, so the winding survives `Cull Back`. A negative width in the table means flipped. There is no hide (owner call 2026-12-07): a quad is hidden by
  posing it behind another. A negative variant still draws nothing (empty slot).
- **The mesh bounds are set by the builder** to cover every view and its mirror, because the vertices sit at the
  origin until the shader places them. A new view posed outside the old bounds needs a rebuild or the part is culled.
- Sheets bind as `_Sheet0` to `_Sheet7`, each with its own sampler (the SDF sheets are bilinear, the colour sheets
  point). Kinds: Colour, SdfRecolor (head: tint x R, second and third layers on G and B), SdfSwitch (hair). The SDF
  maths is still a copy of `Nodes/Sprite/SdfChannelSharpen.hlsl`, `PackedChannelRecolor.hlsl` and
  `PackedChannelSwitch.hlsl`; the spread constant (4 texels) must match.
- Per instance: `_SlotVariantsA..D`, `_SlotFramesA..D`, `_PartView` (x view, y mirror sign), the tints. Nothing
  writes them yet (Phase 1); the material's values draw today's head. `_BaseColor` is still the skin tint, so
  `BodyPartTint` drives it.
- A pose carries a turn about the quad's centre (table row 3, third channel, radians). A mirrored facing negates
  it. The mesh bounds use half the diagonal so any turn stays inside them.
- Assets come from `PartSheetBuilder` (Stitch Punk/Content/Build Male Head Part Sheet). Never hand-edit the
  built mesh, material or table.
- The shader reports one warning, "floating point division by zero" (line 44, D3D). It draws correctly; not chased.

## Region colours in `2DPaintedShader` (2026-12-09, toolkit A117)

- The graph has three more hybrid-instanced colours, `_RegionColorB/C/D`, a UV3 node and the toolkit's Region Colour node between `_BaseColor` and its multiply. Region comes from `UV3.x` (0 = `_BaseColor`). Meshes with no UV3 draw as before.
- A new character needs no new shader: give its merge group colour regions and use a material on a graph that has the node.
- **Same day, replaced:** the node is now Region Layers (`ToolkitRegionLayers.hlsl`): texture sample in, colour and alpha out, properties `_RegionTintsA..D` (Vector4, hybrid instanced, single precision, default `16777215 x3, 0` = texture colours, so every other material on the graph draws as before). The Multiply by `_BaseColor` after the sample is gone; the node applies it as the overall tint.

## Cached sun shadow rings — `Terrain/Include/StitchCachedShadow.hlsl` (2026-12-09)
- Still casters (trees, buildings, ground, walls) are drawn once into up to four depth textures looking down the sun, by `CachedSunShadowCache`; the URP cascades keep only the movers. Spec: `Specs/CachedShadows_System.md` section 12.
- A lit shader takes `min(mainLight.shadowAttenuation, StitchCachedSunShadowAmount(positionWS))` **before** the cel bands. `PaintedLightingCore` does it for everything on the painted model; `PaintedCard.shader` and `PaintedDecal.shader` do it by hand. A new lit shader that skips this shows no tree, building or hill shadows.
- Globals (outside the CBUFFER): `_StitchCachedShadowRing0..3`, `_StitchCachedShadowWorldToRing[4]`, `_StitchCachedShadowRingsDrawn`, `_StitchCachedShadowParams` (ring count, edge fade, strength, tint on). Ring count 0 means the function returns 1 and costs one branch.
- Four textures, not an array: a compare sample of an array fails in the sprite Shader Graph (`Gotchas.md`).
- See the rings on screen: `CachedSunShadowCache.ShowRingTint = true` through `execute_code` in play.
## Dollhouse fade (2026-12-11)
Spec: `Verification/DollhouseView_System.md`. Captures: `Captures/DollhouseView/`.
- **`Terrain/Include/StitchDollhouse.hlsl`**: globals `_DollhouseViewerPosition`, `_DollhousePlayerPosition`, `_DollhouseRadius` (0 = off), `_DollhouseGrassShown01`, published by `GrassCarpetRenderer`; `StitchDollhouseInsideCorridor` (XZ distance to the viewer-to-player line: a card root is on the ground and the camera is 2 m up), `StitchDollhouseDitherAlpha` / `DitherClip` (4x4 Bayer screen door).
- **Cards:** `PaintedGrass.shader` and all four passes of `PaintedTreeCard.shader` clip per card root, so a card leaves whole.
- **Prop graphs:** `3DShader` and `2DPaintedShader` have `_DollhouseFade` (default 1) into the node `Nodes/Utility/DollhouseDitherAlpha.hlsl` into Alpha, alpha clip on, threshold 0.0001. Other prop graphs do not fade yet; stock URP Lit cannot.
- **Hybrid Per Instance is `hlslDeclarationOverride: 3`** with `m_GeneratePropertyBlock: true`. 2 is UnityPerMaterial: the property compiles, the entity component exists, and nothing reaches the shader. `InteractableHighlight` in `3DShader` is stored as 2, so do not copy it for a per-instance property.
- **A material's stored `_AlphaClip` beats the graph's setting.** Turning alpha clip on in a graph did nothing for materials saved with it off; set `_AlphaClip` 1, `_ALPHATEST_ON`, queue 2450 on the material.
- **Ink:** `ViewSpaceNormalsCapture.shader` declares `_DollhouseFade` as a DOTS instanced property and clips the object while it is below 1, so a fading piece has no outline.
- **A shader reimport during play re-streams the subscenes** (about a minute in `_BigWorld`); the Editor answers nothing until it is done.
