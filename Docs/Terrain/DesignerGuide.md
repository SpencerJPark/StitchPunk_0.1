# Terrain Designer Guide

This guide is for a level designer who knows the Unity Project window and drag and drop, and has not seen this project. Every job below uses only the Terrain Editor window. Controls are in **bold**.

Image links point at the capture folders. Where a capture and the tool differ, the tool is right.

## 1. Open the tool

1. In the Unity menu bar, choose `Stitch Punk > Terrain > Terrain Editor`.
2. A window called Terrain Editor opens. The twelve tabs are the icons down its left edge. Hover an icon to see its name.
3. The bottom bar shows the open tile and the brush size. Most tabs act on the tile that is open.

| Tab | What you do there |
|---|---|
| **World** | See all tiles on a map, create tiles, paint biomes on cells, generate and reroll tiles, lock cells, open a tile |
| **Sculpt** | Raise and lower the ground of the open tile with a brush |
| **Plateaus** | Make raised flat-topped ground with cliff sides |
| **Paint** | Paint which ground layer (dirt, grass, forest, stone, Special 1) shows where |
| **Look** | Change what the ground, cliffs, edges, plants, wind and biomes look like |
| **Features** | Draw named features and place them |
| **Roads** | Draw roads and rail lines on the ground |
| **Water** | Add and shape water |
| **Decals** | Stamp or erase decals, or scatter a decal set over a region |
| **Props** | Scatter prefabs by rule |
| **Generate** | Fill a region's tiles from a profile and reroll the map |
| **Nav** | Show and set the walking-grid debug overlay |

![World tab](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/60_final_tabs_760/world.png)

### Where a world comes from

A world is a Unity scene with a grid of tiles. The World tab's map only means something while a world scene is open. These are the only menu items you need besides the editor:

- `Stitch Punk > Terrain > Create Random World (7 x 7)` or `(11 x 11)`: builds a new random world (new seed each time, with plateaus, ponds and a river) as `Assets/Scenes/RandomWorld.unity`. It deletes and replaces the folder `Assets/Terrain/RandomWorld`.
- `Stitch Punk > Terrain > Create Test World (7 x 7)` or `(11 x 11)`: builds a plainer grid as `Assets/Scenes/TerrainWorld.unity`, replacing any earlier test world.

1. Choose one. A dialog names the scene and folder. Press **Create**.
2. Unity asks to save any open scene first. A 25 tile world takes about 5 minutes, so let it run.
3. The new scene opens by itself. To come back to a world later, double-click its scene in the Project window.

One square on the map is one tile, 100 m by 100 m. The map area is 30 x 30 tiles. The map legend: **Empty** (no tile), **Exists** (tile saved, closed), **Open** (tile open for editing), **Unsaved** (open with changes), **Plus (create)** (a green plus: click it to add a tile next to an existing one).

## 2. Before you start: the green line

Open the **Look** tab. Under the palette dropdown is a line with a dot. Green with "Look is up to date" means nothing is wrong. Any other row has a dot and a **Fix** button. Press **Fix** and the row goes away when the problem is solved.

| Row says | It means | What **Fix** does |
|---|---|---|
| No grass renderer in the scene | Tiles are open but nothing draws grass | Adds the grass renderer to the open world |
| No weather bridge in the scene | Wind and weather have nothing to drive | Adds the weather object to the open world |
| 1 open tile has no grass cover grid (or N open tiles have ...) | Grass cannot grow on those tiles yet | Builds the grid on each of those tiles |
| No texture on (layer names). Pick a texture in the list above | A ground layer of the chosen palette has no image | Selects the palette asset so you can see it. You still add the image yourself (Job 1) |
| 1 bake set is out of date (or N bake sets ...) | A source image changed and the combined texture was not rebuilt | Rebuilds each out-of-date bake set |
| A plant on this palette is not in the world's plant set (or N plants ...) | A plant is chosen on a layer but the world does not know it | Adds the plant to the world's plant set and rebuilds |
| 1 tile does not have the current look (or N tiles ...) | A palette was edited and a tile has not taken it yet | Shown on the World tab as **Update look on N tiles** (Job 1) |

