# Prompt: continue the World Builder spec (step 4, biomes)

Paste this into a new session.

---

Continue `Assets/_Vault/Tasks/Plans/WorldBuilder_System.md`. Steps 1 to 3 are built and committed on main (last commit `0ea2c6b1`,
2026-11-30). Read the spec's Log at the bottom first: it says what each step did, what was not verified, and which names drifted.
Then read `Assets/_Vault/Memories/Code/Terrain.md`, sections "World generation" and "Movable Cliffs".

## Where things stand

- Step 1 (river holds water, roads stop at both banks), step 2 (along-wall ramps, 3 m footpaths on every generated plateau) and
  step 3 (brush edits ponds and channels, plateau handles, Selected / Ramps / Keys cards, Paint / Select mode) are done.
- After my play pass these were also fixed: a pit's ramp has its level stretch at ground level, the wall collider stops at the rim so
  units can walk off any edge, and the far view is baked from this world's own tiles.
- RandomWorld (`BuildRandomWorld(5, 20261132)`) is rebuilt and its far view re-baked, but the world's assets and
  `Assets/Terrain/Strategic` are NOT committed. Do not commit or discard them without asking me.

## Before starting step 4, ask me about these (I have not answered them yet)

1. The handle gestures. I have not confirmed them by hand. Ask what I found: point drag, insert on an edge, Del on a point, the height
   arrow, the three ramp dots, click to select, Select mode. Fix what I report before biomes.
2. Walking off a plateau edge and the zoomed-out view in Play mode: did both fixes hold?
3. Whether I want a warning in the Ramps card when a path is cut short by a tight bend.
4. Whether the far view should get a folder per world (today every world shares `Assets/Terrain/Strategic`, so baking one overwrites
   the others).

## Then build step 4 (biomes), in the spec's order

B2 first: check that six splat layers fit `TerrainSplatCodec` before anything else. Then B1, B3, B4, B5, B6, B7.
Open decisions for this step: B2-a (what to do if six layers do not fit) and B5-a (biome borders inside a tile, default yes with a
second palette and a mask). Ask me both before you need them; take the default if I am away.
Measure the shader cost of B5 on the Switch budget before building it.

## How to work

- Work directly in the session, keep Unity open, show me captures (above and low side) after each step.
- The Edges2 cliff look is the standard. Do not restyle it. Open the reference images named in the Terrain note before any change
  that touches how a cliff or ramp looks.
- Editor UI follows `Docs/AnimationToolkit/EditorStyleGuide.md`: before and after captures of every affected tab, at the wide and the
  narrow docked width, audited by rule id. Note: the Brush and Outline number fields in the Plateaus tab already clip at the narrow
  width; that was there before and is not fixed.
- Commit after each numbered step with the full EditMode suite green (1335 tests at the last run). Check `git diff --cached` before
  every commit: I have Rive deletions staged that are not yours. Commit by explicit paths.
- Every new test gets a revert check: remove the fix, watch it fail, put it back.
- When a step is done, tick it in the spec's Log with the commit hash and what was not verified, and update the Terrain note.

## Traps met in the last session

- A capture taken in the same call that opens tiles, or with Unity unfocused, is empty sky. Run `Tools/devloop/unity_focus.ps1`,
  open the tiles in one call and capture in the next.
- Every recompile closes the tile subscenes and clears Undo.
- A cross-assembly `CS0117` from the gate right after editing another assembly is a stale DLL, not an error: let Unity recompile.
- A world build takes about four minutes and Unity does not answer while it runs: queue it with `EditorApplication.delayCall`, set a
  `SessionState` key when it ends, and wait in the background.
- `TerrainEditorCapture.CaptureTabs` resizes and floats the Terrain Editor window. Tell me when you have done that.
