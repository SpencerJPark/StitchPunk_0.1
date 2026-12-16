---
tags: [memory, code, systems, movement, pathfinding, package]
related: "[[Systems]], [[Components]], [[Systems_AI]], [[Contracts]]"
---

# Movement — Context

**The grid/pathfinding/movement/horde stack now lives in `Packages/com.dotsmovementtoolkit`**
(namespace `DotsMovementToolkit`), extracted 2026-08 per
`Vault/Verification/verify-movement-toolkit.md` (was `Specs/Movement_Toolkit_Extraction.md`).
This file covers the **game-side seam** — what stays in `Assets/_Scripts` and how it talks to
the package. For the package's own systems, components, and pipeline, **read the package
README** (`Packages/com.dotsmovementtoolkit/README.md`) — a transcription here would rot.

---

## What moved vs. what stayed

Moved into the package: `NavGridSystem` (named `GridSystem` before 2026-08-29), `FlowFieldSystem`, `DStarLiteSystem`,
`PathfindingCoordinatorSystem`, `PathRequestSystem`, `PathStuckCheckSystem`,
`FormationOffsetSystem`, `HordeSystem`, `DStarLiteFollowerSystem`, `FlowFieldFollowerSystem`,
`UnitMoverSystem`, `UnitGravitySystem`, `StairTransitionSystem`,
`SetupUnitMoverDefaultPositionSystem`, `PathfindingUtils`, `HordeUtils`, the `Movement`/
`Gravity`/`Horde`/`HordeMembership`/`HordeMemberBuffer`/`PathfindingAgent`/`PathRequest`/
`StuckDetector`/`DStarLiteFollower`/`FlowFieldFollower`/`HordeRegistry`/`FormationType`/
`NavGridSettings`/`MovementStuck` components, and `MovementAuthoring`/
`PathfindingAuthoring`/`HordeAuthoring`/`GravityAuthoring`/`HordeRegistryAuthoring`/
`NavGridAuthoring`. `MovementSystemGroup` itself (root + `MovementCoordinatorSystemGroup`/
`MovementRoutingSystemGroup`/`MovementFollowerSystemGroup`/`MovementSteeringSystemGroup`
(empty, declared slot)/`MovementExecutionSystemGroup`) is declared inside the package, not in
the game's `SystemGroups.cs`.

Stayed in game code (`Assets/_Scripts`), all under `using DotsMovementToolkit;`:

| System | File | Why it stays |
|---|---|---|
| `PlayerMoveSystem` | `Systems/MovementSystemGroup/MovementFollowerSystemGroup/PlayerFollowerSystem.cs` | Writes `Movement.targetPosition` directly from player input — game-specific, not `PathRequest`-driven. A main-thread loop, like `PlayerBodyBlockSystem` and `WorkstationMountPinSystem`: the job versions (commit `46f56289`) were reverted on 2026-12-08 because the benchmark build showed no gain until the whole chain is converted ([[Gotchas]], "moves the wait") |
| `LocomotionStanceSystem` | `Systems/MovementSystemGroup/MovementExecutionSystemGroup/LocomotionStanceSystem.cs` | Bridges `StateMachine.currentStance` (AI-spine) → `Movement.isRunning` |
| `MovementStuckBridgeSystem` | `Systems/MovementSystemGroup/MovementCoordinatorSystemGroup/MovementStuckBridgeSystem.cs` | Maps the package's generic `MovementStuck` → this game's `ActionInterruptRequest`. `[UpdateAfter(typeof(PathStuckCheckSystem))]`, same package group, so the mapping happens same-frame |
| `UnitSpeedBakingSystem` | `Systems/PostBakingSystemGroup/UnitSpeedBakingSystem.cs` | Copies `UnitSO` (game data) speeds into the package's `Movement` component post-bake |
| `OrderMarkerSystem` | `Systems/PresentationSystemGroup/OrderMarkerSystem.cs` | Reads the game-only `HordeOrderMarker` (see below) alongside the package's `Horde` |
| `PlayerRollMoveSystem` | `Systems/MovementSystemGroup/MovementFollowerSystemGroup/PlayerRollMoveSystem.cs` | `[UpdateAfter(PlayerMoveSystem)]`, so its write wins. Drives the roll through the package's mover by overriding `Movement.moveSpeed` per frame (exact slice of the ease-out integral) and restoring it at the end, so wall-sliding comes free. Ends the roll a frame **after** the last step, because `UnitMoverSystem` runs after this group and restoring speed on the same frame loses the final step |
| `PlayerBodyBlockSystem` | `Systems/MovementSystemGroup/MovementExecutionSystemGroup/PlayerBodyBlockSystem.cs` | `[UpdateAfter(UnitMoverSystem)]`. Hostile units (their `AttackFaction` contains `Player`) push the walking player out; skipped mid-roll. Exists because **the player's capsule ignores the Units layer** (BaseUnit exclude mask 1663), so physics never blocked anyone, and layers can't tell enemies from minions. `MovementCommands.RunApproach` therefore stops any attacker 0.1 m outside `bodyBlockRadius`: a smaller stopping distance is never reached, and the unit walks the player along without striking. |

