---
title: Verify — Camp Loop Phases 1–7
status: active
created: 2026-10-13
updated: 2026-12-14
area: code
---

## Goal

Play the loop: **post up → gather → raise → fight** (Phases 1–5). Gather resources, use the workstation inside the caravan, raise and command squads, send them to gather, then clear a bandit camp. The player can now die and lose. Spec: [`../Specs/CampLoop_System.md`](../Specs/CampLoop_System.md).

Related checks, not repeated here:
- Caravan driving, parking and summon exits: [verify-caravan.md](verify-caravan.md).
- Hearts, parry and bandage: [verify-player-combat.md](verify-player-combat.md).

Every on-screen item below is unverified. The old ticks were for the deleted `CampLoop` scene, so all boxes are reset.

## Before you start

- [ ] Open **`Assets/Scenes/Sandbox/TerrainWorld.unity`**. This scene is gitignored. It lives only on the owner's machine, not in git, so a fresh clone won't have it.
- [ ] **Rebake:** reopen the subscenes once, or just enter Play.
- [ ] The workstation is inside the caravan. You are pinned to an interior mount point, you walk out and hop down on dismount, and the back doors stay open while you are inside. Details are in [verify-caravan.md](verify-caravan.md).
- [ ] Scene contents (checked by GUID grep on 2026-12-14): the `Tree` prefab is placed across the terrain tile subscenes. No `BanditCampAuthoring`, `GuardPostAuthoring`, `CampLootAuthoring` or `CampLoopRulesAuthoring`, no `ScrapPile`, no `Bandit`, and no `Caravan` or `CaravanSim` instance was found in `TerrainWorld.unity` or the tile subscenes it references. Anything below that needs one of these says "needs placing".
- [ ] `PlayerUnit.prefab` references `Prefabs/Buildings/Workstation.prefab`. The caravan replaces it as the station, so it only matters in a scene with no caravan.

## Play checks

**Resources (Phase 1)**
- [ ] The top-left HUD shows Bodies, Wood, Scrap, Electricity, Rounds and Currency.
- [ ] The DebugResourceMenu (OnGUI, on `CampLoopUI`): +10 / −10 changes the HUD, and −10 floors at 0. "Set cap 20" then +10 a few times clamps at 20.
- [ ] Field revive: kill a citizen, use the reviver on the corpse. The zombie rises and Rounds drops by 1.
- [ ] Set Rounds to 0 with the menu and revive again. Nothing rises, the Rounds label flashes red, and the corpse is still targetable.
- [ ] A dead *zombie* cannot be field-revived and costs no round (humans only, CL-D4).
- [ ] Save, change counts, load: the counts come back.

**Workstation (Phase 2, inside the caravan)**
- [ ] Press **B** (gamepad Select). With the caravan as the workstation the console logs "Workstation already deployed; pack it up before deploying another." No ghost appears. (Needs a caravan placed in the scene.)
- [ ] Press **E** (gamepad North) at the caravan: you are pinned to the interior mount point, and the camera and controls switch to Control Units. The Workstation menu appears.
- [ ] **Furnace ON:** about every 5 s, Wood −1 and Electricity +2. Toggling it OFF stops it.
- [ ] **Craft revival round:** Scrap −1, Electricity −1, Rounds +1. With no scrap, Scrap flashes red.
- [ ] **Summon** basic, Brute and Runner:
  - [ ] The cost leaves the HUD immediately, including 1 Body.
  - [ ] The progress bar fills.
  - [ ] The unit leaves through the caravan exit (see [verify-caravan.md](verify-caravan.md)).
  - [ ] It is selectable and obeys move and attack orders.
  - [ ] The Brute is slow and tanky; the Runner is fast and fragile.
- [ ] Summoning with 0 Bodies does nothing, and Bodies flashes.
- [ ] Dismount (button, or the dismount input): you walk out and hop down. The doors stay open while you are inside.
- [ ] **Repair** after some damage: Wood −2, station HP +25. At full HP nothing is spent.
- [ ] Summon models: all three zombie types use MaleCitizen prefab variants (`Prefabs/Units/PlayerZombie.prefab`, `PlayerZombieBrute.prefab`, `PlayerZombieRunner.prefab`) and look like citizens until they get their own art.
- [ ] Units, zombies and the player stay visible while walking in every direction (billboarding).
- [ ] The console is free of `Can't call HasSingleton<CampLoopGameOver>`.
- [ ] **Formations:** a ground move order spreads the selection into a rounded formation about 1.2 m apart. Units expected to arrive first take the front of the circle in the direction of travel. Stragglers take the back.

