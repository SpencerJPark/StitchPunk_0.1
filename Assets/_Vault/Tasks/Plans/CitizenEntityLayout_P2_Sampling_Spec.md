---
title: Citizen Entity Layout, Phase 2 build spec (cheap sampling fixes)
status: ready to build
created: 2026-12-07
parent: CitizenEntityLayout_System.md
spec-id: cel-p2
---

# Phase 2: cheap sampling fixes (S1, S2, S5, S6; S3 conditional)

All edits are in `Packages/com.dotsanimationtoolkit/`. No game code, no assets, no editor UI. Read
`Assets/_Vault/Memories/Code/AnimationToolkit.md` (grep it for "follower", "merged", "ragdoll"; do not read it
whole) before the first edit. The parent plan's section 7.1 (motion gate) binds this spec.

## 1. Rules for this spec

- **No visible change at full sample rate.** Every task here must leave a visible citizen at the default rate
  posed exactly as before. The only allowed visible change: at a reduced sample rate a follower now steps on
  the same frames as the body instead of moving every frame.
- **A follower and its body never disagree on the tick.** Followers use the same predicate, rate, LOD and
  phase as `WriteVatPropertiesJob` and `SampleActorPosesJob` (`ClipSampler.ShouldSample` with the actor's
  `SampleSettings` and `AnimLod`).
- **Ragdoll and pose-row paths are not touched.** A follower whose actor has `ActorPoseRow.row >= 0`, or is
  driven by ragdoll, keeps today's code path and runs every frame.
- Version: bump `package.json` 0.70.0 to 0.71.0, add a `## [0.71.0]` entry to `CHANGELOG.md`, update
  `Documentation~/merged-groups.md` where follower behaviour is described. One commit for these at the end.
- Do not edit `Runtime/Components/ActorStateComponents.cs` or `PlaybackLayer.cs` (another worktree may).

## 2. Contracts (pinned names)

```csharp
// Runtime/Components/MergedGroupComponents.cs
// One element per distinct bone that any follower of this actor rides. Filled once per sample tick.
[InternalBufferCapacity(2)]
public struct FollowedBonePose : IBufferElementData
{
    public int mergedBoneIndex;
    public float4x4 boneRootMatrix;
}

public struct SocketFollow : IComponentData
{
    public Entity actor;
    public int mergedBoneIndex;
    public float4x4 restLocalMatrix;
    public int followedBoneSlot; // index into the actor's FollowedBonePose buffer, -1 = sample directly (old path)
}
```

- `SampleFollowedBonesJob` (new `IJobEntity`, in `SocketFollowPartSystem.cs`, scheduled before
  `SocketFollowPartJob` in the same `OnUpdate`): `[WithAll(typeof(AnimVisible))]`, runs on the actor root,
  params `in MergedRig`, `in ClipRegistry`, `in DynamicBuffer<PlaybackLayer>`, `in SampleSettings`,
  `ref DynamicBuffer<FollowedBonePose>`; `AnimLod` and `ActorPoseRow` by read-only lookup. Returns before any
  write when `ClipSampler.ShouldSample` is false. Fills each element with
  `MergedPoseMath.SampleMergedBoneRootPose`.
- `SocketFollowPartJob`: when `followedBoneSlot >= 0`, the actor is not on a pose row and not ragdoll driven,
  it reads `boneRootMatrix` from the buffer (`BufferLookup<FollowedBonePose>`, read-only) and **skips the
  write** when the actor did not sample this frame or `AnimVisible` is disabled on the actor. It computes
  "did the actor sample" with the same predicate and the same inputs (`previousElapsedTime`,
  `currentElapsedTime`, `defaultSampleRateHz` are held by the system the way
  `TransformSampleSystem.cs:56` and `VatMaterialSystem.cs:20,52` hold them).
- **First frame rule:** a follower whose buffer element has never been filled (new spawn, or the actor became
  visible this frame) must not draw at the origin. `SampleFollowedBonesJob` samples unconditionally the first
  time (a `byte hasSampledOnce` on a small actor component `FollowedBoneSampleState`, or an equivalent the
  lead picks and names in the log).
- Baking: `Authoring/Baking/MergedPieceStripBakingSystem.cs` `ReparentFollowerUnderMergedRoot` (lines 97-133)
  adds the `FollowedBonePose` buffer to the actor, one element per distinct `mergedBoneIndex`, and writes the
  slot into `SocketFollow.followedBoneSlot`.

## 3. Read list (grep the member, read 40 lines either side)

| File | Lines | Why |
|---|---|---|
| `Runtime/Systems/SocketFollowPartSystem.cs` | 17-160 | the follower system and job |
| `Runtime/Systems/TransformSampleSystem.cs` | 56-140 | the sample-rate skip to mirror |
| `Runtime/Systems/VatMaterialSystem.cs` | 15-141 | VAT publish job |
| `Runtime/Sampling/MergedPoseMath.cs` | 68-98 | `SampleMergedBoneRootPose` |
| `Runtime/Components/MergedGroupComponents.cs` | 70-120 | `MergedRig`, `SocketFollow` |
| `Authoring/Baking/MergedPieceStripBakingSystem.cs` | 97-133 | where followers are baked |
| `Authoring/Baking/MergedGroupBaking.cs` | 383-418 | follower links |
| `Runtime/Systems/RagdollFreezeSystem.cs` | 40-75 | `ReviveRagdollJob` |
| `Runtime/Systems/RagdollReleaseSystem.cs` | 41-147 | `ReleaseRagdollJob` |
| `Runtime/Components/RagdollComponents.cs` | 55-70 | `CaptureNeeded` / `RestoreNeeded` flags |
| `Runtime/Systems/RagdollCaptureSystem.cs` | 85-95, 215-225 | the flag-test precedent |

