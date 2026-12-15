---
title: Open-world slice Phase 2b — orders that work (gather), squad colour on rings and cursor (run spec)
created: 2026-12-15
area: run
status: "Ready to run 2026-12-15. Two tracks in parallel: ows2b-orders and ows2b-colors."
---

# Open-world slice Phase 2b (run spec)

**Owner decision during the run (OS-D26): raised minions have no utility brain at all; see the spec.**

Owner, after playing Phase 2: "resource harvesting doesn't work right now if I click on a resource and try to direct
the zombies to it. When I circle zombies, the circle underneath them is blue when it should match the colour of the
group they belong to. I also want the cursor itself to change colours depending on the group. The cursor changing
colours will be the main input to the player of which one it is. Potentially it should change shape for colour-blind
players, but for now just colour." Design: `Specs/OpenWorldSlice_System.md` OS-D25. Rules as in
`OpenWorldSlice_P1b_Run.md` §1 and §4.

## 1. The seam

| Shared file | ows2b-orders | ows2b-colors |
|---|---|---|
| Spawn init, tier, gather, standing-order systems; `SquadCommandManager`, `UnitSelectionManager`; `Grave.prefab` | owns | never |
| `SelectedVisualSystem`, `Selected`/`SelectionColor`, cursor UI (`UnitSelectionCursorUI`, `VirtualCursorPanel`), `SquadHudUI` | never | owns |
| `ConstGameData.cs` | `Minions`/`Gathering` only | new `Squads` class (palette) after `Seat` |

## 2a. Track ows2b-orders — gathering by right-click (lead: opus)

**What the director found in Play (2026-12-15, `OpenWorldSlice`), so you do not rediscover it:**
- Zombies raised at the caravan get a `MinionGatherOrder` (phase `ToNode`), but **never move**: `MinionGatherJob`
  (`MinionGatherSystem.cs` line ~105) and `MinionStandingOrderSystem` require `[WithDisabled(typeof(UtilityBrain))]`,
  and these zombies have **`UtilityBrain` enabled**. Move orders still work because `MinionActionSelectionSystem` has no
  `UtilityBrain` filter. So gather **and standing orders (follow/hold)** are dead for raised units.
- The raised zombies still carry **`SpawnAsPlayerMinion`**: `PlayerMinionSpawnInitSystem` (which disables
  `UtilityBrain` and removes the tag) never processed them. Running that system by hand
  (`SystemHandle.Update`) with `NewlySpawned` enabled **does** process them, so its query is fine.
- Re-enabling `NewlySpawned` on such a zombie between frames: one frame later `NewlySpawned` is off again, yet neither
  `SpawnStateInitSystem` (it would reset `Minion` to off; `Minion` stayed on) nor `PlayerMinionSpawnInitSystem` touched it.
  The group order is correct (`SpawnStateInit → PopulationSpawnReset → PlayerMinionSpawnInit → … → SpawnInitCleanup`,
  all run every frame). Grep finds no other writer of `NewlySpawned`. **Find out where the bit goes**, then fix the
  root cause so a raised unit ends its spawn with the same brain bits a revived minion gets.
- Also check `SimulationTierAssignmentSystem` `CrowdReleaseJob` (~line 182): it hands `UtilityBrain` back to any
  `CutsceneActor`, and `CaravanExitWalkSystem` marks walking units as cutscene actors. A player minion must never get
  its brain handed back there.
- **Graves cannot be right-clicked:** the `Grave.prefab` root holds `ResourceNodeAuthoring` but no collider; the
  `BoxCollider` is on the `Mound` child (layer 0, not the units layer 6), and physics bakes a static child collider
  as its own unparented entity. Put the collider on the **root** (layer 6, same size and centre in root space) so a
  right-click hits the node itself. Check every other node prefab (Rock, WreckedCart, SalvagePile, trees, scrap piles)
  hits on the units layer as its own node entity.

**Work:**
1. Root-cause fix above (spawn brain bits), plus the cutscene hand-back guard.
2. Grave collider on the root.
3. Right-click on a tree, rock, grave or scrap with zombies selected starts a gather that walks, harvests and delivers to
   the caravan; Follow/Hold standing orders work for raised units.
