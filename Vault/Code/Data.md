---
tags: [memory, code, data, scriptableobjects, blobAssets]
related: "[[Authoring]], [[Components]], [[Systems]]"
---

# Data — Context

All runtime data is either an **enum**, a **ScriptableObject**, or a **BlobAsset**. SOs are editor-time only; BlobAssets are the Burst-safe runtime form. See [[RULES]] for the mandate against managed types in jobs, and [[Authoring]] for the baker pattern that bridges SO → BlobAsset.

---

## ScriptableObject Pattern

Every SO is a typed list with a `Get(EnumType)` lookup:

```csharp
[CreateAssetMenu(fileName = "FooLibrary", menuName = "StitchPunk/Foo Library")]
public class FooLibrarySO : ScriptableObject {
    public List<FooSO> elements = new List<FooSO>();

    public FooSO Get(FooType type) {
        foreach (FooSO fooSO in elements) {
            if (fooSO.type == type) return fooSO;
        }
        return null;
    }
}
```

- The enum value on each element SO is the lookup key.
- Linear search is fine — this only runs at bake time, never at runtime.

---

## BlobAsset Baking Pattern

Runtime systems never access SOs. Instead, `PostBakingSystemGroup` bakes each SO into a BlobAsset stored on a singleton entity. See [[Systems]] for where PostBakingSystemGroup sits in the execution order.

1. **SO** (`Data/SOs/`) — editor-facing data
2. **Blob struct** (`Data/Structs/`) — Burst-safe mirror of the SO data
3. **Baking system** (`Systems/PostBakingSystemGroup/`) — reads SO, writes blob, stores on singleton
4. **Runtime system** — calls `SystemAPI.GetSingleton<LibraryComponent>()` to get the blob ref

The blob holder [[Components]] (e.g. `AnimationLibrary`, `UnitDataLibrary`) are singletons documented in `EntityLibraries.cs`.

---

## Key SOs

