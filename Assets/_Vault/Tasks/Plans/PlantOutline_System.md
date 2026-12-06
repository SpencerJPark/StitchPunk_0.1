# Plant Outline (wheat first)

Status: ✅ spec ready 2026-12-06. No code written. Depends on branch `spec/sdf-unit-sheets` being merged (it holds the distance-field bake).

## Context

The owner saw a play-mode test of distance-field plant cards with outlines on 2026-12-06 (captures, readme and the test shader text: `Tasks/Captures/SdfGrassTest_2026-12-06/`). His calls:

- **Wheat:** "looks really good" with a black outline. The outline width is fixed in the world, not on screen.
- **Meadow grass:** no outline, black or green. It gets a shape swap instead, which is a data change and not part of this spec.

So this spec adds an outline that a plant can switch on, and switches it on for wheat only. Every other plant must draw exactly as it does today.

How the test worked, and what this build keeps: the plant atlas (`GroundPlantSet.builtAtlas`, 21 slices of 64 x 192, alpha only, Point filtered) was baked to a distance field at the same size (0.5 is the edge, 4 texels of spread). The grass shader read that field, clipped a little outside the edge and painted the band between the two thresholds black. One texture sample, no extra geometry.

## Skills Needed

- `shader-edit` before touching `Assets/Shaders/Terrain/PaintedGrass.shader`.
- No `dots-*` skill: this is a shader, one editor builder and one settings field. There is no system, component or request, so the entry-pattern and group-placement questions do not apply.

## Data model

- `GrassCoverSettings` (`Assets/_Scripts/Data/Terrain/GrassCoverSettings.cs`): new `public float outlineWidthMetres = 0f;` under a `[Header("Outline")]`, tooltip "0 = no outline". Metres, not texels, so it survives a change of sprite size. ← DECISION PO-D1 (default below)
- `GroundPlantSet` (`Assets/_Scripts/Data/Terrain/GroundPlantSet.cs`): new `public Texture2DArray builtDistanceAtlas;`, a sub-asset beside `builtAtlas`, same slice layout, RGBA32 with the field in alpha, Bilinear, mips, Clamp, linear. Uncompressed: block compression moves distance-field edges (see `Shaders.md`, "BC7 moves SDF edges").
- Shader table: the outline width rides in `_StitchPlantPressLie[plant].w`, which is unused today. The value pushed is the width in atlas texels (`outlineWidthMetres / cardHeightMetres * sliceHeight * uvScale.y`), capped at 3.5 because the field only holds 4.

## Changes

1. **Atlas build** (`Assets/_Scripts/Editor/Terrain/Grass/GrassCardShapeSetBuilder.cs`, `RebuildAtlas`): after the colour atlas is filled, build the distance atlas from the same slice pixels with `DotsAnimationToolkit.Editor.SignedDistanceFieldMath.BuildDistanceFieldChannel` (alpha channel, one cell per slice, source scale 1). `StitchPunk.Editor` already references `DotsAnimationToolkit.Editor`. Remove the old sub-asset the same way `builtAtlas` is removed. Build it only when at least one cover in the set has `outlineWidthMetres > 0`; otherwise leave `builtDistanceAtlas` null.
2. **Renderer** (`Assets/_Scripts/MonoBehaviours/Terrain/GrassCarpetRenderer.cs`): `ApplyMaterialSettings` sets `_CardShapesSdf` when the set has a distance atlas and enables the material keyword `_STITCH_PLANT_OUTLINE`; the per-plant push writes the width into `pressLie[plant].w`. Add both atlases to the input fingerprint.
3. **Shader** (`PaintedGrass.shader`): a `#pragma multi_compile_local_fragment _ _STITCH_PLANT_OUTLINE` variant. With the keyword on and a plant width above 0, the fragment reads the field, clips at `distance + width` and mixes the lit colour towards the outline colour inside the band, anti-aliased by the screen derivative. With the keyword off, or width 0, the code path is today's `clip(texel.a - _Cutoff)` unchanged. The vertex stage must pass the plant's width to the fragment as a `nointerpolation` value. The working fragment lines are in `Tasks/Captures/SdfGrassTest_2026-12-06/SdfGrassTest.shader.txt`; port them, do not copy the test's global on/off switch.
4. **Wheat** : set `outlineWidthMetres` on `Assets/Terrain/GrassCover/GrassCover_Wheat.asset` and `Assets/Terrain/GrassSandbox/GrassCover_Wheat.asset`, then rebuild `GroundPlantSet_Default`.