![Look tab](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/60_final_tabs_760/look.png)

## 3. Jobs

### Job 1: Change a ground texture

1. First open a world scene by double-clicking it in the Project window (for example `Assets/Scenes/BiomeWorld.unity`), then open the tool (section 1). Click the **World** tab. Choose **Open** mode (the left choice above the map). Click a tile on the map to open it. The bottom bar names it. Double-click the tile to open it with its eight neighbours and frame the Scene view on it. To see which palette the tile wears without opening Look, select the tile object in the Hierarchy and read the **Palette** field of its Terrain Tile component. A world made by `Create Random World` wears `TP_EdgeMock` through its region. `Create Test World` assigns no palette itself, so a fresh test-world tile may show an empty **Palette** field. Then the Look tab shows the first palette in its list, which the tile is not wearing yet; choosing a palette in step 2 gives it to the tile.
2. Click the **Look** tab. The palette dropdown at the top already shows the palette that tile wears. That is the palette you edit. Only change the dropdown if you want this tile to wear a different palette. Choosing a different palette in the dropdown while a tile is open gives that tile the new palette and stops the generator from regenerating it. The line "This tile now keeps its own palette and is skipped when regenerating." appears when that happens.
   - **Duplicate** copies the shown palette to a new asset beside it ("... Copy") and picks the copy. Optional. Press it first only when other tiles or worlds wear the palette and must not change, because an edit changes every tile wearing the palette. If only your world wears it, skip **Duplicate**.
   - **New** makes an empty palette in `Assets/Terrain/Palettes` and picks it.
3. In the list on the left click a ground row: **Dirt**, **Grass**, **Forest**, **Stone** or **Special 1**.
4. In the **Texture** card on the right is a square thumbnail. Do one of these:
   - Drag an image from the Project window onto the thumbnail.
   - Click the thumbnail and pick an image in the window that opens.
   - To make a 1024 x 1024 tiling image to start from, press the first small icon button under the file name, a floppy disk (the trash button is next to it; tooltip "Save a template PNG for this slot"). It writes `Template_GroundLayerFill.png` (see Job 3 steps 3 to 5). Paint over it and save it under another name in `GroundFills/`.
5. Read the lines under the thumbnail. The slot says its size (for ground fills, "1024 x 1024") and the file name. Orange lines are problems with the image (see below).
6. The ground re-bakes. Expect a few seconds before the ground changes in the Scene view.
7. Every open tile that wears this palette changes, not only the tile you picked. The Look tab bottom bar shows "(palette) - N open tiles wear it".
   With no tile open, the palette asset still changes. Nothing redraws. Every closed tile wearing it is listed for **Update look on N tiles** and the green line.
8. Tiles that are closed are not changed at once. Go to the **World** tab. When some tiles are behind, a badge "Look out of date" and a button **Update look on N tiles** appear above the map. Press the button. It opens each tile, applies the look and saves it.

If it goes wrong, the checker writes the reason in plain words under the thumbnail:
- "This file is in Recreations/. A ground layer fill goes in GroundFills/. Move the file to Assets/Textures/Terrain/GroundFills/." Move the image in the Project window as it says, then drop it on the slot again.
- "This ground layer fill is 512 x 512. It must be 1024 x 1024." Resize the canvas. Do not stretch the picture.
- "... does not tile: the left and right edges differ." (or top and bottom). Make the opposite edges match.
- "This file is not a PNG or JPG picture." Save it as PNG.

The trash button next to the thumbnail clears the slot.

### Job 2: Change a ground layer's colour, size, rim darken, foot hatch

1. Open a tile (World tab), then the **Look** tab, then click the ground row, for example **Grass**.
2. In the **Size and colour** card:
   - **Tile size**: how many metres of ground one repeat of the image covers. Smaller repeats more often.
   - **Colour**: click the colour bar to tint the ground. It is also the colour shown in the strategic view.
   - **Rim darken**: a dark wet band on this ground along a cliff rim. 0 is none.
   - **Foot hatch**: ink hatching and a darker dirt strip on this ground beside a wall foot. 0 is none.
