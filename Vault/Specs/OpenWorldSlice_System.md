---
title: Open-world slice — post up, raise a warband, burn the rival
status: "✅ Phase 1 ready 2026-12-15 (OS-D1 to OS-D14 decided by the owner); running as two tracks, see `OpenWorldSlice_P1_Run.md`. Phases 2-4 still have open questions in §4."
created: 2026-12-15
area: design
---

## Goal

A 15–20 minute stretch of the open-world caravan game that plays start to finish with a goal: you post up the
caravan, gather, raise a **warband of 20–50 dead**, survive raids, and win by **destroying the rival engineer's
station**. Owner decisions 2026-12-15: open world is the near-term target (the Academy demo in `Demo/Phases.md` is
parked), the climax is the rival station, the army size is a warband, and this spec is drafted while the owner plays.

This is mostly **wiring and tuning of systems that already exist**, not new systems. The camp loop (Phases 0–7),
caravans, weather, lightning rod and player combat are built; nothing ties them to a goal, and the numbers were
never tuned against each other because the loop has never been played end to end.

## Skills Needed

`dots-system-scaffold` (objective systems), `dots-task-creator` (if this splits into run specs).

## 1. What exists (inventory 2026-12-15, defaults as baked)

| Piece | State | Numbers that matter |
|---|---|---|
| Start | Built | Wood 10, scrap 5, corpses 2, electricity 5, rounds 3; 2 squads (max 4, no unlock path) |
| Raising | Built | Zombie 1 corpse + 1 scrap + 1 elec, 4 s; Runner 1/1/2, 3 s; Brute 1/3/2, 8 s. Round = 1 scrap + 1 elec. Field revive = 1 round, humans only |
| Economy | Built | Furnace 1 wood → 2 elec / 5 s. Tree 10 wood (regrows in 3 game days). Scrap pile 8, bandit crate 10, strongbox 5 currency. Bodies only by hauling corpses (1.5 s) |
| Army cap | None | No population cap; rally formation has 24 slots |
| Raids | Built, flat | 4 bandits every 240 s (first at 180 s), 40 m out, a different side each time, **never escalates** |
| Rival | Built, weak | 200 HP; budget 3, +0.05/s, cap 12; 3 Rotters per wave, first at 120 s then every 150 s. Payoff: scrap = budget (≤ 12) + 2 corpses, ruin placeholder. Engineer flees or fights |
| Win | **Missing** | No victory, no objective tracker. Destroying the rival is not a win |
| Lose | Placeholder | Player at 0 hearts → game over after 1.5 s; caravan at 0 HP only breaks (blocks summoning, repairable). Game-over UI is a dark overlay + Restart |
| Guidance | **Missing** | No tutorial or hints. `CommandFeedbackToastUI` (2 s, 3 lines) could carry short prompts |
| Scene | Local only | `Sandbox/TerrainWorld.unity` (gitignored) holds caravan, bandit camp, raids, rival + engineer. `_BigWorld` has camp and raids, no rival |

## 2. Owner direction from the first play (2026-12-15)

Playing the loop, the owner found the glaring gap is **resources**: alone, the player cannot get wood, bodies or scrap
from the world, so the army cannot scale. Then the **summon UI** (one bar, many unit types), then **buildings** to grow
an army big enough to take on the rival's. Decided (owner, 2026-12-15):

- **OS-D1 Gathering: player and minions.** The player chops trees, digs up graves and mines rocks on foot; minions
  can be ordered to the same nodes and automate it. The player bootstraps alone, then hands chores to the warband.
