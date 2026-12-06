# SDF grass and wheat test (2026-12-06)

Owner question: would distance-field sheets work for the environment, and what does a black outline look like at
several zooms? This was a runtime-only test in `GrassSandbox.unity` play. Nothing was added to the game.

How it was made: the live plant atlas (`GroundPlantSet_Default_Atlas`, 21 slices of 64 x 192) was read out, each slice
baked to a distance field at the same size, and the carpet material's shader swapped for an in-memory copy of
`Painted/Grass` that reads the field (`SdfGrassTest.shader.txt`, kept here for reference only).

Each sheet has four panels: now, distance field, outline with a fixed width in the world (1.2 texels), outline with a
fixed width on screen (1.5 px). Sheets: `sheet_<wheat|meadow>_<close|game|far>.png`. `crop_*_close.png` are 1:1 crops.

What it shows:
- The distance field alone looks the same at gameplay distance and replaces the stair steps with smooth edges up close.
- An outline costs nothing extra: it is the same field read at a second threshold, and its width is a material value.
- Every card gets its own outline, so the tone patches that read as one mass today break into separate leaves.
  Wheat keeps its look; the meadow turns into scales and gets darker from far away.
- A width fixed on screen stays light at every zoom. A width fixed in the world is heavy up close and fills in from far.

Not done: no cost measured, no outline fade with distance, wind and trample not looked at, and the test shader is not
in the project.

## Follow-up the same day: flipped meadow, outline colour
Owner asks: wheat looks really good; the world-fixed outline is the better of the two; for the meadow, swap the rare
standout shape with the normal one, then try a slightly darker green outline instead of black.

- `flipped_meadow_<zoom>_black.png`: the blade tuft is now the common card and the broad leaf the rare bright one, with a
  black world-fixed outline at 0.6, 1.2 and 2.0 texels.
- `flipped_meadow_<zoom>_green.png`: same shapes; no outline, black, and the outline drawn as the card's own colour times
  0.75 and times 0.55.
- The swap was done on runtime copies of the atlas (slices 6/7 and 15/16 exchanged). `GrassCover_Meadow` is unchanged.

## Owner's calls after seeing the captures (2026-12-06)
- **Wheat:** looks really good with the black outline; the width fixed in the world is the better of the two.
- **Meadow grass:** take the art swap (blade tuft common, broad leaf rare). **No outline on grass**, black or green.
- Nothing here is built into the game yet. The swap is two sprite lists on the meadow cover's shape set plus an atlas
  rebuild; the wheat outline needs the distance-field atlas and the outline lines from `SdfGrassTest.shader.txt` in
  `Painted/Grass`, switched on per plant.
