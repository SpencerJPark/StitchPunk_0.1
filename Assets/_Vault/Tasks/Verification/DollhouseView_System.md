# Dollhouse View — things in front of the player go away

> Status: 🔨 built 2026-12-11 (Phases 1, 2, 3; Phase 4 interiors has its code path but waits for the first enterable building). Owner play pass owed: [verify-dollhouse-view.md](verify-dollhouse-view.md). What the build changed from this spec is in section 8. Decision ids are `DV-D`.

## 1. Context

The owner, 2026-12-11, after the Coat Menu Phase 1 captures (`Tasks/Captures/CoatMenu_Phase1/05_open_belt_to_chin.png`): with the low coat camera a crate and a wheat plant standing between the camera and the player drew over the coat. The coat must never be drawn over the world (Coat Menu CM-D12). Instead:

1. Objects in front of the player disappear. "Think like a dollhouse."
2. It applies in the coat view, and when the player enters a building interior: the front of the building disappears.
3. It is whole pieces going away, not a hole cut through them.

### What the code check found (2026-12-11)

| Fact | Where | Consequence |
|---|---|---|
| Props, units and caravans are Entities Graphics entities; `MaterialMeshInfo` is an `IEnableableComponent` | `RenderMeshArray.cs:36` (Entities Graphics) | A whole entity can be hidden by switching one bit off. No structural change, no shader work, and it vanishes from every pass at once. |
| The outline passes do not use the object's own fragment shader: the normals capture uses `overrideMaterial`, the silhouette feature draws the object's own passes | `Shaders.md:555` | A dithered fade in the prop shaders alone would leave full outlines floating or add speckle. So the fade is short, the outline passes are handled in the same phase (3.2), and a fully faded piece is switched off outright. |
| Grass and wheat cards are not entities: `GrassCarpetRenderer` draws per-chunk meshes with `Graphics.RenderMesh` | `GrassCarpetRenderer.cs:466, 569` | Entity hiding cannot reach them. They need a clip in `PaintedGrass.shader`, driven by global shader values. Grass has no depth pass (`Shaders.md:566`), so clipping it adds no outline noise. |
| `_TerrainFocusPosition` is already published every frame as the close camera's follow target | `StrategicRigDriver.cs:89` | The grass clip gets its own globals; this one is not the camera-to-player line. |
| Per-instance material overrides are an established pattern | `BodyPartComponents.cs:63`, `UnitComponents.cs:55` | Used for the fade amount (3.2). |
| No occluder, see-through or x-ray code exists in the game | grep | Nothing to reuse or collide with. |
| No enterable building exists yet | grep | The interior half is specced here and built when the first interior is. |

## 2. Skills Needed

`dots-authoring-baker` (one authoring component for props, one for building fronts), `dots-system-scaffold` (two systems), `shader-edit` (the grass clip), `dots-test` (one EditMode fixture for the corridor and fade maths).

## 3. Design

### 3.1 Two reasons a piece hides (DV-D1)

| Reason | Trigger | What hides |
|---|---|---|
| **View corridor** | The coat is opening, open or closing (`CoatMenuOpen` enabled on the player) | Every marked piece whose bounds touch the corridor: a capsule from the coat camera's final position to the player's chest |
| **Interior** | The player is inside a building's interior volume | That building's marked front pieces, and its roof |

Normal play is unchanged: nothing hides while the player simply walks behind a crate (DV-D4, owner 2026-12-11).

Both reasons end in the same switch, so a piece hidden for two reasons stays hidden until both end.

### 3.2 A whole piece fades out, then is switched off (DV-D2)

A prop is usually several entities (a root plus child renderers). The baker measures the combined bounds of the whole prop and every renderer entity of it points back at the root. The corridor test runs against the combined bounds, so a crate never loses half of itself.

**Pieces fade; they do not snap (DV-D5, owner 2026-12-11).**

- Each root carries a fade amount that moves towards 0 (gone) or 1 (shown) over `DollhouseViewMath.FadeSeconds` (0.25 s), on unscaled time because the world is slowing to a stop while the coat opens.
- Every renderer entity of the piece copies the root's amount into a per-instance material property, `_DollhouseFade`. The prop shader graphs clip against a screen-door dither pattern at that amount, through one function added to the shared lighting include.
- At 0 the `MaterialMeshInfo` bit is switched off, so a fully faded piece is not drawn in any pass and costs nothing. At the first step above 0 it is switched back on.
- **Outlines during the fade.** The normals capture uses an override material and the silhouette feature draws the object's own passes, so each needs the same dither clip or the outline stays solid while the body thins. Phase 1b is a spike on exactly this, judged by capture: (a) add the clip to the normals-capture material and accept the silhouette's own-pass dither; if that speckles, (b) drop a fading piece from the outline passes for the quarter second it is fading. The build picks whichever capture is clean and records it here.

