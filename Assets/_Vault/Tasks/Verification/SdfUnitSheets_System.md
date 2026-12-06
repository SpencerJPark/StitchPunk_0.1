# SDF Unit Sheets — build spec

Status: 🔍 Phases 1 to 4 built 2026-12-06 on branch `spec/sdf-unit-sheets` (not merged). Package part is toolkit amendment **A114**, 0.69.0. Checklist and measurements: [verify-sdf-unit-sheets.md](verify-sdf-unit-sheets.md).

**Read this first: the swap does not show in play yet.** The spec assumed the game's units draw `Head.mat` and `MaleHair.mat`. They do not. The only holders are the two `MaleHead` prefabs, and nothing in the game spawns those: the live citizens (`Prefabs/Units/MaleCitizen.prefab`) draw untextured `Materials/UnitsLegacy/BaseHead.mat` and `Hair.mat`. Both prefabs are swapped as the spec says, and the comparison captures were taken on a crowd of the `MaleHead` prefab placed in a running scene. Wiring the citizen visual back to the `MaleHead` parts is a separate job and an owner call (verify file, question 1).

What differs from the text below: the recipe to node sync is in `TexturePackerGraphView.cs` (the panel only resets the values); `Game.unity` has no world content and `CampLoop.unity` was removed, so play captures used `GrassSandbox.unity`; the frame-time check could not resolve 0.2 ms in the Editor (verify file has the numbers).

## Context

Unit head parts are flat vector art with black outlines, shipped as flipbook sheets imported as texture arrays (`Assets/Textures/Units/Arrays/`). The spike (Shaders.md, "SDF unit sheets") proved that storing each channel as a signed distance field at half resolution looks sharper at every zoom and cuts memory: `HeadArray` 22.4 MB → 1.4 MB (BC7) on PC. The owner looked at it in `Assets/Scenes/SdfCompare.unity` and approved the direction.

What exists on this branch and is reused, not rebuilt:

| Piece | Path |
|---|---|
| Sharpen node (`SDF Channel Sharpen`, baked spread 4 texels, `Outline Grow` input) | `Assets/Shaders/Nodes/Sprite/SdfChannelSharpen.hlsl` |
| Colour-code node (`SDF Palette Recolor`, 7 colours + ink) | `Assets/Shaders/Nodes/Sprite/SdfPaletteRecolor.hlsl` |
| Graphs: production graph + sharpen node + `_OutlineGrow` | `Assets/Shaders/Graphs/2DArraySdfShader`, `2DPackedArraySdfShader`, `2DViewSwitchingPackedArraySdfShader`, `2DArraySdfPaletteShader` |
| Reference bake (Python, the behaviour to port) | `Tools/sdf_spike/sdf_bake.py`, `sdf_bake_color.py` |
| Comparison scene and captures | `Assets/Scenes/SdfCompare.unity`, `Tasks/Captures/SdfSpike_2026-12-05/` |

Owner calls (2026-12-05, do not re-ask):

- **SDF-D1** First build is head and hair only. Other parts are Pass 2.
- **SDF-D2** The bake lives in the Texture Packer tab, not a separate tool.
- **SDF-D3** Current sheets and materials stay in the repo beside the SDF ones until the owner has played with it. Deleting them is a later, separate step on his word.
- **SDF-D4** No live vector rendering. SDF is the route.

Settled by the spike (do not re-derive):

- 0.5 = edge, spread = 4 output texels, 8 bits per channel. Each channel is its own field. The black outline is still "inside alpha, outside every colour channel".
- Half resolution is safe (128 px cells for 256 px art). Quarter resolution breaks ink lines thinner than one texel.
- The field must be computed **per flipbook cell**, or distances bleed across cell borders.
- Import: linear, Bilinear, mips on. BC7 is fine for head and hair. DXT5 is never acceptable. Sheets that use all four channels with fine detail (eyes, mouths) must stay uncompressed.
- Bake method: upsample the anti-aliased source 4x (bicubic), threshold at 0.5, exact Euclidean distance inside and outside, sample the true distance at each output texel centre. Box-filtering the field is wrong.

## Skills Needed

`shader-edit` (any graph or node change), `dots-test` (EditMode fixture). No `dots-system-*` skill: no game systems change. Editor UI work follows `Docs/AnimationToolkit/EditorStyleGuide.md`.

## Data model

Package, `Packages/com.dotsanimationtoolkit/Editor/TexturePacker/`:

`PackRequest` (struct in `PackRequest.cs`) gains:

