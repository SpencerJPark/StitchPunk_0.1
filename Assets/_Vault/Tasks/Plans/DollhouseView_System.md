# Dollhouse View — things in front of the player go away

> Status: 📝 specced 2026-12-11, not built. Decision ids are `DV-D` (settled by the owner or by the code check) and `DV-Q` (open, each has a default the build uses unless the owner says otherwise).

## 1. Context

The owner, 2026-12-11, after the Coat Menu Phase 1 captures (`Tasks/Captures/CoatMenu_Phase1/05_open_belt_to_chin.png`): with the low coat camera a crate and a wheat plant standing between the camera and the player drew over the coat. The coat must never be drawn over the world (Coat Menu CM-D12). Instead:

1. Objects in front of the player disappear. "Think like a dollhouse."
2. It applies in the coat view, and when the player enters a building interior: the front of the building disappears.
3. It is whole pieces going away, not a hole cut through them.

### What the code check found (2026-12-11)

| Fact | Where | Consequence |
|---|---|---|
| Props, units and caravans are Entities Graphics entities; `MaterialMeshInfo` is an `IEnableableComponent` | `RenderMeshArray.cs:36` (Entities Graphics) | A whole entity can be hidden by switching one bit off. No structural change, no shader work, and it vanishes from every pass at once. |
| The outline passes do not use the object's own fragment shader: the normals capture uses `overrideMaterial`, the silhouette feature draws the object's own passes | `Shaders.md:555` | A dithered fade in the prop shaders would leave full outlines floating or add speckle. Hiding the entity avoids this completely. This is why the first version hides and does not fade. |
| Grass and wheat cards are not entities: `GrassCarpetRenderer` draws per-chunk meshes with `Graphics.RenderMesh` | `GrassCarpetRenderer.cs:466, 569` | Entity hiding cannot reach them. They need a clip in `PaintedGrass.shader`, driven by global shader values. Grass has no depth pass (`Shaders.md:566`), so clipping it adds no outline noise. |
| `_TerrainFocusPosition` is already published every frame as the close camera's follow target | `StrategicRigDriver.cs:89` | The grass clip gets its own globals; this one is not the camera-to-player line. |
| Per-instance material overrides are an established pattern | `BodyPartComponents.cs:63`, `UnitComponents.cs:55` | Available for a later fade (DV-Q2). |
| No occluder, see-through or x-ray code exists in the game | grep | Nothing to reuse or collide with. |
| No enterable building exists yet | grep | The interior half is specced here and built when the first interior is. |

## 2. Skills Needed

`dots-authoring-baker` (one authoring component for props, one for building fronts), `dots-system-scaffold` (two systems), `shader-edit` (the grass clip), `dots-test` (one EditMode fixture for the corridor maths).

## 3. Design

### 3.1 Two reasons a piece hides (DV-D1)

| Reason | Trigger | What hides |
|---|---|---|
| **View corridor** | The coat is opening, open or closing (`CoatMenuOpen` enabled on the player) | Every marked piece whose bounds touch the corridor: a capsule from the coat camera's final position to the player's chest |
| **Interior** | The player is inside a building's interior volume | That building's marked front pieces, and its roof |

Normal play is unchanged: nothing hides while the player simply walks behind a crate. ← DECISION DV-Q1

Both reasons end in the same switch, so a piece hidden for two reasons stays hidden until both end.

### 3.2 Hiding is all or nothing (DV-D2)

A prop is usually several entities (a root plus child renderers). The baker measures the combined bounds of the whole prop and every renderer entity of it points back at the root. The corridor test runs against the combined bounds, so a crate never loses half of itself. The first version snaps: hidden or shown, no fade. ← DECISION DV-Q2

Hidden pieces stop casting shadows too, because the entity is not drawn at all. ← DECISION DV-Q3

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

// On a prop root (or a building front root). Combined bounds of every renderer in the prop, in world space; props do not move.
public struct DollhousePiece : IComponentData
{
    public AABB worldBounds;
    public Entity interiorOwner;      // Entity.Null for a plain prop; the building for a front piece
}

// On the same root. Enabled = hidden right now.
public struct DollhouseHidden : IComponentData, IEnableableComponent { }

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

Group: `GameManagerSystemGroup`, after `CameraVisibilitySystem` (the other camera-driven presentation state lives there). ← DECISION DV-Q4

