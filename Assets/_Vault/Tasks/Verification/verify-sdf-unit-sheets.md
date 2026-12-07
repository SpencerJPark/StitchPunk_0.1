---
title: Verify SDF Unit Sheets
status: awaiting owner look
created: 2026-12-06
area: Units, Texture Packer
---

## Goal
Confirm the SDF Unit Sheets build (spec: [SdfUnitSheets_System.md](SdfUnitSheets_System.md)) (merged to main 2026-12-06). The head and hair sheets are now half-resolution distance fields baked by the Texture Packer tab, and both
`MaleHead` prefabs hold the SDF materials. Captures: `Tasks/Captures/SdfUnitSheets_2026-12-06/`.

## Read this first
**The swap does not show in play yet.** Nothing in the running game draws `Head.mat`, `MaleHair.mat` or the `MaleHead`
prefabs. Measured in play on 2026-12-06: the live citizens come from `Prefabs/Units/MaleCitizen.prefab` and draw
`Materials/UnitsLegacy/BaseHead.mat` and `Hair.mat` with no texture. The only user of the `MaleHead` prefabs is
`Prefabs/MaleHead Variant.prefab`, which nothing references. The comparison below was therefore made on a crowd of the
`MaleHead` prefab placed in a running scene, not on the game's own units.

## Owner decisions
1. **Wire the citizens back to the `MaleHead` parts?** That is what makes this build visible in the game. It is a
   separate job from this spec (the citizen visual, not the sheets). Until then the SDF sheets are ready but unused.
2. **Merge the branch?** It is safe either way: the old sheets, materials and recipes are untouched (SDF-D3), and old
   recipes bake exactly as before.

## What was measured

| Check | Result |
|---|---|
| C# bake against `Tools/sdf_spike/sdf_bake.py` (acceptance: 2/255 mean per channel) | 0/255 on every channel, head and hair, both offline and baked through the tab |
| EditMode fixtures (`SignedDistanceFieldMathTests`, `TexturePackMathTests`, `PackagingConformanceTests`) | 18 of 18 pass |
| Texture memory, head | `HeadArray` 44.7 MB (RGBA32, 256 px cells) to `HeadSdfArray` 2.8 MB as BC7 when measured. It is now uncompressed (see Blood mask shape): expect about 11 MB by the same Editor measure, not re-measured |
| Texture memory, hair | `HairArray` 11.2 MB (DXT5, 256 px cells) to `HairSdfArray` 1.4 MB (BC7, 128 px cells) |
| Bake time in the tab | about 12 s a sheet (head), synchronous |

Memory is `Profiler.GetRuntimeMemorySizeLong` in the Editor, which counts a CPU copy as well. The ratio (16x and 8x) is
what carries to a build, not the absolute numbers.

**Frame time: not resolved to 0.2 ms.** 240 `MaleHead` prefabs (480 head and hair renderers) filling the screen in
`GrassSandbox.unity` play, same camera, materials swapped at runtime, about 400 frames a window, GPU frame time median:

| Window | Old | SDF |
|---|---|---|
| Pair 1 | 19.67 ms | 19.78 ms |
| Pair 2 | 20.07 ms | 20.71 ms |

The two old windows differ from each other by 0.40 ms, so the Editor's own drift is as large as the difference being
looked for. The SDF windows are 0.11 and 0.64 ms higher. A rise over 0.2 ms cannot be ruled out from this, and it cannot
be confirmed either. It needs a player build with a real crowd once the citizens draw these parts. CPU frame time showed
no difference (32 to 34 ms medians in every window).

## Blood mask shape (owner note, 2026-12-06)
The owner found the blood mask's shape off on the SDF head. Two causes, measured against the original sheet as edge
distance in source pixels (all 64 slices):

| | Blood | Fill | Silhouette |
|---|---|---|---|
| First build (BC7, plain bake), worst slice | 2.0 px | 11.6 px | 1.7 px |
| Now (uncompressed, corner fit), worst slice | 0.50 px | 0.55 px | 0.40 px |

