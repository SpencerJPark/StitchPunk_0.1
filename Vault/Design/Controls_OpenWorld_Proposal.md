---
title: Controls proposal for the open world (build, raise, command)
status: approved except §5 item 4 (owner 2026-12-15)
created: 2026-12-15
area: design
---

# Controls proposal: build, raise, command

The owner asked on 2026-12-15 for a deep dive into how the controls should work, now that the game needs three
things at once: **place buildings**, **raise units**, and **command those units in groups**. This builds on
[`Controls_Guide.md`](Controls_Guide.md). Fighting on foot in that guide stays as it is. When this is approved,
the guide gets these changes folded in and this file is archived. Source decisions: `Specs/OpenWorldSlice_System.md`
OS-D6, OS-D13/14, OS-D17, OS-D18, OS-D20.

## 1. Where the player is when they do each thing

| Seat | How you get there | What you do there |
|---|---|---|
| **On foot** | default | fight, harvest (hold E), feed hoppers, quick orders to the squad around you (Q layer) |
| **At the caravan** (mounted, RTS view) | E at the caravan; **E again leaves** | the command seat: select, order, squads, **raise units**, **build** |
| **Build mode** | B in camp (on foot or mounted) | place, rotate, cycle buildings; later break down |
| Driving | E at the caravan seat | drive (no change) |

**Main idea: the caravan is your base console.** Everything RTS (raising, building, ordering groups) can be done
from the mounted view without getting off. On foot you keep a small, fast subset: build, quick orders, harvest.

## 2. What is wrong with the bindings today (found in the code)

1. **Space while mounted** is `CycleGroupUp`, and OS-D6 wanted "hold Space" for the unit bar. That was OS-Q5. Settled in 3.5:
   Space opens the bar, squad cycling moves to Tab, and leaving the seat moves from Tab to E.
2. **The number keys work the reverse of the guide.** `SquadRules.ResolveNumberKey`: with units selected, **1**
   *assigns* them to squad 1, and **Ctrl+1** *switches* to it. The guide (and every RTS) has it the other way round:
   1 switches, Ctrl+1 assigns. This is easy to trip over: select some dead, press 2 to look at squad 2, and you have
   just moved them.
3. **There is no build from the mounted view.** B opens build mode only on foot (`WorkstationPlacementSystem`
   checks the Player map). The natural place to manage the base is the caravan seat.
4. **The mouse wheel has three jobs**: camera zoom, cycling buildings in build mode, and (planned) cycling the
   unit bar. That needs one rule.
5. **B means two things on foot**: deploy the workstation when there is no caravan, build mode when there is one.
   That is fine; keep it, and state it in the guide.

## 3. Proposal

### 3.1 Rules

- **The mouse commands, the left hand chooses.** Right-click is one smart order (what it does depends on what you
  click). The left hand picks *who* (squad keys) and *what* (the bars).
- **One bottom bar, two catalogs.** Raising units and placing buildings use the **same bar widget**: open it, wheel
  to cycle, click to pick, and it remembers the last position. The Raise catalog is unit types; the Build
  catalog is the data-driven building library. One widget to build and learn.
- **Wheel rule:** the wheel zooms the camera **unless a bar is open**, and then it cycles the bar. Ctrl+wheel always
  zooms.
- **Same key, same verb across seats** wherever possible: B = build, Q = orders, **E = get on and get off**
  (interact, mount the seat, leave it), **Tab = next squad** (on foot and mounted).

### 3.2 At the caravan (mounted): the command seat

| Action | Mouse + keyboard | Change? |
|---|---|---|
| Move camera / zoom | WASD / wheel (Ctrl+wheel when a bar is open) | wheel rule new |
| Select / box select | Left mouse / drag | same |
| Select all of one type on screen | Double-click a unit | **new** |
| Smart order (move, attack, gather, carry, feed a hopper) | Right mouse, leaves an order marker (§4) | marker new |
| Hold / Follow / Stop / Return at the click | Shift / F / X / R + right mouse | same |
| Order wheel | Q or middle mouse | same |
| Switch to squad N | **N** (only unlocked squads respond, OS-D20) | **flip** (today N assigns) |
| Assign selection to squad N | **Ctrl + N** | **flip** |
| Jump the camera to squad N | Double-tap N | **new** |
| Next squad | **Tab** | **moved** from Space; same key as on foot |
| **Raise bar** (unit types) | **Hold Space**: the bar pops up, the wheel cycles it, each left click raises one (queues), release closes | **new** (OS-D6) |
| Raise 5 at once | Shift + left click in the open bar | **new** |
| **Build mode** | **B** (build mode from the seat; leaving it returns you to the seat) | **new** from mounted |
| Cycle formation | C | same |
| Leave the seat | **E** | **moved** from Tab |

**Where raised units go:** each new unit **joins the active squad** and walks to that squad's current order marker
(or to the caravan if the squad has no order). Raising and grouping become one flow: pick squad 2, hold Space, raise
three Brutes, and they are squad 2's. The bar shows the queue under each unit type. Unaffordable types are greyed
out, and the missing resource is named (OS-D6).

