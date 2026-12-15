---
title: Partly built cleanup (run spec)
created: 2026-12-14
area: run
status: Wave 1 merged 2026-12-14 (pbc-docs, pbc-zc, pbc-cl, pbc-tc; trunk `4771ec26`), T9 suites recorded. Wave 2 first pass merged 2026-12-14 (pbc-mt Phase 4 closed, pbc-rh4, pbc-cl67 Phase 6, pbc-bw; trunk `16303464`). Wave 2 second pass merged 2026-12-14 (pbc-cl7, pbc-tc7), then the §5b items: pbc-sea and pbc-cl8 merged, big world rebuilt, proof 5.1 PASS, scene setup done (trunk `eacc7e6a`). Still owed: pbc-mt Phase 6 (running as pbc-mt6a/b/c, then the owner's benchmark). pbc-zc4 dropped.
---

# Partly built cleanup (run spec)

One run that finishes the leftover work of every spec that was found partly built on 2026-12-14. The triage that produced this
list checked each spec's status line against the code; those corrected status lines are the starting state, so read them, not
older notes.

Source specs (each keeps its own detail; this file only cuts and orders the work):

| Source spec | State on 2026-12-14 |
|---|---|
| `Specs/TravellingCaravans_System.md` | Phases 0–4 and 6 built, Phase 5 half built, Phase 7 not built |
| `Specs/CampLoop_System.md` | Phases 0–5 built, verify file stale, Phases 6–7 not built |
| `Specs/ZombieConversion_System.md` | Phase 1 built, Phase 4 waits on §9.4 |
| `Specs/RagdollTuning_System.md` | T0–T3 built, T8 docs and T9 suites outstanding |
| `Specs/CharacterRigHardening_System.md` | Items 2, 3, 5, 6 built; item 1 not done; item 4 undecided |
| `Verification/AnimationToolkitMigration_System.md` | Code complete; stale comments and a verify file left |
| `Specs/BigWorldTest_System.md` | Phase 0 done; Phases 1, 2, 5, 6 wait on BW-Q1 and BW-Q4 |
| `Specs/MainThreadFrameTime_System.md` | Phases 0, 1, 3 kept; Phases 4 and 6 wait on a worth-it call |

## 1. How the run works

- Run it with **`/worktree-run`**. Each track in section 3 or 5 is one spec-lead in its own git worktree. The spec id is the
  track id (`pbc-tc`, `pbc-cl` and so on) and the spec path is this file; the lead reads only its own track row and the source
  spec sections that row names.
- **Models are already chosen**, so the skill's model questions are answered by the table: the lead model is in the Lead column,
  and workers are always `sonnet`. Opus leads the tracks that add systems or need design judgment; Sonnet leads the tracks that
  are fixtures and docs. `Explore` with `model: haiku` is fine for greps and inventories.
- Leads follow `.claude/agents/spec-lead.md`, CLAUDE.md's brief checklist and `Vault/Code/RULES.md`. On top of that, for this run:
  - Before editing a folder, read its `Vault/Code/` note. After adding a system or solving a non-obvious problem, update it.
  - Every `.cs` change passes `python Tools/devloop/devloop.py gate <assembly>` and `devloop.py lint` before the lead asks for a gate.
  - Fixtures are PlayMode with a manual `World`, and each one must fail when the fix is reverted, or it is deleted (CLAUDE.md, Tests).
  - New systems go in `SystemGroups.cs` order with `[UpdateInGroup]`; no per-system scene gating.
  - When a track finishes, the lead rewrites the source spec's status line and appends to its build log.
  - A lead **stops** at anything that needs the owner's eyes or an owner decision and reports it; it does not pick a default
    that this file does not already give.
- Editor gates go through the Worktree Toolkit broker, one at a time, since there is one Editor. No agent calls Unity MCP.
- Nothing merges without the owner's word (`worktree-run`, Never).

## 2. Preflight (director, before spawning)

1. `python Packages/com.worktreetoolkit/Tools~/worktree.py doctor --json` must show no stage blockers. On 2026-12-14 it showed:
   - The 2026-12-14 triage edits in `Vault/` (uncommitted). Commit them first, Vault paths only.
   - The owner's own work: `Assets/Lucas/` (staged) and six materials under `Assets/Materials/Objects/` (modified). **Ask the owner**
     whether to commit, stash or leave these. Do not commit or discard them unasked.
2. Broker alive and hooks installed (both true on 2026-12-14).
3. The Editor is open on the stage with a clean console.

## 3. Wave 1: tracks that need no owner input (run in parallel)

| Track | Lead | Work | Source sections | Done when |
|---|---|---|---|---|
| **pbc-tc** Caravans far world | opus | **TC-1** Save and load: `TravellingCaravanSnapshot` as a fixed list (IPersist holds no buffers or entities), registered with the save layer, restored on load. **TC-2** Population upkeep: keep the far-wagon count in the owner's 5–10 band (§0 answer 6) by spawning and retiring off-screen wagons. **TC-3** Cargo restock at town stops (§0 answer 5). **TC-4** Tick NC-Q1, Q2 and Q4 in §9 against the §0 answers (docs). | TravellingCaravans §0, §4, §5, §7 Phase 5, §9; `Verification/SaveAndTitle_System.md` §10 for how the progress layer saves | Fixtures: a snapshot round-trips N caravans with their cargo and itinerary position; upkeep holds the band when wagons are destroyed; restock refills an emptied wagon at a town stop. Gate green. |
| **pbc-cl** Camp Loop truth | opus | **CL-1** The two missing Phase 5 fixtures: clearing a camp, and the player knockout. **CL-2** Rewrite `Verification/verify-camp-loop.md` for the station inside the caravan and `TerrainWorld.unity` (the CampLoop scenes were deleted in `4d6c660b`); add checks for Phases 3–5, which have none. **CL-3** Mark the two Phase 3 ← DECISION items in §8 as settled by `5812fc85` (record what that commit chose: its message says number-key assignment and a Space/Tab squad swap). | CampLoop §8, §10, §13; `BanditCampSystem.cs`, `BanditCampSystemTests.cs` | Both fixtures fail on revert. The verify file names only scenes and keys that exist. |
| **pbc-zc** Zombie fixture | sonnet | **ZC-1** A PlayMode fixture for `ZombifySystem`: target resolution and the in-flight design-swap defer. | ZombieConversion §5, §10, §11 | Fails on revert. Gate green. |
| **pbc-docs** Animation and rig truth pass | sonnet | **AM-1** Fix the stale `Ragdoll2D` comments in `DeathSystem.cs`, `CharacterRigAuthoring.cs`, `PartEnums.cs` (also the dropped `RagdollJoint` flag note), `DesignApplySystem.cs`. **AM-2** Check `DOTSTestScene.unity` for a leftover `AnimationLibraryAuthoring` (report it; do not edit the scene). **AM-3** Write `Verification/verify-animationtoolkitmigration.md` from AnimationToolkitMigration §10. **RT-1** Ragdoll T8 docs truth pass (`CorpseCellSystem.cs` header, mark `verify-ragdoll2d.md` superseded, the ragdoll lines in `Gotchas.md` and `Systems_Animation.md`). **RH-1** Rig Hardening item 1: rewrite `Verification/verify-characterrig.md` for the tag-driven `PartTagRange` / `CharacterPalette` model, and confirm items 2, 3, 5, 6 exist in code. | AnimationToolkitMigration §10; RagdollTuning §5 T8; CharacterRigHardening §2 | Comments only in `.cs` files (gate still run). Every check in the new or rewritten verify files names a scene, key or field that exists. |

**After Wave 1 merges, the director** runs the Ragdoll T9 full suites (EditMode and PlayMode through Unity MCP) and records the
counts in RagdollTuning §7. T5 re-sample (does a corpse reach `Sleeping` now that the toolkit has `maxAwakeSeconds`?) is a Play-mode
read the director can do through Unity MCP with the Editor unfocused (CLAUDE.md, Environment); record the result in RagdollTuning §7.

### Where tracks can collide

- `SystemGroups.cs`: pbc-tc adds systems. If another track also touches it, merge pbc-tc first and rebase the other.
- The save layer (`Systems/SaveSystemGroup/`, `PersistRegistry.cs`): pbc-tc only.
- `Vault/Code/Gotchas.md` and `Systems_Animation.md`: pbc-docs only. Other tracks add their notes to their own folder's note.
- Merge order: pbc-docs, pbc-zc, pbc-cl, pbc-tc (smallest first, so the big one rebases once).

## 4. Wave 2: tracks that start only after the owner answers section 5

| Track | Lead | Work | Blocked on |
|---|---|---|---|
| **pbc-cl67** Raid and rival engineer | opus | CampLoop Phase 6 (timed raid on the caravan's station; the station takes damage) and Phase 7 (enemy workstation with an AI summon loop; destroying it sends its engineer into Flee or Fight). Sketch in CampLoop §8. Needs a verify section and fixtures per phase. | Q-CL |
| **pbc-zc4** Bite conversion | opus | ZombieConversion Phase 4 per the owner's §9.4 answer, without breaking the corpse-revive path. | Q-ZC |
| **pbc-bw** World edge | opus | BigWorldTest Phases 1 and 2: world shape, `TerrainWorldBounds`, sea, backdrop or island coast, camera limit, `BigWorldEdgeProbe` and proof 5.1. | Q-BW1, Q-BW4 |
| **pbc-tc7** Caravans in a real world | opus | TravellingCaravans Phase 7, plus a reader for `CaravanItineraryOverride` or its removal. | Q-TC |
| **pbc-rh4** Part id variants | sonnet | CharacterRigHardening item 4. | Q-RH |
| **pbc-mt** Frame time leftovers | sonnet | MainThreadFrameTime Phase 4, then Phase 6 in batches of about 16 systems. Phase 6 touches almost every system file, so it runs **alone, after every other track has merged**. Each phase is kept only if the owner's benchmark moves. | Q-MT |

## 5. Owner questions (answer inline; a track starts when its box is ticked)

- [x] **Q-CL** Camp Loop Phases 6–7 (raid on your station, rival engineer): build them, or drop them now that caravans, trade
      and bandit caravans exist? *If built, Phase 6 first.* **Owner, 2026-12-14: build both, Phase 6 then Phase 7.**
- [x] **Q-ZC** (ZombieConversion §9.4) Does a zombie's killing blow convert the victim on the spot, or do kills stay on the
      corpse-revive path? ZombieConversion §11 explains how the two paths collide. **Owner, 2026-12-14: keep corpse revive.
      Bite conversion is dropped, so pbc-zc4 does not run.**
- [x] **Q-BW1** (BW-Q1) How far may the camera pull out and tilt at the extreme? *Default: today's rig, as measured in BigWorldTest §9.*
      **Owner, 2026-12-14: today's rig.**
- [x] **Q-BW4** (BW-Q4) Horizon as a ridge with a painted backdrop (BW-D5), or an island with sea all round?
      **Owner, 2026-12-14: ridge plus backdrop (BW-D5).**
- [x] **Q-TC** Caravans Phase 7: put them in `RandomWorld` or in the big world? And should `CaravanItineraryOverride` get a
      reader (scripted routes) or be removed? **Owner, 2026-12-14: the big world, so pbc-tc7 starts after pbc-bw merges.
      On the override, the owner asked the director to find out what it is for first.** Director's finding: NC-D14 made it the
      one entry point through which other features steer a wagon ("enable on a wagon to send it somewhere"). The future user
      is the mission system (Roadmap M2-1, "escort this cart"), which has no spec yet. It is already baked onto every wagon,
      so removing it changes the archetype now and adding it back later changes it again. Director's call (owner may
      reverse): **keep it, and pbc-tc7 adds the small reader `CaravanItinerarySystem` was specced with** (an enabled
      override replaces the next-zone pick, then disables itself), plus a fixture.
- [x] **Q-RH** (CharacterRigHardening item 4) What happens to the gendered `UnitPartId` values (`MaleHead` and the rest)? Decide
      together with Direction_System §2. **Owner, 2026-12-14: option (b). The enum becomes body-slot shaped (`Head`,
      `Torso`, …) and `PartDefinitionSO` gets a variant field.**
- [x] **Q-MT** Frame time Phases 4 and 6: worth doing? The ledger says the remaining frame cost is per-unit job work, which
      neither phase targets. *If no: mark Phases 2, 4, 5, 6 dead and archive the spec.* **Owner, 2026-12-14: yes, run them.
      Each phase is kept only if the benchmark moves; Phase 6 still runs alone, last.**

### 5b. Wave 2 owner items (asked by the director, answered 2026-12-14)

- [x] **Q-RW** Destroying the rival station: **resource drop and a ruin left behind** (no engineer recruit). Director's numbers (owner may change): ScrapMetal equal to the station's remaining summon budget (floored) plus Corpse = an authoring field, default 2, paid once into the player ledger. Ruin: an authoring prefab field instantiated at the station; null means nothing; placeholder art is the director's.
- [x] **Q-SV** Raid and rival state: **save them now.** Snapshot size limit: GameData measured 13,296 of 16,320 bytes in Play on 2026-12-14 (after `41c3643f` moved the save mirrors off the Player), so a snapshot on GameData stays under 2 KB (FixedList2048Bytes or smaller); otherwise it gets its own save entity.
- [x] **Q-SEA** Sea floor: **a nav wall.** In a world that bakes its edge, ground below sea level is deep water in the nav bake, for units, the player and caravans. `CaravanWorldEdgeGuard` stays.
- [x] **Q-TREE** Trees in the shallow sea: **the builder skips trees and props below sea level** (needs a big world rebuild).
- [x] **Q-CLIFF** Bare cliff beyond the north ridge: **left for the sea and backdrop art pass.**
- [x] **Q-VAR** `PartVariant`: **left unread** until character variety work needs it.
- [x] **Q-SCENE** Scene setup (`RaidScheduleAuthoring`, rival station, Rottens engineer UnitSO and instance, rebakes of PartLibraryBakingSystem v2, WorkstationAuthoring v4, TerrainWorldAuthoring v2): **the director does it** through Unity and sends captures for the owner to check.
- Order: pbc-cl8 and pbc-sea in parallel, the director's scene setup and big world jobs meanwhile and after pbc-sea merges, then pbc-mt Phase 6 alone, last.

| Track | Lead | Scope | Done when |
|---|---|---|---|
| **pbc-cl8** Rival payoff and saved raids | opus | CL8-1 reward and CL8-2 ruin per Q-RW, on the station's destruction, once. CL8-3 save and restore the Phase 6 raid state and the Phase 7 rival state (budget, countdown, engineer's choice) per Q-SV, matched to the baked station on load. | Fixtures: reward paid once with the right amounts; ruin spawned (and not when null); a snapshot round-trips raid and rival state. Each fails on revert. Gate green. |
| **pbc-sea** Sea as a nav wall | opus | SEA-1 nav cells whose ground is below `TerrainWorldBounds.seaLevelMetres` bake as deep water (Q-SEA). SEA-2 the big world builder skips trees and props below sea level (Q-TREE). | Fixtures: a below-sea cell is blocked and an above-sea cell is not; the planting filter rejects a below-sea point. Each fails on revert. Gate green. |

