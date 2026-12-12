---
status: briefs for the fourth sitting of the Terrain Workbench run (2026-12-06). One section per spec lead.
parent: Archive/Specs/TerrainWorkbench_Run.md (rules in its section 2 apply), ledger Archive/Specs/TerrainWorkbench_Run_Ledger.md
---

# Terrain Workbench, fourth sitting: lead briefs

Rules for every lead (from the run spec, section 2):
- Tier: you are a Sonnet spec lead in your own worktree. Workers and verifiers are Sonnet (Haiku only for greps). State the tier in every prompt you write.
- No Unity MCP. The director (trunk session) is the only one who touches the Editor. You compile with
  `python Tools/devloop/devloop.py gate game` and ask the broker for fixtures.
- Touch only the files your section owns. A file outside it: stop and report it as "needs the director".
- No owner questions. Where something is open, take the default written here, and list it in your report under
  "decided in place of an owner call".
- Project rules: no `var`, no single-letter names, no `.Run()`; verify Unity API in `Library/PackageCache`.
  Tests only for real logic; revert the fix to watch a test fail or delete the test.
- Read `Vault/Code/Terrain.md` sections named in your brief before editing (grep the heading, read that part only; the file is 425 lines).
- Never regenerate the Rim or Foot sets. No feature `OnValidate` may bypass `TerrainRebakeGate.ShouldRaiseForValidate`.
- A branch that ADDS a shader file leaves the gate broker stuck: say so in your report so the director gates by hand.
- Report (60 lines or fewer): what was built, files, fixtures (names + how each was seen to fail), what the director must
  do in the Editor to see it (exact static method calls or clicks, which scene), what is not done.

## Lead `tw-b2`: ground edge tiles (Track B2)

Spec: `Archive/Specs/TerrainEdgeTiles_System.md`, sections 1 to 7 (ground half, P1 to P6). Phase T (section 8) is DEAD: do not read or build it.

**First task, before any code: a truth pass (one verifier).** The spec is from 2026-11-25 and code has moved. Already in the
project, in another form: the global keyword `_GROUND_EDGE_TILES` set by `TerrainLightingBridge`, a 16-case edge lattice in
`PaintedGround` that reads dual-grid corners from the splat SDF (`_GroundEdgeTileAtlasB`, `_GroundEdgeWarp`), a biome border drawn
with the same 16-case set (`_GROUND_BIOME_BORDER`), `Vault/Reference/Terrain/TerrainEdgeTileGuide.md` and two templates. Map each of P1 to
P6 to "exists / exists differently / missing" by grepping the names in section 4 of the spec and the names above. Then build
only what is missing, on top of what exists. Do NOT replace the working shader path with the spec's `Load`-based corner texture
unless the truth pass shows the pair override (ET-D6) cannot be done on the existing path; a look change to `Edges2` is a failure.

What the run needs from B2, in value order:
1. **Pair overrides** (ET-D5, ET-D6, E4): grass over stone can use a different edge set from grass over dirt. Sets are bake
   sets under the art contract (`Editor/Terrain/Art/TerrainBakeSet*`, packed-array row of `Vault/Reference/Terrain/ArtContract.md`): separate
   source PNGs per piece, the tool bakes. A template writer for a set (`TerrainArtTemplateWriter` is the existing home).
2. **Corner cleanup** (ET-D4, ET-D7): no single-corner speckle, no rings, adjacency buffer rule; pure, in Utils, with fixtures
   (island removed, painted island kept, forbidden pair gets a buffer).
3. **Corner vote + seam equality** (ET-D1 to D3) only if the truth pass shows the existing path has no corner data to clean.
4. **Snap brush** (ET-D11) in the Paint panel: built to `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md` (R01 to R22); the director captures it.
5. P6 cost check is the director's (Editor).

Owns: edge tile files (new `Data/Terrain/TerrainEdgeTile*`, `Utils/Terrain/TerrainEdge*`, `Editor/Terrain/EdgeTiles/`), the edge
tile block of `PaintedGround.shader` / `PaintedGroundCore.hlsl`, `TerrainCompositor.cs` (keep the 6-argument `CompositeTexels`
overload working), the Paint panel file for the brush mode. One field on `TerrainPalette` (`edgeTable`) is allowed.
Does not own: `TerrainBiomeBorderBaker`, the generator, rail, grass.
Read in `Terrain.md`: "Edge tiles", "Biomes", "Biome gaps", and the traps mentioning `_GroundEdgeWarp` and "Ground uv2/uv3 are NOT distance fields".

## Lead `tw-border`: a biome border must not end on the tile line

