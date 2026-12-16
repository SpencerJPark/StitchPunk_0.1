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
  (by distance and time, raided or robbed; see OS-D16).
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

**Phase 1b. Make Phase 1 readable, plus the seat controls** (owner 2026-12-15, after the first slice play found
harvesting and build mode invisible). An E prompt and progress on nodes, nodes visibly emptying, the smelter showing its
hopper and output, a real build camera; OS-D17 seat controls, OS-D20 squad unlocks, OS-D22 number keys. Run spec:
`OpenWorldSlice_P1b_Run.md`.

**Phase 2. Raise bar (OS-D23) and faster caravan exits (OS-D24).** The lever-booth bar on hold Space at the seat,
the three existing zombie types (Zombie, Runner, Brute) with their costs, empty booths for what is not unlocked; instant
raises; quicker walk-outs for the player and units. Run spec: `OpenWorldSlice_P2_Run.md`. Order markers (OS-D18) follow.

**Phase 2b. Orders that work, and squad colour (OS-D25).** Fix gathering by right-click (zombies take the order but
never move), make graves clickable, colour rings and cursor by squad. Run spec: `OpenWorldSlice_P2b_Run.md`.

**Phase 3. Buildings that scale the camp.** Batteries, wood store, scrap/ore store raising the caps while you are at that camp
(OS-D15); break-down for a partial refund; what happens to buildings left behind (OS-D16); a building menu to choose
what to place.

**Phase 4. Goal and pressure.** In-world threat arrows and order markers (OS-D18); the rival station falls and drops loot (OS-D19); raids that
grow per wave; the rival station with real HP and a garrison sized so ~20 dead can take it and ~8 cannot.

**Phase 5. Feel pass** from the next playtest, plus one performance capture of the final assault (packed melee is
the expensive case in ledger entry 31).

## 4. Decisions from the owner's answers (2026-12-15, second round)

The former open questions OS-Q2, OS-Q4, OS-Q5, S-Q1, S-Q4 and S-Q5 are answered below.

- **OS-D15 Storage is local (was OS-Q2).** A storage building raises your caps and lets you spend what it holds
  **only while you are at that camp**, inside the camp radius. That radius is also the build radius (OS-D13), so
  "at camp" means one thing. Each camp's storage keeps its own stock. You can drive off, come back later, and take
  it out or spend it. Storage is for exactly that and nothing else: no global ledger across camps.
- **OS-D16 Buildings left behind (was OS-Q4).** Once you are far enough away, buildings you leave are cleared out
  over time: after about a couple of game days, or sooner the farther away you are. Each gets an in-world reason
  you find when you come back: raided, robbed, burnt. Non-storage buildings are always raided or destroyed.
  Storage buildings may last longer, so a stash of resources left around the world can be worth coming back for.
- **OS-D17 Seat controls (was OS-Q5; owner 2026-12-15).** While mounted: **hold Space** pops up the unit bar (wheel
  cycles it), **Tab** cycles squads (as on foot), **E** leaves the seat (E gets you on and off). New units join
  no squad (OS-D34), and B opens build mode from the seat too. This supersedes OS-D6's "Tab stays SwitchControls". The full
  scheme is in `Design/Controls_OpenWorld_Proposal.md`.
- **OS-D18 Show orders in the world, not as a quest line (was S-Q1).** A right-click order leaves a marker where you
  clicked, plus an icon for the action the units will do there (move, attack, gather, carry, hold). The marker
  stays until they arrive. Threats and goals use in-world arrows rather than an objective text line. Owner open to
  more ideas; see the proposal doc.
- **OS-D19 Victory is small (was S-Q4).** The world is open, and at any moment it can turn into an RTS fight where
  you pool what is around you to defend yourself. Beating the rival or a bandit force has no end screen. You get its
  loot (salvage, maybe something valuable), and whatever it was doing stops. Example: bandits blocking a route that
  was costing you trade. Phase 4's "victory screen" becomes "the station falls, drops loot, and the pressure it
  caused ends."