Note these three game files legitimately declare `[UpdateInGroup(typeof(MovementCoordinatorSystemGroup))]`
/ `MovementFollowerSystemGroup` / `MovementExecutionSystemGroup` (a **package** group) — that's
allowed (game code plugging into a package group), and their folder still matches per
`SystemPlacementConformanceTests`'s regex **only because they use an unqualified `typeof(...)`
via `using DotsMovementToolkit;`** — a fully-qualified `typeof(DotsMovementToolkit.Foo)` would
not match the folder-name regex and would fail the conformance test. Keep the `using`.

## Horde.markerEntity → HordeOrderMarker

The order-destination marker GameObject reference used to live on the package's `Horde`
component (`markerEntity`). The extraction split it into a new game-only component,
`HordeOrderMarker` (`Components/Units/HordeOrderMarker.cs`), added alongside `Horde` on the
same horde entity by `PlayerControllerAuthoring`'s baker. `OrderMarkerSystem` now queries
`(RefRO<Horde>, RefRO<HordeOrderMarker>)` together — a horde entity with no `HordeOrderMarker`
(e.g. one created via `HordeUtils.CreateHorde` or `HordeAuthoring`, neither of which add it)
simply doesn't match, same effective behavior as the old `markerEntity == Entity.Null` check.

`Horde.behaviorFlags` was dropped entirely during the extraction (confirmed dead: always
written `0`, never read anywhere).

## Death / revive wiring

`Movement` and `Gravity` are `IEnableableComponent`. `DeathSystem.DeathJob` disables both
(`[WithPresent(typeof(Movement))]`/`Gravity` — same pattern as its existing `PathRequest`/
`DStarLiteFollower`/`FlowFieldFollower`/`HordeMembership` handling); `ReviveRequestSystem.ReviveJob`
re-enables both. `UnitMoverJob`/`UnitGravityJob` inside the package have **no** `Dead` filter at
all — the enabled bit on `Movement`/`Gravity` themselves is the gate now. `SpawnStateInitSystem`
resets both to enabled on every `NewlySpawned` entity (spawn AND pool reclaim) — required per
the [[Gotchas]] "enableable bits aren't reliably copied on reclaim" trap; skip this and a
reclaimed corpse-turned-fresh-unit silently never moves again.

`UnitAnimationAssignmentJob` (`AnimationAssignmentSystemGroup`) carries an explicit
`[WithPresent(typeof(Movement))]` — the one place where letting the new enabled-gate exclude
dead units would have been a real regression (it's what assigns the Death animation clip via
`unitAction.current == ActionType.Death`), not a harmless no-op like the other movement/
pathfinding jobs (which already excluded dead units via their own follower/request enable
flags, so gaining the Movement gate too changed nothing observable for them).

## Nav grid config

