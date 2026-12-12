---
title: Verify Player Combat
status: awaiting play-test
created: 2026-12-12
area: Player, Combat
---

## Goal
Confirm the Player Combat build (spec: [PlayerCombat_System.md](PlayerCombat_System.md), commits `fac61e15` … `347cf7f0`) plays as designed. Unity MCP was down for the whole build: everything passed the offline `devloop.py gate game` and lint, and two read-only reviews per phase, but **nothing has been compiled by the Editor, Burst-checked, baked, tested or played yet.** Controls: [Controls_Guide.md](../Design/Controls_Guide.md).

## Setup (once, in the Editor)
- [x] Let the Editor recompile; `Console` shows no `error CS`/`BC####`. Commit any `.meta` files Unity generated for new scripts. (2026-12-12, `b237d080`)
- [x] Run **Stitch Punk > Content > Player Combat > Create Attack And Item Assets**. Its log line reports the eight sword/gun AttackSOs, `Bread.asset` fixed, `Blunderbuss.asset` created and added to `_ItemLibrary`, player gun fields set on 3 items, and `PlayerUnit.prefab` health set to 6.
- [x] Rebake: reopen the subscenes (or enter Play). (2026-12-12: forced reimport of every subscene in `TerrainWorld`, no baker errors. Other scenes rebake by themselves on first open, because the baker versions were bumped.) Bumped bakers: `PlayerControllerAuthoring` 5, `HealthAuthoring` 2, `AttackLibraryAuthoring` 2, `WorkstationAuthoring` 3, `ItemLibraryBakingSystem` 3.
- [x] Test Runner, EditMode: `PlayerCombatRulesTests` all pass. (15/15, 2026-12-12)

## Scene: `Scenes/Sandbox/_BigWorld.unity` (combat arena on the spawn tile)
Built 2026-12-12 (the scene files are git-ignored, local only). The player and caravan spawn at x = -25. The bandit camp is at x = +25: five bandits, one with a pistol and one with a rifle. 46 of the 62 trees on Tile_0_0 were removed from the middle. The PlayerUnit instance turns on the debug start kit: all three guns, 30 of each ammo, 3 bandages, 20 corpses, 30 scrap and 30 electricity, held in the caravan ledger. Backups of the three scene files from before the edit: the session scratchpad `bigworld_backup_*`.

Other scenes with the player: `Scenes/CampLoop.unity` no longer exists. The player is placed in the subscenes of `TerrainWorld`, `_BigWorld`, `TestArea`, `MarketStreet`, `RandomWorld`, `BiomeWorld` and `GrassSandbox`.

### Checkpoint 1: hit feel and the sword
- [ ] Hit a bandit with the sword (X / left click): white flash, tiny freeze, small push, light shake.
- [ ] Tap three times: a 3-hit combo, and the third hit lands harder. Hold and release: the heavy (the player glows when the charge is full).
- [ ] Swing at empty air: it still swings. Swing beside your own zombie: it gets hit (friendly fire).
- [ ] Watch two armies fight: flash and push only, no freezes, no shake.

### Checkpoint 2: hearts, parry, death, healing
- [ ] Three hearts on the HUD. Each hit takes exactly one, and the player and the hearts blink for about a second (no damage during the blink).
- [ ] Bandits flash white before a melee swing (red for an unparryable swing).
- [ ] Parry on the flash (B / F): clang, freeze, the bandit staggers about 0.9 s and doesn't hit; nearby on-foot zombies of your active squad attack it.
- [ ] Parry a bandit's bullet from the front: it flies back at the shooter.
- [ ] Reach 0 hearts: death clip, then "You died" with Restart about 1.5 s later. A broken caravan alone never ends the game.
- [ ] Pick up a MedKit (it becomes a Bandage), then hold D-pad down / H: slowed for 1 s, then +1 heart. Getting hit, rolling or swinging cancels it without spending it.
- [ ] Eat food: +1 heart. Rest at the caravan (Rest button in the workstation menu): full hearts.

### Checkpoint 3: guns and ammo
- [ ] Debug menu: **Grant arsenal + 30 of each ammo**. D-pad up / 1, right / 2 and left / 3 equip the pistol, blunderbuss and rifle. Pressing the equipped slot again holsters it.
- [ ] Pistol: rapid taps; it reloads after 6 (R or auto). Blunderbuss: a point-blank spray that also hits your own zombie in the cone.
- [ ] Rifle: hold fire and two dotted lines close. Release on a bandit when they turn solid for the power shot, which one-shots a basic bandit.
- [ ] Hold LT / Left Ctrl to scope: the camera slides toward the cursor, a reticle shows, the player slows. Click a far target: a straight, accurate shot.
- [ ] Run out of reserve: a dry click. Craft ammo at the caravan (three buttons; 1 scrap each).
- [ ] Mounted at the workstation or driving: guns don't fire.

### Checkpoint 4: on-foot orders
- [ ] Hold LB / Q: the radial opens. LB + X (or Z) aimed at a bandit: the squad charges it, a red ring marks it, and one grunt confirms.
- [ ] LB + Y (X) regroups; LB + B (C) holds; LB + D-pad (Q + 1–4, Tab) switches squads.
- [ ] An order with nobody in range shows a toast at the bottom of the screen.
- [ ] Mounted RTS move order: a destination marker appears and hides when the squad arrives.

## Known risks to watch
- The scope slow multiplies and divides `moveSpeed`. Anything that writes an absolute speed while scoped (mounting, a load) could leave the speed wrong.
- A staggered unit whose new behaviour issues a path on the same frame it was chosen could still step (StaggerSystem resets the state instead of re-interrupting).
- Ammo crafting reads scrap without pending spends, so two crafts in one frame could over-grant.