| SO | Enum Key | Purpose |
|---|---|---|
| `UnitLibrarySO` + `UnitSO` | `UnitType` | Unit stats, prefab refs, base motivation weights, `animationDirections` (turn granularity, default `Six`), `maxHealth` (spawn+max health, stamped onto the entity by `UnitHealthInitSystem` — the prefab's `HealthAuthoring` numbers are a fallback for scene-placed units only), and validate-only `rig`/`clipSet` (the prefab's `ActorAuthoring` stays the runtime source of truth; a disagreement warns via `UnitSO.DescribeRigMismatch`, it is never pushed onto the entity). Clip fields are `DirectionSetAsset`, not `ClipAsset`. Attack damage is **not** duplicated here — it stays on `AttackSO`, reached through `UnitSO.attacks` |
| `DirectionSetAsset` — **lives in the toolkit** (`Packages/com.dotsanimationtoolkit/Authoring/Assets/`, namespace `DotsAnimationToolkit.Authoring`), no library; referenced directly by `UnitSO`/mapping fields | — | Five east-side `ClipAsset` slots (`southEast/northEast/south/north/east`) + an authoring-intent `targetDirections`; effective `AnimationDirections` **derived** from fill pattern via `TryGetEffectiveDirections` (never declared). Bakes to the game-side `DirectionSetBlob` via `DirectionSetBakeUtil.Bake`, which warns on an invalid pattern (rounding down) and on a valid one authored below its target. Authored through the Clip Editor's **2D Direction Sets** pane. See `Systems_Animation.md` (facing) |
| `AnimationLibrarySO` + `AnimationClipSO` | `AnimationType` | All animation clip data — used by [[Systems_Animation]] |
| `AttackLibrarySO` + `AttackSO` | `DamageSource` (was `AttackType`) | Attack stats, ranges, damage + ragdoll response (`ragdollForce`/`launchForceX/Y`/flail/spin/restitution). Optional `ragdollProfile` (`RagdollProfileSO`) — flattened over the inline fields at bake by `AttackLibraryBakingSystem` |
| `RagdollProfileSO` | — (flattened into `AttackBlob`) | Shared ragdoll response for a family of attacks (launch, flail, spin, restitution). Referenced by `AttackSO.ragdollProfile`; zero runtime indirection |
| `RagdollConfigSO` | — (flat singleton) | Global ragdoll sim tuning (gravity, drag, restitution, bounce/sleep thresholds, corpse-stack cells). Baked to the `RagdollSimConfig` singleton by `RagdollSimConfigAuthoring` — NOT a blob; systems have identical built-in fallbacks |
| `BehaviorLibrary` + `BehaviorSO` / `UtilityActionSO` | `ActionType` | Behaviour command sequences + consideration curves, read by `ConsiderationScoringSystem` and `BehaviorExecutionSystem` — see [[Systems_AI]] |
| `BuildingTypeListSO` + `BuildingTypeSO` | `BuildingType` | Building stats and prefab refs |
| `ResourceTypeListSO` + `ResourceTypeSO` | `ResourceType` | Resource display names, icons, caps |
| `ItemLibrarySO` + `ItemSO` | `ItemType` | Item `ItemCategory` + effect data (heal amount, satisfied motivation, restoration, pickup range) — used by `ItemAwarenessSystem`; consumed downstream by `ItemConsumeSystem` (consumables) / `ItemEquipSystem` (weapons) via `PickupBehaviour` + `RequestPickup`. Baked by `ItemLibraryBakingSystem` into `ItemLibraryBlob` (holder: `ItemLibrary`) |
| `PartLibrarySO` + `UnitPartSO` | `UnitPartId` | **CharacterRig** per-part DESIGN config (`variant` = `PartVariant`, default `Male`, baked to `PartDef.variant`, nothing reads it yet; design only — ragdoll lives on `RagdollJointSO`): free-text shape-tag `group` + optional `textureArray` ref + a list of `PartDesign`s, each bundling a tagged texture span (`useFullTextureRange` (default on) resolves to `[0, textureArray.depth-1]` at bake — warns to a single slice if the array is unassigned; untick for hand-authored `minTextureIndex`/`maxTextureIndex`/`step`) with 3 `PaletteSlot`s (`{palette, useFullRange, minColorIndex, maxColorIndex, useAlternateColor}` → `_BaseColor`/`_SecondaryColor`/`_TertiaryColor`; `useFullRange` (default on) = whole palette, no index bookkeeping — bakes a `[0, short.MaxValue]` window that the resolve clamp trims to the palette length), so shape + colour switch together. Purely descriptive — what a spawn may roll is decided by `CharacterRigAuthoring.randomTags`. Baked by `PartLibraryBakingSystem` into `PartLibraryBlob` (`PartDef` entries with nested `BlobArray<PartDesignDef>`; holder: `PartLibrary`). Read by design (`DesignRandomize`/`Apply`/`Change`) + `CharacterRigBakingSystem` |
| `ColorPaletteLibrarySO` + `ColorPaletteSO` | `ColorPaletteType` | **Colour palettes** — the single source of truth for every colour. Each `ColorPaletteSO` = one palette of `ColorVariation { color, hasAlternative, alternative }` entries — `alternative` is that entry's zombie/converted variant, shown in alternate-colour mode; `hasAlternative` unchecked bakes the main colour into both slots (alt mode leaves the entry unchanged) (colour alpha = layer blend strength on secondary/tertiary part slots). Baked by `ColorPaletteLibraryBakingSystem` into `ColorPaletteLibraryBlob` (enum-indexed `ColorPaletteDef` slots of `ColorBlob` pairs, converted **sRGB → linear** at bake because the DOTS MaterialProperty upload is raw; unauthored slots get a 1-entry white fallback; holder: `ColorPaletteLibrary` in `EntityLibraries.cs`). Read by `DesignRandomizeSystem` (colour roll) + `DesignApplyUtil.ResolveColor`; the palette type doubles as the colour sharing group per character |
| `RagdollJointSO` | — (per joint kind, referenced by `RagdollJointAuthoring`) | **Ragdoll joint physics** — settle speed, flail `segmentLength`/`weight`, landing `zones`. One asset per joint KIND (elbow, knee, neck), shared across rigs; baked per-joint into `RagdollJointBakeData` + the `RagdollLandingZone` buffer by `RagdollJointAuthoring.Baker`. Fully separate from the design pipeline (`UnitPartSO`/`PartLibraryBlob` carry no ragdoll data) |
| `WeatherAudioSO` (`Data/Weather/`, wx2b 2026-12-15) | — (never baked) | **Weather sounds** behind one asset (Weather_System.md DECISION 6): close and distant thunder clips (split at `closeThunderWithinMetres`), rain and wind loops, volume ranges, loop smoothing. A presentation-only exception to the SO → blob rule: read directly by the `WorldAtmosphereDriver` MonoBehaviour (`weatherAudio`), no system touches it. Placeholder asset `Assets/ScriptableObjects/Weather/WeatherAudio_Placeholder.asset` (made in the Editor), clips from `Tools/devloop/audio/make_weather_placeholders.py`; details in [[Terrain]] |