- **OS-D20 Squads unlock (was S-Q5).** You start with 1 squad, then unlock a 2nd **through gameplay (owner 2026-12-15: no tuning threshold; the trigger events come later)**. Squads 3 and 4 come only from later
  upgrades. `SquadRules` already takes an `unlockedSquadCount`.
- **OS-D21 Building art: quads, one draw call (owner design rule).** Every placeable building is mostly quads (cards
  and boards), so that **all buildings can draw in a single draw call**. Building parts live in a **texture array
  of atlases**, and each building mesh has the **same vertex count**: one shared template mesh. Per building, the
  data says which array slice and which atlas rects each quad shows and where each quad sits; quads a building does
  not use collapse to zero area. Placeholder art follows the same rule now, so real art is a data swap later.
  Technical design: `Specs/ArrayShapes_System.md` (Cards shape sets; AS6 puts every camp building in one draw).
- **OS-D22 Number keys flipped (owner 2026-12-15; controls proposal §5 item 4).** N switches to squad N, Ctrl+N assigns
  the selection to squad N, as in every RTS and `Design/Controls_Guide.md`.
- **OS-D23 Raise bar = Corpse Craft lever booths (owner 2026-12-15; supersedes OS-D6's look and its queue).**
  Reference: `Assets/_Vault/Tasks/References/350px-Game-Corpse_Craft-instructions.png`, top right panel.
  - **Where and when:** only while mounted at a workstation (the caravan seat). **Space held** raises the bar from the
    bottom edge of the screen; **releasing Space lowers it**. It slides, never pops.
  - **The row:** one **booth** per unit type, side by side along the bottom. Each booth shows the unit standing in it,
    its cost as resource bars or icons, and a **lever** on top. More booths than fit: the row **scrolls** (wheel while
    open, plus arrow ends you can click). A slot with no unit yet is an **empty booth** (dim, no lever), so the row
    reads as "more to find". The row always shows at least a screen's width of booths.
  - **Raising:** click a booth: the **lever pulls** and the unit **leaves the caravan straight away**. No build timer and
    no queue: the cost is paid on the click. Shift+click raises 5 if affordable. The new unit joins no squad
    (OS-D34).
  - **Can't afford:** booth greyed, lever locked, the missing resource named under it ("Need 2 scrap").
  - It **replaces the workstation menu's summon buttons**. The look starts in UI Toolkit with placeholder art; the lever
    and booths may move to Rive later, without changing the data.
- **OS-D24 Faster caravan exits (owner 2026-12-15).** Leaving the caravan must feel snappy, for the player and units:
  - **Player:** on the ground within about 0.6 s of pressing E (today a 1.2 s walk + 0.45 s hop).
  - **Units:** on the ground within about 0.8 s of the lever pull. Units raised in a row leave **back to back** (one
    every ~0.3 s), not one whole exit sequence at a time. The smoke-burst style keeps its look but stops blocking the next
    unit.
- **OS-D25 Squad colour everywhere (owner 2026-12-15).** Each squad has one colour (today's HUD palette: 1 red,
  2 blue, 3 green, 4 yellow), used the same way everywhere so you always know which group is which:
  - **The ring under a selected unit** is its **squad's** colour (today it is the colour of its last order, so
    "Interact" showed blue). A unit in no squad gets a neutral ring.
  - **The cursor** is tinted the **active squad's** colour; it is the player's main cue for which squad an order
    will go to. Switching squad (number keys, Tab) changes it at once.
  - One palette, defined once and read by the HUD, the rings and the cursor.
  - **Later:** a different cursor **shape** per squad too, for colour-blind players. Colour only for now.
- **OS-D26 Raised minions have no utility brain (owner 2026-12-15).** A player-raised minion does what it is told and
  runs fixed sequences ("this happens, then this happens"), with simple reactions such as self-defence; it never makes
  utility-scored decisions. Every path that makes a player minion leaves `UtilityBrain` off for good, and minion order
  systems key off being a player minion, so an order cannot silently die on a stray brain bit (Phase 2b gather bug).
  Minion behaviour is only **"this happens → respond, unless an order says otherwise"**. The main case: a zombie that is
  attacked fights back, unless it has other orders.