**Squads and orders (Phase 3)**
- [ ] The squad bar at the top centre shows the squads with member counts. The active squad is highlighted.
- [ ] Mounted (Control Units): **left mouse (gamepad RT) selects and box-selects, right mouse (gamepad LT) commands**.
- [ ] Mounted: **Space** (gamepad North) cycles the active squad up, and gamepad West cycles it down.
- [ ] Mounted: with units selected, a number key **1–4** (D-pad) assigns them to that squad and the squad bar counts update. With nothing selected, or with **left Ctrl** held (AssignSquadModifier), the number switches to that squad and selects its members. A squad above the unlocked count shows "Squad N is locked" (CL-D16, `SquadRules.ResolveNumberKey`).
- [ ] Mounted: **C** (left-stick press) cycles formation. **Q** (middle mouse, right-stick press) opens the quick-command radial.
- [ ] On foot: hold **Q** (middle mouse, gamepad LB). The squad wheel opens. Point at a wedge and release to issue it. The console logs `[Squad] <command> -> N members of squad K`.
- [ ] On foot: while Q is held, **Q + 1..4** picks that squad. Gamepad D-pad left / right picks the previous / next squad.
- [ ] On foot: **Z** (gamepad West) is Attack, **X** (gamepad North) is Regroup (follow), **C** (gamepad East) is Hold. None of them needs Q held.
- [ ] On foot, orders reach only minions inside the ring around you. Mounted, the whole squad obeys.
- [ ] Your aim doesn't spin while the wheel is open on foot, and comes back after.
- [ ] With no active squad, a wheel order shows "No active squad to command". A squad with no one in range shows "No one in squad N is in range". A locked squad shows "Squad N is locked".
- [ ] **Tab** (`SwitchControls`): on foot it cycles to the next squad; mounted it dismounts you from the station (`PlayerInputManager.OnSwitchControls`).
- [ ] **Follow** stays on until another order. The squad keeps its own slots around you as you walk. Any move, attack, interact, stop or return order cancels it.
- [ ] While following, an enemy that comes close to you is attacked. The squad goes back to following once it is dead or has left the area.
- [ ] **Hold** persists. Units stand at their spot and attack enemies within about 5 m, then walk back.
- [ ] New summons join the **active** squad. Field-revived zombies start in no squad.

**Gathering (Phase 4)**
- [ ] Trees: find a placed `Tree` in the terrain (`Prefabs/ResourceNodes/Tree.prefab`, 10 wood each). **Needs placing:** no `ScrapPile` (`Prefabs/ResourceNodes/ScrapPile.prefab`, 8 scrap) is in TerrainWorld yet.
- [ ] With no workstation, a gather order posts "Deploy your workstation first — gatherers need somewhere to deliver". With the caravan present this should not show.
- [ ] Select units and **right-click a tree**. They walk over, harvest for about 3 s, carry 1 wood to the station, and Wood +1 in the HUD. They repeat until the tree is gone, then move to the nearest tree.
- [ ] Same with a scrap pile, giving Scrap. (Needs placing.)
- [ ] **Corpses:** right-click a dead citizen. One unit carries it back for **Bodies +1** and the corpse vanishes. Your own dead minions can't be hauled.
- [ ] The radial **Gather** wedge sends the active squad to the nearest node or corpse. If none is in reach it posts "No resource within reach".
- [ ] Any new order, or Follow/Hold, stops gathering.

**Bandit camp and player death (Phase 5)**
- [ ] **Needs placing:** no BanditCamp in TerrainWorld yet. Place one with `BanditCampAuthoring` first. It uses `Prefabs/Units/Bandit.prefab` (asset `ScriptableObjects/Units/Bandit.asset`, brain `ScriptableObjects/AI/Brains/BanditBrain.asset`), plus `Prefabs/ResourceNodes/BanditLootCrate.prefab` and `BanditStrongbox.prefab`. Also add `CampLoopRulesAuthoring` if the scene lacks it. The checks below assume a camp is placed.
- [ ] Bandits mill around near the camp. Walk your character or minions close and they attack. Lead them far enough away and they break off and walk home.
- [ ] Your zombies treat Bandits as hostile. Self-defence, Follow's "defend me" and Hold all engage them.
- [ ] Before the camp is cleared, the crate and strongbox can't be gathered. After the last bandit dies the console logs `[BanditCamp] Camp cleared — loot unlocked.` and they become haulable. Scrap and Currency go up over several trips.
- [ ] Dead bandits can be field-revived (humans) or hauled for Bodies.
- [ ] **Player hearts:** you have hearts (max 6 half-hearts). Every hit costs one heart. Hearts, parry and bandage are in [verify-player-combat.md](verify-player-combat.md).
- [ ] **Player death:** at 0 hearts the death clip plays and input turns off. After 1.5 s the lose screen appears with "You died" and Restart. (`CampLoopGameOver { PlayerDied }`.) Restart reloads.
- [ ] **A broken caravan is never a loss.** Set the caravan's `Health.healthAmount` to 0 in the Entities inspector. The game continues and no lose screen appears. (`CampLoopGameOverUI` still has a "Your workstation was destroyed" text for the `WorkstationDestroyed` reason. If you ever see it, report it.)