- **OS-D2 Scrap from three sources:** mining rocks gives **ore**, which a **smelter** building turns into scrap by
  burning wood; **trash heaps** you pick through directly (early scrap before a smelter); **salvage** from wrecks
  and fights (wrecked caravans, raider gear, the rival's payoff).
- **OS-D3 Bodies from graves.** Gravestones in the world can be dug up for corpses (plus hauling the fallen, as now).
- **OS-D4 Buildings stay where built.** A camp's buildings remain when the caravan drives off. Any building can be
  **broken down for resources, less than it cost**. Left behind, they may eventually be broken down
  (by decay or raiders; see OS-Q4).
- **OS-D5 Buildings planned:** smelter (ore + wood → scrap), **batteries** (electricity storage), storage for wood
  and other stock (the caravan only holds so much; storage extends it locally), and later defence towers.
- **OS-D6 Unit bar.** A horizontal bar along the bottom of the screen listing every unit type you can raise,
  scrollable like Breath of the Wild's item bar, showing what is queued. It **only appears when mounted at a
  workstation**. **Hold Space to open, scroll (mouse wheel) to cycle**, release or click to raise the highlighted unit
  (owner 2026-12-15; Tab stays SwitchControls). While the bar is open the wheel cycles the bar instead of zooming.
  Reopening it lands on the **last position** used. It replaces the workstation menu's summon buttons and is
  built to grow as more unit types arrive.

- **OS-D7 Harvest pace (owner 2026-12-15):** the player holds about 2 s per action for 1 resource, straight to the
  ledger with no carrying; minions as today (3 s plus walking back). The player is quicker per trip but is one body.
- **OS-D8 Graves are one-time:** each grave gives 1 corpse once; graveyards of 6–12 graves are rich spots worth
  posting up near, which pushes the caravan to move on.
- **OS-D9 Smelter rate:** 1 ore + 1 wood → 1 scrap (cycle time a `ConstGameData` placeholder, about 6 s).
- **OS-D10 Slice scene:** a new, small, hand-placed scene **committed to git** (caravan start, trees, a graveyard,
  rocks, trash heaps, bandit camp, rival station). The local `TerrainWorld` and `_BigWorld` stay as they are.
- **OS-D11 Smelter feeding (owner 2026-12-15, Cult of the Lamb feel):** the smelter has its own hopper. Hold E at it to load
  1 ore + 1 wood at a time from your stock (cap about 10 each); it smelts from the hopper on its own. This replaces "draws from
  the ledger" in OS-D9. Later, minions carry resources into hoppers and the camp becomes a small factory.
- **OS-D12 Smelter output piles up at the smelter:** finished scrap waits on the smelter. Hold E collects it (collect first, then
  load), and minions sent with the ordinary gather order collect it too. This is the first carry chain.
- **OS-D13 Build area = your camp:** parking the caravan *makes camp*; a world-aligned grid of about 20 m around the parked
  caravan is where you build, and the camp grows from there. Cells are blocked by nodes, units, steep slopes and other buildings.
- **OS-D14 Build mode:** on foot, B enters a build mode: the camera pulls up, a grid shows on the ground, the ghost follows the
  mouse snapped to 1 m cells and tinted per cell, R rotates 90°, click places, B or Esc leaves. It is built as the general
  building system (data-driven catalog) that factory customization will use later. Smelter cost 10 wood + 3 scrap.

## 3. Build phases (proposed order; owner may reorder)

**Phase 1. Resources in the world.**
- Player harvesting on foot: interact (hold) at a tree, grave, rock or trash heap; a short action, then the
  resource goes to the ledger. Same node data the minions already use (`ResourceNodeAuthoring`), so minion
  gather orders work on every new node type too.
- New resource `Ore` (append to `ResourceType`); rock nodes give ore; grave nodes give corpses; trash heaps give
  scrap (the existing `ScrapPile`, made player-harvestable). Salvage drops on wrecks and on killed raiders.
- The **smelter** as the first placeable building (ore + wood → scrap over time, fed through its hopper, OS-D11/12), placed
  through the new camp **build mode** (OS-D13/14), which grows out of the workstation placement ghost. Without it, ore just piles up.
- Placeholder art: cubes and capsules are fine; real models are owner art.
- The committed slice scene (OS-D10) is made here, so the new nodes have a home. Leads build prefabs and code;
  the director places them in the scene (leads never edit `.unity` files).

**Phase 2. Unit bar (OS-D6).** Bottom bar, hold Space + wheel, remembered position, queue shown, the three existing
zombie types (Zombie, Runner, Brute) with their costs; greyed out when unaffordable, the missing resource named.

**Phase 3. Buildings that scale the camp.** Batteries, wood store, scrap/ore store raising the ledger caps
(OS-Q2); break-down for a partial refund; what happens to buildings left behind (OS-Q4); a building menu to choose
what to place.

**Phase 4. Goal and pressure.** Objective line + victory screen when the rival station falls (S-Q1); raids that
grow per wave; the rival station with real HP and a garrison sized so ~20 dead can take it and ~8 cannot.

**Phase 5. Feel pass** from the next playtest, plus one performance capture of the final assault (packed melee is
the expensive case in ledger entry 31).

## 4. Open decisions

- **OS-Q2 Storage model:** do storage buildings raise the caps globally (anywhere you are), or only while you're
  posted up near them? Recommendation: caps count every storage building you own, wherever it is; stock is one
  ledger (simple, no logistics).
- **OS-Q4 Buildings left behind:** decay slowly over game days, get targeted by raids, or both?
  Recommendation: raids can target them; no passive decay in the slice.
- **OS-Q5 Space while mounted:** in the `ControlUnits` map Space is `CycleGroupUp` (cycle squads). Number keys 1–4
  already pick squads, so the proposal is to move `CycleGroupUp` to another key (or drop it). Owner to confirm.
- **S-Q1 Objective display:** persistent one-line objective + short hint toasts (recommended).
- **S-Q4 After victory:** end screen and restart, or keep playing in the same world.
- **S-Q5 Squads:** unlock squads 3 and 4 as the warband grows, or start with all four.

## 5. Owner playtest notes (2026-12-15)

- Alone, there is not enough way to gather; the player needs to chop, dig and mine personally.
- Spawning worked; the summon UI should become the unit bar (OS-D6) because the arsenal of unit types will grow.
- To take on the rival's army, the camp must scale: buildings for processing and storage, as in normal RTS games.

## 6. Build log

- 2026-12-15: Phase 1 cut into two parallel tracks in `Specs/OpenWorldSlice_P1_Run.md` (ows1-res: resources + smelter;
  ows1-build: camp build mode). OS-D11 to OS-D14 added from the owner's answers.
- 2026-12-15: ows1-res ready (branch spec/ows1-res): Ore; hold-E harvesting (PlayerHarvestSystem, new GatherInputSystemGroup); Rock,
  WreckedCart, Grave (headstone + mound), SalvagePile prefabs; raider salvage drops (GatheringPrefabsAuthoring); Smelter.prefab +
  SmelterSystem with hopper tending; graves gatherable by minions. EditMode gate pass; PlayMode fixtures written, not yet run
  (broker refuses PlayMode). Director wires GatheringPrefabsAuthoring and the Smelter catalog entry.
- 2026-12-15: ows1-build ready on `spec/ows1-build`: data-driven building catalog (`BuildingLibrarySO` -> blob + prefab buffer, placeholder `CampCrate` 1x1 / 1 wood), world-aligned 1 m camp grid with zone/occupancy/slope/obstruction validation, B-in-camp build mode (Build action map, preview, place + charge, R/wheel/B/Esc), ghost, grid overlay and HUD/zoom presenters. PlayMode fixtures written but not gated (broker has no PlayMode support yet); scene wiring left to the director.
- 2026-12-15: both tracks merged to main on the owner's word (ows1-res then ows1-build, Systems.md and this log rebased by
  hand; trunk e97a19f2). Director fixes: Burst BC1063 in `BuildPreviewSystem.TryGetGroundPoint` (the offline gate cannot see
  Burst); `Grave.prefab` restructured so the root carries the Corpse node (a child node baked with a `Parent` and a local
  position) and the headstone is its own `GraveHeadstone.prefab` that stays after digging. `Smelter` definition added
  (2x2, 10 wood + 3 scrap, `Smelter_Ghost.prefab`), first in `_BuildingLibrary`. Slice scene `Assets/Scenes/OpenWorldSlice.unity`
  + `SubScenes/OpenWorldSlice_Sub.unity`: built from TerrainWorld's managers with the generated terrain, trade-route caravans,
  cutscene stages and ground decals removed; flat 180 m ground on layer 3, nav grid 180x180 with external cost regions off;
  8 trees, a graveyard of 8 graves, 5 ore rocks, 3 trash heaps, a wrecked cart, the bandit camp and the rival station.
  Baked check in Play: 27 nodes at world positions, Ore ledger row present, caravan linked and parked.