- **OS-D27 The furnace burns slower, and the player controls it (owner 2026-12-15).** The caravan furnace has an ON/OFF
  switch and a separate burn rate: Low / Medium / High = 1 wood per 20 / 10 / 5 s, each 2 electricity. It starts ON at Low
  (a quarter of the old 5 s burn), so gathered wood visibly piles up. Turning it off keeps the chosen rate. Both are
  buttons in the station menu at the seat; the per-rate seconds are tuning on `WorkstationAuthoring`.
- **OS-D28 Command highlights use the active squad's colour (owner 2026-12-15).** The quick-command wheel's hovered wedge and the
  on-foot command ring take the active squad's colour, like the cursor and the drag circle (OS-D25), instead of a fixed teal/cyan.
- **OS-D29 The cursor is the original note art, whitened (owner 2026-12-15).** The tintable cursor keeps the exact shape and
  shading of `FollowNote1.png`, converted to white/grey so the squad tint reads true; the Phase 2b redraw changed the shape.
- **OS-D30 Trees topple, then break into logs that zombies carry (owner 2026-12-15).** Chopping no longer shrinks a tree.
  When a tree is chopped through, its top topples over and the stump stays; the fallen top then breaks into 2-3 logs (flat 2D
  cards on the ground). Zombies (and the player) pick up a log and carry it to the caravan; each log is a share of the tree's wood.
- **OS-D31 (replaced by OS-D33 the same day) Gatherers feed the smelter directly; full output gets hauled away (owner 2026-12-15).** When a built smelter has
  hopper room, zombies gathering **ore** deliver it straight into the hopper instead of the caravan; **wood** gatherers top up
  the smelter's wood hopper first too, since it cannot smelt without wood (director default). A full hopper falls back to the
  caravan. When the smelter's scrap pile runs up (past a threshold below its cap), the next zombie that delivers to the smelter
  takes a load of scrap away, then goes back to its gather loop: to **storage if a storage building exists** (Phase 3, OS-Q6),
  otherwise to the caravan. Fixed sequences only (OS-D26). The player's hold-E loading stays as it is.
- **OS-D33 Gatherers deliver to storage; one assigned zombie runs the smelter (owner 2026-12-15, replaces OS-D31).** Owner: "Have
  them bring it to storage and then ... you can assign a zombie to the smelter ... He will drop it off in storage after and keep
  the fires going if there are things to smelt." Ore and wood gatherers always go to storage (the caravan until OS-Q6 storage
  exists). Right-clicking a smelter assigns the nearest selected zombie; one worker per smelter, a new one replaces the old. The
  worker fetches ore plus only the wood that ore needs, feeds the hopper, carries scrap back on the same trips, and waits by the
  smelter when there is nothing to smelt. Any other order takes it off the job and its load goes back. Player hold-E stays.
- **OS-D39 Order marks, threat arrow, raids with an end (director 2026-12-15; OS-D18 and OS-D19 as built).** A right-click order leaves a
  ring in the squad's colour and a word (Move, Hold, Gather, Load, Attack) until the units arrive or get another order. While raiders are
  near but none is on screen, a red arrow at the screen edge points to the closest with its distance. Raids gain one raider every second
  raid, up to 12, and stop for good once every rival station in the scene has fallen. The fallen station drops its unspent scrap plus 24 from
  the wreck as piles around it, to be carried off; its two bodies still go straight to the store. Piles left lying are not saved. Words stand in for icons until there is art.
