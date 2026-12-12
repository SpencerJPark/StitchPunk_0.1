---
title: Citizen Entity Layout
status: building, Phases 0-3 merged, Phase 4 next
created: 2026-12-07
area: Units, Animation Toolkit
---

# Citizen Entity Layout

## 1. Context

The A115 profiler pass (`Verification/A115_MergedVatGroupsAndRagdoll_Spec.md`, section 7) found that the
largest animation-side cost left at 500 citizens is the shape of the citizen itself, not the toolkit: 25 entities
a citizen, a root that fills a whole chunk, and CPU sampling for parts that could ride the bone texture.

This plan records what a merged `MaleCitizen` is at run time today, then sets out how to cut three things:

1. **Chunk memory** of the root and its children.
2. **Entity count**, which is what the transform hierarchy job pays for.
3. **Sampling**, the per-frame CPU work that poses parts.

No game code is written by this plan. Nothing here is built.

## 2. Skills needed

`dots-authoring-baker` (bakers and the post-baking pass), `dots-system-scaffold` (any new system),
`shader-edit` (health bar shader, head sheet material), `dots-test` (layout ratchet test).

## 3. What a citizen is today

Measured 2026-12-07 in `Assets/Scenes/Sandbox/TestArea.unity`, Play mode, one baked merged citizen. Entity names are
blank in Play mode, so the name column is matched from components and child counts against the prefab tree; the
two rows marked (inferred) are the least certain. Phase 0 replaces this table with a dump tool's output.

### 3.1 Totals

| | Value |
|---|---|
| GameObjects in `Assets/Prefabs/Units/MaleCitizen.prefab` | 39 |
| Entities after baking with merge groups | 25 (root + 24 children) |
| Bytes a citizen, summed from `TypeInfo.SizeInChunk` | 16,377 |
| Of which the root | 7,704 (47%) |
| Root component types | 137 (75 data, 26 buffers, 36 tags; 64 enableable) |
| Root chunk capacity | **1** (one citizen fills a 16 KB chunk) |
| Parts sampled on the CPU every frame | 4 (`TargetPose`) + 2 bone followers (`SocketFollow`) |
| Merge group entities that publish a VAT frame every frame | 5 |

### 3.2 The 25 entities

| # | Entity | Parent | Bytes | Chunk capacity | What it does every frame |
|---|---|---|---|---|---|
| 0 | Root (`MaleCitizen`) | none | 7,704 | 1 | all simulation |
| 7 | Selected ring | root | 324 | 66 | drawn only when selected |
| 8 | `Visual` (billboard) | root | 128 | 120 | transform only |
| 9 | `HealthBar` | Visual | 144 | 106 | transform only |
| 10 | Bar background | HealthBar | 388 | 52 | draw |
| 11 | `BarAmount` (scale pivot) | HealthBar | 192 | 80 | transform only |
| 12 | Bar fill | BarAmount | 388 | 52 | draw |
| 13 | Empty transform, no mesh (confirmed child of Visual) | Visual | 128 | 120 | transform only |
| 1 | Visual root with `PostTransformMatrix` (confirmed child of 13) | 13 | 192 | 80 | transform only |
| 2–6 | Merge groups: Jacket, Trousers, Feet, Hands, Eyebrows | visual root | 405 each | 48 | VAT frame publish |
| 14 | Bulge | visual root | 468 | 41 | bone follower, draw |
| 15 | Neck | visual root | 690 | 25 | bone follower **and** sampled, draw |
| 16 | BaseHead | Neck | 614 | 29 | sampled, draw |
| 18, 22 | Eyes, Mouth | BaseHead | 512 each | 37 | sampled, draw |
| 17, 19, 20, 21, 23, 24 | Ear, Face details, Faceware, Hair, Mustache, Nose | BaseHead | 328 each | 64 | draw only |

Grouped by what they cost:

| Kind | Count | Notes |
|---|---|---|
| Root | 1 | |
| Merge groups | 5 | one per shared material |
| Sampled parts | 4 | Neck, BaseHead, Eyes, Mouth |
| Bone followers | 2 | Bulge, Neck (Neck is in both rows) |
| Draw-only head pieces | 6 | never animated, one material each |
| Health bar | 4 | two of them only hold a transform |
| Selection ring | 1 | |
| Empty transforms | 3 | Visual, HealthBar, entity 13 |

### 3.3 The root, largest first

| Bytes | Component | Kind |
|---|---|---|
| 784 | `PlaybackLayer` | buffer, 8 inline x 96 |
| 648 | `ChangeDesignRequest` | enableable request, payload always carried |
| 584 | `CharacterPalette` | data |
| 528 | `RandomTagOption` | buffer, 8 x 64 |
| 528 | `BodyPart` | buffer, 32 x 16 |
| 512 | `PersistedDesign` | data |
| 208 | `RigPartRef` | buffer, 16 x 12 |
| 176 | `AnimationCommand` | buffer, 4 x 40 |
| 160 | `BillboardRootElement` | buffer, 2 x 72 |
| 136–144 each | 14 more buffers (waypoints, personality, threats, motivations, attacks, faction, death clip keys, group refs, event output, fake ragdoll limbs, utility actions, recent interactions) | buffers |
| 3,184 total | 75 data components | |
| 4,520 total | 26 buffers | |

