---
title: Open-world slice Phase 1 — resources in the world + camp build mode (run spec)
created: 2026-12-15
area: run
status: "Built and merged to main 2026-12-15 on the owner's word (ows1-res, ows1-build; trunk e97a19f2). PlayMode: ows1-res 22/22, ows1-build 6/6 (run by the director; the broker has no PlayMode). Slice scene Assets/Scenes/OpenWorldSlice.unity committed and baked; awaiting the owner's play."
---

# Open-world slice Phase 1 (run spec)

Design source: `Specs/OpenWorldSlice_System.md` (read §2 OS-D1 to OS-D14 and §3 Phase 1; do not re-ask settled decisions).
This file only cuts the work into two tracks and fixes the seam between them.

**The fantasy (owner 2026-12-15):** you park the caravan and *make camp*, then slowly build it out into a more robust camp. In the
spirit of Cult of the Lamb: buildings are placed on a grid inside your camp, you feed them resources and they process them, and
later minions carry resources between buildings until the camp is a small factory. Phase 1 builds the first link of that chain.
Build everything so the next building is data, not code.

## 1. How the run works

- Run with `/worktree-run`. Two spec-leads in parallel. Spec id = track id (`ows1-res`, `ows1-build`), spec path = this file.
  Each lead reads its own track section, §2 (the seam) and §5 (rules), plus the source spec.
- Models are chosen: leads `opus`, workers `sonnet`.
- Leads follow `.claude/agents/spec-lead.md`, CLAUDE.md's brief checklist and `Vault/Code/RULES.md`. Before editing a folder read
  its `Vault/Code/` note; after adding a system or solving a non-obvious problem, update it.
- Leads never edit `.unity` scenes or touch Unity MCP. The director builds the slice scene (OS-D10) and wires scene objects
  (library authoring, prefab-reference singletons, ghost/overlay presenters) during review.
- All tuning numbers go in `Assets/_Scripts/Data/ConstGameData.cs`, each track in **its own nested class** (§2), placed where §2
  says, so the two branches merge cleanly.

## 2. The seam between the tracks

| Shared file | ows1-res adds | ows1-build adds |
|---|---|---|
| `ConstGameData.cs` | `public static class Gathering` placed directly after `Minions` | `public static class Building` placed directly after `Caravan` |
| `PlayerControllerAuthoring.cs` | `InteractHeldPlayerInput`, `PlayerHarvest` on the player | build-mode components on the player |
| `PlayerInputManager.cs` | poll the Interact action's held state (beside `PollBandageHold`) | the Build action map switch + cursor ground point |
| `SystemGroups.cs` | only if a new player subgroup is needed | only if a new group is needed |

Keep every hunk in those files small and local; a merge conflict there is resolved by a worker, not by redesign.

