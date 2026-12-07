---
title: Citizen Entity Layout, Phase 1 build spec (root memory)
status: ready to build
created: 2026-12-07
parent: CitizenEntityLayout_System.md
spec-id: cel-p1
---

# Phase 1: root memory (M1 design entity, M2 buffer capacities, M4 ratchet)

Game code only (`Assets/_Scripts/`). **No edits under `Packages/`** (two other worktrees are in the toolkit).
Read `Assets/_Vault/Memories/Code/Components.md`, `Authoring.md`, `Systems.md` and `Gotchas.md` (grep for
"design", "LinkedEntityGroup", "IPersist", "moment") before the first edit. This phase is a memory saving
only; it must not change how a citizen looks or animates.

## 1. Decisions made for this build

- **`BodyPart` stays on the root** (deviation from M1). Three per-frame jobs read it with root components
  (`UnitFacingSystem.cs:64-72`, `CameraVisibilitySystem.cs:84-87`, `WindUpPresentationSystem.cs:93`). Its
  inline capacity drops from 32 to 16 (measured live length 16).
- **The design entity is a baker additional entity**, so it is in the prefab's `LinkedEntityGroup`: it is
  instantiated, remapped and destroyed with the root (Entities `LinkedEntityGroupBaking.cs` adds additional
  entities to the group). It has no transform components.
- **`ChangeDesignRequest` stays on the root as an empty enableable flag**; its three fields move to
  `ChangeDesignRequestPayload` on the design entity.
- **Save format does not change.** `SaveSerialization` writes and applies the design entity's `IPersist`
  components inside the root's record, so an old save still loads.
- **M4 is a Play-mode ratchet in the Editor, not an EditMode baking test** (no fixture in this repo bakes a
  unit prefab, and the dump tool already reads the live layout).

## 2. Contracts (pinned names)

```csharp
// Assets/_Scripts/Components/Units/DesignComponents.cs
public struct UnitDesignRef : IComponentData        // on the unit root; not IPersist
{
    public Entity designEntity;
}

public struct ChangeDesignRequest : IComponentData, IEnableableComponent { }   // root, flag only

public struct ChangeDesignRequestPayload : IComponentData                       // design entity
{
    public FixedList512Bytes<PaletteEntry> paletteChanges;
    public FixedList128Bytes<ShapeOverride> shapeOverrides;
    public AlternateColorMode alternateColorMode;
}
```

Design entity holds: `PersistedDesign`, `CharacterPalette`, `ChangeDesignRequestPayload`,
`DynamicBuffer<RandomTagOption>`. Root keeps: `UnitDesignRef`, `ChangeDesignRequest` (flag),
`RandomizeDesign`, `DesignReloadOnBake`, `DynamicBuffer<BodyPart>`.

Buffer capacities (M2), `[InternalBufferCapacity(n)]`:

| Buffer | File | Now | New |
|---|---|---|---|
| `BodyPart` | `Components/Units/BodyPartComponents.cs:9` | 32 | 16 |
| `RandomTagOption` | `Components/Units/DesignComponents.cs:45` | 8 | 0 (and off the root) |
| `Motivation` | `Components/AI/UtilityAiComponents.cs:72` | default | 0 (live 12, already on the heap) |
| `AttackFaction` | same, :82 | default | 0 |
| `RecentWaypoint` | same, :93 | default | 0 |
| `RecentInteraction` | same, :97 | default | 0 |
| `MotivationChangeRequest` | same, :136 | default | 0 |
| `PersonalityAttributes` | same, :63 | default | 0 |
| `ThreatEntry` | same, :86 | default | 4 |
| `UtilityActions` | same, :18 | default | 4 |
| `AvailableAttack` | `Components/Units/AttackComponents.cs:12` | default | 4 |
| `FakeRagdollLimb` | `Components/Units/FakeRagdollComponents.cs:32` | default | 0 (live 9, already on the heap) |
| `BakedDeathClipKey` | `Components/DeathTierConfig.cs:16` | default | 0 (moving it to the unit blob is not in this build) |
| `AbstractRouteWaypoint` | `Components/Terrain/AbstractSimulationComponents.cs:32` | 4 | 0 |

The three "4" values are a first guess (a standing citizen holds 0); the orchestrator measures a fight after
merge. Before lowering any buffer, grep its type for `.Capacity`, `EnsureCapacity`, `ResizeUninitialized`,
`AsNativeArray` over a fixed length, and `stackalloc`/fixed-size copies; report anything that assumed inline
storage. Toolkit and movement-package buffers (`RigPartRef`, `MergedGroupRef`, `BillboardRootElement`,
`PlaybackLayer`, `AStarPathWaypoint`) are **not** in this spec.

## 3. Read list (grep the member, read 40 lines either side)

