---
tags: [memory, code, systems, ai, action, decision, orchestration, statemachine]
related: "[[Systems]], [[Components]], [[Systems_Movement]]"
---

# AI & Action Architecture — Context

> Updated 2026-06 after the Utility AI Refactor V3.
> The old ActionOption/per-action-system architecture is **gone** — the 8 legacy execution
> systems (MeleeSingle/MeleeContinuous/Talk/PickupItem/Sit/Wander/Flee/Interact) were deleted.
> Execution is the behavior-command state machine described below.

## Overview: Pipeline

```
UtilityAISystemGroup                 (SENSE + OFFER)
  ├── UtilityMotivationSystemGroup        (ThinkSchedule OrderFirst, decay, MotivationChangeRequest)
  └── UtilityAwarenessSystemGroup         (ClearOptions/ThreatDecay/TargetOccupancy OrderFirst → awareness → UtilityActions)
        SocialResponseSystem         (after awareness — consumes SocialInvite)

MinionActionSelectionSystemGroup     (player orders → UtilityActions, isPlayerOrdered=true)

ActionSelectionSystemGroup           (DECIDE — top-level since AF-D12, 2026-10-17)
  ConsiderationScoringSystem         (blob curves → totalUtility, priority)
  WinnerSelectionSystem              (OrderLast — picks winner → StateMachine, via StateMachineTransitions)
  TargetReservationSystem            (OrderLast, after WinnerSelection — exclusive-target arbitration, reverts losers)

StateMachineSystemGroup              (EXECUTE)
  └── ActionExecutionSystemGroup
        BehaviorInterruptSystem      (OrderFirst — interrupts + pending swaps)
        BehaviorExecutionSystem      (walks BehaviorConfigBlob → emits requests)
```

AI is a **decision layer only** — awareness writes scored options; a single interpreter
(`BehaviorExecutionSystem`) executes whatever wins by walking the authored command sequence.

## Decision Layer — awareness systems (UtilityAwarenessSystemGroup)

