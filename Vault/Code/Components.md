---
tags: [memory, code, components, ecs]
related: "[[Systems]], [[Authoring]], [[Data]]"
---

# Components — Context

Component files are **pure data structs**. No methods, no logic, no Unity API calls. See [[RULES]] for the broader coding conventions and [[Authoring]] for how components get baked onto entities.

---

## Conventions

- `IComponentData` — single value or small fixed set of values on an entity.
- `IBufferElementData` — variable-length list on an entity (e.g. `ActionOption` buffer for scored actions).
  - **Capacity rule (Citizen Entity Layout M2, 2026-12-07):** a buffer on a unit root gets an explicit `[InternalBufferCapacity(n)]` sized to its measured live length — the default (128 bytes / element size) burns root chunk space on every unit. Use 0 when the live length is usually 0 or already spills to the heap; measure with `Stitch Punk/Diagnostics/Dump Unit Entity Layout`. `UnitEntityLayoutRatchet` logs an error on Play if root bytes or chunk capacity regress past its constants.
- `IEnableableComponent` — tag or component that can be toggled on/off without structural change. Prefer this over adding/removing when the component will toggle frequently.
- Group related components in one file (e.g. `UtilityAiComponents.cs`, `UnitComponents.cs`).
- Never put helper methods or logic inside a component. If you need a helper, put it in the matching `Utils/` file.

---

## Component Files