3. The Scene view updates as you drag. Closed tiles need **Update look on N tiles** on the World tab, as in Job 1.

If it goes wrong: nothing changes in the Scene view. Check the bottom bar says a tile is open and that the palette name there is the one you edit.

### Job 3: Add a cliff texture from a template

The **Cliff** row sets the palette's slope cliff texture. The ground shader draws it on steep ground. It is a tiling fill with the same rules as a ground fill: 1024 x 1024, tiles both ways, folder `GroundFills/`. It is not the drawn wall face of plateau cliffs. That wall art (`CliffFaceStrip`, `CliffFormation` in `ArtContract.md`) cannot be changed from the Look tab yet. Swap it as `MovableCliffsArtSwapGuide.md` says.

1. Open a tile, click **Look**, click the **Cliff** row.
2. In the **Texture** card find the small buttons under the file name. The first one (a floppy disk icon) is the template button. Its tooltip reads "Save a template PNG for this slot". There is no text on it.
3. Press it. A PNG named `Template_GroundLayerFill.png` is written to `Assets/Textures/Terrain/_Templates/` and highlighted in the Project window. The Cliff row uses the same slot as the ground rows, so it is the same template file.
4. Open that file in any paint program. The template has magenta guide lines and a black legend box with white text. A fill is opaque, so anything left in the file is drawn on the ground: paint over the guides and the legend. Paint over it. Keep the size at 1024 x 1024 and keep the left and right edges, and top and bottom edges, matching. Rules: [ArtContract.md](ArtContract.md). Do not save over the template; pressing the button again overwrites it.
5. Save it as a new PNG into `Assets/Textures/Terrain/GroundFills/`, named after what it is, for example `CliffSlope_Granite.png`. Any name works; the folder is what counts. Import settings are applied by the tool from the folder.
6. Drag the saved file onto the thumbnail of the **Cliff** row, or click the thumbnail and pick it. This replaces the palette's slope cliff fill.
7. In the **Size** card (the second card on the Cliff row) use the **Tile size** slider to set how many metres of cliff one repeat covers. It runs from 1 to 30.

If it goes wrong: "This ground layer fill is W x H. It must be 1024 x 1024." means the canvas size is wrong. Resize the canvas, not the picture, and drop the file again.

The re-bake after the drop takes a few seconds. To make a slope on purpose, open the **Sculpt** tab, pick **Ramp**, press at the bottom of a rise and drag to the top. The new fill shows on steep ground (slopes) in the Scene view, not on flat ground and not on plateau wall faces. Open tiles change at once. Closed tiles need the **World** tab button **Update look on N tiles**, as in Job 1 step 8.

### Job 4: Add a flower (a new plant)

1. Click **Look**. In the left list, under **Plants**, press **New plant**. A form opens on the right.
2. Type a **Name**.
3. Pick **Behaviour**: **Grass-like** (bends and shrinks) or **Wheat-like** (lies flat when walked on, reads rows and ripeness, and starts with golden tones). For a flower pick **Grass-like** unless you want golden wheat tones; you can change the press behaviour later in the plant's own settings.
4. First copy each sprite file into `Assets/Textures/Terrain/PlantCards/` in the Project window, so the tool imports it as a Sprite before you drag it. In the **Sprites** card, drag sprites from the Project window onto the strip ("Drop sprites here from the Project window"). Sprite rules (full row: `PlantCard` and `PlantAccent` in [ArtContract.md](ArtContract.md)):
   - A PNG with a transparent background.
   - Up to 64 x 192 pixels. Smaller is fine.
   - The plant sits at the bottom centre and touches the bottom edge.
   - The tool keeps your files where they are and only points at them, so they need not be in `PlantCards/`. A plain picture dropped on the strip adds the Sprites inside that file. Files saved in `Assets/Textures/Terrain/PlantCards/` (plant shapes) or `Assets/Textures/Terrain/PlantAccents/` (accents) are imported by the tool as a Sprite, **Single**, 100 pixels per unit, no mips, no compression, point filtered. Keep new plant art in those folders. A file anywhere else is not touched: if it is not imported as a Sprite (select it, set **Texture Type** to **Sprite (2D and UI)**), the drop adds nothing and gives no message.