## Decisions

- **PO-D1 Outline width for wheat.** Default: 0.011 m, which is the 1.2 texels the owner approved (wheat card 1.75 m tall over 192 texels). ← DECISION, closed by the capture he picked.
- **PO-D2 Outline colour.** Default: near black (0.02), one shared material colour `_PlantOutlineColour`, not per plant. Per-plant colour waits until a second plant wants an outline.
- **PO-D3 Inward or outward.** Default: outward, as tested. The card quad already has spare margin around the wheat sprites; if a sprite touches its slice edge the outline is cut there, and the fix is art padding, not shader work.
- **PO-D4 Far view.** Default: leave the outline on at every distance, as in the far capture the owner saw. If the field looks dirty in a real world, fade the width to 0 over the same distance band the cards already shrink in (`_ShrinkBand`). Decide from a capture, not in advance.

## File manifest

| File | Change |
|---|---|
| `Assets/_Scripts/Data/Terrain/GrassCoverSettings.cs` | `outlineWidthMetres` |
| `Assets/_Scripts/Data/Terrain/GroundPlantSet.cs` | `builtDistanceAtlas` |
| `Assets/_Scripts/Editor/Terrain/Grass/GrassCardShapeSetBuilder.cs` | build the distance atlas |
| `Assets/_Scripts/MonoBehaviours/Terrain/GrassCarpetRenderer.cs` | texture, keyword, table value, fingerprint |
| `Assets/Shaders/Terrain/PaintedGrass.shader` | outline variant |
| `Assets/Terrain/GrassCover/GrassCover_Wheat.asset`, `Assets/Terrain/GrassSandbox/GrassCover_Wheat.asset` | width |
| `Assets/ScriptableObjects/Terrain/GroundPlantSet_Default.asset` | rebuilt, gains the distance atlas |
| `Assets/_Vault/Memories/Code/Terrain.md`, `Shaders.md` | notes |

## Build phases

1. **Data and atlas.** Settings field, plant-set field, builder. Check: rebuild the default set with one wheat width set; the asset holds a second array with the same slice count; with every width at 0 it holds none.
2. **Shader and renderer.** Keyword, table value, fragment branch. Check with the keyword off: a before/after capture of `GrassSandbox` at gameplay distance is pixel-identical.
3. **Wheat on.** Set the width on both wheat covers, rebuild. Captures at close, gameplay and far zoom beside `Tasks/Captures/SdfGrassTest_2026-12-06/sheet_wheat_*.png`, bottom-left panel. Judge against those, not against this text.
4. **Cost.** In `GrassSandbox` play, same camera, wheat filling the screen: GPU frame time with the keyword off and on, alternating, three windows each. Budget: no more than 0.3 ms on PC at 1080p. The test did not measure this; if it fails, drop the mix to a hard step and re-measure before anything else.
5. **Retire** to `Tasks/Verification/` with `verify-plant-outline.md`.

## Verification (what only the Editor or the owner can show)

- Wheat has a black line of even width at close, gameplay and far zoom; it does not shimmer when the camera moves.
- Meadow, flowers and tall grass look exactly as before.
- Wind sway and trampling still work on wheat; pressed wheat keeps its outline.
- The far view still reads as a gold field, not a dark one.

## Open decisions

- [x] PO-D1 width: 0.011 m (owner's capture).
- [x] PO-D2 colour: shared near black.
- [x] PO-D3 outward.
- [ ] PO-D4 far view: decide from the phase 3 far capture.