---

## Key Enums (`Data/Enums/`)

| Enum | Values | Used For |
|---|---|---|
| `AnimationType` | 45+ | Identifies every animation clip |
| `AnimationTarget` | 36+ | Names every animatable body part quad |
| `AnimationLayerType` | 7 | Base / Direction / Action / Face / Eyes / Mouth / Override |
| `ActionType` | 22 | AI action identifiers |
| `NeedType` | 13 | None / Hunger / Energy / Fun / Social / Comfort / Bladder / Safety / Movement / SelfPreservation / SelfDefence / BloodLust / Work (`Data/Enums/AiEnums.cs`; renamed from `MotivationType`) |
| `UnitType` | 4 | MaleCitizen / FemaleCitizen / MaleZombie / FemaleZombie |
| `BuildingType` | 7 | Building categories |
| `Direction` / `AnimationDirections` | 8 / 5 | **Toolkit-owned** (`DotsAnimationToolkit.Direction`/`.AnimationDirections`, `DirectionEnums.cs`) — the game's own copies + `DirectionUtils` were deleted 2026-08-29 (superseded by `FacingResolver`); `using DotsAnimationToolkit;` wherever these appear now |
| `ItemType` | 10 | Held + consumable item types (weapons, Bandage/MedKit/Bread/Water) |
| `ItemCategory` | 5 | None / Weapon / Healing / Food / Drink — drives the `ItemConsumeSystem` consume-vs-equip branch |
| `ColorPaletteType` | 6 | `byte`-backed (`ColorEnums.cs`): None / World / Skin / Blood / Hair / Shirts — indexes `ColorPaletteLibraryBlob`; doubles as the per-character colour sharing group (one rolled index per type). No zombie palettes — conversion looks are each entry's `alternative` colour. Append-only |

---

## UnitSO vs UnitLibrarySO

`UnitSO` is a per-unit-type data asset (stats, prefab refs, default motivation values). `UnitLibrarySO` is the registry that holds all `UnitSO`s and bakes them together into `UnitLibraryBlob`. When adding a new unit type, you need both — see [[Authoring]] for the full setup steps.

`UnitSO.becomesUnitType` / `UnitDataBlob.becomesUnitType` (`UnitType`, default `None`) declares the unit's revived/converted form (e.g. `MaleCitizen → PlayerZombie`). `None` = does not convert. Read by `ReviveRequestSystem` to drive `SwapBrainSystem` (see [[Systems]]).

---

## Tuning constants (`Data/ConstGameData.cs`)

`ConstGameData` is the game's **main tuning file** (owner, 2026-12-15): every hard-coded feel, look, balance and budget number lives here instead of at the top of its system. Plain `static class`, all `const`, so Burst inlines the values; edit a number and recompile. Every game assembly references `StitchPunk.Data`, `StitchPunk.Core` included since 2026-12-15, so render features and Core helpers read it too.

Layout: physics layers, pathfinding costs and `SCORING_CURVE_RESOLUTION` at the top, then one nested class per feature: `Display` (frame-rate lock), `Outlines`, `Shadows`, `Grass`, `Weather`, `Performance`, `CameraView`, `World`, `Player`, `Combat`, `AI`, `Minions`, `CrowdLife`, `Population`, `Caravan`, `CaravanDriving`, `Hud`, `Markers`, `Menus`. Each block opens with a `// SourceType` comment naming the code that reads it.

```csharp
ConstGameData.UNITS_LAYER                                   // 6
ConstGameData.Display.TARGET_FRAME_RATE                     // -1 = uncapped; ignored while VSync is on
ConstGameData.Outlines.SILHOUETTE_OUTLINE_THICKNESS          // unit silhouette outline
ConstGameData.Outlines.WORLD_EDGE_OUTLINE_THICKNESS          // RobertsCross edge outline
```

**What goes in:** durations, cooldowns, speeds, distances, radii, angles, thresholds, chances, multipliers, per-frame budgets, pool caps, HUD pixel sizes. **What stays local:** string ids, shader names and keywords, bit masks, enum-like indices, memory capacities, hash salts, epsilons, format versions, sentinels, aliases of `AIPriorityTier`, and anything that must match baked or saved data. Editor tooling (`Editor/`), debug tools (`MonoBehaviours/Debug/`) and terrain bake geometry (`Utils/Terrain/`) keep their own constants.

