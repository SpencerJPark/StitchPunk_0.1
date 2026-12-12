# Player Combat: feel, sword, parry, hearts, guns, on-foot commands

> **Status:** ✅ spec ready 2026-12-12, not built. Decisions `PC-D` are the owner's (settled in conversation 2026-12-11/12). `PC-Q` are open: each has a default the build uses unless the owner says otherwise.
> **Absorbs:** roadmap M4-7 "Combat feel pass" (`CombatFeel_Pass.md` was never written: this is it) and the player half of M7-10 juice. Supersedes RC-D10's "no player gun" in [RangedCombat_System.md](RangedCombat_System.md).
> **Controls:** [`../Design/Controls_Guide.md`](../Design/Controls_Guide.md) is the binding target. Phase 0 makes the input asset match it.

---

## 0. How to run this spec (multi-agent)

The owner wants this built quickly by parallel subagents, using **Opus or lower where it makes sense**. The session running it is the **orchestrator**: it reads, briefs, gates, commits and drives Unity. It does not write feature code itself, except edits of three lines or fewer.

**Agent tiers (set `model` on every spawn):**

| Tier | Agent | Use it for |
|---|---|---|
| **Opus** `worker` (`model: opus`) | Tasks marked **[opus]**: state machines and hot-path rules where a wrong call is silent: sword combo, player damage rules plus parry, hit-stop probe, death flow, stagger in the AI, gun firing, input routing | Judgement-heavy edits |
| **Sonnet** `worker` (`model: sonnet`) | Every other edit task: components, authoring fields, enum appends, presenters, UI, crafting, cleanup | The default |
| **Sonnet** `verifier` | The review after each wave: the diff against this spec and `Vault/Code/RULES.md`; behaviour-equivalence for T3.3 | One per wave, not per task |
| **Haiku** `verifier` (`model: haiku`) | Pure greps and inventories ("every `switch` over `DamageSource`", "who reads `AimPlayerInput`") | Cheap lookups |

**Protocol** (same as [Cutscene_Roadmap.md](Cutscene_Roadmap.md) §4, restated where it differs):

