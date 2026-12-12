# Terrain Art Contract

This is the one sheet a level designer or artist follows to make terrain art. No AI help is needed. Every texture the terrain
reads has a slot, a size, a channel meaning and a folder. The tools check the file when you drop it and set the import
settings for you.

Related guides: `Vault/Reference/Terrain/TerrainEdgeTileGuide.md` (ground edge tiles), `Vault/Reference/Terrain/MovableCliffsArtSwapGuide.md` (cliff slots).

## 1. Which kind of texture

| The art is | It ships as | Why |
|---|---|---|
| Tiling colour, several chosen between per pixel (ground layers) | texture array, all slices one size | one sampler, mips never bleed between layers, a second palette in one tile costs nothing extra |
| Cut-out cards of a batch drawn together (plants, edge tufts) | texture array, sprites at native pixels in the slice corner | one material for every plant |
| Mixed-size pictures placed one at a time (decals, tree and prop cards) | atlas on a grid with a gutter | sizes differ; a 4 px gutter at full size keeps mips clean |
| Greyscale masks read at the same spot (relief cavity, top wrap, tone, ink, lip, foot) | packed texture, one mask per channel | four masks for the price of one |
| The same packed set repeated per variant (cliff formations, edge sets per ground pair) | packed texture array | variants without new samplers |
| Tiling greyscale noise (macro, blend, margin cluster, slab, talus, ripple, fog, grain) | packed texture, linear, shared by every terrain shader | no noise ever ships as its own RGB file |
| Data the tools bake per tile (splat, distance fields, wall field, biome mask, road distance) | tool-owned, never hand-made | artists must not edit these (section 4) |
| Colour grade | LUT strip, width = height squared | as today |

## 2. Sources stay separate; the tool bakes

- A bake set lists source PNGs: one per slice, cell or channel.
- Drop an image on a slot of the Look tab. Ground fills are baked for you; the green line (below the palette dropdown) shows "N bake sets are out of date" with **Fix**, which rebuilds them.
- To bake one set by hand, select the bake set asset under `Assets/Textures/Terrain/_BakeSets/`. Its Inspector shows the **Stale** or **Baked** badge and the **Bake** button.
- Never assemble an array, an atlas or a packed texture in a paint program.
- Replacing one source image and baking again changes only that slice, cell or channel.
- Baked files live in `Assets/Textures/Terrain/_Baked/`. They are marked generated and are never edited.
- A set whose sources are newer than its bake shows the **Stale** badge in its Inspector and a row in the green line.
- Templates live in `Assets/Textures/Terrain/_Templates/`. In the Look tab every texture slot has an icon button (a floppy disk, tooltip "Save a template PNG for this slot") under the file name. Press it to write one:
  correct size, channel legend, tiling guides, safe area and a labelled example.

## 3. Slot sheets

All folders are under `Assets/Textures/Terrain/`. Import settings are applied automatically from the folder; nobody sets them by hand.
"u" is the direction along the strip. Colour slots are sRGB and compressed at high quality. Mask and data slots are linear
(sRGB off). Distance-like data stays uncompressed. Cards are point filtered and uncompressed. Mips are on for every slot
except the LUT.