5. Press **Create plant**. If you dropped none you get "Add at least one sprite first." Cancel closes the form.
6. The plant now appears in the **Plants** list. The world's plant set holds at most 16 plants, and the form says so under the sprite strip. When it is full, creating is refused with "The plant set holds 16 plants at most; remove one first." Remove a plant you no longer use, then try again.
7. Click a ground row, for example **Grass**. In the **Plant** card choose your plant in the **Plant** dropdown. "No plant" grows nothing.
8. A row "Rebaking plants on N tiles..." shows while grass re-grows. It takes a few seconds per tile. Open a tile first. Pick the plant on a ground layer that is painted on that tile, or nothing grows to see. To paint a layer: click the **Paint** tab, click the layer in the **Layer** card (**Dirt**, **Grass**, **Forest**, **Stone** or **Special 1**), then drag over the ground in the Scene view. Use the same layer you gave the plant in step 7. The carpet draws in edit mode, so the plant shows in the Scene view without playing. The plant's entry in the **Plants** list changes its small text from "not used" to the layer names that grow it.
9. Click the plant in the **Plants** list to tune it. Cards: **Sprites** (**Plant shapes** is the plant itself, drawn on most cards; **Accents (flowers, weeds)** are whole extra cards drawn instead of a plain card at the **Accent chance** set in **Size and density**. For a flower field put the whole flower in **Plant shapes**. Use accents for an occasional different plant, and raise **Accent chance** to see more. Use the arrow buttons to move a sprite earlier or later), **Size and density** (**Plants per square metre**, **Width (m)**, **Height (m)**, **Accent chance**: the slider that sets how often an accent is drawn, default about 1 in 60), **Tones**, **Motion**.
10. In **Motion** press **Blow** to run a 3 second gust in the Scene view without playing.
11. In **Far view**, **Far view presence** is the share of plants still standing when fully zoomed out. 0 uses the default for the plant kind.

If it goes wrong: a row "A plant on this palette is not in the world's plant set" appears in the green line. Press its **Fix**.

![Plant detail](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/24_look_tab_L2/plant.png)

### Job 5: Make the wind stronger

1. Click **Look**, then the **Wind and weather** row.
2. In the **Presets** card click a preset. The Scene view previews it. The hint says "Pick a preset to preview it in the Scene view."
3. In the **Wind** card drag **Strength** (how hard wind bends plants), **Gust size**, **Direction (degrees)**.
4. Press **Stop preview** to return the Scene view to the world's own wind.
5. In the **World** card press **Use in this world** to make the preset the starting weather. Expect "Weather set to (preset) in (subscene). Enter play to see presets blend."

If it goes wrong, the **World** card says why: "Open the world's subscene first." (press **Open subscene**), "The gameplay subscene ... has no WeatherAuthoring object", or "This scene has no gameplay subscene". The first two need a developer.

![Wind](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/24_look_tab_L2/wind.png)

### Job 6: Make a new biome from noise bands

1. Click **Look**. In the left list, under **Biomes**, press **New biome**.
2. Type a **Name**. For **Palette mode** the tool starts on **Use a palette**; choose **Use a palette** (shares the palette) or **Copy a palette** (makes a new palette this biome owns). Pick the **Palette**. The dropdown lists every palette asset in the project and starts on the first in name order. Pick the palette whose ground textures you want this biome to wear; a palette needs a texture on each ground row it uses (the green line on the Look tab says if one is missing).
3. Press **Create biome**. A new biome already starts with three bands: Dirt up to 25%, Grass up to 70%, Forest to 100%. If the name is empty you get "Give the biome a name first."
4. Click the new biome in the list. Skip the rest of this sentence for a biome made here, since it already has bands. An older biome with no bands says "This biome uses its ground mix" with a **Use noise bands** button (see the [farmland capture](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/25_look_tab_biomes/biome_farmland.png)). Pressing it gives the same three starting bands. A **band** is one share of the noise range. Each band makes one thing on the ground.
5. In the **Noise** card, the picture shows the bands from above over 200 m. Sliders:
   - **Patch size (m)**: how wide one patch of a band is, in metres (5 to 300).
   - **Stretch across** and **Stretch along**: make patches wider or longer (0.25 to 4 each).
   - **Detail layers**: how many layers of finer detail (1 to 5).
   - **Roughness**: how rough the patch edges are (0.1 to 0.9).
   - **Seed offset**: shifts the pattern (0 to 99).