> **2026-12-14, director:** placed in the local, git-ignored `TerrainWorld_Sub.unity`: `RaidSchedule` (defaults: first raid 180 s, then every 240 s), `RivalStation` at (60, 1.5, -14) with ruin `Prefabs/Buildings/RivalStationRuin_Placeholder.prefab`, and a `RivalEngineer` instance at (56, 1, -11) (new assets `ScriptableObjects/Units/RivalEngineer.asset`, `AI/Brains/RivalEngineerBrain.asset` (a copy of the Bandit brain), `Prefabs/Units/RivalEngineer.prefab`, faction Rottens, bravery 0.75 ± 0.35). Checked in Play: all three bake; with the station set to 0 HP the ledger went Bodies 2 → 4 and Scrap 5 → 12 (budget 7.1 floored), the station mesh hid and the ruin appeared, and the engineer resolved. Captures in `Vault/Captures/CampLoop_2026-12-14/`. Owner still to play the checks below by hand.

**Raid on the station (Phase 6)** (code proven by fixtures at `075d2a73`; the checks below are unplayed. Owner first: place a `RaidScheduleAuthoring` in a scene and rebake, since `WorkstationAuthoring` is at baker version 4.)
- [ ] **Needs placing:** add an empty GameObject with `RaidScheduleAuthoring` to the subscene that holds the caravan (it uses the Phase 5 `Prefabs/Units/Bandit.prefab`, which must be in `_UnitLibrary`). For a quick test set `firstRaidDelaySeconds` to 10 and `secondsBetweenRaids` to 30. **Rebake:** `WorkstationAuthoring`'s baker version went up (new `StructureHitRadius`), so reopen the caravan's subscene or enter Play.
- [ ] With the caravan posted up, after `firstRaidDelaySeconds` the console logs `[Raid] 4 raiders spawned.` and four Bandits appear together about 40 m from the caravan (`spawnDistanceMetres`). The next wave comes from a different side.
- [ ] The raiders walk to the caravan, stop at its side (not stuck pushing into its body; tune `WorkstationAuthoring.meleeHitRadiusMetres`, default 3.5, if they stop short or push), and swing at it. In the Entities window the caravan's `Health.healthAmount` goes down per hit.
- [ ] Raiders ignore you and your minions unless you come within 4 m of one (`raiderDefendWithinMetres`); then that raider fights back.
- [ ] At 0 HP the caravan breaks (`CaravanBroken` on, slumped body, broken smoke) and **no lose screen appears** (CV-D13, PC-D4). `Health.healthAmount` stays at 0, never negative. The raiders then attack you and your minions like any bandit.
- [ ] While the caravan is broken, or while no station exists (driving off does not count: the caravan is still your station), no new raid comes. Repair it with wood and the countdown resumes.
- [ ] Dead raiders can be field-revived or hauled for Bodies, like camp bandits.
- [ ] Saved (pbc-cl8): see "Rival payoff, ruin and saved raids" below.

