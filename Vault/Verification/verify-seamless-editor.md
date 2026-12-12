---
title: Verify — Seamless Editor
status: active
created: 2026-12-12
area: code
---

## Goal

Confirm the `_BigWorld` edit loop now feels seamless: the Scene view never goes white after a recompile, a Play
round trip or a scene open, and nothing else changed. The spec and measured results are in
[`SeamlessEditor_System.md`](SeamlessEditor_System.md) §11. Everything below was measured by a background session
on 2026-12-12 with the Editor unfocused. What it could not judge is how it feels with the Editor in front.

## Checks

- [ ] Open `Assets/Scenes/Sandbox/_BigWorld.unity` and turn on `Stitch Punk/Terrain/Dev/Log Load Times`. Save any
  `.cs` file. Once the reload finishes, the Scene view should show ground in the first frame (console:
  `[TerrainLoad] preview ground drawn domain reload` a few ms after `first scene view frame`), and props should fill in
  over ~20 s.
- [ ] **T1.4 owner checkpoint:** does ground + cliffs first, with walls and props arriving later, read as seamless
  (SE-D2)? If not, the next step is to hold props too, at more memory cost.
- [ ] Press Play, then stop: entering should take ~2 s and leaving ~1 s, with ground showing straight away. Move
  something in Play and check it is back in place after stopping (the backup scene is still restored with scene
  reload off).
- [ ] With scene reload off, play a normal `Game.unity` session: anything in Play that only goes wrong on the first
  Play after a code change is the `ExecuteAlways` / no re-`Awake` trap (`Gotchas.md`). To roll back, set
  `Project Settings > Editor > Enter Play Mode Settings` back to reload the scene.
- [ ] Edit a plateau's outline in `_BigWorld`: its tiles should rebake as before (the exact outline is used once you
  edit; only the first, scene-load bound is the cheaper, wider one).
- [ ] Memory: with `_BigWorld` open, the Editor holds ~1.3 GB of tile meshes and textures. It held the same amount
  before whenever the tiles were previewed (SE-D3). If that is too much, turn off
  `Stitch Punk/Terrain/Dev/Keep Ground Across Reloads`.