Two facts follow from this table:

- **Design data is 2,800 bytes** (`ChangeDesignRequest`, `CharacterPalette`, `RandomTagOption`, `BodyPart`,
  `PersistedDesign`). It is read when a citizen is spawned, redesigned or saved, and never in a normal frame.
- **Capacity is 1 although two roots sum to 15.4 KB.** Entities aligns each of the 100 non-empty component arrays
  to a cache line, so alignment alone costs several KB a chunk. Fewer bytes is not enough; the count of non-empty
  component types matters too. (The peer session measured the same root in `_BigWorld`:
  `Archive/Specs/BigWorldPerformance_Run_Ledger.md`, entry 11.)

### 3.4 What it costs at 500 citizens (Editor, all CPU, zero workers)

| ms a frame | Now | Scales with |
|---|---|---|
| Transform hierarchy job | 2.44 | child entities (12,000) |
| Per-actor toolkit work (playback, events, billboard, idle ragdoll) | about 1.8 | citizens, and root chunk capacity |
| Bone followers | 0.72 | followers (1,000) |
| Sampled parts | 0.71 | sampled parts (2,000) |
| VAT frame publish | 0.45 | merge group entities (2,500) |
| Root memory | 8 MB for 500 roots, 8.2 MB for all entities | chunk capacity |

Capacity 1 also means every job that walks citizens gets one citizen a chunk, so every per-actor system in the
game (AI, movement, health, not only the toolkit) pays chunk overhead per citizen. That cost has not been
measured apart from the rest; Phase 0 measures it.

## 4. Target

| | Now | After Phase 1–3 (no art change) | After Phase 4–5 (head on one sheet) |
|---|---|---|---|
| Entities a citizen | 25 | 18 | 9 to 11 |
| Child entities in the transform hierarchy | 24 | 17 | 3 to 5 |
| Root bytes | 7,704 | under 1,900 | same |
| Root chunk capacity | 1 | 6 or more | same |
| Parts sampled on the CPU | 4 + 2 followers | 4 + 1 shared bone sample | 0 to 2 |
| VAT frame publishes | 5 | 5 | 2 to 3 |

The end state is a citizen that is **a root, one visual root, and two or three drawn meshes**, with all motion
read from the bone texture by the shader and nothing sampled on the CPU while the citizen is alive.

## 5. The changes

### 5.1 Root chunk memory

**M1. Move cold design data off the root.** `ChangeDesignRequest` payload, `CharacterPalette`,
`RandomTagOption`, `BodyPart`, `PersistedDesign` go to one **design entity** per citizen, referenced from the
root by a small `UnitDesignRef { Entity design }`. The design entity is not in the transform hierarchy and no
per-frame system touches it. The request stays an enableable flag on the root; only its payload moves.
Saves about 2,800 bytes and 5 component arrays. ← DECISION D1 (design entity, or keep on root as heap buffers)

**M2. Set inline buffer capacity by how hot the buffer is.** Rule: a buffer read every frame keeps a small
inline capacity sized to its normal length; a buffer read rarely gets capacity 0 (16 bytes on the root, contents
on the heap).

| Buffer | Now | Proposed | Why |
|---|---|---|---|
| `PlaybackLayer` | 8 x 96 = 784 | keep 8, or 6 | measured live length is 6, so there is little to trim here |
| `AttackFaction` | 128 x 1 | 0, or a bit mask component | a faction set is a mask |
| `BakedDeathClipKey` | 32 x 4 | 0 | read once, at death; identical for every citizen of a type, so better in the unit blob |
| `RecentWaypoint`, `AStarPathWaypoint`, `AbstractRouteWaypoint` | 16, 8, 4 | 0 | read by path code only, already off the hot path |
| `RecentInteraction`, `MotivationChangeRequest`, `PersonalityAttributes` | 10, 10, 8 | 0 | read on think ticks, not every frame |
| `RigPartRef`, `MergedGroupRef`, `BillboardRootElement` | 16, 16, 2 | sized to the real count (4, 5, 1) | fixed after baking |
| `Motivation`, `ThreatEntry`, `UtilityActions`, `AvailableAttack` | 10, 6, 3, 16 | keep inline, trim to the real count | AI reads them on think ticks; measure first |

Saves about 2,500 to 3,000 bytes. ← DECISION D2 (accept the rule; the per-buffer numbers are set in the build
from measured lengths)