| Slot | What it is | Pixel size | Colour or data | Channels | Tiles? | Safe area | Import settings | Folder | Baked into / read by |
|---|---|---|---|---|---|---|---|---|---|
| GroundLayerFill | Fill texture of one ground layer (dirt, grass, forest, stone, special) | 1024 x 1024 | colour, sRGB | RGB colour | both ways | whole image | sRGB on, compressed high quality, mips, repeat | `GroundFills/` | one slice of the palette's ground array, read by `Painted/Ground` |
| Slope cliff fill | Tiling texture drawn on steep ground by the ground shader (Look tab, **Cliff** row) | 1024 x 1024 | colour, sRGB | RGB colour | both ways | whole image | same as GroundLayerFill | `GroundFills/` | read by `Painted/Ground` (`_CliffTex`); same rules as GroundLayerFill |
| CliffFaceStrip | Rock strip for the cliff wall (non-drawn path) | 2048 x 1024 | colour, sRGB | RGB; rows foot 0-20%, body 20-80%, lip 80-100% | along u (16 m) | keep detail 16 px off the three row seams | sRGB on, compressed high quality, mips, repeat in u, clamp in v | `CliffFaceStrips/` | read by `CliffFace` (`_FaceAtlas`) |
| CliffFormation | Drawn block formation of the cliff wall | 4096 x 2048 | data, linear | R tone, G ink, B lip mask, A foot mask | along u | block layout is fixed (see note) | sRGB off, uncompressed, mips, repeat in u, clamp in v | `CliffFormations/` | read by `CliffFace` (`_FormationAtlas`) |
| RockRelief | Relief detail of the rock wall, three sources | 2048 x 1024 | data, linear | sources: normal as n*0.5+0.5 (R and G used), cavity grey, top wrap grey. Baked: RG normal, B cavity, A top wrap | along u (16 m); row 0 = rim | whole image | sRGB off, uncompressed, mips, repeat in u, clamp in v | `RockRelief/` | baked into one packed texture, read by `CliffFace` |
| RimTransition | Rim hang and foot fringe strip | 1024 x 256 | data, linear | R rim scallop, G face ramp, B foot fringe; row 0 = rim | along u (8 m) | whole image | sRGB off, uncompressed, mips, repeat in u, clamp in v | `RimTransitions/` | read by `CliffFace` (`_RimTransitionTex`) |
| CapEdge (transition strip) | Drawn edge where the wall meets the ground | 4096 x 1024 | data, linear | R tone (0.5 = base colour), G ink, A cut-out; top half foot skirt, bottom half rim lip | along u (8 m) | keep ink 8 px off the half seam | sRGB off, uncompressed, mips, repeat in u, clamp in v | `CapEdges/` | read by `CliffFace` (`_CapEdgeAtlas`) and `CliffTransitionStrip` (`_StripAtlas`) |
| EdgeFringeStrip | Turf border strip along ground layer borders | 1024 x 1024 | data, linear | four rows (layer R, G, B, cliff); R coverage, G highlight rim, B ink | along u (3 m) | keep ink 8 px off the row seams | sRGB off, uncompressed, mips, repeat in u, clamp in v | `EdgeFringes/` | read by `Painted/Ground` (`_FringeTex`) |
| GroundEdgeTileSet | Drawn tiles where two ground layers meet, 16 cases | author as 5 pieces (1280 x 256, 256 px cells) or 16 cases (1024 x 1024); see `TerrainEdgeTileGuide.md` | colour with alpha, sRGB | RGB colour, A cut-out | edges must match across cells (guide section 3) | 8 px margin inside each 256 px cell | sRGB on, compressed high quality, mips, clamp | `GroundEdgeTiles/` | baked into a packed array, one slice per ground pair |
| EdgeTuft | Tufts hanging off rims and rising from feet | 1024 x 512 | colour, sRGB, alpha cut-out | RGB colour, A cut-out; 4 columns x 2 rows of 256 px cells, top row hanging rim tufts, bottom row rising foot tufts | no | 8 px inside each cell | sRGB on, uncompressed, point filter, clamp | `EdgeTufts/` | read by `EdgeTuft` (`_TuftAtlas`) |
| PlantCard | One plant sprite | native pixels, up to 64 x 192; any smaller size allowed | colour, sRGB, alpha | RGB colour, A cut-out; sprite sits bottom-centre | no | sprite touches the bottom edge, 1 px clear on other sides | sRGB on, uncompressed, point filter, clamp | `PlantCards/` | one slice of the plant array (`Painted/Grass`) |
| PlantAccent | Flowers, seed heads sprinkled inside a plant | same rules as PlantCard | same as PlantCard | same as PlantCard | no | same as PlantCard | same as PlantCard | `PlantAccents/` | plant array, accent slices |
| RoadSurface | Road surface texture | 1024 x 1024 | colour, sRGB | RGB colour | both ways | whole image | sRGB on, compressed high quality, mips, repeat | `RoadSurfaces/` | read by `PaintedRibbon` (`_SurfaceTex`) |
| Decal | Ground decals (stains, cracks, markings) | any size up to 512 x 512 per picture | colour, sRGB, alpha | RGB colour, A cut-out | no | picture fills its cell; gutter is added by the bake | sRGB on, compressed high quality, mips, clamp | `DecalPictures/` | baked into an atlas with a 4 px gutter, read by `PaintedDecal` |
| TreeCard | Tree billboard | 256 x 512 | colour, sRGB, alpha | RGB colour, A cut-out | no | trunk base at bottom centre | sRGB on, uncompressed, point filter, clamp | `TreeCards/` | atlas, read by `PaintedTreeCard` |
| PropCard | Prop billboard | 256 x 512 (or 512 x 512) | colour, sRGB, alpha | RGB colour, A cut-out | no | base at bottom centre | sRGB on, uncompressed, point filter, clamp | `PropCards/` | atlas, read by `PaintedTreeCard` |
| WaterRipple | Water ripple noise | 512 x 512 | greyscale data, linear | R grey | both ways | whole image | sRGB off, compressed, mips, repeat | `WaterRipples/` | read by `PaintedWater` (`_RippleTex`) |
| GradeLut | Colour grade lookup strip | 1024 x 32 strip (width = height squared) | linear colour | RGB | no | whole image | sRGB off, uncompressed, no mips, clamp, bilinear | `GradeLuts/` | read by `PaintedPost` (`_Lut`) |
| SharedNoise | Tiling noise sources: macro, patch, brush, margin cluster, slab, talus, ripple, fog, grain | 512 x 512 greyscale each | data, linear | R grey, one source per file | both ways | whole image | sRGB off, compressed, mips, repeat | `NoiseSources/` | baked four to a packed texture, read by every terrain shader |

