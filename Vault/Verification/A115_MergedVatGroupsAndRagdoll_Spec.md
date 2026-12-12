# Amendment A115 — Merged VAT groups: bake a layered character's garments into single meshes, and keep the ragdoll

> **Status:** 🔨 building. Phase 0 passed 2026-12-06 (70% saving, §7); owner said go the same day.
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
- **The citizen has no working toolkit content.** `MaleCitizen.prefab`'s `ActorAuthoring.profile` points at a
  missing asset (guid `b68693475b98e0947817efc19bba73bb` resolves to nothing), so it has no rig, no clip set and no
  ragdoll bodies. It carries 20 `RigTargetAuthoring` parts and 34 renderers on about 30 materials.
  `Assets/_Scripts/Editor/ContentAuthoring/MaleCitizenContentAuthoring.cs` holds menu steps that authored a
  profile, idle, attack and blink clips by code; whether they still run against today's assets is unchecked.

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

- **MV-D18 — A ragdoll turns off once the body is down** (owner, 2026-12-06). The ragdoll is for the fall, not for
  continual rustling on the ground. A ragdoll that has slept, or has been awake longer than a time limit
  (`RagdollConfig.maxAwakeSeconds`, default 4 s), is **frozen**: the solver, the contact probes and the per-frame
  pose rewrite all skip it, and the corpse holds its last pose until revive. This is a package rule, so it holds
  for layered units as well as merged ones.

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

- [x] **MV-Q1 — First subject: `Assets/Prefabs/Units/MaleCitizen.prefab`** (owner, 2026-12-06), because it has AI
  behaviour. It has no animation today, so filler clips are generated (Wave X).
- [x] **MV-Q4 — The citizen's garments are drawn from filler sheets for the test** (owner, 2026-12-06). Checked the
  same day: the prefab's 34 renderers use about 30 different materials, so nothing would merge as it stands.
  Wave X packs each garment's existing part textures into one sheet with one material. The owner's real atlas
  art replaces the filler later; nothing in the package depends on which it is.
- [x] **MV-Q2 — Go** (owner, 2026-12-06). Live-ragdoll budget stays 32.
- [x] **MV-Q3 — Baked death set: 8 directions x 3 variants, 1.5 s each at 30 fps** (owner, 2026-12-06).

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
    public List<string> memberNodePaths; // pieces that are not rig targets (a jacket flap); each rides its nearest target ancestor's bone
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

// Baked per actor (P2): what capture and socket-follow need for a piece that has no entity. Parent-before-child.
public struct MergedBoneBlob { public int targetIndex; public int parentMergedBone; /* -1 = actor visual root */ public TargetRestPose restPose; public int groupIndex; public int boneIndex; }
public struct MergedRigBlob { public BlobArray<MergedBoneBlob> bones; public BlobArray<float4x4> restBoneInverse; }
public struct MergedRig : IComponentData { public BlobAssetReference<MergedRigBlob> Value; }   // on the actor
public struct RagdollFrozen : IComponentData, IEnableableComponent { }   // MV-D18; baked disabled on every actor with ragdoll bodies
// RagdollBody gains: MergedBone mergedBone (groupIndex -1 = this body drives a node, as today)

public struct PoseRowTextureConfig : IComponentData { public int rowCount; } // singleton, default 1024
```

The pose-row texture is one global `RGBAFloat` point-filtered texture (see "Wave 2 contracts"), `rowCount` rows, wide enough for the largest
rig's merged bones. One row covers all of a unit's groups (each group has a column offset). It is uploaded only on
frames where a row changed. At 1024 rows and 32 bones it is about 100k texels.

### Signatures (the only shared context a brief needs; paste the lines a task uses)

```csharp
// Editor/MergeGroups/
public sealed class ResolvedMergePiece { public string nodePath; public int boneTargetIndex; /* the rig target whose bone this piece rides; itself when it is a target */ }
public sealed class ResolvedMergeGroup { public RigMergeGroup group; public List<int> memberTargetIndices; /* bones, parent before child */ public List<ResolvedMergePiece> pieces; /* draw order, targets and non-targets */ public bool isPlain; }
public sealed class MergeGroupReport   { public List<ResolvedMergeGroup> groups; public List<string> refusals; }
public static class MergeGroupValidation   { public static MergeGroupReport Validate(RigAsset rig, ClipSetAsset clipSet); }
public static class MergeGroupMeshBuilder  { public static bool TryBuild(RigAsset rig, ResolvedMergeGroup resolvedGroup, Mesh target, out Matrix4x4[] restBoneMatrices, out string failureReason); }
public static class MergeGroupClipBaker    { public static Matrix4x4[][] BakeBoneRows(RigAsset rig, ResolvedMergeGroup resolvedGroup, ClipAsset clip, float framesPerSecond); } // [frame][bone], actor-root space
public sealed class RecordedBodyTrack      { public uint targetId; public List<Vector3> positions; public List<Quaternion> rotations; }
public static class RagdollDeathClipRecorder { public static List<RecordedBodyTrack> Record(RigAsset rig, Vector3 launchImpulse, uint seed, float seconds, float framesPerSecond); }