**M3. Fold small one-field components that always travel together.** Nine minion order components, four AI
request components and several 4-byte state components each cost a cache-line-aligned array. Folding is a wide
code change for a modest gain, so it is **out of scope** unless Phase 1 fails its capacity target.

**M4. Ratchet.** An EditMode test bakes the citizen and fails if root bytes or chunk capacity pass a recorded
limit, so the next feature that adds a 500-byte component to every unit is caught the day it lands.

Expected: root from 7,704 to under 1,900 bytes, capacity from 1 to 6 or more. The exact capacity depends on
alignment and is measured, not predicted.

### 5.2 Entity count

**E1. Health bar: four entities to one.** One quad with a shader that draws background and fill from a
per-instance `fill` value. `HealthBar` moves to that entity. Removes 3 entities. Better still, the bar entity
exists only while a unit is damaged or selected. ← DECISION D3 (one always-present entity, or made on demand)

**E2. Selection ring: off the citizen.** One ring entity per selected unit, taken from a small pool by the
selection system. Removes 1 entity from every citizen. ← DECISION D4 (pool, or keep and accept the cost)

**E3. Collapse the empty transforms.** `Visual`, entity 13 and the visual root are three levels that hold one
billboard rotation and one `PostTransformMatrix`. Bake them into one. Removes 2 entities. The billboard and
ragdoll code read these by entity reference (`MergedRig.visualRoot`, `BillboardRootElement`), so the baker
change must keep those references pointing at the surviving entity.

**E4. Head as one mesh (the large one).** BaseHead, Ear, Face details, Faceware, Hair, Mustache, Nose, Eyes,
Mouth, Eyebrows and Neck are 11 entities because each has its own material, and a merge group needs one
material. Put the head pieces on **one sheet with one material** and the whole head becomes one merge group:
1 entity, no CPU sampling, no followers. The SDF unit sheet work (`project_sdf_unit_sheets`) already builds
head sheets; this plan reuses it.

What stands in the way, and the answer for each:

| Obstacle | Answer |
|---|---|
| Design picks a hair, a mustache, a faceware per citizen | each variant slot is a fixed quad in the merged mesh; a per-instance value per slot picks its sheet cell (0 = hidden). Four to six values a citizen, carried as material properties on the head entity |
| Hair and skin are tinted per citizen | **Owner call 2026-12-07 (D8): three tints cover the head.** Tint 1 hair = hair, eyebrows, facial hair. Tint 2 skin = head, ears, nose, neck. Tint 3 = the head's bloody-mouth colour. Every other colour is already in the textures and is sampled. This is the three tint properties a group has today, so no new per-citizen colour data: each quad's vertices carry which tint (or none) it uses |
| Texture layout | Keep texture arrays, not an atlas (slices do not bleed; a variant is a slice number). One material binds a shape array (tinted parts, SDF) and a colour array (sampled parts); each quad's vertices say which array it reads |
| Eyes and Mouth swap sprites inside a clip (blink, talk) | merge groups refuse sprite-swapping pieces today. Either keep Eyes and Mouth as two layered entities riding the head bone, or drive their sheet cell from the clip through the same per-slot value |
| Bulge is a design option on its own material | joins the Trousers sheet as a variant slot, or is dropped from far citizens |

Removes 8 to 10 entities. ← DECISION D5 (do E4 at all; it changes art assets and the design system)
← DECISION D6 (Eyes and Mouth: stay layered, or become sheet-cell tracks)

**E5. Fewer body groups.** Jacket, Trousers, Feet and Hands are four groups because they are four materials.
On one body sheet they are one group. Removes 3 entities and 3 VAT publishes. Same sheet work as E4, so it is
decided with D5.

### 5.3 Sampling

**S1. Sample a followed bone once per citizen.** Today each follower samples its own bone chain from the
clips (0.72 microseconds each). Replace with one small per-citizen buffer of followed bone poses, filled once,
read by every follower. Halves follower cost now, and the cost stops growing with follower count.

**S2. Followers obey the citizen's sample rate and visibility.** `SocketFollowPartSystem` ignores
`SampleSettings` and `AnimVisible`. A citizen off screen or at a reduced rate should skip its followers the same
way its sampled parts do.

**S3. Stop sampling Neck twice.** Neck is both a follower and a sampled part. If it rides the Jacket's neck
bone it needs no clip sampling of its own.

**S4. After E4, nothing is sampled.** The head bone is in the bone texture; the head mesh reads it in the
shader. CPU work per live citizen is then playback time, events and one VAT publish per group.

**S5. VAT publish only on change.** A group's frame pair and blend change only when the citizen's sample tick
advances. Skip the write when it did not; this also stops dirtying the chunk for the renderer upload.

**S6. Idle ragdoll writes.** `ReviveRagdollJob` and `ReleaseRagdollJob` write every standing citizen every
frame. Gate them on a changed flag, as the capture fix did.