**The smelter crosses the seam this way:** ows1-res owns `Smelter.prefab`, `SmelterAuthoring` and everything the smelter does once
it exists. ows1-build owns how *any* building gets placed: the building catalog, the grid, the ghost, the cost charge. ows1-build
ships with one placeholder definition (`CampCrate`, 1×1, costs 1 wood) so it stands alone. After both merge, the director adds the
`Smelter` definition asset (2×2, 10 wood + 3 scrap, prefab = ows1-res's `Smelter.prefab`) to the catalog. Neither lead
references the other's types.

## 3. Track ows1-res — resources in the world + the smelter (lead: opus)

### 3.1 Waves

**W1 Ore + tuning.** Append `Ore` to the end of `ResourceType` (`Data/Enums/ResourceType.cs`; appending keeps saved ints valid).
Add `ore` to `PlayerResourcesSnapshot` and both switches in `Systems/SaveSystemGroup/ResourceSaveSyncSystem.cs`, and an Ore slot to
`UI/ResourceHudUI.cs` (list at line ~12). Grep every `switch` over `ResourceType` (`DebugResourceMenu`, `WorkstationCraftSystem`,
`PlayerControllerAuthoring`) and handle Ore where a default would be wrong. `ConstGameData.Gathering`:
`PLAYER_HARVEST_SECONDS = 2`, `SMELTER_TEND_TICK_SECONDS = 0.5`, `SMELTER_CYCLE_SECONDS = 6`, `SMELTER_HOPPER_CAP = 10` (each of
ore and wood), `SMELTER_OUTPUT_CAP = 20`, `SALVAGE_SCRAP_PER_RAIDER = 2`. Node amounts stay on the prefabs' `ResourceNodeAuthoring`.

**W2 Harvesting on foot (OS-D7).**
- `ResourceNodeAuthoring`'s baker adds `PlayerInteractable` (enabled) so `PlayerTargetingSystem` finds nodes. Nodes with
  `CampLootLocked` must not be harvestable until unlocked (minions already skip them; do the same).
- Input: an enableable `InteractHeldPlayerInput { float heldSeconds }`, raised while the `Interact` action is held, polled like
  `PollBandageHold` in `MonoBehaviours/Managers/PlayerInputManager.cs` (~line 418; read the phase/IsPressed comment there; gamepad
  Y carries Tap=Interact and Hold=Drop, so keyboard E is the target; note the gamepad behaviour in the report, do not redesign it).
- `PlayerHarvest { Entity node; float timer; }` (enableable) on the player. A new system consumes the E press
  (`OnInteractPlayerInput`) only when the player's `Target` has a `ResourceNode` or a `Smelter`, enables `PlayerHarvest`. While
  `InteractHeldPlayerInput` is on and the node is still the target and in reach: every `PLAYER_HARVEST_SECONDS` take
  `1` from the node straight to the ledger (`ResourceLedger.QueueAdd`, see `MinionGatherSystem`). Release, losing the target or
  an emptied node ends it.
- Emptying follows `MinionGatherSystem`: a keyed node (`HarvestableNodeKey`, terrain trees) stays as a stump; any other node is
  destroyed, **unless it carries the new tag `KeepWhenEmptied`** (the smelter). Apply the same tag check in `MinionGatherSystem`
  (line ~229) so neither path destroys a smelter.
- Feedback: a "+1 Wood" style line through `UI/CommandFeedbackToastUI.cs` per yield (find its entry point). Progress bar optional.
- The E-press consumers already in `WorkstationInputSystemGroup` / `TradeInputSystemGroup` act on their own target types; read
  `Vault/Code/Gotchas.md` for the E-press trap (PlayerPickupJob clears it inside Item) before choosing the group. Group placement
  goes through `SystemGroups.cs`.

**W3 Graves, rocks, trash heaps, wrecks (OS-D2, OS-D3, OS-D8).** Prefabs in `Assets/Prefabs/ResourceNodes/` (placeholder cubes and
capsules; copy `ScrapPile.prefab`'s structure):
- `Grave.prefab`: root = headstone (no node, static); child `Mound` = `ResourceNode` Corpse, amount 1. Digging destroys only the
  mound, the headstone stays. One-time, no `HarvestableNodeAuthoring`.
- `Rock.prefab`: `ResourceNode` Ore, amount 6, no regrow.
- `WreckedCart.prefab`: `ResourceNode` ScrapMetal, amount 12.
- The existing `ScrapPile.prefab` is the trash heap; it becomes player-harvestable through W2 with no change.
- **Fix:** `MinionGatherSystem` decides "haul a dead body" by `resourceType == Corpse` (line ~145, `isCorpseJob`), so a minion
  ordered to a grave would look for a body and idle. Decide it by "the target has no `ResourceNode`" instead, and check the order
  side in `MonoBehaviours/Managers/SquadCommandManager.cs` (~line 464–480) does the same.

**W4 Salvage (OS-D2).** When a raider (`RaidAttacker`, `Components/Structures/RaidComponents.cs`) dies, spawn one salvage pile
(`ResourceNode` ScrapMetal, `SALVAGE_SCRAP_PER_RAIDER`) at the body, exactly once per raider (a tag added on drop). The prefab
`SalvagePile.prefab` is referenced by a new singleton authoring `GatheringPrefabsAuthoring { salvagePilePrefab }`; the director
places it in the scene. No singleton = no drop, no error. The rival payoff already pays salvage; leave it.

**W5 The smelter (OS-D9, OS-D11, OS-D12).**
- `Smelter { int oreInHopper; int woodInHopper; float cycleTimer; }` + `SmelterAuthoring` + `Assets/Prefabs/Buildings/Smelter.prefab`
  (placeholder: a 2×2 m box with a chimney capsule). The same entity carries `ResourceNode` ScrapMetal with `remaining` = finished
  scrap waiting (starts 0), `KeepWhenEmptied`, and `PlayerInteractable`.
- `SmelterSystem` (in `BuildingsSystemGroup`): while the hopper holds ≥1 ore and ≥1 wood and output < `SMELTER_OUTPUT_CAP`, run the
  cycle; each `SMELTER_CYCLE_SECONDS` take 1 ore + 1 wood from the hopper and add 1 to the node's `remaining`.
- **Tending (hold E at the smelter):** every `SMELTER_TEND_TICK_SECONDS`, if finished scrap is waiting take 1 to the ledger;
  otherwise, if the hopper is below cap and the ledger holds ≥1 ore and ≥1 wood, move 1 ore + 1 wood from the ledger into the hopper.
  So one verb collects first, then loads. Toasts name what happened ("+1 Scrap", "Loaded ore + wood", "Need ore").
- Minions ordered to the smelter with today's gather order collect its scrap like any scrap node (it is one). Loading the hopper
  by minions is a later phase; do not build it.
- The smelter never touches the ledger by itself.

### 3.2 Fixtures (PlayMode, manual `World`; each must fail with its fix reverted)

Player harvest: nothing before 2 s, +1 at 2 s, stops on release. A grave gives exactly 1 corpse and only the mound is destroyed.
A minion ordered to a grave delivers a corpse (`MinionGatherSystemTests` neighbour). Smelter: converts 1 ore + 1 wood → 1 scrap per
cycle, idles with an empty hopper and at the output cap, is never destroyed when emptied. Tending collects before loading and
respects the hopper cap. A raider drops salvage exactly once.

## 4. Track ows1-build — camp build mode (lead: opus)

The general building system the camp and later the factory editor use (OS-D13, OS-D14). Phase 1 places one kind of building at a
time; the catalog, grid and validation must not care which.

### 4.1 Waves

**W1 Catalog.** Follow the `dots-blob-library` skill: `BuildingDefinitionSO` (id, display name, footprint `int2` in cells, cost
list of `(ResourceType, amount)`, prefab `GameObject`, ghost `GameObject`), `BuildingLibrarySO`, blob structs, `BuildingLibraryAuthoring`
(the director places it in the scene), and the PostBaking system. Prefab entities in a buffer on the library singleton.
Placeholder `CampCrate` definition + prefab (1×1 cube, 1 wood) under `Assets/Data/Buildings/` (or wherever the skill places SO assets).

**W2 Grid + validation (ECS).** `ConstGameData.Building`: `CELL_SIZE_METRES = 1`, `CAMP_ZONE_RADIUS_METRES = 20`,
`MAXIMUM_SLOPE_NORMAL_Y` (reuse the workstation value), overlay window size.
- A world-aligned grid (cell centres on whole-metre lines, so buildings from different camps line up). A pure static helper for
  world↔cell and rotated footprints (EditMode-testable).
- **Camp zone:** cells within `CAMP_ZONE_RADIUS_METRES` of the player's caravan while it is **parked** (`CaravanParked`,
  `Components/Structures/CaravanComponents.cs`; the link is `PlayerWorkstationLink`, set by `CaravanLinkSystem`).
- A cell is blocked when: outside the zone; no ground under it or the slope is too steep; occupied by a `PlacedBuilding`; or
  something stands in it (resource nodes, units, the player, the caravan, workstations). Prefer a physics overlap per cell; the
  placement raycast in `Systems/PlayerSystemGroup/WorkstationInputSystemGroup/WorkstationPlacementSystem.cs` shows how the world is
  queried and how units are told from ground.
- `PlacedBuilding { int definitionIndex; int2 originCell; int rotationQuarterTurns; }` on every placed building (its occupancy).

**W3 Build mode state + input.**
- Entry: on foot, **B** (the existing `DeployWorkstation` action). In `WorkstationPlacementSystem`, where it now logs "Workstation
  already deployed", enter build mode instead **when the linked caravan is parked and the player is inside the camp zone**; with
  no linked workstation the old deploy path stays exactly as is (the CampLoop scene uses it). Refuse with a toast otherwise
  ("Park the caravan to make camp").
- A new `Build` action map in `Assets/Settings/Input/PlayerControls.inputactions`: Point (mouse position), Place (LMB), Rotate (R),
  Cycle (mouse wheel, picks the definition; wraps), Exit (B and Esc). `PlayerInputManager` switches to it while build mode is on
  (follow how it switches maps on `WorkstationMounted`) and writes the cursor's ground point (pattern:
  `SquadCommandManager.cs` ~line 502, `Camera.main.ScreenPointToRay` + physics ray).
