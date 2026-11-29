Fix the texture transitions in the three edge recreation scenes (Movable Cliffs look round 17, spec `Assets/_Vault/Tasks/Plans/MovableCliffs_System.md`). This round has one job. Sixteen rounds got the shapes and values close, but wherever two ground textures meet, the capture shows a knife-cut polygon line. The owner's words: "the texture edges are still very wrong. They do not have the texture edge tiles we made or the strips, so it is a harsh hard line where the textures transition." The last session got stuck on this, so this prompt changes the method as well as the target.

## What is wrong (open these before anything else)

- `Tasks/Captures/MovableCliffs_LookRound16_2026-11-29/crop_edges3_sand_right_round16.png`: the reference sand ends in a torn, ragged edge, then dark wet rock, then the shelf. The capture's sand is a flat sheet cut by straight segments with a thin ink line, and the rock beside it is hard-edged polygons.
- `crop_edges1_foot_round16.png`: the reference foot is soft dabs thinning into the lower ground. The capture has cobble patches and snow wedges sliced along straight lines.
- The three `sheet_edgesN_round16.png` files in the same folder, and the references `Tasks/References/Edges1-3.png`.
- What the authored art looks like when it does draw: `Assets/PaintedGround/Textures/EdgeTiles/T_EdgeAtlas_*.png` (the 16-case dual-grid sets from `TerrainEdgeTiles_System.md`) and `Assets/PaintedGround/Textures/EdgeBands/EdgeBand_Slab.png`, `EdgeBand_Talus.png`, `EdgeBand_Mottle.png` (the round 12 rim and foot bands, which I take to be "the strips"; if the owner meant something else, the phase 0 capture will show it).

## The lead (read from the code, not yet proven on screen)

`Assets/PaintedGround/Shaders/PaintedGround.shader` lines 516-550: `wallCutAmount` replaces the dual-grid edge-tile transition with a single hard `step(0.5, splat)` tap, and zeroes the tile's ink and rim, wherever a wall foot or rim is within 1.0-1.4 m. Round 6 added it to stop transitions straddling a wall (the Edges1 pale foot strip, the teal jut blobs, the Edges3 pale inner sand band).

In the recreation scenes nearly every paint boundary sits on a wall. The Edges3 sand is a plateau 6 cm above the water; the Edges1 snow and lower ground meet at the cliff; the Edges2 forest top meets the ground at the outcrop. So the tiles are switched off at exactly the boundaries the owner is looking at. All three scenes do have `edgeTilesEnabled: 1` and the three atlases on their `TerrainLightingBridge`, so this is probably not a missing keyword.

Two more things to check rather than assume:
- There are only three atlases (GrassOverDirt, ForestOverGrass, StoneOverDirt). Sand, snow and shelf reuse those layer slots, so even an uncut transition may draw grass-shaped art on a sand edge.
- The edge band (`_EdgeBand*`, drawn around line 718) is built from procedural dab masks. Find out whether its slab and talus textures are visible in a capture at all, or whether a later step paints over them.

## Why the last session got stuck, and the rule that replaces it

Every round tuned values or added another procedural mask (dabs, drift, bands, lobes) on top of the hard cut. Nobody checked whether the authored tiles reach the screen. So:

1. **Prove before fixing.** Phase 0 changes no look. It produces debug captures and a written cause.
2. **Two tries per approach.** If two attempts on one approach leave the boundary crop unchanged, stop, probe, and change the approach. Record why in the spec.
3. **Three capture rounds at most**, then write the report even if the result is marginal.
4. **Out of scope:** rock face courses, the Edges1 trough, moss lobes, pines, props, dapple, performance. Do not touch them even if they look wrong.

## Process (observer pattern, spec section 4)