**Rival engineer (Phase 7)** (code proven by fixtures, see the spec's §13; the checks below are unplayed. Owner first: the rival station, its zombie type and an engineer unit must be placed, and two of them need assets that do not exist yet.)
- [ ] **Needs placing:** in the subscene that holds the caravan, add a GameObject with `RivalWorkstationAuthoring`, a placeholder mesh and a physics collider (the right-click order ray must hit it), about 60 m or more from where you post up. Its `zombieUnitType` (default `MaleRotter`) must be in `_UnitLibrary` with a brain that has an attack. For a quick test set `firstWaveDelaySeconds` to 10, `secondsBetweenWaves` to 30 and `startingBudget` to 6.
- [ ] **Needs an engineer unit (asset not made):** no human Rottens unit exists. Make one (for example a `RivalEngineer` UnitSO on the citizen body, faction Rottens so its zombies leave it alone, a brain with Flee and one attack), place an instance next to the rival station, and give it `RivalEngineerAuthoring` (Rival Station = the station) and `GuardPostAuthoring` (Camp = the station) so it stays home. Bravery decides its choice when the station falls: under 0.65 it flees, 0.65 or more it fights. Make two copies, one each way, to see both.
- [ ] With the caravan posted up, after `firstWaveDelaySeconds` the console logs `[Raid] 3 raiders spawned.` and three zombies appear in a row at the rival station (its `summonSpawnPoint`, default 2 m in front). They walk to the caravan and swing at it; its `Health.healthAmount` goes down. They ignore you and your minions unless you come within 4 m (`zombieDefendWithinMetres`).
- [ ] The budget limits waves: in the Entities window, the rival station's `RivalWorkstation.budget` drops by `zombieCost` per zombie and climbs back at `budgetPerSecond` up to `budgetCap`. With the budget short, a wave sends fewer zombies; with nothing left, the wave waits (`secondsUntilNextWave` sits at 0) and goes out as soon as one zombie is affordable.
- [ ] While the caravan is broken, or no station exists, no rival wave comes (the budget still refills).
- [ ] Select minions, right-click the rival station: they attack it (console `[MinionOrder] Unit … -> Attack …`) and its `Health.healthAmount` goes down. Right-clicking your own caravan does not order an attack.
- [ ] At 0 HP the rival station sends no more waves (the reward and ruin are checked in the next section; no lose screen). With AI logging on, the engineer logs `[RivalEngineer] Entity … lost its station: flee 1` or `flee 0`. A coward runs from you; a brave one walks to you and attacks. Either can be killed. Neither walks back to the ruin.
- [ ] Saved (pbc-cl8): see the next section.

**Rival payoff, ruin and saved raids (pbc-cl8)** (code proven by fixtures `RivalStationPayoffSystemTests` and `RaidAndRivalSaveRoundTripTests`, see the spec's §13; unplayed. Owner first: **rebake**, since `RivalWorkstationAuthoring` went to baker version 2; the director sets a placeholder prefab in the station's new `ruinPrefab` field.)
- [ ] **Reward:** note your ledger (HUD, or the ledger holder's `ResourceStack` in the Entities window: the caravan once linked, else the Player). Read the rival station's `RivalWorkstation.budget` just before its last hit. When it reaches 0 HP, ScrapMetal goes up by that budget rounded down and Corpse by `corpseReward` (default 2), once. `RivalStationPayoff.rewardPaid` turns 1. Keep hitting the station or wait a minute: nothing more is paid.
- [ ] **Ruin:** at the same moment one copy of `ruinPrefab` appears at the station's position and facing (`RivalStationPayoff.ruinSpawned` 1, `spawnedRuin` set). Only one, however long you wait. The station's own mesh disappears at the same moment (placeholder for the break animation); with `ruinPrefab` empty it stays. With `ruinPrefab` empty nothing appears and the reward is still paid.
- [ ] **Raid saved:** with a `RaidScheduleAuthoring` placed and the caravan posted up, wait until the raid countdown is partway (Entities window, `RaidSchedule.secondsUntilNextRaid`, say 40 left), press **F5** (quicksave), wait 20 s, press **F9** (quickload): the countdown is back near 40 and `wavesLaunched` is what it was, and the next wave comes from the side it would have (the side steps with `wavesLaunched`). Raiders already walking are not saved.
- [ ] **Rival saved:** with the rival standing, note `RivalWorkstation.budget`, `secondsUntilNextWave`, `wavesLaunched` and its `Health.healthAmount` after some damage; F5, wait, F9: all four come back.
- [ ] **Fallen rival saved:** destroy the rival, note the ledger and the engineer's choice (the AI log line `flee 1` / `flee 0`), F5. Quit to title, Continue: the station is at 0 HP, sends no waves, the ruin is there again (one), the ledger is not paid a second time, and the engineer keeps its choice (flees or fights, does not walk home).
- [ ] **Load back to before the fall:** F5 with the rival standing, destroy it (ruin appears, reward paid), F9: the station is standing and visible again with its saved HP, the ruin is gone, the ledger is back to the saved amounts, and destroying it again pays and lays the ruin again.

## Feel questions (your call)

- [ ] Do the starting numbers feel right (5 summons' worth of scrap, 3 rounds)?
- Answered (CL-D16, D18): a number assigns the selection to a squad, and quick commands moved to a radial.
- Answered (CL-D19): mouse buttons swapped. Left selects, right commands.

## Known gaps (by design or deferred)

- Raids (Phase 6) and the rival engineer (Phase 7) are built in code but not placed in any scene.
- Destroying the rival station pays ScrapMetal and Corpse and leaves a ruin (Q-RW, pbc-cl8); the engineer cannot be recruited (owner: no recruit). The station's mesh is simply hidden when the ruin appears; the final version is a break animation (owner, 2026-12-14).
- Saved raid and rival state (pbc-cl8) covers the countdowns, budget, station HP, reward-paid flag and the engineer's choice. Raiders and rival zombies already walking are not saved, the engineer's own death is not saved (a killed engineer is back after quitting to title), and an engineer that broke off does not get its `GuardPost` leash back after a quickload to before the fall.
- Player knockout is gone, replaced by hearts and death (PC-D4, commit 37f8f4b9).
- No TerrainWorld camp, scrap pile or caravan placed yet (see Before you start).
- Workstation state save: no `IPersist` component on any workstation type was found in `Assets/_Scripts` (the `IPersist` types live in Player, Population, Resource and Save components). The old "workstation not saved" line is treated as unconfirmed, so check by saving and loading.