### 5.4 Not in this plan

- Per-instance motion vector matrix (`BuiltinMaterialPropertyUnity_MatrixPreviousM`, 64 bytes on every drawn
  entity). Removable only if nothing uses motion vectors; check with the render settings first.
- Splitting the root into simulation and AI entities. Larger change, revisit if capacity stays under 6.
- Other unit types. The citizen is the only toolkit actor; the same passes apply to later ones.

## 6. Build phases

Each phase ends with the same measurement: `TestArea`, 500 citizens, the A115 profiler recipe (zero workers for
whole CPU, 19 workers for main thread), entity and byte totals from the dump tool. Numbers go in a log section
at the end of this file.

| Phase | Work | Changes | Risk |
|---|---|---|---|
| 0 | **Dump tool and baseline.** Editor menu command that bakes a unit prefab and writes the tables in section 3 (with names). Experiment: strip the design components from 500 live citizens in Play and measure what capacity alone is worth | Editor only | none |
| 1 | **Root memory:** M1, M2, M4 | game components, design systems, save | medium: design and save paths touch moved data |
| 2 | **Cheap sampling fixes:** S1, S2, S3, S5, S6 | toolkit runtime | low: covered by PlayMode fixtures |
| 3 | **Cheap entity cuts:** E1, E2, E3 | prefab, two bakers, health bar shader, selection system | low to medium: look of the bar and ring must be captured before and after |
| 4 | **Head on one sheet:** E4, S4 | art sheets, toolkit merge groups (variant slots), design system | high: new toolkit feature and an art pass |
| 5 | **Body on one sheet:** E5 | art sheets, rig asset | medium |

Phases 1, 2 and 3 are independent and can run in parallel worktrees. Phase 4 needs its own spec in
`Specs/AnimationPackage/` before it is built, because "variant slots in a merge group" is a toolkit feature
with its own editor surface.

## 7. Verification

- EditMode: the layout ratchet (M4); design round trip (randomize, change, save, load) after M1.
- PlayMode: existing toolkit fixtures; a follower fixture that fails if two followers on one bone sample twice.
- Captures: health bar at full, half and empty; selection ring; a citizen before and after each entity cut,
  compared pixel for pixel in `TestArea`.
- Numbers: the table in section 3.4 re-measured after every phase.

### 7.1 Motion gate (owner concern, 2026-12-07: "merging must not make animating weird")

Every phase that changes how a part is posed (S1, S2, S3, S5, E3, E4) passes this before it merges. A still
frame is not enough, and a green fixture is not enough.

- **Motion inventory first.** Before a part is merged, re-parented or stops being sampled, list every way it
  moves today: its own clip curves, the bone it rides, sprite swaps, layers above Base (look, hit, talk), the
  billboard turn, ragdoll, and its depth order against its neighbours. A cut is allowed only if each row has a
  named replacement or the owner accepts the loss in writing here.
- **Known loss to rule on:** merged groups draw the Base layer only (A115). Any head piece that moves on an
  upper layer today cannot join a merge group until that is solved or the piece stays layered.
- **Pose compare across a clip, not one frame.** Same citizen, same seed, same clip time, before and after:
  walk, run, idle, attack, talk, hit, death into ragdoll and revive, at 8 or more times through each clip, in
  both facings. Differences over a small pixel threshold fail the phase.
- **Timing compare.** Followers, sampled parts and VAT groups must all show the same sample tick. A capture at
  a reduced sample rate and one just after a citizen comes back on screen must show no part a tick behind or
  ahead of the body (hair or neck sliding off the head is the failure this catches).
- **If in doubt, keep the part layered.** Entity count is the goal, but a part that cannot be shown to move
  the same stays its own entity and is logged as not cut.

## 8. Decisions (all settled by the owner, 2026-12-07; do not re-ask)

- [x] **D1** Cold design data moves to a design entity per citizen.
- [x] **D2** Buffer capacity rule in M2 accepted; exact sizes come from measured lengths in the build.
- [x] **D3** Health bar is made on demand: one entity, only while the unit is damaged or selected.
- [x] **D4** Selection ring is pooled, not carried by every citizen.
- [x] **D5** Head on one shared texture array: **go, head only.** The body stays four groups (E5 is not built).
- [x] **D6** Eyes and Mouth stay two layered entities riding the head bone in the first pass.
- [x] **D7** Order: Phase 0, then Phases 1, 2 and 3 in parallel worktrees, then Phase 4 (head).
- [x] **D8** Head colours: three tints (hair, skin, bloody mouth); all other colours sampled from the textures.
      Arrays, not an atlas.

## 9. Build log

### Phase 0, 2026-12-07: dump tool and baseline