6. In the **Bands** card drag the white handles on the bar to change how much ground each band gets.
7. For each band pick what it makes in its dropdown: a ground layer (shown with its plant) or **Raised ground**. A choice like "Stone (Flowers)" is that ground layer plus the plant the palette grows on it, so a band picks ground and plant together. **Raised ground** is ground lifted to the height you type in metres in the box beside the dropdown.
8. **Add band** splits the widest band. The trash button removes a band; its neighbour takes the space.
9. First save your open scene (Ctrl+S) and the project (File > Save Project). The test refuses with "Save your scene first." while any open scene has unsaved changes (give an untitled scene a name when you save it), and biome edits are only marked changed until the project is saved. Then in the **Test** card press **Test this biome**. The first test takes about 40 s, a reroll about 20 s. Press **Reroll** to build again with a new seed. The line says "Built." when done.
10. The test builds a 3 x 3 tile world of only this biome and opens it in place of the scene you had open: `Assets/Scenes/_BiomeTest.unity`. The Scene view frames the whole 300 m by 300 m area. There is nothing to edit there: look around in the Scene view or press Play. To go back, double-click your own world scene in the Project window.
11. The biome asset is created and saved when you press **Create biome**; later edits are saved with the project. Its chip appears in the **World** tab strip (Job 7) once the World tab redraws (click another tab and back). The Test card also says "No test world built yet." or "The test world is out of date." after you edit.

A finished test looks like the [meadow example in play](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/25_look_tab_biomes/testworld_play_4.png).

If it goes wrong: "Save your scene first." means the scene currently open has unsaved changes. Save it with Ctrl+S and press again. "Leave Play mode first." means stop Play mode.

![Biome bands](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/25_look_tab_biomes/biome_meadow_bands.png)

### Job 7: Sketch a small world on the canvas

1. Open a world scene (see "Where a world comes from"). To start a small world from scratch, open any scene, click **World** and press **Create tile...** to make the first tile. A small window "Create Terrain Tile" asks for **Tile (x, z)** (it starts on a free cell next to an existing tile, or 0, 0) and **Fill** (it starts on Grass); press **Create Tile**. The new tile is open and selected, so **Create Region** on the **Generate** tab can use it. Every other map cell is **Empty** with no biome. Paint reaches any cell of the 30 x 30 map, next to a tile or not. Click **World**. The strip above the map lists a chip for every biome, including the ones you made on the **Look** tab (Job 6). Click one.
2. Below it choose **Paint**. To change the biome of one existing tile the order is: click the chip, **Paint** over its cell, switch to **Select**, drag a box over that cell, press **Reroll** (step 5). Drag over cells of the map. The cells take the biome colour and the status says "Painted N cells". Painting only records the biome on the map. A cell that already has a tile keeps its tile until you **Reroll** it. With no chip picked you get "Pick a biome first". Locked cells are skipped.
3. Choose **Select**. Drag a box over cells. Hold Shift to add to the selection. The line under the map says "N selected".
4. Press **Generate**. This is the **Generate** button on the World tab, not the **Generate** tab (see below the steps). It creates and fills a tile for each painted cell that has no tile yet, for the selection or, with nothing selected, for the whole world. Each tile is saved as it is made. Nine tiles take a few minutes, because it also sets up grass at the end. A procedural region is a Terrain Region object in an open scene whose mode is not **Hand**, that has a generation profile, and whose box covers the tile's centre. `Create Random World` and `Create Test World` make one. In another scene make one on the **Generate** tab: press **Create Region** (it boxes 300 m around the open tile, so open a tile first), then pick a **Profile** on the region card; for a first world pick `RandomWorldGeneration` (`Assets/Terrain/RandomWorld/RandomWorldGeneration.asset`), the profile the random world builder makes. A 3 by 3 world is nine neighbouring cells, painted by dragging across them. A painted cell outside every such box is skipped and counted in the status. A progress bar named "Terrain world" counts the tiles. It is done when the bar goes and the status line says "Generated N tiles, N skipped (no procedural region)". With nothing painted: "Nothing to generate: paint a biome on empty cells first".
5. Press **Reroll** to give the selected tiles that already exist a new seed and rebuild them, one at a time. Reroll takes the biome painted on the cell at that moment, so paint first, then select, then Reroll. It regenerates the whole tile: heights, ground, border, water, roads re-baked over the new ground, grass cover, props and decals. Roads and rivers keep their path and seam points. Each tile is saved. One tile took about 6.8 s on the dev PC. Locked and hand-authored tiles are skipped and named. The status says "Rerolled N tiles in X s".
6. Select cells and press **Lock** to keep them out of Paint and Reroll. **Unlock** allows them again. With nothing selected: "Select cells first".
7. Choose **Open**. Click a tile to open it. Click a green plus to create a new empty tile there (the plus cells touch existing tiles). Double-click a tile in **Open** or **Select** mode to open it and its eight neighbours and frame the Scene view on it. Double-click does nothing in **Paint** or on an empty cell.

