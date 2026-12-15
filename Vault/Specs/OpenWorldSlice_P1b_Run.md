---
title: Open-world slice Phase 1b — make Phase 1 readable, plus the seat controls (run spec)
created: 2026-12-15
area: run
status: "Ready to run 2026-12-15. Two tracks in parallel: ows1b-read and ows1b-seat."
---

# Open-world slice Phase 1b (run spec)

Design sources: `Specs/OpenWorldSlice_System.md` (OS-D1 to OS-D22) and `Design/Controls_OpenWorld_Proposal.md`
(approved; §5 item 4 settled as OS-D22). Do not re-ask settled decisions.

## 0. Why this run exists (owner, 2026-12-15)

The owner played the merged Phase 1 in `Assets/Scenes/OpenWorldSlice.unity` and found **no sign of harvesting or build
mode**. The director's play check found the reasons:
- Harvesting works (hold E at a tree: +1 wood per 2 s through real input), but **nothing on screen says so**: no prompt,
  no progress, the tree does not change.
- Build mode threw every frame (fixed on main `ed8e52c2`), its only camera option was the full strategic zoom (switched off
  as a stopgap: `ConstGameData.Building.CAMERA_PULL_UP_ON_ENTER = false`), and the grid overlay drew opaque white (fixed).
- The `UI` canvas was saved disabled in the template scenes, so the Rive selection box (drag-select) never drew (fixed).

**The bar for this run: the owner can pick up the slice cold and understand what to do from the screen alone.** Every
track ends with the director's play check (§5), not a green gate.

## 1. How the run works

- `/worktree-run`, two leads in parallel (opus leads, sonnet workers). Spec id = track id, spec path = this file. Each lead
  reads its track, §2 (the seam), §4 (rules) and the design sources above.
- Leads never edit `.unity` files or call Unity MCP. Anything that needs a scene object goes in the lead's report; the
  director wires it. The director runs PlayMode fixtures (the broker cannot) and the §5 play check.
- Tuning numbers in `ConstGameData`, each track in its own nested class or block (§2).

## 2. The seam

| Shared file | ows1b-read | ows1b-seat |
|---|---|---|
| `ConstGameData.cs` | new `Feedback` class after `Gathering`; may edit `Building` camera values | new `Seat` class placed directly after `Hud` (E guard, double-tap timing) |
| `PlayerControls.inputactions` | **never** | owns every input change (ControlUnits and Build maps) |
| `PlayerInputManager.cs` | never | owns it |
| `BuildPlacementSystem` / `BuildModeControlSystem` | camera only, through the HUD presenter | entry from the seat, Shift-repeat place, right-mouse drop ghost |

## 3a. Track ows1b-read — make Phase 1 readable (lead: opus)

1. **Interact prompt + progress.** When the player's `Target` is a resource node or the smelter, show a small prompt near
   it: `[E] Chop` / `Dig` / `Mine` / `Pick through` / `Salvage` / `Tend smelter` (verb by resource type; data, not a switch
   scattered in code), with the amount left (`Tree · 8 wood`). While harvesting, a progress fill for the 2 s action, and a
   brief "+1 Wood" pop at the node (the toast stays as a log). UI Toolkit, screen-space at the target's projected position
   (`ui-uitk` skill), one presenter. Hidden in build mode and when mounted.
2. **Nodes visibly empty.** A node's visual shrinks or steps down as `remaining` falls (data on `ResourceNode`'s authoring:
   full and empty scale), trees go to a stump at 0 (the stump state exists for keyed nodes; give unkeyed trees the same
   look), graves show an open hole when dug (the headstone already stays; `Grave.prefab` is root node + `Mound` child, see the
   build log).
3. **The smelter shows its state.** Over the smelter: hopper ore and wood (n/10), scrap waiting, a cycle progress fill, and
   a short state word (Smelting / Needs ore / Needs wood / Full). Same presenter family as item 1. Smoke from the chimney
   while smelting is optional.
4. **A real build camera.** On entering build mode the camera rises to a moderate height (Cult of the Lamb: the camp fills
   the screen, buildings stay readable), not the full strategic zoom; leaving restores it. Read `CameraZoomController`,
   `StrategicRigDriver`, `StrategicRigRuntime`, `StrategicZoomState`, `BuildModeHudPresenter.ApplyCamera` first and drive the
   existing rig; heights in `ConstGameData.Building`. WASD pans within the camp zone while in build mode if the rig allows
   it; otherwise note it for the director.