**Tool.** `Stitch Punk > Diagnostics > Dump Unit Entity Layout (Play mode)`
(`Assets/_Scripts/Editor/ContentAuthoring/UnitEntityLayoutDump.cs`) writes `Logs/UnitEntityLayout.md`: every
entity of the first unit labelled by its material, parent, bytes, chunk capacity and role, then every root
component with its size and, for buffers, the live length. Run it after each phase. It confirmed the table in
section 3.2, including the two rows that were inferred.

**Live buffer lengths that change M2** (inline capacity against what a standing citizen holds):

| Buffer | Inline | Live | Note |
|---|---|---|---|
| `PlaybackLayer` | 8 | 6 | nothing to trim |
| `Motivation` | 10 | 12 | already spills to the heap, so its 136 inline bytes are wasted |
| `FakeRagdollLimb` | 4 | 9 | same, 144 bytes wasted |
| `BakedDeathClipKey` | 32 | 24 | same for every citizen: belongs in the unit blob |
| `BodyPart` | 32 | 16 | moves with the design data |
| `RigPartRef` | 16 | 9 | fixed after baking |
| `MergedGroupRef` | 16 | 5 | fixed after baking |
| `AttackFaction`, `RandomTagOption`, `AnimationCommand`, `AnimEventOutput`, `UtilityActions`, `ThreatEntry`, `RecentInteraction`, `MotivationChangeRequest`, `AbstractRouteWaypoint` | 3 to 128 | 0 | empty on a standing citizen |

**Baseline with AI and movement on** (`TestArea`, 500 citizens, zero workers so the figures are whole CPU,
150 frames):

| ms a frame | |
|---|---|
| SimulationSystemGroup | 28.6 |
| UtilityAISystemGroup (11.4 of it awareness) | 11.9 |
| MovementSystemGroup | 5.6 |
| Toolkit, whole group | 3.2 |
| TransformSystemGroup | 2.4 |

**Capacity experiment: chunk capacity alone is not a CPU win.** Removing the five design components from 500
live citizens took the root from capacity 1 to 2 (500 chunks to 251). Frame time did not fall: simulation 28.6
to 30.8 ms, toolkit 3.20 to 3.24, transform 2.36 to 2.50 (238 frames; the rise is movement routing, 1.2 to
2.9 ms, as the crowd spread out, not the strip). Section 3.4 said capacity 1 makes every per-actor system pay
chunk overhead; at this size that cost is too small to measure.

**What this changes.** Phase 1 (root memory) is a memory saving only: about 8 MB to 4 MB a 500 citizens at
capacity 2, less at higher capacity. It should not be expected to speed the frame up. The CPU wins are in
Phases 2 to 4 (sampling, entity count, head). Outside this plan, awareness is 40% of simulation at 500.

### Build round, 2026-12-07 (Phases 1 to 3 in parallel worktrees; nothing merged yet)

**Owner calls this round.** Phase 1 is in this round (memory saving only). Leads are Opus, workers Sonnet.
Owner concern recorded as section 7.1 (motion gate).

**Motion capture tool.** `Stitch Punk > Diagnostics > Capture Unit Motion Sheets (Play mode)`
(`Assets/_Scripts/Editor/ContentAuthoring/UnitMotionCapture.cs`) freezes the simulation, forces each of the
35 clips to 8 clip times on layer 0, and writes a contact sheet a clip to `Logs/UnitMotionCapture/<label>/`.
Baseline: `baseline_2026-12-07`. Limits found the first day:
- Citizens in `TestArea` draw as one flat cream colour (Game view too). The tool tints parts by material name
  so groups show; head pieces did not take the tint, so the baseline shows the head's outline and position
  only. The Phase 4 spike must make head pieces visible first.
- The tool's own compare is not usable yet: the ground is opaque, and the first unit stands in a different
  place each Play. Compare by part colour with a small shift allowed (script: `python Tools/devloop/unit_motion_diff.py <before folder> <after folder>`; fold
  it into the tool, and render the unit alone, before Phase 4).
- It forces layer 0 only and clears upper layers, so blink and other upper-layer motion is not covered.

**Phase 2 (branch `spec/cel-p2`, toolkit 0.71.0, ready, not merged).** Built: S1 (one bone sample a citizen,
`FollowedBonePose` buffer), S2 (followers step on the body's tick and skip when not visible), S5 (VAT values
written only when they change), S6 (ragdoll revive and release write only on change). **S3 not cut: Neck
keeps its own sampling**; its own pose rides on the bone, and nothing proved the track is rest in every clip.
Checks: broker gate (compile + Burst) pass; 42 of 42 PlayMode tests pass on the stage; motion sheets against
the baseline: worst cell 4.3% of character pixels differ after a 2 pixel shift (edge pixels), no part moved,
judged by eye on Walk as well. Not done: frame-time measure, reduced-rate and back-on-screen captures, and no
worker reverted a fix to watch its test fail.

