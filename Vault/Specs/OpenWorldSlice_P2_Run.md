---
title: Open-world slice Phase 2 — lever-booth raise bar, faster caravan exits (run spec)
created: 2026-12-15
area: run
status: "Ready to run 2026-12-15. Two tracks in parallel: ows2-bar and ows2-exit."
---

# Open-world slice Phase 2 (run spec)

Design source: `Specs/OpenWorldSlice_System.md` **OS-D23** (raise bar) and **OS-D24** (faster exits), plus OS-D17
(seat controls, built in Phase 1b) and `Design/Controls_OpenWorld_Proposal.md` §3.1–3.2 (wheel rule). Reference image:
`Assets/_Vault/Tasks/References/350px-Game-Corpse_Craft-instructions.png`, top right panel: tall booths side by side,
each with a corpse inside, cost bars underneath and a lever on top. Decisions are settled; do not re-ask them.

## 1. How the run works

Same as `OpenWorldSlice_P1b_Run.md` §1 and §4 (worktree, claim, two-file worker waves, `devloop gate game` + lint,
broker EditMode gate, PlayMode fixtures written for the director to run, no `.unity` edits, no Unity MCP, no
`Debug.LogError` for an expected state, no singleton lookup on a query holding an enableable component). Each lead's
report ends with a **"how to see it" line per item**.

## 2. The seam

The contract between the tracks is the existing `WorkstationSummonRequest` buffer (`Components/Structures/WorkstationComponents.cs`):
the bar appends requests; ows2-exit makes a request turn into a unit leaving the caravan at once.

| Shared file | ows2-bar | ows2-exit |
|---|---|---|
| `PlayerControls.inputactions`, `PlayerInputManager.cs` | owns (RaiseBar on Space, wheel rule) | never |
| `WorkstationMenuUI.cs`, `WorkstationMenu.uxml` | owns (remove the summon buttons) | never |
| `WorkstationSummonSystem.cs`, `CaravanExitSequenceSystem.cs`, `CaravanExitWalkSystem.cs`, `WorkstationMountSystem.cs`, `CaravanAuthoring.cs`, caravan/workstation prefabs | never | owns |
| `ConstGameData.cs` | new `RaiseBar` class after `Seat` | `Caravan` class only |
| `Vault/Code/Gotchas.md`, `Systems.md`, the spec's §6 build log | append only, at the end of a section | same |

## 3a. Track ows2-bar — the lever-booth raise bar (lead: opus)

1. **Input.** ControlUnits map: new `RaiseBar` action on **Space, held** (Space is unbound there since Phase 1b; check
   line ~544 of the inputactions for what Space is bound to now and leave the Player map alone). Polled in
   `PlayerInputManager`, mirrored to an enableable DOTS input component or a static the UI reads, the way Phase 1b
   polled its new actions. **Wheel rule:** while the bar is up the wheel scrolls the bar and does not zoom the camera;
   Ctrl+wheel still zooms.
2. **The bar** (UI Toolkit, `ui-uitk` skill; one presenter, self-spawning like `BuildModeHudPresenter`; uxml/uss under
   `Assets/UI/CampLoop/`). Only while mounted at a workstation. Space held: it **slides up** from the bottom edge; on release
   it **slides down** (USS transition on `translate`, ~0.15 s). The mouse cursor must be free to click it while Space is held.
3. **Booths.** A horizontal row; each booth is a tall card: unit name, the unit's picture standing in the booth
   (placeholder: a portrait or a flat silhouette per unit type is fine; data per unit type, not hard-coded per slot), its
   cost as small resource bars or icons with amounts, and a **lever** on top. Built from the workstation's
   `WorkstationSummonOption` buffer and the unit library's `summonCost` (read how `WorkstationMenuUI` builds its summon
   buttons today, ~lines 325–380, and reuse that data path).
4. **Empty booths.** Pad the row with empty booths (dim, no lever, no click) so it is never shorter than the visible
   width (`ConstGameData.RaiseBar.MINIMUM_BOOTH_COUNT`, start at 8).