Seen in BiomeWorld (`Captures/TerrainWorkbench_2026-12-05/87_biomeworld_rebuilt/`, ledger entry 9 addendum): the ground
texture now crosses a biome border to the lobed line, and plants pick their palette per cell (biome slot in the cover byte), but
the far view still shows farmland ending on a straight tile edge. Two known causes, both "decided per tile somewhere":
1. A raised **band plateau** (a biome band's outcome "raised ground", `TerrainBiome.noiseStacks` / `TerrainBiomeBands`) is cut at
   the tile line. Find where band plateaus are planned or stamped per tile and make them follow the warped biome border
   (`TerrainBiomeLookup.BiomeAt` at the world position), so a plateau continues across a tile seam while the biome does.
2. **Wheat needs Special 1 ground** and the neighbour tile's base mask has none: `GenerateBaseMask` takes each texel's rules from
   its biome, but check that a texel across the tile line that lies in the farmland biome really gets farmland's layers
   (Special 1 included) and that the tile's material can draw it (`_GROUND_SPECIAL1` is on only when the tile's own palette has
   the slot; under `_GROUND_BIOME_BORDER` the other palette's array is drawn). Then the cover bake must grow the neighbour
   biome's Special 1 plant there (`GrassCoverGridBaker.BakeFromSampler`, biome slot).
Also in scope: the hand-painted camp tile (0,0) meets its neighbours on a straight line; if a cheap, safe fix exists (the camp
stamp fades into the generated mask over its last metres), do it; otherwise report why not.

Prove by fixture where it is logic (a band plateau outline sampled both sides of a tile seam agrees; a farmland texel in a
neighbour-palette tile yields a wheat cover cell with the right biome slot). The director rebuilds BiomeWorld and captures.
Owns: `TerrainBiome*`, `TerrainBiomeGroundRules`, `TerrainBiomeBorderBaker`, the generator's ground rules and landform planner
(`TerrainGenerateTool`, `TerrainProceduralGenerator`, `TerrainWorldLandformPlanner`), `GrassCoverGridBaker`.
Does not own: `PaintedGround.shader` (lead tw-b2 is editing its edge tile block; if you need a shader change, report it as
"needs the director" with the exact lines), `TerrainCompositor.cs`, rail.
Read in `Terrain.md`: "Biomes", "Biome gaps", "Grass and weather in a world scene" (the tw-b3d line), "Terrain Workbench run".

## Lead `tw-rail3`: rail finish and small build debts

Rail (ledger entry 9 and its addendum):
1. **Viaduct deck over water follows the channel pit.** The over-water run is now a viaduct span with a 6 m dry pad, but the deck
   height is unsmoothed across the span. The deck must run straight (linear) between the two pad heights. Fixture.
2. **Rail strips and sleepers share the dirt-track bed material.** Give `RailProfile_Standard` its own materials through the
   profile (steel strip, timber sleeper; flat colours through the existing `Painted/Ribbon` shader, no new shader file) and have
   `TerrainRailProfileAssets.LoadOrCreateDefault()` create them.
3. **A rail meeting a plateau wall is carved straight through.** Decided in place of an owner call: refuse, in plain words, like
   the existing too-steep / too-tight checks in `TerrainRailConstraints` ("this rail runs into a cliff 6 m high at 120 m; move
   the line or add a ramp"), shown on the Rail card; the bake skips the carve inside the wall instead of cutting it. Fixture.

Small debts (same lead, separate commits):
4. Build log `BC7 ... not valid with texture type 'Default'` once per generated tile
   (`TerrainSplatCodec.StampSignedDistanceFieldImportSettings`): find the cause, fix it without changing what the SDF imports as (the
   SDF must stay BC7; DXT breaks it).
5. No `TerrainDecalSet` asset exists, so generated worlds and canvas rerolls place no decals: add a
   `LoadOrCreateDefault` that builds the default set from the rows the code already carries (see "Decals and scatter" in
   `Terrain.md`), and use it where a build or reroll finds none.
6. `Create Test World` and the world canvas `Generate` do not end with the grass set-up that Create Random World, BiomeWorld and
   "Test this biome" got in entry 9 (per-tile palettes, cover bake, subscene migration). Make them call the same end step.

Owns: rail files under `Editor/Terrain/Features/` and `Data/Terrain/` (rail), `TerrainRailCard`, `TerrainSplatCodec` (import stamp
only), decal set assets code, `TerrainTestWorldBuilder`, `TerrainWorldCanvasActions`.
Does not own: `TerrainRoadBaker` beyond the rail carve call it already has, shaders, the generator's ground rules, `GrassCoverGridBaker`.
Read in `Terrain.md`: "Roads (P5)", "Ribbon roads", "Decals and scatter", "World canvas", the "Rail" line of "Terrain Workbench run".
