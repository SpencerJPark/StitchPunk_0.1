# Movable Cliffs Art Swap Guide

The Movable Cliffs look rounds run on generated placeholder art (spec `Assets/_Vault/Tasks/Plans/MovableCliffs_System.md`, MC-Q1: placeholders now, the owner repaints).
Each row is one texture family: paint over the file(s) and the game picks them up. All paths are under `Assets/PaintedGround/Textures/`.
Sizes were read with PIL on 2026-11-28; refresh the table with the command at the bottom.

| Family | Files | Generator (`Tools/terrain_edge_mock/`) | Size / format | Layout rules | Read by | Value notes |
|---|---|---|---|---|---|---|
| Cliff face atlases | `Cliffs/CliffFace_Rock.png`, `_Strata.png`, `_Plateau.png` (Edges2 DuskOlive), `_DirtBank.png`, `_Shore.png` | `cliff_face_atlas.py --style <Name>` | 2048x1024 RGBA | Rows by v: foot 0.00-0.20, body 0.20-0.80, lip 0.80-1.00. One repeat = 16 m along the wall, 128 px/m. Must tile horizontally. | `TerrainGradePreset.wallFaceAtlas` (set as a global shader texture by `TerrainGradeApplier`); `M_CliffFace_Rock.mat` (via `TerraceTileAssembly`) | Paint greyscale: the atlas is multiplied by the per-grade face colour. Keep alpha as generated. |
| Ground fills (recreation) | `Recreations/Fill_Snow`, `Fill_BlueGround`, `Fill_ForestFloor`, `Fill_DarkBank`, `Fill_Sand`, `Fill_Shelf`, `Fill_Needles`, `Fill_SeaFloor` (`.png`) | `ground_fill_placeholders.py` | 1024x1024 RGB | Seamless tile; repeats every 12 m in the recreation scenes. | `EdgeRecreationScenes.LoadFill("<name>")`, plus the palette layers it builds | Coloured: palette tint does not reach the ground material, so each fill carries its own final value. `Fill_SeaFloor` is the Edges3 sea floor and differs from `Fill_Shelf` tops. |
| Edge-tile fills | `EdgeTiles/Fills/T_Fill_Dirt`, `_Forest`, `_Grass`, `_Stone` (`.png`) | `export_ground_fills.py` | 512x512 RGB | Seamless tile under the edge-tile atlases. | Edge-tile palettes and materials (grep the file name in `Assets/**/*.mat`/`*.asset`) | Coloured, same rule as the fills above. |
| Edge tuft atlases | `Tufts/EdgeTufts_Snow`, `_SnowPiles`, `_FrostGrass`, `_ForestGrass`, `_Moss` (`.png`) | `edge_tuft_atlas.py` | 1024x512 RGBA, straight alpha | 4x2 cells of 256 px. Top row hangs from the cell top edge (rim tufts); bottom row rises from the cell bottom edge (foot tufts). | `EdgeRecreationScenes.LoadTufts`; `TerrainSurfaceTileAssembly` (`M_EdgeTufts_<palette>_<layer>.mat`) | Own colour with a dark ink outline; flat 2-3 tones. |
| Pine cards | `Recreations/Pine_Khaki.png`, `Recreations/Pine_BlueGrey.png`, `Recreations/Pine_Snow.png` | `pine_card.py` | 256x512 RGBA, straight alpha | Base at bottom-centre; trunk base row and CENTER_X fixed so placement does not move. | `EdgeRecreationScenes.LoadTreeCard` -> `M_Tree_Khaki`, `M_Tree_BlueGrey` (Edges2), `M_Tree_Snow` (Edges1) | `M_Tree_Khaki` is tinted (0.86, 0.84, 0.80) by `EdgeRecreationScenes.Edges2KhakiPineTint`; the others are white, so paint the final colour (snow included on Pine_Snow). Keep alpha binary and the ink outline. |
| Moss top fill | `Recreations/Fill_MossTop.png` | `ground_fill_placeholders.py` | same as the other `Fill_*` | Tiles every 12 m in the recreations. | `EdgeRecreationScenes.CreateOrUpdatePalette` (Edges2 stone layer = outcrop top) | Carries its own value (palette tint never reaches the ground). |
| Cave mouth card | `Recreations/CaveMouth.png` (the old `CaveArch.png` is unused since round 8) | `cave_arch_card.py` | 512x512 RGBA, binary alpha | Hole centred, base near the bottom; the stippled halo is part of the card. | `EdgeRecreationScenes.PlaceEdges2CaveMouth` / `LoadOrCreateCaveMouthMaterial` (`M_CaveMouth.mat`, 3.4 x 2.9 m quad turned to the wall) | No masonry frame: an irregular dark hole ringed by moss and shadow. |
| Prop cards | `Recreations/Prop_RockPile.png`, `Prop_Barrel.png`, `Prop_RockStack.png` | `prop_cards.py` | 256x512 RGBA, straight alpha | Base at bottom-centre. Opaque extents: RockPile 229x185 px, Barrel 164x201, RockStack 169x364. | `EdgeRecreationScenes.PlaceEdges3Props` (tree prefab + `M_Prop_*` under `Assets/Terrain/EdgeRecreations/Edges3/`, sized by card width or height in `Edges3Props`) | White tint; they cast the Edges3 shadows (A7). |

## How to swap

1. Paint over the file in place, keeping the same pixel size, alpha channel and layout rules above.
2. Do not rerun the generator afterwards; it overwrites your art.
3. Reimport the texture (focus Unity or right-click, Reimport).
4. Re-enter the recreation scene and rebake so materials and meshes pick up the new pixels.

## Refresh this table

`git ls-files Assets/PaintedGround/Textures | grep -E "(Fill_|EdgeTufts_|CliffFace_|Pine_|CaveMouth|Prop_)[^/]*\.png$"`
