---
title: Verify camp electricity
status: active
created: 2026-12-16
area: code
---

# Camp electricity

Spec and every number: `Specs/CampPower_System.md`. The choices in it are the director's; change freely.

## Play it (`Assets/Scenes/OpenWorldSlice.unity`)

- [ ] Get in the caravan, B, choose **Water Wheel**: red away from the stream, green on the bank
- [ ] Choose **Wire**, click the wheel, a power pole, then the caravan: electricity climbs by 8 a minute
- [ ] **Wind Turbine**: does its speed feel right in calm weather and in a storm?
- [ ] **Wood Generator**: hold E to load it, Shift+E to switch it off, right-click with a zombie selected to have it kept fed
- [ ] **Body Cooler** with bodies in it: "Cold" when wired; without power it counts down and loses bodies
- [ ] Smelter wired: twice as fast. Is that worth building power for?
- [ ] Are 12 m wires and 2-wood poles a good amount of work, or a chore?
- [ ] The stream: is it in a good place, and does it look right?

## Checked in Play by Claude 2026-12-16 (injected mouse and keys)

- Every building placed and wired by clicks; too far and cancel; one grid of 9 buildings. Taking a wire off is only checked by a test.
- The wheel gave 8 a minute and the turbine 5.3; the generator loaded by hand and by an assigned zombie, burned only when needed, stopped when off.
- A full caravan let the battery charge; the battery ran the cooler; an unplugged cooler warmed up and counted down; the smelter drew power only while smelting.

## Known

- Saving: see `verify-camp-saves.md`. The stream is shallow: people walk through it.