**Phase 1 (branch `spec/cel-p1`, ready, not merged).** Built as specced; `BodyPart` stays on the root (three
per-frame readers), capacity 32 to 16. Broker gate pass (EditMode 21 of 21). Not run yet: the four PlayMode
fixtures, a baked citizen in Play (colours, zombify, respawn), root bytes and capacity.

**Phase 3.** E1 and E2 building in `spec/cel-p3` (code only). E3 moved to the orchestrator: the third level is
the toolkit's baked merged root, held by ragdoll and billboard code. Before picture of the bar and ring:
`Logs/UnitMotionCapture/bar_ring/before_half_selected.png`.

**Head trace for Phase 4 (code read only, not yet checked in the Editor).**
- A variant is already a texture-array slice: `DesignApplyUtil.ApplyDesign` writes
  `TargetRestPose.restSliceIndex` on the part; `SpriteMaterialSystem` copies the sampled slice to `_ImageIndex`.
- **Facing changes the slice too** (`ClipSampler.ResolveViewSlice` adds a per-facing offset inside the
  variant's block). A merged head needs variant and facing per slot. Not in section 5.2; add to the spec.
- Blink is a sprite track on the Eyes layer, the one upper-layer head motion in use. Merged groups follow the
  Base layer only, so D6 (Eyes and Mouth stay separate) is what keeps blink. Mouth and Face layers are empty.
- No code hides a part: "no mustache" must be a blank slice in the art, to confirm.
- Bloody mouth is alternate colour mode plus a mask layer on the secondary or tertiary tint, not a sprite swap.
- Unknown until the Editor: which head pieces carry tint components, real layer order, why only four head
  parts are sampled, whether every variant of a slot shares one cell size and pivot.

### Phases 1, 2, 3 merged to main, 2026-12-07 (owner approved all three)

Merged in the order `cel-p2`, `cel-p1`, `cel-p3`; 67 of 67 touched PlayMode tests pass on the combined main.
Then on main: `Assets/Shaders/UI/HealthBarOverlay.shader` (one quad, background and fill from `_HealthFill`,
transparent queue because an opaque pass with no depth-only pass is rejected by the depth prepass),
`Materials/UIMaterials/HealthBarOverlay.mat`, `Prefabs/Units/Visuals/HealthBarOverlay.prefab` and
`SelectionRing.prefab`, and `MaleCitizen.prefab` (bar authoring on the root, ring field points at the ring
prefab, the old `HealthBar` tree and `Selected` child deleted).

**Layout, one baked citizen in `TestArea`** (`Logs/UnitEntityLayout_after_p1p2p3.md`):

| | Before | After |
|---|---|---|
| Entities a citizen | 25 | 21 (20 + the design entity, which has no transform) |
| Entities in the transform hierarchy | 24 | 19 |
| Root bytes | 7,704 | 4,190 |
| Root chunk capacity | 1 | 3 |
| Bytes a citizen | 16,377 | 13,195 |
| Design entity | none | 1,760 bytes, capacity 9 |

Root bytes missed the plan's "under 1,900" target: 26 buffers still cost 2,728 bytes and M3 (folding small
components) was not built. The ratchet (`UnitEntityLayoutRatchet.cs`) is set to 4,400 bytes and capacity 2.
500 clones made with `EntityManager.Instantiate` hold 500 distinct design entities, so `UnitDesignRef` remaps.

**Look.** Bar and ring before and after at half health, selected:
`Logs/UnitMotionCapture/bar_ring/before_half_selected.png` and `after_half_selected.png`. Same place and
size; bar colours matched to the before picture by sampling it. Motion sheets after all three merges against
the baseline: worst cell 4.2% of character pixels (edges), no part moved.

**Frame time, 500 citizens, zero workers, `TestArea`, AI and movement on, 213 frames after the crowd settled.**
Not like for like with the Phase 0 table: a peer session landed crowd AI and gravity fixes the same day
(simulation 25.9 to 17.9 ms by its measure), and the figure moves with how long the crowd has been walking
(16.9 ms over the first 149 frames after spawning, 8.6 ms later). Read as sizes.

| ms a frame | Phase 0 | After merges |
|---|---|---|
| SimulationSystemGroup | 28.6 | 8.6 (settled) |
| Toolkit, whole group | 3.2 | 1.9 |
| TransformSystemGroup | 2.4 | 1.1 |
| MovementSystemGroup | 5.6 | 2.2 |
| UtilityAISystemGroup | 11.9 | 0.7 |

**Not done, in order of weight.**
- E3 (collapse `Visual`, the empty level under it and the toolkit merged root) not started.
- S3 not cut (see above). Reduced-sample-rate and back-on-screen captures not taken.
- Not seen in a real play session: zombify (payload now on the design entity), save and load of a designed
  citizen, a fight (bars appearing and going on many units, and whether `ThreatEntry`, `UtilityActions`,
  `AvailableAttack` at capacity 4 spill).