| File | Path | Contains |
|---|---|---|
| `UtilityAiComponents.cs` | `Components/AI/` | The whole utility-AI surface: `UtilityBrain`, `PlayerUnitBrain`, `UtilityActions` buffer, `StateMachine`, `CurrentAction`, `Motivation`/`PersonalityAttributes` buffers, `Faction`/`ThreatEntry`/`FactionRegistry`, request components. Read the file for fields. |
| `InteractionComponents.cs` | `Components/AI/` | Interaction point data on waypoint/building entities |
| `SpatialHashRegistry.cs` | `Components/AI/` | `SpatialHashRegistry` singleton (two NativeParallelMultiHashMaps) |
| `AnimationComponents.cs` | `Components/Animation/` | `AnimationLayer` buffer, `AnimationTargetRestPose`, `AnimationTargetPose`, `ImageIndex`, `ImageIndexOverride`, `Billboard`, `BaseParent`, per-instance tints `BodyPartTint` (`_BaseColor`) + `BodyPartSecondaryTint` (`_SecondaryColor`) + `BodyPartTertiaryTint` (`_TertiaryColor`) — packed-recolor layer colours, baked white by `BodyPartAuthoring`, written by `DesignApplyUtil.ApplyDesign` (alpha = layer blend strength on G/B). ⚠ `AnimatorTarget` buffer + `AnimationTargetTag` were **unified into `BodyPart` / `BodyPartInfo`** (CharacterRig refactor) — see `BodyPartComponents.cs` |
| `BodyPartComponents.cs` | `Components/Units/` | **CharacterRig registry:** `BodyPart` buffer (root, replaces `AnimatorTarget` — `entity`+`target`+`partDef`+`flags`), `BodyPartInfo` (each part child, replaces `AnimationTargetTag`), `CharacterPalette` (`IPersist`: `groups` shape tags + `colors` rolled `ColorChoice` per `ColorPaletteType` + `useAlternateColors` conversion mode), `CharacterRigConfig` + `RagdollJointBakeData` (both `[BakingType]`; the latter now carries the joint's RESOLVED settle/segment/weight from `RagdollJointAuthoring`) |
| `PartLibraryComponents.cs` | `Components/Units/` | `PartLibrary` (singleton blob holder), `PartLibraryReference` (bake-time `UnityObjectRef<PartLibrarySO>`) — enum-indexed per-part static config (design grid + ragdoll zones) |
| `DamageEvent.cs` | `Components/Combat/` | `DamageEvent` — **plain value struct** (NOT `IComponentData`), queued in the `DamageBus`. `sourceEntity` (Null = environmental) + `damageSource` + damage/knockback/AOE fields |
| `DamageBus.cs` | `Components/Combat/` | `DamageBus` singleton — recycled `NativeQueue<DamageEvent>` transport (`raw` + `resolved`). Owned/disposed by `DamageBusSystem` |
| `Hazard.cs` | `Components/Combat/` | `HazardZone` — proximity damage zone (spikes): `damageAmount`, `damageSource`, `radius`, `retriggerInterval`, `lastTriggerTime` (whole-zone gate), kill-knockback fields |
| `UnitComponents.cs` | `Components/Units/` | `Unit`, `UnitData`, `UnitStateData`, `UnitAction`, `Dead`, `Health`, `HealthBar`, `Attack`, `AttackData`, `AttackCooldown`, `Selected`, `Undead`, `Revive`, `Minion`, `PlayerImmune`, `Heal`, `ZombifyRequest` |
| `DesignComponents.cs` | `Components/Units/` | **Semantic** Unit Design: `DesignSlot` (`target`+`shapeIndex`), `PersistedDesign` (`IPersist`, rolled shapes — auto-saved), `ShapeOverride`, `ChangeDesignRequest` (enableable, semantic re-skin: shape-tag `paletteChanges` + `shapeOverrides` + `alternateColorMode` Enable/Disable), `RandomTagOption` buffer (authored roll pool from `CharacterRigAuthoring.randomTags` — what a random spawn may look like), `DesignReloadOnBake` (`[BakingType]`). Colours live in `CharacterPalette`; slices re-derived through the `PartLibrary` blob, colours through the `ColorPaletteLibrary` blob. ⚠ `DesignPart`/`DesignRange` buffers removed |
| `CameraVisibilityComponents.cs` | `Components/Units/` | `CameraVisible` (enableable tag) — camera-visibility gate, flipped by `CameraVisibilitySystem` (GameManagerSystemGroup) from `CameraView`. Baked ENABLED on rig roots (`CharacterRigAuthoring`), parts (`BodyPartAuthoring`), standalone quads (`ImageIndexAuthoring`). ⚠ **PRESENTATION-ONLY gate** — see [[RULES]] |
| `HordeOrderMarker.cs` | `Components/Units/` | `HordeOrderMarker` — game-only order-marker GameObject ref, split off the package's `Horde` (see [[Systems_Movement]]) |
| `NavigationWaypoint.cs` | `Components/Units/` | `NavigationWaypoint` — stayed in game (AI-spine/waypoint-registration consumers only, no package system reads it) |
| `UnitSpeedBakingData.cs` | `Components/Units/` | `UnitSpeedBakingData` — bake-only, stayed in game (`UnitSO` coupling) |
| `SpawnerComponents.cs` | `Components/Spawners/` | `Despawn` (enableable — `mode: DespawnMode`, teardown request), `Lifetime` (enableable — `secondsRemaining`, ticks down to enabling `Despawn`), `UnitSpawner`, `PoolOwner`, `NewlySpawned`, `SpawnAsPlayerMinion` (tag — summons spawned as player minions) |
| `PlayerComponents.cs` | `Components/Player/` | `Player`, `PlayerData`, `PlayerInputData`, input enable-tag components, `AimDirection`, `AimIndicatorRef`, `CombatTarget` (enableable — player combat target, distinct from interaction `Target`), `AttackCooldown` (enableable — player per-swing cadence gate; replaces the deleted `ActionTimer`) |
| `PlayerEquipmentComponents.cs` | `Components/Player/` | `OnPlayerReviverEquipt` (enableable) — fired by `PlayerEquipmentInputSystem` when Reviver slot is activated |
| `PlayerMinionCommandComponents.cs` | `Components/Player/` | Seven enableable one-shot commands — `OnMinionMoveCommand` (float3 destination), `OnMinionInteractCommand` (Entity targetEntity), `OnMinionAttackCommand` (Entity targetEntity), `OnMinionDefendCommand` (float3 position, float radius), `OnMinionFollowCommand`, `OnMinionStopCommand`, `OnMinionReturnCommand` (no payload) — written by `UnitSelectionManager`, baked disabled by `UnitBakingUtil.AddPlayerControlled`, consumed by `MinionActionSelectionSystem` |
| `Ragdoll2DComponents.cs` | `Components/Units/` | `Ragdoll2D` (enableable, visual root child — tilt/spin/flail), `Ragdoll2DJoint` (enableable, joint pivots — baked settle/segment/weight + pendulum flail state), `RagdollLandingZone` buffer (authored zones on each joint, from `RagdollJointSO` via `RagdollJointAuthoring`), `Ragdoll2DConfig` (static config on root body), `Ragdoll2DLaunch` (enableable — float3 flight velocity, restitution, airborne/sleeping), `RagdollSimConfig` (flat singleton, global tuning), `CorpseCells` (singleton corpse-stacking hash). ⚠ joints come from the `BodyPart` buffer (`RagdollJoint` flag); ragdoll config is fully separate from the design `PartLibrary` blob |
| `ItemComponents.cs` | `Components/Items/` | `Item`, `UnitEquipt`, `EquiptSocket`, `EquiptBy`, `AttachedTo`, `EquipAction`, `AttachItemRequest`, `SpawnItemRequest`, `DespawnItemRequest`, `ThrownItemRequest`. A **loose** (pickable) item has `EquiptBy.owner == Entity.Null` |
| `EntityLibraries.cs` | `Components/EntityLibraries/` | Singleton blob holders: `ScoringLibrary`, `AnimationLibrary`, `UnitDataLibrary`, `AttackLibrary`, `FactoryLibrary`, `ColorPaletteLibrary` (+`ColorPaletteLibraryReference`), `UnitPrefabEntry` |
| `FactoryComponents.cs` | `Components/Structures/` | `FactoryStation`, `StationInputSlot` buffer, `StationOutputSlot` buffer, `ProductionProgress` (enableable), `StationWorkerSlot` buffer, `FactoryGridConfig` singleton, `FactoryGridCell` buffer |
| `WorkstationComponents.cs` | `Components/Structures/` | Camp Loop workstation: `Workstation`, furnace, recipes, summon option/request/queue/pending buffers, request enableables (read the file for fields) |
| `ResourceComponents.cs` | `Components/Player/` | Player resource ledger buffers (one row per `ResourceType`), `ResourceShortfall` (enableable), `PlayerResourcesSnapshot` (`IPersist`, six ints — the save mirror) |
| `PlayerWorkstationComponents.cs` | `Components/Player/` | Deploy, placement and mount state on `Player`; `CampLoopGameOver` (enableable singleton) |
| `SceneTags.cs` | `Components/Tags/` | `MainMenuTag`, `GameSceneTag` |
| `GameDataComponents.cs` | `Components/Save/` | `GameDataTag`, `SaveRequest`, `LoadRequest`, `AutoSaveTimer`, `PlayTimeTracker`, `GameSettings` (now incl. master/music/sfx/ambient volume floats — persisted via IPersist) |
| `Dialogue.cs` | `Components/AI/` | `DialogueProvider` (enableable, on NPC), `DialogueManagerTag`, `ActiveDialogue` (enableable, singleton), `OnDialogueEvent` (enableable, singleton), `PlayedDialogue` (buffer on GameData), `DialogueFlag` (buffer on GameData) |
| `SoundComponents.cs` | `Components/Audio/` | Sound System: `PlaySound` (one-frame one-shot signal — LogMessage lifecycle), `LoopingSound` (enableable, on emitter), `ListenerPosition` + `CameraView` (singletons written by AudioManager; `CameraView.viewRadius` is now DYNAMIC — computed each LateUpdate from the camera's ground-projected frustum corners, clamped `[cameraViewRadius, maxCameraViewRadius]`, so zoom/map cam adapt; read by WorldMood + CameraVisibilitySystem + UnitSpawnerSystem), `ResolvedVoice` + `ResolvedVoices` (singleton `NativeList`, owned by VoiceSelectionSystem), `MusicState` (singleton layer weights) |
| `SoundLibraryComponents.cs` | `Components/Audio/` | `SoundLibrary` (singleton blob holder), `SoundLibraryReference` (bake-time `UnityObjectRef<SoundLibrarySO>`) |
| `WorldStateComponents.cs` | `Components/World/` | `WorldMoodState` enum (Explore/Tension/Combat) + `WorldMood` singleton — global mood written idempotently via `WorldMoodUtil`; read by music now + NPC behaviours later |

---

**Append-only enums:** `ResourceType` is indexed by value by the HUD, the save mirror and bakes, so new members go at the end only. `UnitType` likewise; it gained `PlayerZombieBrute` and `PlayerZombieRunner` at the end.

## AI Components (`Components/AI/`)

Four files: `UtilityAiComponents.cs` (the whole utility-AI surface), `InteractionComponents.cs`,
`Dialogue.cs`, `SpatialHashRegistry.cs`. **Read `UtilityAiComponents.cs` for fields** — it is one file
and a transcription here would rot. [[Systems_AI]] has the pipeline; [[Contracts]] has producers/consumers.

Shape worth knowing before you open it:

- **Everything lives on the single unit entity.** There is no separate brain entity, and no
  `BrainLink`/`BodyLink` — that split was removed. Anything describing it is stale.
- `UtilityBrain` (enableable) marks a thinking unit; `PlayerUnitBrain` marks a player-commanded one.
- Scored options accumulate in the **`UtilityActions` buffer**; the winner is written into
  **`StateMachine`**, and `CurrentAction` holds what is executing now.
- **Needs are one buffer keyed by `NeedType`** (`Motivation`), not one component per need.
  Per-unit variation is the `PersonalityAttributes` buffer.
- Requests are enableable and consumed by their handler: `ActionRequest`,
  `ActionInterruptRequest`, `ActionSelectionValidationRequest`, `SocialInvite`, `SwapBrainRequest`.
- Faction/threat state: `Faction`, `AttackFaction`, `ThreatEntry`, `FactionRegistry`.
  World-level signals: `GlobalContext`, `DangerSignal`, `AngeryMobSignal`.

⚠ Renamed — old names appear in archived task docs: `Brain` → `UtilityBrain`,
`MotivationType` → `NeedType`, `ActionOption` → `UtilityActions`, `Personality` →
`PersonalityAttributes`. `ActiveBrain`, `SelectedAction`, `NeedsAction`, `Behaviour`,
`PlayerControlled`, `PlayerOrder`, `CitizenBrain`, `ZombieBrain` no longer exist in any form.

## Animation Components (`Components/Animation/`)

Used by [[Systems_Animation]].

### `AnimationComponents.cs`

```
AnimationLayer (buffer, capacity 8)
    AnimationLayerType  layer
    AnimationType       animation
    float               time
    float               speed
    bool                active
    bool                looping

BaseParent                  Entity baseParentEntity — on each part, points to the root body entity (IS remapped by Instantiate)
    ⚠ AnimatorTarget buffer + AnimationTargetTag were unified into BodyPart / BodyPartInfo
      (see Unit Components → CharacterRig registry below). Animation now reads the root's BodyPart buffer.
AnimationTargetRestPose     float3 localPosition, float rotation, float2 scale, int baseImageIndex
AnimationTargetPose         float3 localPosition, float rotation, float2 scale, int imageIndex
ImageIndex                  int index, bool onUpdate
ImageIndexOverride          float Value  — MaterialProperty("_ImageIndex"), drives GPU texture index
Billboard                   Entity parentEntity
```

---

## Unit Components (`Components/Units/`)

### `UnitComponents.cs`

```
Unit                    tag — marks this as a unit body entity
UnitData                UnitType unitType
UnitStateData           UnitState state
UnitAction              ActionType current

Dead (enableable)       tag — SOLE life-state: enabled = dead, disabled = alive (Alive deprecated)

DamageEvent             PLAIN VALUE STRUCT (not IComponentData) queued in the DamageBus (v2).
                        targetEntity, sourceEntity (Null = environmental/sourceless), damageSource,
                        damageAmount, distance, kill-knockback fields, + AOE (damageBehaviour,
                        sourcePosition, range). Producers Enqueue → DamageResolutionSystem expands AOE →
                        DamageEventSystem drains. No entity create/destroy. See
                        Verification/DamageEvent_v2_System.md
DamageBus (singleton)   recycled NativeQueue<DamageEvent> raw + resolved (Components/Combat/DamageBus.cs).
                        Owned/created/disposed by DamageBusSystem (Persistent). Manual job-dep wiring —
                        AddJobHandleForProducer / ProducerHandle (ECB-owner pattern).
HazardZone              proximity damage zone (Components/Combat/Hazard.cs) — spike-trap example.
                        damageAmount, damageSource, radius, retriggerInterval, lastTriggerTime.
Health                  int healthAmount, int healthAmountMax
HealthBarOverlay        Entity overlayPrefab, float heightAboveUnit (unit root; HealthBarAuthoring)
HealthBarOverlayVisual  Entity unit — on the free-standing bar entity (HealthBarOverlayVisualAuthoring)
HealthBarFill           float Value 0..1, [MaterialProperty("_HealthFill")] — on the bar
CombatTarget            Entity entity
AttackCooldown          float timer
Attack (enableable)     tag
AttackData              DamageSource damageSource
PlayerImmune            tag — prevents player attack targeting

Heal (enableable)       int healAmount
Undead (enableable)     tag — unit is player-controlled undead
Revive (enableable)     tag
ZombifyRequest          UnitType targetUnitType (None = the unit's authored becomesUnitType),
  (enableable)          float delaySeconds. Living-unit conversion trigger — ZombifySystem
                        (HealthSystemGroup) composes SwapBrainRequest + ChangeDesignRequest
Minion (enableable)     tag — unit is a player minion

Selected (enableable)
    Entity      ringPrefab   — ring prefab ASSET (MinionAuthoring.selectedVisual), pooled
    float       showScale
    CommandType commandType  — ring colour
SelectionRing           Entity unit (Null = free in the pool) — on the ring (SelectionVisualAuthoring,
                        which also bakes SelectionColor)
```

**Bars and rings are free-standing entities (cel-p3).** Neither is a child of the unit nor in its
`LinkedEntityGroup`; the overlay owns the link (`HealthBarOverlayVisual.unit` / `SelectionRing.unit`), the unit
holds no instance handle, so a moment commit that replaces unit entities just re-links next frame. Bars are made
and destroyed on demand by `HealthBarSystem`; rings are pooled by `SelectedVisualSystem` and never destroyed.
To give a new unit prefab a bar: `HealthBarAuthoring` on the root pointing at a bar prefab asset that carries
`HealthBarOverlayVisualAuthoring` (one quad, shader reads `_HealthFill`). A ring: `MinionAuthoring.selectedVisual`
pointing at a ring prefab asset with `SelectionVisualAuthoring` (the prefab's own local offset and X-90 rotation
are kept). Null prefab = no bar / no ring. `HitVisual` (float) and `SelectionColor` (float4) both bind
`_SelectionColor`: never put both on one entity.

---

## CharacterRig registry (`Components/Units/BodyPartComponents.cs`)

The unified per-part registry (CharacterRig refactor) — replaces `AnimatorTarget`, `DesignPart`/`DesignRange`, `Ragdoll2DJointRef`/`Zone`, and the equip-socket registry. Assembled at bake by `CharacterRigBakingSystem` and at spawn by `BodyPartInitSystem` (both from `BodyPartInfo` + `BaseParent`). Static per-part config lives in the `PartLibrary` blob; entities carry only a `UnitPartId` index.

```
BodyPart (buffer, capacity 32, on the root)   -- replaces AnimatorTarget
    Entity          entity      — the child part entity
    AnimationTarget target      — which part (single identity key everywhere)
    PartDefId       partDef     — index into the PartLibrary blob (design grid + ragdoll zones)
    BodyPartFlags   flags       — HasQuad | DesignSlot | RagdollJoint | ItemSocket
    ⚠ Entity refs NOT remapped by Instantiate — BodyPartInitSystem rebuilds on NewlySpawned.

BodyPartInfo (on each part child)             -- replaces AnimationTargetTag
    AnimationTarget target; PartDefId partDef; BodyPartFlags flags

Design entity (2026-12-07, Citizen Entity Layout P1) — design data is OFF the unit root, on a baker
additional entity ("Design", no transform) in the root's LinkedEntityGroup, reached via the root's
UnitDesignRef { Entity designEntity }. It holds PersistedDesign, CharacterPalette,
ChangeDesignRequestPayload and DynamicBuffer<RandomTagOption>. The root keeps BodyPart, RandomizeDesign,
the empty ChangeDesignRequest flag and UnitDesignRef. Readers hop through UnitDesignRef with lookups.
SaveSerialization writes/applies the design entity's IPersist components inside the root's record, so
the save format did not change. Instantiate and the moment snapshot remap UnitDesignRef (LinkedEntityGroup).

CharacterPalette (IPersist, on the design entity)
    FixedList512Bytes<PaletteEntry> groups   — active SHAPE tag per free-text group (e.g. "Skin"→"Tan")
    FixedList64Bytes<ColorChoice>   colors   — rolled COLOUR index per ColorPaletteType (palette = sharing group)
    byte useAlternateColors                  — 1 = every palette entry shows its ALTERNATIVE (zombie) variant
    Zombify = ChangeDesignRequestPayload{ paletteChanges("Skin"→"Zombie") + alternateColorMode = Enable }
              on the design entity, then enable the root's ChangeDesignRequest flag;
    parts re-derive shape slices + palette colours through DesignApplyUtil.ApplyDesign — rolled
    identity is kept (pale skin → its corresponding pale-zombie alternative).

CharacterRigConfig      [BakingType] marker on the root (added by CharacterRigAuthoring)
RagdollJointBakeData    [BakingType] per-joint override carrier (settleSpeedOverride, groundBufferOverride)
```

Enums: `UnitPartId : short` (`Data/Enums/PartEnums.cs`, one per body SLOT — `Head`, `Torso`, `ArmUpper`, … `Ear`, formerly `Male*`; values are serialized ints, never reorder; L/R share a slot) plus `PartVariant : byte` (`Male` default, `Female`, `Child`, `Rotter`; authored on `UnitPartSO.variant`, baked to `PartDef.variant`, no runtime reader yet), `[Flags] BodyPartFlags : byte` (same file), `ColorPaletteType : byte` (`Data/Enums/ColorEnums.cs`, palette identity = colour sharing group). ⚠ shape groups are free-text strings now (no `PaletteGroup` enum); the old `GridMode` design grid is gone (tag ranges).

---

## Movement Components — moved to the package (`Packages/com.dotsmovementtoolkit`)

`Movement` (renamed from `UnitMover`, now `IEnableableComponent` — see [[Systems_Movement]]
death/revive wiring), `Gravity` (renamed from `UnitGravity`, also enableable),
`SetupUnitMoverDefaultPosition`, `HordeMembership`, `Horde` (dropped `behaviorFlags` and
`markerEntity` — see [[Systems_Movement]]), `HordeMemberBuffer`, `HordeRegistry`,
`FormationType`, `PathfindingAgent`, `PathRequest`, `StuckDetector`, `DStarLiteFollower`,
`FlowFieldFollower`, `MovementGridSettings`, `MovementStuck` (enableable — replaces the old
direct `ActionInterruptRequest` write) all live in `Packages/com.dotsmovementtoolkit/Runtime/Components/`,
namespace `DotsMovementToolkit`. Read the package README for fields — a transcription here
would rot. What stayed in game code: see the table above (`HordeOrderMarker`,
`NavigationWaypoint`, `UnitSpeedBakingData`).

---

## Spawner Components (`Components/Spawners/`)

```
UnitSpawner (enableable)
    UnitType    unitType
    int         spawnCount
    float       range

PoolOwner                   UnitType unitType — on every pooled entity (body + brain), active or dormant
NewlySpawned (enableable)   tag — baked off by UnitAuthoring; on for the spawn/reclaim frame, off again at SpawnInitCleanupSystem
Despawn (enableable)        DespawnMode mode (Auto / ReturnToPool / ForceDestroy) — baked off; enable to request teardown (DespawnSystem)
Lifetime (enableable)       float secondsRemaining — LifetimeSystem ticks it; at zero enables Despawn and switches itself off
```

---

## Entity Library Components (`Components/EntityLibraries/`)

These are singletons — one entity in the world holds them. Access via `SystemAPI.GetSingleton<T>()`. See [[Gotchas]] for the `UnitPrefabEntry` singleton trap.

```
ScoringLibrary          BlobAssetReference<AIScoringLibraryBlob>  library
AnimationLibrary        BlobAssetReference<AnimationLibraryBlob>  library
UnitDataLibrary         BlobAssetReference<UnitLibraryBlob>       library
AttackLibrary           BlobAssetReference<AttackLibraryBlob>     library

UnitPrefabEntry         Entity maleCitizenPrefab, Entity maleCitizenBrainPrefab
    ⚠ Lives on the library entity AND on baked prefab entities.
      Use GetSingletonEntity<UnitDataLibrary>() then GetComponent<UnitPrefabEntry>(libraryEntity).
      Do NOT use GetSingleton<UnitPrefabEntry>() — it will throw because multiple entities match.
```

---

## Player Components (`Components/Player/`)

```
Player              Entity interactableEntity
PlayerSettings      (reserved)
PlayerActionMap     ActionMaps activeActionMap

-- Input events (all IEnableableComponent, baked disabled, written each frame by PlayerInputManager) --
MovePlayerInput         float2 moveInput
LookPlayerInput         float2 lookInput
CursorPlayerInput       float2 cursorInput
ZoomPlayerInput         float zoomInput
OnAttackPlayerInput     tag
OnInteractPlayerInput   tag
OnRollPlayerInput       float rollTime
OnSneakPlayerInput      tag
OnEquipmentSlotPlayerInput  int slot
OnDropPlayerInput       tag
AimPlayerInput          float aimValue (0–1 trigger axis)

-- Equipment --
PlayerEquipmentSlots    ItemType itemSlot1/2/3/4
OnPlayerReviverEquipt (enableable)  ItemType itemType — fired by PlayerEquipmentInputSystem

-- Minion commands (written by UnitSelectionManager, baked disabled by UnitBakingUtil.AddPlayerControlled, consumed by MinionActionSelectionSystem) --
OnMinionMoveCommand (enableable)     float3 destination
OnMinionInteractCommand (enableable) Entity targetEntity
OnMinionAttackCommand (enableable)   Entity targetEntity
OnMinionDefendCommand (enableable)   float3 position, float radius
OnMinionFollowCommand (enableable)   no payload
OnMinionStopCommand (enableable)     no payload
OnMinionReturnCommand (enableable)   no payload

-- Aim --
AimDirection            float3 direction — current XZ aim direction, updated by PlayerAimSystem
AimIndicatorRef         Entity visualEntity — arrow indicator (scale 1 while aiming, 0 while not)
```

---

## Save / Game Data Components (`Components/Save/GameDataComponents.cs`)

All live on the single **GameData entity** (identified by `GameDataTag`). Access via `SystemAPI.GetSingleton<T>()`. See [[Data]] for save file DTOs.

```
GameDataTag             singleton identity — use GetSingletonEntity<GameDataTag>() to find the entity

SaveRequest (enableable)    int slot    — enable to trigger a save (slot 0 = auto, 1–3 = manual)
LoadRequest (enableable)    int slot    — enable to trigger a load

AutoSaveTimer
    float elapsedSeconds    — time since last auto-save
    float intervalSeconds   — authored interval (default 300s); set in GameDataAuthoring inspector

PlayTimeTracker
    double totalSeconds     — accumulated play time; double for long-session precision

GameSettings
    int animationFrameRate  — flipbook playback rate shared by all animated units; saved/loaded per slot
```

---

## Narrative Components (`Components/Narrative/NarrativeComponents.cs`)

All components live on three entity types: the **NarrativeEvent singleton** (baked by `NarrativeEventAuthoring`), **trigger zone entities** (baked by `NarrativeEventTriggerAuthoring`), and **addressable NPC/waypoint entities** (baked by `NarrativeEntityIdAuthoring`).

```
-- NarrativeEvent singleton entity --
NarrativeEventTag               singleton identity — GetSingletonEntity<NarrativeEventTag>()

OnNarrativeEvent (enableable)
    int eventId                 — which narrative event to run; maps to NarrativeIds.Events
    ⚠ Enabled by ECS systems (NarrativeProximitySystem or NarrativeDialogueBridgeSystem).
      Consumed and disabled by NarrativeEventManager (MonoBehaviour) in the same Update() frame.

ActiveNarrativeEvent (enableable)
    tag — enabled by NarrativeEventManager while an event is executing.
    NarrativeProximitySystem checks this to block new triggers until the event finishes.

-- Trigger zone entities --
NarrativeTrigger (enableable)
    int   eventId              — which event to fire; maps to NarrativeIds.Events
    float range                — player proximity radius in world units
    bool  repeatable           — when true, NarrativeEventManager re-enables after event ends

-- Addressable NPC / waypoint entities --
NarrativeEntityId
    int id                     — unique entity ID; maps to NarrativeIds.Entities
    Used by NarrativeEventManager to build a Dictionary<int, Entity> at startup for O(1) lookup.
```

**ID registry:** All event IDs, entity IDs, and dialogue bridge pairs live in `NarrativeIds.cs` (`NarrativeIds.Events`, `NarrativeIds.Entities`, `NarrativeIds.DialogueBridge.Pairs`).
**SO data:** `NarrativeEventSO` defines the action groups. `NarrativeToggleType` enum lists known toggleable component types. Both live in `Data/SOs/NarrativeEventSO.cs`.

---

## Dialogue Components (`Components/AI/Dialogue.cs`)

All components live on two entities: the **DialogueManager singleton** (baked by `DialogueManagerAuthoring`) and each **NPC entity** (baked by `DialogueProviderAuthoring`). Persistent state (`PlayedDialogue`, `DialogueFlag`) lives on the **GameData entity**.

```
-- NPC entity --
DialogueProvider (enableable)
    int sequenceId          — primary sequence ID, maps to DialogueIds.Sequences
    int refresherSequenceId — refresher ID (-1 if none); plays after primary has been seen

-- DialogueManager singleton entity --
DialogueManagerTag          singleton identity — GetSingletonEntity<DialogueManagerTag>()

ActiveDialogue (enableable)
    int    sequenceId       — which sequence is currently playing
    Entity speakerEntity    — the NPC that triggered it

OnDialogueEvent (enableable)
    int    eventId          — event constant from DialogueIds.Events
    ⚠ Enabled by DialogueUIManager (MonoBehaviour) when a choice fires an event.
      DialogueEventSystem disables it after one ECS frame so downstream systems get exactly one frame to react.

-- GameData entity (persistent, serialized) --
PlayedDialogue (buffer)     int sequenceId — tracks which primary sequences have been seen
DialogueFlag (buffer)       int flagId     — story flags set by player choices
```

**ID registry:** All sequence, flag, and event IDs are constants in `DialogueIds.cs` (`DialogueIds.Sequences`, `DialogueIds.Flags`, `DialogueIds.Events`). Add a constant there whenever you create a new `DialogueSequenceSO` or define a new flag/event.

---

## Ragdoll Components (`Components/Units/Ragdoll2DComponents.cs`)

Procedural death ragdoll for quad-based characters (2026-07 rework: real 3D flight + plane-space
flail; see `Verification/Ragdoll2D_System.md`). All ragdoll components are
`IEnableableComponent` — they stay on the entity permanently and are toggled to support revive.

```
Ragdoll2D (enableable, on visual root child entity)
    float       fallSpeed           — tip-over speed (config.fallSpeed × killRagdollForce at init)
    float       groundBuffer/tiltOffset — copied from Ragdoll2DConfig per fall direction at init
    float       flailIntensity      — per-attack joint flail scale (Health.killFlailIntensity, 0 → 1)
    float       spin                — deg/s airborne tumble (killSpin × fallSideSign); damps on ground
    float       bodyZAngle          — current Z tilt (can wind past 360° under spin; settles to nearest turn)
    quaternion  initialRotation     — captured at death (used by revive to restore)
    float       fallSideSign        — +1 fall right / -1 fall left (from Health.killSourcePosition.x)

Ragdoll2DJoint (enableable, on joint pivot entities)
    float       settleSpeed/segmentLength/weight — BAKED (override-or-PartDef blob); preserved across deaths
    float       targetAngle         — zone-picked at death (PartLibrary blob via PartDefId)
    float       currentZAngle       — simulation state
    float       angularVelocity     — deg/s flail pendulum state (seeded with a launch trail kick)
    quaternion  initialLocalRotation — captured at death (used by revive to restore)

Ragdoll2DConfig (static, on root body entity — never toggled)
    Entity      visualRoot          — the visual child entity that tilts on Z
    float       groundBufferForward/Backward, tiltOffsetForward/Backward, fallSpeed

Ragdoll2DLaunch (enableable, on root body entity)
    float3      velocity            — real 3D flight velocity (direction from kill source)
    float       restitution         — bounce energy kept (per-attack, or RagdollSimConfig default)
    byte        airborne / sleeping — flight phase flag / all-quiet flag (sleeping = zero dynamics cost)

RagdollSimConfig (singleton, baked by RagdollSimConfigAuthoring — flat floats, NOT a blob)
    gravity, horizontalDrag, defaultRestitution, bounceMinSpeed, groundRaycastDistance,
    landingImpulseScale, flailDamping, sleepAngularSpeedDeg, corpseCellSize/StackOffset/StackMax
    (systems fall back to identical built-in defaults when the authoring isn't baked)

CorpseCells (singleton, owned by CorpseCellSystem)
    NativeParallelMultiHashMap<int2, float> map — settled corpses per XZ cell, rebuilt each frame
```

**Entity placement (CharacterRig refactor):**
- `Ragdoll2DConfig` + `Ragdoll2DLaunch` → **root body entity** (baked by `CharacterRigAuthoring`)
- `Ragdoll2D` → **visual root child** (added disabled by `CharacterRigBakingSystem`)
- `Ragdoll2DJoint` → **each joint pivot entity** (added disabled by `CharacterRigBakingSystem`; `settleSpeed` from override-or-blob, `segmentLength`/`weight` from the `PartDef`)
- Joints are discovered at death/revive by walking the root's **`BodyPart` buffer** for `RagdollJoint`-flagged entries; **landing zones** come from the `PartLibrary` blob via each joint's `UnitPartId` (no per-root zone buffer anymore). `Ragdoll2DJointRef`/`Ragdoll2DJointZone` are gone.

## Dollhouse View (2026-12-11, `Components/Player/DollhouseViewComponents.cs`)
Spec and build log: `Verification/DollhouseView_System.md`.
- `PlayerViewCorridor` (enableable, on the player, baked disabled): viewer end, player chest, radius. Written by `CoatMenuController`.
- On a piece root (`DollhousePieceAuthoring`): `DollhousePiece` (bounds in the root's LOCAL space, `interiorOwner`), `DollhouseHidden` (enableable, baked disabled), `DollhouseFade` (1 shown, 0 gone).
- On every entity of the piece that draws (`DollhouseRendererBakingSystem`): `DollhouseRenderer { pieceRoot }` and `DollhouseFadeMaterialProperty` (`_DollhouseFade`).
- `BuildingInterior` (world box on a building): read by the decision job, baked by nothing yet.
- Write `Unity.Mathematics.AABB` in full. The Rive package declares a global `AABB`, and a global type beats a `using`; an assembly that references Rive gets CS1061 on `.Min`. The assembly also needs the `Unity.Mathematics.Extensions` reference.