- Each frame the preview system writes the hovered origin cell, rotation, per-footprint-cell validity, overall validity, and an
  overlay window of cell states around the cursor (a buffer on the player).
- Place: revalidate, check the definition's cost against the ledger, charge it (`ResourceLedger.QueueAdd` negative), instantiate
  the prefab centred on the footprint with the rotation, add `PlacedBuilding`. Refuse with a toast naming the missing resource.
  Build mode stays open after a placement.

**W4 Presentation (MonoBehaviours).**
- Ghost: generalize `MonoBehaviours/WorkstationGhostPresenter.cs` (or a sibling) to show the selected definition's ghost object at
  the preview, tinted valid/invalid, without breaking the workstation ghost.
- Grid overlay: one procedural mesh of cell quads with vertex colours (free / blocked / footprint-valid / footprint-blocked) and the
  zone edge. Runtime presentation only; the editor style guide does not apply.
- Camera: pull up while in build mode and restore on exit. Read `MonoBehaviours/StrategicZoomState.cs`, `StrategicViewToggle.cs`
  and `StrategicRigRuntime.cs` first and drive the existing zoom rather than adding a camera.
- A small label for the selected building name + cost (UI Toolkit, `ui-uitk` skill) is enough; the Phase 3 building menu is not this.

### 4.2 Fixtures