- **OS-D38 Batteries, and taking buildings down (director 2026-12-15, the owner left the choices to us overnight; change freely).**
  - **Battery:** the electricity store (1 x 1, 8 scrap, holds 100). The furnace fills the caravan first, then the batteries at its camp;
    with both full the fire waits instead of burning wood for nothing. Like any store it pays for what you spend at camp first, so the
    caravan stays charged, and it can be loaded by hand or by a zombie. Placeholder block until its art is on the building shape set.
  - **Taking down:** in build mode, point at a building and hold X (0.7 s). Half its cost comes back plus everything inside it, to the
    other stores at camp first and then the caravan. Refused while there is no room for all of it: nothing is thrown away (OS-D37).
  - **OS-D16 as built:** nothing happens within 80 m of you or the caravan. Beyond that a building lasts about 2 game days, down to
    0.75 at 600 m, and leaves a charred ruin with a label (raided or burnt) for 4 days. A store is robbed of 40% of its stock first,
    twice, then goes. All numbers are in `ConstGameData.LeftBehind` and `.Building`. Zombies left at a camp do not protect it yet.
- **OS-D37 The caravan has limited space; you choose what comes along (owner 2026-12-15, closes OS-Q6).** Owner: "I can assign a
  zombie or the player can do it themselves. The idea is caravans will have limited storage and deciding what to take and leave is a
  part of balancing gameplay."
  - Wood, scrap, ore and bodies share one limit (`CaravanAuthoring.sharedCargoLimit`, 30: owner 2026-12-16, "30 for now"). One shared limit rather
    than one per resource is the director's reading: separate limits would never make you pick. A body takes 3 spaces, the others 1
    (owner 2026-12-16; `ConstGameData.Gathering.CARAVAN_SPACE_PER_BODY`). Electricity, rounds, bandages, food and currency take no space.
  - Right-click a store with zombies selected: they load the caravan from it until it is empty or the caravan is full. A zombie already
    bringing in that resource is first told to deliver there (OS-D35); right-click again to make it load.
  - Hold E at a store to load the caravan, Shift+E to put goods away.
  - Full caravan: gatherers wait beside it with their load, the player's own gathering goes to a store at camp or is refused, trade is
    refused, and stolen cargo that does not fit stays in the wagon. One-off rewards may overfill it. Nothing is thrown away.
- **OS-D36 Build bar: pick buildings the way you pick units (owner 2026-12-15).** Owner: "you hold spacebar and it brings up the
  buildings, but it should look like a different mode"; "instead of the cursor being a music note, we'll have it be a pencil".
  In build mode, holding Space raises a blueprint-blue bar of building cards (plan, cost, what is missing); clicking one puts it
  on the cursor. The pointer is an untinted pencil whose tip is the hot spot.
  **Experiment:** moving the cursor into the lower half of the screen raises the bar too
  (`ConstGameData.BuildBar.RAISE_ZONE_SCREEN_HEIGHT01`). A pick lowers it so the lower half can be built on; moving
  the cursor back down to where the bar sits (or up past the middle and down again) brings it back.
- **OS-D35 Every resource has its own store, and an assigned zombie fetches what its station needs (owner 2026-12-15, answers
  most of OS-Q6).** Owner: "if it's assigned to a station, it will just pull the resources that it needs ... if there isn't ore,
  it's not going to be trying to keep the fires going"; "storage will be unique for each resource and it will have different
  needs to be met, both to make it and maybe to maintain it". First three: **Wood Store, Ore Store, Scrap Store** (60 each, 2 x 2).
  Later: electricity (batteries), plants, bodies (maybe a cooler that burns electricity); upkeep is not designed yet.
  Gatherers deliver to the nearest store of that kind with room, else the caravan; right-clicking a store picks it for the
  selected gatherers. Anything the player pays for at camp comes out of the stores first, so the caravan keeps what it carries.
  Driving off leaves the stock behind (OS-D15). New stations use `CampStorage` the way the smelter worker does.
- **OS-D34 Zombies start without a squad; squads are built by hand (owner 2026-12-15).** Replaces "new units join the active
  squad" (OS-D17, OS-D24) and the order point new recruits walked to. Squads are for quick commands: a zombie in none never
  hears the squad wheel. On foot, pointing at one within 4 m makes the wheel command only that zombie ("This zombie", neutral
  colour), and **Q+1-4** puts it in a squad; **Q+0** takes the squad member pointed at out of its squad. From the seat,
  **Ctrl+1-4** assigns the selection, **Ctrl+0** takes it out, so 1 then Ctrl+0 breaks up squad 1. Leaving a squad does not
  cancel an order. Gamepad buttons for leaving a squad are not chosen yet.