Hidden pieces stop casting shadows too; the shadow fades with the piece and goes when it is switched off (DV-D6).

### 3.3 Data (DV-D3)

Entry pattern: **state on the entity, flipped by a system**. The request is state on the player (set by `CoatMenuController`, which already holds the `EntityManager`); the result is state on each prop root.

```csharp
// On the player. Enabled while a view wants a clear line to the player. CoatMenuController writes it.
public struct PlayerViewCorridor : IComponentData, IEnableableComponent
{
    public float3 viewerPosition;     // where the camera will end up, not where it is mid-blend
    public float3 playerChestPosition;
    public float radiusMetres;
}

// On a prop root (or a building front root). Combined bounds of every renderer in the prop, in the root's local space (built so; see section 8).
public struct DollhousePiece : IComponentData
{
    public AABB localBounds;
    public Entity interiorOwner;      // Entity.Null for a plain prop; the building for a front piece
}

// On the same root. Enabled = this piece should be gone; the fade follows it.
public struct DollhouseHidden : IComponentData, IEnableableComponent { }

// On the same root. 1 = fully shown, 0 = gone.
public struct DollhouseFade : IComponentData
{
    public float shown01;
}

// On every renderer entity of the piece. Copied from the root each frame it changes.
[MaterialProperty("_DollhouseFade")]
public struct DollhouseFadeMaterialProperty : IComponentData
{
    public float shown01;
}

// On every renderer entity of the prop, the root included when it draws.
public struct DollhouseRenderer : IComponentData
{
    public Entity pieceRoot;
}

// On a building. The player standing inside this box opens the dollhouse.
public struct BuildingInterior : IComponentData
{
    public AABB worldBounds;
}
```

Using the viewer's final position means pieces leave as the push-in starts, not one by one as the camera passes them.

### 3.4 Systems

Group: `GameManagerSystemGroup`, after `CameraVisibilitySystem` (the other camera-driven presentation state lives there) (DV-D7).

