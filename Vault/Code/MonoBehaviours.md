---
tags: [memory, code, monobehaviour, bridge]
related: "[[Core]], [[Systems]]"
---

# MonoBehaviours — Context

This folder contains the **non-ECS layer** of the game: managers that bridge Unity's MonoBehaviour world with the DOTS world, plus camera and input handling. Singleton base classes for these managers live in [[Core]].

---

## Managers (`Managers/`)

These are `RegulatorSingleton<T>` or `PersistentSingleton<T>` instances that live in the scene.

| Manager | Responsibility |
|---|---|
| `PlayerInputManager` | Reads Unity Input System actions; fires events to ECS via `DOTSEventsManager`. Also handles mouse aim direction each update: while `AimPlayerInput` is enabled and scheme is Keyboard&Mouse, converts mouse world position to XZ aim direction and writes `LookPlayerInput` directly to ECS |
| `Terrain/TerrainTile` | Marks a 100 m ground tile: grid coordinate, mask + SDF references, world-rect helpers (tile (x, z) is centred on x*100, z*100). No logic beyond coordinate maths; streaming will read it. |
| `DOTSEventsManager` | Bridge — writes player intent (click targets, selections) into ECS singleton components |
| `UnitSelectionManager` | Drag/click selects `Minion`-enabled bodies; writes `OnMinionMoveCommand` / `OnMinionInteractCommand` to the player entity on right-click command. Reads `PlayerActionMap` to check for `ControlUnits` mode. ⚠ Needs revamp — currently has dead references to `BuildingPlacementManager`, `BuildingBarracks`, and old `PlayerInputData` singleton. |
| `CameraManager` | Controls cinemachine camera state, target switching |
| `BuildingPlacementManager` | Ghost preview and placement confirmation for buildings |
| `ResourceManager` | Tracks global resource counts (non-ECS; will likely migrate to DOTS later) |

---

## Zoomed-out camera rig (runtime, 2026-12-04)

No scene carries the rig. `CameraManager.Start` calls `StrategicRigRuntime.EnsureRig` with the `StrategicRigSettings` asset set on the `CameraManager` prefab (`Assets/Terrain/Profiles/StrategicRigSettings.asset`; menu `Stitch Punk/Terrain/Strategic Camera/Ensure Shared Rig Settings` recreates and re-wires it). It wraps the on-foot camera and the vehicle camera EACH in a `CinemachineMixingCamera` with its own zoomed-out camera (`PlayerZoomMix`, `CaravanZoomMix`), puts the mixes in the manager's Player and Vehicle slots, and creates `StrategicZoomRig` (toggle, driver, LOD driver). Because each gameplay camera zooms from where it is, there is no brain blend at either end. The older single mix zoomed from the vehicle camera even on foot, so zooming in stopped at vehicle height and then blended down: that was the "pause". Camera types with no mix (aim, unit control, map) fall back to the on-foot mix forced live by priority. A scene with a `StrategicRigDriver` already in it is left alone; `Remove Hand-Wired Rig From Open Scene` (same menu) strips an old one. The far-view ground is still baked per world (`Terrain.md`).

## Camera world lean

`CameraWorldLean` (on `Prefabs/SetUp/Main Camera 1.prefab`, the camera CampLoop and TestArea share) leans the rendered world away from the camera by `leanStrength` × camera pitch, pivoting on `groundHeight`, so 3D meshes read on the same plane as sprite billboards. It is view-only: it writes `worldToCameraMatrix` in `RenderPipelineManager.beginCameraRendering` (after Cinemachine), so transforms, physics, lighting and shadow maps stay upright and stock materials work. Billboards must stay upright (`VisualBillboardSystem`) or they lean twice. Culling trap in [[Gotchas]]. Replaced the per-material `SkewToCamera` shader experiment, which leaned per vertex and broke outlines.

---

## Camp build mode presenters (2026-12-15)

