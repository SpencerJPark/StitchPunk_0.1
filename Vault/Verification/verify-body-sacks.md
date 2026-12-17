---
title: Verify body sacks
status: active
created: 2026-12-16
area: code
---

# Body sacks

Spec and every choice: `Specs/BodySacks_System.md`. Numbers: `ConstGameData.Gathering` (`BAG_BODY_SECONDS`, `BODY_SACK_*`).

## Play it (`Assets/Scenes/OpenWorldSlice.unity`)

- [ ] Kill somebody: the prompt offers **[E] Bag up** and **[4] Revive**. Is the choice clear?
- [ ] Hold E: is 1.5 s right?
- [ ] E to pick the sack up, walk about. Is 15% slower about right? (`BODY_SACK_CARRY_SPEED_MULTIPLIER`)
- [ ] Try to attack or shoot while carrying: nothing but a reminder. G puts the body down, then you can fight.
- [ ] At the back doors of the caravan, E loads it (3 space)
- [ ] Listen: bagging and loading use the pick-up and landing sounds for now

## Checked in Play by Claude 2026-12-16 (injected keys and mouse, screenshots)

- Killed a citizen with the sword, bagged them, picked up, walked, put down, loaded: bodies 2 to 3.
- While carrying: click and right-click did nothing; E at the caravan's side did nothing but explain; a full caravan refused and the sack stayed on the shoulder. The sword worked again after G.
- A sack lying behind the caravan is picked up, not the work table opened (that was broken at first).
- Revive with 4 cost one round; the zombie, given a gather order by script, brought a sack in.
- F5/F9 with the sack on the shoulder and on the ground. Dying drops it (death set by script).
- Carrying measured 15% slower at the same frame time (2.19 against 2.56-2.59 m/s), and back to full after putting the sack down.
- EditMode 787/787, PlayMode 616/616, with the camp and ground saves merged in; save, load and loading a body played again on that.

## Known

- Gamepad: Y is a tap, so bagging (a hold) does not work there. Harvesting has the same gap. Not played on a gamepad.
- Not played, only coded: putting a body into the body cooler, and into a camp workstation without a caravan.