- No test in the three branches was reverted to watch it fail.
- Toolkit and movement package buffers (`RigPartRef`, `MergedGroupRef`, `BillboardRootElement`,
  `AStarPathWaypoint`) not trimmed; `BakedDeathClipKey` not moved to the unit blob.
- `Prefabs/Units/Visuals/HealthBar.prefab` (the old bar) is no longer used by `MaleCitizen`; left in place.
- Phase 4 (head): spike not started. Head trace is in the round log above.

### Phase 4 spike, first Editor probe, 2026-12-07: the live head has no art or design wiring

Read from one baked citizen in Play (`TestArea`), every drawn entity's material, textures and components:

- **No head piece has a texture bound.** Ear, Eyes, FaceDetails, Faceware, Hair, Mouth, Mustache, Nose, Neck,
  BaseHead and Bulge show no texture on their material. The five body groups bind 16 x 16 or 8 x 16
  placeholder sheets (`Jacket_Sheet` and so on, plain 2D textures, not arrays). This is why citizens draw as
  one flat cream colour.
- **Only Neck and BaseHead carry `BodyPartInfo` and the three tint components**, and their flags are `HasQuad`
  only, with no design slot. Ear, Hair, Mustache, Nose, Faceware, FaceDetails, Eyes and Mouth have no
  `BodyPartInfo` and no tints, so `DesignApplyUtil.ApplyDesign` never reaches them.
- So the first spike question has a plain answer: **today nothing gives a live citizen a random ear, hair or
  mustache.** The slice path exists in code (`restSliceIndex` to `_ImageIndex`) but no head piece is wired to it.
- Each slot is one quad of fixed size (Hair 0.55 x 0.52, Mustache 0.38 x 0.19, Ear 0.16 x 0.23, Nose
  0.19 x 0.23, Eyes 0.30 x 0.24, Mouth 0.21 x 0.17), so "all variants of a slot fit one quad" holds by
  construction once variants are slices.
- Two head materials (FaceDetails, Faceware) use `Shader Graphs/2DShader`, the rest `2DPaintedShader`.

**What this changes.** There is no working head look to protect or compare against, so the motion gate for
the head can only check position and order, not pictures. Phase 4 cannot be validated until head art exists
in a form the merged head can read. Owner call needed before the spike goes further: which sheets feed the
head (the SDF head sheets from the SDF Unit Sheets work, or new arrays), and whether wiring variants and
tints for the head is part of Phase 4 or a separate art pass first.

### Phase 4 spike, 2026-12-07: one-draw head from the `MaleHead` prefab art (owner: "that is a complete head")

Art source: `Assets/Prefabs/Units/Visuals/MaleHead.prefab`. Its ten quads (head shape, hair, ear, nose,
mustache, mouth, two eyes, two eyebrows) each read one texture array at a slice.

**How the arrays are made (owner question).** Each array is an ordinary PNG grid sheet in
`Assets/Textures/Units/Arrays/` or `Units/Sdf/`. The importer has Texture Shape = 2D Array and a
rows x columns count (for example `EarArray` 4 x 4 = 16 slices of 64 px), so Unity cuts the grid into
slices on import. Nothing is built by hand or by a tool. A variant is a slice number.

**Built for the spike (on main, not yet on any prefab):**

