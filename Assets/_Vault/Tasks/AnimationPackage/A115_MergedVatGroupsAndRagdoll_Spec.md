# Amendment A115 — Merged VAT groups: bake a layered character's garments into single meshes, and keep the ragdoll

> **Status:** 📝 specced 2026-12-06, not built. Phase 0 is a measuring gate that can cancel or reshape the rest.
> Would ship as **0.70.0** (merge and bake) and **0.71.0** (ragdoll on merged groups, baked deaths).
> **Why:** the owner builds a character from separate cutout meshes and animates it in the Clip Editor. A unit
> made that way is one entity per piece. He wants the living unit to cost less: pieces that share a material
> (a jacket's body and sleeves) become one mesh driven by a baked texture. Battles are 100+ against 100+, so
> hundreds of corpses lie in the world at once and must be as cheap as living units. Units are revivable. He wants
> to keep the real ragdoll if it can be afforded, and is open to death animations generated from the ragdoll.

Prefix for decisions: **MV**.

---

## 1. What exists today (verified 2026-12-06, do not re-derive)

- **The VAT bake only reads Unity `AnimationClip`s on a skinned prefab.** `VatBakeClipBuilder.Build` takes
  `VatTrack.sourceClip` and passes `boneTracks = null`; `VatBakeSourceResolver.TryResolve` refuses a prefab with no
  `SkinnedMeshRenderer` ("a rig of cutout quads is not a VAT subject"). A clip animated with toolkit transform
  tracks cannot be baked. This is the main gap.
- **A bone-matrix VAT flavour already exists** (`VatFlavor.BoneMatrix`, `VatPartTextures.boneTexture`, `boneCount`;
  shader side in `Shaders/Includes/ToolkitVat.hlsl`). Textures are point-filtered `RGBAHalf`. With one bone per
  rigid piece, **a whole pose is one short row of texels**. The ragdoll design in §3 rests on this.
- **Per-part VAT already plays at runtime.** `VatMaterialSystem` resolves a frame per part from the actor's
  playback layer and writes three floats. No other per-unit cost.
- **A113's Merged writer** (`CutoutAssemblyMergedWriter`) already builds one mesh from still pieces, one bone per
  piece, weighted 100%. Its mesh-building half is reusable.
- **The ragdoll solver is pure math.** `RagdollSolver.Step` is a static function over body state; the systems
  around it only read and write node entities (`RagdollCaptureSystem` reads `RagdollBody.node`, `ApplyRagdollJob`
  writes it). `RagdollBody.state` already holds each body's world position and orientation.
- **A rig part cannot follow a baked bone socket** (A113 probe P1). An unmerged part whose parent was merged away
  (a head on a merged torso) has nothing to follow today.
- **The game does not use toolkit ragdoll bodies yet.** `Assets/NewRig.asset` has `ragdollBodies: []`; units fall
  through the game-side `FakeRagdoll`: the root flies on an arc, the `Visual` topples, limb entities flail.
- **Per-part look is per entity.** `DesignApplySystem` writes a slice and three tints plus a flash colour onto
  each child quad.
- **Nothing measures what a part entity, or a live ragdoll, costs per frame.**

---

## 2. Decisions

### Owner calls (2026-12-06, do not re-ask)

- **MV-D1 — Merging is per garment, not per character.** Pieces that share one material and one set of tints
  (jacket body + sleeves) become one mesh. A unit ends up as a few merged groups plus its unmerged parts. A merged
  group is tinted as one thing.
- **MV-D2 — Authoring does not change.** The owner builds the character from separate meshes and animates it with
  the normal clip tracks. The merge is a bake step afterwards.
- **MV-D3 — Plan for hundreds of corpses.** A corpse must not cost more than a living unit.
- **MV-D4 — Units are revived**, so whatever death does must undo cleanly.
- **MV-D5 — Keep the real ragdoll if it can be kept.** Death animations generated from the ragdoll setup, picked
  by hit direction with some randomness, are welcome where they are cheaper.
- **MV-D16 — On the face, two things merge: the two eyes into one mesh, and the two eyebrows into one mesh.**
  Each pair always shows the same frame, and the owner will redraw those textures and their animation to suit.
  Every other face part stays its own part.

### Orchestrator calls (delegated; recorded here)

- **MV-D6 — The bake samples the toolkit's own clips, not a posed prefab.** For each clip and frame, each piece's
  transform track is sampled through the same `ClipSampler` path the runtime uses, composed up the piece's parent
  chain to the actor root, and written as one bone-matrix row. No `Animator`, no `SkinnedMeshRenderer`.
- **MV-D7 — Bone-matrix flavour, one bone per piece.** Not per-vertex positions.
- **MV-D8 — A piece may join a group only if** it uses the group's material and is either a still mesh or shares
  the group's one flipbook. A group has at most one sprite or flipbook track, and every member shows the same
  frame of it (MV-D16's eyes and eyebrows). A piece with its own, different flipbook stays separate. The Rigs tab
  suggests groups by material; the owner confirms.
- **MV-D17 — A group whose members never move against each other is a plain part, not a VAT part.** If no clip
  moves one member relative to another (the two eyes), the group is one merged mesh on one ordinary part entity:
  it follows its parent and plays its flipbook as a part does today, with no bone texture. Only a group with
  relative motion (a jacket's sleeves) gets bone rows. The bake decides this per group and says which it chose.
- **MV-D9 — The unit prefab stays the full layered hierarchy.** It is the single source. The baker emits the
  merged form from it when the rig has merge groups and a fresh bake; merged pieces' own entities are not baked
  into the unit at all. With no bake, or a stale one, the unit bakes layered exactly as today. A per-rig toggle
  forces layered, so the two can be compared in play.
- **MV-D10 — No swap to parts. A dead unit stays merged.** This replaces the first draft's spawn-parts-on-death
  design, which would have left every corpse as a pile of part entities. Instead the pose of a ragdolling or dead
  unit lives in a small runtime texture, the **pose-row texture**: one row per unit, one bone matrix per piece.
  The merged mesh reads its bones from that row instead of from the baked animation while a per-instance value
  says so. No entities are created or destroyed on death or revive.
- **MV-D11 — The live ragdoll drives merged pieces through pose rows.** For a body whose piece was merged, capture
  seeds it from the clip pose the unit is showing, and apply writes its solved matrix into the unit's row instead
  of into a node entity. Unmerged bodies (the head) keep today's node path. When the ragdoll sleeps, the row simply
  stops changing: the corpse costs three floats and one row.
- **MV-D12 — Baked deaths are a second tier, generated from the same ragdoll.** An editor step runs
  `RagdollSolver` offline for a set of hit directions and random seeds and records each run as a normal clip in the
  merged texture. A unit that dies this way plays the clip and holds its last frame; it needs no row. The game
  moves the root along its arc, as `FakeRagdoll` does today.
- **MV-D13 — A budget picks the tier.** At most N live ragdolls at once (default 32, config). A death over
  budget, or off screen, takes a baked death picked by hit direction plus a random variant. Running out of pose
  rows also falls back to a baked death. The owner sees real ragdolls where he is looking and never pays for 200.
- **MV-D14 — An unmerged part under a merged parent follows a baked bone socket.** The bake writes the merged
  parent's root-relative track as a socket track (`VatSocketTrack` already has this shape), and a rig part gains
  the ability to follow it: pose = socket sample x the part's own local track. This is the feature A113's P1 found
  missing. Sockets carry no scale, so a merged ancestor with animated scale is a bake warning.
- **MV-D15 — The package stays game-agnostic.** The tier choice, the root arc and the tints are game systems; the
  toolkit offers the components.

### Open

- [ ] **MV-Q1 — First subject.** Which rig and clip set is the test character? The spec assumes the cutout
  assembly the owner has started. ← DECISION
- [ ] **MV-Q2 — Go or no-go after Phase 0**, and the live-ragdoll budget, from the numbers in §7. ← DECISION
- [ ] **MV-Q3 — Baked death set size.** Proposed: 8 directions x 3 variants, 1.5 s each at 30 fps. ← DECISION

---

## 3. Design

### What a unit is made of

| | Today | After A115 |
|---|---|---|
| Garment pieces | one entity each, sampled every frame | one entity per garment group, three floats per frame |
| Face and other animated parts | one entity each | unchanged; a part under a merged parent follows its socket |
| Ragdolling | solver writes each part's transform | solver writes one pose row; unmerged bodies as today |
| Corpse at rest | every part entity stays | same entities as alive; row or last baked frame held |

### Data (names are proposals; Phase 0 confirms against the code)

Authoring, `RigAsset`:

```csharp
[Serializable] public sealed class RigMergeGroup
{
    public string displayName;          // "Jacket"
    public StableId id;
    public Material material;           // every member renders with this
    public List<uint> memberTargetIds;  // rig targets merged into this group
}
public List<RigMergeGroup> mergeGroups;
public bool forceLayeredForm;           // MV-D9 compare toggle
```

`VatTextureSetAsset.parts` gains one `VatPartTextures` per merge group (merged `runtimeMesh`, `boneTexture`).
`socketTracks` gains one track per merged piece that has an unmerged child.

Runtime (package):

```csharp
[MaterialProperty("_VatPoseRow")]
public struct VatPoseRowProperty : IComponentData { public float Value; }   // on each group entity; -1 = play the baked animation

public struct ActorPoseRow : IComponentData { public int row; }             // on the actor; -1 = none held
public struct MergedBone { public int groupIndex; public int boneIndex; }   // where a ragdoll body's matrix goes
// RagdollBody gains: MergedBone mergedBone (groupIndex -1 = this body drives a node, as today)

public struct PoseRowTextureConfig : IComponentData { public int rowCount; } // singleton, default 1024
```

The pose-row texture is one global `RGBAHalf` point-filtered texture, `rowCount` rows, wide enough for the largest
rig's merged bones. One row covers all of a unit's groups (each group has a column offset). It is uploaded only on
frames where a row changed. At 1024 rows and 32 bones it is about 100k texels.

### Bake

1. Resolve merge groups from the rig. Validate MV-D8; a failing piece is named in the report and left unmerged.
   Sort each group into plain or VAT (MV-D17).
2. Build one mesh per group from its pieces' meshes at rest, back to front in draw order, keeping each piece's z
   offset (A113 S-D13). Each vertex carries its piece's bone index.
3. For every clip in the clip set, at the bake rate: sample each piece's track, compose to the actor root, write
   the bone row. A piece with no track holds rest. Loop-safe clips duplicate the last frame, as the existing baker does.
4. Write socket tracks for merged pieces with unmerged children.
5. Write ranges into `clipRanges` per (clip, group). The source hash covers the clips, the rig structure and the
   group membership, so the existing freshness badge works.

Baked deaths (MV-D12) are produced before step 3: the editor steps `RagdollSolver` from the rig's rest pose with a
launch impulse per direction and seed, on flat ground, records every body's root-relative pose per frame into
transform tracks of generated `ClipAsset`s (tagged as deaths, direction and variant in the name), and adds them
to the clip set. From there they bake like any other clip and can be opened in the Clip Editor.

### Death and revive, frame order

Live tier: the host enables `RagdollActor` (unchanged).

1. `RagdollCaptureSystem`: takes a free row for the actor. For each merged body, samples the clip pose the actor's
   layer is showing (the same sampling the bake used) and seeds the body from it. Node bodies as today.
2. `RagdollSolveSystem`: unchanged.
3. Apply: node bodies as today. Merged bodies write their matrix, relative to the group entity, into the actor's
   row; the row is marked dirty. `_VatPoseRow` on the actor's group entities is set to the row.
4. One main-thread system uploads the texture if any row is dirty.

Sleep: the solver already skips a sleeping actor. Nothing is written; the corpse holds its row.

Revive: the host disables `RagdollActor` (unchanged). Release restores node bodies as today, sets `_VatPoseRow`
to -1 and frees the row. The pop from corpse pose to the get-up clip exists today and is not made worse.

Baked tier: the host plays the chosen death clip on the actor and moves the root. The clip clamps on its last
frame. Revive plays the get-up clip, blended from the held frame by the existing VAT blend.

### Risks

- **The unit shader needs the bone-matrix vertex stage and the pose-row read.** `ToolkitVat.hlsl` and
  `Assets/Shaders/MaleNPC.shadergraph` already reference VAT properties; P3 settles what is missing in the graphs
  the units really draw with.
- **Draw order across groups.** A merged mesh sorts as one object. If parts rely on per-part sorting (one sleeve
  in front of the torso, the other behind, another garment between), the group must be split. P4 settles this.
- **Seam between a merged group and a socket-following part.** The merged mesh interpolates between baked frames;
  the part samples its track directly. At a 30 fps bake the gap should be sub-pixel. Checked by capture.
- **Baked deaths ignore the world.** They land as if on flat ground. Acceptable for billboarded units on gentle
  ground; on a cliff edge the live tier is the right answer, and the tier chooser can prefer it there later.
- **Saving a corpse.** A row is runtime state. `RagdollBody.state` holds the same pose, so a loaded corpse can
  rewrite its row, but the save path must do it. A moment commit replaces unit entities (Save note).
- **A shared flipbook needs the art laid out for it.** One frame value drives every member, so each frame of the
  eyes' sheet must hold both eyes (or the second eye must be a mirrored copy of the first). The owner is redrawing
  these (MV-D16); the bake refuses a pair whose members point at different frames at rest.
- **The saving may be small.** Most face parts stay separate. Phase 0 exists for this.

---

## 4. Tasks

Tiers: Sonnet `worker` for edits, `verifier` for checks, Haiku for greps only. No subagent touches Unity MCP. Each
worker edits at most two named files and runs `python Tools/devloop/devloop.py gate com.dotsanimationtoolkit`
before reporting. Fixtures must be shown to fail with the fix reverted, or they are deleted.

Phases 1 to 6 are an outline. Their file lists are fixed after Phase 0, because the probes decide them.

### Phase 0 — measure and probe (gate; nothing ships)

- [ ] **T0 — Baseline.** Run the gate; record EditMode and PlayMode totals in §7.
- [ ] **T1 — Measure.** Orchestrator, in the Editor. One scene, one camera, 500 units, four runs: layered as
  today; a hand-made stand-in for the merged form (garment pieces replaced by one mesh per material); 500 settled
  layered corpses; 32, 64 and 128 live ragdolls stepping at once (a rig with ragdoll bodies is needed; use the
  package's sample rig if the game has none). Record entity count, frame time, main-thread time for the transform,
  sampling and ragdoll systems, and draw calls.
- [ ] **Probes** (verifiers unless marked), answers in §7:
  - **P1** What `ActorBaker` puts on a part entity, and what must change so a merged piece's GameObject bakes no
    entity while the group entity is created in its place.
  - **P2** Whether the runtime clip blob can be sampled for one target at one time from inside a job, including a
    blend in progress, so capture can seed merged bodies. Name the function.
  - **P3** The bone-matrix VAT vertex stage: what `ToolkitVat.hlsl` exposes, what the mesh must carry
    (`VatMeshPreparer`), how the texture is bound (`VatMaterialUpgrader`), which graphs live units draw with, and
    what a second, global texture read costs to add. Use the `shader-edit` skill's notes.
  - **P4** How unit parts sort today: opaque with alpha clip and z offsets, or transparent with per-object sorting.
  - **P5** (one `execute_code` probe, orchestrator) Sample one piece's transform track through the editor-side
    sampler and compare with the runtime `ClipSampler` for the same clip and time. They must match, or MV-D6 needs a
    shared function first.
  - **P6** (one `execute_code` probe, orchestrator) Step `RagdollSolver.Step` in the Editor without a `World` for
    the sample rig and confirm the bodies settle. This decides whether MV-D12 is an editor loop or needs a temporary
    world.
  - **P7** (one `execute_code` probe, orchestrator) Write 32 rows of a 1024-row `RGBAHalf` texture with
    `SetPixelData` and `Apply` each frame and record the cost.
- [ ] **Gate.** Write the numbers and a recommendation in §7 (MV-Q2). If the merged stand-in does not save at
  least 20% of the animation and transform main-thread time at 500 units, stop and report.

### Phase 1 — data and bake (package, no UI) — 0.70.0

- `RigAsset.cs`: `RigMergeGroup`, `mergeGroups`, `forceLayeredForm`, stable ids.
- New `MergeGroupValidation.cs` + fixtures: a piece with a different material, or a flipbook that is not the
  group's, is refused by name; a group with no relative motion in any clip is classed plain, one with a rotating
  member is classed VAT.
- New `MergeGroupMeshBuilder.cs`, lifting the mesh half of `CutoutAssemblyMergedWriter.TryBuildMergedMesh`. Fixture:
  every vertex weights fully to its own piece's bone; triangles are in draw order.
- New `MergeGroupClipBaker.cs`: MV-D6 sampling into bone rows. Fixture: a two-piece group with a 90 degree rotation
  key on the child reproduces the child's root-space matrix at the first, middle and last frame.
- `VatTextureSetBuilder.cs`: write group parts, ranges and socket tracks; the source hash includes group membership.
- Acceptance: baking the MV-Q1 character in memory (never through `WriteSet`, which calls `SaveAssets`) gives one
  part per group and a texture of `pieces x total frames`.

### Phase 2 — merged form at runtime (package) — 0.70.0

- `ActorBaker`: group entities, no entities for merged pieces, the layered fallback of MV-D9.
- Rig part follows a bone socket (MV-D14). PlayMode fixture: a part following a socket lands on the baked sample
  composed with its own track.
- Docs: a `Documentation~/` page for merged groups.

### Phase 3 — editor (Editor UI hard rule applies) — 0.70.0

- Rigs tab: merge groups as a list beside the targets, suggested by material, members shown by colour on the
  preview. Pieces are assigned by clicking them in the preview, never by typing ids.
- VAT Bake tab: groups appear as bake parts, with Phase 1's validation report.
- Clip Editor: the existing Baked VAT preview toggle (A103) shows the merged form.
- Briefs name `Docs/AnimationToolkit/EditorStyleGuide.md` and audit R01, R04, R07, R08, R14, R17. Before and after
  captures of the Rigs tab and the VAT Bake tab; the orchestrator judges the captures.

### Phase 4 — ragdoll on merged groups (package) — 0.71.0

- Pose-row texture: allocator, dirty upload system, `_VatPoseRow` in `ToolkitVat.hlsl`. Fixture: rows are handed
  out once each, freed rows are reused, exhaustion returns -1.
- `RagdollBody.mergedBone`; baker fills it for bodies whose target was merged.
- Capture, apply and release as in §3. PlayMode fixtures: on the capture frame a merged body's seeded pose equals
  the baked bone matrix for the layer's time within 1e-3; after release the row is free and `_VatPoseRow` is -1.
- `ragdoll.md` gains the merged path.

### Phase 5 — baked deaths (package editor + game) — 0.71.0

- Editor: generate death clips from the rig's ragdoll (MV-D12), as a big primary action on the VAT Bake tab with
  the direction and variant counts beside it. The generated clips preview like any clip. Captures as in Phase 3.
- Game: `DeathSystem` path picks the tier (MV-D13) and, for the baked tier, the clip by hit direction and a random
  variant; `FakeRagdoll` keeps moving the root and stops rotating limbs for merged units.

### Phase 6 — game wiring and verification

- `DesignApplySystem`: write tints, flash and selection colour to the group entity for merged pieces.
- Save: rewrite a loaded corpse's row from `RagdollBody.state`.
- Update `Systems_Animation.md`, `Gotchas.md`, `Contracts.md`.
- Captures: one unit killed mid-walk, the frame before and the first ragdoll frame, side by side. They must match.
- The Phase 0 measurement repeated with the real merged form, plus 200 corpses at rest and a 100 against 100 fight.
- `git mv` to `Tasks/Verification/` with a `verify-merged-vat-groups.md` checklist.

---

## 5. What the owner checks

1. Rigs tab: click a jacket's pieces into a group, bake, and see the character still play its clips in the preview.
2. In play: a crowd looks the same as before, and the entity count per unit has dropped.
3. Kill a unit mid-animation near the camera: it ragdolls with no pop. Revive it: it stands up as before.
4. A large fight: bodies far away fall in varied ways, and a field of corpses does not slow the game.
5. Tint a merged jacket: the body and sleeves change together.

## 6. Not in this build

- Merging pieces that each swap sprites on their own. Only a pair sharing one flipbook merges (MV-D16).
- Lifting A113 S-D12 for flipbook pieces inside a Merged assembly; MV-D14 makes it possible, a later amendment does it.
- Authoring ragdoll bodies for the game's rigs (`Tasks/NewPlans/RagdollTuning_System.md`). Phase 4 needs them on
  the test character.
- Baked deaths that react to slopes or walls.

## 7. Log

- 2026-12-06 — specced. Grounding in §1. Owner calls MV-D1 to MV-D5 from the same conversation. A first draft
  spawned part entities on death and destroyed them on revive; it was dropped the same day when the owner set the
  target at hundreds of corpses (MV-D10 replaces it).
- 2026-12-06 — owner: eyes merge as a pair, eyebrows merge as a pair, rest of the face stays separate (MV-D16).
  MV-D8 widened to allow one shared flipbook per group; MV-D17 added so a rigid pair needs no VAT.