- `BuildGhostPresenter` (scene object, wire `_BuildingLibrary.asset`): one cached ghost per definition at `BuildPreview`, tinted valid/invalid with a MaterialPropertyBlock; a sibling of `WorkstationGhostPresenter`, which is unchanged. The ghost is built from the building prefab's own `ShapeSetRendererAuthoring` (AS7), so it always matches; the definition's `ghost` prefab is only for a prefab without one. The shape shader clips on alpha, so the tint is forced opaque there.
- `BuildGridOverlayPresenter` (scene object with MeshFilter+MeshRenderer, transform forced to identity): one world-space procedural mesh (OS-D32): faint grid-line quads over the whole square zone, the zone outline in `zoneEdgeColor` along the boundary lines, and one quad per footprint cell (valid/blocked), every vertex at a cached `BuildGridCornerHeight` so the grid drapes over the ground. It never raycasts; it rebuilds the mesh only when `cornerHeightsVersion`, the zone or the footprint changes (about 14k vertices, UInt32 indices). Colour comes from vertex colours, so a replacement `overlayMaterial` must read them and blend transparent; the runtime fallback (URP Particles/Unlit with the blend state set by hand) does.
- `BuildModeHudPresenter` self-bootstraps like `CommandFeedbackToastUI` (name + cost label, plus a red "Need 6 more wood" line when unaffordable) and holds the strategic rig at a partial mix (`StrategicZoomState.SetHeldPartialMix(Building.BUILD_CAMERA_MIX01)`; `StrategicViewToggle` steps toward `TargetMix01`) while build mode is open, restoring the previous target on exit. The partial mix also drives the profile's HUD fade, size scales and tilt-shift at that mix: tune `BUILD_CAMERA_MIX01` against those.
- OWS1b world-anchored presenters (UI Toolkit, self-bootstrapping, no scene wiring): `InteractPromptPresenter` (`[E] Chop` / `Tree · 8 wood`, harvest progress, `+1 Wood` pops; on foot only) and `SmelterStatusPresenter` (hopper, scrap waiting, cycle fill, state word from `ResourceNodeFeedbackRules`). `StitchPunk.UI` has no `Unity.Transforms` reference, so they read positions through `EntityWorldPosition.TryGet` (MonoBehaviours).
- Electricity: `PowerWirePresenter` (every wire in one mesh; bold and gold while the wire tool is out, because the build camera is far away) and `Terrain/RiverCoursePublisher` (samples every `TerrainRiver` in the loaded scenes into the `RiverSegment` buffer). Generator panels are in `SmelterStatusPresenter`; their words in `Utils/PowerFeedbackRules`. Both come up on their own.
- OWS2 raise bar (OS-D23): `RaiseBarPresenter` (self-bootstrapping, `sortingOrder` 45, USS from `Assets/UI/CampLoop/Resources/RaiseBar.uss` via `Resources.Load`) shows the lever-booth row only while mounted at a workstation with `WorkstationSummonOption`s and slides it up while `RaiseBarInputState.IsBarHeld`. `PlayerInputManager.PollRaiseBarHold` writes that static (ControlUnits `RaiseBar` = Space, `HoldModifier` = Shift for 5) and `OnZoom` hands wheel notches to the bar instead of the camera while it is up, unless Ctrl (`AssignSquadModifier`) is held. Clicks arrive through `VirtualCursorPanel` (the UI map is not current while seated), so every booth is a `Button`. Pure rules (booth padding, Shift budget, "Need n X") in `Utils/RaiseBarRules.cs`. Slide/lever transitions are set inline in C#: the project's `ui-uitk` rules ban `transition-property` in USS.
- `PlayerInputManager` switches to the `Build` action map while `PlayerBuildMode` is enabled and writes the mouse camera ray into `BuildCursorInput`.

## Bridging ECS and MonoBehaviour

Use `SystemAPI.GetSingleton<T>()` / `SystemAPI.SetSingleton<T>()` from inside a [[Systems]] system to read/write shared state that MonoBehaviours also need. For the other direction (MonoBehaviour → ECS), write to a singleton component through the `World.DefaultGameObjectInjectionWorld.EntityManager`.

Do not use `DOTSEventsManager` as a general message bus — it is specifically for input-driven world events.

---

## Debug Utilities

`FlowFieldSystemDebug`, `FlowFieldSystemDebugSingle`, `InteractionRuntimeDebugDrawer` — Gizmo-based visualisers for pathfinding (see [[Systems_Movement]]) and interaction slots (see [[Systems_AI]]). Safe to leave in scenes during development; strip before shipping.

OnGUI debug menus only see the OS pointer, never the virtual cursor (`CursorScreenPosition`). `DebugMenuVirtualCursorInput` is the fix (2026-10-30): it registers the menu's area with `VirtualCursorUiRouter`, records the click, and lets the button under it claim the click in that frame's Repaint pass. While `ControlUnits` is active it uses up real mouse events, because the hidden OS pointer is somewhere else on screen. `DebugMenuVisibility` gives every debug menu one shared show/hide toggle: the `Debug/ToggleDebugMenu` action in `PlayerControls.inputactions` (backquote, or L3 + R3 as an unordered `ButtonWithOneModifier`). It has its own `Debug` map, enabled lazily from `InputRebinding.Asset`, so it works whichever gameplay map is current. `InputRebinding.GetEntries` skips that map, so it stays out of the player's rebinding menu. Hiding also switches the movement toolkit's `NavGridDebugSettings.displayMode` (the nav-grid debug tiles) to `Off`, and showing restores the baked mode. It is set again every frame, because a subscene re-bake restores the authored mode. `DebugResourceMenu` and `DebugTradeMenu` use both; the save and zombify menus do not yet. Key input sent from `execute_code` (`QueueStateEvent`) goes to the Editor, not to Play mode, so it can't test these menus. Only a real key press can.
