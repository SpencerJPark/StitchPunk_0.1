# DOTS Movement Toolkit

Grid-based pathfinding and movement for Unity Entities: a shared grid/cost-map, A* for
individual characters (D* Lite kept as an optional single-agent mode), flow fields for
hordes and crowds, formation offsets, stair/layer transitions, and a `PathRequest`-driven API. Bake one `NavGridAuthoring` and issue `PathRequest`s — no
other project coupling.

Extracted from Stitch Punk. This is an **internal-quality extraction** — decoupled, documented,
compiling, play-tested — not yet a polished sellable toolkit. See Known Issues below.

## The contract

- **In:** add `PathRequest` (enableable) + `PathfindingAgent` to an entity, then drive it via
  `MovementAPI.BeginPathRequest` / `MovementAPI.HaltPathing`. Any system may also write
  `Movement.targetPosition` directly instead of going through `PathRequest` — that's how a
  player-controlled character typically works, and it stays fully supported.
- **Out:** `Movement` (position target + `isMoving`/`isRunning`, both enableable) is what the
  rest of your game reads — animation, camera, anything that cares whether a unit is walking.
  `MovementStuck` is an enableable tag set when an entity has an active `PathRequest` but hasn't
  made progress in ~4 seconds; map it onto whatever "cancel the current action" concept your
  game uses (see `MovementStuckBridgeSystem` in the consuming game for a worked example — it
  disables `MovementStuck` and enables the game's own interrupt tag).
- **Crowd collision (0.3.0):** `Movement.usesNavGridCollisionOnly` makes `UnitMoverSystem` skip the collider cast
  and turn check; a step that would enter a nav-grid wall cell is refused (X-only, then Z-only slide, else none).
  A unit already standing in a wall cell may walk out. Without a nav grid the flag falls back to the cast path.
- **Death/despawn:** `Movement` and `Gravity` are `IEnableableComponent`. Disable both when an
  entity dies or otherwise shouldn't move under its own power (a ragdoll, a cutscene actor);
  re-enable both on revive/respawn. A pooled entity being reclaimed must have every enableable
  component's bit reset explicitly — Entities does not reliably preserve or reset enabled bits
  across `Instantiate`/pool-reclaim.
- **Gating:** every package system requires the baked `NavGridSettings` singleton
  (see Quickstart) — no config in the world means the whole `MovementSystemGroup` idles. This
  is the generic, game-agnostic replacement for a scene-gate tag.

## Quickstart (nav grid config)

Add `NavGridAuthoring` to one GameObject in your subscene (or any baked scene content) and
set:

| Field | Meaning |
|---|---|
| `width` / `height` / `layerCount` | Grid extent. `layerCount` > 1 needs stairs (`StairUtils.AddStairConnection`) to connect layers — see Known Issues, layer support is half-plumbed. |
| `cellSize` / `layerHeight` | World-unit size of one cell / vertical distance between layers. |
| `wallLayerMask` / `heavyLayerMask` / `groundLayerMask` | Physics `LayerMask`s the grid samples against — walls block pathing entirely, "heavy" cells cost more, `groundLayerMask` is what `UnitGravitySystem` raycasts down onto. |
| `crowdFlowFieldThreshold` / `crowdTargetRadius` | When this many A* agents head for targets within `crowdTargetRadius` of each other, their requests become one shared flow field; below it they return to A*. `0` turns the switch off. Default 8 agents within 4 m. |
| `crowdMinimumTravelDistance` | An agent closer to its target than this stays on A* even inside a crowd, because a flow field searches the whole grid. Default 20 m; `0` turns the minimum off. |
| `wallCost` / `heavyCost` / `defaultCost` | Byte cost-map values. `wallCost` doubles as the "impassable" sentinel every pathfinding/flow-field comparison in the package checks against — pick a value nothing else would realistically produce (`byte.MaxValue` by default). |

**The grid is positioned by the authoring GameObject's transform.** With
`centerGridOnThisTransform` on (the default) the footprint is centred on it; with it off, cell
(0,0) sits at the transform and the grid extends only into +X/+Z. Either way the resolved corner
is baked as `NavGridSettings.gridOrigin`, and every world↔cell conversion in the package takes it.
Check the Scene-view gizmo actually covers your level: a grid that misses most of it looks
identical to one that works, right up until a unit walks through a wall.

Then add `MovementAuthoring` (+ `GravityAuthoring` if the entity should fall) to any unit, and
either `PathfindingAuthoring` (individual A* / flow-field agent) or `HordeAuthoring`
(shared group target) depending on whether it moves alone or in a formation.

## Pathfinding modes

`MovementAPI.BeginPathRequest` defaults to `PathfindingMode.AStar`.

- **`AStar` — individual characters.** `AStarSystem` searches each request in its own Burst job
  (8-way, no diagonal corner cutting, `NavGridStairConnection` links between layers) and writes the
  agent's own `AStarPathWaypoint` buffer. String-pulling then drops every corner that has a clear
  straight line past it, but never one that would cut through cells costlier than the path the search
  chose, so shortcuts don't wade through heavy terrain. `AStarFollowerSystem` walks the corners with no
  physics raycasts. A repeat request for the same goal cell on an unchanged cost map keeps the current
  path, so callers that re-request every frame cost almost nothing. A target inside a blocked cell paths
  to the nearest open cell within 4 cells.
- **`FlowField` — hordes and crowds.** `HordeSystem` routes horde members here, and
  `CrowdFlowFieldSwitchSystem` moves A* requests here automatically once enough agents share a target
  (see `crowdFlowFieldThreshold`). A switched agent uses the nearest live field within `crowdTargetRadius` of its target and
  walks the last metres directly; at most two new fields are searched a frame. Agents it switched carry `PathfindingAgent.crowdFlowFieldActive` and go
  back to A* when the crowd thins out.
- **`DStarLite` — optional, one agent at a time.** Every D* Lite agent shares one search grid, so only the
  most recent request's path is right; the system logs one warning when two agents follow it at once.

**`PathRequest`'s enabled bit means "request pending", not "agent is pathing".** Every router disables it
when it consumes the request. Read `PathfindingAgent.isActive` to know whether an agent is still moving
along a path. A caller that treats a disabled request as "not started" re-requests every frame.

## Debug view

`NavGridAuthoring`'s **Debug View** block turns on `NavGridDebugRenderSystem`, which draws the
live cost map as a single vertex-coloured mesh through `Graphics.RenderMesh` — visible in the
Game view *and* the Scene view, one draw call for the fills and one for the outlines. The whole
system is compiled out by `#if UNITY_EDITOR || DEVELOPMENT_BUILD`.

| Field | Meaning |
|---|---|
| `debugDisplayMode` | `Off`, `ObstaclesOnly` (only cells whose cost differs from `defaultCost` — walls, heavy terrain, and cells still fading from a recent change), or `FullGrid` (every cell). |
| `debugLayerToDraw` | Layer index, or `-1` for every layer at its own world height. |
| `debugHeightOffset` / `debugCellPadding` | Lift above the layer floor, and the gap shrunk from each cell edge so individual tiles read as tiles. |
| `debugObstacleExtrusionHeight` | Blocked cells are extruded into solid blocks of this height (discouraged cells get half), so obstacles read as volumes from a shallow camera angle instead of paint the floor hides. `0` keeps everything flat. |
| `debugChangeHighlightSeconds` | How long a cell flashes `debugRecentlyChangedColor` after its cost changes — this is what makes a live obstacle visible as it lands, and a freed cell visible as it clears. `0` disables change tracking entirely (and its two per-cell arrays). |
| `debugMaxDrawnCells` | Hard budget. A `FullGrid` request over it downgrades to `ObstaclesOnly` with one console warning rather than stalling the editor. |
| colour fields | Resting colours for walkable / discouraged / blocked, plus the change flash. Costs between `defaultCost` and `wallCost` ramp from walkable toward discouraged, so a multi-tier cost map stays readable. |

Outside Play mode there is no cost map to draw — `NavGridSystem` builds it from the physics
world at runtime — so the authoring falls back to a Scene-view gizmo of the grid footprint
(`drawBoundsGizmo`), plus the cell lattice while the object is selected
(`drawLatticeGizmoWhenSelected`).

On every cost-map rebuild it logs a one-line census — `N blocked + M discouraged of C cells` plus
the world footprint — and only when that census changes, so it is not per-frame spam. When the
census is all zeros it upgrades to a warning naming the three things that produce an
empty-looking view: obstacles outside the footprint, obstacles not baked into a subscene (so they
never reach the physics `CollisionWorld` the cost map samples), and obstacles whose collider
`BelongsTo` does not overlap `wallLayerMask`/`heavyLayerMask`. **A debug view that draws the grid
but never fills a cell is almost always the third one, or simply nothing being on the wall
layer** — check the census line before suspecting the renderer.

Two more things to know before you file a bug against it:

- The settings are **baked**. With the subscene open for editing, live baking pushes a change
  through each frame; with it closed, reopen it or re-enter Play mode.
- The view is only as fresh as the cost map, and the cost map only rebuilds when physics
  `NumBodies` changes (see Known Issues). An obstacle that *moves* without a body being added or
  removed will not show up until something else triggers a rebuild.

In a player build, `Hidden/DotsMovementToolkit/NavGridDebug` must be listed under Project
Settings > Graphics > Always Included Shaders — otherwise `Shader.Find` returns null, the system
logs one warning and draws nothing. In the Editor it always resolves.

## Adding a pathfinding strategy

One strategy = one `PathfindingMode` enum member + one routing system (consumes `PathRequest`,
lives in `MovementRoutingSystemGroup`) + one enableable follower component + one follower system
(lives in `MovementFollowerSystemGroup`, writes `Movement.targetPosition`). `PathRequestSystem`
is the dispatcher — it reads `PathRequest.requestedMode` and flips on the matching follower
component; add your new mode there too. New strategies ship inside the package, so extending
the enum is the intended way to grow it — this isn't a plug-in system for external assemblies.

## Known Issues

Not fixed in this pass — extraction and improvement are deliberately separate, so a play-test
regression stays attributable to one or the other:

- **D* Lite shares one search grid between all its agents** (`DStarLiteSystem.DStarLiteData.nodes`), and
  each request resets the whole grid. Only the latest requester's path is valid, which is why
  characters default to A*. A real per-agent D* Lite would need its own search state per agent.
- **`NavGridSystem` uses physics `NumBodies` as a change proxy** plus a `CompleteDependency()` sync
  each time it changes (`NavGridSystem.cs`) — correct but coarse (any body add/remove anywhere
  rebuilds the whole cost map) and a hard sync point. Set `NavGridAuthoring.externalCostRegions` and
  the physics rebuild is skipped entirely: the grid starts all wall and its owner (a streaming window)
  writes `NavGridCostMap.costs`, may move `NavGridConfig.gridOrigin`, and bumps `costMapVersion` and
  `windowVersion`. Only the A* follower repaths on a version bump; flow fields and D* Lite do not.
- **Flow-field ring-buffer slot reuse can clobber a field still in use**
  (the slot ring, `NavGridAuthoring.flowFieldMapCount` slots, default 50, wraps without checking the old
  slot is done). Each slot costs `width x height x 12` bytes, so a big grid wants a small count.
- **Layer support is half-plumbed**: the cost map is layered end-to-end and A* searches every layer
  through `NavGridStairConnection` links, but flow-field and D* Lite indexing assume a single layer.
  Doors are not modelled yet. Multi-layer buildings need stairs wired by hand via
  `StairUtils` and haven't been stress-tested.
- **Per-entity line-of-sight raycasts every frame** in the D* Lite and flow-field follower systems (the A* follower uses none) — fine at current
  unit counts, a first target for batching/throttling if it shows up in a profile.
- **`PathfindingUtils.GetFlowDirectionSmooth`** (bilinear flow sampling for smoother movement)
  and several `NavGridSystem`/`PathfindingUtils` static helpers (`IsWall`, `IsWalkable`,
  `GetMovementCost`, `GetNeighbors`, `GetCardinalNeighbors`, `HasLineOfSight`, `ManhattanDistance`)
  are written but not called from anywhere in the package — candidates for the still-empty
  `MovementSteeringSystemGroup`, or for deletion if a future pass confirms nothing needs them.
