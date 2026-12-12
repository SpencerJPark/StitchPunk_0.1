# Coat Menu — the player's trench coat is the menu

> Status: 🔨 Phase 1 (the spike) built 2026-12-11; captures await the owner's CM-Q2 call. Phases 2–6 not built. Decision ids are `CM-D` (settled by the owner or by the code check) and `CM-Q` (open, each has a default the build uses unless the owner says otherwise).

## 1. Context

The owner, 2026-12-11: the game plays with scale. Zooming far out makes the world small. The menu is the opposite move: the camera pushes far into the player, they open their trench coat, and everything they carry is inside it. Only the player character has this.

Owner calls from that conversation:

1. The world slows down as the camera pushes in and is fully paused once the coat is open.
2. Built in Unity in the world, not in Rive. Placeholder art is fine; there is no reference image yet.
3. Works with mouse and with gamepad. Gamepad uses the same virtual cursor as unit selection, on the **right stick**.
4. Pockets get sewn in as items are unlocked.
5. The paused world stays visible past the edges of the coat.
6. The view shifts a little as the cursor moves, so the coat feels alive.

### What is in the coat (CM-D1)

| Where | Item | What it does | In the first build |
|---|---|---|---|
| Left | Sword, pistol, shotgun, rifle | The player's four weapons. No weapon data exists yet. | Empty slots with chalk outlines |
| Left, beside the guns | Ammunition loops | Rounds per gun. Shares one strip design with the revival vials so both read as "things you count". | Slot only |
| Chest | Revival round vials | One vial per `RevivalRound` in the ledger | Yes |
| Middle, on the body | Hand creatures with eyes | Throwable creatures cling here when carried. Eyes follow the cursor; they shuffle or flinch when hovered. Creatures are not in the game yet. | One placeholder creature, behind a debug toggle |
| Right | Journal | Opens to an index with sticky-note tabs down the side: Resources (written as a note), Letters, Missions, Photographs. Active letters stick out of the closed book. | Resources and Letters tabs; Missions and Photographs are empty tabs |
| Right | Radio | Call in resources from the factory, contact people | Slot only |
| Right | Shepherd's Harp | Minion management. A Shepherd's Harp can be any instrument, for example a violin or a flute; the player picks one to learn in the tutorial. The choice changes only its look and its sounds. Until the tutorial exists it is always a flute, with no swapping. | Slot only, flute placeholder |
| Lower | Coin purse | Drawn fat or thin from `Currency` | Yes |
| Lower | Pocket watch on a chain | Click to equip or put away. Equipped = the world clock HUD shows; put away = it does not. | Yes |
| Lower | Folded map | Opens a map view. It is not fast travel. | Slot only |
| Lower | Pocket of tools | Settings | Yes, opens the existing settings menu |

Dropped by the owner: minion dolls, surgeon's tool roll, hip flask, key ring. Photographs live in the journal, not on the lining. "The coat shows your state" (bullet holes, blood) is liked but not needed; it is not in this spec.

### What the code check found (2026-12-11)

| Fact | Where | Consequence |
|---|---|---|
| Zoom is only read in the `ControlUnits` map and clamps at `closestOffset` | `CameraZoomController.ObservedUpdate`, `CalculateOffset` | On foot there is no zoom to push past. The coat needs its own input action; "scroll in past the closest zoom" can only be a second trigger in `ControlUnits`. |
| `StrategicLodDriver` mirrors `WorldTimeScale.current` into `Time.timeScale`, but leaves it alone when it does not own the value and time is not at 1 | `StrategicLodDriver.MirrorIntoUnityTimeScale` | Something else can ramp `Time.timeScale` from 1 to 0 without a fight, as long as the camera is at ground zoom. |
| A modal panel pauses and switches to the `Menu` map, remembering the map and time scale from the moment it opens | `PlayerInputManager.OpenModalUi` / `CloseModalUi` | Calling it at the end of a slow-down would remember a time scale near 0. The coat needs its own open/close pair. |
| The virtual cursor moves in unscaled time, so it works while paused | `UnitSelectionCursorUI.UpdatePosition` | Good. |
| The right stick only steers the cursor in the `ControlUnits` map | same method, `stickSteers` | Must also steer while the coat is open. |
| UI under the virtual cursor is picked by hand through a router | `VirtualCursorPanel`, `VirtualCursorUiRouter` | Coat items register with the same router. |
| The letter is a UI Toolkit panel shown while `TradeLetterOpen` is enabled on the trade board | `TradeLetterUI`, `TradeComponents.cs` | The journal's Letters tab enables that component; the letter UI is reused as it is. |
| The ledger has `Wood, ScrapMetal, Corpse, Electricity, Currency, RevivalRound`, held by the player or the linked caravan | `ResourceType.cs`, `ResourceLedger.HolderOf` | Purse, vials and the resources note read through `ResourceLedger.HolderOf`. |
| The clock HUD exists | `WorldClockHudUI` | The watch only gates it. |
| There is no inventory, journal, weapon set or map code outside `Core/Unused/` | grep | Those slots stay empty in this spec. |

