---
title: Controls Guide (on foot, commanding, RTS view)
status: active
created: 2026-12-12
area: design
---

# Controls Guide

The owner handed the control scheme to Claude on 2026-12-12 ("I trust you fully with the controls, just give me a guide"). This is the target layout. [`Verification/PlayerCombat_System.md`](../Verification/PlayerCombat_System.md) Phase 0 rebinds `Assets/Settings/Input/PlayerControls.inputactions` to match it. Everything stays rebindable in Settings → Controls.

**Principles:** the sword, roll and parry are always one press away, even with a gun out. Guns sit on the D-pad / number keys. Commands are a *layer*: hold one button and the face buttons become orders, so you never stop fighting to open a menu. The full RTS command set only exists at the caravan (unchanged).

## On foot: fighting

| Action | Gamepad | Mouse + keyboard |
|---|---|---|
| Move | Left stick | WASD |
| Aim (guns and sword direction) | Right stick (with no stick input, you aim where you're walking) | Mouse: the character faces the cursor |
| Sword: tap = 3-hit combo, hold and release = charged heavy | X | Left mouse |
| Fire gun (rifle: hold to close the lines, release to shoot) | RT | Right mouse |
| Rifle scope (aim with the cursor) | Hold LT, aim with the right stick | Hold Left Ctrl |
| Parry | B | F |
| Roll / dodge | A | Space |
| Reload | RB | R |
| Pistol / Blunderbuss / Rifle | D-pad up / right / left | 1 / 2 / 3 (the mouse wheel stays camera zoom) |
| Reviver | D-pad down (tap) | 4 |
| Bandage or eat food (hold about 1 s; a hit interrupts it) | D-pad down (hold) | H (hold) |
| Interact / pick up | Y (tap) | E |
| Drop held item | Y (hold) | G |
| Throw held rock | RT | Right mouse |
| Sneak | L3 (left stick click) | Shift |

## On foot: commanding your squad

Hold the **command button** (LB / Q). The squad wheel opens and, while you hold the button, these become orders:

| Order | Gamepad (hold LB +) | Mouse + keyboard |
|---|---|---|
| **Attack** what you're aiming at (enemies only, up to the command radius) | X | Z (no need to hold Q) |
| **Regroup** on me (follow) | Y | X (no need to hold Q) |
| **Hold** this spot | B | C (no need to hold Q) |
| Other wheel orders (Return, Gather) | Flick the right stick at the wedge, then release LB | Hold Q, point at the wedge, left-click |
| Previous / next squad | D-pad left / right | Hold Q + 1–4 picks a squad; Tab = next squad |
| Put the zombie you point at in a squad (it must be in none) | — | Hold Q + 1–4 |
| Take the zombie you point at out of its squad | — | Hold Q + 0 |

On foot, only minions inside the ring around you hear an order. Releasing LB closes the wheel and gives you your sword and roll back.

## Menus and world

| Action | Gamepad | Mouse + keyboard |
|---|---|---|
| Coat (inventory) | View/Select (tap) | I |
| Deploy caravan workstation | View/Select (hold) | B |
| Pause menu | Start | Esc |
| Letter | R3 (right stick click) | L |
| Map | — | M |

## At the caravan (RTS view): unchanged, plus named keys

| Action | Gamepad | Mouse + keyboard |
|---|---|---|
| Move camera / cursor / zoom | Left stick / right stick / LB-RB | WASD / mouse / wheel |
| Select (drag for a box) | RT | Left mouse |
| Command (move, attack, gather, interact) | LT | Right mouse |
| Hold position at the clicked spot | Command while holding the Hold modifier (D-pad down) | Shift + right mouse |
| Follow me / Stop / Return to me | Squad wheel (R3) | F / X / R + right mouse (now real, rebindable actions instead of hard-coded keys) |
| Switch to squad 1–4 / assign selection to it | D-pad tap / D-pad hold | 1–4 / Ctrl + 1–4 |
| Take the selection out of its squads | — | Ctrl + 0 |
| Cycle formation | L3 | C |
| Leave the caravan view | B | Tab |

## What changed from the old bindings (for the build)

- Gamepad **B** was "switch controls" (cycle squads on foot). It becomes **Parry**; squads cycle with LB + D-pad.
- Gamepad **RT** was "open coat". It becomes **Fire**; the coat moves to a tap of View/Select (the RTS map already uses Select).
- Gamepad **RB** was bound to both Drop and Aim. It becomes **Reload**; Drop is a hold of Y.
- Gamepad **LT** "Focus" had no code behind it. It becomes the **rifle scope**.
- The old hold-to-aim on right mouse / RB (for throwing rocks) goes: you always aim with the mouse or right stick, and **Fire throws a held rock**.
- D-pad / 1–4 were generic item slots. They become pistol / blunderbuss / rifle / reviver.