`NavGridAuthoring` is baked in `Assets/Scenes/SubScenes/DOTSTestScene.unity` (the real DOTS
sandbox — `Game.unity` itself holds no baked content and is not wired to any subscene; it's
loaded via `Assets/Scenes/Sandbox/TestArea.unity`'s `SubScene` component instead). Today's values match
the pre-extraction hardcoded constants: 100×100×1 grid, cellSize 2, layerHeight 3,
wallLayerMask = Walls (8), heavyLayerMask = PathfindingHeavy (9), groundLayerMask = Ground (3)
+ Structures (7), wallCost 255 / heavyCost 50 / defaultCost 1.

**Grid placement (fixed 2026-08-29, second pass).** The grid used to be hard-anchored at world
origin extending only into +X/+Z, so with a 100×100 grid at cellSize 2 it covered X/Z 0..200 while
the level spans roughly -50..+50 — three quarters of the level was off-grid and three quarters of
the grid was empty space. `NavGridSettings`/`NavGridConfig` now carry `gridOrigin` (world position
of cell (0,0)'s corner), baked from the authoring transform and centred on it by default
(`centerGridOnThisTransform`). Every world↔cell conversion in the package takes it — the loose
`cellSize` overloads were kept for jobs, but each also takes `gridOrigin`, so a missed call site is
a compile error rather than a silent off-by-a-hundred-metres.

Current baked value for `MovementGridConfig` (at world origin): `gridOrigin = (-100, 0, -100)`,
footprint X -100..100, Z -100..100.

## Nav grid rename (2026-08-29)

`Grid*` → `NavGrid*` across the package, and the three runtime components were promoted out of
`GridSystem`'s nested scope into `Runtime/Components/NavGridComponents.cs`:

| Was | Now |
|---|---|
| `GridSystem` | `NavGridSystem` |
| `GridSystem.GridConfig` | `NavGridConfig` |
| `GridSystem.GridCostMap` | `NavGridCostMap` |
| `GridSystem.StairConnection` | `NavGridStairConnection` |
| `MovementGridSettings` | `NavGridSettings` |
| `GridConfigAuthoring` | `NavGridAuthoring` |
| `UpdateCostMapJob` | `UpdateNavGridCostMapJob` |

The `.cs.meta` GUIDs were carried across with `git mv`, so the `MovementGridConfig` GameObject in
`DOTSTestScene.unity` kept its component and its serialized values — no re-authoring needed. The
type renames do invalidate the baked entity-scene cache, so the subscene re-bakes on first open.

## Nav grid debug view

`NavGridDebugRenderSystem` (package, `#if UNITY_EDITOR || DEVELOPMENT_BUILD`) draws the live cost
map as one vertex-coloured mesh via `Graphics.RenderMesh` — Game **and** Scene view, Play mode
only, since the cost map is built from the physics world at runtime. Turn it on with **Debug View
> Debug Display Mode** on `NavGridAuthoring`.

Traps worth knowing:

- Settings are **baked**, so a change only reaches the world on a re-bake. With the subscene open
  for editing, live baking pushes it each frame; with it closed, reopen or re-enter Play mode.
- The mesh only rebuilds when `NavGridCostMap.costMapVersion` bumps (or a geometry-shaping setting
  changes). `NavGridSystem` bumps that only when it actually reruns `UpdateNavGridCostMapJob`,
  which it gates on physics `NumBodies` changing — so an obstacle that *moves* without adding or
  removing a body will not refresh the cost map or the view. That's a pre-existing limitation of
  the change proxy (package README, Known Issues), not a bug in the debug view.
- Blocked cells are extruded into blocks (`debugObstacleExtrusionHeight`, discouraged cells get
  half) — flat tiles are near-invisible under this game's shallow camera angle.
- On each cost-map rebuild it logs a census (`N blocked + M discouraged of C cells` + footprint),
  only when the numbers change. An all-zero census escalates to a warning listing the three causes
  of an empty-looking view. **Read that line first** — as of this pass exactly one object in the
  project sits on the `PathfindingWalls` layer (a 1-unit sphere at ~(37.6, 0, 15.8) in
  `DOTSTestScene`), so "no tiles fill in" was mostly "there is nothing to fill in", not a renderer
  bug. The census is what makes that distinguishable without reading code.
- `FullGrid` over `maxDrawnCells` silently downgrades to `ObstaclesOnly` with one console warning.
  There is also a hard internal ceiling of 60k quads, since an extruded cell costs five.
- In a player build `Hidden/DotsMovementToolkit/NavGridDebug` must be in Project Settings >
  Graphics > Always Included Shaders, or the system logs one warning and draws nothing.

## Gravity cannot lose the floor (fixed 2026-10-19)
- Units fell through the world forever after a frame hitch. A falling unit jumped straight to `y + v·dt`, so one 0.33 s frame carried it about 4.5 m under the floor. The ground ray started only 0.2 m above the feet, so from below the floor it never hit again.
- `UnitGravitySystem` now delegates to the pure `GravityStep` helper (EditMode-tested in `GravityStepTests`):
  - The ray starts `PROBE_HEIGHT` (0.5 m) above the feet and reaches `SweepDistance` below, which is always past this frame's fall step.
  - `Resolve` lands the entity on any ground found this frame instead of passing it.
  - A unit or item more than `RECOVERY_FALL_DISTANCE` (20 m) below `Gravity.lastGroundedPosition`, with nothing underneath, is put back there.
- Raising `PROBE_HEIGHT` risks snapping units onto ground-layer ledges above their feet. Keep it near step height.

## Characters path with A* (package 0.2.0, 2026-10-23)
- `MovementAPI.BeginPathRequest` defaults to `PathfindingMode.AStar`, and `MaleCitizen.prefab` (the one prefab carrying `PathfindingAuthoring`; every unit is a variant) is set to it. D* Lite stays as an opt-in mode, single-agent only: all its agents share one search grid, so before this every unit but the latest requester walked someone else's path. The package README's "Pathfinding modes" section covers how the modes behave.
- `DeathSystem` and `SpawnStateInitSystem` disable `AStarFollower` through a `ComponentLookup`, not a `[WithPresent]` parameter, so a unit baked before the component existed still dies and spawns. Keep it that way: a `[WithPresent(typeof(AStarFollower))]` would silently drop those units from `DeathJob`.
- **Game code re-requests a path every frame.** `MovementCommands.RunMoveTo` reads `!pathRequestEnabled` as "not pathing yet", but every router disables the request when it consumes it. A* absorbs this (same goal cell on an unchanged cost map keeps the path), but a waypoint target with a `radius` gets a new random scatter point each frame, so wandering units re-aim every frame. The fix belongs in the game: track "path issued" through `PathfindingAgent.isActive` instead of the request bit.
- Crowds: 8+ A* agents with targets within 4 m of each other (`NavGridAuthoring` › Crowds) share a flow field through `CrowdFlowFieldSwitchSystem`. Probed live on 2026-10-23 with the threshold lowered to 3. Not yet watched in a real fight.


## Unit capsules must not collide with the Ground layer (2026-11-18)

The player could not walk up terrain slopes. Each scene's `PlayerUnit` instance overrode the capsule's layer masks (exclude 1655 / include 904, from a July 2026 "Design changes" commit) so that it collided with **Ground** (layer 3). Every other unit excludes it (`BaseUnit` exclude 1663 / include 896). The capsule lies along Z, 0.22 m above the feet, and reaches 1.6 m ahead, so on any slope its front dug into the terrain and `UnitMoverJob`'s collider cast stopped the move. Fixed by setting the four scene overrides (CampLoop_Sub, TerrainWorld_Sub, DOTSTestScene, CutsceneG1Checkpoint_Sub) back to 1663/896; probed live, the player climbs a 40° pit wall at full speed. Height is `UnitGravitySystem`'s job alone. We tried filtering cast hits by "walkable" normal in the mover and dropped it: a sideways capsule touches mesh edges, which report 47–62° normals on a 37° face. Nothing stops the player climbing a cliff now (it never could on flat-era scenes either); a slope limit would belong in gravity, not in the mover.

## Unit capsule sits in front of the feet; the mover pushes out of walls (2026-11-13)

**Superseded 2026-12-07 (owner call): the unit capsule is upright now.** `BaseUnit.prefab` and `MaleCitizen.prefab` (which carries its own copy of the collider; Bandit and the zombies are its variants) hold a Y capsule, radius 0.5, height 1.7, centre (0, 1.07, 0), still 0.22 m off the ground. `UnitMoverJob` skips the turn check for a capsule or sphere centred on the vertical axis (`ColliderIsRoundAboutItsVerticalAxis`); any other shape still gets it. With 2,000 units `UnitMoverJob` went from 6.8 to 1.1 ms summed over threads. The text below describes the old forward capsule and why the push-out exists.

`BaseUnit.prefab`'s capsule lies along Z (owner change 24efb3ef, Dec 2025): radius 0.5, centre 0.67 m **ahead** of the pivot, so every unit's collider reaches about 1.6 m forward and only 0.3 m back. `UnitMoverJob` turns a unit without any collision check, so a turn swings that capsule into a wall or tree trunk. A collider cast that starts inside a wall returns fraction 0 with a meaningless normal, and the unit walked straight through. Owner video `Claude/walkthroughtree.mp4`: shimmying left and right got the player through a card-tree trunk. Fix in `UnitMoverSystem`: on a fraction-0 hit, `PushOutOfWalls` (a `CalculateDistance` query with MaxDistance 0, which only pushes along near-horizontal normals; the normal points out of the wall) runs before the move is cast again. Head-on contact with a round trunk projected to almost no tangent, so the player "stopped dead". The slide now keeps at least 20% of the blocked move (0.5 then 0.25 were tuned down by the owner) once the angle is above about 1°; square-on contact still stops (owner: 50% felt too fast and bouncy, it should feel like resistance). Turning is also blocked when the turned capsule would go deeper into a wall (`TurnSwingsColliderIntoWall`): pushing out after the swing shoved the player sideways against their input, which read as bouncing. A lone 1 m jump straight along the walking direction in a probe log is an Editor frame spike, not the mover. To check live: in Play, set `MovePlayerInput.moveInput` from `execute_code` and log the position from an `EditorApplication.update` callback (the input manager does not overwrite it while the Game view has no input).

## Flow fields and crowds (2026-12-07)

- **A crowd shares one flow field, by distance, not by cell.** `FlowFieldSystem` gives a request from an agent with `crowdFlowFieldActive` the nearest live field within `crowdTargetRadius`; horde requests still match the exact cell. Before this every unit of a milling crowd got its own whole-grid search: 300 citizens cost 170 ms a frame (ledger `Archive/Specs/BigWorldPerformance_Run_Ledger.md`, entry 11).
- **At most two new fields are searched a frame** (`MaximumNewFlowFieldsPerFrame`); the rest stay in `pendingRequests`. A unit waiting there is active in `FlowField` mode with its follower still off, the same state as after the line-of-sight shortcut.
- **A follower on the field's own target cell leaves the field** and walks to its own `follower.targetPosition`: the shared field ends up to `crowdTargetRadius` short of it.
- **Where a profile blames `DStarLiteSystem`, look at what it waits for.** Its early-out is `IsEmpty` on an enabled bit, which completes every job chained behind `PathRequest`, the flow-field searches included.
- **Flow-field memory is `flowFieldMapCount` x width x height x 12 bytes.** Every scene sets 8 slots (24 MB on the 500 x 500 streaming window); the default of 50 would be 150 MB.
- **A short trip stays on A\* even in a crowd** (`NavGridSettings.crowdMinimumTravelDistance`, authoring default 20 m, 0 = off). A milling crowd was asking for whole-grid field searches to walk a few metres (5 to 7 ms a frame from 300 units up).
- **`AStarSearch.FindNodePath` keeps its scratch in a hash map of visited nodes.** It used to allocate and clear three whole-grid arrays per request, which is invisible on a small test grid and was 130 ms a frame for 300 agents on the 500 x 500 window. A target that cannot be reached still floods everything reachable; there is no cap on expanded nodes.

## Nav-grid-only step for crowd units (package 0.3.0, 2026-12-08)

**Who writes it (2026-12-08):** `UnitBodyLodSystem` (TerrainSystemGroup, after the tier pass) is the only writer: on for the Crowd tier and for body level 1 and up (`UnitBodyLodRules`: distance to the focus 25 / 50 / 90 m, or zoom). The same system writes `Gravity.groundProbeEveryNthUpdate` (a grounded unit probes the ground every Nth update) and the toolkit's `AnimLod.level`. A unit that must keep full collision far from the player needs a rule there, not a write elsewhere: it is overwritten every frame.

`Movement.usesNavGridCollisionOnly` (default false): `UnitMoverJob` skips the collider cast, the push-out, the slide and the turn check, and applies the step through `NavGridStep.Resolve`, which refuses a step that would end in a wall cell of the nav grid (it tries X only, then Z only; a unit already inside a wall cell may walk out). Layer 0 only. Game side, `CrowdMoverCollisionModeJob` (in `SimulationTierAssignmentSystem.cs`) keeps the flag equal to the unit's `CrowdAgent` bit. Measured at 300 units: `UnitMoverJob` 1.15 ms with casts, 0.53 ms with every unit on the step check. The invariant test (`CrowdWallInvariantTests`) runs the pure function, not the system.
