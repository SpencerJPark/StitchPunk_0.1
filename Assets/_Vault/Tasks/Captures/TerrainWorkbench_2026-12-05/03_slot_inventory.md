# Terrain texture slot inventory (Phase 0, 2026-12-05, verified against shader Properties blocks)

Input for `Docs/Terrain/ArtContract.md`. "(inf)" = inferred, not read at the sampling site.

## Painted/Ground (`PaintedGround.shader`), 17 texture properties

| Property | Meaning | Channels | Colour space | Tiling | Source | Today's asset |
|---|---|---|---|---|---|---|
| `_BaseTex` | Dirt layer fill | RGB | sRGB | 12 m | hand art, `TerrainPalette.dirt.layerTexture` | `EdgeTiles/Fills/T_Fill_Dirt.png` 512, or `Layers/T_Dirt.png` 1024 |
| `_LayerRTex` | Grass layer fill | RGB | sRGB | 10 m | palette `grass` | `Biomes/Fill_Meadow.png` 1024 |
| `_LayerGTex` | Forest layer fill | RGB | sRGB | 14 m | palette `forest` | `T_Fill_Forest.png` 512 |
| `_LayerBTex` | Stone layer fill | RGB | sRGB | 12 m | palette `stone` | `T_Fill_Stone.png` 512 |
| `_LayerATex` | Special 1 fill (wheat, sand); keyword `_GROUND_SPECIAL1` | RGB | sRGB (inf) | `_LayerATileMetres` 10 m | palette `special1`; `TerrainBiomeBorderBaker` | empty in Grassland |
| `_BiomeMask` | second-biome SDF, 128 px | R, 0.5 = border | linear | per tile | baked, `TerrainBiomeBorderBaker` | `Tile_x_z_BiomeMask.png` |
| `_SplatMap` | layer weights SDF | RGB weights, A = Special 1 inverted | linear, BC7 | per tile | baked + painted (`TerrainCompositor`, `TerrainPaintBrush`) | per tile |
| `_RoadSdfMap` | road signed distance | R | linear | per tile | baked (`TerrainTileAssets`) | per tile |
| `_TerraceCornerLevels` | dead (set to null) | R | linear | per tile | dead | none |
| `_MacroTex` | macro variation noise | R macro (140 m), G patch (35 m) | linear | repeat | material only | `Noise/PaintedGround_Macro.png` 512 |
| `_BlendNoiseTex` | brush noise for edge wobble | RGB all sampled | linear | 7 m | material only | `Noise/PaintedGround_Brush.png` 512 |
| `_FringeTex` | turf border strip, 4 rows (R layer, G, B, cliff) | R coverage, G highlight rim, B ink | meta says sRGB, is data | 3 m along | palette `edgeFringeStrip` | `Assets/EdgesTest2.png` 1024 |
| `_CliffTex` | slope cliff texture, triplanar | RGB | sRGB | 6 m | palette `cliffTexture` | `Layers/T_Cliff.png` 1024 |
| `_EdgeBandSlabTex` | edge band top slab pattern | grey, mean 0.5 | (inf) | 3 m | `EdgeRecreationScenes` only | `EdgeBands/*` 1024 |
| `_EdgeBandTalusTex` | edge band foot talus pattern | grey, mean 0.5 | (inf) | 3 m | `EdgeRecreationScenes` only | `EdgeBands/*` 1024 |
| `_MarginClusterTex` | rock margin fill-priority mask | R | linear | 12 m | `EdgeRecreationScenes`; also read by `PaintedCliffFace` | `Cliffs/MarginClusterMask.png` 512 |
| `_WallFieldTex` | wall field 256 RGBAHalf | R foot dist, G rim dist, B foot height, A rim height | linear | per tile | baked (`TerrainTileBuilder`) | sub-asset of tile data |

Also global: `_GroundEdgeTileAtlasR/G/B` (16-case ground edge tile sets for grass, forest, stone; set by `TerrainLightingBridge`; `EdgeTiles/*` 1024 x 512).
Palette texture fields: `TerrainPaletteLayer.layerTexture`, `TerrainPaletteLayer.edgeTuftAtlas`, `TerrainPalette.edgeFringeStrip`, `TerrainPalette.cliffTexture`. `SetTextureIfAssigned` skips null fields.

## Cliff and edge shaders