Gotchas:
- **The outline render features no longer serialize colour, thickness, thresholds, inner line or glow.** `Game_Renderer.asset` still carries the old YAML values (`outlineColor`, `outlineThickness: 1` / `10` and friends); they are ignored. Layer mask, materials and pass event are still on the asset. Colours are `static readonly Color` (C# has no const Color).
- **`OutlineAuthoring` bakes `UNIT_SPRITE_OUTLINE_WIDTH` and `UNIT_SPRITE_OUTLINE_COLOUR` for every unit** (they were per-prefab fields; only MaleCitizen used them, at the same values: 2, white). Baker version bumped to 2.
- **Frame-rate lock:** `UserSettings.ApplyVideo` applies `Display.TARGET_FRAME_RATE` at startup until the player saves video settings; after that their Settings choice wins.
- The terrain tile size is format data, not tuning: copies point at `TerrainTileData.TileSizeMetres`.
- **`Squads` is the one squad palette (OS-D25, 2026-12-15):** `GetSquadColour(int squadIndex)` returns sRGB `float4`s (1 red, 2 blue, 3 green, 4 yellow; 0 or out of range = `NEUTRAL_COLOUR`), a `switch` rather than a static array so Burst jobs call it. `SquadHudUI`, `SelectedVisualSystem` (converts to linear, it writes a `[MaterialProperty]`) and `UnitSelectionCursorUI` read it. The Rive selection box keeps its own `SelectionColor` enum (Red/Blue/Green/Yellow, no neutral) in `UnitSelectionBoxUI`.

Designer-tweakable values (e.g. `animationFrameRate`) are **not** here — they live in `GameSettings` on the GameData entity (see [[Components]]) and are saved/loaded per slot.

---

## BlobLibraryUtils (`Utils/BlobLibraryUtils.cs`)

Static helper class used by `PostBakingSystemGroup` baking systems. Provides:
- `BuildEnumLookup<TSO>()` — builds `Dictionary<int, TSO>` from a SO list (handles null entries)
- `EnumCount<TEnum>()` — returns declared value count for an enum
- `FillWithPreFill<TSO, TItem>()` — pre-fills all slots with defaults, then overwrites from SO list (Attack pattern)
- `FillWithLookup<TSO, TItem>()` — fills slots via Dictionary, calling mapper or defaultFactory per slot (Item pattern)

`SystemAPI.Query<T>()` is source-generator–bound to the ISystem struct, so the query loops (SO extraction, blob assign, dispose) must stay inline in each system.

---

## Save File DTOs (`Data/Structs/SaveFile.cs`)

Plain C# classes with `[Serializable]` for `JsonUtility`. **These hold only JsonUtility-safe primitives** (strings, ints, arrays) — `JsonUtility` still can't serialize `float3`/`quaternion`/`Entity`, so component state is captured generically as **Base64 raw bytes** inside `ComponentRecord.data` (the ECS types ride inside the blob, never as raw fields). The hand-written `PlayerSaveData`/`SettingsSaveData` are gone — see the generic serializer in [[Systems]] (SaveSystemGroup).

```
SaveFile
    int             version
    SaveHeader      header
    EntityRecord[]  entities

SaveHeader
    long    timestampUnix
    double  totalPlaySeconds
    string  sceneLabel

EntityRecord
    string            role           — "Player" | "GameData" (SaveRoles constants)
    ComponentRecord[] components

ComponentRecord
    string  type       — assembly-qualified type name (short-name fallback on load)
    bool    enabled    — for IEnableableComponent; ignored otherwise
    string  data       — Base64 of the component struct's raw bytes
```

The encoder (`SaveSerialization.cs`) is a swappable seam — a future named-field JSON encoder (migration-resilient) can replace the raw-bytes one without touching the DTO or systems. Save files are written to `Application.persistentDataPath/save_slot_N.json`. Use `SavePaths.GetSlotPath(slot)` to resolve the path.

## Part sheets (`Data/Units/PartSheetSet.cs`, 2026-12-07)

`PartSheetSet` is one character part object drawn from sheet slices in one draw: sheets (at most 8), slots (at
most 16), one pose a slot a drawn view, a six-entry facing map. `PartSheetLayoutTable` turns it into the texture
`Units/PartSheet.shader` reads; the row order there and in the shader must match. `SliceFor` is the slice rule.
Spec: `Specs/UnitPartSheets_System.md`.
