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