- **BC7 was the larger cause.** Where the blood edge runs beside the outline, three channels change inside one 4 x 4
  block and BC7 cannot hold them: stepped edges and a notch where blood meets the outline. `HeadSdfArray` is now
  uncompressed. GPU cost: about 5.6 MB instead of 1.4 MB (the old `HeadArray` is about 22 MB).
- **The bake rounded corners.** It now fits the field to the GPU's bilinear read-back (toolkit bake and
  `Tools/sdf_spike/sdf_bake.py`, which still agree to 1/255). Both sheets were re-baked.
- `HairSdfArray` stays BC7. It was re-baked with the corner fit only.
- Picture: `Tasks/Captures/SdfUnitSheets_2026-12-06/blood_original_bc7_uncompressed.png` (original, first build, now).
  It is rendered offline from the sheet data (the BC7 column is decoded from Unity's own import), not an Editor capture.
- [x] Seen in the Editor 2026-12-06 after the merge to main: the bloody-mouth pair in `SdfCompare.unity` (`Tasks/Captures/SdfSpike_2026-12-05/scene/head_bloody_after_mask_fix_2026-12-06.png`, left now, right SDF). The blood shape matches, with slightly softer corners. The distance-field EditMode fixtures pass. The owner has not looked yet.

## Not done as the spec wrote it
- **Captures are from `GrassSandbox.unity`, not `Game.unity`.** `Game.unity` has no world content and `CampLoop.unity`
  was removed. The crowd is the `MaleHead` prefab with a random head and hair slice each, not three game units.
- **Blood masks and hair-under-hat were not checked in play**, because no live unit uses these materials. They were
  checked in the spike's `SdfCompare.unity` on 2026-12-05, on the same graphs.
- **The swapped prefabs were load-checked, not rebaked into a subscene.** No subscene holds them.
- **The Texture Packer captures are of a floating copy of the window.** The docked one was 275 pt tall on the remote display.

## Look (owner)
- [ ] Open `Tasks/Captures/SdfUnitSheets_2026-12-06/play_close_one_head_old_left_sdf_right.png`: the left head has
      stair-stepped outlines, the right one is smooth.
- [ ] `play_crowd_old.png` against `play_crowd_sdf.png` (and the 3x crop): at gameplay distance the crowd looks the
      same, with slightly cleaner outlines on the SDF side.
- [ ] `Assets/Scenes/SdfCompare.unity` still opens and shows the now-vs-SDF pairs.

## Texture Packer tab (owner)
- [ ] DOTS Animator, Texture Packer tab, Recipes, open `HeadSdfRecipe`. The Pack Output node shows Size 1024,
      `Distance field` On, Cells 8 x 8, Source scale 2x, and the footer reads `Cell 128 × 128 px`.
- [ ] The preview still reads as the heads (sharp shapes, not a grey blur).
- [ ] Turn `Distance field` off and on: the Cells and Source scale rows and the footer hide and return.
- [ ] Set Cells to 128 x 128: the footer turns into a warning (`Cell 8 × 8 px is under 32 px`). Set it back, do not save.
- [ ] Press Bake: `Textures/Units/Sdf/HeadSdfArray.png` is rewritten in place (about 12 s) and still looks the same.
- [ ] Open an old recipe (`AltViewRecipe`): `Distance field` is Off and it bakes as before.

## Material (owner)
- [ ] Select `Materials/Units/HeadSdf.mat` and drag `Outline Grow` up and down: the outline thickens and thins.
      Leave it at 0.

## Known gaps
- A flipbook sheet baked for the first time still needs `Texture Shape = 2D Array` and its columns and rows set by hand
  once. The tab stamps filtering, mips and compression, not the shape.
- The Switch override is off on the SDF sheets by decision SDF-Q1.
- Pass 2 (nose, ears, eyebrows, facial hair, the colour sheets for eyes and mouths, deleting the old sheets) is not built.