1. **`DollhouseDecisionSystem`**: one `IJobEntity` over `DollhousePiece` roots. Hidden when (the player's `PlayerViewCorridor` is enabled and `DollhouseViewMath.CapsuleTouchesBounds` is true and `interiorOwner` is null) or (the player is inside the `BuildingInterior` of `interiorOwner`). Writes the `DollhouseHidden` bit.
2. **`DollhouseApplySystem`**: one `IJobEntity` over `DollhouseRenderer`, sets the `MaterialMeshInfo` bit from the root's `DollhouseHidden` through a `ComponentLookup`. It only ever touches entities that carry `DollhouseRenderer`, so it cannot fight LOD or despawn on anything else.

The world is paused while the coat is open, but systems still tick with a zero time step, so both run.

### 3.5 Grass and wheat

`GrassCarpetRenderer` publishes three globals each frame while the corridor is on (`_DollhouseViewerPosition`, `_DollhousePlayerPosition`, `_DollhouseRadius`, radius 0 when off). `PaintedGrass.shader` clips a card whose root lies inside the capsule; the test is per card root, not per pixel, so a card leaves whole. `PaintedTreeCard.shader` gets the same clip.

### 3.6 What is marked

A new authoring component, `DollhousePieceAuthoring`, on prop prefabs: crates, gravestones, fence posts, trees, the workstation, the caravan. Units are never marked. Terrain cliffs are not marked in the first version. ← DECISION DV-Q5

### 3.7 The coat side

`CoatMenuController` fills and enables `PlayerViewCorridor` when it enables `CoatMenuOpen`, and disables it when the close finishes. Nothing else in the Coat Menu changes.

## 4. File manifest

| File | New or changed | What |
|---|---|---|
| `Components/Player/DollhouseViewComponents.cs` | new | the five components above |
| `Authoring/Structures/DollhousePieceAuthoring.cs` | new | bakes `DollhousePiece`, `DollhouseHidden` (disabled) on the root and `DollhouseRenderer` on each renderer |
| `Authoring/Buildings/BuildingInteriorAuthoring.cs` | new (Phase 4) | bakes `BuildingInterior`; its front and roof children get `DollhousePieceAuthoring` with the owner set |
| `Utils/DollhouseViewMath.cs` | new | capsule against bounds, point inside bounds; pure and static |
| `Systems/GameManagerSystemGroup/DollhouseDecisionSystem.cs` | new | 3.4 |
| `Systems/GameManagerSystemGroup/DollhouseApplySystem.cs` | new | 3.4 |
| `Authoring/Player/PlayerControllerAuthoring.cs` | changed | bake `PlayerViewCorridor`, disabled |
| `MonoBehaviours/CoatMenuController.cs` | changed | write the corridor |
| `MonoBehaviours/Terrain/GrassCarpetRenderer.cs` | changed | publish the three globals |
| `Shaders/Terrain/PaintedGrass.shader`, `PaintedTreeCard.shader` | changed | the clip |
| Prop prefabs | changed | add `DollhousePieceAuthoring` |
| `Tests/DollhouseViewMathTests.cs` | new | see 6 |

## 5. Build phases

1. **Props leave the corridor.** Components, the maths and its test, the two systems, the authoring on the crate, gravestone and fence post, the corridor written by `CoatMenuController`. Capture: the coat open behind a crate, before and after.
2. **Grass and wheat.** The globals and the shader clip. Capture: the coat open in the wheat field.
3. **Mark the rest.** Trees, workstation, caravan, tree cards. Capture each.
4. **Interiors.** `BuildingInterior`, front and roof pieces, built with the first enterable building. Capture: outside, in the doorway, inside.
5. **Retire.** Move to `Tasks/Verification/`, write `verify-dollhouse-view.md`, update `Components.md`, `Systems.md`, `Shaders.md`, `Contracts.md` and the README row.

Phases 1 and 2 touch different files and can run in parallel.

## 6. Verification

- **Compile gate** after every `.cs` change: `python Tools/devloop/devloop.py gate game`.
- **One EditMode fixture,** `DollhouseViewMathTests`: a box on the line is touched; a box beside the line further away than the radius is not; a box behind the player or behind the viewer is not; a box that contains the whole line is touched.
- **Captures** (play mode, unfocused) for each phase as listed above. The owner judges from those.
- **Owner play checks** go in `verify-dollhouse-view.md`: open the coat behind a crate, in wheat, beside the caravan; close it and everything is back; no prop is left hidden after a save and load made with the coat open.

## 7. Open decisions

- [ ] **DV-Q1** Does anything hide in normal play when the player walks behind it? Default: no, only the coat view and interiors, as the owner's second message said.
- [ ] **DV-Q2** Snap or fade. Default: snap in the first version. A fade needs the outline passes to fade too, which is its own piece of shader work.
- [ ] **DV-Q3** Do hidden pieces keep casting shadows? Default: no, the shadow goes with the piece.
- [ ] **DV-Q4** Group placement: `GameManagerSystemGroup` after `CameraVisibilitySystem`. Default as written.
- [ ] **DV-Q5** Do cliffs and terrain walls hide in the coat view? Default: no; if a cliff blocks the view the coat camera is the thing to move.