## 2. Skills Needed

`dots-authoring-baker` (two components on the player), `ui-uitk` (journal pages), `dots-test` (one EditMode fixture for the pure maths). No new system group and no new systems.

## 3. Design

### 3.1 The coat stage (CM-D2) — SUPERSEDED 2026-12-11 by CM-D11: the menu is the real player, not a separate stage

The gameplay citizen cannot be the menu: its head sheet is a 128 px distance field and the body is not a distance field at all, so edges stay sharp but shapes go round and empty at this zoom.

The menu is a separate prefab, `CoatStage`: a small layered diorama of the coat interior, about 1.6 m wide, built from flat quads at slightly different depths (lining, pockets, items, chain, creatures). When the coat opens it is placed in the world in front of the player's chest, facing the camera. A second Cinemachine camera, `CoatCamera`, frames it with a margin so the paused world shows around it. The gameplay camera blends to `CoatCamera`; the player's coat-open pose covers the hand-over. Unlit materials for the placeholder, so world light and weather do not change it.

Why in the world and not on an overlay camera: the paused world past the coat edges, the single continuous camera move and the parallax all come for free. ← DECISION CM-Q2

### 3.2 Opening and closing (CM-D3)

One controller, `CoatMenuController` (MonoBehaviour), owns the whole sequence. All of it runs on unscaled time.

| Step | Camera | Time scale | Input |
|---|---|---|---|
| Closed | Gameplay | 1 | Gameplay map |
| Opening, 0.6 s | Blend towards `CoatCamera` | Eased from 1 to 0 by `CoatMenuMath.TimeScaleForOpenProgress` | Gameplay input off, only "close" is read |
| Open | `CoatCamera`, plus a small pan and tilt that follows the cursor (at most 4 cm and 1.5°) | 0 | `Menu` map, virtual cursor on |
| Deeper (journal, map) | Blend to that item's own camera | 0 | same |
| Closing, 0.35 s | Blend back | Eased from 0 to 1 | Gameplay map restored at the end |

- **Back is always "zoom out one level".** Cancel, scroll out, or the open-coat button: journal page → coat → world.
- **Entry:** a new `OpenCoat` action in the `Player` and `ControlUnits` maps. In `ControlUnits`, scrolling in again while already at the closest zoom also opens it. ← DECISION CM-Q3
- **Not in a cutscene, in dialogue, dead, or zoomed out** (strategic mix above 0.05).
- **While driving it opens too (CM-D6).** The driver always sits exposed on the outside of the caravan. The camera pushes in on the seated player and also swings round to whichever side shows them from the front, because with the caravan pointing away from the camera the player is hidden behind it. `CoatCamera` therefore takes its facing from the player's seat, not from the gameplay camera, and the opening blend is longer (CM-Q7). The caravan coasts to a stop with the slowing world like everything else; `OpenCoat` is added to the `Vehicle` map.
- **A hit cancels the opening (CM-D7).** If the player takes damage during the opening, the hit is left to play out in the slow motion it landed in, then time speeds back up to 1 while the camera pulls back out and the coat never opens. Once open the world is paused, so nothing can hit. No invulnerability is added.
- `PlayerInputManager` gains `OpenCoatMenu()` / `CloseCoatMenu()`: like the modal pair (remember the map, switch to `Menu`, show the cursor state) but they never touch `Time.timeScale`; the controller owns it. The pause menu opening over the coat follows the existing "menu over a modal panel" path.
- `UnitSelectionCursorUI` steers from the right stick while `CoatMenuOpen` is enabled, as well as in `ControlUnits`.

