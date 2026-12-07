# Verify: Plant Outline (wheat)

Built 2026-12-06 on main. Spec: [PlantOutline_System.md](PlantOutline_System.md). Captures: `Tasks/Captures/PlantOutline_2026-12-06/`.

## Checked by the session

- [x] Compiles in the Editor; 40 EditMode tests pass (distance field, ground plants, Look tab plant logic, Texture Packer).
- [x] `GroundPlantSet_Default` holds a 21-slice distance atlas; wheat width comes out at 1.2 texels (the capture the owner picked).
- [x] GrassSandbox play, close, gameplay and far zoom, before and after (`wheat_<zoom>_before.png`, `wheat_<zoom>_outline.png`): black even line on wheat, meadow and flowers unchanged, the far field still reads gold. Judged beside `SdfGrassTest_2026-12-06/sheet_wheat_*.png`, bottom-left panel.
- [x] `_BigWorld` full zoom-out (`bigworld_full_zoom_out_off_nofade_fade.png`: off, no fade, fade): with the fade the frame is pixel-identical to no outline; without it the gold fell 16%.

## For the owner in play

- [ ] Walk the camera across wheat in GrassSandbox: the line should not shimmer.
- [ ] Zoom from gameplay out to the far view over wheat: the outline should thin and go without a visible step. If it goes too early or too late, the dial is `_PlantOutlineFadeBelowPixels` on `Painted/Grass` (0.4; larger = goes sooner).
- [ ] Wind and trampling on wheat: pressed wheat keeps its outline. Not looked at by the session.
- [ ] Up close the line is heavy (it is fixed in the world, as chosen). Width is `Outline Width Metres` on the two `GrassCover_Wheat` assets.

## Owner call: frame cost

The spec set a budget of 0.3 ms at 1080p. Measured worst case (wheat filling the screen, RTX 4060 laptop, GPU bound at 3840 x 2160): 48.3 ms without, 52.3 ms with, so 8% of the frame, roughly 1 ms at 1080p by pixel count. That is over the budget. Not measured on a Switch-class GPU or in a player build. Options:

1. Keep it (recommended until a player build says otherwise: the number is a worst case and the far view pays nothing).
2. Switch it off on the Switch tier only (one line in `GrassCarpetRenderer.ApplyMaterialSettings`, keyed on the platform profile).
3. Drop the outline.