| File (under `Assets/_Scripts/`) | Lines | What changes |
|---|---|---|
| `Authoring/Units/CharacterRigAuthoring.cs` | 55-85 | baker: `CreateAdditionalEntity(TransformUsageFlags.None, false, "Design")`, move the four components, add `UnitDesignRef` |
| `Systems/SpawnInitSystemGroup/DesignRandomizeSystem.cs` | 13-80 | `DesignRandomizeJob` reads `UnitDesignRef`; palette, design and tag buffer through lookups |
| `Systems/SpawnInitSystemGroup/DesignApplySystem.cs` | 40-90 | both main-thread queries hop through `UnitDesignRef` |
| `Systems/DesignSystemGroup/DesignChangeSystem.cs` | 45-100 | query the root flag + `UnitDesignRef`; payload, palette, design from the design entity |
| `Systems/HealthSystemGroup/ZombifySystem.cs` | 60-130 | `ZombifyJob` writes `ChangeDesignRequestPayload` through `UnitDesignRef`, enables the root flag |
| `Systems/SaveSystemGroup/SaveSerialization.cs` | 20-90 | `WriteEntity` / `ApplyEntity` also cover `UnitDesignRef.designEntity` |
| `Systems/SaveSystemGroup/PersistRegistry.cs` | 55-115 | read only: how `IPersist` types are found |
| `Systems/SaveSystemGroup/MomentSnapshot.cs` | 290-330 | read only: copies every `LinkedEntityGroup` entity; confirm `UnitDesignRef` is remapped on restore |
| `Systems/SaveSystemGroup/PersistentLoadSystem.cs` | 135-160 | read only: instantiate then apply |
| `Editor/ContentAuthoring/UnitEntityLayoutDump.cs` | 20-120 | ratchet reuses its query and byte sum |

**First step of the lead, before any edit:** one Haiku or Sonnet `verifier` greps every use of
`PersistedDesign`, `CharacterPalette`, `ChangeDesignRequest`, `RandomTagOption` across `Assets/` and
`Packages/` (`*.cs`) and returns `path:line` for each. Any reader not in the table above is added to a task
before Wave 1 starts. A missed reader is a compile error at best and a citizen with no colours at worst.

## 4. Tasks

- **Wave 1: the move (not parallel-safe: one contract, compile breaks until all land; run the workers in
  parallel but gate only after all four report)**
  - **T1.** `Components/Units/DesignComponents.cs`, `Authoring/Units/CharacterRigAuthoring.cs`: contracts and
    baker. `ChangeDesignRequest` is baked disabled as today.
  - **T2.** `DesignRandomizeSystem.cs`, `DesignApplySystem.cs`. The randomize job stays `ScheduleParallel`;
    one design entity belongs to one root, so the lookups carry `[NativeDisableParallelForRestriction]` with a
    one-line comment saying why that is safe.
  - **T3.** `DesignChangeSystem.cs`, `ZombifySystem.cs`.
  - **T4.** `SaveSerialization.cs` (+ `MomentSnapshot.cs` only if the read shows `UnitDesignRef` is not
    remapped). Fixture: extend `Tests/PlayMode/Save/MomentSnapshotTests.cs` or add
    `Tests/PlayMode/Save/DesignEntitySaveTests.cs`: a root with `UnitDesignRef` to a linked design entity
    holding a non-default `PersistedDesign` and `CharacterPalette` round-trips through
    `WriteEntity`/`ApplyEntity` onto a fresh root + design pair; and a moment snapshot restore leaves
    `UnitDesignRef.designEntity` pointing at the restored design entity, not the old one.
- **Wave 2 [parallel-safe]**
  - **T5 (M2).** `Components/AI/UtilityAiComponents.cs`, `Components/Units/BodyPartComponents.cs`.
  - **T6 (M2).** `Components/Units/AttackComponents.cs`, `Components/Units/FakeRagdollComponents.cs`; then a
    second worker for `Components/DeathTierConfig.cs`, `Components/Terrain/AbstractSimulationComponents.cs`.
  - **T7 (fixture).** `Tests/PlayMode/DesignEntityFlowTests.cs` (new): in a manual `World`, a root + design
    pair (a) is randomized by `DesignRandomizeSystem` (palette on the design entity changes, `RandomizeDesign`
    ends disabled), (b) takes a `ChangeDesignRequestPayload` + enabled flag through `DesignChangeSystem` and
    ends with the flag disabled and the palette changed. Each case must fail if the system is pointed back at
    the root.
  - **T8 (M4 ratchet).** `Editor/ContentAuthoring/UnitEntityLayoutRatchet.cs` (new): `[InitializeOnLoad]`,
    on entering Play mode waits until a unit root exists (same query as the dump tool, give up after 10 s),
    then `Debug.LogError` once if root bytes exceed `MaxRootBytes` or root chunk capacity is under
    `MinRootChunkCapacity`. Both are constants at the top of the file with a comment giving the date and the
    measured values; the lead sets them to today's baseline (7,704 bytes, capacity 1) and the orchestrator
    tightens them after measuring on the stage. No UI.
- **Wave 3.** Update `Assets/_Vault/Memories/Code/Components.md` (where design data lives now, the capacity
  rule) and `Contracts.md` (how to request a design change: write the payload on
  `UnitDesignRef.designEntity`, then enable the root flag).

## 5. Gate and report

Gate after Wave 1 and Wave 2 with the touched fixtures (`MomentSnapshotTests`, `DesignEntitySaveTests`,
`DesignEntityFlowTests`, `SmartHumanAiRangedTests`, `ColorPaletteResolveTests`, `DesignApplyUtilTests`).
Report: commits, gate verdicts, every reader found by the first-step grep and which task took it, buffers
lowered, anything that assumed inline storage. Not verifiable in the worktree, so say so: that a baked citizen
in Play has its colours, that `UnitDesignRef` remaps on `ECB.Instantiate`, root bytes and capacity. The
orchestrator checks those on the stage.