Notes:

- **CliffFormation.** Today it is generated by `Tools/terrain_edge_mock/rock_block_formation.py` together with the wall mesh
  relief. Changing the block layout by hand breaks the match with the wall mesh. Recolouring or redrawing inside the blocks is safe.
- **GroundEdgeTileSet.** The five-piece template is `Vault/Reference/Terrain/EdgeTile_Template_5Pieces.png`, the 16-case template is
  `Vault/Reference/Terrain/EdgeTile_Template_16Case.png`.
- Cliff slot facts and the swap steps are in `Vault/Reference/Terrain/MovableCliffsArtSwapGuide.md`.

## 4. Tool-owned data, never hand-made

| Texture | Format and meaning |
|---|---|
| Splat map | ground layer weights as a signed distance field, linear, BC7 (never DXT) |
| Road SDF | road signed distance, R, linear, per tile |
| Biome mask | second-biome distance field, 128 px, R with 0.5 = border, linear, per tile |
| Wall field | 256 px RGBA half: R foot distance, G rim distance, B foot height, A rim height; a sub-asset of the tile data |
| Cover grid | per-tile cover data baked by the tile builder |
| Far-view bake | strategic view colour, sRGB, baked by the strategic baker |
| Trample render textures | runtime only, written by the grass trample renderer |

## 5. What the checker says

When you drop a file on a slot the tool checks it against section 3 and says what is wrong.

| Message | Fix |
|---|---|
| "This cliff strip is 1000 x 500. It must be 2048 x 1024." | Resize the canvas to the size in the slot sheet. Do not stretch the picture. |
| "This fill does not tile: the left and right edges differ." | Make the left and right edges match, and the top and bottom edges too. |
| "This file is in `Cliffs/`. A ground fill goes in `GroundFills/`." | Move the file to the folder named in the slot sheet. |
| "This edge tuft has no alpha, but the slot needs a cut-out." | Save the PNG with a transparent background. |
| "This looks like a colour picture, but RimTransition holds data." | Paint the masks as greyscale per channel, not as a colour picture. Use the template. |
| "This LUT is 1024 x 64. Width must be height squared (1024 x 32)." | Rebuild the strip as 32 cells of 32 x 32. |
| "This plant card is 80 x 200. The most it can be is 64 x 192." | Shrink the sprite. Smaller than the maximum is fine. |
| "This decal is 600 x 400. The most it can be is 512 x 512." | Scale the picture down. |

## 6. Today vs the contract

Moved into the slot folders on 2026-12-05 (references kept, look checked by capture): ground fills (all 1024 now), cliff face
strips, the cliff formation, rock relief maps, rim transition, cap edge, edge fringe, edge tufts and the noise sources.

Not moved yet, and why:

| Still in its old place | Why | Moves with |
|---|---|---|
| `Grass/` plant sprites | they are Sprites read by the plant card builder; moving them is part of the one-atlas work | Ground Plants (Track G) |
| `EdgeTiles/T_EdgeAtlas_*` (1024 x 512) | the ground edge tile sets are being rebuilt as 16-case sets | Biomes (Track B2) |
| `EdgeBands/` slab and talus patterns | tagged as colour today; retagging them as data changes the look, so it is measured first | Texture packing (Track K3) |
| `Assets/EdgesTest2.png` (the fringe strip most palettes use) | tagged as colour but holds data; retagging changes the look | owner call, listed in the run's closing report |
| `Decals/T_DecalAtlas.png`, `Cards/` | hand-assembled atlases with no separate source pictures yet | when a decal or card is next added |
| `Cliffs/RockRelief_Height*.png` | read by the mesh builder, not a shader slot | stays |
| `Recreations/`, `Ink/` | art of the look test scenes and the ink experiment | stays |

Still to build:

| Today | Contract | Fixed by |
|---|---|---|
| Each ground layer is its own texture and sampler | one ground array | K1 ground array |
| The cliff shader reads the three relief maps separately | one packed relief texture (the bake set `BakeSet_RockRelief` exists) | K2 relief pack |
| Tiling noises are separate files | packed noise | K3 noise pack |
| Edge tufts are a separate atlas from plants | tufts join the plant array | K4 tufts join plants |