4. When a right-click gather is refused (no workstation, locked loot, node empty), post a `CommandFeedback` toast,
   not just a `Debug.Log` (UnitSelectionManager ~line 432).

Fixtures (PlayMode, manual World): a unit spawned through `WorkstationSummonSpawnSystem` (walk-out path and direct
path) ends with `UtilityBrain` disabled, `PlayerUnitBrain` enabled and no `SpawnAsPlayerMinion`; a raised unit given
`StartGather` moves to the node and delivers; the tier system does not re-enable a minion's brain after a walk-out.
Report the root cause in one paragraph.

## 2b. Track ows2b-colors — squad colour on rings and cursor (lead: opus)

1. **One palette.** Move the squad colours out of `SquadHudUI` (`SquadColors`, line ~13: red, blue, green, yellow) into
   `ConstGameData.Squads` (Burst-readable `float4`s plus a neutral colour), and have `SquadHudUI` read them.
2. **Rings by squad.** `SelectedVisualSystem` colours each ring from the unit's `SquadMember.squadIndex` (neutral when
   0 / no squad), not from `Selected.commandType` (`CommandTypeToColor`, line ~168). Keep it Burst; the ring colour
   updates when a unit is reassigned (Ctrl+N).
3. **Cursor by active squad.** The game cursor (`UnitSelectionCursorUI`; also the virtual cursor if it draws its own)
   is tinted the **active squad's** colour, in every gameplay mode where squads can be ordered (on foot and seated).
   Find where the active squad lives (`SquadCommandManager`, `PlayerMinionGroupsData`) and read it; switching squad
   changes the tint the same frame. Keep the cursor readable on light and dark ground (an outline or dark edge).
4. **Drag-select circle:** if the Rive selection box (`UnitSelectionBoxUI`, `selectionbox.riv`) exposes a colour input,
   tint it with the active squad colour too; if it does not, say so in the report (no `.riv` edits).
5. Leave room for a per-squad cursor **shape** later (a sprite per squad in data), but ship colour only.

Fixtures: palette lookup by squad index (0 → neutral, 1–4, out of range). Rings and cursor are judged by captures.

## 3. Director play check

In `OpenWorldSlice`: raise three zombies, select them, right-click a tree: they walk, chop and carry wood to the
caravan (Wood rises). Same on a grave and a rock. Follow and Hold work. Rings under squad 1 are red; Ctrl+2 turns them
blue; the cursor is red with squad 1 active and blue after pressing 2. Captures in `Vault/Captures/OWS2b/`.

## Director play check (2026-12-15, main c2d94b29)

- Tests: PlayMode 62/62 (adds SpawnBrainBitsTests, PlayerMinionBrainRuleTests), EditMode 60/60 (adds SquadPaletteTests).
  The two self-defence fixtures ran nothing until they created `GameSceneTag` (the system requires it); fixed, both now pass for real.
- Raised zombies: `UtilityBrain` off, no `SpawnAsPlayerMinion` left, squad 1; no `PopulationSpawnResetJob` exception.
- Right-click (the real `UnitSelectionManager.DispatchCommand` raycast, cursor set via `CursorScreenPosition`):
  tree, grave and ore rock all start a gather. A tree was cut 10 to 0 and every log reached the caravan ledger
  (the furnace burns it to electricity at 2 per wood, so the Wood count alone looks flat); the zombies then moved on to the next tree.
  Ore and Bodies were delivered too.
- Follow: both zombies came to the player.
- Rings: they were still blue in Play. `SelectionColor` pointed at `_SelectionColor`, which the URP/Lit ring material lacks;
  now `_BaseColor`. Squad 1 red, squad 2 blue (`Vault/Captures/OWS2b/02_rings_red_and_blue.png`).
- Cursor: the `CanvasRenderer` colour is red with squad 1 and blue a frame after switching to squad 2 (`03_cursor_blue_squad2.png`).
  The note draws small; the owner may want it bigger.
- Not played: hold, self-defence in a real fight, the refusal toasts.