You orchestrate and judge. You write no feature code beyond a one-line fix. Sonnet `worker` agents edit (two named files at most, line ranges and snippets pasted into the brief, `python Tools/devloop/devloop.py gate <assembly>` before reporting, stop editing at turn 30). Haiku `verifier` agents do greps and inventories; Sonnet `verifier` agents review diffs. Workers never touch Unity MCP. You run every Unity step and every capture. `ListAgents` first; a peer on main means a worktree. The Editor must be open (run `Tools/devloop/unity_focus.ps1` and `unity_dialogs.ps1` if it stalls).

Read once: the spec's section 8 entries for rounds 5, 6, 12 and 16, MC-L4 and MC-L12, section 6 (A4, A12), `TerrainEdgeTiles_System.md` sections 2-3, and the "Edge recreation captures" lines in `Assets/_Vault/Memories/Code/Terrain.md`.

### Phase 0: prove where the tiles are lost
One worker adds a debug mode to `PaintedGround.shader` (a material float, off by default) that tints three things flat: edge-tile coverage that survives to the final colour, `wallCutAmount`, and the edge band mask. Capture all three scenes with it on. From those captures, write down for each visible boundary which mechanism draws it today: tile, hard cut, band, or wall mesh. Append that to section 8 before any fix. If the lead above is wrong, the captures will say so; follow them, not this prompt.

### Phase 1: make the transition draw at a wall without straddling it
The round 5 bleed must not come back, so removing the cut is not the fix. The direction I would try first: keep the tile's ragged silhouette but make it one-sided at a wall. On the rim side, the upper layer's tile edge ends on the top; on the foot side, the lower layer's edge ends on the lower ground; neither crosses the wall line. That may mean taking the dual-grid corner taps from the pixel's own side of the wall, or offsetting the transition inward by the wall distance. Pick the mechanism after phase 0, and record the choice and the reason.

For boundaries with no wall (flat paint meets flat paint), confirm the tiles already draw. If they do not, that is a separate cause to find.

### Phase 2: the right art on the right pair
If sand, snow or shelf edges are drawing grass-shaped tile art, generate placeholder sets for those pairs with the existing tooling in `Tools/terrain_edge_mock/` (a worker runs it; the owner repaints later through `Docs/Terrain/TerrainEdgeTileGuide.md`). Then make the edge band's slab and talus textures actually read: for Edges3 the owner's rule is "the sand ends, then turns to rock, then has the rocky edge".

## Traps already paid for
- Recreation material values live in `EdgeRecreationScenes.ApplyRecreationMaterialValues`; never hand-set them on the material.
- Capture only through `EdgeRecreationCapture` (`OpenRecreation`, `RebuildAndPaint`, `Capture`). Edit-mode `Camera.Render` draws no ground. The first capture after a shader edit is black or flat cyan (async compile); take a warm-up capture.
- Wait for live baking after an open or rebuild. Revert `Assets/Terrain/Strategic` after any recreation build.
- The spec says the ground's wall reach is 3.0 m with shader validity 2.95, but the cut code tests `< 1.45`. Check which is live before reasoning about distances.
- Never regenerate the Rim/Foot sets. `PaintedGround` is shared with the game, so capture RandomWorld once before and once after.

## Done means
- Folder `Tasks/Captures/MovableCliffs_LookRound17_<date>/`: the phase 0 debug captures, three sheets (reference left, capture right), and a reference-beside-capture crop of every texture boundary (Edges3 sand left, right and shelf; Edges1 rim and foot; Edges2 rim, foot and bank).
- In every boundary crop: no straight polygon run longer than about 1 m along a texture transition, the tile or band art recognisable against its source texture, and none of the round 5 bleeds (Edges1 pale foot strip, jut blobs, Edges3 pale inner sand band).
- The RandomWorld before and after pair shows no new artefact.
- A harsh verdict on A4 and A12 appended to section 8, with the cause found in phase 0 stated first. If it is still marginal after three rounds, say so and name the next lead.
- Touched terrain fixtures green, `Terrain.md` updated with any new trap, the memory note updated, commit with explicit paths and push.