All append `UtilityActions` entries. Every emission MUST set `actionDefIndex` via
`BrainBlobUtils.GetActionDefIndex(ref blob, brain.unitType, actionType)` and **skip the Add when
< 0** (unit's brain lacks the action). `ConsiderationScoringSystem` fills `priority` from the
actionDef (`max(actionDef.priority, entry.priority)`). **Plain detection emits priority 0** (the authored
tier wins); awareness sets a tier only as a *context bump*, always by name from `AIPriorityTier`
(`Data/Enums/AIPriorityTier.cs` — the one ladder: Idle 0, Ambient 1, Engage 2, Defend 3, Critical 4,
Leash 5). Never write a raw tier number in a system.

| System | Emits |
|---|---|
| `ClearOptionsSystem` (OrderFirst) | clears the buffer (skips dead units) |
| `ThreatDecaySystem` (OrderFirst) | prunes stale `ThreatEntry` |
| `EnemyAwarenessSystem` | attack options at the attack actions' authored tier (melee assets = Defend 3) |
| `SelfDefenceAwarenessSystem` | fight-back bumped to Defend after the 0.3s flinch (`ThreatEntry.reactionDelay`, ticked by `ThreatDecaySystem` since AF-D9 — readers never tick it) |
| `FleeAwarenessSystem` | Flee at tier 3; bumped to 4 when health<30% & `(1−hp)×(1−bravery)>0.35` (citizens only) |
| `InteractionAwarenessSystem` | interact options from the interaction spatial hash (keyed by `satisfiedNeed`) |
| `SocialAwarenessSystem` | Talk option, tier 1. A partner needs a `StateMachine` or must be the `Player`: wagons and buildings carry a `Faction` too |
| `ItemAwarenessSystem` | EquipWeapon (threatened+unarmed), UseHealingItem (hurt), Eat/Drink (idle) — from `ItemLibrary`/`EffectLibrary` blobs |
| `Schedule`/`Weather`/`Enviroment` AwarenessSystem | stubs — future phases |
| `GuardPostAwarenessSystem` | leash (fixed 2026-10-19): judges the *target*. A combat option is kept when the target is inside the leash, OR within `GuardPost.keepFightingWithinMeters` (authoring default 6 m) of the guard itself. Owner rule: give up only when the guard is far from camp AND the hostile is far from the guard. A guard walking home (tier 5) turns back only for a hostile within `REENGAGE_LEASH_FRACTION` (0.8) of the leash, by enabling its own `ActionInterruptRequest`, because a tier-3 fight can't preempt the tier-5 return |

## UtilityActions / StateMachine (Components/AI/UtilityAiComponents.cs)

`UtilityActions`: targetEntity, **targetPosition + hasTargetPosition** (raw position target —
explicit bool because float3.zero is a legal position), actionType, priority, totalUtility,
actionDefIndex, needsValidation, isPlayerOrdered.

`StateMachine`: action, activeBehavior, targetEntity, **targetPosition/hasTargetPosition**,
currentPhase, CurrentCommandIndex/CommandTimer/LoopTimer/LoopIterations, currentStance,
activePriority, and `pending*` mirrors (incl. pendingTargetPosition/pendingHasTargetPosition).

## Selection — WinnerSelectionSystem

1. `isPlayerOrdered` entry wins unconditionally (priority recorded as `int.MaxValue`).
2. Else: highest priority tier gate → highest totalUtility within the tier.
3. Same-action guard: won't restart an identical action — EXCEPT a player order to a different
   target/position, which re-targets (safe: orders are one-shot consumed).
4. Idle (`activeBehavior == None`) → direct assign (incl. position fields). Live behavior →
   `pending*` fields only when winner outranks `activePriority` **and** is >= the live behaviour's
   `BehaviorSO.minimumInterruptPriority` (AF-D5; player orders ignore it); `BehaviorInterruptSystem`
   performs the swap same-frame. **Tiers are the only preemption path** (owner, AF-D1) — a better
   same-tier option waits for the live behaviour to finish.
5. Every StateMachine start/pending/swap/idle write goes through `Utils/AI/StateMachineTransitions.cs`
   (AF-D13) — WinnerSelection, SocialResponse, BehaviorInterrupt, the Complete phase and arbitration.
   A new StateMachine field gets reset there, nowhere else.

## Exclusive targets — reservations (AF-D6/D7, 2026-10-17)

- **Derived, never stored:** `TargetOccupancySystem` (awareness OrderFirst) rebuilds the `TargetOccupancy`
  singleton each frame — target → every unit whose StateMachine active OR pending target is it. Nothing
  releases a reservation: a unit that finishes, is interrupted, dies or retargets drops out next frame.
- **Capacity** (`Utils/AI/TargetReservationUtils.cs`): an `Interaction` uses its `InteractionSO.maxOccupants`
  (0 = unlimited, for shared spots; an ActionType with no InteractionSO bakes 0) **only for units whose
  action equals the interaction's action** (Sitting on a chair). An `Item` holds 1; anything else is never
  reserved. Extend capacity rules there only (attack tokens would go here).
- **Trap (fixed 2026-10-19):** Bandit and all PlayerZombie prefabs are *variants of MaleCitizen*, which
  carries `InteractionAuthoring(Talk)`, so every unit has an `Interaction`. Before the action match, every
  unit was a one-attacker target. A second attacker was reverted every frame, and the ungated combat systems
  re-offered the same target, so units froze and never broke off tasks to fight. Never make reservability
  depend on "has an Interaction component" alone.
- **Trap (fixed 2026-10-19), units froze after walking somewhere:** no unit has toolkit animation data
  since MaleCitizen's actor profile was removed, so `WaitForClipFinished` (Pickup, Duration 0) waited
  forever. Both anim-wait commands now complete at once when the unit has no `AnimEventOutput` buffer, and
  fall back to `WaitForClipFinishedCommand.DEFAULT_TIMEOUT_SECONDS` (5 s) when Duration is unauthored.
- **Trap (fixed 2026-10-19), nobody ever wandered:** `WaypointAuthoring` baked `TransformUsageFlags.WorldSpace`
  (LocalToWorld only), but registration, NavigationAwareness and Approach/Flee read `LocalTransform`, so the
  waypoint hash was always empty. It now bakes `Dynamic`. Keep waypoints unparented, because under a parent
  LocalTransform is parent-local.
- **Offer filter:** Interaction/Item awareness skip targets that are `IsFullForUnit`.
- **Arbitration:** `TargetReservationSystem` (single-threaded on purpose) treats a reservable target the
  unit is not yet listed on as a new claim; first in iteration order wins, player orders always accept
  (may exceed capacity). Losers: fresh start → `ResetToIdle`, pending → `ClearPending`; both get
  `ThinkRate.timeUntilNextThink = 0`, so they re-pick next frame with the full target filtered out.
- This is also what makes `ItemCommands.RunRequestPickup`'s check-then-write safe in the parallel
  execution job — only one unit can be targeting a loose item.

## Execution — BehaviorExecutionSystem

Walks the active behavior's `executionSequence` (`BlobArray<BehaviorCommand>` from `BehaviorSO`
assets baked into the enum-indexed `BehaviorLibrary` blob). `BehaviorExecutionSystem.cs` is now a
thin job shell (phase machine, command-index advance, dispatch switch) — **per-command logic lives
in `Utils/BehaviorCommands/*.cs`** (2026-08-29 split, one static handler class per family:
`MovementCommands`, `WaitLoopCommands`, `AnimationCommands`, `ItemCommands`, `RequestCommands`,
`MiscCommands`, `WaitForAnimEventCommand`, `WaitForClipFinishedCommand`, plus the `BehaviorCommandContext`
struct bundling lookups/ECB/blob refs — built once per job in OnUpdate as `sharedCommandContext`, copied per unit with only `entityIndex` set; the job's safety attributes live on the context's fields, nested, and Unity honours them (2026-11-13, job 77→52 µs at 13 units)). Add a new `BehaviorCommandType` arm there, not inline in the
switch. Blocking commands: Approach, WaitTime, FleeFromTarget, LoopUntil, WaitForAnimEvent,
WaitForClipFinished, WindUp (each owns its own `CurrentCommandIndex`/timer advancement). Fire-and-advance:
PlayAnimation, PlayActionAnimation, RequestAttack, RequestPickup, RequestThrow, RequestShoot, ModifyMotivation,
ReleaseInteraction, StopAnimation, RequestSocialResponse, PlaySound. `BehaviorInterruptSystem.RunCleanupCommand` reuses the
`ModifyMotivation`/`ReleaseInteraction`/`StopAnimation` handlers directly (no more duplicated bodies).

### Animation event timing (2026-08-29, `AnimationEventTiming_System.md`)

Authored `AnimEventOutput` events (toolkit, `com.dotsanimationtoolkit`) are the timing source for AI/combat
durations that used to be hand timers guessing at a clip's length — retiming a clip in the Clip Editor now
retimes the gameplay for free.

- **1-frame latency contract, accepted permanently:** `AnimationToolkitSystemGroup` runs *after*
  `StateMachineSystemGroup`/`CombatSystemGroup`, and `EventEmissionSystem` clears+re-emits `AnimEventOutput`
  during its own update — so `BehaviorExecutionSystem`/`AttackRequestSystem` (earlier in the frame) always
  read last frame's events. 16ms at 60fps is invisible; do not reorder groups to "fix" this.