If it goes wrong: a red "Over budget: ..." line names tiles over their limit.

The World tab's **Generate** button fills painted cells that have no tile, and this job uses it. The separate **Generate** tab fills the tiles of one Terrain Region from its profile (**Generate Region**), previews heights on one tile, and builds a whole new random world (**Build World**). Job 7 uses it only to make a region.

### Job 8: Draw a rail line

1. Click **Roads**. At the top choose **Rail** (the other choice is **Roads**).
2. Press **New Rail**. The empty card says: add a rail, then click its line in the Scene view to add points.
3. In the **Rail** card **Profile** is filled with the standard rail profile for you; change it only to use another. Set **Priority** (higher wins where rails overlap).
4. In the Scene view click along the line to add points. The card shows length and point count.
5. Read **Constraints**. Green "Grade and curves are within the profile limits" is good. Red lines say "Too steep for N m from N m: X% against Y%" or "Too tight from N m: radius X m against Y m". Move points until they clear.
6. Other lines: "Viaduct for N m from N m" and "Level crossing at x N z N" appear on their own.
   A rail over a pond or river becomes a viaduct by itself: the deck runs straight from bank to bank. "This rail runs into a cliff N m high at N m; move the line or add a ramp" means the line meets a plateau wall; the track stops at the wall until you move it.
7. Trees placed before the rail stay on the track until you press **Regenerate** on the **Props** tab for that tile.
8. **Rebake all roads** (Actions card) rebakes every tile under a road or rail. **Delete rail** removes it after a confirm.

If it goes wrong: "Pick a rail profile to check grade and curves" means the profile is empty.

![Roads tab](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/60_final_tabs_760/roads.png)

### Job 9: Give two ground types their own edge

The drawn edge where one ground meets another comes from the upper ground: every stone edge looks the same whatever lies under it. A pair gives one meeting its own edge, for example stone over grass.

1. Open the world scene. Click **Look**, then the row **Edge pairs**.
2. The first time it says "No pair table". Press **Create pair table**. (If it says "No lighting bridge", the scene has no terrain lighting object; use a world made by the tool.)
3. In **Pair 1** set **Over** to the meeting you want. **Over** is one dropdown whose entries name both grounds, for example "Stone over Grass". The upper ground is the one drawn on top, in this order: Dirt, Grass, Forest, Stone. So "Stone over Grass" exists and "Grass over Stone" does not.
4. Press **Save template**. Two files appear in `Assets/Textures/Terrain/EdgeTiles/<Upper>Over<Lower>/`:
   `T_EdgeDrawn_<Upper>Over<Lower>.png` is the sheet you draw on. `T_EdgeGuide_16Case.png` is a labelled picture of the sixteen cells; it is only for reading.