```csharp
public bool outputAsSignedDistanceField;
public Vector2Int flipbookCellCount;      // columns, rows; (1,1) = whole image is one cell
public int sourcePixelsPerOutputPixel;    // 1, 2 or 4: how much larger the composed masks are than the output
```

`TexturePackRecipeAsset` gains the same three serialized fields (same names), defaults `false`, `(1,1)`, `2`, and copies them in `ToPackRequest()`. Old recipe assets load with the defaults and bake exactly as before.

Constant: `SignedDistanceFieldMath.SpreadInOutputTexels = 4f`. It must equal `bakedSpreadTexels` in `SdfChannelSharpen.hlsl`; a comment on each names the other.

## Code

New file `SignedDistanceFieldMath.cs` (static, pure, no Unity objects beyond `Color32`):

- `static byte[] BuildDistanceFieldChannel(byte[] sourceMask, int sourceWidth, int sourceHeight, Vector2Int flipbookCellCount, int sourcePixelsPerOutputPixel)` — returns the output-resolution channel. Per cell: upsample 4x bicubic, threshold at 127.5, exact distance transform (two-pass Felzenszwalb parabola envelope, squared distances in `float[]`), signed distance in output texels, sample at output texel centres, encode `0.5 + distance / (2 * SpreadInOutputTexels)`.
- An empty cell bakes to 0, a full cell to 255 (no divide by an infinite distance).
- Rows are bottom-up as `PackSourcePixels` stores them; cell (0,0) is whatever `ComposePixels` puts first. Do not flip.

`TexturePackBaker.Bake`:

- When `outputAsSignedDistanceField` is true, compose at `resolution * sourcePixelsPerOutputPixel` with the existing `TexturePackMath.ComposePixels`, run `BuildDistanceFieldChannel` on every channel that is wired, and write the output at `resolution`. Unwired channels keep their default value.
- First-time import settings for an SDF output: `sRGBTexture = false`, `mipmapEnabled = true`, `filterMode = Bilinear`, `wrapMode = Clamp`, `textureCompression = CompressedHQ` (BC7 on Standalone). The existing rule stands: settings are only stamped when the asset is new.
- `BakePreview` shows the sharpened result (threshold the field at 0.5), not the raw grey field, so the preview still reads as the art.

`PackOutputNodeView` gains one group under the size row (R07 control rows, R08 label column):

- Toggle `Distance field` (filled when on, R17).
- When on: `Cells` (two integer fields, columns x rows) and `Source scale` (dropdown 1x / 2x / 4x).
- When on, the node footer shows the output cell size in pixels and a warning line when a cell is under 32 px or the size does not divide evenly by the cell count (R14: status in the footer).

`TexturePackerPanel` copies the three values between the node and the recipe exactly as it does for resolution, and marks the recipe unsaved on change.

## File manifest

| File | Change |
|---|---|
| `…/TexturePacker/SignedDistanceFieldMath.cs` | new |
| `…/TexturePacker/PackRequest.cs` | three fields |
| `…/TexturePacker/TexturePackRecipeAsset.cs` | three fields + `ToPackRequest` |
| `…/TexturePacker/TexturePackBaker.cs` | SDF branch, import settings, preview |
| `…/TexturePacker/PackOutputNodeView.cs` | distance-field group |
| `…/TexturePacker/TexturePackerPanel.cs` | recipe ↔ node sync |
| `…/Tests/EditMode/SignedDistanceFieldMathTests.cs` | new |
| `Packages/com.dotsanimationtoolkit/package.json`, `CHANGELOG.md` | 0.69.0 |
| `Assets/ScriptableObjects/TexturePackerRecipes/HeadSdfRecipe.asset`, `HairSdfRecipe.asset` | new |
| `Assets/Textures/Units/Sdf/HeadSdfArray.png`, `HairSdfArray.png` | baked by the tab |
| `Assets/Materials/Units/HeadSdf.mat`, `MaleHairSdf.mat` | new, copies of `Head.mat` / `MaleHair.mat` on the SDF graphs |
| `Assets/Prefabs/Units/BodyParts/MaleHead.prefab` (+ any other holder found in Phase 3) | material reference swap |
| `Assets/_Vault/Memories/Code/Shaders.md`, `AnimationToolkit.md` | notes |

## Build phases

Tiers: Sonnet `worker` for edits, `verifier` for checks, no subagent touches Unity MCP. Each task names at most two files. Every worker runs `python Tools/devloop/devloop.py gate com.dotsanimationtoolkit` before reporting.

**Phase 1 — bake math (package, no UI)**