### 3.3 Items you can point at (CM-D4)

Every thing in the coat is a `CoatItem` component on a stage object:

- `CoatItemId itemId` (enum: Sword, Pistol, Shotgun, Rifle, AmmunitionLoops, RevivalVials, Creatures, Journal, Radio, ShepherdsHarp, CoinPurse, PocketWatch, FoldedMap, ToolPocket).
- A pick rectangle taken from its renderer bounds projected to the screen. The controller tests `CursorScreenPosition` against all items each frame; nearest to the camera wins. No physics colliders (physics does not step while paused).
- Three states: resting, hovered (lifts 2 cm out of its pocket and tilts), pressed.
- What a press does is one of: **toggle** (watch), **go deeper** (journal, map: blend to the item's camera and show its panel), **open an existing screen** (tool pocket → settings), or **nothing yet** (slot only).
- Locked items draw as a chalk outline and cannot be hovered.

The controller registers with `VirtualCursorUiRouter`, so a click on the coat never reaches unit selection.

### 3.4 Data on the player (CM-D5)

Entry pattern: **state on the player entity, flipped by the controller**. No signal entity and no singleton, because exactly one entity can ever have a coat.

```csharp
// Enabled while the coat is opening, open or closing. Other code gates on it.
public struct CoatMenuOpen : IComponentData, IEnableableComponent { }

// Which pockets are sewn in, and what is worn. Saved.
public struct CoatPockets : IComponentData, IPersist
{
    public uint sewnInPocketMask;      // bit = (int)CoatItemId
    public bool pocketWatchEquipped;
}
```

Both are baked by `PlayerControllerAuthoring` (`CoatMenuOpen` disabled; the mask defaults to the starting pockets in CM-D8). `WorldClockHudUI` hides itself when `pocketWatchEquipped` is false. Unlocking a pocket later is one bit set by whatever grants the item.

**Starting pockets (CM-D8).** Most of the coat is empty at the start of a new game. Sewn in: the journal, the pocket watch and the tool pocket. The sword arrives late in the tutorial, the guns and the coin purse later still; nothing grants them yet. A debug toggle on `CoatMenuController` sews every pocket in so the built items can be seen. ← DECISION CM-Q6

Group placement: none. Nothing here runs as a system; the coat is paused-world presentation and lives in `MonoBehaviours/` and `UI/`.

### 3.5 What each built item shows

- **Revival vials:** `CoatCountStrip` shows up to 12 vials filled from the ledger's `RevivalRound`, then "+N". The same component will draw ammunition loops, with a different sprite and source.
- **Coin purse:** scale and sag from `CoatMenuMath.PurseFullness01(currency)` (0 at 0, 1 at 500, eased). The exact number is in the journal.
- **Pocket watch:** hands show the `WorldClock` time. Pressed: flips `pocketWatchEquipped`; equipped draws the chain clipped to the lapel, put away draws it tucked in.
- **Journal:** closed book on the stage, with one paper edge sticking out per unread letter (0 to 3 drawn). Pressed: the camera pushes in until the open book fills the screen and a UI Toolkit panel, `CoatJournal.uxml`, is shown over it. Left page is the index; sticky-note tabs down the right edge switch the right page. *Resources* lists every ledger row as a handwritten note. *Letters* lists active letters; choosing one enables `TradeLetterOpen` and the existing letter appears. The panel uses `VirtualCursorPanel` like the other menus.
- **Creature:** eyes turn to the cursor; hovered, it shuffles 3 cm along the body away from the cursor.

## 4. File manifest

| File | New or changed | What |
|---|---|---|
| `Components/Player/CoatMenuComponents.cs` | new | `CoatMenuOpen`, `CoatPockets` |
| `Data/Enums/CoatItemId.cs` | new | the enum |
| `Authoring/Player/PlayerControllerAuthoring.cs` | changed | bake both components |
| `Utils/Presentation/CoatMenuMath.cs` | new | time-scale ease, purse fullness, cursor parallax offset, pick-rectangle test; pure and static |
| `MonoBehaviours/CoatMenuController.cs` | new | the open/close sequence, picking, parallax |
| `MonoBehaviours/CoatItem.cs` | new | one item's states and press kind |
| `MonoBehaviours/CoatCountStrip.cs` | new | vials now, ammunition later |
| `MonoBehaviours/CoatCreature.cs` | new | eyes and shuffle |
| `UI/CoatJournalUI.cs` + `UI Toolkit/CoatJournal.uxml/.uss` | new | index, tabs, Resources and Letters pages |
| `MonoBehaviours/Managers/PlayerInputManager.cs` | changed | `OpenCoat` action, `OpenCoatMenu` / `CloseCoatMenu` |
| `UI/UnitSelectionCursorUI.cs` | changed | right stick steers while the coat is open |
| `UI/WorldClockHudUI.cs` | changed | hidden unless the watch is equipped |
| `MonoBehaviours/CameraZoomController.cs` | changed | "scroll in at closest zoom" raises an event |
| Input actions asset | changed | `OpenCoat` in `Player`, `ControlUnits` and `Vehicle` |
| `Prefabs/UI/CoatStage.prefab` | new | grey-box stage, `CoatCamera`, journal camera |
| `Tests/CoatMenuMathTests.cs` | new | see 6 |

## 5. Build phases

1. **Spike: the move.** Grey-box `CoatStage` (one quad per item, flat colours), `CoatCamera`, `CoatMenuController` open/close with the time ramp and input hand-over, `CoatMenuOpen`. Capture: closed, mid-open, open, with the world visible at the edges. This phase answers CM-Q2; stop and show the owner the captures before going on.
2. **Pointing.** `CoatItem`, picking, hover and press, right-stick cursor, parallax, router registration. Capture a hovered item with mouse and with stick.
3. **Live items.** `CoatPockets` baked and saved; vials, purse, watch (and the clock HUD gate); chalk outlines for locked items; tool pocket opens settings.
4. **Journal.** Second zoom level, index and tabs, Resources note, Letters tab reusing the trade letter, letters sticking out of the closed book.
5. **Life.** Placeholder creature, hit-cancels-opening, scroll-in entry in `ControlUnits`.
5b. **Driving.** `OpenCoat` in the `Vehicle` map and the camera swing to the seated player. Capture with the caravan pointing towards, away from and across the camera.
6. **Retire.** Move this file to `Verification/`, write `verify-coat-menu.md`, update `MonoBehaviours.md`, `Components.md`, `Contracts.md` and the README row.

Phases 3 and 4 touch different files and can run in parallel after 2.

## 5a. Other sessions are working in this repo

When this was specced (2026-12-11) another session was building NPC caravan driving on `main` (`CaravanLanes_System.md`, the `TravellingCaravan*` and `Caravan*` systems, road profiles, the TerrainWorld test content), with many uncommitted files in the main checkout. The build session must:

1. Call `ListAgents` first and `git status` second. If any peer is on `main`, work in a git worktree on branch `spec/coat-menu`, not in the main checkout.
2. Never stage with `git add -A` or `git add .`. Commit by naming paths (`git commit --only <paths>`); the index usually holds a peer's staged files.
3. Stay out of the caravan session's files. The overlap is small and known: `PlayerInputManager.cs` and the input actions asset (the `Vehicle` map, Phase 5b) and anything under `Systems/TravellingCaravanSystemGroup/`. Do Phases 1 to 5 first; before Phase 5b, check whether the caravan work has been committed and re-read those files.
4. Leave `Plans/README.md` alone if it has a peer's uncommitted rows; the Coat Menu row is already in the working copy.
5. One Unity Editor is shared. Do not enter or leave play mode, reload scenes or trigger a recompile while a peer is in play mode; message the peer with `SendMessage` to agree a slot. Never bring Unity to the front.
6. If a merge hits "cannot lock ref HEAD", reset and merge again; never commit that index.

## 5b. How the build session spends its budget

The build session orchestrates and subagents write the code, so the expensive model's context stays small. Per the Subagent Delegation section of `CLAUDE.md`:

- Every edit goes to a `worker`: at most two named files, the snippets it needs pasted into the brief, reading limited to named line ranges, the compile gate run before its report, a report of 30 lines or fewer. Never `general-purpose`.
- Checks go to a `verifier`, not into the orchestrator's own context.
- Independent workers run in parallel. Phase 1 splits into: components + authoring; `CoatMenuMath` + its test; `CoatMenuController`; the `PlayerInputManager` change. The prefab and the captures are the orchestrator's, through Unity MCP.
- A capped worker is never resumed; read its diff and brief a fresh one with what is left.
- The orchestrator's own context is for briefs, gate results and reading the captures.

## 6. Verification

- **Compile gate** after every `.cs` change: `python Tools/devloop/devloop.py gate` on the touched assemblies.
- **One EditMode fixture,** `CoatMenuMathTests`: the time-scale ease is exactly 1 at progress 0 and exactly 0 at progress 1 and never rises between; a point inside, outside and on the edge of a pick rectangle; purse fullness clamps at both ends.
- **Captures** (play mode, unfocused) for each phase as listed above. The owner judges the look from those.
- **Owner play checks** go in `verify-coat-menu.md`: open and close on foot and from Control Units with mouse and with pad; a hit during the opening plays out slowly, then time speeds up and the camera pulls back with the coat unopened; the coat opens while driving from every caravan heading; the watch toggles the clock HUD and survives a save and load; the purse changes after a trade; an unread letter shows in the closed book and opens from the Letters tab; the pause menu over the open coat returns to the coat.

## 7. Open decisions

Settled by the owner 2026-12-11: the instrument is the Shepherd's Harp (was CM-Q1), the coat opens while driving (CM-Q4 → CM-D6), a hit plays out in slow motion and then cancels (CM-Q5 → CM-D7), most pockets start empty (CM-D8).

- [x] **CM-Q2** Settled by the owner 2026-12-11 after the Phase 1 captures: in the world, and on the real player. See CM-D11 to D13 in the build log; they replace section 3.1.
- [ ] **CM-Q3** Scrolling in at the closest zoom also opens the coat in Control Units. Default: yes.
- [ ] **CM-Q6** Are the revival vials sewn in at the start? The owner put the pocket watch in from the start (2026-12-11) and did not mention the vials. Default: not at the start.
- [ ] **CM-Q7** Opening time 0.6 s on foot, 1.0 s while driving (the camera has further to swing), closing 0.35 s. Tuned in the capture rounds.

Deferred by the owner: choosing a Shepherd's Harp belongs to the tutorial, which is not being built yet. Nothing in this spec swaps instruments.

## 8. Build log

### Phase 1 — the spike (2026-12-11, commits ccf25a7a, c0f6c79a and the prefab commit after them)

Built:

- `CoatMenuOpen` (`Components/Player/CoatMenuComponents.cs`), baked disabled by `PlayerControllerAuthoring`. `CoatPockets` and `CoatItemId` wait for Phase 3.
- `CoatMenuMath` (`Utils/`) with all four functions and `CoatMenuMathTests` (4 tests, pass in the Editor).
- `CoatMenuController` (`MonoBehaviours/`): open and close on unscaled time, the time ramp, the stage placed in front of the player facing the camera, the Cinemachine blend. It overrides the brain's `IgnoreTimeScale` and `DefaultBlend` for the sequence and puts them back at the end, because the scene brain runs on scaled time with a 3 s default blend.
- `PlayerInputManager.OpenCoatMenu()` / `CloseCoatMenu()`: the map and cursor hand-over, never the time scale.
- Input: `OpenCoat` in `Player` and `ControlUnits`, `CloseCoat` in `UI`. Keyboard `I` in all three. No pad button is free in both gameplay maps, so the pad uses right trigger on foot and Select in Control Units; `CloseCoat` takes either. Owner call if a different button is wanted.
- `Prefabs/UI/CoatStage.prefab`: controller on the root, `Stage` child (lining 1.6 × 2.0 m, two lapel strips, one flat quad per item in the CM-D1 table, unlit materials in `Prefabs/UI/CoatStageGreyBox/`), `CoatCamera` 10.5 m back at the gameplay camera's 15° field of view. One instance is in `Game.unity`.
- Captures: `Captures/CoatMenu_Phase1/01_closed.png`, `02_mid_open.png` (progress 0.51, time scale 0.48), `03_open.png` (time scale 0). Taken in `TerrainWorld.unity` with the prefab instantiated at runtime, because another session had that scene loaded.

Checked in play mode: the open returns true, the world reaches time scale 0, and after a close the phase is Closed, time scale is 1, the action map is `Player`, the stage is hidden and the brain's two values are back.

Not checked, or known rough:

- Nobody has pressed the key or the pad button; the captures drove `RequestOpen()` / `RequestClose()` from code. The scroll-out and Cancel ways back are Phase 2 and 5.
- The HUD (resources, clock, workstation panel) stays drawn over the open coat. Nothing in the spec hides it yet.
- The player's body shows as a thin strip above and below the lining, because the lining is shorter than the player from this angle.
- Opening the pause menu over the coat may leave the cursor unlocked after both close (verifier risk, not reproduced).
- The stage hides on the last closing frame while the camera blend may still have a frame to run: a possible small pop.
- The offline gate cannot see a new type across assemblies from a worktree; it reads Unity's prebuilt DLLs. New cross-assembly types need one Editor compile before the gate means anything.

### Phase 1, owner framing round (2026-12-11)

The owner looked at the first captures and asked for three changes; all three are in the prefab and the controller now.

- **CM-D9, framing: belt to chin.** The coat is the body, not a board in front of it. The view runs from a little of the top of the trousers (the belt, so what hangs from the belt loops can be seen) up the torso to a little of the chin. The head stays above the frame and is never covered by the coat. The coat is wider than it is tall and fills most of the screen width.
- **CM-D10, the view looks past the character, not down at the ground.** `CoatMenuController.coatViewPitchDegrees` (8°) replaces the gameplay camera's 41° tilt; the heading is still the gameplay camera's.
- Grey-box now: lining 2.0 × 1.3 m with lapel strips, a shirt panel down the middle, neck and chin quads at the top, belt, buckle and trousers at the bottom, the tool pocket hanging on the belt. `CoatCamera` sits 6.7 m back at 15°.
- Captures: `04_mid_open_belt_to_chin.png`, `05_open_belt_to_chin.png` (taken in `_BigWorld.unity`). `01`–`03` show the first, rejected framing.

Found in this round: with the low view, anything standing between the camera and the player (a crate and a wheat plant in the capture) draws over the coat. The stage needs to draw over the world, or the camera needs to sit closer; this bears on CM-Q2. The player's own body (white in the test scene) still shows beside the neck.

### Owner direction after the framing round (2026-12-11) — replaces section 3.1

- **CM-D11, it is the real player.** No separate stage placed in front of the character and no fade or swap to one; the owner does not think a fade to or from a stand-in will look good. The camera pushes in on the actual character, the coat opens, and what is revealed is what is under the coat on that character's own torso. It has to read as part of the character's build and body. The sharpness problem that made CM-D2 choose a separate stage is not a concern: every unit sheet is being converted to a signed distance field.
- **CM-D12, things in front of the player go away, they are not drawn over.** The coat is never drawn on top of the world. Instead walls, 3D objects and the like disappear when the player is behind them. The owner wants this as a general rule of the game, not a coat-only trick, so it gets its own spec.
- **CM-D13, a wider lens with a slight curve.** The coat view uses a wider lens than the gameplay camera's 15°, with a little curvature.

What this does to the plan: the grey-box `CoatStage` prefab stays only as a framing reference (CM-D9, CM-D10) and is not the thing Phase 2 builds on. `CoatMenuController`'s sequence, time ramp, input hand-over and `CoatMenuOpen` carry over unchanged. Section 3.3 (items you can point at) now needs the items to live on the character's torso rather than on stage quads. Phases 2 to 5 need re-cutting once the open points below are answered.

Open after this round:

- [x] **CM-Q8** Settled 2026-12-11: lens distortion, a slight fisheye on the picture.
- [x] **CM-Q9** Settled 2026-12-11: a larger torso piece attached to the character, shown only while the coat is open. While the coat is closed it should not exist in the world at all, because it carries a lot of close-up detail.
- [x] **CM-Q10** Settled 2026-12-11: yes, objects in front of the player disappear; specced separately in `../Verification/DollhouseView_System.md` (built 2026-12-11).