1. **`DollhouseDecisionSystem`**: one `IJobEntity` over `DollhousePiece` roots. Hidden when (the player's `PlayerViewCorridor` is enabled and `DollhouseViewMath.CapsuleTouchesBounds` is true and `interiorOwner` is null) or (the player is inside the `BuildingInterior` of `interiorOwner`). Writes the `DollhouseHidden` bit.
2. **`DollhouseFadeSystem`**: one `IJobEntity` over roots, moves `DollhouseFade.shown01` towards 0 or 1 by unscaled delta time over `FadeSeconds`.
3. **`DollhouseApplySystem`**: one `IJobEntity` over `DollhouseRenderer`, copies the root's `shown01` into `DollhouseFadeMaterialProperty` and sets the `MaterialMeshInfo` bit (off only at exactly 0) through a `ComponentLookup`. It only ever touches entities that carry `DollhouseRenderer`, so it cannot fight LOD or despawn on anything else.

The world is paused while the coat is open, but systems still tick with a zero time step, so both run.

### 3.5 Grass and wheat

`GrassCarpetRenderer` publishes three globals each frame while the corridor is on (`_DollhouseViewerPosition`, `_DollhousePlayerPosition`, `_DollhouseRadius`, radius 0 when off). `PaintedGrass.shader` clips a card whose root lies inside the capsule; the test is per card root, not per pixel, so a card leaves whole. A fourth global, `_DollhouseGrassShown01`, carries the same quarter-second fade and the card dithers out against it; grass has no depth pass, so this needs no outline work. `PaintedTreeCard.shader` gets the same clip.

### 3.6 What is marked

A new authoring component, `DollhousePieceAuthoring`, on prop prefabs: crates, gravestones, fence posts, trees, the workstation, the caravan. Units are never marked. Terrain cliffs and walls are not marked; if a cliff blocks the view the coat camera is the thing to move (DV-D8).

### 3.7 The coat side

`CoatMenuController` fills and enables `PlayerViewCorridor` when it enables `CoatMenuOpen`, and disables it when the close finishes. Nothing else in the Coat Menu changes.

## 4. File manifest

| File | New or changed | What |
|---|---|---|
| `Components/Player/DollhouseViewComponents.cs` | new | the seven components above |
| `Authoring/Structures/DollhousePieceAuthoring.cs` | new | bakes `DollhousePiece`, `DollhouseHidden` (disabled) on the root and `DollhouseRenderer` on each renderer |
| `Authoring/Buildings/BuildingInteriorAuthoring.cs` | new (Phase 4) | bakes `BuildingInterior`; its front and roof children get `DollhousePieceAuthoring` with the owner set |
| `Utils/DollhouseViewMath.cs` | new | capsule against bounds, point inside bounds, the fade step; pure and static |
| `Systems/GameManagerSystemGroup/DollhouseDecisionSystem.cs` | new | 3.4 |
| `Systems/GameManagerSystemGroup/DollhouseFadeSystem.cs` | new | 3.4 |
| `Systems/GameManagerSystemGroup/DollhouseApplySystem.cs` | new | 3.4 |
| `Shaders/Terrain/Include/PaintedGroundCore.hlsl` (or a new include beside it) + the prop shader graphs | changed | the dither clip on `_DollhouseFade`, alpha clip switched on |
| The normals-capture material / outline features | changed if the Phase 1b spike says so | 3.2 |
| `Authoring/Player/PlayerControllerAuthoring.cs` | changed | bake `PlayerViewCorridor`, disabled |
| `MonoBehaviours/CoatMenuController.cs` | changed | write the corridor |
| `MonoBehaviours/Terrain/GrassCarpetRenderer.cs` | changed | publish the three globals |
| `Shaders/Terrain/PaintedGrass.shader`, `PaintedTreeCard.shader` | changed | the clip |
| Prop prefabs | changed | add `DollhousePieceAuthoring` |
| `Tests/DollhouseViewMathTests.cs` | new | see 6 |

## 5. Build phases

1. **Props leave the corridor.**
   - 1a. Components, the maths and its test, the three systems, the authoring on the crate, gravestone and fence post, the corridor written by `CoatMenuController`. With no shader work yet the piece simply switches off when its fade reaches 0. Capture: the coat open behind a crate, before and after.
   - 1b. The fade: the dither function, the prop graphs, and the outline spike in 3.2. Capture a piece at a quarter, half and three quarters faded, with outlines on.
2. **Grass and wheat.** The globals and the shader clip with its fade. Capture: the coat open in the wheat field.
3. **Mark the rest.** Trees, workstation, caravan, tree cards. Capture each.
4. **Interiors.** `BuildingInterior`, front and roof pieces, built with the first enterable building. Capture: outside, in the doorway, inside.
5. **Retire.** Move to `Tasks/Verification/`, write `verify-dollhouse-view.md`, update `Components.md`, `Systems.md`, `Shaders.md`, `Contracts.md` and the README row.

1a and 2 touch different files and run in parallel. 1b starts once 1a compiles.

## 5a. How the build session spends its budget

The build session orchestrates; small subagents write the code, as many in parallel as the files allow. Per the Subagent Delegation section of `CLAUDE.md`:

- Every edit goes to a `worker`, never `general-purpose`: at most two named files, the snippets it needs pasted into the brief, reading limited to named line ranges, the compile gate run before its report, a report of 30 lines or fewer. Checks go to a `verifier`.
- **Cut small and run wide.** One worker per row below; rows in the same wave are spawned in one message.
- **One worker per assembly per wave.** Two workers in one assembly each compile the other's half-written file during their own gate.
- A capped worker is never resumed; read its diff and brief a fresh one with what is left.
- Prefab edits, play mode and captures are the orchestrator's, through Unity MCP. Shader edits go to a worker that loads the `shader-edit` skill.

| Wave | Worker | Files (assembly) |
|---|---|---|
| 1 | A | `DollhouseViewComponents.cs` (Components) |
| 1 | B | `DollhouseViewMath.cs` (Utils) + `DollhouseViewMathTests.cs` (Tests) |
| 1 | C | `PaintedGrass.shader` + `PaintedTreeCard.shader` (Phase 2 shader half; no assembly) |
| 2 | D | `DollhousePieceAuthoring.cs` + `PlayerControllerAuthoring.cs` (Authoring) |
| 2 | E | `DollhouseDecisionSystem.cs` + `DollhouseFadeSystem.cs` (Systems) |
| 2 | F | `CoatMenuController.cs` + `GrassCarpetRenderer.cs` (MonoBehaviours) |
| 3 | G | `DollhouseApplySystem.cs` (Systems) |
| 3 | H | the dither function in the shared include + the first prop graph (Phase 1b) |
| 4 | one worker per remaining prop graph, in parallel | one graph each |

Wave 2 needs wave 1's types, and a new type is invisible to the offline gate across assemblies until the Editor has compiled it once (found in Coat Menu Phase 1). So after each wave the orchestrator merges, lets the Editor compile, and only then spawns the next wave; within a wave, a brief names the `CS0246`/`CS0103` errors the worker should expect and ignore.

## 6. Verification

- **Compile gate** after every `.cs` change: `python Tools/devloop/devloop.py gate game`.
- **One EditMode fixture,** `DollhouseViewMathTests`: a box on the line is touched; a box beside the line further away than the radius is not; a box behind the player or behind the viewer is not; a box that contains the whole line is touched; the fade step reaches exactly 0 and exactly 1 and never overshoots.
- **Captures** (play mode, unfocused) for each phase as listed above, the mid-fade ones with outlines on. The owner judges from those.
- **Owner play checks** go in `verify-dollhouse-view.md`: open the coat behind a crate, in wheat, beside the caravan; close it and everything is back; no prop is left hidden after a save and load made with the coat open.

## 7. Decisions

All settled by the owner on 2026-12-11 ("fade is the only change" to the defaults).

- [x] **DV-D4** (was DV-Q1) Nothing hides in normal play; only the coat view and interiors.
- [x] **DV-D5** (was DV-Q2) Pieces fade. They do not snap.
- [x] **DV-D6** (was DV-Q3) The shadow goes with the piece.
- [x] **DV-D7** (was DV-Q4) `GameManagerSystemGroup`, after `CameraVisibilitySystem`.
- [x] **DV-D8** (was DV-Q5) Cliffs and terrain walls do not hide.

One thing the build decides by capture and records here: how the outline passes treat a fading piece (3.2, Phase 1b).

## 8. Build log (2026-12-11)

Captures: `Tasks/Captures/DollhouseView/` (`01` before, `02` after behind a tree; `03` to `05` a gravestone at three quarters, half and a quarter shown; `06` gravestones and wheat gone; `07` closed, everything back). Taken in `_BigWorld.unity` with `CoatStage.prefab` instantiated at runtime and `RequestOpen()` driven from code.

What was built differently from sections 3 and 4, and why:

- **Bounds are in the root's local space** (`DollhousePiece.localBounds`), not world space. The caravan moves and the workstation is spawned at runtime; `DollhouseDecisionJob` transforms the box by the root's `LocalToWorld` each frame the corridor is on.
- **A baking system tags the renderers.** A baker cannot add components to other entities, so `DollhousePieceAuthoring` writes a baking-only buffer (`DollhouseRendererBakingElement`) and `DollhouseRendererBakingSystem` (`PostBakingSystemGroup`) adds `DollhouseRenderer` and `DollhouseFadeMaterialProperty` to every entity that draws, including the extra entities of a multi-material renderer.
- **Outline decision (3.2): option (b).** With the ink line left alone, a half-faded gravestone showed a solid wire box over the coat. `ViewSpaceNormalsCapture.shader` now reads the per-instance `_DollhouseFade` and clips the whole object while it is below 1, so a fading piece leaves the ink pass at once and the body dithers out without a line. Option (a) was not captured: a dithered normals buffer gives the edge detector a hole at every other pixel.
- **The grass corridor is measured on the ground plane.** A card's root sits on the ground and the coat camera is 2 m up, so a true capsule missed tall wheat right in front of the lens. `StitchDollhouseInsideCorridor` compares XZ only.
- **Corridor radius is 1.5 m** (`CoatMenuController.viewCorridorRadiusMetres`), the half width of the open coat at the player. 1 m left wheat over the coat's edge.
- **`DollhouseApplySystem` writes the `MaterialMeshInfo` bit only on the frame a piece reaches 0 or leaves it** (the material property doubles as "last applied"), so it never fights far-view culling, emotes or cutscenes on idle frames.
- **The fade lives in two graphs:** `3DShader` (caravan, gravestones) and `2DPaintedShader` (trees), through the node `Nodes/Utility/DollhouseDitherAlpha.hlsl`. Alpha clipping is now on for both graphs and for the six materials on `3DShader` (they stored it off, which overrode the graph).

What is marked: `BanditLootCrate`, `FencePost`, `FenceRail`, `StoneWallPost`, `StoneWallSegment`, `Workstation`, `tree1` (and through it `ResourceNodes/Tree`), `CaravanSim` and its variants, and the four cross gravestones in `_BigWorld_Sub`. Low stone walls are marked because they stood over the coat in the captures; DV-D8 is about terrain cliffs.

Known rough edges:

- **Props on URP Lit do not fade; they switch off a quarter second after the corridor opens.** The crate, fence, stone wall and workstation placeholder all use the stock `Lit` material, which cannot take the dither. They fade once they move to `3DShader`.
- The caravan and the workstation were marked but not captured.
- `ResourceNodes/Tree`'s stump card (`Painted/TreeCard`) is not a piece of its own; the tree card shader has the grass-style corridor clip instead.
- Phase 4 (interiors): `BuildingInterior` and the `interiorOwner` branch of the decision job exist and compile; nothing bakes a `BuildingInterior` yet and there is no `BuildingInteriorAuthoring`.
- Save and load with the coat open was not tried. Nothing dollhouse is saved, and the hidden state is recomputed every frame from the corridor.