- **OS-D32 Build mode shows a ground-hugging grid and highlights only the footprint (owner 2026-12-15).** The camp zone is a
  square grid of 1 m cells around the caravan instead of a circle. The grid draws as faint lines draped over the ground (each
  cell corner follows the terrain height, so small rises bend the grid rather than step it). Only the cells the building
  will occupy are highlighted: valid or blocked. The 15x15 window of tinted free/blocked cells goes. Too-steep cells (the
  existing slope limit) make the footprint blocked; most camp ground is near flat.
- **OS-Q6 Where gathered resources go, and how they move (answered by OS-D35 and OS-D37; owner
  2026-12-15).**
  Gatherers deliver to the caravan today. Once a storage area is built it should probably take priority, the player may
  pick the destination, and loading between storage and the caravan needs a system ("how things transfer from one to
  the other"). Ties to OS-D15 (local storage per camp) and the factory direction in OS-D1.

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
- 2026-12-15: ows1b-read ready on `spec/ows1b-read`: interact prompt + harvest progress + yield pops (`InteractPromptPresenter`), smelter
  status panel (`SmelterStatusPresenter`), nodes step down as they empty (part-less nodes by root scale; Tree/Grave by visual parts;
  dug graves keep an open hole, unkeyed trees keep a stump, emptied nodes stop being targetable), build camera = strategic rig held at
  `Building.BUILD_CAMERA_MIX01` 0.3, build HUD names the shortfall, overlay alpha floors. Workstation menu hidden on foot (was a
  UXML-default bug); dialogue/narrative 5 s timeouts are warnings. Offline `gate game` pass; broker EditMode gate refused (stage Unity compiling).
- 2026-12-15 ows1b-seat (P1b §3b): ControlUnits map Tab = next squad, E = leave seat (ignored until released once after mounting, `PlayerSeatRules`), B = build mode from the seat (player stays mounted; closing returns to ControlUnits); N switches, Ctrl+N assigns, double-tap N jumps the camera (OS-D22); start with 1 squad, `SquadUnlockRequest` entity unlocks one more (cap 4, toast, debug menu "Unlock squad"; owner dropped the warband threshold); raised units join the active squad (squad 1 if none) and walk to its last move/hold point, else the caravan rally; Build map: plain click places once and closes, Shift keeps placing, right mouse drops. PlayMode fixtures written, director to run.
- 2026-12-15 ows2-bar ready on `spec/ows2-bar` (P2 §3a, OS-D23): hold Space at the seat (ControlUnits `RaiseBar`) slides up the lever-booth raise bar (`RaiseBarPresenter`, USS `UI/CampLoop/Resources/RaiseBar.uss`); booths from `WorkstationSummonOption` + `summonCost`, padded to `ConstGameData.RaiseBar.MINIMUM_BOOTH_COUNT` (8) with empty booths; click pulls the lever and appends a `WorkstationSummonRequest`, Shift+click up to 5 affordable; unaffordable booths grey with "Need 2 scrap"; wheel scrolls the bar while it is up (Ctrl+wheel zooms), arrows at the ends, last position kept. Workstation menu summon buttons removed. `RaiseBarRulesTests` (EditMode) written; no scene wiring.
- 2026-12-15 ows2-exit ready on `spec/ows2-exit` (P2 §3b, OS-D24): a caravan raise pays and leaves the same frame (no build timer or queue for a caravan; `buildSeconds` kept for the plain workstation; refused unpaid while unparked); `CaravanExitSequence` replaced by an exit line (`CaravanExitLine` + `CaravanExitLineEntry`), one unit every `ConstGameData.Caravan.EXIT_SPACING_SECONDS` 0.3, walk-outs start without waiting for the doors, smoke bursts never wait and their linger no longer blocks, landing points spread 0/+0.8/-0.8 m along the tailgate, doors held open until the last lands; walkOut 0.35, hop 0.25, smoke build-up 0.3, back doors open 0.25 (defaults + `CaravanSim.prefab`, BakingVersion 6). Click to ground ~0.62 s (walk-out) / ~0.65 s (smoke burst), E to ground ~0.6 s. `CaravanExitLineTests` (PlayMode) written, director to run. Offline `gate game` pass.
- 2026-12-15 (ows2b-orders, P2b §2a): raised zombies kept `UtilityBrain` because `PlayerMinionSpawnInitSystem` threw on every spawn (main-thread lookup write while `PopulationSpawnResetJob` still wrote `UtilityBrain`); fixed with `CompleteDependency` + ordering. OS-D26: `PlayerMinionBrainRuleSystem` (UtilityAI, OrderFirst) is the one owner of "player minion ⇒ no utility brain"; minion order jobs gate on `PlayerUnitBrain` only; tier/cutscene release never hands a minion its brain; spawn reset clears `PlayerUnitBrain`, save load re-tags minions. Self-defence: gather and move orders hold while hit, no order or Follow/Hold fights back. Grave collider on its root (layer 6). Refused gathers post a toast. PlayMode `SpawnBrainBitsTests`, `PlayerMinionBrainRuleTests` written, director to run. Offline `gate game` pass.
- 2026-12-15 ows2b-colors ready on `spec/ows2b-colors` (P2b §2b, OS-D25): one palette `ConstGameData.Squads.GetSquadColour` (1 red, 2 blue, 3 green, 4 yellow, neutral grey for 0/out of range), read by `SquadHudUI`; selection rings take the unit's `SquadMember` colour every frame (linear-converted; Ctrl+N recolours), not the order type; the game cursor is tinted the active squad (`assignmentGroupIndex`) in `LateUpdate` via `CanvasRenderer`, on a new white note sprite with a dark outline (`CursorNoteTintable.png`, set in `UnitSelectionManagerUI.prefab`). Rive selection box already had a `SelectionColor` enum input wired to the active squad (no neutral; 0 shows blue). `SquadPaletteTests` EditMode pass (6/6); offline `gate game` pass. Rings and cursor not yet seen in Play.
- 2026-12-15 ows2e-grid ready on `spec/ows2e-grid` (P2e, OS-D32): the camp zone is a square of whole cells, `Building.CAMP_ZONE_HALF_SIZE_CELLS` (20) either side of the caravan's cell (41 x 41), for placement and for entry (`CAMP_ZONE_RADIUS_METRES` gone). `BuildPreviewSystem` raycasts the ground once per zone corner (42 x 42) into a `BuildGridCornerHeight` buffer, re-sampled only when the camp centre changes (`BuildPreview.cornerHeightsVersion`). `BuildGridOverlayPresenter` draws the whole zone: faint draped grid-line quads (3444 segments, ~14k vertices), the amber outline along the boundary lines, and only the footprint cells (green/red, corners on the cached heights); the window tint and ring are gone, slope rule unchanged. Mesh rebuilt only on change. `BuildOverlayCell` replaced. EditMode `BuildGridMathTests` +2, PlayMode `BuildModeSystemTests` +4 (one changed); offline `gate game` pass; not yet seen in Play.
- 2026-12-15 ows2c-trees ready on `spec/ows2c-trees` (P2c, OS-D30): trees no longer step-shrink. `TreeFellingAuthoring` on `Tree.prefab`; chop progress in wood units at the old rate (zombie `loadPerTrip/harvestSeconds`, player 1 per `PLAYER_HARVEST_SECONDS`, so 10 wood = 30 s for one zombie, 20 s for the player) fells the tree: the card tips about its base away from the chopper over `TREE_TOPPLE_SECONDS` 0.6 while the stump shows, then `TreeFellingSystem` (TerrainSystemGroup) spawns 2-3 `Log.prefab` flat cards (seeded by tree position) splitting the wood (10 → 4/3/3). Zombies wait out the topple, prefer loose logs when retargeting, take one whole log each (held over the head by `LogCarrySystem`, dropped with its wood if the order ends) and deliver it; when the logs are gone the loop moves to the next tree. Player E on a log puts its wood straight in the ledger. Stump stays (ledger regrow resets the tree). Log texture `Textures/LogPlaceholder.png` is a generated placeholder. EditMode `TreeFellingRulesTests` + placement conformance pass on the broker (18/18); PlayMode `TreeFellingTests`, `LogGatherTests` written, director to run. Offline `gate game` pass.
- 2026-12-15 ows2d-smelter reworked to OS-D33 on `spec/ows2d-smelter`: gatherers deliver to the caravan again; `MinionSmelterWorkSystem` + `SmelterWorkRules` run the one assigned worker (`Smelter.worker`, load kept on the smelter), assigned by right-click (`GatherOrderWriter.AssignSmelterWorker`). Status panel shows whether a zombie is assigned. EditMode `SmelterWorkRulesTests`, PlayMode `MinionSmelterWorkSystemTests` written, not run; not yet seen in Play.
- 2026-12-15 OS-D33 + OS-D34 merged (6a31edf0). EditMode 61/61 and PlayMode 70/70 before the last fix, the 37 smelter, gather, summon and harvest PlayMode tests again after it. Played with injected input: zombies spawn in no squad; Q+1, Q+0, Ctrl+1 and Ctrl+0 work; the wheel commands one pointed-at zombie; an assigned worker turned 9 ore into 9 scrap in storage standing beside the smelter (`SmelterWorkRules.WorkSpot`, it used to stand inside); the player fells a tree and takes a log with E. Captures `Vault/Captures/OWS2d/`. Not played: more than one unlocked squad, gamepad (no squad join/leave buttons).
- 2026-12-15 ows3-storage (OS-D35 stores, OS-D36 build bar). PlayMode 434/439 and EditMode 777/778; the six failures are old tests outside this work (five `PlayerRollTests`: the test player has no `PlayerParry` since 37f8f4b9; `GroundPlantSetTests.TryGetRowFindsTheRowOfTheMatchingCoverOnly`: `TryGetRow` ignores a null atlas). Played: smelter and three stores placed from the bar; ore, wood and scrap each went to their own store; the worker fetched from the stores, and from the caravan while the wood store was empty; spending emptied the store first; right-click picked a store. Captures `Vault/Captures/OWS3/`. Not played: driving off with stock left behind (tested only), a full store overflowing (tested only).
- 2026-12-15 ows3b-loading (OS-D37). PlayMode 443/448, EditMode 778/779; the failures are the same six old tests. Played: one zombie emptied a wood store
  into the caravan; two filled it to exactly 60 and left the rest; E and Shift+E moved wood both ways; driving off mid-load kept 18 ore aboard and left 22
  behind. Played later the same day: three zombies waited beside a full caravan and delivered once there was
  room; at a full caravan a 5-ore purchase was refused at no charge while 2 bandages went through; stealing a wagon's cargo took its coins and bandages and left
  20 ore that did not fit. Tests only: the smelter worker at a full caravan.
- 2026-12-15 ows3c-camp (OS-D38, OS-D39, OS-D16). PlayMode 781/786 and EditMode 1865/1867 on the first stage; failures were the old roll tests (the test player had no
  `PlayerParry`; fixed here), the old ground plant test, and the battery having no shape set art yet (listed as waiting in `PlaceableBuildingArtTests`). Played: the furnace
  fills the caravan then the battery; a wood store came down for 4 wood; a charged battery was refused with the reason while the caravan was full; a camp left 85 m away
  lost its crate on day 3 and its empty ore store on day 4, and its filled stores were robbed of 40% once; a move mark showed and cleared on arrival; the sixth raid
  brought 6 raiders; the fallen station dropped 33 scrap in six piles. Found by playing and fixed: piles and wreck floated 1.5 m up (`GroundProbe`).
  After the fixes PlayMode is 463/463 in the game assembly and the fixed pieces were played again. Not played: attack and gather marks, the furnace waiting with everything
  full, X on a gamepad. Captures `Vault/Captures/OWS3c/`.