1. **Before trunk work, run `ListAgents`.** If a peer session is busy on `main`, work in a worktree (memory: *Worktree When Peer Busy*). Stage paths explicitly; never `git add -A` (a peer's staged files ride along).
2. **Waves.** Tasks in a wave are file-disjoint and may code against another task's surface because §4 pins it as a code block. Spawn a whole wave in **one message**, wait, then gate **once per wave**.
3. **Every brief** follows root `CLAUDE.md` § Subagent Delegation: at most two files to edit, named; read ranges named; the pinned surfaces pasted in; *"run `python Tools/devloop/devloop.py gate game` before writing your report"* (`game` chains every `StitchPunk.*` assembly in dependency order, ~20 s; a single-assembly gate compiles against Unity's last build and misses a sibling's new types); *"at turn 30 stop editing and write your report"*; a report of 30 lines or fewer.
4. **Subagents never touch `mcp__UnityMCP__*`.** Only the orchestrator refreshes Unity, runs tests and runs the asset-setup menu items (T1.7, T3.4).
5. **Wave gate:** `devloop gate` → `devloop lint` → `mcp__UnityMCP__refresh_unity` → poll `isCompiling` → `read_console` (watch for `BC####` too) → run only the fixtures the wave names → Sonnet `verifier` over the wave diff → commit the wave (`PC-W<n>: <what>`).
6. **Rebake after authoring changes** (reopen the subscene or re-enter Play).
7. **⏸ Owner checkpoints are real stops.** End the session with exactly what to open, press and look at. Per memory *Assume Unseen Checkpoints Pass*, a checkpoint the owner never answers counts as accepted when the next session starts.
8. **A capped agent is never resumed.** Read its diff and spawn a fresh worker with only the remaining scope.
9. Spec and reality disagree? Note it in §9 Log and ask; never silently re-spec.

**Skills Needed:** `dots-system-scaffold` (every new system), `dots-authoring-baker` (player authoring fields), `dots-test` (`PlayerCombatRulesTests`), `ui-uitk` (hearts HUD, command toasts), `shader-edit` only if T1.2 finds a unit shader without `_FlashColor`.

**Read first (every worker, plus its task's own list):** root `CLAUDE.md`, `Vault/Code/RULES.md`, `Vault/Code/Gotchas.md`, §4 of this spec.

---

## 1. Context and owner decisions

The owner, 2026-12-11/12: the player is a **weak commander**. Corpses do the heavy lifting; big crowds are much easier with zombies. But a skilled player should be able to take on a lot alone. Feel reference: **Cult of the Lamb**, with a little **Bastion**.

| Id | Decision |
|---|---|
| PC-D1 | The player is weak but skilful: sword, three guns, roll and parry. Commanding minions is the main power. |
| PC-D2 | Feel reference: Cult of the Lamb (a white flash on hit, readable enemy wind-ups, roll-centric), plus Bastion (rifle power shot, parry-like counter). |
| PC-D3 | **Zelda-style hearts.** The player starts with **3 hearts**. **Every hit costs a whole heart**, whatever its damage. A later upgrade may make hits cost half a heart, so health is stored in half-hearts. |
| PC-D4 | **0 hearts always = the player dies and the lose screen plays.** A broken caravan is never death or a loss; it only needs repairing. The 5 s player knockout is removed. (Owner confirmed 2026-12-12; was PC-Q1.) |
| PC-D5 | Healing: **bandages, rest and food**. |
| PC-D6 | **Ammo exists** (finite), with magazines: **pistol 6, blunderbuss 1, rifle 1**, and reloads. |
| PC-D7 | **Sword: 3-hit combo plus a charged heavy attack**, Cult of the Lamb style. |
| PC-D8 | **Pistol:** single shot, the fastest gun. **Blunderbuss:** a shotgun spray. **Rifle, two modes:** (a) *quick*: hold fire and two dotted lines close into one; release with the target between the lines once they have closed = a **power shot** (more damage); (b) *scoped*: hold aim and fire at the exact cursor point. Scope does not slow time. |
| PC-D9 | **Parry** is added beside the roll: a short window (a miss leaves you open). Success staggers the attacker and **marks** it so nearby zombies pile on. It **deflects bullets back at the shooter** and works with a gun out. Some boss attacks can't be parried and show a different-coloured warning. |
| PC-D10 | **Friendly fire stays on** for the player's shots and swings. Aim assist ignores allies; a shot still hits whatever is in its path. |
| PC-D11 | **Hit feedback: a Cult of the Lamb flash. No blood** ("not too gory"). Robots may emit debris later. |
| PC-D12 | **No damage numbers** (neither reference game uses them). |
| PC-D13 | **Small push on every hit**, especially bullets. The big launch stays death-only (memory *Combat Knockback on Death Only*). |
| PC-D14 | **Commanding on foot = mapped buttons** giving the selected squad quick orders. **At a station = the full RTS command set.** Big army fights are mostly the RTS view. Keep both tiers. |
| PC-D15 | **Aim:** directional (where you point) for the sword and short guns; only the rifle's scoped mode aims at a clicked point. |
| PC-D16 | **Controls are delegated to Claude**, and the owner gets a guide: [`Controls_Guide.md`](../Design/Controls_Guide.md). |
| PC-D17 | Build with parallel subagents, Opus or lower (§0). |

---

## 2. What exists (verified 2026-12-12)

| Area | Today | Where |
|---|---|---|
| Player swing | One attack, single target. **Out of range = no swing at all.** Snaps rotation to the target. | `Systems/PlayerSystemGroup/PlayerInputSystemGroup/PlayerAttackSystem.cs` |
| Player target | Nearest `Health` entity within 5 m. **No facing weighting, no faction filter** (can lock onto your own minions or caravan). | `PlayerCombatTargetingSystem.cs` (same folder) |
| Hit timing | `AttackRequestSystem` waits for the clip's `AnimEvents.Attack` event, with `AttackBlob.hitTime` as the timeout. A whiff enqueues nothing. | `Systems/CombatSystemGroup/CombatExecutionSystemGroup/AttackRequestSystem.cs` |
| Damage | `DamageBus.raw` → `DamageResolutionSystem` (AOE expansion) → `resolved` → `DamageEventSystem` (threat, health, death, `WitnessEvents` list). Skips `DodgeInvulnerable`, `Immortal` and puppeted cutscene actors. | `CombatReactionSystemGroup/` |
| Per-hit record | `WitnessEvents` singleton list `{victim, attacker, position, damageAmount, wasLethal}`, refilled every frame by `DamageEventSystem` and read later in the same group. | `Components/AI/PopulationComponents.cs:95` |
| Hit feedback | **None**: no flash, hit-stop, shake, push, impact or hurt sound requested in code. | grep |
| Flash plumbing | `BodyPartFlash` `[MaterialProperty("_FlashColor")]` on every body part. `WindUpPresentationSystem` already flashes and swells ranged wind-ups, including merged VAT groups, skipping off-camera units. | `Components/Units/BodyPartComponents.cs:84`, `Systems/AnimationSystemGroup/WindUpPresentationSystem.cs` |
| Roll | Cult of the Lamb roll, `DodgeInvulnerable` i-frames, attack buffer, afterimages. | `PlayerRollStartSystem`, `PlayerRollMoveSystem`, `PlayerRollSettings` (`Components/Player/PlayerComponents.cs:50`) |
| Push precedent | `PlayerBodyBlockSystem` shoves position after `UnitMoverSystem`. The movement toolkit has **no** external-velocity field. | `Systems/MovementSystemGroup/MovementExecutionSystemGroup/PlayerBodyBlockSystem.cs` |
| Health | `Health {int healthAmount, healthAmountMax, kill*}`; the player's comes from `BaseUnit.prefab` (100). | `Components/Units/UnitComponents.cs:22` |
| Player at 0 HP | `PlayerKnockoutSystem`: 5 s knockout and wake at the workstation; **game over only if there is no workstation or it is `CaravanBroken`** → `CampLoopGameOver` → `UI/CampLoopGameOverUI.cs` ("Your workstation was destroyed", Restart reloads the scene). | `Systems/HealthSystemGroup/PlayerKnockoutSystem.cs` |
| HUD | `UI/PlayerVitalsUI.cs`: a code-built UI Toolkit red bar plus the knockout overlay. | |
| Healing | `HealRequest {healAmount}` → `HealRequestSystem`. `ItemConsumeSystem` heals on pickup of a `Consumable` with `EffectType.Healing` (MedKit = bandage). No player rest. | `Systems/HealthSystemGroup/HealRequestSystem.cs`, `ItemConsumeSystem.cs` |
| Guns (AI) | `Projectile {velocity, shooter, origin, damageSource, radius}`, `ProjectileFlightSystem` (swept XZ hit via `ProjectileHitUtils.FindFirstHitAlongSegment`, friendly fire on, shooter skipped). `AiShootSystem` spawns from `ItemProjectilePrefab[(int)ItemType]` (inline, not reusable). `RangedCommands.RunWindUp` drives the ranged telegraph. | `Components/Combat/ProjectileComponents.cs`, `Systems/ItemSystemGroup/...`, `Utils/ProjectileHitUtils.cs` |
| Gun data | `ItemSO` (`weaponAttack`, `rangedKind`, `projectileSpeed`, `rangedCooldownSeconds`, AI ranges, `projectilePrefab`, `aiWindUpSeconds`). Assets `Pistol.asset`, `Rifle.asset`. No blunderbuss. | `Data/SOs/ItemSO.cs`, `ScriptableObjects/Items/` |
| Attack data | `AttackLibraryBlob.attacks[(int)DamageSource]`. **The library is indexed by `DamageSource`, so every distinct stat set needs its own enum value.** | `Data/Structs/AttackBlobs.cs`, `ScriptableObjects/Attacks/_AttackLibrary.asset` |
| Resources | `ResourceType {None, Wood, ScrapMetal, Corpse, Electricity, Currency, RevivalRound}`; `ResourceLedger` helpers; hand-mirrored `PlayerResourcesSnapshot` (a new type must be added there too). Crafting is hard-coded: `WorkstationRecipes` + `CraftRevivalRoundRequest` + `WorkstationCraftSystem` + `UI/WorkstationMenuUI.cs`. | `Data/Enums/ResourceType.cs`, `Components/Player/ResourceComponents.cs` |
| Equipment | `PlayerEquipmentSlots {itemSlot1..4: ItemType}`; `PlayerEquipmentInputSystem` handles only `Reviver`. Rocks: `PlayerUnequipSystem` throws on aim + attack. | |
| Squads | `SquadCommandManager`: number keys or Tab pick a squad; the radial issues Follow/Hold/AttackTarget/Return/Gather; on foot only minions within 15 m hear it. **AttackTarget uses the player's 5 m `CombatTarget`.** Failures are `Debug.Log` only. Ctrl is read from `Keyboard.current`. | `MonoBehaviours/Managers/SquadCommandManager.cs`, `UI/QuickCommandRadialUI.cs`, `UI/OnFootCommandRing.cs` |
| RTS orders | `UnitSelectionManager`: box-select and right-click. F/X/R/Shift are **hard-coded `Keyboard.current` reads that must be held while right-clicking.** `OrderMarkerSystem`'s comment says the parked `MinionCommandSystem` shows the horde marker, so the marker may never appear now. | `MonoBehaviours/Managers/UnitSelectionManager.cs`, `Systems/PresentationSystemGroup/OrderMarkerSystem.cs` |
| Input | `Assets/Settings/Input/PlayerControls.inputactions` (maps Player, ControlUnits, Vehicle, UI, Debug). `PlayerInputManager` routes actions to enableable `On*PlayerInput` components. `InputRebinding` plus `UI/SettingsMenuUI.cs` list and rebind. Gamepad RB is double-bound (Drop and Aim); `Focus` (LT) has no handler. | `MonoBehaviours/Managers/PlayerInputManager.cs` |
| Sound | One-frame `PlaySound` entity via `SoundUtil.PlayOn(ref ecb, SoundType, entity)`. `SoundType` already has `AttackSwing, AttackImpact, Hurt, Death`. | `Components/Audio/SoundComponents.cs`, `Data/Enums/SoundType.cs` |
| Camera | `CameraManager` (Cinemachine 3.1) plus `CameraZoomController` (uses `CinemachineCameraOffset`). No shake or impulse anywhere. | `MonoBehaviours/Managers/CameraManager.cs` |
| Time scale | Written by the pause menu, the coat menu ramp, modal UI and `StrategicLodDriver` (mirrors `WorldTimeScale`). **Hit-stop must not use `Time.timeScale`.** | |

---

## 3. Design

### 3.1 Feedback layer (both on foot and in army fights)

One reader, `HitFeedbackSystem`, consumes `WitnessEvents` right after `DamageEventSystem` and fans out to small, single-purpose effects:

| Effect | Who gets it | Default |
|---|---|---|
| **White flash** (`HitFlash`) | Every victim, army fights included | 0.08 s, white at full strength |
| **Push** (`HitPush`) | Every non-lethal victim, along attacker → victim | `AttackBlob.hitPushDistance` (sword 0.25 m, finisher 0.45, heavy 0.7, bullet 0.4, pellet 0.2) over 0.12 s, ease-out |
| **Hit-stop** (`HitStop`) | Attacker and victim, **only when the player is one of them**, plus parries | 0.05 s player hit, 0.09 s finisher/heavy, 0.12 s parry, 0.1 s player hurt |
| **Camera shake** (`CameraShake` trauma) | Only player-involved hits | small on hits dealt, medium on hurt, large on parry/heavy/power shot |
| **Sound** | Impact on the victim (`AttackImpact`), `Hurt` on the player | |

Army-versus-army hits get the flash and push only. With hundreds of units, hit-stop and shake on every hit would be noise (PC-Q7).

Wind-up flashes (ranged today, melee from T2.5), the hit flash, the charge-full pulse and the hurt blink all write `BodyPartFlash`. **One system owns that write:** `WindUpPresentationSystem`, extended. Priority: hit flash > hurt blink > wind-up > charge pulse.

### 3.2 Sword (PC-D7)

- **Always swing.** A press with no target swings toward the aim direction (whiff sound, cooldown, animation). A button never does nothing.
- **Aim-weighted target choice.** Candidates within `swordAssistRange` (5 m) and `swordAssistHalfAngleDegrees` (60°) of the aim direction, scored by distance plus an angle penalty. **Allies are excluded from the assist**: enabled `Minion`, the player's `Faction`, `Workstation`, `Caravan`, `PlayerImmune`. The rotation turns quickly toward the target rather than snapping (the toolkit facing handles the clip).
- **Combo.** Tap → step 1 → (within `comboChainWindowSeconds` 0.45 s) step 2 → step 3 finisher. Each step is its own `DamageSource` (`SwordCombo1/2/3`) with its own AttackSO. The finisher pushes harder and hit-stops longer.
- **Heavy.** Holding past `heavyChargeStartSeconds` (0.25 s) starts charging (move speed ×0.5). Full at `heavyChargeFullSeconds` (0.8 s) with a flash pulse. Release when full = `SwordHeavy`; release before full = a normal combo step.
- **Lunge.** Every swing steps forward `lungeDistance` (0.35 m, 0.6 m on the heavy) toward the target or aim over `lungeSeconds` (0.1 s), the Cult of the Lamb step-in. It reuses the roll's mover pattern.
- **Arc hit, friendly fire on (PC-D10).** At the clip's Attack event (or the `hitTime` timeout), every live `Health` entity within range and `swordArcHalfAngleDegrees` (70°) is hit: enemies, your minions, anything. The player stops using `AttackRequest`; AI units keep it.
- **Animation:** the player has one attack clip today. v1 plays it for every step at different speeds (1.15 / 1.25 / 1.0, heavy 0.8). Owner art for three combo clips and a heavy wind-up is a follow-up, not a blocker.

### 3.3 Hearts, death and healing (PC-D3 to PC-D5)

- The player's `Health` is stored in **half-hearts**: `healthAmountMax = 6`. The HUD draws `ceil(max/2)` hearts.
- **`PlayerDamageRulesSystem`** (new) runs between `DamageResolutionSystem` and `DamageEventSystem`. It drains `DamageBus.resolved`, rewrites events that target the player and re-enqueues the rest:
  1. **Parry check first** (§3.4): a parried event is dropped.
  2. `HurtInvulnerable` enabled → drop.
  3. Otherwise `damageAmount = halfHeartsPerHit` (2), then enable `HurtInvulnerable` for `hurtInvulnerableSeconds` (1.0 s; Zelda and Cult of the Lamb both do this, or a crowd would delete three hearts in one frame).
  This keeps `DamageEventSystem` untouched. `ProjectileFlightSystem` treats `HurtInvulnerable` like `DodgeInvulnerable` (bullets pass through).
- **Death:** `PlayerDeathSystem` replaces `PlayerKnockoutSystem`. At 0 → `PlayerDeath` (input off, the `Death` clip if the unit has one), then after `deathToGameOverSeconds` (1.5 s) → `CampLoopGameOver { reason = PlayerDied }`. `CampLoopGameOverUI` shows "You died" plus Restart. Like today, it keeps `Dead` disabled on the player every frame, so `DeathSystem` never pools or ragdolls the player.
- **Healing:**
  - **Bandage:** a new `ResourceType.Bandage`. Picking up a MedKit gives the player +1 bandage instead of an instant heal (AI is unchanged). Hold D-pad down or H for `bandageChannelSeconds` (1.0 s, move ×0.4): +1 heart. A hit interrupts it.
  - **Food:** any `Consumable` with `EffectType.Healing` consumed by the player heals `halfHeartsPerHeal` (one heart), whatever its authored amount. v1 adds one food item, `Bread`.
  - **Rest:** a "Rest" button in the workstation menu heals to full (PC-Q6 decides whether it costs time).

### 3.4 Parry, enemy telegraphs, stagger (PC-D9)

- **Input:** `OnParryPlayerInput` → `PlayerParrySystem` enables `PlayerParry {elapsed}`. Not mid-roll. It cancels the player's own swing or charge. After `parryWindowSeconds` (0.18 s) comes recovery until `parryRecoverySeconds` (0.4 s), with no attack, roll or parry, which is the cost of a miss.
- **Melee parry** (inside `PlayerDamageRulesSystem`): the event's source is in front (`parryFrontHalfAngleDegrees` 100°), `PlayerParry.elapsed ≤ window`, and the attack is not `unparryable` → drop the event. Enable `Staggered {staggerSeconds 0.9}` and `ParryMarked {parryMarkSeconds 4}` on the attacker, and `ParryLanded {attacker}` on the player (feedback: big white flash on the attacker, parry hit-stop, large shake, a `ParryClang` sound).
- **Bullet deflect** (inside `ProjectileFlightSystem`): a hit on the player while in the window is not damage. The bullet is redirected at its shooter's current position × `bulletDeflectSpeedMultiplier` (1.2), with `shooter = player` and `origin = hit point`. Friendly fire then applies to whoever is in its path.
- **Stagger (AI):** `Staggered` interrupts the unit (`ActionInterruptRequest`), disables its `AttackRequest` and blocks behaviour execution and movement until it expires. An Opus worker reads `Vault/Code/Systems_AI.md` first.
- **Mark:** `ParryMarkOrderSystem` gives the attacker as an attack target to minions of the active squad within the on-foot command radius that are idle or following (not holding). It writes the same `OnMinionAttackCommand` the radial uses.
- **Telegraphs:** an AI melee swing start enables `MeleeWindUp {elapsed, expectedSeconds = AttackBlob.hitTime, unparryable}`; the hit (or a whiff) clears it. `WindUpPresentationSystem` ramps a **white** flash for parryable attacks and a **red** one for `unparryable`, peaking at the expected hit. Ranged wind-ups already flash.
- **`AttackBlob.unparryable`** (new, default false). Bosses set it per attack later.

### 3.5 Guns and ammo (PC-D6, PC-D8)

- **Ownership:** `PlayerArsenal {hasPistol, hasBlunderbuss, hasRifle, equippedGun}`. Slots: 1/D-pad up = pistol, 2/right = blunderbuss, 3/left = rifle, 4/down = reviver. A new game owns none (the Coat Menu's CM-D8: guns arrive later). A debug toggle grants all three plus ammo (PC-Q4).
- **Data** on `ItemSO` (new fields, mirrored into `ItemBlob`): `magazineSize`, `reloadSeconds`, `playerFireCooldownSeconds`, `pelletCount`, `spreadHalfAngleDegrees`, `ammoResource`, `playerAttack`, `aimLinesStartHalfAngleDegrees`, `aimLinesCloseSeconds`, `powerShotAttack`, `powerShotMaxHalfAngleDegrees`, `playerProjectileRange`. Player stats are separate from the AI's (`rangedCooldownSeconds` stays the AI's).
- **Ammo:** three new `ResourceType`s: `PistolRounds`, `BlunderbussShot`, `RifleRounds` (the coat already plans "rounds per gun", PC-Q2). Crafted at the workstation from scrap (PC-Q3). `PlayerGunMagazines` holds the loaded rounds per gun. Reload (R/RB, `reloadSeconds`) moves `min(magazine − loaded, reserve)` from the ledger. Empty magazine + fire = auto-reload, plus a dry click if the reserve is empty.
- **Firing:** projectiles go through `ProjectileSpawnUtil` (extracted from `AiShootSystem`, behaviour-identical) and then the existing `ProjectileFlightSystem`. Friendly fire is already on.
  - **Pistol:** tap = 1 bullet, `playerFireCooldownSeconds` 0.22 (the fastest), magazine 6, reload 0.9 s.
  - **Blunderbuss:** 1 shot = `pelletCount` 7 pellets across `spreadHalfAngleDegrees` 18°, short life (`playerProjectileRange` 7 m), magazine 1, reload 1.4 s, a big push on hit.
  - **Rifle quick:** hold fire → `PlayerRifleCharge`; two dotted lines start at ±`aimLinesStartHalfAngleDegrees` (25°) and close linearly over `aimLinesCloseSeconds` (0.9 s). Release: if the current half-angle ≤ `powerShotMaxHalfAngleDegrees` (2°) **and** the assist target lies between the lines → `powerShotAttack` (`RiflePowerShot`). Otherwise a normal `RifleShot` with a random spread within the current half-angle. Magazine 1, reload 1.6 s.
  - **Rifle scoped:** hold Scope (LT / Left Ctrl). The camera offset slides toward the cursor, a reticle shows, move ×0.35, and fire shoots exactly at the cursor ground point with normal `RifleShot` damage (PC-Q5).
- **Gun aim:** the right stick or mouse direction, plus a ±12° assist toward the best **hostile** within range (allies excluded, PC-D10). Rocks: Fire throws a held rock (replaces aim + attack).
- **Sounds** (new `SoundType`s, placeholders until Lane S delivers): `GunshotPistol`, `GunshotBlunderbuss`, `GunshotRifle`, `PowerShot`, `Reload`, `DryFire`, `ParryClang`, `OrderAcknowledge`.

### 3.6 On-foot commands (PC-D14)

- **Command layer:** holding CommandLayer (LB / Q) opens the squad radial *and* turns the face buttons into orders (Attack / Regroup / Hold) and the D-pad into squad previous/next. KBM: Z / X / C order without holding Q; Q + 1–4 picks a squad; Tab cycles. While the layer is held, `PlayerInputManager` routes face buttons to orders, not to sword, parry, roll or interact.
- **Attack order targeting:** the best **hostile** along the aim direction within the on-foot command radius (15 m), via the same scoring helper as the sword assist. It no longer needs the 5 m `CombatTarget`.
- **Readable orders:** a red ring on the ordered target (`CommandTargetMarker`) until it dies or 6 s pass; an `OrderAcknowledge` grunt from one commanded minion; every failure (no target, squad locked, no one in range) shows a short **toast** on screen instead of `Debug.Log`.
- **RTS cleanup:** `UnitSelectionManager`'s F/X/R/Shift and `SquadCommandManager`'s Ctrl become real, rebindable actions (Phase 0). Check whether horde destination markers still show now that `MinionCommandSystem` is parked (T4.6).

---

## 4. Data model: pinned surfaces

Workers code against these exactly. Append-only enums are serialized as ints: **append, never insert**.

```csharp
// Data/Enums/AttackEnums.cs: append to DamageSource
SwordCombo1, SwordCombo2, SwordCombo3, SwordHeavy, PistolShot, BlunderbussPellet, RifleShot, RiflePowerShot,

// Data/Enums/ItemType.cs: append
Blunderbuss, Bread,

// Data/Enums/ResourceType.cs: append
PistolRounds, BlunderbussShot, RifleRounds, Bandage,

// Data/Enums/SoundType.cs: append
GunshotPistol, GunshotBlunderbuss, GunshotRifle, PowerShot, Reload, DryFire, ParryClang, OrderAcknowledge,

// new: Data/Enums/GameOverReason.cs
public enum GameOverReason : byte { WorkstationDestroyed, PlayerDied }
```

```csharp
// AttackSO + AttackBlob (append fields, baked by AttackLibraryBakingSystem)
public float hitPushDistance;   // non-lethal push in metres; 0 = none
public bool  unparryable;

// WitnessEvent (Components/AI/PopulationComponents.cs): append fields, written by DamageEventSystem
public DamageSource damageSource;
public float3 sourcePosition;

// CampLoopGameOver (Components/Player/PlayerWorkstationComponents.cs): append field
public GameOverReason reason;
```

```csharp
// new: Components/Combat/HitFeedbackComponents.cs (baked disabled on every unit with Health, via HealthAuthoring)
public struct HitFlash   : IComponentData, IEnableableComponent { public float remaining; public float4 color; }
public struct HitPush    : IComponentData, IEnableableComponent { public float3 velocity; public float remaining; }
public struct HitStop    : IComponentData, IEnableableComponent { public float remaining; }
public struct MeleeWindUp: IComponentData, IEnableableComponent { public float elapsed; public float expectedSeconds; public bool unparryable; }
public struct Staggered  : IComponentData, IEnableableComponent { public float remaining; }
public struct ParryMarked: IComponentData, IEnableableComponent { public float remaining; }
public struct CameraShake : IComponentData { public float trauma; }   // singleton; systems add, CameraShakeDriver decays
public struct HitFeedbackConfig : IComponentData                     // singleton, defaults in §3.1
{
    public float flashSeconds, pushSeconds;
    public float hitStopPlayerHitSeconds, hitStopHeavySeconds, hitStopParrySeconds, hitStopPlayerHurtSeconds;
    public float traumaPlayerHit, traumaPlayerHurt, traumaHeavy, traumaParry;
}
```

```csharp
// new: Components/Player/PlayerCombatComponents.cs (baked on the player by PlayerControllerAuthoring; inputs disabled)
public struct PlayerCombatSettings : IComponentData
{
    public float comboChainWindowSeconds, heavyChargeStartSeconds, heavyChargeFullSeconds;
    public float swordAssistRange, swordAssistHalfAngleDegrees, swordArcHalfAngleDegrees, lungeDistance, heavyLungeDistance, lungeSeconds;
    public float parryWindowSeconds, parryRecoverySeconds, parryFrontHalfAngleDegrees, staggerSeconds, parryMarkSeconds, bulletDeflectSpeedMultiplier;
    public int   halfHeartsPerHit, halfHeartsPerHeal;
    public float hurtInvulnerableSeconds, bandageChannelSeconds, deathToGameOverSeconds;
    public float gunAssistHalfAngleDegrees, scopedMoveSpeedMultiplier, onFootOrderRange;
}
// inputs (routed by PlayerInputManager)
public struct AttackHeldPlayerInput      : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct OnAttackReleasedPlayerInput: IComponentData, IEnableableComponent { public float heldSeconds; }
public struct FireHeldPlayerInput        : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct OnFireReleasedPlayerInput  : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct OnFirePressedPlayerInput   : IComponentData, IEnableableComponent { }
public struct ScopePlayerInput           : IComponentData, IEnableableComponent { }
public struct OnParryPlayerInput         : IComponentData, IEnableableComponent { }
public struct OnReloadPlayerInput        : IComponentData, IEnableableComponent { }
public struct BandageHeldPlayerInput     : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct CommandLayerPlayerInput    : IComponentData, IEnableableComponent { }
public struct OnOrderPlayerInput         : IComponentData, IEnableableComponent { public QuickCommandType command; }
public struct OnSquadSelectPlayerInput   : IComponentData, IEnableableComponent { public int squadIndex; public int cycleDelta; } // squadIndex 0 = use cycleDelta
public struct PlayerAimPoint             : IComponentData { public float3 worldPoint; public bool hasCursorPoint; }       // KBM cursor / scope point on the ground
// state
public struct PlayerMeleeCombo   : IComponentData { public byte step; public float chainWindowRemaining; public bool charging; public float chargeSeconds; }
public struct PlayerMeleeArcSwing: IComponentData, IEnableableComponent { public DamageSource damageSource; public float3 direction; public float elapsed; public bool hitFired; }
public struct PlayerLunge        : IComponentData, IEnableableComponent { public float3 direction; public float distance; public float elapsed; public float duration; public float restoreMoveSpeed; }
public struct PlayerParry        : IComponentData, IEnableableComponent { public float elapsed; }
public struct ParryLanded        : IComponentData, IEnableableComponent { public Entity attacker; }
public struct HurtInvulnerable   : IComponentData, IEnableableComponent { public float remaining; }
public struct PlayerDeath        : IComponentData, IEnableableComponent { public float elapsed; }
public struct PlayerBandageChannel : IComponentData, IEnableableComponent { public float elapsed; }
public struct PlayerArsenal      : IComponentData, IPersist { public bool hasPistol, hasBlunderbuss, hasRifle; public ItemType equippedGun; }
public struct PlayerGunMagazines : IComponentData, IPersist { public int pistolLoaded, blunderbussLoaded, rifleLoaded; }
public struct PlayerReload       : IComponentData, IEnableableComponent { public ItemType gun; public float remaining; }
public struct PlayerGunCooldown  : IComponentData, IEnableableComponent { public float remaining; }
public struct PlayerRifleCharge  : IComponentData, IEnableableComponent { public float elapsed; }
```

```csharp
// new: Utils/PlayerCombatRules.cs: pure, Burst-safe, covered by Tests/PlayerCombatRulesTests.cs
public static class PlayerCombatRules
{
    // float.MaxValue = rejected (out of range or outside the cone). Lower is better.
    public static float ScoreAssistTarget(in float3 origin, in float3 aimDirection, in float3 candidatePosition, float range, float halfAngleDegrees);
    public static byte  NextComboStep(byte currentStep, float chainWindowRemaining);            // 0 → 1 → 2 → 3 → 1
    public static bool  IsParryActive(float parryElapsed, float windowSeconds);
    public static bool  IsInFrontArc(in float3 defenderPosition, in float3 defenderForward, in float3 attackerPosition, float halfAngleDegrees);
    public static float RifleLinesHalfAngle(float chargeElapsed, float startHalfAngleDegrees, float closeSeconds);
    public static bool  IsRiflePowerShot(float currentHalfAngleDegrees, float powerMaxHalfAngleDegrees, float angleToTargetDegrees);
    public static int   RoundsToReload(int magazineSize, int loaded, int reserve);
}

// new: Utils/ProjectileSpawnUtil.cs: extracted from AiShootSystem's inline spawn block
public static class ProjectileSpawnUtil
{
    public static void SpawnProjectile(EntityCommandBuffer commandBuffer, Entity projectilePrefab, in float3 muzzlePosition,
        in float3 planarDirection, float speed, Entity shooter, DamageSource damageSource, float lifetimeSeconds);
}
// If AiShootSystem spawns through EntityManager rather than an ECB, the worker keeps the same shape over EntityManager and logs the drift in §9.

// new: MonoBehaviours/UI-side static queue
public static class CommandFeedback { public static void Post(string message); public static bool TryDequeue(out string message); }
```

**Input action names** (Phase 0 adds these to `PlayerControls.inputactions`; `PlayerInputManager` finds them by these names):
- Player map: `Fire`, `Scope`, `Parry`, `Reload`, `Bandage`, `CommandLayer`, `OrderAttack`, `OrderRegroup`, `OrderHold`, `SquadPrevious`, `SquadNext`, `SquadPick1`–`SquadPick4`.
- ControlUnits map: `FollowModifier`, `StopModifier`, `ReturnModifier`, `HoldModifier`, `AssignSquadModifier`.
- Removed: Player `Aim`, `Focus`.
- Kept: `Attack` (now press + hold + release), `ItemSlot1-4` (guns + reviver), `QuickCommand` becomes `CommandLayer` (rename keeps bindings).

---

## 5. Systems and placement

| System | Group (folder) | Notes |
|---|---|---|
| `PlayerCombatTargetingSystem` (rewrite) | `PlayerInputSystemGroup` | aim-weighted, allies excluded |
| `PlayerAttackSystem` (rewrite) | `PlayerInputSystemGroup` | combo, charge, heavy, always swing, writes `PlayerMeleeArcSwing` + `PlayerLunge` |
| `PlayerParrySystem` (new) | `PlayerInputSystemGroup` | window and recovery; cancels own swing |
| `PlayerGunEquipReloadSystem` (new) | `PlayerInputSystemGroup` | slot → `equippedGun`, reload, cooldown tick |
| `PlayerGunFireSystem` (new) | `ItemSystemGroup/ItemEquipSystemGroup`, `[UpdateBefore(AiShootSystem)]` | pistol, blunderbuss, rifle quick + scoped, uses `ProjectileSpawnUtil` |
| `PlayerBandageSystem` (new) | `PlayerEquipmentSystemGroup` | hold channel, interrupt on `HurtInvulnerable` turning on |
| `PlayerLungeMoveSystem` (new) | `MovementSystemGroup/MovementFollowerSystemGroup` | mirrors `PlayerRollMoveSystem` |
| `HitPushSystem` (new) | `MovementSystemGroup/MovementExecutionSystemGroup`, after `UnitMoverSystem`, beside `PlayerBodyBlockSystem` | position shove, skips `Dead` and the rolling player |
| `PlayerMeleeArcHitSystem` (new) | `CombatExecutionSystemGroup`, `[UpdateBefore(AttackRequestSystem)]` | main-thread `raw` enqueue, the `HazardZoneSystem` pattern |
| `PlayerDamageRulesSystem` (new) | `CombatReactionSystemGroup`, after `DamageResolutionSystem`, before `DamageEventSystem` | hearts, i-frames, melee parry |
| `HitFeedbackSystem` (new) | `CombatReactionSystemGroup`, after `DamageEventSystem` | reads `WitnessEvents` and `ParryLanded` |
| `HitFeedbackTickSystem` (new) | `HealthSystemGroup` | ticks `HitFlash/HitPush/HitStop/Staggered/ParryMarked/HurtInvulnerable` timers |
| `PlayerDeathSystem` (replaces `PlayerKnockoutSystem`) | `HealthSystemGroup`, `[UpdateBefore(DeathSystem)]` | |
| `StaggerSystem` (new) | `StateMachineSystemGroup` (Opus picks the exact slot after reading `Systems_AI.md`) | interrupt and gate |
| `ParryMarkOrderSystem` (new) | `MinionActionSelectionSystemGroup`, before `MinionActionSelectionSystem` | writes `OnMinionAttackCommand` |
| `HitStopSystem` (new) | `AnimationSystemGroup` | design from the T1.4 probe |
| `WindUpPresentationSystem` (extend) | `AnimationSystemGroup` (existing) | sole writer of `BodyPartFlash` |
| `PlayerRestSystem` (new) | `BuildingsSystemGroup` | consumes `RestRequest` |
| MonoBehaviours | — | `CameraShakeDriver`, `RifleAimLinesPresenter`, `ScopeReticleUI`, `CommandFeedbackToastUI`, `CommandTargetMarkerPresenter` |

New systems go in the folder named after their group (`SystemPlacementConformanceTests` checks this).

---

## 6. Build phases

Ids: `T<phase>.<n>`. **[ps]** = parallel-safe within its wave. **[opus]** / **[sonnet]** = model. Every task lists its files; a worker edits only those.

### Phase 0: controls, input plumbing, cleanup

**Wave 0.A** (all [ps])
- [ ] **T0.1 [sonnet]** Rebind `Assets/Settings/Input/PlayerControls.inputactions` to [`Controls_Guide.md`](../Design/Controls_Guide.md): add the §4 actions with KBM and gamepad bindings (chords as `ButtonWithOneModifier` composites; holds as `Hold` interactions), rename `QuickCommand` → `CommandLayer`, remove `Aim` and `Focus`, fix RB double-binding, move `OpenCoat` (gamepad) to Select-tap and `DeployWorkstation` to Select-hold. The JSON must stay valid. If a generated C# wrapper exists for the asset, note it (Unity regenerates it on import). *Read:* the asset; `PlayerInputManager.cs` lines 495–665 (names only).
- [ ] **T0.2 [sonnet]** Create `Components/Player/PlayerCombatComponents.cs` (§4, verbatim) and bake it in `Authoring/Player/PlayerControllerAuthoring.cs`: inputs and state disabled; `PlayerCombatSettings` serialized with the §3 defaults; `PlayerArsenal` and `PlayerGunMagazines` zeroed; slots 1–4 = Pistol/Blunderbuss/Rifle/Reviver. Skill `dots-authoring-baker`. *Files:* those two.
- [ ] **T0.3 [sonnet]** Create `Components/Combat/HitFeedbackComponents.cs` (§4) and bake the per-unit ones disabled in `Authoring/Units/HealthAuthoring.cs`; the `HitFeedbackConfig` singleton is created by `HitFeedbackSystem.OnCreate` later (T1.8), so no authoring for it.
- [ ] **T0.4 [sonnet]** Enum appends (§4: `DamageSource`, `ItemType`, `ResourceType`, `SoundType`, new `GameOverReason.cs`) plus `PlayerResourcesSnapshot` fields for the four new resources (and wherever it is filled and applied: ask a Haiku verifier for `PlayerResourcesSnapshot` readers first, paste them into the brief). *Files:* the enum files and `ResourceComponents.cs`; the snapshot sync systems are a T0.4b worker if they need edits.
- [ ] **T0.5 orchestrator** Cleanups (the peer reorganization session deletes the `DamageAnimEventSystem.cs` TODO stub in its own commit, 2026-12-12; confirm it is gone): rename the single-letter loop variables in `DamageEventSystem.cs` (`SourceHostileToTarget`) and `UnitSelectionManager.cs` (`SelectInRect`, `CycleFormationForSelectedHordes`); fix the stale comment in `Components/Player/PlayerMinionCommandComponents.cs:4`.

**Wave 0.B** (after the 0.A gate)
- [ ] **T0.6 [opus]** `PlayerInputManager.cs`: route every new action to its §4 component; Attack/Fire press + held seconds + release; **command-layer mode** (while `CommandLayer` is held, face buttons → `OnOrderPlayerInput`, D-pad → `OnSquadSelectPlayerInput`, and attack/parry/roll/interact are not raised); KBM cursor → ground point → `PlayerAimPoint` every frame on foot; clear the new components in `ApplyActionMapSwitch`. *Read:* the whole handler region (grep `private void On` and the map-switch block).
- [ ] **T0.7 [ps][sonnet]** `UnitSelectionManager.cs` + `SquadCommandManager.cs`: replace every `Keyboard.current` read with the new ControlUnits actions (resolve them like `ResolveCycleFormationAction`). Behaviour unchanged.
- [ ] **T0.8 [ps][sonnet]** `ItemEquipSystemGroup/PlayerUnequipSystem.cs` + `PlayerInputSystemGroup/PlayerAimSystem.cs`: throw on `OnFirePressedPlayerInput` instead of aim + attack; `AimDirection` comes from the right stick, else `PlayerAimPoint` (KBM), else the move direction; the aim indicator shows while a gun is equipped or a rock is held.

Gate Phase 0, then a quick owner-free sanity pass: enter Play in `Scenes/CampLoop.unity`, the console is clean, moving, rolling and the old single swing still work.

### Phase 1: feedback layer and sword

**Wave 1.A** (all [ps])
- [ ] **T1.1 [sonnet]** `AttackSO.cs` + `AttackBlobs.cs` (and the `AttackLibraryBakingSystem` copy line, a third file: allowed because it is one line, otherwise a T1.1b): append `hitPushDistance`, `unparryable`.
- [ ] **T1.2 [sonnet]** Extend `WindUpPresentationSystem.cs` to also read `HitFlash` (priority: hit > wind-up). Same body-part and merged-group loops and `CameraVisible` skip. First confirm `_FlashColor` reaches every live unit kind (citizen cutout parts on `2DPaintedShader`, merged VAT groups). If a kind lacks it, stop and report: that becomes a `shader-edit` task.
- [ ] **T1.3 [sonnet]** New `HitPushSystem.cs` (§5). Ease-out shove of `velocity * dt`; skip `Dead`, `PlayerRoll`, `HitStop`; check the movement toolkit for a walkable-cell query and use it if one exists, else log in §9.
- [ ] **T1.4 [opus]** **Probe, then build** `HitStopSystem.cs`: read `PlaybackApi` (`Packages/com.dotsanimationtoolkit/Runtime/Api/PlaybackApi.cs`) to see whether a per-actor speed of 0 can be restored to the clip's previous speed exactly. If yes: freeze the actor's layers and its `Movement` while `HitStop` is enabled. If not: freeze `Movement` and hold the root/visual pose by another means the probe finds, and record which in §9. Never `Time.timeScale`.
- [ ] **T1.5 [sonnet]** New `MonoBehaviours/Managers/CameraShakeDriver.cs`: reads the `CameraShake` singleton's `trauma` each `LateUpdate`, applies `trauma²`-scaled Perlin offset through the live camera's `CinemachineCameraOffset` (add the component at runtime if missing; verify the Cinemachine 3.1 API in `Library/PackageCache` first), decays trauma and writes it back. `CameraManager.cs` adds it in `Awake` (one line, allowed).
- [ ] **T1.6 [sonnet]** New `Utils/PlayerCombatRules.cs` (§4 signatures) + `Tests/PlayerCombatRulesTests.cs`. One test per rule that would fail on an obvious wrong implementation (cone edge, combo wrap, power-shot edge, reload clamp). Skill `dots-test`.
- [ ] **T1.7 [sonnet]** New Editor menu `Editor/ContentAuthoring/PlayerCombatAssetSetup.cs` (idempotent): creates the eight new AttackSO assets under `ScriptableObjects/Attacks/` with the §3 numbers (sword 20/20/35, heavy 50, pistol 20, pellet 12, rifle 40, power 100, push distances from §3.1), adds them to `_AttackLibrary.asset` (check how the library orders entries first: indexed by `DamageSource`), adds the sword DamageSources to the player's `UnitSO` attack list mapped to the existing attack action/clip, and creates `Bread.asset` (Consumable, Healing). **The orchestrator runs the menu via `execute_code`**, then refreshes.

**Wave 1.B** (after the 1.A gate)
- [ ] **T1.8 [sonnet]** `DamageEventSystem.cs`: fill the two new `WitnessEvent` fields (two lines). New `HitFeedbackSystem.cs` + `HitFeedbackTickSystem.cs` (§3.1, §5), with the `HitFeedbackConfig` singleton created in `OnCreate` with the §3.1 defaults. (Three files: the `DamageEventSystem` edit is two lines and may be done by the orchestrator instead.)
- [ ] **T1.9 [sonnet]** Rewrite `PlayerCombatTargetingSystem.cs`: `PlayerCombatRules.ScoreAssistTarget` with the aim direction, allies excluded (§3.2). Keep the single-threaded tie behaviour.
- [ ] **T1.10 [opus]** Rewrite `PlayerAttackSystem.cs`: combo, charge, heavy, always swing, lunge, `PlayerMeleeArcSwing`, clip speeds (§3.2). Keep the roll attack buffer and the cutscene gates.
- [ ] **T1.11 [ps][sonnet]** New `PlayerMeleeArcHitSystem.cs` (§3.2 arc, friendly fire, the Attack-event match as in `AttackRequestJob.HasAttackAnimationEventFired`, `AttackSwing` sound on a whiff).
- [ ] **T1.12 [ps][sonnet]** New `PlayerLungeMoveSystem.cs` (mirror `PlayerRollMoveSystem.cs` lines 90–110).

Gate, then **⏸ Owner checkpoint 1** (`Scenes/CampLoop.unity`): hit a bandit with the sword: white flash, tiny freeze, small push, light shake. Tap ×3 for the combo (the third hits harder); hold and release for the heavy; swing at empty air (it still swings); stand beside your own zombie and swing (it gets hit: friendly fire); watch two armies fight (flash and push, no freezes).

### Phase 2: hearts, death, healing, telegraphs, parry

**Wave 2.A** (all [ps])
- [ ] **T2.1 [opus]** New `PlayerDamageRulesSystem.cs` (§3.3 + §3.4 melee parry) and `ProjectileFlightSystem.cs`: `HurtInvulnerable` excluded from candidates **and** the bullet deflect (§3.4). Uses `PlayerCombatRules.IsParryActive` and `IsInFrontArc`.
- [ ] **T2.2 [opus]** New `PlayerDeathSystem.cs`; delete `PlayerKnockoutSystem.cs` and `PlayerKnockedOut` usage (§3.3, PC-D4). `CaravanBroken` no longer triggers `CampLoopGameOver`; check `WorkstationDestroyedSystem` and `CampLoopRulesAuthoring` for other game-over triggers and keep only the ones that are not a broken caravan. Player authoring `Health` max = 6 (one line in `PlayerControllerAuthoring.cs`, allowed).
- [ ] **T2.3 [sonnet]** `UI/PlayerVitalsUI.cs`: a heart row (full/half/empty, placeholder shapes), blinking while `HurtInvulnerable`; remove the knockout overlay. `UI/CampLoopGameOverUI.cs`: text per `GameOverReason`. Skill `ui-uitk`.
- [ ] **T2.4 [sonnet]** `ItemConsumeSystem.cs`: a MedKit consumed by the player adds 1 `Bandage` via `ResourceLedger.QueueAdd`; a Healing consumable for the player heals `halfHeartsPerHeal`. New `PlayerBandageSystem.cs` (§3.3).
- [ ] **T2.5 [sonnet]** `Utils/BehaviorCommands/RequestCommands.cs` (swing start, around line 39) enables `MeleeWindUp`; `AttackRequestSystem.cs` disables it when the hit fires or whiffs. (Telegraph producer.)
- [ ] **T2.6 [sonnet]** New `PlayerParrySystem.cs` (§3.4 input, window, recovery, cancel own swing).
- [ ] **T2.7 [sonnet]** New `RestRequest` (append to `WorkstationComponents.cs`) + `PlayerRestSystem.cs`; the button in `UI/WorkstationMenuUI.cs` is a T2.7b worker.

**Wave 2.B**
- [ ] **T2.8 [sonnet]** `WindUpPresentationSystem.cs`: `MeleeWindUp` ramp (white / red for unparryable), `HurtInvulnerable` blink, heavy charge-full pulse (priority from §3.1).
- [ ] **T2.9 [opus]** `StaggerSystem.cs` (§3.4 stagger). *Read first:* `Vault/Code/Systems_AI.md`, `BehaviorExecutionSystem.cs` (grep the gating checks), `ActionInterruptRequest`.
- [ ] **T2.10 [ps][sonnet]** New `ParryMarkOrderSystem.cs` (§3.4 mark). Find where the active squad index lives (grep `SetActiveSquad` in `SquadCommandManager.cs`).
- [ ] **T2.11 [ps][sonnet]** `HitFeedbackSystem.cs`: `ParryLanded` → big flash on the attacker, parry hit-stop, trauma, `ParryClang`; clear `ParryLanded`.

Gate, then **⏸ Owner checkpoint 2:** three hearts on the HUD; each hit takes exactly one and the player blinks for a second; bandits flash white before a swing; parry on the flash (B / F): clang, freeze, the bandit staggers and your nearby zombies jump on it; parry a bandit's bullet and it flies back; go to 0 hearts: "You died" plus Restart; pick up a MedKit, then hold D-pad down / H to bandage; rest at the caravan.

### Phase 3: guns and ammo

**Wave 3.A** (all [ps])
- [ ] **T3.1 [sonnet]** `ItemSO.cs` + `Data/Structs/ItemBlobs.cs` (+ the one-line copy in `ItemLibraryAuthoring`): the §3.5 fields.
- [ ] **T3.2 [sonnet]** `WorkstationComponents.cs` (`WorkstationRecipes` ammo costs: 1 scrap → 6 pistol rounds / 2 blunderbuss shot / 2 rifle rounds; `CraftAmmoRequest {ResourceType ammo; int batches}`) + `WorkstationAuthoring.cs`. The craft branch in `WorkstationCraftSystem.cs` and menu buttons in `WorkstationMenuUI.cs` are **T3.2b [sonnet]** in Wave 3.B.
- [ ] **T3.3 [sonnet]** Extract `Utils/ProjectileSpawnUtil.cs` from `AiShootSystem.cs` (behaviour-identical). Followed by a **Sonnet verifier** behaviour-equivalence check.
- [ ] **T3.4 [sonnet]** Extend `PlayerCombatAssetSetup.cs`: create `Blunderbuss.asset` (projectile prefab = the pistol's), fill player gun fields on Pistol/Rifle/Blunderbuss (§3.5 numbers). The orchestrator runs it.
- [ ] **T3.5 [sonnet]** New `MonoBehaviours/RifleAimLinesPresenter.cs` (two dotted `LineRenderer`s from `PlayerRifleCharge` + `AimDirection` + `RifleLinesHalfAngle`; they turn solid when the power window is reached) + `UI/ScopeReticleUI.cs`.

**Wave 3.B**
- [ ] **T3.6 [sonnet]** New `PlayerGunEquipReloadSystem.cs` (slot → `equippedGun` if owned, reload via `RoundsToReload` and the ledger, cooldown tick, auto-reload, dry fire).
- [ ] **T3.7 [opus]** New `PlayerGunFireSystem.cs` (§3.5 pistol, blunderbuss, rifle quick and power shot, scoped; gun assist with allies excluded; sounds; muzzle = the equip socket if the player has one, else position + up 1 + aim × 0.5).
- [ ] **T3.8 [ps][sonnet]** `CameraZoomController.cs`: scope offset toward `PlayerAimPoint` while `ScopePlayerInput`; scoped and bandage move multipliers where the player's move speed is set (grep `restoreMoveSpeed` precedent).
- [ ] **T3.9 [ps][sonnet]** Debug toggle "Grant arsenal + 30 of each ammo" on the existing debug menu (grep `DebugMenu`).
- [ ] **T3.2b [ps][sonnet]** (see T3.2).

Gate, then **⏸ Owner checkpoint 3:** grant the arsenal; pistol: rapid taps, reload after 6; blunderbuss: point-blank spray that also hits your own zombie in the cone; rifle: hold fire and watch the lines close; release on a bandit when they meet = power shot (one-shots a basic bandit); hold LT / Left Ctrl to scope and click a far target; run out of reserve ammo and craft more at the caravan.

### Phase 4: on-foot commands and the RTS cleanup

**Wave 4.A** (all [ps])
- [ ] **T4.1 [sonnet]** `SquadCommandManager.cs`: consume `OnOrderPlayerInput` and `OnSquadSelectPlayerInput`; Attack target = best hostile along the aim within `onFootOrderRange` via `ScoreAssistTarget`; every `Debug.Log` failure → `CommandFeedback.Post`; one `OrderAcknowledge` sound per order.
- [ ] **T4.2 [sonnet]** New `UI/CommandFeedbackToastUI.cs` (code-built UI Toolkit like `PlayerVitalsUI`, 2 s toasts, bottom centre) + `CommandFeedback` static queue (§4).
- [ ] **T4.3 [sonnet]** New `MonoBehaviours/CommandTargetMarkerPresenter.cs`: a red ground ring on the ordered target until dead or 6 s (follow `OnFootCommandRing`'s `LineRenderer` approach).
- [ ] **T4.4 [sonnet]** `UI/QuickCommandRadialUI.cs`: opens while `CommandLayerPlayerInput` is held; the face-button orders highlight their wedge; a right-stick flick selects on release.
- [ ] **T4.5 [haiku verifier → sonnet worker]** Do horde destination markers still appear (`OrderMarkerSystem`, `HordeOrderMarker`) with `MinionCommandSystem` parked? If not, show them from `UnitSelectionManager.IssueMoveCommand`.

Gate, then **⏸ Owner checkpoint 4:** on foot, hold LB / Q: the wheel opens; LB + X (or Z) on a bandit: your squad charges it, a red ring marks it, a grunt confirms; LB + Y (X) regroups; LB + B (C) holds; LB + D-pad switches squads; an order with nobody in range shows a toast.

### Phase 5: tuning and retiring

- [ ] **T5.1 orchestrator + owner** A tuning session on `PlayerCombatSettings`, `HitFeedbackConfig`, the AttackSO numbers and the gun fields with the owner playing. Values change in assets, not code.
- [ ] **T5.2 [sonnet]** Docs: `Vault/Code/Systems.md` (Player and Combat sections, new systems), `Vault/Code/Contracts.md` (the new requests and events), `Vault/Code/Gotchas.md` (the player-damage filter between resolution and drain; `BodyPartFlash` has one writer; `DamageSource` indexes the attack library).
- [ ] **T5.3 orchestrator** Retire: `git mv` this spec to `Vault/Verification/`, write `verify-player-combat.md` from the four checkpoints, update the `Vault/Specs/README.md` row, commit.

---

## 7. Verification

Real logic gets EditMode tests, and only that (`PlayerCombatRulesTests`, revert-to-fail per memory *Test Only Essentials*). Everything else is owner play at the four ⏸ checkpoints in `Scenes/CampLoop.unity` (bandits, guns, the caravan and squads all exist there). Captures are the orchestrator's, read before asking the owner. Every phase runs "compile + rebake + play" before its checkpoint.

---

## 8. Open decisions (defaults in force unless the owner says otherwise)

- [x] **PC-Q1** Settled 2026-12-12 → PC-D4: 0 hearts is always death; a broken caravan is not death or a loss.
All settled by the owner 2026-12-12 at build start: every default below accepted as written.

- [x] **PC-Q2** Ammo per gun (three resources), matching the Coat Menu's "rounds per gun".
- [x] **PC-Q3** Ammo in v1 is crafted at the workstation from scrap (1 scrap → 6 pistol / 2 blunderbuss / 2 rifle) plus the debug grant; bandit drops later.
- [x] **PC-Q4** A new game starts with no guns and no ammo (CM-D8: guns arrive later); the debug toggle grants them.
- [x] **PC-Q5** Scoped rifle shots: perfectly accurate, normal `RifleShot` damage. The power shot belongs to the quick-shot lines only.
- [x] **PC-Q6** Rest at the caravan heals to full and advances the world clock 1 hour if `WorldTime` exposes a simple advance, otherwise heals only (log which in §9).
- [x] **PC-Q7** Hit-stop and shake only on hits involving the player plus parries; army-versus-army gets the flash and push only.
- [x] **PC-Q8** Bandage and food each heal one heart.
- [x] **PC-Q9** 1.0 s of i-frames after the player is hit.
- [x] **PC-Q10** No gun model on the player until art exists (muzzle flash and sound only), unless the player's rig already has an equip socket the AI's pistol model can attach to.
- [x] **PC-Q11** All §3 numbers are first guesses for the T5.1 tuning session.

## 9. Log

- 2026-12-12: owner confirmed PC-Q1 (0 hearts always death; a broken caravan is not), folded into PC-D4.
- 2026-12-12: spec written from the owner Q&A plus four read-only inventories (input, health/healing, guns/ammo, feedback hooks). The vault was mid-move to `Vault/` by a peer session at the time; paths here use the new layout.
- 2026-12-12 build, Phases 0–3 (`fac61e15` … `585d58ea`), all on the offline gate; Unity MCP was down for the whole build, so no Editor compile, Burst check, rebake, test run or play yet. Drift from the spec:
  - The gate command is `devloop.py gate game` (chains all 12 assemblies); a single-assembly gate compiles against Unity's stale build. The gate also missed source-generator errors (`SGSG####`) until `856ecc48`.
  - Input: `SquadNext` lost its Tab binding (SwitchControls already cycles squads on Tab); ItemSlot3/4 moved to D-pad left / D-pad down (Tap); Interact, Drop, Deploy and OpenCoat trigger on press. `ExpireLastFrameCombatPresses` clears one-frame combat presses at the top of each poll (stuck presses fired the next rock/gun).
  - `HitPush` owns its own timer (not the tick system) and pauses during hit-stop. Hit-stop = `PlaybackApi.SetSpeed(0)` with a saved-speed map restored after at most 3 frames, plus `HitStopMovementFreezeSystem` snapping roots back to `LocalToWorld`.
  - The UnitSO sword mapping was skipped; `PlayerMeleeArcHitSystem` falls back to the unit's first attack clip. `Bread.asset` had itemType Wood; the asset menu fixes it.
  - Player max health 6 is set on `PlayerUnit.prefab`'s `HealthAuthoring` by the asset menu (the player is placed in subscenes, never spawned, so `UnitSO.maxHealth` never applies).
  - PC-Q6: Rest heals only. `WorldClock` has no clean one-hour advance (only the per-frame tick and whole-day `WorldClockSkipRequest`).
  - `MeleeWindUp` is enabled by `RequestCommands` with `expectedSeconds`/`unparryable` zero; `AttackRequestSystem` fills them from the attack blob every frame (the command context has no blob).
  - The melee parry only accepts hits whose `sourcePosition` is within 0.75 m of the attacker (projectile/thrown hits carry the impact point), so a bullet is parried only through the deflect in `ProjectileFlightSystem`.
  - Bandage, scope and charge slows all multiply and divide back, never store an absolute speed, so they compose in any order.
  - `PlayerGunEquipReloadSystem` runs in `PlayerInputSystemGroup` (before `PlayerEquipmentInputSystem`, which clears the slot press). Pressing the equipped gun's slot holsters it.
  - `ProjectileSpawnUtil` has an `EntityManager` overload (the AI path; behaviour-identical, verified) and the ECB overload with an explicit `radius`.
  - Horde destination markers had no writer since `MinionCommandSystem` was parked; `UnitSelectionManager.IssueMoveCommand` shows them again (T4.5).
- 2026-12-12: Phase 4 built (`347cf7f0`); Phase 3 review fixes (`78626110`). T5.2 docs done. Retired to `Vault/Verification/` with [verify-player-combat.md](verify-player-combat.md). Still owed: the Editor pass (compile, Burst, the asset menu, rebake, `PlayerCombatRulesTests`), the four owner checkpoints, and the T5.1 tuning session.