// Runtime/Sampling/
public struct PoseRowAllocator : IDisposable { public PoseRowAllocator(int rowCount, Allocator allocator); public int Take(); /* -1 when full */ public void Free(int row); }
public static class MergedPoseMath
{
    public static void BodyWorldPoseToBoneRow(in float3 bodyWorldPosition, in quaternion bodyWorldRotation, in float3 boxCenter, in float4x4 groupWorldToLocal, in float4x4 restBoneInverse, out float3x4 boneRow);
    public static void BoneRowToBodyWorldPose(in float3x4 boneRow, in float3 boxCenter, in float4x4 groupLocalToWorld, in float4x4 restBone, out float3 bodyWorldPosition, out quaternion bodyWorldRotation);
    // P2: the shown pose of one merged bone in actor-root space, composed up MergedRigBlob's parent chain. Capture and socket-follow both call this.
    public static void SampleMergedBoneRootPose(ref ClipRegistryBlob registry, in NativeArray<PlaybackLayer> layers, ref MergedRigBlob mergedRig, int mergedBoneIndex, out float4x4 rootSpaceMatrix);
}
```

A piece's mesh and rest transform are read from `rig.sourcePrefab` at the target's `sourceNodePath`
(`PrefabAuthoringBridge.ResolveByPath`), the same way `VatBakeSourceResolver` finds a renderer.

### Wave 2 contracts (written after Phase 0; every Wave 2 brief reads this block and nothing else of section 3)

All types below exist in `Runtime/Components/MergedGroupComponents.cs`; read that file whole (about 130 lines).

**Spaces.** Everything merged is expressed in the space of the actor's **visual root**: the entity baked from the
node `RigAsset.sourcePrefab`'s root maps to (`MergedRig.visualRoot`). A merged group entity is a child of the
visual root with an identity local transform. The merged mesh's vertices are rest positions in that space. A bone's
shader matrix is `rootSpaceBoneMatrix * inverse(restBoneMatrix)` (`MergedRigBlob.restBoneInverse[bone]`), in the
baked texture and in a pose row alike.

**Bones are numbered once per actor.** `MergedRigBlob.bones` lists every merged member target of every VAT group,
group after group, parent before child inside a group. A bone's index in that array is also its **column in the
actor's pose row**. A group's bones are contiguous; `MergedGroup.firstBoneColumn` and `VatBoneColumnProperty` hold
the group's first index, and the mesh's UV1.x holds the bone's index inside the group. `MergedBone.boneIndex` on a
`RagdollBody` is the blob index. `MergedBoneBlob.parentMergedBone` may point into another group (an arm under a
torso) or be -1 (the visual root); a merged bone's unmerged ancestors between it and the root are static, and
their rest offset is folded into `restPose` at bake. `bodySourceBone` is the nearest self-or-ancestor bone that
a ragdoll body drives (-1 = none).

**What the bake writes (`VatTextureSetAsset`).** One `VatPartTextures` per VAT group: `targetId = 0`,
`mergeGroupId = group.StableId`, `runtimeMesh` (B2's mesh), `boneTexture` (`RGBAHalf`, point, the existing bone
layout: three texels a bone, `rowsPerFrame`, `textureWidth`, `boneCount`), frames numbered from the group's own 0.
A plain group (MV-D17) gets a part with `isPlainGroup = true`, a mesh and no texture. Every group part also records `boneTargetIds` (bone order as baked) and `pieceNodePaths` (every merged node), so the baker never re-runs validation: `MergedBoneLayoutBuilder.Build(rig, vatTextures)` (Authoring) turns those into the per-actor bone numbering that the baker, the strip step and the ragdoll body resolver all share. Clip ranges are written per
(clip, group) with **`VatClipRange.targetId` = the stable id of the group's first member target** (its "anchor"),
so `ClipRegistryBuilder` and `VatMaterialSystem` resolve a group's frames with no change. Socket tracks are not
used: a following part samples the clip itself (below).

**What the baker emits per actor** (only when the rig has merge groups, `forceLayeredForm` is off and the set holds
a part for the group; otherwise the unit bakes layered exactly as before):
- Per VAT group, one additional entity: child of the visual root, identity local transform, render components for
  the part's `runtimeMesh` and the group's material, `VatFrameAProperty`, `VatFrameBProperty`, `VatBlendProperty`,
  `VatDriven`, the managed VAT texture binding the per-part path uses, a `RigPartBinding` resolved to the actor and
  the anchor target's index (so `WriteVatPropertiesJob` drives it), `AnimVisible`, `VatPoseRowProperty` = -1,
  `VatBoneColumnProperty`, `MergedGroup`. It has no `TargetPose` and no `TargetRestPose`, so sampling and apply
  skip it.
- A plain group: the members' renderer entities are stripped and the merged mesh goes on the anchor member's own
  part entity, which stays an ordinary part.
- On the actor: `MergedRig` (blob + `visualRoot`), `ActorPoseRow { row = -1 }`, a `MergedGroupRef` buffer.
- A merged piece gets no part components (`RigTargetBaker` returns early) and its renderer entity is removed after
  bake (W2b). An entity that stays but whose parent was merged is re-parented to the visual root and given
  `SocketFollow { actor, mergedBoneIndex, restLocalMatrix }`.

**Runtime, in frame order** (all inside the toolkit's presentation group; a ragdoll body is "merged" when
`RagdollBody.mergedBone.IsMerged`):
1. `SocketFollowPartSystem` (after transform apply): a follower's world pose = visual root x bone root matrix x own
   local matrix. The bone root matrix is `MergedPoseMath.SampleMergedBoneRootPose` while the actor holds no row,
   and `rowMatrix x restBone` read from `PoseRowStore` while it holds one. Own local matrix is the sampled
   `TargetPose` for a rig part, `restLocalMatrix` otherwise. A follower that is itself a ragdoll body's node is
   left alone while `RagdollActor` is enabled.
2. Capture (ragdoll switches on, actor has `MergedRig`): take a row from `PoseRowStore.allocator` on the main
   thread (none free = leave the actor without a row; the game falls back to a baked death), write
   `ActorPoseRow.row`, write the **whole** row from the shown clip pose (every bone:
   `SampleMergedBoneRootPose x restBoneInverse`), seed each merged body from its bone's root matrix
   (world = visual root `LocalToWorld` x bone root matrix, then the box-centre rule), set `VatPoseRowProperty` on
   every `MergedGroupRef` entity, set `dirty`.
3. Solve: unchanged.
4. Apply: a merged body writes `MergedPoseMath.BodyWorldPoseToBoneRow(body pose, boxCenter, inverse(visual root
   LocalToWorld), restBoneInverse[bone])` into its bone's three texels; then every bone with no body copies the
   matrix of its `bodySourceBone` (rigid follow). Node bodies as before. Sets `dirty`. Skipped for a frozen actor.
5. `PoseRowTextureSystem`: creates the store (`rowCount` from `PoseRowTextureConfig`, default 1024, rows filled
   with identity) and an `RGBAFloat` point-filtered texture of `BonesPerRow x 3` by `rowCount`; when `dirty` is
   set, `SetPixelData` + `Apply(false)` and clears it; sets globals `_ToolkitPoseRowTex` and
   `_ToolkitPoseRowTexelParams` (width, height, 0, 0). `RGBAFloat`, not the `RGBAHalf` of the first draft: the CPU
   copy is `float4`, and converting 200k texels a frame would cost more than the 1.5 MB it saves.
6. Release (ragdoll switches off): `VatPoseRowProperty` = -1 on the group entities, free the row,
   `ActorPoseRow.row = -1`.
7. Freeze (MV-D18): `RagdollFreezeSystem` advances `RagdollState.awakeSeconds` and enables `RagdollFrozen` by
   `RagdollFreezeRule`; a frozen actor is skipped by solve, probes and apply, and keeps its row.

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

### 4.1 How this is run (parallel, and cheap on tokens)

The work is cut so that most tasks create a **new small file** instead of editing a large one, and so that every
task in a wave touches different files. A wave is spawned as one message of parallel workers and gated once.

- **Tiers.** Sonnet `worker` edits, Sonnet `verifier` checks, Haiku greps only. No subagent touches Unity MCP.
- **Contracts first.** Wave 0 lands every shared type. §3's signature block is the only shared context after that;
  a brief pastes the two or three signatures its task needs and nothing else. No worker reads another worker's file.
- **Brief = header + task line.** The header below is pasted once per brief. The task line gives files, reads,
  fixture. Nothing is restated from §1 to §3 unless the task line names the decision id.
- **Reads are by member, not by file.** "grep `SampleTransformTrack`, read 40 lines either side." The large files
  (`ActorBaker.cs` 1050, `VatBakePanel.cs` 834, `RigAsset.cs` 561) are never read whole; logic goes in a new file
  and the large file gets a hook of a few lines.
- **Worker gate is one assembly** (`devloop.py gate <assembly>`, about 5 s), not the whole package. The
  orchestrator gates the package once per wave, then runs only the fixtures that wave added.
- **Fixtures only where listed.** Plain data, hooks and UI wiring get none. Every listed fixture is shown to fail
  with its fix reverted, or deleted.
- **Verifiers only on the three silent-failure tasks** (W2, W5, W6: baking and enableable filters). Everything
  else is trusted on gate plus fixture. The orchestrator does not re-read worker output.
- **Tasks are sized for about 20 turns.** A HIGH or OVER ledger line means the next task in that family is split,
  never that the agent is resumed.
- **Optional:** after Wave 0, tracks B (bake), R (runtime form) and D (ragdoll rows) share no files and can run as
  three `/worktree-run` leads instead of waves. Use this only if no peer session is on trunk.

Brief header (paste as is):

```
Spec: Vault/Specs/AnimationPackage/A115_MergedVatGroupsAndRagdoll_Spec.md (read only the sections named below).
Rules: no var, no single-letter names, never .Run() a job, comments one line of why. Package code is in namespace DotsAnimationToolkit.
Edit only the files named. Read only the members named (grep, then 40 lines either side). Do not use Unity MCP.
Verify any Unity or Entities API you call in Library/PackageCache before using it.
Before reporting run: python Tools/devloop/devloop.py gate <assembly named in the task>. Exit 2 is not a pass.
At turn 20 stop editing and report. Report in 15 lines or fewer: files changed, gate result, anything you could not do.
```

### 4.2 Phase 0 — measure and probe (orchestrator; nothing ships)

- [ ] **T0** Baseline gate; record EditMode and PlayMode totals in §7.
- [ ] **T1** Measure in the Editor. One scene, one camera, 500 units, four runs: layered as today; a hand-made
  stand-in for the merged form (garment pieces replaced by one mesh per material); 500 settled layered corpses;
  32, 64 and 128 live ragdolls stepping at once (use the package's sample rig if the game has none with bodies).
  Record entity count, frame time, main-thread time of the transform, sampling and ragdoll systems, draw calls.
- [ ] **Probes.** P1 to P4 go out in one message; each report is 20 lines or fewer and lands in §7.
  - **P1** (verifier) `ActorBaker`: what a part entity receives, and the smallest change so a merged piece's
    GameObject bakes no entity while a group entity is created in its place. Name the methods.
  - **P2** (verifier) `ClipSampler.SampleTransformTrack` / `SamplePose`: can one target be sampled at one time
    from inside a job, including a blend in progress? Name the call capture would make.
  - **P3** (verifier) `Shaders/Includes/ToolkitVat.hlsl`, `VatMeshPreparer`, `VatMaterialUpgrader`: what the mesh
    must carry, how the bone texture is bound, and which graphs the live unit materials use.
  - **P4** (Haiku) Surface type and render queue of the materials on `Prefabs/Units/MaleCitizen.prefab`: opaque
    with alpha clip, or transparent.
  - **P5** (`execute_code`) Editor-side sampling of one transform track against runtime `ClipSampler` at the same
    time. They must match, or B3 gets a shared function first.
  - **P6** (`execute_code`) Step `RagdollSolver.Step` with no `World` on the sample rig; confirm it settles.
  - **P7** (`execute_code`) Write 32 rows of a 1024-row `RGBAHalf` texture with `SetPixelData` + `Apply` per
    frame; record the cost.
- [ ] **Gate (MV-Q2).** Numbers and a recommendation in §7. Under a 20% saving of animation plus transform
  main-thread time at 500 units: stop and report. Then fix any task line below that a probe answer changes.

### 4.2b Wave X — citizen content (game side; runs beside Waves 0 and 1, shares no files with them)

The test character needs a rig, clips and ragdoll bodies before W-accept. All of it is filler, made by code, and
replaced when real animation exists.

| Id | Who | Files | Does |
|---|---|---|---|
| X1 | orchestrator (Editor) | none | run the `Stitch Punk/Content Authoring` menu steps and its `G5 - Verify`; record what still works. Decides how much of X2 is new |
| X2 | worker | new `Assets/_Scripts/Editor/ContentAuthoring/CitizenFillerClips.cs` | one menu step that writes a filler **GetUp** clip (rise from flat) into the citizen's clip set and adds it to the profile's Action layer (Idle, Walk and Attack came back with the restored content, §7). Keys are written through the helpers in `MaleCitizenContentAuthoring` (`GetOrCreateClip`, `MintOrReuseAnimationName`); read those two members only |
| ~~X3~~ | — | — | not needed: the restored rig carries its 11 ragdoll bodies (§7) |
| X4 | worker | new `Assets/_Scripts/Editor/ContentAuthoring/CitizenFillerSheets.cs` | one menu step (MV-Q4): for each garment below, pack the members' textures into one sheet (a part with no texture gets a white cell), write a UV-remapped copy of each member's mesh, make one material per garment as a copy of the first member's material on the sheet, and assign both on the prefab. Outputs under `Assets/Art/CutoutSheets/CitizenFiller/`. Re-running overwrites in place |
| X5 | orchestrator (Editor) | assets | run X2 to X4's steps, wire the profile onto the prefab, rebake, watch one citizen walk, and capture it before and after X4. The two captures must look the same |

Filler garments (part names from the prefab; X1 confirms each garment's members carry the same tints, and splits
a garment where they do not):

- **Jacket:** Torso, LeftJacket, RightJacket, RightJacketInside, LeftUpperArm, LeftLowerArm, RightUpperArm, RightLowerArm
- **Trousers:** Pelvis, Belt, LeftUpperLeg, LeftLowerLeg, RightUpperLeg, RightLowerLeg
- **Feet:** LeftFoot, RightFoot
- **Hands:** LeftHand, RightHand
- **Eyebrows:** LeftEyeBrow, RightEyeBrow (MV-D16; expected to bake as a plain group)
- `Eyes` is already one part on this prefab, so MV-D16's eye pair needs nothing here.
- Left separate: BaseHead, Hair, Ear, Nose, Mouth, Mustache, Facedetails, Faceware, Neck, Buldge.

Gate `StitchPunk.Editor` after X2 to X4. Filler clips get no fixtures.

### 4.3 Wave 0 — contracts [parallel-safe, 3 workers, no fixtures]

| Id | Files | Does | Reads |
|---|---|---|---|
| C1 | `Authoring/Assets/RigAsset.cs` | `RigMergeGroup` (with `memberNodePaths`), `mergeGroups`, `forceLayeredForm`; ids minted in `EnsureStableIds` | `EnsureStableIds`, `RigTargetDefinition` |
| C2 | `Authoring/Assets/VatTextureSetAsset.cs` | `VatPartTextures.mergeGroupId` (0 = ordinary part), `isPlainGroup`; `TryGetGroupPart` | `VatPartTextures`, `TryGetPart` |
| C3 | new `Runtime/Components/MergedGroupComponents.cs`; `Runtime/Components/RagdollComponents.cs` | §3 runtime components and the `MergedRigBlob` types; `RagdollBody.mergedBone` defaulting to group -1; `RagdollFrozen`; `RagdollConfig.maxAwakeSeconds` (default 4) and `RagdollState.awakeSeconds` (MV-D18) | `RagdollBody`, `RagdollConfig`, `RagdollState` |

Gate the package. Commit `A115-C1..C3:`.

### 4.4 Wave 1 — pure logic [parallel-safe, 8 workers, all new files]

| Id | Files | Does | Fixture (same task) |
|---|---|---|---|
| B1 | new `Editor/MergeGroups/MergeGroupValidation.cs` + `Tests/EditMode/MergeGroupValidationTests.cs` | MV-D8 refusals by name; MV-D17 plain or VAT; a non-target piece resolves to its nearest target ancestor's bone, and is refused when that ancestor is not in the group | other material refused; foreign flipbook refused; rigid pair is plain; rotating member is VAT; a non-target flap rides its parent's bone |
| B2 | new `Editor/MergeGroups/MergeGroupMeshBuilder.cs` + `Tests/EditMode/MergeGroupMeshBuilderTests.cs` | one mesh per group, draw order, bone index per vertex. Reads `CutoutAssemblyMergedWriter.TryBuildMergedMesh` | every vertex weights fully to its piece's bone; triangles in draw order |
| B3 | new `Editor/MergeGroups/MergeGroupClipBaker.cs` + `Tests/EditMode/MergeGroupClipBakerTests.cs` | MV-D6 rows, root-relative. Reads `ClipSampler.SampleTransformTrack` and P5's answer | child with a 90 degree key matches its root-space matrix at first, middle, last frame |
| B4 | new `Runtime/Sampling/PoseRowAllocator.cs` + `Tests/EditMode/PoseRowAllocatorTests.cs` | take, free, exhaustion | each row handed out once; freed rows reused; exhaustion returns -1 |
| B5 | new `Runtime/Sampling/MergedPoseMath.cs` + `Tests/EditMode/MergedPoseMathTests.cs` | body world pose to group-relative bone row and back; `SampleMergedBoneRootPose` (P2: `ClipSampler.CompositeLayers` per bone, composed up the blob's parent chain, same rotation order as `TransformApplySystem`). Reads `ApplyRagdollJob.Execute` for the box-centre rule | round trip within 1e-4, with a rotated and scaled group; a two-bone chain's child matches parent x child by hand |
| B6 | new `Editor/MergeGroups/RagdollDeathClipRecorder.cs` + `Tests/EditMode/RagdollDeathClipRecorderTests.cs` | MV-D12: step `RagdollSolver.Step`, return per-body tracks. Lifts the body-building and stepping loop of `RagdollPreviewSimulation` and the ground contacts of `RagdollPreviewProbe.BuildContacts` (P6); reads `ApplyLaunchImpulse` | same seed gives the same tracks; no body ends below the ground plane (a still-moving last frame is reported, not refused) |
| B7 | `Shaders/Includes/ToolkitVat.hlsl` | `_VatPoseRow` >= 0 reads the global pose-row texture, point sampled, no blend. This is the include's first global; its "no globals" header comment is corrected | none; seen in Wave 5 captures |
| B8 | new `Runtime/Sampling/RagdollFreezeRule.cs` + `Tests/EditMode/RagdollFreezeRuleTests.cs` | MV-D18 as a pure function: from sleeping flag, awake seconds and the limit, say whether the actor freezes this frame | freezes on sleep; freezes at the limit; does not freeze before either |

Gate the package, run the seven new fixtures, commit `A115-B1..B8:`.

### 4.5 Wave 2 — wiring [two messages: W1 to W8 (10 workers), then W9, which touches files W5 to W7 own neighbours of]

| Id | Files | Does | Fixture |
|---|---|---|---|
| W1 | `Editor/VatBaking/VatTextureSetBuilder.cs` | call B1 to B3; write group parts, ranges per (clip, group), socket tracks; hash covers membership | none; W-accept below |
| W2a | new `Authoring/Baking/MergedGroupBaking.cs`; hooks in `Authoring/Baking/ActorBaker.cs` (`Bake`, after the rig and VAT set resolve) and `Authoring/Baking/RigTargetBaker.cs` (`Bake`, early return for a merged piece after the `effectiveRig` check) | one additional entity per group (mesh, material, VAT properties, `_VatPoseRow` = -1, parented to the actor's visual root); the `MergedRig` blob; `DependsOn` the rig and the VAT set; MV-D9 fallback to layered | verifier |
| W2b | new `Authoring/Baking/MergedPieceStripBakingSystem.cs` | post-bake: the renderer entities Unity's own baker made for merged pieces are removed from the unit (a baker cannot touch another GameObject's entity, P1); children of a merged piece that stay are re-parented to the visual root and marked to follow their socket | verifier |
| W3 | new `Runtime/Systems/SocketFollowPartSystem.cs` + `Tests/PlayMode/SocketFollowPartTests.cs` | MV-D14. Reads `SocketClipTrackBlob`, P2's answer | a following part lands on the baked sample composed with its own track |
| W4 | new `Runtime/Systems/PoseRowTextureSystem.cs` | owns the texture and the allocator singleton; uploads only when dirty; sets the global texture | none |
| W5 | `Runtime/Systems/RagdollCaptureSystem.cs` + `Tests/PlayMode/MergedRagdollCaptureTests.cs` | take a row; seed merged bodies from the clip pose (P2) | seeded pose equals the baked bone matrix for the layer's time within 1e-3; verifier |
| W6 | `Runtime/Systems/RagdollApplySystem.cs` + `Tests/PlayMode/MergedRagdollApplyTests.cs` | merged bodies write their row through B5; `_VatPoseRow` set. Node bodies keep their every-frame rewrite until the actor is frozen | a moved body changes its row entry and no node; verifier |
| W7 | `Runtime/Systems/RagdollReleaseSystem.cs` + `Tests/PlayMode/MergedRagdollReleaseTests.cs` | free the row; `_VatPoseRow` = -1 | after release the row is taken again by the next request |
| W8 | `Authoring/Baking/RagdollBodyResolver.cs` | fill `mergedBone` for bodies whose target was merged | none |
| W9 | new `Runtime/Systems/RagdollFreezeSystem.cs` + `Tests/PlayMode/RagdollFreezeTests.cs`; one-line skips in `RagdollSolveSystem.cs` and the two probe systems | MV-D18: count awake seconds, enable `RagdollFrozen` through B8's rule, clear it on release. A frozen actor is skipped by solve, probes and apply, and its parts are not re-sampled (the frozen flag, not `RagdollActor`, is what sampling tests, so actors that never ragdoll are unaffected: Gotchas, "A ragdoll must re-write its pose every frame") | a frozen actor's nodes keep their pose for 10 frames with no ragdoll write; revive clears the flag and sampling resumes |

Gate the package, run the five new fixtures. **W-accept (orchestrator):** bake the MV-Q1 character in memory
(never through `WriteSet`, which calls `SaveAssets`): one part per group, texture of `pieces x total frames`.
Commit `A115-W1..W9:`. This closes **0.70.0** content except UI.

### 4.6 Wave 3 — editor UI [Editor UI hard rule]

Before captures of the Rigs tab and VAT Bake tab first (orchestrator, one pass). Briefs name
`Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md` and audit R01, R04, R07, R08, R14, R17.

| Id | Files | Does |
|---|---|---|
| U1 | new `Editor/ClipEditor/Authoring/RigMergeGroupsElement.cs`; hook in `RigsPanel.cs` | groups listed beside targets, suggested by material; pieces assigned by clicking them in the preview; members coloured |
| U2 | `Editor/VatBaking/VatBakePanel.cs` (members named after a Haiku grep) | groups shown as bake parts, B1's report, plain or VAT stated per group |
| U3 | new `Editor/VatBaking/DeathClipGeneratorElement.cs`; hook in `VatBakePanel.cs` | big primary action "Generate deaths", direction and variant counts beside it (MV-Q3) |

U1 and U2 run in parallel; U3 follows U2 (same panel file). Gate, then after captures, then the orchestrator
drives each new control on and off and judges the captures. The A103 Baked VAT toggle is driven once to confirm
it shows the merged form; no task unless it does not.

### 4.7 Wave 4 — game [parallel-safe, 4 workers; gate the `StitchPunk.*` assembly named]

| Id | Files | Does |
|---|---|---|
| G1 | `Assets/_Scripts/Systems/SpawnInitSystemGroup/DesignApplySystem.cs` | tints, flash, selection colour go to the group entity for merged pieces |
| G2 | new `Assets/_Scripts/Systems/HealthSystemGroup/DeathTierSelectionSystem.cs`; `FakeRagdollDeathSystem.cs` | MV-D13 budget; baked tier picks a death clip by hit direction plus a random variant. The budget counts ragdolls that are not yet frozen (MV-D18), so a frozen corpse gives its slot back |
| G3 | `Assets/_Scripts/Systems/AnimationSystemGroup/FakeRagdollPoseSystem.cs` | merged units: keep the root arc, skip limb rotation |
| G4 | the save system file a Haiku grep names for corpse restore | rewrite a loaded corpse's row from `RagdollBody.state` |

In parallel the orchestrator does **G5**: the graphs the citizen really draws with (`Assets/Shaders/Graphs/2DPaintedShader.shadergraph`, and `2DShader.shadergraph` if a garment uses it; not `MaleNPC`, P3) take the VAT stage and pose-row read, through the
`shader-edit` skill (graph surgery needs its validation scripts, so it is not delegated).

### 4.8 Wave 5 — verification (orchestrator)

- Editor pass: refresh, console clean, rebake, play.
- Captures: one unit killed mid-walk, the frame before and the first ragdoll frame, side by side. They must match.
- T1 repeated with the real merged form, plus 200 corpses at rest and a 100 against 100 fight.
- Full EditMode and PlayMode suites once.
- `CHANGELOG.md`, `package.json` (0.70.0 and 0.71.0, or one bump if built in one sitting), `Documentation~/`
  page for merged groups, `ragdoll.md`, vault notes `AnimationToolkit.md`, `Systems_Animation.md`, `Gotchas.md`,
  `Contracts.md`.
- `git mv` to `Verification/` with a `verify-merged-vat-groups.md` checklist.

### 4.9 Budget

About 32 subagents: 4 probes, 3 + 3 + 7 + 8 + 3 + 4 workers, 3 verifiers. Five package gates, one full test run.
The orchestrator's own Editor work is Phase 0, W-accept, the UI captures, G5 and Wave 5.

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
- Authoring ragdoll bodies for the game's rigs (`Specs/RagdollTuning_System.md`). Phase 4 needs them on
  the test character.
- Baked deaths that react to slopes or walls.

## 7. Log

- 2026-12-06 — specced. Grounding in §1. Owner calls MV-D1 to MV-D5 from the same conversation. A first draft
  spawned part entities on death and destroyed them on revive; it was dropped the same day when the owner set the
  target at hundreds of corpses (MV-D10 replaces it).
- 2026-12-06 — owner: eyes merge as a pair, eyebrows merge as a pair, rest of the face stays separate (MV-D16).
  MV-D8 widened to allow one shared flipbook per group; MV-D17 added so a rigid pair needs no VAT.
- 2026-12-06 — owner: the test character is the citizen prefab (MV-Q1 closed). Grounding found its profile
  missing and its parts on about 30 materials; Wave X and MV-Q4 added.
- 2026-12-06 — owner: filler sheets for the test (MV-Q4 closed). X4 and the filler garment list added.
- 2026-12-06 — owner accepted the 8 x 3 death set (MV-Q3 closed). Start prompt: `Spencer/Prompt_A115_MergedVatGroups.md`.
- 2026-12-06 — §4 recut into parallel waves with a shared brief header and a signature block, at the owner's
  request for a parallel, token-aware build. Task ids changed; decisions did not.

### Phase 0 (2026-12-06, orchestrator) — numbers, probe answers, recommendation

**T0 baseline.** Package gate pass. EditMode 1539 / 1539, PlayMode 455 / 455 (both re-run green after the two
changes below).

**Two things had to change before anything could be measured (both kept; Wave X needs them either way):**

- **X1 answer: the citizen's content was restored from git, not re-authored.** `NewRig.asset`, `NewClipSet.asset`
  and `MaleCitizen.profile.asset` (deleted in `da3a2ed0`) came back from `da3a2ed0^` into
  `Assets/ScriptableObjects/Animations/` with their old guids. Everything still resolves: 20 targets matching the
  prefab's 20 `RigTargetAuthoring` ids, 13 clip slots (Idle, Walk, MeleeContinuous, Blink, DeathFace and the
  east-facing copies; three slots are null), 6 profile layers, **11 ragdoll bodies**. So X3 is not needed, and X2
  shrinks to a GetUp clip (Idle, Walk and Attack exist). `MaleCitizenContentAuthoring`'s menu steps still point at
  the right paths again.
- **A citizen with a profile could not bake at all.** Its root archetype was 15,936 bytes and the subscene import
  threw "Entity archetype component data is too large". The toolkit's three ragdoll buffers were 5.5 KB of that
  (`RagdollBody` 3,088, `RagdollRestPose` 1,552, `RagdollWorldContact` 848, all `InternalBufferCapacity(16)`).
  They are now `InternalBufferCapacity(0)` in `RagdollComponents.cs`. The subscene needed one forced reimport
  afterwards. The root still has 131 component types and **chunk capacity 1** (one unit per 16 KB chunk); that is a
  game-side cost outside this spec, passed to the session doing the performance pass.

**T1 method.** `Scenes/Sandbox/TestArea.unity` in Play mode, 500 citizens (2 baked + 498 `EntityManager.Instantiate`) in a
25-wide grid in front of the game camera, playing Idle on the Base layer, all `AnimVisible`. AI and movement groups
disabled (with them on, `DStarLiteSystem` alone was 169 ms a frame and hid everything else). Job markers on worker
threads cannot be read by `ProfilerRecorder`, so the cost figures were taken with `JobsUtility.JobWorkerCount = 0`:
every job then runs on the main thread and a system group's marker is its whole CPU cost. Each figure is the mean
of 50 to 1,600 frames. Run-to-run spread between two Play sessions was about 25%, so read these as sizes, not
decimals. Editor, not a build.

| 500 units | Entities | Toolkit animation (ms) | TransformSystemGroup (ms) | Sum (ms) | Frame, 19 workers (ms) | Main thread, 19 workers (ms) |
|---|---|---|---|---|---|---|
| Layered as today (39 entities, 20 sampled parts a unit) | 19,894 | 4.50 (4.42 and 4.50; 3.26 in a second session) | 6.27 (6.05 and 6.27; 5.16) | 10.77 | 31.7 | 17.7 |
| Merged stand-in (24 entities, 5 sampled parts a unit) | 12,394 | 1.51 | 1.69 | 3.20 | 22.8 | 9.7 |

- **Saving: 70% of animation plus transform CPU** (7.6 ms of 10.8 at 500 units), against a gate of 20%. The whole
  frame fell 28% and the main thread 45% with normal workers.
- The stand-in is the section 4.2b garment list applied at runtime: the 20 garment pieces of each unit reduced to
  one renderer each for Jacket, Trousers, Feet and Hands (no sampling, parented to the visual root) and one
  eyebrow part; Neck, BaseHead, Eyes, Mouth still sampled. It leaves out two small costs the real form adds
  (three floats a frame per group entity, one socket sample for the neck) and it draws one quad per group instead
  of the merged mesh.
- **Draw calls barely move:** 902 to 805 BRG draw calls, SetPass about 400 in both. The citizen's 30 materials are
  what cost here, and merging entities does not change that. The filler sheets (X4, one material per garment)
  are what cut it; that part is not measured yet.
- With normal workers the same systems show 0.33 ms (toolkit) and 0.06 ms (transform) of main-thread time, so the
  saving is job time and whatever the main thread waits for, not main-thread script time.

| Live ragdolls among 500 layered units | Ragdoll group, all CPU (ms a frame) |
|---|---|
| 0 | 0.20 |
| 32 | 3.23 |
| 64 | 6.78 |
| 128 | 13.60 |
| 500 | 48.2 |
| 500 forced asleep | 27.2 |

- **A live ragdoll costs about 0.1 ms of CPU a frame, and the cost is linear.** These were taken at 14 to 25 fps,
  where the solver runs several substeps a frame, so at 60 fps a ragdoll costs roughly a third of that. It is job
  work and spreads over workers (500 awake ragdolls cost 0.6 ms of main-thread time with 19 workers).
- **A sleeping layered corpse is not cheap today: 500 of them cost 27 ms of CPU a frame**, more than half of what
  they cost awake. The ragdoll group re-writes every node's pose each frame while asleep (Gotchas: "A ragdoll must
  re-write its pose every frame, including while asleep") and the contact probes still run. MV-D3 is not met
  today by a wide margin; a held pose row removes this cost for merged bodies.
- **The citizen's ragdolls never fall asleep.** After 20 s all 500 were still awake: median body angular speed 0.36
  rad/s against a 0.05 threshold, sleep timer never above 0. The bodies jitter on the ground. This is ragdoll
  tuning (section 6 puts body authoring out of this build), but it bears on two tasks: see the changed rows below.

**Probes.**

- **P1 (ActorBaker).** Part entities are not made by `ActorBaker`. Each piece's own `RigTargetBaker.Bake`
  (`Authoring/Baking/RigTargetBaker.cs:23`) calls `GetEntity` and adds the part components; Unity's built-in
  `MeshRenderer` baker adds the renderable ones; `RigBindingBakingSystem` (post-bake) appends `RigPartRef`. Nothing
  in the package strips a child entity or builds a renderable entity from a mesh and a material today. Smallest
  change: an early return in `RigTargetBaker.Bake` for a merged piece (after the `effectiveRig` check at :47), a
  hook in `ActorBaker.Bake` (after the rig and VAT set resolve, :42-45) that creates one additional entity per
  group, and **a post-bake system that removes the merged pieces' renderer entities**, because a baker cannot
  touch another GameObject's entity. `DependsOn` the rig and the VAT set (pattern: `DependsOnVatTextures`,
  `ActorBaker.cs:565`). Merged pieces must stay in the clip registry's target list.
- **P2 (ClipSampler).** One target at one time can be sampled in a Burst job:
  `ClipSampler.CompositeLayers(ref ClipRegistryBlob, in NativeArray<PlaybackLayer>, targetIndex, in TargetRestPose, false, out TargetPose)`
  includes the crossfade and all layers. **What is missing is everything around it for a piece with no entity:**
  no blob holds a target's parent index or rest pose (rest pose is a component on the part entity, the parent
  chain is entity `Parent`), `RigPartRef` lists only parts that have entities, and `CaptureRagdollJob` reads
  neither `PlaybackLayer` nor `ClipRegistry`.
- **P3 (shader).** Bone-matrix flavour: `VatBoneSkin` in `ToolkitVat.hlsl:109`, bone indices in UV1 and weights in
  UV2 (`VatMeshPreparer`), three texels per bone, frame on the Y axis, `_VatTexelParams` = (width, height,
  rowsPerFrame, boneCount). Per instance: `_VatFrameA`, `_VatFrameB`, `_VatBlend`. Per material: `_VatBoneTex`,
  `_VatTexelParams` (so one bone texture per material, which fits one material per garment).
  `VatMaterialUpgrader` refuses two parts sharing a material. **The citizen draws with
  `Assets/Shaders/Graphs/2DPaintedShader.shadergraph` (24 materials), `2DShader.shadergraph` (3) and URP Lit (3:
  health bar and selection). None has a VAT vertex stage.** `MaleNPC.shadergraph` has the VAT properties but no
  skinning node and no citizen material uses it. Nothing in the include reads a global texture.
- **P4 (materials).** 34 renderers, 30 materials, 27 textures. The garment and body materials are opaque alpha
  clip (queue 2450, ZWrite on, cutoff 0.5 or 0.46). Only `Faceware` and `Selected` are transparent (queue 3000),
  and neither is in a garment. **Draw order inside a merged group is settled by depth, not by sorting**, so the
  section 3 draw-order risk does not apply to this character; pieces need only keep their z offsets.
- **P5 (editor sampling).** The editor has no second sampler. `RegistryTargetPoser.Rebuild(rig, clipSets)` builds
  the real `ClipRegistryBlob` in the editor and `PoseTargets` calls `ClipSampler.SamplePose`. Run on the citizen:
  outcome Built, 10 clips, 20 targets. B3 samples through it and needs no shared function first.
- **P6 (solver with no World).** Already done in the package: `Editor/ClipEditor/Preview/RagdollPreviewSimulation`
  steps `RagdollSolver.Step` and `RagdollPreviewProbe.BuildContacts` supplies ground contacts, both with no
  `World`. It is tied to `ClipPreviewController`'s transforms, so B6 lifts its body-building and stepping loop.
  **It was not shown to settle:** in play the same rig never sleeps (above).
- **P7 (pose-row upload).** A 96 x 1024 `RGBAHalf` texture (768 KB), 32 rows rewritten a frame: writing into
  `GetPixelData` in place and calling `Apply(false)` costs 0.003 ms on the main thread; `SetPixelData` from a
  second array costs 0.35 ms. W4 writes in place.

**Recommendation (MV-Q2): go.** The saving is 70% against a 20% gate, and the corpse measurement makes the pose-row
half more valuable than the spec assumed. Live-ragdoll budget: **keep the default of 32** (about 1 ms of job CPU at
60 fps). Six task changes follow from the probes; none changes a decision:

1. **W2 grows a blob and a post-bake step.** The actor needs a small baked table for merged pieces: per merged
   bone its target index, parent (another merged bone, an unmerged part entity or the root) and rest pose. W5 and
   W3 read it (P2). W2 also needs the post-bake system that removes merged pieces' renderer entities (P1). Split
   W2 in two tasks.
2. **Merge groups must take pieces that are not rig targets.** Half the citizen's garment pieces (LeftJacket,
   RightJacket, RightJacketInside, Belt) are plain child renderers with no `RigTargetAuthoring`. `RigMergeGroup`
   needs member node paths as well as `memberTargetIds`; a non-target piece rides the bone of its nearest target
   ancestor. Changes C1, B1, B2.
3. **G5 targets `2DPaintedShader.shadergraph`** (and `2DShader` if a garment uses it), not `MaleNPC`.
   B7's pose-row read is the include's first global texture; its header comment says "no globals" and must change.
4. **B6's fixture changes.** "Final frame speed under the sleep threshold" cannot pass on this rig. The clip is a
   fixed 1.5 s (MV-Q3) and clamps on its last frame, so the fixture is: same seed gives the same tracks, and no
   body ends below the ground plane. A clip whose last frame is still moving is reported, not refused.
5. **X2 and X3 shrink** as described under X1. Ragdoll settling for the citizen rig goes to
   `Specs/RagdollTuning_System.md`; until it is tuned, a live-tier corpse is put to sleep by a time limit
   in G2 (owner call if he would rather wait for tuning).
6. **W6 keeps the node bodies' every-frame rewrite as it is** (the Gotchas rule) and only merged bodies stop
   writing when asleep, so the saving on a corpse is in proportion to how many of its bodies are merged (the
   citizen: 10 of 11; the head stays a node).

- 2026-12-06 — **owner: go (MV-Q2).** He added MV-D18: a ragdoll is for the fall and turns off once the body is
  down. Task rows changed to match the six Phase 0 findings and MV-D18: C1, C3, B1, B5, B6, B7 edited; B8, W2b and
  W9 added; W2 became W2a; X2 cut to GetUp; X3 dropped; G2 and G5 edited. The "sleep by a time limit in G2" idea in
  finding 5 is replaced by MV-D18 in the package.

### Build log, Waves 0 to 2 (2026-12-06)

Deviations from the plan, each made by the orchestrator:

- **Built in a worktree** (`.claude/worktrees/a115`, branch `spec/a115`) because a peer session held the Editor and
  trunk all night. The single-assembly gate cannot see a branch's new types in a sibling assembly, so every worker
  gated the whole package (about 20 s).
- **Contract files the orchestrator wrote** so parallel workers shared types: `Editor/MergeGroups/MergeGroupTypes.cs`,
  `Authoring/Baking/MergedBakeLinks.cs`, and the "Wave 2 contracts" block in section 3.
- **Section 3 signatures that changed:** `RigMergeGroup.stableId` is a `uint` (there is no `StableId` type);
  `MergeGroupClipBaker.BakeBoneRows` takes the clip set as well (the registry needs it); `MergedBone` stores
  `groupIndexPlusOne` so the zero value means "drives its node"; `MergedBone.boneIndex` is the actor-wide bone
  index, which is also the bone's column in the pose row.
- **W2 became W2a, W2b and W2c.** W2c (`MergedBoneLayout`) is the one place that numbers bones; the baker, the strip
  step and the ragdoll body bake all read it. The bake records `boneTargetIds` and `pieceNodePaths` on each group
  part so the baker never runs validation.
- **A merged group draws with its own material copy** (`VatPartTextures.mergedMaterial`, written by the bake with
  the bone texture bound). The group's own material stays on the layered pieces, so the MV-D9 fallback still draws.
- **Merged pieces are removed with Unity's `BakingOnlyEntity` tag**, set in `BakingSystemGroup` (before
  `LinkedEntityGroup` is built), not by destroying entities.
- **Group entities are made drawable by a baking system in the Runtime assembly**
  (`MergedGroupRenderBakingSystem`, `RenderMeshUtility.AddComponents`): the Authoring assembly has no reference to
  Entities Graphics, and adding one makes the offline gate unusable until the Editor reopens.
- **MV-D17 is recorded but not acted on.** A plain group still bakes a bone texture (one bone or a few), because
  nothing draws a texture-less group mesh yet. Cost: one tiny texture per plain group. Open.
- **MV-D14 followers sample the clip themselves** (`SocketFollowPartSystem` + `MergedPoseMath`), not a baked
  socket track. They run after the ragdoll group so a hat on a ragdolling head is not a frame late.
- **Pose-row texture is `RGBAFloat`, 192 x 1024**, with a 64-bone limit per unit (a rig over it bakes layered, with
  a warning). `Apply` uploads the whole texture on any frame a live merged ragdoll wrote; there is no partial
  upload without a `GraphicsBuffer`. Rows of destroyed actors are swept every 30 frames.
- **A merged unit that cannot get a pose row does not ragdoll**: capture switches `RagdollActor` back off. The game
  reads that as "play a baked death" (G2).
- **MV-D18 freeze:** `maxAwakeSeconds` default 4 s. A frozen actor skips the solver and both contact probes. Its
  node bodies are still written each frame (the animation would stomp them otherwise); only merged bones cost
  nothing once frozen.

Verifier findings fixed before the first Editor bake: transform flags (`ManualOverride`, not `None`), mirrored
pieces in the rest pose, the merged root under a scaled billboard node, the 64-bone limit, nothing released a pose
row, scale lost through a ragdoll on a scaled unit, a full row table left bodies unseeded, one corpse forced a
texture upload every frame, frozen layered corpses snapped back to the animation.

Open after Wave 2:

- Removing every merge group from a rig and re-baking leaves a follower's `Parent` and `SocketFollow` in the
  baking world until the subscene is reimported.
- A sampled, animated scale on a merged bone is not kept through a ragdoll (the rest scale is used).
- Two rig targets on one node get two bones; followers and parent lookups see only the first.


### Build log, first Editor block (2026-12-06, commits 8868947d and 06deebe2)

Content and bake, on `Assets/Scenes/Sandbox/TestArea.unity` with two citizens:

- Filler garment sheets and five merge groups written by `CitizenFillerSheets` (Jacket 5 targets + 3 other pieces,
  Trousers 5 + 1, Feet 2, Hands 2, Eyebrows 2). The bake wrote five group parts (Jacket 5 bones / 32 vertices,
  Trousers 5 / 24, the other three 2 / 8), 55 clip ranges, and a merged material per group with `_VatEnabled` = 1.
- A unit's `LinkedEntityGroup` went from 39 entities to 25. 16 bones, 11 ragdoll bodies, 4 followers.
- Tests in the Editor: 33 EditMode and 32 PlayMode (every ragdoll and merged fixture) pass.

Defects found by running it, both fixed:

- `ApplyRagdollJob` could not be scheduled when no pose-row store exists (seven older ragdoll fixtures failed).
  The texel array is now marked as allowed to be unassigned.
- A merged ragdoll's bodies flew tens of metres. A merged root body has no node, so the capture and solve jobs
  found no billboard frame and simulated in the world XY plane while the bodies were seeded in the tilted
  billboard plane. Both jobs now take the frame from the merged root's world rotation. After the fix the bodies
  collapse in place and come to rest (velocities 0 by step 60).

Deviations and facts for later waves:

- G5: the stage has an `_VatEnabled` input (default 0 on `2DPaintedShader` and `2DShader`, 1 on
  `ToolkitVatCrowdUnlit`, which was converted in place). A material without it set passes the vertex through.
- Plain groups (MV-D17) are baked as VAT like the others: nothing drew them otherwise.
- `RightJacketInside` uses `2DShader` in the prefab but rides the Jacket group's material once merged.
- The citizen draws white in play: every citizen material has no texture and the tint arrives at runtime (G1).
- G4 needs no code: the game does not save corpses (`PersistentSaveSystem.cs:24-27`, query `.WithDisabled<Dead>()`;
  line 176 "Dead minions are skipped; they despawn on reload"). If corpses are ever saved, capture needs a way to
  take a row and write it from restored body states instead of seeding them.

Open after this block:

- A ragdoll switched on by hand was shoved hard by the unit's own physics collider (bodies settled only after
  the collider was removed). Whether the real death path already removes it is being checked in G2.
- The kill-frame captures taken in this block are not usable (the first unit was thrown by its collider, the
  camera framing was poor). The match of the frame before and the first ragdoll frame is not yet shown.
- The game's `RagdollReviveSystem` switches a hand-enabled ragdoll off on a living unit; tests by hand disable it.

### Build log, Waves 3 and 4 and the second Editor block (2026-12-06 to 12-07)

Built (merge d1e499b3, fixes dc836242):

- U1 `RigMergeGroupsElement` in the Rigs tab: group list (swatch, name, material, count, remove), the selected
  group's pieces, Suggest groups, Add group, Add piece popup, refusals, Draw layered toggle. Click a piece in the
  preview to assign it (`RigSourcePreviewElement.PiecePicked`, ray against each renderer's triangles, nearest wins).
- U2 `MergeGroupBakeRowsElement` in the Bake tab, and Bake is reachable for a rig with merge groups and no skinned
  mesh (`BakeMergeGroupsOnly`). There was no parts list before; the rows are their own card.
- U3 `DeathClipWriter` + `DeathClipGeneratorElement`: clips "Death_<d>_<v>", once, keyed every frame as offsets
  from rest (position) and ZXY Euler degrees (rotation), parent-relative.
- G1 group entities get `BodyPartTint`, secondary, tertiary, `BodyPartFlash`, `InteractableVisual`, `BaseParent`
  at bake (`CharacterRigBakingSystem`); `MergedGroupDesignSlot` copies the anchor piece's slot through the new
  bake-only `MergedGroupAnchorPiece`; spawn and design change colour groups; wind-up flash reaches groups.
- G2/G3 `DeathTierSelectionSystem` (budget `DeathTierConfig.maxLiveRagdolls` = 32, counts ragdolls that are on
  and not frozen), tags `BakedDeath` and `DeathTierDecided`, buffer `BakedDeathClipKey` baked by `HealthAuthoring`
  from the profile's "Death_<d>_<v>" animations; a refused ragdoll (no pose row) falls to the baked tier;
  `FakeRagdollPoseSystem` skips the limb loop for a merged unit.
- Content: `CitizenDeathClips.GenerateAndRegisterDeathClips()` wrote 24 clips and 24 Action-layer animations.
  The citizen's bone textures are now 8 x 4986 and 2 x 4986 (1662 frames, 175 ranges); the bake takes 13 s.

Deviations:

- No "before" capture of either tab was taken before the code landed. The "before" images were made by hiding
  the new elements in the live window, which shows the same layout the tab had.
- "Generate deaths" and "Suggest groups" are secondary buttons: each tab already has one primary action (R12).
- Planar ragdoll: the recorder simulates in the billboard plane, so the 8 directions give only left or right
  impulses of different strength. The clip set still has 24 clips; they differ less than MV-D12 pictured.
- The game cannot resolve an animation name at runtime, so death keys are baked per unit (24 uints).
- G4 needs no code (see the first Editor block).

Defects found by looking, all fixed:

- The merge section squeezed the Rigs tab's targets list to zero height at the default window size. The section
  now scrolls inside itself and is capped at 45% of the column.
- Bake rows said "not baked" while the preview field was empty; they now read the clip set's own baked set.
- `Mesh.vertices` returns an empty array for a mesh asset saved non-readable, so the rebake after a domain reload
  wrote five empty group meshes and the garments vanished in play. The builder reads through
  `Mesh.AcquireReadOnlyMeshData` and refuses a piece with no vertices.
- A custom Unity Physics collector in the ragdoll probe never reported a hit (bodies fell through the ground).
  The probe uses `BoxCastAll` and skips hits on entities that carry `RagdollRigConfig`.
- `SystemAPI.GetComponentEnabledRefRW` does not exist; the offline gate could not see it because the game
  assemblies compiled against a stale Components DLL.

Open:

- The unit's `BodyPart` buffer still lists the 14 stripped pieces (dead entity references at runtime).
- The citizen has no design colours in `TestArea` (no piece is tinted either), so group colours are not shown
  to work on screen. `BodyPartAuthoring` on the citizen sets only `target`.
- The Bake tab's preview does not play merged groups ("Nothing baked yet").
- `MergeGroupMeshBuilder` ignores a submesh's base vertex.
- A baked death holds its last frame only as long as the Action layer stays active; not yet watched.

### Build log, third Editor block and Wave 5 (2026-12-07, commits 4a7c8cb7, e103c9ce and the close commit)

**Kill frame (section 4.8).** With the solver held at zero substeps, the frame before a kill and the first ragdoll
frame differ by 1,060 of 360,000 pixels (0.3%, edge pixels). The head defect is fixed (capture and apply walk
matrices, not `LocalTransform`). With the solver running, the body has already moved by the first drawn frame,
which is the fall and not a handover fault.

**The baked death tier did not work when first watched. Five defects, all fixed and re-watched:**

- A unit over the budget still got a live ragdoll: `DeathSystem` queues the Death animation and that animation's
  `ragdollTrigger = Start` switched it on. `DeathTierSelectionSystem` now removes the queued Death command for a
  unit it sends to the baked tier.
- The death clips were on the Action layer. **A merge group draws one layer** (its VAT driving layer, Base), so
  the body stood still. The 24 death animations are now on Base (`CitizenDeathClips` writes them there).
- `UnitAnimationAssignmentJob` replaced the death with Idle one frame later. It now skips a unit with
  `BakedDeath` enabled.
- The fake-ragdoll topple laid the already-collapsed body edge-on. `FakeRagdollPoseSystem` uses no topple for a
  baked-tier unit that has death clips.
- When the `Once` clip finished its layer went inactive and the sampled head snapped back to standing height.
  New **`LoopMode.Hold`** in the toolkit (play once, stay active on the last frame); the death animations use it.

Watched after the fixes: 16 killed with a budget of 4 gives 4 live ragdolls and 12 baked, none both; a baked death
collapses over 1.5 s and holds, head down. Live ragdolls freeze at 4.0 s.

**Deviation recorded:** "a merge group draws one layer" also means an Action-layer attack does not move merged
garments on the citizen. Not fixed. The fix that fits the design: the bake skips a clip with no track on any
member of the group, and the runtime draws the highest active layer whose clip has a range for the group.

**T1 with the real merged form** (same method as Phase 0: `TestArea`, 500 citizens, AI and movement off, zero job
workers, Editor):

| 500 units | Entities | Toolkit animation (ms) | TransformSystemGroup (ms) | Sum (ms) |
|---|---|---|---|---|
| Layered (Phase 0) | 19,894 | 4.50 | 6.27 | 10.77 |
| Merged stand-in (Phase 0) | 12,394 | 1.51 | 1.69 | 3.20 |
| **Merged, real** | 12,812 | 4.32 | 3.41 | 7.73 |

- **Saving 28%** of animation plus transform CPU against the 20% gate. It passes, but it is far short of the 70%
  the stand-in predicted. Transform cost fell as predicted; **toolkit animation cost did not fall** (4.32 against
  4.50) although only 4 parts a unit are still sampled (2,000 `TargetPose`). Which toolkit system holds the time
  was not found: per-system recorders read zero with zero workers. One sample of 20 frames; Phase 0 saw 25%
  run-to-run spread. **Open, and the first thing to look at next.**
- 4,500 `RigPartBinding` entities remain for 500 units (9 a unit): the five group entities and four sampled parts.

**200 corpses at rest** (200 of the 500 ragdolled, all frozen at 4.0 s, 200 pose rows in use): ragdoll group
0.78 ms a frame all-CPU, against 0.40 ms with no ragdolls and against about 10.9 ms for 200 sleeping layered
corpses (Phase 0: 27.2 ms for 500). Toolkit and transform cost did not change while they fell or after.

**Not measured:** the 100 against 100 fight (needs the AI groups on, which hide animation cost behind
`DStarLiteSystem`), draw calls with the merged form, and a player build.

**Tests.** EditMode 1,573 of 1,573. PlayMode 468 of 468 (first run 466: `RagdollLaunchInitSystem` filtered on `BakedDeath` being present, so a unit baked without it never launched; now a lookup). Conformance updates: three field
inventories (`RagdollBody.mergedBone`, `RagdollState.awakeSeconds`, `RagdollConfig.maxAwakeSeconds`), seven static
classes added to the plain-noun allowlist rather than renamed, the version pin.

**Also changed:** `CorpseCellSystem` counts a frozen ragdoll as a settled corpse. A baked-tier corpse has no
`RagdollActor` and is still not in the corpse map.

**Not done in the Editor:** the Bake tab was not recaptured after the one-line rows; the preview's
**Pick pieces** click was not tried; revive after a baked death was not watched.

**Editor note:** the first Play entry after a recompile (domain reload off) sometimes comes up with no ECS world.
Stop and enter again.

### Profiler pass (2026-12-07, owner asked: why did the toolkit's cost not fall)

**Method.** `TestArea`, 500 citizens playing Idle, AI and movement groups off, Editor. Layered and merged measured
in the same sitting (layered by clearing the rig's merge groups for one Play session, then restored from git).
Every profiler marker of the toolkit and the transform group recorded with `ProfilerRecorderHandle.GetAvailable`;
with zero job workers a system's marker holds its jobs' time, so it is that system's whole CPU cost.

| All CPU, zero workers (ms a frame) | Layered | Merged | Change |
|---|---|---|---|
| TransformSystemGroup (all of it is `ComputeHierarchyLocalToWorldJob`) | 5.46 | 2.57 | -2.89 |
| Toolkit, whole group | 4.26 | 3.82 | -0.44 |
| TransformSampleSystem (10,000 parts, then 2,000) | 2.40 | 0.71 | -1.69 |
| SocketFollowPartSystem (1,000 followers, two a unit) | 0 | 0.72 | +0.72 |
| VatMaterialSystem (2,500 group entities) | 0 | 0.45 | +0.45 |
| TransformApplySystem | 0.20 | 0.05 | -0.15 |
| BillboardResolveSystem | 0.50 | 0.57 | same |
| Logic group (playback, events, commands) | 0.74 | 0.80 | same |
| Ragdoll group with no ragdoll on | 0.31 | 0.40 | same |
| **Sum, toolkit plus transform** | **9.72** | **6.39** | **-34%** |

Layered is 173 frames, merged 23 frames; entities 19,896 against 12,812.

**Answer.** Nothing is broken; the Phase 0 stand-in was wrong. Merging removed 1.7 ms of part sampling and added
1.2 ms the stand-in left out: the two parts that ride a merged bone (0.72 microseconds each, as much as the four
parts still sampled put together, because each one samples its bone chain from the clips) and one frame publish
per group entity. About 1.7 ms of the toolkit's cost is per actor (playback, events, billboard, idle ragdoll
systems) and merging cannot touch it. The same-sitting saving is **34%**; the 28% recorded above compared against
a baseline from another sitting.

**One real defect found and fixed (main thread, normal workers).** With 19 workers the toolkit's main-thread time
at 500 merged citizens was 1.38 ms, and 0.86 ms of it was two ragdoll systems with no ragdoll on:
`RagdollCaptureSystem` called `CompleteDependency` every frame as soon as any merged actor existed (0.63 ms
stalled), and `RagdollReleaseSystem` walked every standing actor on the main thread (0.23 ms). Capture now returns
unless a merged ragdoll is on and not frozen; release returns unless more rows are held than ragdolls are on.

| Main thread, 19 workers (ms a frame) | Before | After | After, 200 frozen corpses |
|---|---|---|---|
| Toolkit, whole group | 1.38 | 0.89 | 0.87 |
| Ragdoll group | 1.04 | 0.61 | 0.61 |
| RagdollCaptureSystem | 0.63 | 0.32 | 0.37 |
| RagdollReleaseSystem | 0.23 | 0.03 | 0.03 |

Checked after the fix: 200 ragdolls switched on, fell, froze and held 200 rows; switched off, all 200 rows came
back (1,024 of 1,024 free). PlayMode 468 of 468.

**What is left, largest first:**
- `ComputeHierarchyLocalToWorldJob`, 2.4 ms: a merged citizen is still 25 entities, 24 of them children. Twelve
  are not animated at all (7 render-only children, 3 empty transforms, 2 roots). This is the prefab, not the
  toolkit, and it is now the largest single cost.
- The remaining 0.5 ms of ragdoll-group main-thread time is three `IsEmpty` checks on enableable queries
  (capture, apply twice) that wait for small job chains. Setting the texture-dirty flag inside the apply job
  would remove the apply ones.
- `SocketFollowPartJob`: two followers a unit usually ride the same bone and each samples it; sampling once per
  actor would halve 0.72 ms. It also ignores the actor's sample rate and animation LOD.
- `VatMaterialSystem` repeats the same per-actor lookups for each of an actor's five groups.
