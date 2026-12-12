---
title: Verify — Simulation Tiers + World Interactions
status: active
created: 2026-12-08
area: code
---

## Goal

Watch a town street live at two zoom levels: people keep a daily routine, the far view runs them as a cheap crowd, the street refills itself, a dead shopkeeper's household is replaced, and violence raises a mob. Design: [`SimulationTiers_System.md`](SimulationTiers_System.md). What was built, every place it departs from the plan, and all the numbers: [`SimulationTiers_Build.md`](SimulationTiers_Build.md), section 9.

What was checked when it was built:
- **Compile / lint:** the offline `devloop gate` is clean on every game assembly and on the movement package; `devloop lint` passes.
- **Tests:** 30 new fixtures, 111 tests, each shown failing with its fix broken (two exceptions are named in the build log). Full suites once: PlayMode 278 of 278; EditMode 638 of 639 (the failure is `GroundPlantSetTests`, a terrain test this work does not touch).
- **Driven in Play through `execute_code`, Editor in the background:** tier counts at both zoom levels, a full day on the market street, killing a third of the street, a shopkeeper's death and replacement, a mob at 40, 100 and 150 and its disband.
- **Not run:** anything that needs eyes or a real input device. Every box below is unverified. Standing rule: unseen checks close as accepted unless one is game-breaking.

## Before you start

- [ ] Open **`Assets/Scenes/Sandbox/MarketStreet.unity`** and enter Play. (After a test run the Editor sits on a temporary `InitTestScene…`; reload the scene first.) The first Play after pulling re-imports every subscene; give it a few minutes.
- [ ] A day lasts 4 real minutes here. The scene is rebuilt at any time with **Stitch Punk > Content > Build Market Street Test Scene**.
- [ ] **Stitch Punk > Diagnostics > Toggle Simulation Tier Markers** draws a post above every unit (green Full, yellow Puppet, grey Crowd) and logs the three counts once a second. The posts are debug lines: switch **Gizmos** on in the Game view to see them.
- [ ] The stalls, doors, gates, benches and the table are placeholder cubes; nobody plays a clip at them yet.

## Play checks

### Tiers and zoom
- [ ] At the normal view the people near you are green, further ones yellow. Walk along the street: the green ring moves with you and nobody visibly freezes or snaps when it changes colour.
- [ ] Zoom all the way out: within a couple of seconds everyone goes grey except the story NPC. The crowd still walks, stands at stalls and sits at benches. **Does it still read as a living street from up there?**
- [ ] Zoom back in: the people near you turn green again and carry on, without a visible reset.
- [ ] From the far view, nobody walks through the two long walls behind the stalls and houses.

### The day
- [ ] 07:00: six shopkeepers come out of the house doors and stand at the six stalls, and stay there until 19:00. The same six every day.
- [ ] Around 09:00 to 10:00 the street fills from the doors and gates (about 60 people). **Is the way they appear at doors acceptable, or does it look like a clown car?** (`FillerPopulationSystem` opens one door a second for up to three bodies.)
- [ ] A group of six walks together behind one of them.
- [ ] From 20:00 people walk to a door or a gate and are gone; by midnight the street is nearly empty and the shopkeepers have gone into their own doors.
- [ ] The story NPC cannot be hurt and never leaves.

### Killing and zombifying
- [ ] Kill a dozen townspeople: within an in-game hour or two the street is back to its numbers, with new faces arriving through doors.
- [ ] Kill a shopkeeper **in front of their family**: the relatives within about 8 m turn on you (or run, by bravery) and stay hostile.
- [ ] Zombify a shopkeeper and send it at its own family: they flee flat out, even at full health.
- [ ] That stall then stands empty. Over the next two days the rest of the household leaves one at a time (they vanish at their move-out time; they do not walk to the gate). After two to three days a new household moves in and a new shopkeeper takes the stall.
- [ ] Killing a family member who is not the shopkeeper changes nothing at the stall.

### The camera pulling back in
- [ ] At the far view, let something hit you three times, or shoot you once: the camera eases back to the normal view by itself. Hits on your minions never do it. (No hostile is placed in this scene; a mob, below, is the easy way to get hit.)
- [ ] Now and then, at the far view, a townsperson walks up to you and the camera eases in when they arrive. At most one a minute. **Too often, too rare, or should it be a prompt?** (`talkApproachChancePerScan`, `talkApproachCooldownSeconds`, `pullInOnTalkApproach` on `SimulationTierSettings.asset`.)

### Mobs
- [ ] Kill three people on the street within a few minutes: the people nearby turn into a mob and come for you, and more run in from the doors until there are 40. **Is three kills the right trigger?** (`mobFormsAtOutrage`, `outragePerKill`, `outragePerHit`.)
- [ ] Mob members carry a rock, a torch or a pitchfork (the torch and pitchfork are thin boxes for now). **Do the stand-ins sit in the hand acceptably?** Rock holders throw. A torch hits for 15 and a pitchfork for 20 against 5 for bare fists (`Items/Torch.asset`, `Items/Pitchfork.asset`, `Attacks/Slash.asset`, `Attacks/Stab.asset`). **Are those the right numbers?** Far members are carried on the mob's shared flow field and path alone only for the last 8 m. **Does it read as one body coming at you?** (On this short street the pathfinder keeps trips under 20 m on single paths, so try it from the far end of the street.)
- [ ] Leave the district (80 m from its centre) for 20 seconds, or kill half of them: the mob breaks up, everyone drops their rock and stops being hostile, and the extra people walk out through a gate.
- [ ] Set `mobFullSize` on the `MarketStreet_District` object to 100 or 150 and try again. Measured in the Editor: no frame-time difference between 40 and 150. **What size feels right for a town, and for a city?**

## Open calls for the owner

- **The far view does not make AI cheaper in job time.** Thirteen awareness jobs cost 4.2 ms with 47 brains thinking and 4.5 ms with all 300 off; an empty parallel job still costs about 0.35 ms across 19 workers. What the far view does save is pathing (6.8 ms to 0.05) and the mover (1.15 to 0.53). Making the far view cheap needs the awareness systems to schedule on one thread when few units think. Worth a pass?
- **Brain size is a poor measure of brain cost** (a 3-consideration brain cost 0.75 of a 21-consideration one). The Full budget still weighs brains by size. A measured weight per unit type would be truer.
- **Everyone looks the same.** The citizen has no random design options in these scenes, so a recycled filler cannot come back with a new look, and neither can a new household. The systems ask for the re-roll; the options are missing from the citizen's content.
- **Hero slots are saved now**, but only checked through the save encoder and the load step in tests, not through a real save file. A restored household walks back out of its door with the same id and a re-rolled look.
- **`cameraPullInDamageFractionOfMaxHealth` is 0.2**: three zombie claws or one pistol shot on the player. The caravan (200 health) needs a rifle shot or two pistol shots; it may want its own number.
- The unit layout ratchet logs "root is 5,658 bytes (limit 4,400)" on entering Play. That was already over before this work; the new components add 125 bytes.
