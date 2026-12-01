# World generation: handoff after the unattended night run (2026-11-29)

Supersedes `Archive/Prompt_WorldGeneration_NextSteps.md` (steps 1 and 2 are done). Captures: `Tasks/Captures/WorldGen_2026-11-29/`.

## Built
- **Generators** (`f74e2791`): `TerrainWorldLandformPlanner` (mesas, tiers, low plateaus, shelves, ponds, ramps at 2.5 m run per metre), river traced to the world's edge with its own valley (`TerrainGenerationProfile.riverValleys`), rock banks as `TerrainRiverBankChannel` plateaus that follow the river and stop either side of a road, `TerrainPlateau.paintsTop / topLayer` (compositor pass), scatter kept out of water, off ramps and away from cliffs.
- **RandomWorld** rebuilt 5 x 5, seed 20261132 (`TerrainRandomWorldBuilder.BuildRandomWorld(5, 20261132)`, about 5 minutes). Scene and tiles are regenerated output, left uncommitted.
- **Plateau brush** (Terraces tab): drag raises a plateau object, start on a plateau to grow it, Shift+drag carves (a cut through makes two objects), start on the selected plateau's top to stack one. Pure tracer `TerrainPlateauFootprint` (tested), scene commands `TerrainPlateauBrushCommands` (Undo works). Driven through the command only: **the mouse gesture itself has not been tried by hand**.
- Plateau outline cache: tile field build 450 ms -> 2 ms. Wall tiles still take 190-380 ms of mesh build against the 150 ms budget; a full one-tile rebuild is 0.3-0.85 s.
- `Tools/devloop/unity_native_dialogs.ps1`: sees and answers "Scene(s) Have Been Modified", which `unity_dialogs.ps1` misses.

## Not done / found
- Ramp sides, narrow river-bank rock band, foot mound seams: untouched (accepted-look code, needs your eyes).
- The palette's Stone layer is paving, so mountains read as cobbles. Needs a rock fill.
- Tree cards draw a black rectangle in captures (an outline pass on the card quad); not from this work.
- Fixed after the first note: a pond's water now follows its hollow when moved or reshaped, and a brush stroke clears unlocked trees it covers. Full EditMode suite: 374 of 374.
- Docs are written: `Memories/Code/Terrain.md` ("World generation") and ledger entry 39.

## Questions before going further on step 3
1. Plateau tools: the handles (move, raise, reshape) want the same left-drag the brush uses. Separate modes on one tab, a modifier key, or handles only on the selected plateau? And which handles first (move, raise, reshape points, ramps)? Should the tab be renamed Plateaus and replace Terraces in the rail? Height snaps (0.7 / 3 / 6 / 9 m)?
2. Biomes: is the flat-vector EdgeMock palette the base for every biome, and which three biomes first?
3. World canvas: one cell per 100 m tile as the spec says, and should Generate keep locked objects by default?

## Owner answers (2026-11-30, after testing RandomWorld and the brush)

**Order of work:** (1) tidy: PaintedGround folder split into Shaders/Textures/Materials/Terrain, old specs, worktrees [done 2026-11-30]; (2) the fixes below; (3) handles, biomes, canvas.

**Fixes from the test pass**
- River: one stretch coming down the mountain has no water. Fix.
- Ramp sides: fix (rim cap, streaks).
- Ramps that run ALONG the side of a plateau (hugging the wall) will be the common kind. Build them and show them.
- Roads must not build level land over a river. No automatic crossing; the owner places bridges by hand.

**Plateau brush**
- Height is measured from the ground, not from what is under the stroke. The sculpted ground (a hill included) is the base. A stroke only raises a spot if the brush height is higher than what is there; same or lower changes nothing there.
- Negative height digs down (pits, basements).
- Height is free, no snapping. Selecting a plateau's top should let the owner raise and lower it easily.
- Owner could not work out how to edit or delete a plateau after drawing it. Handles show on the selected plateau, the brush paints elsewhere; first handles: outline points, height, ramp position and width. Delete must be obvious.
- The brush may edit river channels and ponds.
- Rename the tab to Plateaus: not answered, assumed yes ("go with your recs").

**Biomes**
- Each biome has its own palette. Making a biome must be easy: its textures, and a list of spawnables with a frequency each.
- First three: Farmland (mostly grass fields, pockets of trees, pockets of yellow wheat ground, maybe its own tree set), Forest (what generation makes today, more spawnables), Grassland (an occasional tree, ponds).
- Placed both by hand on the map and by the seed.
- Ground between two biomes uses the texture edge transitions. A cliff face that spans two biomes gets a soft blur between the two rock looks.

**World canvas**
- One cell per 100 m tile (cameras zoom far in and far out; go finer only if it measures faster).
- A grid. Paint biomes, drop mountains, rivers, camp, locations, Generate.
- Click a tile to jump the editor to it with its 3 x 3 neighbours open.
- Reroll selected tiles; regenerate per tile with multi-select. Locked objects survive by default.
- World size is not fixed: add empty tiles around the world, select tiles and move them.