EditMode: world↔cell round trip, rotated 2×1 footprint cells. PlayMode: a cell under a `PlacedBuilding` or outside the zone is
blocked; placing charges the cost once and adds `PlacedBuilding`; placing with too little wood is refused and charges nothing;
build mode refuses entry while the caravan is not parked.

### 4.3 Out of scope

Saving placed buildings, breaking down for refunds, the building menu, storage caps (all Phase 3). Visual checks are the
director's in Play.

## 5. Rules for both leads

- Compile gate after every wave: `python Tools/devloop/devloop.py gate <assembly>` and `devloop.py lint`, then `worktree.py gate`.
- New systems in `SystemGroups.cs` order with `[UpdateInGroup]`; no per-system scene gating (group-level).
- When the track is done, append a dated line to `Specs/OpenWorldSlice_System.md` §6 build log and report: commits, gate verdicts,
  what is unverified, and what the director must wire in the scene (every new authoring/presenter and where).

## 6. Director after both tracks are ready

Review and merge are on the owner's word only. Then: add the `Smelter` definition; build `Assets/Scenes/OpenWorldSlice.unity` +
subscene (caravan start, ~8 trees, graveyard of 8 graves, ~5 rocks, 3 trash heaps, a wrecked cart, bandit camp, rival station,
`BuildingLibraryAuthoring`, `GatheringPrefabsAuthoring`, ghost and overlay presenters), commit it, and set it up in Play.