- **`WaitForAnimEvent { IntParam = eventKey, LayerIndex }`** — completes when the unit's `AnimEventOutput`
  buffer holds `(uint)IntParam` on `LayerIndex` this frame (gated on `AnimEventsPending`, so event-less
  frames cost nothing). Event keys are the project's generated `AnimEvents.*` constants
  (`Assets/Generated/DotsAnimationToolkit/AnimEvents.cs`, sourced from the
  `ProjectSettings/DotsAnimationToolkitAnimEventKeyRegistry.asset` registry — edit names/add rows there,
  then regenerate; never hand-author a raw key number in a new behavior). `Assets/Generated/` has no
  asmdef of its own by default — game code referencing `AnimEvents`/`TargetTags` needs the assembly it's
  compiled into referenced from the consumer's asmdef; `Assets/Generated/DotsAnimationToolkit/StitchPunk.Generated.asmdef`
  (added 2026-08-29, first real consumer) covers both generated files and is referenced by
  `StitchPunk.Systems.asmdef`.
- **`WaitForClipFinished { LayerIndex }`** — completes on `ReservedEventKeys.ClipFinished` for that layer;
  also completes on `ClipResolveFailed` (a missing clip can't hang a behavior). The clip on that layer must
  be `LoopMode.Once` — a looping clip never fires `ClipFinished`.
- Both carry `Duration` as a timeout (0 = none) — same safety-rail pattern as `WaitTime`/`LoopUntil`; on
  timeout they complete anyway with a warning log.
- **Pickup converted** (`PickupBehaviour.asset`): `PlayActionAnimation` (now `Looping: 0`) →
  `WaitForClipFinished(LayerIndex: Action)` → `RequestPickup` → `StopAnimation`. Talk/Sit deliberately did
  **not** convert — their `WaitTime` durations are a design choice (Sit's 8s), not clip cover.
- **Combat Hit trigger** (`AttackRequestSystem`): fires the `DamageBus` enqueue on `AnimEvents.Attack`
  (key 18, Action layer — the registry's pre-existing `Attack` entry; do not add a second `Hit` key, this
  is it) instead of a fixed `elapsed >= hitTime`. `AttackBlob.hitTime` is now the fallback/timeout ceiling —
  races against the event each frame (`elapsed += deltaTime`; either the event or `elapsed >= hitTime` fires
  first, `hitFired` guards a double-fire). A clip with no `Attack` event authored always lands damage via the
  timeout; a clip that has one should keep `hitTime` comfortably above the event's real time so the event
  decides, not the timer. **Temporary dual path** — delete `hitTime`-as-trigger once every attack clip has
  an `Attack` event authored (one milestone out; do not let this drift into a permanent second vocabulary).
  `PlayerAttackSystem`'s cooldown uses the authored `cooldown` value only now — the old
  `max(cooldown, hitTime + 0.05)` floor is gone (cooldown is game feel, not clip sync).
- **Assignment shrink deferred:** `UnitAnimationAssignmentSystem`'s Action-layer auto-assign (drives the
  clip from `unitAction.current` when no behavior command owns the layer) is still load-bearing —
  `FleeBehaviour` has no explicit `PlayActionAnimation`/`StopAnimation` and depends on it. The plan's "shrink
  to Base-layer-only" is NOT done; it only becomes safe once every behavior explicitly owns its Action-layer
  clip the way Pickup and MeleeSingle/MeleeContinuous already do.

- **Approach**: paths to `targetEntity` (waypoint scatter, moving-target repath) — or, when
  `targetEntity == Null && hasTargetPosition`, paths once to the raw `targetPosition` (no repath).
  `targetEntity == Null` with no position → Complete.
- **RequestPickup**: re-validates the item is still loose (EquipBy.owner null or self), claims it
  (EquipBy/AttachedTo), enables `PickupRequest` + `AttachItemRequest` on the item.
- **WaitTime qualifier caution**: qualifiers use missing-data-evaluates-TRUE semantics — never put
  `TargetDead` on a WaitTime whose target is a chair/item (no Dead component → instant exit).
- Behavior Complete → reset to Idle, clear target entity AND position fields.

## Interrupts — BehaviorInterruptSystem (OrderFirst in execution group)

Single teardown path for `ActionInterruptRequest` (death/revive/path-stuck → reset to Idle, clear
options + position fields) and pending preemptions (runs old behavior's `interruptionCleanup` —
non-blocking commands only, bake-validated — then swaps pending → active incl. position fields).
`SocialResponseSystem` writes StateMachine directly (accept while idle) or via pending; both paths
clear the position fields.

## Player / minion command pipeline (Phase 4, current)

- `UnitBakingUtil.AddPlayerControlled` bakes `PlayerUnitBrain` (disabled) + all seven
  `OnMinion*Command` components (disabled) onto any unit with `unitSo.canBePlayerControlled` —
  archetype change, needs a rebake.
- `UnitSelectionManager.HandleCommand()` (MonoBehaviour) fans the command out to **each selected
  minion** (`Selected`+`Minion` query): sets data, enables the command, enables `PlayerUnitBrain`.
  Right-click hostile = Attack; interactable = Interact; ground = Move; Shift+ground = Defend
  (fanned out but not yet consumed); F (held) = Follow; X (held) = Stop; R (held) = ReturnToPlayer.
  Trap: `HandleCommand` only runs on a frame where `OnCommandPlayerInput` is enabled, so F/X/R are
  "key held while issuing a command", not standalone key presses.
- `MinionActionSelectionSystem` translates enabled commands into `isPlayerOrdered` options and
  **consumes them one-shot** (`SetComponentEnabled(unit, false)` — lookups are read-write).
  Move = `ActionType.Wander` + `targetEntity Null` + `targetPosition`; Follow = Wander targeting
  the player entity (re-enabled every frame while F held). Attack resolves via
  `AIUtils.ResolveOrderedAttack` — first `AvailableAttack` entry (baked priority order, no range
  fit) with an action def in this brain; no match/no buffer refuses the order (command disabled,
  no option emitted) and logs a Warning `[MinionOrder] Unit <index> refused Attack <target>: no
  AvailableAttack entry has an action def for <UnitType name>`.
- Stop (`OnMinionStopCommand`) clears this frame's `UtilityActions` and enables
  `ActionInterruptRequest`; runs last in the arm order so it beats anything emitted the same
  frame. ReturnToPlayer (`OnMinionReturnCommand`) is a one-shot Wander to the Player's
  `LocalTransform.Position` read once in `OnUpdate`, `hasTargetPosition = true`,
  `isPlayerOrdered = true`.

## Brain control split — UtilityBrain = decision, StateMachine = execution

The AI is two independently-gated halves. **`UtilityBrain` (enableable) gates ONLY the decision /
awareness half** — awareness systems, `ConsiderationScoringSystem`, `MotivationChangeRequestSystem`
keep `[WithAll(typeof(UtilityBrain))]`. **The execution + shared selection/clear half must run even
when `UtilityBrain` is disabled**, so it gates `[WithPresent(typeof(UtilityBrain))]` (matches
present-but-disabled, keeps `in/ref UtilityBrain` readable): `BehaviorExecutionSystem`,
`BehaviorInterruptSystem`, `WinnerSelectionSystem`, `ClearOptionsSystem`. `SwapBrainSystem` is also
`WithPresent` so a conversion runs with the brain off.

- **Death = blank slate:** `DeathSystem` disables `UtilityBrain` and clears `ThreatEntry` /
  `MotivationChangeRequest` / `RecentInteraction` + resets `AttackRequest`. The StateMachine half
  still executes the death behavior (that's why execution is `WithPresent`).
- **Revive = player control:** `ReviveRequestSystem` enables `PlayerUnitBrain` + `Minion`, **never
  re-enables `UtilityBrain`** — a minion is driven by player commands, not utility AI. A corpse
  whose `becomesUnitType == None` is **not revivable** (request consumed, stays dead).
- **`MinionActionSelectionSystem`** now gates `[WithAll(PlayerUnitBrain)]` + `WithPresent(UtilityBrain)`.
- **Player minions have no utility brain (OS-D26, 2026-12-15).** `PlayerUnitBrain` enabled = player minion;
  `PlayerMinionBrainRuleSystem` (`UtilityAISystemGroup`, OrderFirst) is the one owner of "player minion ⇒
  `UtilityBrain` off": whatever turned it back on (spawn reset, save record, tier/cutscene hand-back) is undone
  before any scoring. Every path that makes a minion (summon via `SpawnAsPlayerMinion`, revive, save load via
  `SpawnAsPlayerMinion`) enables `PlayerUnitBrain`; `SpawnStateInitSystem` resets it off on every spawn so a pooled
  ex-minion returns as a citizen. Minion order systems (gather, standing orders, self-defence, action selection)
  gate on `PlayerUnitBrain` only, never on the `UtilityBrain` bit.
- **`MinionSelfDefenceAwarenessSystem`** (`MinionActionSelectionSystemGroup`, gated `[WithAll(PlayerUnitBrain)]`)
  emits self-defence at priority 3. **Rule (OS-D26):** a gather order, and a move order until it arrives, hold the
  zombie to its task while it is hit; with no order, or on Follow/Hold, it turns and fights its attacker (Follow/Hold
  then leash it back to the anchor). Move orders hold through `activePriority = int.MaxValue`; gather holds through an
  explicit `MinionGatherOrder.phase != None` skip, because between gather steps no order option is live.
- **Gather on trees (OS-D30):** `MinionGatherSystem` chops a `TreeFelling` node instead of taking a load, waits by it while it
  topples, and `FindReplacementNode` prefers any loose log (`LogPiece`) over a tree, so a felled tree is cleared before the
  loop moves on. A log is taken whole (`MinionGatherOrder.carriedLog`); a cancelled order or death drops it (LogCarrySystem).
- **Smelter worker (OS-D33):** reuses `MinionGatherOrder` (`node` = the smelter) with phases `TendingSmelter` / `SmelterStorageTrip`, so every
  order that ends a gather also ends this job. `MinionGatherSystem` skips those phases; `MinionSmelterWorkSystem` owns them. Both
  walk through `GatherMoveOrder.Issue`.
- **Loading the caravan (OS-D37):** `LoadingAtStore` / `CarryingToCaravan` belong to `MinionCaravanLoadSystem`. `carriedAmount` is only a
  claim: the goods stay in the store until they land in the caravan, so cancelling, dying or driving off needs no give-back step.
- *Limitation:* `MotivationChangeRequest` is not drained for minions (system stays UtilityBrain-gated);
  benign for zero-decay zombies, cleared on death.
- **Cutscene = a third gate, `CutsceneActor`** (`CutsceneSystemGroup`, [[Contracts]]): while it is
  enabled the unit is off AI and off pathing, *except* that `CutsceneMoveToMarkSystem` deliberately
  pathfinds it to the cutscene's marks — a cutscene walking its cast uses the game's own legs
  (G2, `Specs/CutsceneInteractions_System.md`). The `Player` is never pathed this way.

## Item pickup flow (Phase 3, current)

`ItemAwareness` option → PickupBehaviour (`Approach 1.5 → PlayActionAnimation (Once) →
WaitForClipFinished(Action) → RequestPickup → StopAnimation`) → item gets `PickupRequest`:
- `ItemConsumeSystem` (ItemEquipSystemGroup, **before** ItemEquipSystem): Consumable category →
  `HealRequest` (EffectType.Healing) or `MotivationChangeRequest` per effect behaviour on the
  owner, disables both requests, destroys the item via ECB.
- `ItemEquipSystem`: anything still flagged (weapons) → links UnitEquip/EquipSocket.

## Authored assets (Assets/ScriptableObjects/Structures/)

- Behaviors (`BehaviorSO`, keyed by BehaviorType): Wander, MeleeContinuous, MeleeSingle, Flee,
  Talk, **Sit** (`Approach 1.35 → PlayAnimation Sit loop → WaitTime 8s → ModifyMotivation Energy
  +50 → ReleaseInteraction 60 → StopAnimation`), **Pickup** (shared by all four item actions).
- Actions (`UtilityActionSO`): WanderAction, FleeAction, TalkAction, MeleeContinuous/SingleAction,
  **SitAction, EquipWeaponAction (priority 2), UseHealingItemAction, EatAction, DrinkAction**.
- `CitizenBrain` (unitType 2) holds all of the above; `RotterBrain` (unitType 4) is combat+wander
  only. `_BehaviorLibrary` / `_BrainLibrary` feed `BehaviorLibraryBakingSystem` /
  `BrainLibraryBakingSystem` (PostBakingSystemGroup).

## Adding a new behavior domain

1. `BehaviorType.Foo` in `AiEnums.cs` (append-only) + `ActionType` if needed.
2. Author `FooBehaviour.asset` (BehaviorSO): executionSequence + non-blocking interruptionCleanup.
3. Author `FooAction.asset` (UtilityActionSO): actionType, priority tier (`AIPriorityTier`), considerations
   (Motivation ratio = `value/100` since AF-D10 — the old `(value+100)/200` left half the axis dead and every
   Motivation curve was remapped exactly; 1 = satisfied → use inverse curves for needs. Weight is 0–1
   importance, `lerp(1, curve, weight)`; the makeup factor is applied per consideration).
4. Add behavior to `_BehaviorLibrary.asset`; put the action in a `BehaviourModuleSO` (a module is a
   *bundle* — `actions` list, AF-D2) and add the module to the brain. A brain that should treat the
   action at another tier (e.g. an aggressive brain that drops tasks to fight) adds a
   `BrainSO.priorityOverrides` entry (ActionType → tier, inherited, most-derived wins; the bake emits a
   separate action def per (action, priority), AF-D3). A behaviour lower tiers must not break off sets
   `BehaviorSO.minimumInterruptPriority`.
5. Emit options from an awareness system (set actionDefIndex, skip when < 0).
6. New command types go in `BehaviorCommandType` + a static handler in `Utils/BehaviorCommands/`
   (join an existing family file or add one) + the `BehaviorExecutionSystem.RunExecute` switch case
   that calls it (+ `BehaviorInterruptSystem.RunCleanupCommand` if legal in cleanup — reuse the same
   handler rather than re-inlining it) + `BehaviorCommandCatalog.IsImplemented`/`IsBlocking`.

## Key Files

| File | Role |
|---|---|
| `Systems/SystemGroups.cs` | group ordering |
| `Components/AI/UtilityAiComponents.cs` | UtilityActions, StateMachine, Motivation, ThreatEntry |
| `Systems/ActionSelectionSystemGroup/ConsiderationScoringSystem.cs` | scoring |
| `Systems/ActionSelectionSystemGroup/WinnerSelectionSystem.cs` | winner → StateMachine |
| `Systems/ActionSelectionSystemGroup/TargetReservationSystem.cs` | exclusive-target arbitration |
| `Systems/UtilityAISystemGroup/UtilityAwarenessSystemGroup/TargetOccupancySystem.cs` | occupancy singleton |
| `Utils/AI/StateMachineTransitions.cs`, `Utils/AI/TargetReservationUtils.cs`, `Data/Enums/AIPriorityTier.cs` | transitions, capacity rules, tier ladder |
| `Systems/StateMachineSystemGroup/ActionExecutionSystemGroup/BehaviorExecutionSystem.cs` | command interpreter |
| `Systems/StateMachineSystemGroup/ActionExecutionSystemGroup/BehaviorInterruptSystem.cs` | teardown/preemption |
| `Systems/MinionActionSelectionSystemGroup/MinionActionSelectionSystem.cs` | player orders |
| `Systems/MinionActionSelectionSystemGroup/MinionSelfDefenceAwarenessSystem.cs` | minion self-defence when uncommanded |
| `Systems/ItemSystemGroup/ItemEquipSystemGroup/ItemConsumeSystem.cs` | consumable branch |
| `Utils/AI/BrainBlobUtils.cs`, `Utils/AI/BehaviorQualifiers.cs`, `Utils/AI/AIUtils.cs` | helpers |
| `Utils/BehaviorCommands/*.cs` | per-family command handlers + `BehaviorCommandContext` (2026-08-29 split) |
| `Utils/AI/UnitStateLookups.cs` | awareness `{LocalTransform, Dead}` bundle (2026-11-13). Use `TryGetTransformUnlessDead` (no `Dead` counts as live) or `TryGetTransformIfAlive` (strict: Flee and SelfDefence); never swap them. Interaction, Navigation, GuardPost and ThreatDecay keep raw lookups. |
| `Utils/AI/BehaviorCommandCatalog.cs` | `IsImplemented`/`IsBlocking` — the one source of truth both bake validation and the interpreter consult |
| `Data/SOs/BehaviorSO.cs`, `Data/SOs/UtilityActionSO.cs`, `Data/SOs/BrainSO.cs` | authoring SOs |
| `Tests/PlayMode/BehaviorExecutionSystemTests.cs` | first PlayMode World fixture over the interpreter — command-index progression |

## Think rate, alarm and AI throws (SmartHumanAI H2/H3, 2026-10-17)
- `ThinkScheduleSystem` (UtilityMotivation, OrderFirst) owns `ActionRequest`. **Every brain unit bakes a `ThinkRate` since AF-D8** (`interval <= 0` = every frame, which zombies keep until SmartHumanAI H6). Busy units think every `interval`; idle units think the frame they become idle, then every `min(interval, ThinkRate.IDLE_THINK_INTERVAL = 0.1s)`, not every frame. Request-gated awareness therefore runs at ~4 Hz for humans. Ungated systems (SelfDefence, Flee, GuardPost, AllyAlert response) still run every frame; the rule for staying ungated is O(own threats) cheap AND must react mid-behaviour. Force a re-think with `timeUntilNextThink = 0`.
- `AllyAlertSystem` runs after Enemy/SelfDefence and before GuardPost: RaiseAlarm spotters broadcast an `AllyAlert`, and alerted allies emit attacks at priority 3.
- **Priority 4 is now shared** by critical flee, the mid-fight weapon grab (ItemAwareness), Throw/Shoot (RangedAttackAwareness) and the three H4 tactics below. The GuardPost leash at 5 still beats all of them.
- `RequestThrow` command → `AiThrowRequest` → `AiThrowItemSystem` (ItemEquip group, before ItemEquip) → the existing `ThrownItemSystem`/`ThrownItemHitSystem`.

## Tactics: Keep Range, Heal When Hurt, Retreat (SmartHumanAI H4, 2026-10-31)
Spec: `Specs/SmartHumanAI_H4_System.md` (H4-D1–D10). All three are awareness options at `Critical`, using no new commands or groups.
- **Keep Range** (`RangedAttackAwarenessSystem`, was ThrowAwarenessSystem until H5): a ranged-weapon holder whose target is inside `aiRangedMinRange` gets `ActionType.KeepRange` to a point at `lerp(min, max, 0.3)` from the target. The point is fanned ±40° by entity index and clamped to 0.8 × leash for guards. `TacticsCooldown.keepRangeReadyAtSeconds` (4 s, baked on every brain) stops endless kiting. It never coexists with Throw: below vs at/above min range.
- **Heal When Hurt** (`ItemAwarenessSystem`): UseHealingItem goes Ambient → Critical when in combat, below 35 % HP, the item ≤ 8 m away and no live hostile within 3 m.
- **Retreat** (`RetreatAwarenessSystem`, after Flee, before GuardPost, ActionRequest-gated): below 30 % HP, in danger, and hostiles within 10 m > allies within 10 m. The unit goes to the nearest ally ≥ 3 m safer from the nearest hostile, plus a formation slot, else the guard anchor. It skips any unit for which `FleeAwarenessSystem.WouldBreakOffToFlee` holds: cowards flee, brave units retreat.
- KeepRange/Retreat are **not** `IsCombatAction` (the leash never strips them) and not Wander (GuardPost would read a Wander to the anchor as the leash walk home). Modules are on BanditBrain only.

## Ranged: guns, wind-up telegraph, line of fire (SmartHumanAI H5, 2026-11-01)
Spec: `Specs/SmartHumanAI_H5_System.md` (H5-D1–D12); build log `SmartHumanAI_System.md` §11.
- **One ranged awareness:** `RangedAttackAwarenessSystem` emits Throw or Shoot by the held item's `ItemBlob.rangedKind` (anything not Shoot throws) once `TacticsCooldown.rangedReadyAtSeconds` has passed, plus Keep Range below `aiRangedMinRange`. The cooldown is stamped by `AiThrowItemSystem`/`AiShootSystem` when the shot actually fires (`ItemBlob.rangedCooldownSeconds`), so the behaviour only waits a 0.3 s recovery.
- **Wind-up:** Throw/Shoot behaviours run `PlayActionAnimation → PlaySound(AttackSwing) → WindUp → RequestThrow|RequestShoot → WaitTime 0.3`. `WindUp` (blocking) locks `RangedAim.aimPoint` on its first frame (CommandTimer == 0) and waits `ItemBlob.aiWindUpSeconds` (FloatParam fallback). The Request commands fire at the locked point and **always** disable RangedAim, even on their early returns; `BehaviorInterruptSystem` disables it on any teardown/swap. Stepping aside during a wind-up dodges by design.
- **Presentation:** `WindUpPresentationSystem` (AnimationSystemGroup, after VisualBillboard) eases the unit's `Visual` child `LocalTransform.Scale` and every body-part quad's per-instance `BodyPartFlash` (`_FlashColor`: rgb colour, a strength; the 2D graphs lerp the final colour toward it). Tunables: `WindUpPresentationConfig` (authoring object "Wind Up Presentation" in CampLoop_Sub). `BodyPartTint` multiplies and can never whiten.
- **Line of fire:** before Throw/Shoot, a live same-faction unit within 0.4 + 0.3 m of the shot segment blocks it. `LineOfFireDiscipline` = Resourceful (−0.5 above half drunk); ≥ 0.35 emits a 2.5 m KeepRange side-step toward the side with fewer allies (shares Keep Range's cooldown) and does not fire; below that it fires anyway. Decision-time positions only.
- **Projectiles:** rocks stay on the ThrownItem path; bullets are `Projectile` entities from the gun's `projectilePrefab` (baked into the `ItemProjectilePrefab` buffer on the ItemLibrary entity, indexed by ItemType). Both use `ProjectileHitUtils.FindFirstHitAlongSegment` (swept XZ, first hit along the path, shooter skipped, nothing within 1.2 m of the origin, dead/dodging pass through; `ExtraHitRadius` widens a target drawn bigger than a person, e.g. a bear). **Friendly fire is on** (RC-D1); a friendly hit makes no ThreatEntry until DamageReaction lands.
- **Getting a gun:** ItemAwareness' weapon grab takes the highest `aiWeaponValue` in reach (distance breaks ties). `StartingWeaponAuthoring` on a placed unit instance equips one at spawn via its own enableable pending flag (subscene units never see NewlySpawned).

## Living Humans: personality, conversation emotes, drunk behaviour (2026-10-20)
Spec: `Verification/LivingHumans_System.md` (LH-D1–D18). Only units with `UnitSO.hasLivingPersonality` (MaleCitizen, Bandit) get the components; zombies get none.
- **Personality rolls at runtime, never in the baker.** The baker writes `PersonalityAttributes.baseValue/variance` (6 traits: Bravery, Friendly, Anger = temper, Partier = vice, Comedy = humour, Resourceful) and enables `PersonalityRollPending`. `PersonalityRollSystem` (SpawnInit) rolls on pending OR `NewlySpawned` (pool reuse), salted by time so a recycled body is a new person. The old baker `System.Random` roll gave every prefab instance identical values.
- **`CrowdLifeSystemGroup`** (after StateMachine, before Item): `ConversationSystem` (both talkers derive identical beats from the lower-index entity's seed and each writes only itself; an argument enables its own `ActionInterruptRequest`), `IntoxicationSystem` (in `IntoxicationDecaySystem.cs`, see Gotchas: decay, drunk emote, brawl cooldown held at 60 s while brawling), `EmoteDecaySystem` (OrderLast). `DrunkStumbleSystem` sits in the movement toolkit group between Steering and Execution and undoes last frame's `appliedWobble` before adding the next.
- **`DrunkAwarenessSystem`**: PassOut at `Critical` when level >= 0.9 (self-targeted option; reservations ignore it), Brawl at `Ambient` against a same-faction human within 4 m or the argument partner when level > 0.5 and temper > 0.6. Brawls are safe because friendly fire makes no `ThreatEntry` (no guards join) and `DamageEventSystem.ClampBrawlDamageToFloor` stops brawl hits at 35% max HP.
- **Commands** `ShowEmote` (IntParam icon, FloatParam seconds) and `AddIntoxication` (FloatParam delta; captures `baseMoveSpeed` on the sober→drunk edge). Both are fire-and-advance.
- **Emotes** are 24 pooled quad entities (`EmotePoolAuthoring` → `EmotePoolSetupSystem` builds a `RenderMeshArray` once; stock URP Unlit, one material per `EmoteIcon`). `EmotePresentationSystem` ranks live `EmoteState`s by priority then distance and fills `CrowdLifeBudget.Budget(visible, pool)` slots; it writes `CrowdLifeLod` (crowd size → fewer slots, slower conversation beats). **The cull is around the camera's ground focus, not the camera**: CampLoop's follow camera sits ~35 m from the player.
- Brain modules: `DrinkAlcoholModule` (Bar interaction, `NeedType.Vice` decays by vice²), `BrawlModule`, `PassOutModule` on `HumanBaseBrain`. Talk scores on `Friendly`; EquipWeapon on `Resourceful`, which also scales the 6 m mid-fight detour.

## Unit Inspector (debug tool, 2026-11-06, `Specs/UnitInspector_System.md`)
Backquote debug panel → "Unit inspector" toggle (off by default). Click a unit to watch it. `UnitInspectorPicker` (ray on Units layer 6, then nearest `UnitData` within 1.5 m of the y=0 ground point) sets the `DebugWatchedUnit` singleton and adds a `DecisionHistoryEntry` buffer to that one unit; `DebugDecisionHistorySystem` (StateMachineSystemGroup, OrderLast) records each `StateMachine.action`/`activeBehavior` change with a cause. `UnitInspectorReader` fills one `UnitInspectorSnapshot` per frame; `UnitInspectorPanel` (OnGUI) and `UnitInspectorOverlay` (GL lines in `endCameraRendering`) read only the snapshot. Unwatched units cost nothing.
- `UtilityActions` is filled only on think ticks (about 1 frame in 6), so the reader keeps the last non-empty options table and the panel shows its age.
- The gate reports CS0246/CS1061 for a brand-new Components type until Unity recompiles; refresh the Editor, then rerun it.
- `run_tests` with `test_names` returned 0 tests for global-namespace fixtures; use `group_names: ["FixtureName"]`.

## Faction spatial index (2026-12-07)

- **"Nearest unit of faction X" goes through `FactionSpatialIndex`, not `FactionRegistry`.** `FactionSpatialIndexSystem` (GameManager group) rebuilds it each frame: living units keyed by `FactionSpatialIndexMath.KeyOf(faction, cell)`, 5 m cells, each entry carrying the position, so a search needs no `Dead` or `LocalTransform` lookup. `SocialAwarenessSystem` and `EnemyAwarenessSystem` use it; copy their ring loop (nearest cells first, stop when `NearestPossibleDistanceInRing` passes the best found).
- **Keys can collide:** a reader checks `entry.faction` and `entry.cell` before trusting an entry.
- **Why:** the whole-faction scan was 4.67 ms at 500 citizens against 0.14 after (ledger `Archive/Specs/BigWorldPerformance_Run_Ledger.md`, entry 12).
- **Not converted:** Retreat, Drunk, AllyAlert, RangedAttack still read `FactionRegistry`. A PlayMode fixture that runs a converted system must create the `FactionSpatialIndex` singleton itself, the way `SmartHumanAiTests` builds `FactionRegistry`.

## Simulation tiers, population and mobs (2026-12-08)

Spec and build log: `Verification/SimulationTiers_Build.md` (section 9 is the as-built record), design `SimulationTiers_System.md`, owner checks `verify-simulation-tiers.md`. Test scene `Scenes/Sandbox/MarketStreet.unity`.

- **Three tiers on every brain unit** (`UnitSimulationTier.current`): Full (today's AI), Puppet (same brain, `ThinkRate.interval` raised to `puppetThinkIntervalSeconds`), Crowd (`UtilityBrain` off, enableable `CrowdAgent` on). `SimulationTierAssignmentSystem` (`TerrainSystemGroup`, after `AbstractArrivalSystem`) decides from distance to the focus and `SimulationViewState.strategicMix01` (written by `StrategicRigDriver`). The focus is the `TerrainNavFocus` entity, else the `Player`: only terrain worlds bake a nav focus.
- **Full is a budget, not a count:** `maximumFullBrainCost` spent by `SimulationTierRules.BrainCostWeight` (the brain's `totalConsiderationCount` over the library's largest, baked by `BrainLibraryBakingSystem`). A citizen weighs 0.84 (21 of the Bandit's 25), so 40 buys 47 citizens.
- **Never touched by tiers:** `PinnedActive`, `TerrainNavFocus`, `Parent`, enabled `PlayerUnitBrain` / `Dead` / `CutsceneActor` / `AbstractSimulation` / `Indoors`. They hold no slot.
- **Promotion is `TierPromotionRequest`** (enable it; one step, next frame). `DamageEventSystem` raises it on both ends of a hit, `CrowdPromotionScanSystem` on a hostile near the player and on the talk approach. A promoted unit is held Full for 10 s (`promotionHoldSecondsRemaining`) and while it targets the player, is in a combat action, or is an enabled `MobMember`.
- **Demotion to Crowd is two steps:** a busy unit gets `ActionInterruptRequest` first, and only an idle unit loses its brain. Every tier write goes through `SimulationTierTransitions` in the assignment file.
- **A Crowd unit is moved only by `CrowdActivitySystem`** (`CrowdLifeSystemGroup`): one `PathRequest` a leg (`CrowdAgent.hasIssuedPathForThisLeg`), never a `StateMachine` write. It prefers its schedule's spot, else a waypoint. In a horde, a follower does nothing and the shepherd (`HordeMembership.priority == 1`) writes its leg to `Horde.targetPosition` instead of pathing.
- **Schedules:** a role (`CitizenRoleSO`, library `CitizenRoleLibrary`, index = `Citizen.roleIndex`) is a list of (hour, `ScheduleBlock`). `ScheduleQuery.CurrentBlock` is the one function Full (`ScheduleAwarenessSystem`, offers the spot at `Ambient`), Crowd and the population systems read. Spots are `InteractionSO`s with `scheduleBlock`, `isLongStay`, `hidesOccupant`; found by `SpatialHashRegistry.scheduleSpotCells` (cell, block) or by id through `InteractionSpotRegistry` (`InteractionSpot.spotId`, a hash of the baked position and action type). The seven spot actions share ONE behaviour, `BehaviorType.UseSpot`.
- **Population:** `Citizen.kind` Filler / Hero / Story. `FillerPopulationSystem` fills each district's `DistrictRoleQuota` through `PopulationDoor` spawners (within the Puppet radius of the player, out of view first); `CitizenRoleInitSystem` gives the arrival the most under-filled role and re-rolls its look; `FillerRecycleSystem` returns a filler to the pool at a `hidesOccupant` spot or after `fillerRecycleDelaySeconds` out of sight. `HeroHouseholdSystem` owns `PopulationSnapshot.heroSlots`: one household per `HeroPost`, moved out one member a day and replaced whole after `heroReplacementDelayDays`. `IndoorsSystem` hides a hero at its own door during Sleep (`MaterialMeshInfo` off, brain off). `PopulationSpawnResetSystem` wipes all of it on every pooled body.
- **Household reactions:** `HouseholdWitnessSystem` (after `DamageEventSystem`) reads `WitnessEvents`; a lethal hit by the player's side gives same-household witnesses `HouseholdGrudge` and an `AttackFaction { Player }` entry, re-added once a second because brain swaps wipe it. `FleeAwarenessSystem.IsZombifiedRelative` lets an undead relative that attacked through the 60% health gate at the critical tier.
- **Mobs:** `MobFormationSystem` (outrage per district from `WitnessEvents`, then `MobJoinRequest` is the one way in), `MobSteeringSystem`, `MobDisbandSystem`, `MobReinforcementSystem` + `MobReinforcementInitSystem`. A member is swapped to `UnitType.MobMember` (unit asset `Units/MobMember.asset`, brain `MobMemberBrain`: melee, throw, shoot) and joins one `Horde`. The three systems that call `HordeUtils` are not Burst-compiled.
- **Camera:** `CameraAttentionSystem` raises `CameraAttentionRequest` when the player or the caravan (never a minion) takes `cameraPullInDamageFractionOfMaxHealth` of its health inside the window, or a talk approach arrives; `StrategicRigDriver` consumes it.
- **Debug:** `Stitch Punk/Diagnostics/Toggle Simulation Tier Markers`; counts in `SimulationTierDebugCounts`.