- T1 [parallel-safe] `SignedDistanceFieldMath.cs` + `SignedDistanceFieldMathTests.cs`. Fixtures, each must fail when the fix is reverted:
  - a filled disc of radius 20 source px in a 64 px cell: the centre texel encodes full inside, a texel on the rim encodes 128 ± 2;
  - two cells, left full and right empty: the right cell is all 0 (no bleed across the cell border);
  - output of an all-empty and an all-full mask is 0 and 255.
- T2 [parallel-safe] `PackRequest.cs` + `TexturePackRecipeAsset.cs` fields.
- T3 (after T1, T2) `TexturePackBaker.cs` SDF branch, import settings, preview.
- Gate once after the wave. Acceptance: baking `HeadArray` sources with the new path differs from `Tools/sdf_spike/sdf_bake.py` output by at most 2/255 mean per channel (orchestrator runs both and diffs).

**Phase 2 — Texture Packer UI** (Editor UI hard rule applies)

- T4 `PackOutputNodeView.cs` distance-field group. T5 `TexturePackerPanel.cs` sync.
- Brief names `EditorStyleGuide.md` and audits R01, R04, R07, R08, R14, R17.
- Before and after captures of the Texture Packer tab with the toggle off and on (recipe from `Memories/Code/AnimationToolkit.md`, "A session CAN see the editor UI"; repaint about 20 times before `GrabPixels`). The orchestrator judges the captures. No capture, not done.

**Phase 3 — head and hair in the game**

- Ground first: list every asset that references `Head.mat` and `MaleHair.mat` (`grep -rl "guid: <guid>" Assets --include=*.prefab --include=*.asset --include=*.unity`) and check whether `MaleCitizenContentAuthoring` or the toolkit actor assigns part materials by code. Swap every holder found, not only the prefab named above.
- Make `HeadSdfRecipe` and `HairSdfRecipe` from the existing head and hair sources at output 1024 x 1024, cells 8 x 8, source scale 2x, and bake them in the tab.
- Create the two materials (same colours and slice as the originals, `_OutlineGrow` 0) and swap the references. The old materials, sheets and recipes stay (SDF-D3).
- Rebake the subscene or enter play once; a stale bake shows as `RenderMeshArray … out of bounds`, which is not a shader bug.

**Phase 4 — verification and retirement**

- Capture three units in `Assets/Scenes/Game.unity` at gameplay distance and at close zoom, old against new.
- Record texture memory for the four arrays (`Profiler.GetRuntimeMemorySizeLong`) in the verify file.
- Record frame time with a crowd on screen before and after the swap (same scene, same camera). A rise over 0.2 ms is a finding to report, not to hide.
- `git mv` this file to `Tasks/Verification/`, write `verify-sdf-unit-sheets.md`, fix the `Plans/README.md` link, update the code notes.

## Pass 2 (not in this build; listed so the first build leaves room)

- Nose, ears, eyebrows, facial hair on `2DArraySdfShader`. Test BC7 on each first; they were only tried uncompressed.
- Colour-sheet mode in the tab for eyes and mouths: port `sdf_bake_color.py` (palette pick, edge-pixel labelling, code assignment), output the sheet plus an 8 x N palette texture (Point, no mips, uncompressed, NPOT none).
- Re-export `Textures/Units/Raw/MouthArray.svg`: 44 of its 95 clip references are undefined. `Tools/sdf_spike/MouthArray_clip_patched.svg` is a workaround, not a source.
- Body parts: not looked at yet.
- Delete the old sheets, materials, `Assets/Shaders/Spikes/SdfPackedSpike.shader`, `Tools/sdf_spike/`, the compare scene and its materials, on the owner's word.

## Verification (what the owner checks)

1. Texture Packer tab: turn `Distance field` on for the head recipe, bake, see the preview still look like the head.
2. `Game.unity`: units look the same from gameplay distance and sharper when the camera is close; blood masks and hair-under-hat still work.
3. `Outline Grow` on `HeadSdf.mat` thickens and thins the outline.

## Decisions closed by the owner (2026-12-06)

- [x] **SDF-Q1 Switch format.** Leave the Switch override off the SDF sheets (uncompressed there, 5.6 MB for the head, the same as today's ASTC sheet). Revisit only when a Switch build exists.
- [x] **SDF-Q2 Outline width per unit.** Not built. `Outline Grow` stays per material.
- [x] **SDF-Q3 Source exports.** Keep exporting at today's size (256 px cells for head and hair). The bake shrinks them; the owner never exports smaller.
