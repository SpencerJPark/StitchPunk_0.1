# Prompt: continue the World Builder spec (finish step 4: B6, B7)

Paste this into a new session.

---

Continue `Assets/_Vault/Tasks/Plans/WorldBuilder_System.md`. Steps 1 to 3 are done and step 4 is built through B5 on main (last code
commit `798100ef`, 2026-12-01). Read the spec's Log at the bottom first, then `Assets/_Vault/Memories/Code/Terrain.md`, section "Biomes".

## Where things stand

- Biomes exist: `TerrainBiome` assets (Forest, Grassland, Farmland) in `Assets/Terrain/Biomes/`, a fifth ground layer (`Special1`, the
  wheat), `TerrainBiomeLookup.BiomeAt`, per-biome ground, landforms and scatter, and a biome border drawn inside a tile.
- They were tried in `Assets/Scenes/BiomeWorld.unity` (`TerrainRandomWorldBuilder.BuildBiomeWorld(3, 20261132)`, about 100 s). That scene
  and `Assets/Terrain/BiomeWorld` are NOT committed. RandomWorld has no biomes: rebuilding it deletes my hand-made pit. Do not rebuild
  RandomWorld, and do not commit or discard any world's assets or `Assets/Terrain/Strategic`, without asking me.

## Ask me first (not answered yet)

1. Look at BiomeWorld and captures 21, 25, 26 in `Tasks/Captures/WorldBuilder_2026-12-01/`: are the three biomes and the border right?
   What should change (ground shares, tree density, ponds, border width)?
2. A border is drawn as the tile's own texture recoloured to the other biome's average colour, not the other biome's real texture
   (cheap on Switch: no second texture set). Is that good enough, or do I want the real texture on both sides?
3. May RandomWorld be rebuilt with biomes (my pit is lost), or do biomes stay in BiomeWorld until the canvas (phase 4) can regenerate
   single tiles?
4. Walking off a plateau edge and the zoomed-out view in Play mode: did both fixes hold? (Still not checked.)
5. B6 needs a cliff texture per biome to blend between; all three palettes share one today. Do I supply them, or should placeholders be
   made?

## Then build, in this order

- Anything I report from question 1.
- B6: the wall mesh carries the biome blend weight per vertex and the cliff shader blends two biomes' cliff textures over the 24 m band.
  Geometry does not change. Open the reference images named in the Terrain note before touching the cliff shader; judge by a rim zoom
  from above and a low side camera against Edges2.
- B7: "New biome" in the Generate tab: list on the left, detail on the right, name it, pick or duplicate a palette, drag spawnables in
  with a frequency slider each, and a 100 m preview tile that regenerates.
- Known gaps from the log worth closing on the way: the far view shows one biome on a border tile; a wheat spawnable once a prefab
  exists; the Paint tab's fifth row label and its capture.
- Then step 5 (world canvas), starting with C1.

## How to work

- Work directly in the session, keep Unity open, show me captures (above and low side) after each step. Subagents for small,
  two-file tasks are fine (`worker` / `verifier`); they never touch Unity.
- The Edges2 cliff look is the standard. Do not restyle it.
- Editor UI follows `Docs/AnimationToolkit/EditorStyleGuide.md`: before and after captures of every affected tab at the wide and the
  narrow docked width, audited by rule id.
- Commit after each numbered step with the full EditMode suite green (1347 at the last run). Check `git diff --cached` before every
  commit: I have Rive deletions staged that are not yours. Commit by explicit paths.
- Every new test gets a revert check: remove the fix, watch it fail, put it back. A test that cannot be made to fail is deleted.

## Traps met in the last session

- A `[Toggle(KEYWORD)]` float on a material must be set together with its keyword, or the inspector turns the keyword back off.
- `seed * 12.9898f` loses the low digits of a large seed; the biome lookup hashes with integers. The generator's own noise still uses
  the float idiom, so seeds 20261132 and 20261133 share their height noise.
- A cross-assembly "type does not exist" from the gate right after adding a file is a stale DLL: let Unity recompile, then gate again.
- Every recompile closes the tile subscenes. A capture taken in the same call that opens tiles, or with Unity unfocused, is empty sky;
  so is a camera above about 450 m.
- `execute_code` gives no answer when a call runs longer than about 30 s; store the result in `SessionState` and read it in a second call.
- The Windows "Quick settings" flyout can hold the foreground and make `Tools/devloop/unity_focus.ps1` report FOCUS REFUSED; Esc closes it.
- A background shell wait was killed when the machine ran low on memory during a world build. Keep waits short and in the foreground.
