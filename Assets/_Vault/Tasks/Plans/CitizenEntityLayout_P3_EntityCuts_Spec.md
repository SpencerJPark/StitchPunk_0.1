---
title: Citizen Entity Layout, Phase 3 build spec (cheap entity cuts)
status: ready to build
created: 2026-12-07
parent: CitizenEntityLayout_System.md
spec-id: cel-p3
---

# Phase 3: health bar on demand (E1) and pooled selection ring (E2)

Game code only (`Assets/_Scripts/`). **No edits under `Packages/`. No assets**: no prefab, material, shader or
scene edits in the worktree (a new shader on a branch jams the gate broker). The orchestrator makes the
shader, material and the two overlay prefabs and edits `MaleCitizen.prefab` on the stage after merge, with
before and after captures. Read `Assets/_Vault/Memories/Code/Systems.md`, `Authoring.md`, `Components.md` and
`Gotchas.md` (grep "HealthBar", "Selected", "moment", "ECB") before the first edit.

**E3 (collapse the empty transforms) is not in this spec.** The third level is the toolkit's baked "Merged
Root" (`MergedGroupBaking.cs:214-222`), not a prefab object, and ragdoll and billboard code hold references to
it. The orchestrator does E3 on the stage, under the parent plan's motion gate (section 7.1), or logs it as not
cut.

## 1. Decisions made for this build

- **Bars and rings are free-standing entities, not children of the unit.** They are not in any citizen's
  transform hierarchy and not in its `LinkedEntityGroup`. Each one names its unit; a system places it every
  frame. Few exist at once (damaged or selected units only).
- **The overlay owns the link, the unit holds no instance handle.** Each frame the system builds a map
  unit to overlay from the overlay query. That survives a moment commit (which replaces unit entities): an
  overlay whose unit is gone is released, a unit with no overlay gets one.
- **Health bar: made and destroyed on demand.** Shown while the unit is alive and (damaged or selected).
  This adds "selected at full health shows a full bar" to today's behaviour (owner decision D3).
- **Selection ring: pooled, never destroyed.** A free ring has `unit == Entity.Null` and scale 0.
- **Fill is a material property**, not a scaled pivot: one quad, shader draws background and fill.

## 2. Contracts (pinned names)

```csharp
// Assets/_Scripts/Components/Units/UnitComponents.cs
public struct HealthBarOverlay : IComponentData          // on the unit root; replaces HealthBar
{
    public Entity overlayPrefab;
    public float heightAboveUnit;                        // 2.6 on MaleCitizen
}

public struct HealthBarOverlayVisual : IComponentData    // on the bar entity
{
    public Entity unit;
}

[MaterialProperty("_HealthFill")]
public struct HealthBarFill : IComponentData             // on the bar entity, 0..1
{
    public float Value;
}

public struct Selected : IComponentData, IEnableableComponent   // unit root
{
    public Entity ringPrefab;        // was visualEntity (a baked child)
    public float showScale;
    public CommandType commandType;
}

public struct SelectionRing : IComponentData             // on the ring entity
{
    public Entity unit;              // Entity.Null = free in the pool
}
```

- `HealthBar` (the old component) is deleted. `HealthBarAuthoring` moves to the unit root: fields
  `GameObject healthBarOverlayPrefab`, `float heightAboveUnit = 2.6f`; its baker adds `HealthBarOverlay` with
  `GetEntity(healthBarOverlayPrefab, TransformUsageFlags.Dynamic)`, and adds nothing when the prefab is null
  (the old prefabs have no value for the new field until the orchestrator edits them).
- New `Authoring/Units/HealthBarOverlayVisualAuthoring.cs`: on the bar prefab; bakes `HealthBarOverlayVisual`
  and `HealthBarFill { Value = 1 }`.
- `MinionAuthoring.selectedVisual` keeps its name and type (`GameObject`) so serialized data survives; it will
  point at a ring prefab asset. Its baker writes `Selected.ringPrefab`.
- `SelectionVisualAuthoring` (already bakes `SelectionColor`) also bakes `SelectionRing { unit = Entity.Null }`.
- Shader property names the orchestrator will use: `_HealthFill` (float), existing `_SelectionColor`.
- Mapper flagged: `HitVisual` (`UnitComponents.cs:47-51`) and `SelectionColor` (`:82-86`) both bind
  `_SelectionColor` with different types. Do not fix it here; report whether both can sit on one entity.

## 3. Read list (grep the member, read 40 lines either side)