5. Draw on the drawn sheet. It is 1024 x 1024, 4 cells by 4 cells of 256 pixels, and the template starts as a flat mid grey. The ground's real colour comes from the ground texture, not from the sheet; the sheet only gives the shape and the ink. In each cell, paint where the upper ground covers and leave the rest fully transparent. Use one flat fill colour; anything darker than the fill becomes the ink line. Do not leave notes or guides on this sheet: anything that is not transparent becomes ground.
6. Drag the drawn sheet into **Atlas**. The tool bakes it and shows the baked file in the field. If the sheet is wrong it says why ("Case 0 (top-left cell of the sheet) must be empty", "the sheet must be square").
7. After changing the drawing, press **Bake again**. To check the edge, look in the Scene view at a place where the two grounds meet. Edit mode shows it without Play, because the scene's terrain lighting object is set to run in edit mode; keep the Unity window focused, since an unfocused Editor does not update it.
8. To switch a pair off, set **Over** to **Off**. A world can have three pairs.

To paint ground so it lines up with the drawn edges, tick **Snap to 2 m edge cells** on the **Paint** tab.

![Edge pairs](../../Assets/_Vault/Tasks/Captures/TerrainWorkbench_2026-12-05/92_edge_pairs_ui/b_one_pair/look.png)

## 4. What the tool does for you

- A new feature (**Features** tab) starts **Live**: it moves as one and is shown as a preview. It is baked into the tiles by its **Bake** button, when you select something else, before Play and before a scene is saved. **Edit points** (key P) lets you move, delete or add single placements.
- Grass in a built world comes from the tile subscenes. There is nothing to do by hand.

- Import settings (compression, mips, repeat, colour or data) come from the folder the image is in. Nobody sets them by hand. Plant sprites in `PlantCards/` and `PlantAccents/` also become Sprites (Single, 100 pixels per unit).
- Ground images are combined into baked arrays and atlases under `Assets/Textures/Terrain/_Baked/`. Never edit those.
- A source image change marks its bake set out of date. The green line says so and **Fix** rebuilds it.
- Every slot checks size, tiling, transparency and folder, and says the problem in plain words with the fix.
- Edits to a palette reach open tiles at once and closed tiles through **Update look on N tiles**.

Where the art goes and the size of every slot: [ArtContract.md](ArtContract.md).

## 5. Not in the tool yet

Confirmed from the code:

- The template button is an unlabelled disk icon under the file name in every texture slot. There is no text "Save template".
- The Look tab has no **Bake** button and no **Stale** or **Baked** badge. They are in the bake set's Inspector: select the set asset under `Assets/Textures/Terrain/_BakeSets/`. The Look tab's green line shows "N bake sets are out of date" with **Fix**, which rebuilds them.
- The drawn cliff wall art (`CliffFaceStrip`, `CliffFormation`, 2048 x 1024 and 4096 x 2048) has no slot on the Look tab. The **Cliff** row only takes the 1024 x 1024 slope fill. Swap the wall art as `Docs/Terrain/MovableCliffsArtSwapGuide.md` says.
- The Wind card gives no button to add a missing weather object; it only explains the problem.
- A plant sprite dropped from outside `PlantCards/` and `PlantAccents/` adds nothing when it is not imported as a Sprite, with no message.
- There is no way to paint and generate tiles in a scene that has no Terrain Region with a profile; make the region on the **Generate** tab first.
- Edge pairs belong to the scene, not to the palette: a new world starts with none. The **Atlas** field shows the baked file, not your drawn sheet; **Bake again** remembers the sheet.
- **Snap to 2 m edge cells** rounds the brush to the grid, but the drawn edges wander about a metre off the grid on purpose, so a snapped stroke is close to an edge piece, not exact.
- Speckle clean-up for generated ground (no single-cell islands, a buffer between two grounds that should not touch) has no button: a developer sets the clean-up table on the generation profile.

For developers: `Stitch Punk > Terrain > Dev > Art Slot Preview` shows a bake set with its **Bake** button outside the Inspector. A designer does not need it.