## 6. Wave 3: the owner's play pass

Not agent work. When Waves 1 and 2 have merged, these verify files hold everything that needs the owner's eyes, in a suggested order:

1. `verify-save-and-title.md` (0 of 18)
2. `verify-camp-loop.md` (rewritten by pbc-cl)
3. `verify-zombieconversion.md` (0 of 19)
4. `verify-animationtoolkitmigration.md` (written by pbc-docs)
5. `verify-directionsetspanel.md` (plus DirectionFacing's six-direction art proof)
6. RagdollTuning T4, T6, T7, T10 (tuning and sign-off; check the target rig first, since the MaleCitizen profile was removed in `da3a2ed0`)
7. TravellingCaravans §8 (becomes `verify-travelling-caravans.md`) and NC-Q5, the frame cost with six wagons driving

## 7. Done when

- Every Wave 1 track has merged with its gate green and its source spec's status line rewritten.
- Every section 5 question is answered, and each Wave 2 track has merged or been dropped by that answer.
- Each source spec has moved to `Verification/` (only play-test left) or `Archive/Specs/` (nothing left), per `Specs/README.md`.
- This file moves to `Archive/Specs/` with a one-line result in its status.

## 8. Log

- 2026-12-14: written from the triage of ten partly built specs (eight read-only audits). Save, DirectionFacing and
  AnimationToolkitMigration moved to `Verification/`; FrameTimePass2 and FrameTimePass3 archived.
- 2026-12-14: Wave 1 run from a session outside the repo, so leads were stand-in agents in worktrees made with `hook-create` (Library junctioned per WorktreeToolkit trap 28). The broker refuses PlayMode, so the director hand-gated every fixture and its revert-to-fail with Burst off. Merged in order: pbc-docs, pbc-zc (5 tests), pbc-cl (5 new + 4 existing), pbc-tc (9). Owner: the PlayerDeathSystem fixture stands in for the removed knockout; TerrainWorld placement deferred. Left open: pbc-docs baking-version lint false positive (`[BakingVersion]` not bumped, comments only); pbc-tc asks whether restock should cover city parking too (built: town and city). T9: EditMode 1660/1663, PlayMode 605/611, all failures predate the run. T5 re-sample not done.
- 2026-12-14: owner answered section 5. Wave 2 plan: pbc-cl67, pbc-bw, pbc-rh4 and pbc-mt Phase 4 in parallel; pbc-tc7 after pbc-bw merges; pbc-mt Phase 6 alone, last. pbc-zc4 dropped (corpse revive stays). `CaravanItineraryOverride` kept and gets a reader (director's call after the owner asked what it is for).
- 2026-12-14: Wave 2 first pass, same hand-gate setup as Wave 1. pbc-mt: Phase 4 already built by `dedf0aa8` (TerrainSpawnSystem early-out); owner dropped the GameManager rebuild-on-change half (under 0.2 ms in the audit); docs only. pbc-rh4: `UnitPartId` members renamed to body slots in place (integers unchanged), `PartVariant` on `UnitPartSO` and baked into `PartDef` (needs rebake); PartIdentityTests 2/2, mutant fails both. pbc-cl67: Phase 6 raid and structure damage intake (`StructureHitRadius`, raid wave/spawn/target systems), 10/10, two mutants cover every test, full PlayMode on the branch showed no new failures; Phase 7 not started (lead hit its turn cap), needs a fresh lead. pbc-bw: coast falloff, north ridge, `TerrainWorldBounds`, placeholder sea and backdrop, `StrategicRigDriver` focus limit, `BigWorldBuilder`, `BigWorldEdgeProbe`; 22/22, four mutants cover every new test. Merged mt, rh4, cl67, bw; trunk offline gate 12 assemblies 0 errors; Editor suites on trunk: PlayMode 615/621, EditMode 1675/1678, all failures the known pre-existing ones. Owner items: place a `RaidScheduleAuthoring` and rebake to play the raid; sea and backdrop art; whether the sea floor becomes a nav wall (pbc-tc7 routes must stay on land meanwhile).
- 2026-12-14: Wave 2 second pass; director handed over to a new session at the repo root. Owner merged pbc-cl7 (CampLoop Phase 7, rival station; gated by the first director: 13/13 plus Phase 6 10/10, mutants fail as expected) and pbc-tc7 (TravellingCaravans Phase 7: `CaravanWorldEdgeGuard` keeps stop zones and the road graph on land in a world with an edge, `BigWorldBuilder` runs the caravan setup, `CaravanItinerarySystem` reads `CaravanItineraryOverride`; edge guard 7/7, override 3/3, mutants `da662bd3` and `92a70a9b` failed every new test). Trunk `c1564adf`: offline gate 12 assemblies 0 errors; Editor suites with Burst on: PlayMode 631/637, EditMode 1682/1685, all failures the known pre-existing ones. Worktrees lead-pbc-cl7 and lead-pbc-tc7 removed. Owner items added: raid and rival state are not saved; the caravan setup has not been run in `_BigWorld` (no capture yet).
- 2026-12-14: §5b items. pbc-sea (sea floor bakes as deep water; no biome planting below sea level): EditMode 22/22, three mutants each failed exactly the expected tests; merged `83ec5c96`. pbc-cl8 (rival payoff: floored budget as Scrap plus 2 Corpses, once; ruin prefab with the station mesh hidden as a placeholder for the owner's future break animation; `RaidAndRivalSnapshot` 524 B on GameData; `UnitType.RivalEngineer`): 13/13, full PlayMode on the branch 645/651 with the known 6, six mutants each failed exactly the expected tests; merged `b0ca2f39`. The memory session merged its own branches on the owner's word in between (`41c3643f`, `468ca5d5`, `c782f740`; the toolkit packaging test now passes). Stray quads removed (`c2085fef`). Big world rebuilt (1567 s), caravans added by the builder, proof 5.1 PASS (0 magenta at 75 samples), no tree mesh below sea level (`073f2213`). Scene setup in the local `TerrainWorld_Sub`: raid schedule, rival station with a placeholder ruin, RivalEngineer unit, brain and prefab; Play check: all bake, reward Bodies +2 Scrap +7, station hidden, ruin up, engineer resolved (`eacc7e6a`). Trunk suites, Burst on: PlayMode 645/651, EditMode 1690/1692, all failures pre-existing (ActorBakingAcceptance RigSlotRef, 5 PlayerRollTests, RuntimeContract capacity, GroundPlantSet). pbc-mt Phase 6 started as three parallel leads by folder (a: AI, Save, Player, Movement, Buildings; b: SpawnInit, Presentation, Health, GameManager, Item, Combat, Caravans, Animation; c: the rest; PostBaking out of scope).
- 2026-12-14: pbc-mt Phase 6 gated. Three leads by folder added `[RequireMatchingQueriesForUpdate]` to 37 of 268 game systems (a 23/100, b 6/96, c 8/72); every other system already calls `RequireForUpdate`, which makes the attribute inert (engine check, now in `Gotchas.md`), or must run when its query empties. Director checked all 37: each has registered queries and none uses `EntityManager.CreateEntityQuery`. Combined branch `spec/pbc-mt6-combo` `503e61d0` (37 one-line additions). Gate, Burst off: PlayMode 645/651 and EditMode 1690/1692, identical to trunk. Play check in TerrainWorld, about 4 min: all 37 systems exist; at t=10 s and again at t=204 s, 31 run and 6 sit idle; raid wave 1 spawned 4 raiders, they reached the camp and broke the caravan workstation, and `CaravanBrokenSystem` logged it (capture `03_mt6_raid_arrives.png`). The Rive `RiveCanvasRenderer.Start` null-ref fires on every Play entry on trunk too. Expected gain is small, since 31 of the 37 still run in a live camp scene. **Waiting on the owner's benchmark; not merged.**
- 2026-12-14 night: Phase 6 benchmarked on the owner's word ("make the builds and benchmark"). Two batch builds plus three alternating pairs: 1,000 mid zoom 22.5 against 22.7 ms, lost pair 1, so reverted by the keep rule (ledger entry 30); `spec/pbc-mt6-combo` stays unmerged as the record. Both builds sit about 6 ms above the entry 29 numbers: flagged to the owner. This closes the PartlyBuiltCleanup run.