5. **Scrolling.** More booths than fit: the row scrolls (wheel while the bar is up, clickable arrow ends, and the
   highlighted booth stays in view). Reopening lands on the last scroll position (OS-D6).
6. **Raise on click.** Clicking an affordable booth plays the **lever pull** (the lever rotates down and springs back,
   ~0.25 s; a small shake of the booth) and appends one `WorkstationSummonRequest`. **Shift+click appends 5** if
   affordable (fewer if not). The unit itself leaving at once is ows2-exit's job.
7. **Can't afford.** Booth greyed, lever does not move, the missing resource named under it ("Need 2 scrap").
   Affordability refreshes live as resources change.
8. **Retire the old buttons:** remove the summon list from `WorkstationMenuUI` / `WorkstationMenu.uxml` (keep the
   menu's other sections).

Fixtures where there is logic: booth list building (options + padding count), Shift+click count against a budget,
the "Need n X" text. The look is judged by the director's captures.

## 3b. Track ows2-exit — instant raises and fast exits (lead: opus)

Read `CaravanExitSequenceSystem` (whole file), `CaravanExitWalkSystem`, `WorkstationSummonSystem` (~lines 60–150),
`WorkstationMountSystem` (~lines 35–70), `CaravanAuthoring` (summon exit fields), and `Vault/Specs` caravan notes
(`Caravan_System.md` CV-Q3, one summon at a time, is superseded by OS-D24).

1. **Instant raise.** A `WorkstationSummonRequest` that is affordable pays and starts the unit's exit **the same frame**:
   no build timer. `WorkstationSummonOption.buildSeconds` stops gating a caravan summon (leave the field for the
   non-caravan workstation or remove it if nothing else reads it; say which in the report). Requests that arrive while
   the caravan is not parked are refused, as today.
2. **Back-to-back exits.** Replace "one `CaravanExitSequence` at a time" with a short **exit line**: each raised unit
   gets its own walker; the doors stay open while any unit is in the line; the next unit starts
   `ConstGameData.Caravan.EXIT_SPACING_SECONDS` (~0.3 s) after the previous one. The smoke-burst style keeps its shake,
   burst and smoke, but its linger no longer blocks the next unit, and its build-up shake shortens.
3. **Faster timings** (authoring defaults and the values on `CaravanSim.prefab` and `Workstation.prefab`): targets from
   OS-D24, a unit on the ground ≤ 0.8 s after the click (door open + walk + hop), the player on the ground ≤ 0.6 s after
   pressing E. Start near: door `openSeconds` 0.25, `walkOutSeconds` 0.35, `hopSeconds` 0.25, smoke `shakeBeforeBurstSeconds`
   0.3. Bump `CaravanAuthoring`'s `BakingVersion`.
4. **Player exit.** The player's dismount walker uses the same fast timings and does not wait on the doors.
5. **Landing spread.** Units leaving back to back must not land on the same point: offset each landing point
   sideways along the tailgate (a few slots), then they walk to their squad's order point (Phase 1b behaviour).

Fixtures (PlayMode, manual World): a request with enough resources creates a walker the same update; three requests
create three walkers spaced by the exit spacing; the doors stay open until the last one lands; unaffordable request
creates nothing; the player's dismount walker uses the fast timings.

## 4. Director play check (before the owner is told "ready")

In `OpenWorldSlice`: mount the caravan, hold Space: the bar slides up with three booths (Zombie, Runner, Brute) and
empty booths after them; wheel scrolls it; release: it slides down. Click Zombie: lever pulls, a zombie is on the ground
in under a second. Shift+click: five leave back to back and land spread out. With too little scrap, the booth is grey and
says what is missing. Press E: the player is on the ground in about half a second. Captures in `Vault/Captures/OWS2/`.
Injected keys need Unity focused (see the memory note): if the director cannot drive input, the owner plays this check.
