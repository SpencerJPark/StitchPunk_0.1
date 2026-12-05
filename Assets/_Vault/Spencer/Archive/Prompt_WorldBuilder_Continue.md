# Prompt: continue the World Builder spec (finish step 4: B7, then step 5)

Paste this into a new session.

---

Continue `Assets/_Vault/Tasks/Plans/WorldBuilder_System.md`. Steps 1 to 3 are done and step 4 is built through B6 on main (2026-12-01).
Read the spec's Log at the bottom first, then `Assets/_Vault/Memories/Code/Terrain.md`, section "Biomes".

## Where things stand

- Biomes exist: `TerrainBiome` assets (Forest, Grassland, Farmland) in `Assets/Terrain/Biomes/`, a fifth ground layer (`Special1`, the
  wheat, laid as straight-edged fields), `TerrainBiomeLookup.BiomeAt`, per-biome ground, landforms and scatter, a biome border drawn
  inside a tile, and a cliff tint per biome that blends across the border (B6).
- They are tried in `Assets/Scenes/BiomeWorld.unity` (`TerrainRandomWorldBuilder.BuildBiomeWorld(3, 20261132)`, 70 to 100 s). That scene
  and `Assets/Terrain/BiomeWorld` are NOT committed, and hold a test mesa (`BorderTestMesa`) on the Forest / Farmland border.
- My answers so far: Grassland, Forest and the border are accepted; the border stays a recolour; RandomWorld is not rebuilt (every
  world scene is throwaway, but do not commit or discard any world's assets or `Assets/Terrain/Strategic` without asking me); cliff
  colours per biome are placeholders.

## Ask me first (not answered yet)

1. Farmland is now a patchwork of crop strips (rows drawn on the wheat only) and stone walls, aimed at `Tasks/References/Farm.png` (captures 34 to 37 in
   `Tasks/Captures/WorldBuilder_2026-12-01/`). Close enough for now? Rows that turn with each field wait for the grass and crop plants work.
2. The cliff tint across a border (captures 32, 33, or look at `BorderTestMesa` in BiomeWorld): is the blend right, and what rock colour
   should Grassland and Farmland have? The two tints are placeholders (`cliffTint` on each biome asset).
3. Walking off a plateau edge and the zoomed-out view in Play mode: did both fixes hold? (Still not checked.)

## Then build, in this order

- Anything I report from the questions above.
- B7: "New biome" in the Generate tab: list on the left, detail on the right, name it, pick or duplicate a palette, pick the cliff
  tint, drag spawnables in with a frequency slider each, and a 100 m preview tile that regenerates.
- Known gaps from the log worth closing on the way: the thin black box round every tree card in captures; the far view shows one
  biome on a border tile and no cliff tint; a wheat spawnable once a prefab exists; the Paint tab's fifth row label and its capture.
- Then step 5 (world canvas), starting with C1.

## How to work

- Work directly in the session, keep Unity open, show me captures (above and low side) after each step. Subagents for small,
  two-file tasks are fine (`worker` / `verifier`); they never touch Unity.
- The Edges2 cliff look is the standard. Do not restyle it.
- Editor UI follows `Docs/AnimationToolkit/EditorStyleGuide.md`: before and after captures of every affected tab at the wide and the
  narrow docked width, audited by rule id.
- Commit after each numbered step with the full EditMode suite green (1349 at the last run). Check `git diff --cached` before every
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
- The wall is drawn from a compacted copy of the tile mesh's second submesh; a new vertex attribute must be copied there by hand.
- A real cliff tint on the dark rock is easy to miss in a capture: write a loud colour into the `TerraceWalls` mesh to prove the path.