## 4. Tasks

Fixtures live in `Tests/PlayMode/` (manual `World`, `GetOrCreateSystem<T>().Update(...)`). Every new test must
fail when its fix is reverted; a worker that cannot show that deletes the test and says so.

- **Wave 1 [parallel-safe]**
  - **T1 (S1 data + baking).** Files: `Runtime/Components/MergedGroupComponents.cs`,
    `Authoring/Baking/MergedPieceStripBakingSystem.cs`. Add the section 2 contracts and bake the buffer and
    slots. Every other site that constructs `SocketFollow` (grep `new SocketFollow`) sets
    `followedBoneSlot = -1`; list those files in the report for T2's worker if they are tests.
  - **T4 (S6 revive).** File: `Runtime/Systems/RagdollFreezeSystem.cs`. A standing citizen
    (`RagdollActor` disabled, `RagdollFrozen` disabled, `awakeSeconds == 0`) must not be written. Take
    `RagdollState` and the enabled bit read-only and write through a lookup or a narrowed query only when a
    value changes, so a chunk of standing citizens keeps its change version. Fixture
    `RagdollFreezeTests`: new case, "standing actor chunk version does not change over two updates"
    (`ArchetypeChunk.GetChangeVersion` / `DidChange` on `RagdollState`).
  - **T5 (S6 release).** File: `Runtime/Systems/RagdollReleaseSystem.cs`. Same rule for
    `ReleaseRagdollJob`: a citizen with `RestoreNeeded` unset is not taken by `ref`. Fixture
    `PoseRowReleaseTests` or `RagdollToggleTests`: same chunk-version case; the existing release cases must
    stay green.
- **Wave 2**
  - **T2 (S1 + S2 runtime).** File: `Runtime/Systems/SocketFollowPartSystem.cs` (plus the test files T1
    listed). Add `SampleFollowedBonesJob`, the shared-slot read, the rate and visibility skip and the first
    frame rule. Fixture `SocketFollowPartTests`, new cases: (a) two followers on one bone produce the same
    matrices as before and the bone is sampled once (assert through the buffer: one element, both followers
    read slot 0); (b) with `SampleSettings.rateHz` low and a time step that does not cross a tick, the
    follower's `LocalTransform` is unchanged, and on the tick it equals the direct-sample result;
    (c) `AnimVisible` disabled on the actor leaves the follower unchanged; (d) a newly created actor's
    follower is posed on the first update even off tick; (e) `followedBoneSlot = -1` behaves as today;
    (f) pose-row and ragdoll cases in `MergedRagdollApplyTests` stay green untouched.
  - **T3 (S5 VAT publish on change).** File: `Runtime/Systems/VatMaterialSystem.cs`.
    `WriteVatPropertiesJob` must not mark a chunk changed when it publishes nothing: read
    `VatFrameAProperty`, `VatFrameBProperty`, `VatBlendProperty` read-only and write only when a value
    differs (lookup `GetRefRW` on change, or an `IJobChunk` that asks for the writable array lazily). Values
    written must be bit-identical to today's. Fixture `VatMaterialSystemTests`: new case, "off-tick update
    leaves the chunk's `VatFrameAProperty` change version alone"; existing cases untouched and green.
- **Wave 3**
  - **T6 (S3, conditional).** Neck is both a follower and a sampled part; its own `TargetPose` is used as its
    local matrix on the bone (`SocketFollowPartSystem.cs:134-139`), so stopping its sampling **removes any
    motion the Neck track has**. Build S3 only as: at bake, a follower whose rig target has no animated track
    in any clip of the actor's registry (every key equal to the rest pose within 1e-4) gets the tag
    `FollowerPoseIsRest`, and `SampleActorPosesJob` skips parts with that tag. First a `verifier` answers,
    from the baking code only, whether the clip tracks are readable where followers are baked. If not, or if
    it needs more than two files, **do not build S3**: log "S3 not cut, Neck keeps its own sampling" and stop.
  - **T7 (docs + version).** `package.json`, `CHANGELOG.md`, then `Documentation~/merged-groups.md`.

## 5. Gate and report

Gate each wave: `python Packages/com.worktreetoolkit/Tools~/worktree.py gate --play-mode SocketFollowPartTests
MergedRagdollApplyTests MergedRagdollCaptureTests VatMaterialSystemTests RagdollFreezeTests RagdollToggleTests
PoseRowReleaseTests AnimationLodTests` (use the flag the tool really has for PlayMode fixtures; check
`worktree.py gate --help`). Report: commits, gate verdicts, each task done / not done, whether S3 was built,
and anything a fixture could not prove. The orchestrator runs the motion capture compare and the profiler on
the stage after merge; do not claim a frame-time result.
