---
title: Verify — Animation Toolkit Game Migration (owner play pass)
status: active
created: 2026-12-14
area: code
---

## Goal

Owner play-test of the toolkit cut-over (Phase 7 of [AnimationToolkitMigration_System.md](AnimationToolkitMigration_System.md) §10).
Code is complete and gated; these checks need eyes. Scenes: `Assets/Scenes/SubScenes/DOTSTestScene.unity` (DOTS sandbox) and `Assets/Scenes/Game.unity`. Ragdoll-specific tuning lives in `Vault/Specs/RagdollTuning_System.md` (T10, `Assets/Scenes/Sandbox/TestArea.unity`); do not duplicate it here.

## Steps

- [ ] Compile + rebake clean: no `error CS####` / Burst `BC####`; `Assets/Scenes/SubScenes/DOTSTestScene.unity` shows no "missing script" (a grep on 2026-12-14 found no `AnimationLibraryAuthoring` GUID in it).
- [ ] Idle to walk transition on a citizen and a rotter in `DOTSTestScene` (Base layer clip swap, no pop). Player sneak (`OnSneakPlayerInput`) shows a stance clip only if the actor profile authors one; skip if not.
- [ ] Attack swing plays on the Action layer and hands back to Base when done, for a `BehaviorExecutionSystem` attack and a player attack (`PlayerMeleeArcHitSystem`).
- [ ] Death: kill a unit in combat (a lethal `DamageEvent` on the DamageBus fills `Health.kill*`; enabling `Dead` by hand skips that snapshot). Death clip, then `RagdollActor` enabled and `RagdollLaunch` consumed (Entities window), corpse settles. Revive via `ReviveRequest`: `RagdollReviveSystem` disables `RagdollActor`, pose restored, design intact.
- [ ] Zombify (`ZombifySystem`) or a `ChangeDesignRequest` re-skins the parts (`DesignApplyUtil` writes `restSliceIndex`), tints correct.
- [ ] Spawn about 50 units (`UnitSpawnerSystem` spawner), let a batch despawn and respawn from the pool: reclaimed actors animate from frame 1, no frozen first pose.
- [ ] Off-screen: walk a unit out of view (`CameraVisible` false, mirrored onto `AnimVisible` by `CameraVisibilitySystem`), wait longer than one clip's length, walk back: pose is current, not stale.
- [ ] Footstep and swing SFX still fire (`AnimEventSoundSystem` reading `AnimEventOutput`).
- [ ] Frame time at the same unit count against the pre-migration baseline (no pre-migration number is recorded in the repo, so record the current figure and compare against the owner's remembered one).

## Notes
- Phase 0 (HANDOFF §4 prerequisites) was waived by the owner on 2026-08-29; a Clip Editor persistence or visual bug found here is that waiver's risk landing.
- Ragdoll `Sleeping` never being set (RagdollTuning §7, T5) is tracked there, not here.