| File (under `Assets/_Scripts/`) | Lines |
|---|---|
| `Components/Units/UnitComponents.cs` | 40-90 |
| `Authoring/Units/HealthBarAuthoring.cs` | whole (21 lines) |
| `Authoring/Units/MinionAuthoring.cs` | 9-44 |
| `Authoring/Units/SelectionVisualAuthoring.cs` | whole (22 lines) |
| `Systems/HealthSystemGroup/HealthBarSystem.cs` | whole (73 lines) |
| `Systems/PresentationSystemGroup/SelectedVisualSystem.cs` | whole (52 lines) |
| `Systems/AnimationSystemGroup/VisualBillboardSystem.cs` | 11-90 (where the camera rotation comes from) |
| `Systems/SpawnInitSystemGroup/SpawnStateInitSystem.cs` | grep `Selected` |
| `Editor/ContentAuthoring/UnitEntityLayoutDump.cs` | 182-196 (classifies by `HealthBar`) |

**First step of the lead:** a `verifier` greps `HealthBar\b`, `barVisualEntity`, `healthEntity`,
`visualEntity` and `HealthBarAuthoring` across `Assets/**/*.cs` and returns `path:line`; any reader not listed
here joins a task.

## 4. Tasks

- **Wave 1 [parallel-safe after T1 lands; T1 first, alone]**
  - **T1 (contracts + bakers).** `Components/Units/UnitComponents.cs`, `Authoring/Units/HealthBarAuthoring.cs`.
    Then a second worker: `Authoring/Units/MinionAuthoring.cs`,
    `Authoring/Units/SelectionVisualAuthoring.cs`. Then a third: new
    `Authoring/Units/HealthBarOverlayVisualAuthoring.cs` and the `UnitEntityLayoutDump.cs` classification.
- **Wave 2 [parallel-safe]**
  - **T2 (health bar system).** `Systems/HealthSystemGroup/HealthBarSystem.cs` (stays in `HealthSystemGroup`,
    `OrderLast`). Each update:
    1. Build `NativeHashMap<Entity, Entity>` unit to bar from all `HealthBarOverlayVisual`.
    2. For each bar: if its unit no longer exists, or the unit is dead, or (at full health and not selected),
       destroy the bar through the end-of-simulation ECB. Otherwise write `HealthBarFill.Value` =
       health / max, and place it: `LocalTransform` position = unit position + up times `heightAboveUnit`,
       rotation = the same camera-facing rotation `VisualBillboardSystem` gives a billboard, scale 1; also
       write `LocalToWorld` so the bar does not trail a moving unit by a frame (keep the prefab's
       `PostTransformMatrix` in that matrix).
    3. For each unit with `HealthBarOverlay` + `Health` that should show a bar and is not in the map:
       instantiate `overlayPrefab` through the ECB and set `HealthBarOverlayVisual.unit`.
    Jobs are scheduled, never `.Run()`; a main-thread `SystemAPI.Query` loop is acceptable for the bar pass
    because bars are few, but the unit pass over every citizen must be a Burst `IJobEntity` with a parallel
    ECB writer. `Selected` is read with `EnabledRefRO` named `selectedEnabled`; units without `Selected`
    count as not selected.
    Fixture `Tests/PlayMode/HealthBarOverlayTests.cs`: full health and not selected makes no bar; damaged
    makes exactly one bar within two updates and never a second; fill equals health / max; healed back to
    full destroys it; dead destroys it; unit destroyed destroys it; selected at full health shows a bar with
    fill 1; the bar's position is the unit's plus the height.
  - **T3 (ring pool).** `Systems/PresentationSystemGroup/SelectedVisualSystem.cs` (stays in
    `LateSimulationSystemGroup`). Each update: build unit to ring map from `SelectionRing`; release a ring
    (unit = Null, scale 0) when its unit is gone or `Selected` is disabled; for each enabled `Selected` with
    no ring, take a free ring or instantiate `ringPrefab` through an ECB; for each held ring write
    `SelectionColor` from `commandType` as today, `LocalTransform` (unit position + the prefab's own local
    offset and rotation, scale `showScale`) and `LocalToWorld`. The ring keeps the prefab's rotation (flat on
    the ground, X 90); read it once from the prefab entity, do not hard-code it.
    Fixture `Tests/PlayMode/SelectionRingPoolTests.cs`: select makes one ring at the unit; deselect frees it
    (scale 0, unit Null) and does not destroy it; a second select reuses the same ring entity; two selected
    units hold two different rings; a destroyed selected unit frees its ring; a unit entity replaced by a
    new entity with `Selected` enabled gets a ring within two updates.
- **Wave 3.** Any reader found by the first-step grep. Then update `Assets/_Vault/Memories/Code/Systems.md`
  and `Components.md`: bars and rings are free-standing, the overlay owns the link, how to add a bar or ring
  to a new unit prefab.

Every new test must fail when its fix is reverted, or it is deleted.

## 5. Gate and report

Gate each wave with `HealthBarOverlayTests`, `SelectionRingPoolTests`, `SystemPlacementConformanceTests`,
`SmartHumanAiRangedTests`. Report: commits, gate verdicts, readers found and handled, the `_SelectionColor`
answer, and what is unverified. Until the orchestrator edits the prefabs, a baked citizen has **no bar and no
ring**; that is expected on this branch and must be said in the report, not hidden.