| Shader | Property | Meaning | Channels | Colour space | Layout | Source | Today's asset |
|---|---|---|---|---|---|---|---|
| CliffFace | `_FaceAtlas` | wall rock strip (non-drawn path) | grey tone; A = 1 - warmth (plateau variant) | sRGB | rows foot 0-0.2, body 0.2-0.8, lip 0.8-1; u = 16 m | `cliff_face_atlas.py`; `TerrainGradePreset.wallFaceAtlas` overrides | `Cliffs/CliffFace_Rock.png` 2048 x 1024 |
| CliffFace | `_RimTransitionTex` | rim hang + foot fringe strip | R rim scallop, G face ramp, B foot fringe | linear | u = 8 m, v = 2 m, row 0 = rim | `rim_transition_strip.py` | `Cliffs/RimTransitionStrip.png` 1024 x 256 uncompressed |
| CliffFace | `_RockReliefNormalTex` | relief normal, n*0.5+0.5 (not a Unity normal map) | RGB (2 channels needed) | linear | 16 m along, zones in v, row 0 = rim | `rock_relief_map.py` | `Cliffs/RockRelief_Normal.png` 2048 x 1024 uncompressed |
| CliffFace | `_RockReliefCavityTex` | crevice cavity | R | linear | same | `rock_relief_map.py` | `Cliffs/RockRelief_Cavity.png` 2048 x 1024 uncompressed |
| CliffFace | `_RockReliefTopWrapTex` | top wrap, 1 at rim | R | linear | same | `rock_relief_map.py` | `Cliffs/RockRelief_TopWrap.png` 2048 x 1024 uncompressed |
| CliffFace | `_MarginClusterTex` | as ground | R | linear | 12 m | `margin_cluster_mask.py` | `Cliffs/MarginClusterMask.png` 512 |
| CliffFace | `_FormationAtlas` | drawn block formation (the accepted Edges2 look) | R tone, G ink, B lip mask, A foot mask | linear | u = along, three zones | `rock_block_formation.py`; bound by `TerrainSurfaceTileAssembly.BindDrawnFormation` | `Cliffs/CliffFormation_Drawn.png` 4096 x 2048 uncompressed |
| CliffFace | `_CapEdgeAtlas` | rim cap drawn edge | G ink, A cutout, bottom half | linear | bottom half of the strip atlas | `cliff_transition_strip.py` | `Cliffs/CliffTransition_Drawn.png` 4096 x 1024 uncompressed |
| CliffTransitionStrip | `_StripAtlas` | foot skirt (top half) + rim lip (bottom half) | R tone (0.5 = base), G ink, A cutout | linear | 8 m along per repeat | same file as `_CapEdgeAtlas` | same |
| EdgeTuft | `_TuftAtlas` | tuft cards | RGB colour, A cutout | sRGB | 4 columns x 2 rows of 256 px; top = hanging rim, bottom = rising foot | `edge_tuft_atlas.py`; `TerrainPalette` layer `edgeTuftAtlas` | `Tufts/EdgeTufts_*.png` 1024 x 512 |
| Cliff (old) | `_SurfaceTex` | spike scene only | | | 4 m | dead outside `TerraceSpikeScene` | `Layers/T_Cliff.png` |

## Plants, decals, cards, roads, water, post

| Shader | Property | Meaning | Kind | Colour space | Source |
|---|---|---|---|---|---|
| PaintedGrass | `_CardShapes` | plant card shapes + accents | Texture2DArray, RGBA32, point, clamp, mips, sRGB | sRGB | `GrassCardShapeSet` (`shapeSprites`, `accentSprites`, `builtArray` sub-asset) built by `GrassCardShapeSetBuilder.Rebuild`; every sprite must match the first sprite's rect; meadow 24 x 24 x 2, wheat 64 x 192 x 4 |
| PaintedDecal | `_Atlas` | decal atlas | atlas | sRGB (inf) | `TerrainDecalSet.atlas`; `Decals/` 2048 x 1024 |
| PaintedTreeCard | `_BaseMap` | tree and prop card atlas | atlas | sRGB (inf) | `TerrainCardAtlas.material`; `Cards/` 512, `Recreations/` 256 x 512 |
| PaintedRibbon | `_SurfaceTex`, `_NoiseTex` | road surface (tiling) and edge noise | tiling + noise | sRGB / linear (inf) | `TerrainRoadRibbonStyle.material` |
| PaintedWater | `_RippleTex` | ripple noise | tiling noise | linear | `TerrainWaterProfile.waterMaterial`; is `Noise/PaintedGround_Brush.png` |
| PaintedFog | `_NoiseTex` | fog noise | tiling noise | linear | material; same `PaintedGround_Brush.png` |
| PaintedPost | `_GrainTex`, `_Lut` | paper grain; grade LUT strip (width = height squared) | noise; LUT | linear | material `M_PaintedPost`; `Noise/T_PaperGrain.png` |
| PaintedStrategic | `_ColourTex` | far-view baked colour | tool-baked | sRGB (inf) | `TerrainStrategicBaker` |
| Trample | `_StitchTrampleField`, `_StitchTrampleHeldDirection` | render textures | runtime | | `GrassTrampleFieldRenderer` |

## Folders under `Assets/Textures/Terrain` today

| Folder | PNGs | Sizes | sRGB on / off | Uncompressed / compressed |
|---|---|---|---|---|
| Biomes | 3 | 1024 | 3 / 0 | 0 / 3 |
| Cards | 1 | 512 | 1 / 0 | 0 / 1 |
| Cliffs | 14 | 2048x1024 x10, 4096x2048, 4096x1024, 512, 1024x256 | 7 / 7 | 7 / 7 |
| Decals | 1 | 2048x1024 | 1 / 0 | 0 / 1 |
| EdgeBands | 5 | 1024 | 5 / 0 | 0 / 5 |
| EdgeTiles | 7 | 512 x4, 1024x512 x3 | 4 / 3 | 7 / 0 |
| Edges | 1 | 1024 | 0 / 1 | 1 / 0 |
| Grass | 2 | 24 | 2 / 0 | 2 / 0 |
| Ink | 4 | 512 x3, 1024x512 | 0 / 4 | 1 / 3 |
| Layers | 5 | 1024 | 5 / 0 | 0 / 5 |
| Noise | 3 | 512 | 0 / 3 | 2 / 1 |
| Recreations | 26 | 256x512 x14, 1024 x10, 512 x2 | 26 / 0 | 0 / 26 |
| Tufts | 6 | 1024x512 | 6 / 0 | 0 / 6 |

Unique texture memory bound to Painted/* materials (edit mode, 66 textures): 456 MB; per material in `01_baseline_texture_memory.txt`.
