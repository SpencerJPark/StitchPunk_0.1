# Prompt: world generation, next steps (written 2026-11-29)

Paste everything below the line into a new session.

---

We are building the world generator for Stitch Punk's terrain. The cliff look is finished and accepted; this session is about generation on top of it. Work directly in this session (no director / lead / worker tiers), keep Unity open, and show me captures as you go.

## Read first, in this order

1. `Assets/_Vault/Memories/Code/Terrain.md`, section "Cliff look: drawn block formation + transition strips" and the Traps list under it.
2. The last five entries of `Assets/_Vault/Tasks/Plans/WorldLook_Run_Ledger.md` (rules G-7, G-8 and what round 42 left open).
3. `Assets/_Vault/Tasks/Plans/WorldLook_WorldBuilder_Run.md` sections 6 and 7 (the phases after the look gate) and `Assets/_Vault/Tasks/Roadmap.md` section 7.
4. Look at these images before proposing anything: `Assets/_Vault/Tasks/References/Edges2ZoomOutline.png`, `wide-world.jpg`, and the accepted result `Assets/_Vault/Tasks/Captures/WorldLook_Round37/` plus the generated world `WorldLook_Round42/`. (If the round 37 folder is gone from disk, the same images are in git at commit `16b34a6e`: `git show 16b34a6e:Assets/_Vault/Tasks/Captures/WorldLook_Round37/Edges2_outcrop_closeup.png > <file>`.)

## The standard (accepted, do not restyle)

Edges2 at round 37 is the cliff standard. Every raised edge in a generated world must have all of this:

- Rock shape: broad upright blocks with a few cracks (`Tools/terrain_edge_mock/rock_block_formation.py`), one formation for every wall.
- One rock from the foot, up the wall and over the top. No separate lip or foot colour and no darkening. The foot mound is lit exactly like the wall face, so it is the wall's texture at the wall's brightness; only the top catches more light.
- The rock on top is the wall mesh carried over the rim (`TerrainSurfaceTileMeshBuilder.EmitRimCaps`), so wall and top cannot separate from any camera, and the wall's cracks cross the rim.
- At the foot, a mound in the same rock that thins onto the ground (`TerrainCliffTransitionStripBuilder`), ending in a drawn edge.
- Every transition is a drawn edge that follows the wall. Never a world grid, never per-pixel noise.
- Low steps (under about a metre: beaches, shelf edges, river banks) get the same rock-over-the-rim cap with their own wider, uneven width.

How to judge any change: a zoomed crop from above next to the reference, AND a low side camera. A wide frame or a metric hides exactly what matters. Re-capture Edges2 after any generator change and compare with round 37.

## What already works in a generated scene (`WideWorld`, round 42)

- Cliffs, stacked tiers and low plateaus carry the standard.
- Rivers: `TerrainRiverBankOutline.Build` traces a channel along the spline; a negative-height plateau from that outline gives rock banks. The river must use a profile that carves nothing (`bedDepthMetres` below zero, `bankSlopeMetres` 0), its water level set below the ground, and a negative bank margin so the water ribbon runs under both banks.
- Ponds: a hollow plateau plus a `TerrainWaterBody` whose box covers the whole hollow (a smaller box shows as a square sheet).
- Ramps: run about 2.5 m per metre of rise, painted with the lower ground's fill, side walls get the foot mound.
- Ground-type edges: the edge-tile lattice is bent by slow world noise (`_GroundEdgeWarp`, a global, defaults in the shader), and paint boundaries should be laid out as long lobes, never ruled lines.

All of that lives in `WideWorldRecreationScene.cs` as scene setup. None of it is in the real generators yet.

## Known rough spots (not started)

- Ramp sides: no rock cap along the ramp's own edge, and the face texture streaks where the side wall tapers to nothing.
- River banks: the rock band on top is narrow; the water's foam squiggle and sandy band are the old water art.
- The foot mound is its own drawn strip, so the wall's cracks do not continue down onto it (they do continue over the top).
- A foot mound's drawn edge restarts at tile seams.
- Edges3: the wet-rock zone should be much wider than the cap; the cap's edge ticks read as grass on sand.
- `WideWorld` uses Edges2's palette, whose Dirt fill is dark blue; it needs a proper land palette.
- `RandomWorld`, `CampLoop` and `TerrainWorld` have not been rebuilt on any of this. Recreation tile assets are regenerated output and are left uncommitted.
- Tile build time has not been re-measured since the cap and the foot mound were added (budget 150 ms a tile).

## What I want next

1. Move the scene-setup rules above into the real generators (`TerrainRandomWorldBuilder`, `TerrainProceduralGenerator`, `TerrainWorldRecipeBuilder`) so a generated world gets rock-banked rivers, filled ponds, proper ramps and lobed ground edges without hand placement. Everything a generator makes stays an editable, lockable object.
2. Rebuild `RandomWorld` on it and show me wide and close captures.
3. Then the phases in the run spec, in this order unless I say otherwise: plateau tools (brush makes a plateau object, handles move / raise / reshape / stack), biomes (palette, cliff style, scatter, grade per biome), world canvas (paint cells with biomes, draw rivers and roads, Generate, then refine).

Before step 3, ask me what I want from each of those three; I have more to say about them than the spec records.

## Working notes that cost time last session

- An unfocused Editor does not tick: run `Tools/devloop/unity_dialogs.ps1` then `Tools/devloop/unity_focus.ps1` before every capture and after every queued rebuild, or the capture is empty sky.
- A tile rebuild outlasts `execute_code`'s timeout: queue it with `EditorApplication.delayCall`, store the result in `SessionState`, poll.
- Captures: `EdgeRecreationCapture.OpenRecreation(n)` / `RebuildAndPaint(n)` / `Capture(...)`, `WideWorldRecreationScene.Open()` / `RelayoutOpenScene()` / `RebuildAndPaint()`; take a small warm-up capture first; move the `RecreationCamera` for a low side view and put it back.
- Ground and wall shaders are drawn by Entities Graphics: a material property declared outside `UnityPerMaterial` turns every tile pink with no shader error. Check the Editor log for "not SRP Batcher compatible".
- A gate error naming a member that exists in a sibling assembly means a stale DLL: let the Editor recompile.
- Fixtures to run after any wall mesh change: `TerrainSurfaceTileMeshBuilderTests`, `TerrainRockReliefMapTests` (26 tests).