5. **Build mode readable.** Footprint cells clearly green/red at the default camera; blocked cells under trees/rocks/units
   visible; the HUD label names the missing resource when unaffordable ("Need 6 more wood").
6. **Investigate**, do not guess: the two errors in `OpenWorldSlice` at ~5 s ("NarrativeEventManager: still no
   NarrativeEventTag / DialogueManagerTag entity", "DialogueUIManager: still no DialogueManagerAuthoring / Player /
   GameDataTag entity"). Find which entity is missing and whether `TerrainWorld` logs the same; report the cause and the fix
   (code fix in this track if it is code; scene wiring goes in the report).
7. **Investigate:** the Workstation menu panel is visible while the player is on foot in `OpenWorldSlice`. Is that intended
   (CampLoop) or a bug? Report; fix if it is code.

Fixtures only where there is logic (verb lookup, node visual step math, smelter state word). Presenters are judged by the
director's captures.

## 3b. Track ows1b-seat — seat controls and squads (lead: opus)

From `Design/Controls_OpenWorld_Proposal.md` §3.2, §3.3, §3.5 and §6:
1. **ControlUnits map:** `CycleGroupUp` moves from Space to **Tab**; leaving the seat (`SwitchControls`) moves from Tab to
   **E**, and the seat ignores E until it has been released once after mounting (the mount press must not dismount).
   Space is left free for the Phase 2 raise bar (do not build the bar).
2. **Number keys (OS-D22):** `SquadRules.ResolveNumberKey` (`Utils/AI/SquadRules.cs`): N switches, Ctrl+N assigns. Update
   `Tests/SquadRulesTests.cs`. Double-tap N jumps the camera to that squad (mounted).
3. **Squad unlocks (OS-D20):** start with 1 squad. Squads unlock **through gameplay events that do not exist yet**
   (owner 2026-12-15: not a tuning threshold). Build only the hook: an unlock request any future gameplay system can raise
   (one squad at a time, capped at 4), a toast on unlock, and a "Unlock squad" button in `DebugResourceMenu` so squad 2
   can be tested now. **No automatic trigger, no warband-size threshold.** Keys and Tab skip locked squads. The unlocked
   count lives where `SquadRules` already reads it (`unlockedSquadCount`, `SquadCommandManager.cs` ~line 161).
4. **Raised units join the active squad** and walk to that squad's current order point, or stay at the caravan if it has
   none (`WorkstationSummonSystem`, `SquadMember`).
5. **B from the seat:** B in the ControlUnits map opens build mode; leaving build mode returns to the seat it was entered
   from (mounted map and camera restored). On foot stays as now.
6. **Build map additions:** hold Shift while clicking keeps placing the same building; right mouse drops the ghost (closes
   build mode for now, until the Phase 2 bar exists to pick another).

Fixtures: `SquadRulesTests` (flip), unlock threshold, raised-unit squad assignment, the mount/dismount E guard (PlayMode,
manual World), build entry from the seat restoring the seat on exit.

## 4. Rules for both leads

- Worktree procedure as in `OpenWorldSlice_P1_Run.md` §1 and §5 (claim, waves of two-file workers, `devloop gate` + `lint`,
  `worktree.py gate --edit-mode`). PlayMode fixtures: write them; the director runs them.
- **No `Debug.LogError` for an expected state** (Error Pause halts the owner's play); no singleton lookups on queries
  holding enableable components (the HUD bug). `Vault/Code/Gotchas.md` gets both if missing.
- Report: commits, gate verdicts, what is unverified, every scene object to wire, and a **"how to see it" line per item**
  (what the director does in Play to check it).

## 5. Director play check (before the owner is told "ready")

In `OpenWorldSlice`, with real input injected (`InputSystem.QueueStateEvent`) and captures in `Vault/Captures/OWS1b/`:
walk to a tree, see the prompt, hold E, see progress and the tree shrink, wood rises; same for a grave, a rock, a trash heap;
B in camp shows the raised camera, the grid and a green/red footprint; place a smelter with enough wood/scrap; hold E at it,
see the hopper fill, the cycle run, scrap pile and collect; mount (E), Tab cycles squads, E leaves, 1 switches, Ctrl+1
assigns, B from the seat and back; drag-select draws the Rive box. Unpause after every MCP screenshot (it leaves Play paused).
