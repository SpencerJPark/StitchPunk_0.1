---
title: Verify CharacterRig System (BodyPart registry + PartLibrary blob + tag-driven design)
status: active
created: 2026-07-01
updated: 2026-12-14
area: code
---

## Goal

Confirm the CharacterRig works end-to-end in `Assets/Scenes/SubScenes/DOTSTestScene.unity` (and `Assets/Scenes/Game.unity`). Rewritten 2026-12-14 for the shipped tag model: a part kind is a `UnitPartSO` (`group` + a list of `PartDesign`s, each with a `tag`, a texture-slice span and palette slots), baked to `PartLibraryBlob` (`PartDef` / `PartDesignDef`); a character rolls one tag per group into `CharacterPalette.groups` and a shape offset per part into `PersistedDesign.slots`. The abandoned `ExplicitTable` / `StrideFormula` / `colorAxis` grid no longer exists; do not look for those fields. Ragdoll is the toolkit's, checked in `Vault/Specs/RagdollTuning_System.md` (T10) and `verify-animationtoolkitmigration.md`, not here.

Spec: [`CharacterRig_System.md`](../Archive/Completed/CharacterRig_System.md); finish work: `Vault/Specs/CharacterRigHardening_System.md`.

## Steps

### Compile + bake gate
- [ ] Console clean: no `error CS####` or Burst `BC####`; no duplicate-GUID warnings.
- [ ] Systems window: `PartLibraryBakingSystem` and `CharacterRigBakingSystem` in `PostBakingSystemGroup`; `BodyPartInitSystem` then `DesignRandomizeSystem`, `MinionRestoreApplySystem`, `DesignApplySystem` in `SpawnInitSystemGroup`; `DesignChangeSystem` in `DesignSystemGroup`.
- [ ] EditMode: `DesignApplyUtilTests` (11 tests, `Assets/_Scripts/Tests/DesignApplyUtilTests.cs`) green.

### PartLibrary (tag model)
- [ ] `Assets/ScriptableObjects/Parts/_PartLibrary.asset` (`Units ▸ Part Library`) lists one `UnitPartSO` per `UnitPartId` (`Units ▸ Unit Parts`). Each SO has `group` ("Skin", "Hair", or empty) and `designs`; per design: `tag`, `useFullTextureRange` or `minTextureIndex` / `maxTextureIndex` / `step`, palette slots.
- [ ] A `PartLibraryAuthoring` object in the subscene references `_PartLibrary`. In Play, Entities window: the library entity holds `PartLibrary` with a `PartLibraryBlob` whose `parts` length matches the enum.
- [ ] Duplicate id (hardening item 2): temporarily add a second `UnitPartSO` with an existing `id` to the library, rebake: Console shows `[PartLibraryBaking] Duplicate UnitPartId`. Remove it, rebake: clean.
- [ ] A tag longer than 29 UTF-8 bytes on a `PartDesign.tag`: Console shows `[PartLibraryBaking] ... will be TRUNCATED`. Revert it.
- [ ] A design with `useFullTextureRange` on a part with no `textureArray`: Console shows the "baking a single slice (0)" warning.

### Character prefab (`Assets/Prefabs/Units/MaleCitizen.prefab`)
- [ ] Root has `CharacterRigAuthoring` (`reloadDesign`, `randomTags` list of `RandomTagGroup` { `group`, `tags` }); each part GO has `BodyPartAuthoring` (`target`, `characterRoot`, `unitPartDef`, `tintColor`, `useLayerChannels`, `isItemSocket`). No "missing script" components.
- [ ] Rebake. Select a spawned citizen in the Entities hierarchy: root `BodyPart` buffer has one entry per part with `target`, `partDef`, `flags` (`BodyPartFlags`: `HasQuad`, `DesignSlot`, `ItemSocket`; no `RagdollJoint` bit).
- [ ] Citizen idles and walks (pose fan-out reads the `BodyPart` buffer); no collapsed quads on the spawn frame. Repeat for a `UnitSpawnerSystem` spawn (LinkedEntityGroup remap).

### Tag-driven design
- [ ] Spawn about 10 citizens: on each, the design entity's `CharacterPalette.groups` has one `PaletteEntry` ({ `group`, `tag` }) per `randomTags` group, and every part in a group shows that tag (hair and mustache match; skin uniform across head, arms, hands, legs). Tags vary between citizens; `PersistedDesign.slots` `shapeIndex` varies per part.
- [ ] On one citizen enable `ChangeDesignRequest` with a `ChangeDesignRequestPayload` of `paletteChanges` { group "Skin", tag "Zombie" } and `alternateColorMode` Enable (the zombify recipe; `ZombifySystem` does the same). Next frame skin parts flip to the "Zombie" designs, hair and fixed parts untouched, and `ChangeDesignRequest` is disabled again.
- [ ] Palette capacity guard (hardening item 3): `CharacterPalette.groups` holds about 7 entries. Author a test rig with 8 distinct groups: Console shows `[CharacterPalette] palette group capacity reached` and nothing throws.
- [ ] Save and reload: same look (`PersistedDesign` and `CharacterPalette` are `IPersist`). Delete older saves first, the layout changed.

### Breadth
- [ ] Other character prefabs (rotter, minion, player body) and any subscene units are migrated the same way and render.
- [ ] A shared head prefab nested under two different `CharacterRigAuthoring` roots renders correctly on both; a design roll on each stays independent.

## Notes
- Hardening items confirmed in code 2026-12-14: item 2 (`PartLibraryBakingSystem`: duplicate-id, truncation, full-range warnings), item 3 (`DesignApplyUtil.SetTag` capacity guard, ceiling note on `CharacterPalette.groups`), item 5 (`DesignApplyUtilTests`). Item 6 (`SortLayers` rename) is moot: that method no longer exists. Item 4 (`UnitPartId` `Male*` variant strategy) is an open owner decision.