### 3.3 Build mode (from foot or seat)

| Action | Mouse + keyboard | Change? |
|---|---|---|
| Enter / leave | B; Esc also leaves | same (entry from the seat new) |
| Choose building | The bottom bar shows the Build catalog; wheel cycles it, or click a slot | bar new (Phase 3 "building menu" = this bar) |
| Place | Left mouse | same |
| Keep placing the same building | Hold Shift while clicking | **new** |
| Rotate | R | same |
| Drop the ghost (pick another) | Right mouse | **new** |
| Break down a building (Phase 3) | X toggles a break-down cursor; click a building | **new**, Phase 3 |
| Zoom | Ctrl+wheel | wheel rule |

### 3.4 On foot

The fighting layout in `Controls_Guide.md` stays. Only these lines change or are added:

| Action | Mouse + keyboard | Note |
|---|---|---|
| Harvest / feed or empty a hopper | Hold E | exists (OS-D7, OS-D11/12) |
| Build mode (in camp) / deploy workstation (no caravan) | B | exists; write it down in the guide |
| Squad orders | Hold Q + Z / X / C, Q + 1–N picks a squad, Tab next squad | squads above the unlocked count do nothing |

### 3.5 Why E, Space and Tab moved (owner 2026-12-15)

- **E gets you on and off.** E mounts the seat, so E leaves it too; driving already leaves on a hold of E. Watch
  for the same press that mounts also dismounting in the same frame: the seat must ignore E until it has been
  released once after mounting.
- **Space only opens the Raise bar.** No tap-versus-hold split, so the bar opens with no delay.
- **Tab is next squad everywhere.** On foot, Tab already cycles the active squad (`PlayerInputManager` tooltip,
  CampLoop CL-A4), so mounted and on foot now agree.

### 3.6 Gamepad (sketch, settled at the rebind)

Seat: hold Y = Raise bar (bumpers cycle it, A raises); B leaves the seat (as in the guide); View (hold) = build
mode (the same button that deploys on foot); D-pad tap / hold = switch / assign squad, as in the guide.

## 4. Order markers and world feedback (OS-D18)

The owner wants to *see* orders in the world: where you clicked, and what the units will do there. Proposal:

- **Order marker.** Right-click drops a ground ring in the **squad's colour** at the click, with an **action icon**
  floating above it: boot = move, sword = attack, axe / pick / shovel = gather (by node type), hand = carry or feed,
  shield = hold, flag = follow / return. It pulses once on the click, stays faint while the squad is on its way,
  and fades when they arrive or the job is done.
- **Target highlight.** When the click lands *on* something (a tree, an enemy, the smelter), that object gets an
  outline instead of only a ring on the ground, so you know the click caught it.
- **Path line.** A thin dashed line from the squad to its marker, drawn only while that squad is selected (or while
  Alt is held), so the screen does not fill with lines.
- **Squad banners.** A small banner with the squad number and colour over each squad, so you can find your groups
  across the map.
- **Threat and goal arrows.** An arrow at the screen edge points at an incoming raid (red) or something worth knowing
  (the rival station, a blockade) when it is off screen. On screen it becomes a tall marker over the thing. This
  replaces an objective text line (OS-D19: the world is open; fights are local).
- **Optional: barks.** A one-word callout over the squad when an order lands ("Chopping!", "Charge!"), for character.

All of these are camera-facing quads. That is cheap, and it fits the quad art rule (OS-D21).

## 5. Owner decisions

Settled 2026-12-15:

1. **Hold Space = Raise bar; Tab = next squad; E leaves the seat** (owner).
2. **Raised units join the active squad** (owner).
3. **B opens build mode from the mounted seat too** (owner left it to Claude; kept, because it is the same key as
   on foot and the seat is where you manage the base).

Still open:

4. **Flip the number keys** to N = switch squad, Ctrl+N = assign (recommended; matches every RTS and the guide).

## 6. Work this creates (for a run spec)

- `PlayerControls.inputactions`, ControlUnits map: `CycleGroupUp` moves from Space to Tab; `SwitchControls`
  (leave the seat) moves from Tab to E, ignoring the press that mounted; new `RaiseBar` on Space (held); new
  `Build` on B. Build map: hold-Shift repeat placing, right-mouse drop ghost.
- `SquadRules.ResolveNumberKey`: flip the selection/Ctrl rule, plus its EditMode test; add double-tap camera jump.
- Build mode entry from the ControlUnits map. Leaving build mode returns to the seat it was entered from.
- The bar widget (Phase 2 unit bar, reused for the Phase 3 building menu) and the wheel rule.
- Order marker, target highlight, path line and squad banner presenters. Suggest Phase 2, beside the unit bar,
  because commanding is core to the loop. Threat arrows go in Phase 4.
- Fold the result into `Controls_Guide.md` and the in-game rebinding list.