- `Assets/Shaders/Units/MergedHead.shader`: one hand-written, DOTS-instanced shader. It binds the eight
  existing arrays as they are (no repacking, no combined array). `UV1.x` on each quad names its slot; the
  pixel shader reads that slot's array at a per-instance slice (`_HeadSlicesA`, `_HeadSlicesB`, a negative
  slice hides a slot). Head shape and hair use the same SDF maths as their graphs, the rest sample colour.
  Tints per instance: `_BaseColor` (skin: head, ear, nose), `_HairColor` (hair, facial hair, eyebrows),
  `_SecondaryColor` (bloody mouth, the head sheet's G layer, alpha = strength). Lighting is the same
  `PaintedLighting` the graphs call. Forward, shadow and depth passes.
- `Assets/_Scripts/Editor/ContentAuthoring/MergedHeadBuilder.cs` (menu Stitch Punk/Content/Build Merged
  Head From MaleHead Prefab): reads the prefab and writes `Assets/Models/Units/MergedHead/MaleMergedHead.asset`
  (40 vertices) and `Assets/Materials/Units/MaleMergedHead.mat`.

**Measured.**

- Picture match: the prefab drawn normally against the one mesh, same camera: 1.3% of head pixels differ
  (edge pixels only). `Logs/UnitMotionCapture/head_spike/reference.png`, `merged.png`, `diff.png`.
- On a live citizen in `TestArea` Play: the `BaseHead` entity's mesh and material were swapped at runtime
  and the other head entities hidden. `live_after.png`. All 35 motion sheets captured with the swap on
  (`Logs/UnitMotionCapture/head_spike_merged/`): the head stays on the neck through walk, melee and every
  death, because the entity that carries it and its sampling are unchanged.
- The existing `BodyPartTint` on `BaseHead` already drives the skin tint of the merged head (it binds
  `_BaseColor`), seen as the debug pink in the sheets.

**The four spike questions.**

1. Random ear, hair, mustache: a per-instance slice per slot (two `float4` material properties). Nothing
   does this today; design has to write them.
2. All variants of a slot fit one quad: yes, every array has one slice size and each slot is one quad.
3. One call with depth order: yes, and with eight arrays bound directly instead of two repacked ones.
   Order comes from each quad's small Z offset, as in the prefab.
4. Bloody mouth: `_SecondaryColor` alpha on the head entity (`BodyPartSecondaryTint` is already there).

**What this means for the toolkit.** The head is one sampled part, not a merge group, so "variant slots in
a merge group" is not needed. The toolkit is untouched.

**Not checked.** Per-facing slices (the hair graph is the view-switching one; the spike drew one facing).
The size of the art head against the body (spike used scale 1.7 by eye). Cost in a 500 crowd.

### Phase 4 built on `MaleCitizen`, 2026-12-07: head, hair, ear, nose, facial hair in one entity

`MaleCitizen.prefab`: `BaseHead` now draws `MaleCitizenHead.asset` with `MaleMergedHead.mat`. Its children
Ear, Facedetails, Faceware, Hair, Mustache and Nose are deleted. Eyes and Mouth stay their own animated
entities (D6) and now draw the `MaleHead` eye and mouth art through their own array materials, on meshes the
builder places in each entity's frame. The eyebrow VAT group is untouched. No toolkit change, no runtime
`.cs` change. No error in the console on bake or in Play.

| | Before (Phases 1 to 3) | After |
|---|---|---|
| Entities a citizen | 21 | 15 |
| In the transform hierarchy | 19 | 13 |
| Bytes a unit | 13,195 | 11,227 |
| Root bytes, chunk capacity | 4,190, 3 | same |

Dump: `Logs/UnitEntityLayout_after_p4_head.md`. Picture: `Logs/UnitMotionCapture/head_spike/prefab_head.png`.

**Frame time, 501 citizens, `TestArea`, workers 0, one run each in the same session, 200 frames:**

| Marker | 21 entities | 15 entities |
|---|---|---|
| Frame | 28.3 ms | 22.1 ms |
| SimulationSystemGroup | 14.07 | 12.17 |
| AnimationToolkitSystemGroup | 2.95 | 2.70 |
| TransformSystemGroup | 1.57 | 1.16 |
| MovementSystemGroup | 4.52 | 3.62 |
| PresentationSystemGroup | 0.92 | 0.67 |

Movement cannot have changed from a head edit, so its 0.9 ms gap is the run-to-run noise. Read the transform
and presentation drops as real in direction, not in size.

**Motion gate.** All 35 sheets captured (`Logs/UnitMotionCapture/p4_head/`). Body classes line up with
`merged_p1p2p3`; the head stays on the neck through walk, melee, blink and every death. The class-colour diff
tool reports up to 42% because the head now has art where it had a flat tint, so the head was judged by eye.

**Open.**

- Every citizen has the same face. Random variants need design to write the slice vectors and a hair tint
  per citizen (two `float4` and one colour material property on `BaseHead`). Needs the sheet layout: which
  slices are valid per slot and how facings are laid out in `HairSdfArray`.
- The art eyebrows are not drawn; the VAT eyebrow group still is, untinted. Its place against the new art
  is an art call.
- Head scale 1.7 and offset are by eye (`MergedHeadBuilder.CitizenHeadScale`).
- Not seen: east-facing head art, zombify, bloody mouth on a live citizen, far zoom.
- Next cuts: fold Eyes and Mouth into the head (blink becomes a slice slot write, 15 to 13), E3 empty
  transforms (13 to about 11), S3.

### Owner input, 2026-12-07: six views, quads shuffle per view

Planned views: forward, left side, back left, backwards, back right, right side. The arrays already hold
them. Per view the head parts are remixed: quads move, change depth order, flip, or hide, and the head needs
a second ear. **The head's quad layout is therefore per-view data, never baked into one fixed mesh.**

Design that follows (not built):

- The mesh stops carrying positions. It is N unit quads tagged with a slot (add slot 8, second ear, reading
  the ear array).
- The material holds a layout table: for each view and slot, centre, size (negative width = flipped), depth,
  slice offset, and size 0 = hidden. The vertex shader places each quad from the table.
- One per-instance number picks the view. A facing change is one write; mesh, material and batch stay the same.
- `MergedHeadBuilder` fills the table from one authored head layout per view (six posed copies of the
  `MaleHead` pieces), so moving a quad is done by moving it in the prefab and re-running the builder.
- Eyes and Mouth must move with the view too. That is a second reason to fold them into the head as slots.
