---
tags: [memory, code, gotchas, bugs, patterns]
related: "[[Authoring]], [[Systems]], [[Components]], [[Systems_AI]]"
---

# Gotchas — Non-Obvious Traps

Things that are not derivable from reading the code at a glance. Read this before debugging anything related to spawning, AI startup, or component lookups.

---

## Shaders

### An open Shader Graph window silently overwrites scripted .shadergraph edits
Scripted graph surgery (the `shader-edit` skill's `shadergraph_lib.py`) writes the `.shadergraph`
file directly. If that graph is **open in the Shader Graph editor**, the editor's in-memory copy
wins the next time anything flushes it — your edits vanish or, worse, partially survive.

Observed on `PainterlyShader` (2026-07-28): an edge into `Luminance Ramp UV` was re-sourced,
`SurfaceDescription.Alpha` lost its input entirely, `_IsInteractable` flipped exposed→hidden, and a
stray PropertyNode disappeared — none of which the surgery script did (replaying it on the same
backup produced the correct result).

**Close the Shader Graph window before scripted surgery; reopen after.**

### A disconnected master-stack block still reports VALIDATION: ALL CLEAN
`validate_shadergraph.py` checks referential integrity, not that the shader is *wired sensibly*. A
`SurfaceDescription.Alpha` block with **zero inputs** validates clean and silently renders everything
opaque. After any graph edit, explicitly check each `BlockNode`'s incoming edges — see [[Shaders]].

---

## Spawning

### Entity refs inside dynamic buffers are not remapped by ECB.Instantiate
Entity references stored inside a `DynamicBuffer` (today: the root `BodyPart` buffer's child-part
refs) are NOT reliably remapped by `ECB.Instantiate`. This killed the pre-rig `AnimatorTarget`
buffer and the rig commit inherited the same physics.

**Fix in place:** `BodyPartInitSystem` (SpawnInitSystemGroup) rebuilds the `BodyPart` buffer on
every `NewlySpawned` unit from `BodyPartInfo` + `BaseParent`, walking `DynamicBuffer<LinkedEntityGroup>`
— the actual remap table `ECB.Instantiate` uses, so it is correct regardless of prefab nesting.
(The pre-rig `AnimatorAuthoring`/`AnimatorTargetInitSystem` version of this fix was deleted with
the CharacterRig commit; the lesson stands.)

**Consequence:** never trust baked entity refs inside buffers on the exact spawn frame; rebuild
from `LinkedEntityGroup` in `SpawnInitSystemGroup` (see the Spawn Init Pattern in [[Systems]]).

---

### Enableable bits are not reliably copied by ECB.Instantiate (spawn AND pool reclaim)
`IEnableableComponent` enabled bits are not guaranteed to be copied correctly by `ECB.Instantiate`
for entities that are not the root of a `LinkedEntityGroup`, and a reclaimed pool unit keeps
whatever bits its previous life left behind. `SpawnStateInitSystem` (SpawnInitSystemGroup) is the
single reset point: it forces every root-entity enableable to its spawn-frame default
(`Dead` off, `UtilityBrain` on, requests off — see its table in [[Systems]]).

**Consequence:** a new enableable component with a required spawn default gets a line in
`SpawnStateInitSystem`, not an ad-hoc set in the spawner. (The pre-rig `NeedsAction` version of
this trap is gone — `NeedsAction` only survives in `Core/Unused/`.)

---

### Pooling disables the unit root only — body-part children keep their components
`DespawnSystem` and `UnitPoolReturnSystem` add `Disabled` to the root entity only when returning a
unit to its pool. `Disabled` is not propagated through `LinkedEntityGroup`, so dormant body parts
may still render/simulate while the root sits pooled. Deliberate v1 choice, matching the existing
pooling behaviour; if dormant parts misbehave in play, disable the whole `LinkedEntityGroup`
instead of just the root. `DestroyEntity` already follows the group, so the destroy path is fine.

**Consequence:** don't assume a pooled unit's children are inert — check for a root-only `Disabled`
before trusting a dormant unit is fully off.

---

### A unit distance-pooled the same frame its `Despawn` was enabled stays dormant with `Despawn` ON
`UnitPoolReturnSystem` plays back its `Disabled` before `DespawnSystem` gathers, and the gather
query skips `Disabled` entities, so the enabled `Despawn` bit survives into the pool untouched.
`SpawnStateInitSystem` does not reset `Despawn` yet, so the unit despawns again the very frame
`UnitSpawnerSystem` reclaims it from the pool.

**Consequence:** if reclaimed units vanish immediately, add `Despawn` → off to
`SpawnStateInitSystem` (the single reset point, see the enableable-bits entry above).

---

## Component Lookups

### UnitPrefabEntry is not a true singleton — do not use GetSingleton<>
`UnitPrefabEntry` exists on the library entity AND on baked prefab entities. `SystemAPI.GetSingleton<UnitPrefabEntry>()` will throw because multiple entities match.

**Correct pattern:**
```csharp
Entity libraryEntity = SystemAPI.GetSingletonEntity<UnitDataLibrary>();
UnitPrefabEntry prefabs = SystemAPI.GetComponent<UnitPrefabEntry>(libraryEntity);
```

---

### Motivations are ONE buffer, keyed by NeedType
Motivations live in a single `DynamicBuffer<Motivation>` on the brain, keyed by `NeedType` —
the old one-component-per-motivation model (`HungerMotivation` etc.) is gone. Mutate them via the
`MotivationChangeRequest` buffer (consumed by `MotivationChangeRequestSystem`), never by writing
the buffer from another feature. See [[Systems_AI]] for the needs-based scoring pipeline.

---

## ECB Ordering

### ECB.Playback is deferred — structural changes are not visible in the same OnUpdate
Any components added via ECB in `OnUpdate` are not visible to `SystemAPI.Query<>` until the ECB is played back. Plan system ordering accordingly: systems that need to see newly spawned components must run in a later frame or later group. See [[Systems]] for the full execution order.

---

## IEnableableComponent vs AddComponent/RemoveComponent

For components that toggle frequently (e.g. `AttackRequest`, `PathRequest`, `Dead`), use `SetComponentEnabled<T>()` — it avoids structural changes and is much cheaper. Only use `AddComponent`/`RemoveComponent` for components that are genuinely absent (a component the entity genuinely never had). Full list of enableable components is in [[Components]].

### An `EnabledRefRW<T>` parameter silently makes the job **skip entities where T is disabled**

An `EnabledRefRW<T>` / `EnabledRefRO<T>` parameter on an `IJobEntity.Execute` (or in
`SystemAPI.Query<>`) does **not** merely give you write access to the enabled bit — it also enrols
`T` in the generated query as an **All** component, which for an enableable type means
*enabled-only*. So a job that takes `EnabledRefRW<Dead>` to **set** `Dead` runs only on entities that
are already dead, and does nothing at all.

There is no compile error and no warning. The job just quietly matches a subset — often almost
nothing — and every symptom points somewhere else.

Fix: name the component in `[WithPresent(typeof(T))]` (or `.WithPresent<T>()`), which is the only
option meaning "present, enabled or not". `[WithDisabled]` and `[WithAll]` are both filters.

```csharp
[BurstCompile]
[WithAll(typeof(AnimationCommandPending))]            // deliberately enabled-only: the work gate
[WithPresent(typeof(BoundsDirty))]                    // required — we WRITE this bit, both ways
internal partial struct ApplyAnimationCommandsJob : IJobEntity
{
    private void Execute(
        EnabledRefRW<AnimationCommandPending> animationCommandPendingEnabled,
        EnabledRefRW<BoundsDirty> boundsDirtyEnabled) { /* ... */ }
}
```

Rule of thumb: **if the job only ever turns the bit off, `[WithAll]` is right (and is the default).
If it ever turns the bit on, you need `[WithPresent]`.**

### `[WithDisabled]` is not a reliable way to react to a switch-off either (2026-09-06)

`ClearResolvedMarkJob` (G2) was written as `[WithDisabled(typeof(CutsceneMoveToMark))]` on a job that
also took `EnabledRefRW<CutsceneMarkIssued>`, and it matched **zero entities every frame** while a
hand-built `EntityQueryBuilder` carrying the *identical* five constraints matched the entity
(measured live: `handQueryCount=1`, job body never entered, no error anywhere). Rewriting it as
`[WithPresent(typeof(T))]` plus an explicit `EnabledRefRO<T>`/`ValueRO` check in the body — the shape
the entry above already prescribes — made it match.

**So `[WithPresent]` + a body check is the only reliable "run when T is switched off"**, even where
`[WithDisabled]` reads like it says exactly that. Same conclusion the toolkit's own ragdoll note
reaches from the other side.

### An `in` parameter beside an `EnabledRefRW` of the *same* type is a run-time aliasing throw

`InvalidOperationException: The writeable ComponentTypeHandle<T> ... is the same
ComponentTypeHandle<T> as ... _RO_ComponentTypeHandle, two containers may not be the same (aliasing)`
— thrown the first time the job is scheduled, with no compile error. The generator emits one handle
per access mode, and an `in T` + `EnabledRefRW<T>` pair asks for both. Match the modes: `ref T` with
`EnabledRefRW<T>`, `in T` with `EnabledRefRO<T>`. Found 2026-09-06 in `CutsceneDetachSystem`.

### A newly added `[BurstCompile]` job can run as somebody else's compiled code for a run or two

The first PlayMode run of a brand-new Bursted job threw `ObjectDisposedException` naming
`ComponentTypeHandle<OnAttackPlayerInput>`, and an `execute_code` probe of the same system threw an
NRE whose Burst stack pointed at `CutsceneAnimEventSoundJob` — **neither type appears anywhere in the
system under test**, and the probe's world held no `CutscenePlay` entity at all. Dropping
`[BurstCompile]` ran it correctly; restoring it, one compile cycle later, also ran correctly.
Symmetrically, a *green* run taken immediately after an edit may be running the previous binary: a
revert that removed one line still passed, and only failed once the recompile had settled.

**A failure naming a job you did not touch, or a revert that stubbornly passes, is a reason to
recompile and re-run before debugging.** Same family as the Burst JIT cache note.

 Source: the Entities source generator treats
every iterable enableable type as an `All` component unless a `WithAny`/`WithNone`/`WithDisabled`/
`WithPresent` names it (`SystemGenerator.SystemAPI.Query/IfeDescription.cs`).

Found 2026-08-02 in the DOTS Animation Toolkit's `CommandApplySystem` / `PlaybackTimeSystem`, both of
which write `BoundsDirty` in both directions.

---

## A `ComponentLookup` cached before a structural change throws `ObjectDisposedException` after it — silently

A non-Burst `ISystem` that calls a managed API doing structural changes (e.g.
`CutsceneApi.CreatePlayRequestFromStage` — `CreateEntity`/`AddComponentData`/`AddBuffer`) and then
reuses a `ComponentLookup` obtained *before* that call throws `ObjectDisposedException: ... has been
invalidated by a structural change` the moment the lookup is touched. No compile error, and the throw
aborts the rest of `OnUpdate` — including any cleanup after the loop (a `DestroyEntity` call three lines
later silently never runs). The exception lands in the Editor console, not as a test assertion, so a
failing assert two calls downstream ("entity X still exists") is the only symptom in the test output itself.

**Fix:** keep the lookups as `OnCreate` fields and call `.Update(ref state)` on each right after the
structural change, before the next use — same shape as every Bursted job-scheduling system already does,
it just also applies to plain managed code that intermixes lookups with structural changes in one method.
Found 2026-09-04 in `CutsceneStartSystem` (G1): lookups for `CutsceneActor`/`ActionInterruptRequest`/
`PathRequest`/`Movement`/`LocalTransform` were built once at the top of `OnUpdate`, then used after
`CreatePlayRequestFromStage`'s structural change inside the same call.

## Baking

### Baker can only AddComponent on its own GO's entity
A `Baker<T>` may only call `AddComponent` / `AddBuffer` on entities obtained from `GetEntity()` for the **Baker's own GameObject**. Calling these on a different GO's entity (e.g. a child or drag-in reference) throws:
```
InvalidOperationException: Entity doesn't belong to the current authoring component
```

**Fix:** Write only config + entity refs to the root entity in the Baker. Use a `[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]` system in `PostBakingSystemGroup` to distribute components to child entities after bake. See [[Authoring]] for the cross-entity baking pattern.

See `CharacterRigBakingSystem` as the reference implementation.

### Changing a field's default in an authoring script can leave the old value in the prefab
If the prefab's YAML has no line for the field, Unity's imported copy holds the default from when it was last imported, and bumping
`[BakingVersion]` re-bakes that copy. The caravan still read 60 spaces after `sharedCargoLimit` became 30 (2026-12-16). Write the value into
the prefab as well, and check the number in Play.

### Structural changes are not allowed during SystemAPI.Query iteration
Calling `em.AddComponentData` or `em.AddComponent` inside a `foreach (... in SystemAPI.Query<>())` loop throws:
```
InvalidOperationException: Structural changes are not allowed while iterating over entities
```

**Fix:** Collect entities and component values into a `NativeList<(Entity, ComponentData)>` during the query, then apply all adds after the loop. Dispose the list when done.

---

## Ragdoll — Gotchas (2026-08-29: adopted the toolkit's ragdoll, replacing Ragdoll2D)

Ragdoll is now `com.dotsanimationtoolkit`'s own real-physics ragdoll (`RagdollActor`/`RagdollLaunch`/
`RagdollState`), driven game-side by `RagdollLaunchInitSystem`/`RagdollReviveSystem`
(`HealthSystemGroup`). The 2026-07 Ragdoll2D system (procedural pendulum flail, per-joint landing
zones, a scripted Z-tilt) is deleted — its `ApplyPoseJob`-stomp ordering gotcha and the visual-child-Y
open bug went with it; the toolkit is real Unity Physics box colliders with authored hinge limits, a
different mechanism entirely. See `Vault/Verification/AnimationToolkitMigration_System.md`
§5 and `Packages/com.dotsanimationtoolkit/Documentation~/ragdoll.md` for how it actually works now.

### The CorpseCells map bypasses ECS dependency tracking
`CorpseCells` hands a `NativeParallelMultiHashMap` through a singleton. `CorpseCellSystem` clears
it each frame on the main thread — any job reading it MUST register via
`CorpseCellSystem.AddJobHandleForReader`, or the clear races the read. Same pattern and reason as
`DamageBusSystem.AddJobHandleForProducer`. (No current reader registers; the registry is a position
map only, rebuilt each frame from `Sleeping` or `RagdollFrozen` corpses.)

### Corpses pass through each other: the toolkit ragdoll has no cross-actor collision
The landing-height hack was dropped with Ragdoll2D, and nothing replaces it: the toolkit's ragdoll bodies
collide with the ground but not with other actors' bodies (RagdollTuning §2/T8), so piled corpses overlap.
Any stacking needs a future reader of `CorpseCells`. Do not hunt for it in the command seam or the rig's
self-collision settings; those are per actor.

### An animation name that isn't in the registry bakes to key 0 and the unit silently never plays it
`UnitLibraryBakingSystem.ResolveAnimationKey` returns `0` for any `AnimationNameConvention` string
that doesn't match an entry in the project's `AnimationNameRegistry`. Every call site (`PlaybackApi`
wrappers, `AIUtils.GetLocomotionKeys`/`GetAnimationKeyByAction`) treats key `0` as "nothing to play"
and no-ops — there is no exception, no red console line at runtime. Read the consolidated
`[UnitLibraryBaking] '<unit>' has N unresolved animation name(s)` warning logged once per unit at
bake time; that is the only place this ever surfaces.

---

## DOTS `[MaterialProperty]` colours skip sRGB→linear — convert with `.linear`

A `Color` written into a `[MaterialProperty("_BaseColor")]` component (e.g. `BodyPartTint`) is uploaded to the GPU as a **raw `float4`**. Unlike the material inspector — which auto-converts Shader Graph colour properties from sRGB to linear — the DOTS instancing path does **no conversion**. In a Linear-colour-space project (this one: `m_ActiveColorSpace: 1`) that makes every tint too bright / washed-out (a mid-tone sRGB `0.5` should be linear `~0.21`), so a multiply-tint looks weak and "whiter than expected."

**Fix:** bake `authoring.tintColor.linear` (not the raw `.r/.g/.b`) into the `float4`. Any future runtime system that writes a `Color` into a material-property component must do the same `.linear` conversion. See `BodyPartAuthoring.Baker`.

---

## UI Toolkit — filler elements and unlaid-out sizes

Both bit the clip editor's ghost rows (`GhostLaneStripElement`, 2026-08-22) and neither throws.

### An element sized from the container it lives in grows without bound
A filler element that measures "the space left over" from its own parent is asking a question it is
part of the answer to. Inside a `ScrollView` the parent is content-sized, so each pass hands the
filler the room it just made for itself, the content outgrows the viewport, a scrollbar appears, and
it keeps going. **Measure `ScrollView.contentViewport` instead** — the pane fixes that, so the sum
settles on the first pass. Exclude the filler from the subtraction (make it a *sibling* of the
content stack, not a child).

### `resolvedStyle.height` is NaN before an element's first layout, and NaN loses every comparison
`if (height < 1f)` and `if (height <= 1f)` are both **false** for NaN, so an unmeasured element sails
past the guard and poisons whatever arithmetic follows — `Mathf.Max(0f, NaN)` returns NaN, and a NaN
written into `style.height` is not a size layout recovers from. Write the guard negated —
`if (!(height >= 1f))` — so NaN takes the safe branch. A size that must come from USS can only be
read off an element that already exists, so expect a two-pass settle: build one, let it lay out, then
read it in the `GeometryChangedEvent`.

### A panel that must cover something has to be parented into it
UI Toolkit paints siblings in document order, so a dropdown built inside a `Toolbar` overflows down
out of the bar and is painted **behind** the body element that follows it — invisible, not floating.
`position: absolute` does not change that; absolute positions against an ancestor, it does not raise
above a later sibling. To hang a panel over the thing below, parent it into *that* subtree, after the
element it should cover. The clip editor's validation list does this: an absolute, `picking-mode`
Ignore slot fills the viewport frame after the preview `Image`, and the panel sits inside it under
ordinary flex rules (`align-items: flex-end`, percentage `max-width`/`max-height`) so it stays a
corner of the 3D area at any pane size. `picking-mode` Ignore on the slot is not inherited — the
panel's own buttons still take clicks while a drag anywhere else reaches the viewport.

### One rule set, two renderers, and the un-dismissable one wins
`ClipRegistryBuilder` throws a `ClipValidationException` whose `.Message` is every offending rule on
its own line. Anything that puts an exception message straight into a wrapping status label has
built a second, permanent error list beside the real one — different wording, different order, and
no way to switch it off. Catch the validation exception *separately* from `Exception`: name the
problem in one sentence and point at the surface that lists it, and keep the full `.Message` only
for the unexpected throws that have nowhere else to report.

---

## `SystemPlacementConformanceTests`' folder↔group check is a regex on the raw attribute text

`SystemFileFolderMatchesItsUpdateGroup` matches `[UpdateInGroup\(typeof\((\w+)\)` against each
file's source text and compares the captured identifier to the parent folder name. Writing
`[UpdateInGroup(typeof(SomeNamespace.SomeGroup))]` (a fully-qualified type) doesn't match the
regex at all — `\w+` stops at the `.`, so the whole `typeof\((\w+)\)` fails and the file is
silently counted as having **zero** `[UpdateInGroup]` attributes, which trips the *other*
test (`EverySystemFileDeclaresAnUpdateGroup`) instead, with a confusing "declares 1 system but 0
attributes" message. A game file plugging into a package group (e.g.
`LocomotionStanceSystem.cs` using `DotsMovementToolkit.MovementExecutionSystemGroup`) must add
`using DotsMovementToolkit;` and write the bare `typeof(MovementExecutionSystemGroup)` — never
the qualified form — to keep both tests reading it correctly.

## `.gitignore` blanket-ignores every `/Packages/*/` — a new embedded package needs its own un-ignore line

`.gitignore` has `/[Pp]ackages/*/` followed by an explicit `!/Packages/com.dotsanimationtoolkit/`
allowlist entry. Creating a second embedded package (e.g. `com.dotsmovementtoolkit`) without
adding its own `!/Packages/<name>/` line means every file in it silently never gets staged by
`git add Packages/<name>` — no error, no warning, `git status` just shows nothing. Add the
un-ignore line in the same commit that scaffolds the package, before doing anything else.

## DOTS Animation Toolkit — ragdoll (Packages/com.dotsanimationtoolkit)

### A ragdoll must re-write its pose every frame, including while asleep
`TransformApplySystem` stomps **every** visible part's `LocalTransform` unconditionally, every
frame. Anything that poses a part outside the sampler has to run *after* it and win — a settled,
sleeping ragdoll that stops writing gets overwritten by the animation and snaps back. Symptom:
"the ragdoll works for one frame and then reverts."

**The obvious fix is wrong.** Adding `[WithDisabled(typeof(RagdollActor))]` to `TransformSampleSystem`
excludes every actor that *never asked for a ragdoll*, because `RagdollActor` is opt-in and a
`WithDisabled` on an **absent** component matches nothing. Same shape as the `PartFacing` trap.
Keep the stomp-and-rewrite; the ragdoll group is ordered after apply for this reason.

### An `EnabledRefRW/RO<T>` job parameter silently filters the query to *enabled* only
It enrols `T` as an `All` match. A job that wants **disabled** entities — a release/restore system,
anything reacting to a switch-off — matches nothing at all, every frame, with no error. Fix with
`[WithPresent(typeof(T))]` and an explicit `ValueRO` check in the body. Pre-existing precedent:
`CommandApplySystem` does this for `BoundsDirty`.

### A solver that re-applies a pre-measured penetration injects energy
Contact `distance` measured once by a probe, then re-applied on each of N position-solve
iterations, pushes out N× per substep. The body accelerates instead of settling (observed: −0.16 →
+89 units/s over ~200 frames, bouncing higher each time). Re-derive penetration against *current*
positions every iteration.

**Why this survives a green test suite:** determinism, joint limits and the planar invariant all
hold perfectly while energy is being pumped in. Only a runtime *settle* test catches it. When
adding a constraint solver, write the settle test.

### `[ReadOnly]` and `[NativeDisableParallelForRestriction]` live in `Unity.Collections`
A new job file without `using Unity.Collections;` fails with `CS0246: ReadOnlyAttribute could not be
found`, which reads like a missing assembly reference rather than a missing using.

### A string literal becomes a `FixedString` only OUTSIDE Burst
`new FixedString32Bytes("Skin")` — and the implicit `string` → `FixedString32Bytes` conversion that
hides the same constructor — compiles fine in C# and then fails at Burst compile time with
`BC1016: The managed function System.String.get_Length is not supported` (via
`FixedStringMethods.CopyFromTruncated`). The failure names the *Collections* file, not yours; the
call site is further down the stack trace. `EnumLogNames`'s comment claims the conversion is legal
inside Burst — treat that claim as unverified, it is the same constructor.

**Fix:** materialise the value where managed code is allowed and hand it to the job as data —
`ZombifySystem` builds its two palette names in a deliberately non-`[BurstCompile]` `OnCreate` and
passes them as `FixedString32Bytes` job fields. Per-method `[BurstCompile]` is what makes this
possible: dropping it on `OnCreate` leaves `OnUpdate` and the job fully Bursted.

### A mutable `NativeArray<T>` crossing a `[BurstCompile]` static entry point needs `ref`
`in` and a bare value parameter both fail (BC1063/BC1067) even though `NativeArray` is only a
pointer handle. `ClipSampler`'s `in NativeArray<PlaybackLayer>` works *only* because it is read-only
— copying that shape for a write target breaks the whole assembly.

### Unity's UI Builder deletes XML comments from `.uxml` on save
Opening `ClipEditorWindow.uxml` in the visual editor and saving strips every comment in the file.
If an explanatory comment has vanished from a `.uxml`, this is why.

### Check the amendment number before claiming one
`Phase_B_Architecture.md`'s amendments run past A49. The ragdoll spec was drafted as "A45", which was
already taken (reflection nodes), and the wrong number reached ~55 places across shipped source
comments before it was caught. `grep -nE "^## Amendment A[0-9]+"` the architecture doc first — and
note that some **event-window** source comments cite "amendment A45" for something else again, a
pre-existing inconsistency that predates this.

### A cutscene needs a `NarrativeEventAuthoring` in the scene or every request is silently dropped
`CutsceneStartSystem` tracks the running cutscene on the `NarrativeEventTag` singleton (that entity
carries `ActiveCutscene`). With no such entity it consumes the `CutsceneRequest` signal, logs one
warning, and drops it — playback never starts, nothing else complains, and the debug trigger looks
broken. Found 2026-09-05 building the G1 checkpoint: **no scene in the project had a
`NarrativeEventAuthoring` at all**, so cutscenes could never have played anywhere. Any scene that
plays a cutscene (or runs narrative events, dialogue, or the pickup/attack cutscene gates) needs one
`NarrativeEventAuthoring` GameObject in its **subscene**, not the host scene — it bakes.

### `CutsceneStage` root transform keys are ABSOLUTE world positions
`CutsceneTimelineSystem.ApplyPose` assigns `LocalTransform.Position = position` outright, so a slot's
keys stage the actor wherever they say. Two slots sharing one key track walk the actors through each
other, and a wandering unit *teleports* to the first key when the cutscene starts. That snap is the
toolkit working as designed (a cutscene stages its cast); author each slot its own lane.

### An enableable component needs `EntityQueryOptions.IgnoreComponentEnabledState` to be counted
`CreateEntityQuery(typeof(CutsceneActor)).CalculateEntityCount()` returns only entities whose
`CutsceneActor` is *enabled*. Debugging "the component vanished" when a cutscene ends is this: the
entity still has it, the bit is off.

## A dead script GUID that "greps clean" may be a live package script

`grep -rl "guid: <g>" Assets Packages --include=*.meta` misses every script inside a **resolved
package** (`com.unity.entities`, Cinemachine, uGUI, Input System — they live in `Library/PackageCache`
or are resolved by the package manager, not by a `.meta` under `Assets/`). A guid that greps clean is
therefore not proof the script is gone. `AssetDatabase.GUIDToAssetPath(guid)` is the check that does
not lie. Found 2026-09-05 doing G0-T2: `c16549610bfe4458aa9389201d072bb6`, listed in a spec as one of
seven "unrecoverable dead GUIDs" to strip from every unit prefab, is
`Unity.Entities.Hybrid`'s `LinkedEntityGroupAuthoring` — hand YAML surgery would have deleted a
working baker component from `BaseUnit` and `MaleCitizen`. Prefer
`GameObjectUtility.RemoveMonoBehavioursWithMissingScript`, which only ever removes what Unity itself
cannot resolve, and **strip base prefabs before variants** or each removal lands as a variant override
instead of clearing.

## DOTS Animation Toolkit — authoring a clip from code

### Clip keys are OFFSETS from the part's rest pose, not absolute local transforms
`ClipSampler` anchors an `Override` track on `TargetRestPose` (`restPose.localPosition.xy`,
`restPose.rotation`), so an all-zero key means "leave this part alone", and a channel left out of the
track's `channels` mask stays at rest entirely. Authoring absolute local values instead collapses
every part onto the actor origin.

### `TransformKey.rotationZ` is legacy; author `float3 rotation` in degrees
`ClipAsset.OnAfterDeserialize` migrates `rotationZ` into `rotation` **only when `rotation` is
all-zero**, so writing both is safe but writing `rotationZ` alone is the pre-3D path.
`QuickStartActorBuilder.MakeSwingTrack` in `Samples~` still writes `rotationZ` — one more instance of
the "`Samples~` is excluded from compilation and rots silently" trap above.

### On a cutout rig, Z is the only axis that can swing a part
Every `MaleCitizen` body part is a flat quad — measured mesh bounds have `size.z == 0.000` — pivoted
at its joint with the art hanging below it (`center.y ≈ −0.19` on a limb). Rotating about X or Y
foreshortens a cutout to a line. That pivot offset is also why `RigTargetDefinition.boundsExtents`
must be measured as `|mesh.center| + mesh.extents` **about the pivot**: measuring about the mesh
centre under-covers every limb by roughly half its length, and the error is invisible until something
culls wrong.

### `ActorBakeFailed` cannot be asserted from a Play-mode world
It is `internal` *and* `[BakingType]`, so it never reaches the built entity scene. "Assert no
`ActorBakeFailed` entity exists" is unassertable from the game world. What actually proves an actor
baked is a created `ClipRegistry` blob on the root plus a populated `RigPartRef` buffer — only
`RigBindingBakingSystem` writes that buffer, and only for an actor that did not bail.

### Sampling a slowed cutscene over MCP: do not let the clip period match the round trip
`CutsceneControl.speed` reaches the actors' clip layers (`PlaybackLayer.speed` reads back as the
requested value), so slowing a cutscene slows the walk cycle with it. At `speed = 0.1` a 1 s clip's
period becomes 10 s — almost exactly one `execute_code` round trip — and three consecutive samples
land within 0.07 of the same phase, making a working clip look frozen. Pick a speed whose stretched
period is a non-multiple of the round trip (`0.05` gives 20 s) before concluding anything is broken.

### A detached cutscene slot only "stays where it was let go" if its root lane is empty
Amendment A63 §3.1 promises both "Detach leaves the slot at its world pose" and "the root lane
resumes from the next key". Those are the same sentence only for a slot with no key after the
detach — and `CutsceneKeySampler`/`CutsceneBlobSampler` **clamp to the last key**, so *any* authored
root key wins the transform back on the very first frame after the attachment ends and snaps the
slot to its lane. A prop that should stay where it was thrown gets an entirely empty root lane; its
scene transform (or its `LocalTransform` at the moment of detach) is then its home, because A62
defect 2's rule leaves a keyless slot alone. Found 2026-09-05 authoring A63's checkpoint: the crate
kept teleporting back to its starting spot the instant the hand released it, which reads as a broken
detach and is in fact a working root lane.

### `RigAsset.sockets` was empty project-wide until 2026-09-05
Nothing could ride an actor's hand, and `PlayerUnit.prefab`'s bare `HandSocket` GameObject is inert
— `PlayerUnit` is not a toolkit actor, so no `SocketRegistry` is ever baked from it. `NewRig.asset`
now declares one `RigTarget` socket, "RightHand" (id `1287933773`, target `3934483903`, dense target
index 15), and both `CutsceneG1Checkpoint` minions bake it. **`ActorBaker` only adds `SocketRegistry`
when `SocketRegistryBuilder.HasSockets(rig)`**, so a rig with no socket rows produces an actor that
silently ignores every `SocketAttachment` pointed at it — there is no warning anywhere.

### Rebuilding a UI Toolkit inspector from a bound field's change event flickers it at frame rate
Unity's `SerializedDefaultEnumBinding` sends a `ChangeEvent<string>` from `OnFieldAttached`, carrying
the value it has just bound. A callback that rebuilds the inspector from that event rebuilds,
re-binds, and is called again — forever. Symptom: fields visibly flashing in and out with no input,
and every element a fresh instance every frame. Measured 2026-09-05 in the Cutscene Editor's attach
inspector at **600 `RebuildInspector` calls in a few idle seconds**; the clip-block and
transform-key inspectors beside it were byte-stable, which is what localised it.

`SerializedPropertyChangeEvent` has the same problem, so swapping between the two events fixes
nothing — both fire on bind. **A re-entrancy flag around the rebuild is also not enough**: the echo
arrives *after* `RebuildInspector` returns (measured `rebuilding=False`), because binding is
deferred to a later panel update. What actually works is comparing the event's `previousValue`
against its `newValue` and ignoring the ones where nothing changed. `CutsceneEditorPanel.
ShouldIgnoreBindingEcho` does both, and the equality half is the half that fires.

To tell a flicker like this from a stable panel without watching it: sample the inspector's child
`GetHashCode()`s from two separate `execute_code` calls seconds apart. Same instances = stable; all
different = rebuilding every frame.

### The toolkit package's Editor sources may not use `Handles` at all
`PackagingConformanceTests.Conformance_E_NoImguiApis_InEditorSources` greps every
`Packages/com.dotsanimationtoolkit/Editor/**/*.cs` (comments stripped) for
`\bOnGUI\b|\bGUILayout\b|\bHandles\.` and fails on any hit. There is no exemption list. So
`Handles.DrawWireDisc`, `Handles.PositionHandle` and `Handles.Label` are all off the table for
Scene-view work in that package, and a spec that prescribes them (A64 §3.4 did) is prescribing a
build break. What works instead, and is already the package's own idiom: a line-topology `Mesh`
drawn with `Graphics.DrawMeshNow` after `material.SetPass(0)` inside a `SceneView.duringSceneGui`
handler on `EventType.Repaint`, picked with `HandleUtility.GUIPointToWorldRay` against a `Plane`.
`HandleUtility` does **not** match the regex — only `Handles.` does. See
`CutsceneMarkSceneOverlay.cs` for a worked example, and `PreviewSceneGizmos.cs`, which explains the
same constraint from the other side.

### `Authoring/` may not even *mention* the editor assembly, comments included
`PackagingConformanceTests.Conformance_C_NoUnityEditorReference_OutsideEditorOrTests` greps the raw
text of every file outside `Editor/` and `Tests/` for `UnityEditor` — a doc comment explaining *why*
a seam exists ("`Authoring/` may not name `UnityEditor`") fails the same test it is describing.
Found 2026-09-06 building A65's hold-name seam. Say "the editor assembly" in prose there.

### A mirror point flips its whole subtree; a second one inside it is ignored (fixed 2026-09-06)
`TransformSampleSystem` (and the cutscene preview's twin) mirrors a part by negating its local
`scale.x`, `localPosition.x` and its y/z rotations. On a **nested** rig that multiplies down the
chain: with `facesDirection` ticked on every target, `MaleCitizen` measured Pelvis −1, Torso +1,
Neck −1, **BaseHead +1** — the head and its whole face never flipped and the pose mirrored on every
second level. It reads as "the images flipped but the animation didn't". `MaleCitizen` and the
`MaleUnitVisual`-based units have 13 of 16 parts nested under another part.

**The owner's rule (2026-09-06): `facesDirection` marks a mirror point, and a mirror point flips
itself and everything under it, animations included.** `RigTargetBaker` now tags a facing part that
has a facing ancestor with `PartMirrorFromAncestor`, and `TransformSampleSystem` (plus the cutscene
preview) skip that part's own mirror — so ticking the flag on a descendant is redundant, not
destructive. A part's non-uniform scale rides `PostTransformMatrix`, which composes into children's
`LocalToWorld`, which is why one negation at the top reflects the whole chain. `PartFacing` is still
added to nested parts: `viewOffset` (alt-view frames) is a separate job. `NewRig` ships with three
mirror points — `Pelvis`, `UpperLeftLeg`, `UpperRightLeg`. Ticking *nothing* is still the failure
that silently turns nothing; the bake warns about it and the slot inspector says so.

### `facesDirection` is the opt-in that makes facing do anything at all, and it defaults to false
A rig whose targets all leave it false resolves facings, picks direction-set variants and turns
nothing, with no error anywhere — `PartFacing` is never even baked. `NewRig.asset` was in that state
project-wide until 2026-09-06, which is why A65's checkpoint appeared not to turn. Same family as
the empty `RigAsset.sockets` above: check the content declares the thing before debugging the code.

### Two facing-angle conventions live in the cutscene code, and they were silently mixed
A facing angle in this toolkit is measured **from +X toward +Z** — 0 east, 90 north — because
`FacingResolver.FromMovement` reads a vector whose x is east and y is north, and every consumer
builds that vector with `(cos, sin)`. A `LocalTransform` Y euler measures from +Z instead, so the two
are a reflection about 45°. `CutsceneKeySampler.TryResolveFacingAngle` derived travel facing with
`atan2(delta.x, delta.z)` — the euler convention — so an actor walking **east** resolved as facing
**north**, and with a Two-coverage direction set an east→west turn produced no mirror at all. Fixed
in A65-T3 (both twins now use `CutsceneFacingVariants.AngleDegreesFromTravel`). A mark's
`facingDegrees` really *is* a world Y rotation (`PlaceAtMark` feeds it to `quaternion.RotateY`) and
is deliberately not the same model — check which of the two an angle is before comparing them.

### A `[BurstCompile]` static cannot take a blob struct that contains a `bool`
BC1063: a struct crossing a Burst entry point must be blittable, and `bool` is not. A blob struct is
the usual way to hit this — `CutsceneDirectionVariantsBlob.hasVariants` broke the whole Runtime
assembly's Burst compile the moment a `[BurstCompile]` static took it by `in`. Either
`[MarshalAs(UnmanagedType.U1)]` the field or, when every caller is managed anyway, drop the attribute
from that one method (the class attribute is harmless).

### An unfocused Editor never repaints its Scene view, so `duringSceneGui` probes never fire
Driving the Editor over MCP with the window in the background, `SceneView.RepaintAll()`,
`sceneView.Repaint()` and even the internal `EditorWindow.RepaintImmediately()` all leave a
`SceneView.duringSceneGui` handler uncalled — the repaint is queued and never serviced. Anything
that only runs inside scene GUI (`HandleUtility.GUIPointToWorldRay`, `HandleUtility.WorldToGUIPoint`,
click picking, gizmo drags) therefore **cannot be machine-verified from a background Editor**; say
so rather than reporting it as proven. And a probe delegate subscribed to `duringSceneGui` from
`execute_code` outlives the call that added it, so a self-unsubscribing handler that never runs
stays attached and fires later, mutating assets long after the session thought it was done. Remove
it explicitly: reflect the static `duringSceneGui` field, walk `GetInvocationList()`, and drop the
entries whose `Method.DeclaringType.Assembly` is the dynamic compile assembly.

## A UI Toolkit field that is not in a panel dispatches no change events

`RegisterValueChangedCallback` is wired through the panel's event dispatcher, so a `VisualElement`
built standing alone — as an `execute_code` probe naturally builds one — never fires it. The first
live probe of `CutsceneDialogueEventInspectorProvider` reported that neither its `ObjectField` nor
its `DropdownField` wrote anything, which reads exactly like a broken binding and is not. Parent the
container into a live `EditorWindow.rootVisualElement` first (any open window will do — find one with
`Resources.FindObjectsOfTypeAll<EditorWindow>()`, never `GetWindow<T>()`), drive the fields, then
remove it. With a panel, every write landed. Found 2026-09-06 building G2's editor seam.

## A MonoBehaviour that resolves an ECS singleton in `Start()` cannot work in a SubScene project

`Start()` runs before a SubScene's baked entities stream in, so the query is empty, the bridge logs
one "no entity found" error and never retries — it then sits inert for the whole session with a
misleading message behind it. Found 2026-09-06 wiring dialogue into `DOTSTestScene` for the first
time: `DialogueUIManager` had never displayed a line in any scene in this project. It now resolves
lazily from `Update` until it succeeds, and defers the complaint 5 s so "the scene really has no
`DialogueManagerAuthoring`" is distinguishable from "the subscene has not loaded yet".
**Confirmed 2026-09-07:** `NarrativeEventManager` had the exact `Start()` shape predicted above, and
had never been placed in any scene project-wide (`FindObjectsByType` returned zero) so it had never
actually hit the bug yet. Fixed proactively using `DialogueUIManager.TryResolveEcsReferences`'s own
pattern verbatim before wiring it into `TestArea.unity` for G3.

## The cutscene layer must exist on the rig — closed 2026-09-07

Every `ActorProfileAsset` now guarantees a top layer (`layers[^1]`, always named `Override`,
`EnsureBookends()` refuses to let it be removed), and `NarrativeEventManager` requests
`CutsceneRequest.layerIndex = CutsceneApi.TopLayer` instead of a hardcoded index. The old failure
mode — a cutscene firing on a layer the bound actor didn't have, silently dropping every clip block —
can no longer happen; nothing calls out a fixed layer number any more.

## The game's facing pipeline and the toolkit's actor pipeline were on different prefabs — fixed 2026-09-07, watch for the two traps this exposed

`UnitFacing` and the `BodyPart` buffer come from `CharacterRigAuthoring`; the toolkit's rig comes from
`ActorAuthoring`. As of 2026-09-06 **no prefab in this project had `CharacterRigAuthoring`** (all 42
scanned) and only `MaleCitizen.prefab` had an `ActorAuthoring`. Measured in a live world:
`unitFacingEntities=0`, `bodyPartBuffers=0`, `partFacingEntities=6`. **Now fixed** — `MaleCitizen` has
both — but the fix was not a bare component-add, and the two things it took are worth knowing before
touching this again:

1. **`BodyPartAuthoring` and `RigTargetBaker` both bake `PartFacing`, and collide.** The toolkit's
   `RigTargetBaker` already adds `PartFacing` on any target with `facesDirection` ticked (the mirror
   roots — all of which render). `BodyPartAuthoring.Baker` used to add `PartFacing` unconditionally on
   every rendering part, so stacking both authorings on the same GameObject threw a duplicate-component
   baking exception. Fixed with a guard in `BodyPartAuthoring.Baker`
   (`FacesDirectionAlreadyBaked`) that skips the add only where `RigTargetBaker` already covers it —
   `DirectionFacing_System.md` §4 wants `PartFacing` on every quad, so the guard is narrow, not a
   blanket skip.
2. **A legacy `BaseParentAuthoring` was still live on the same parts, also baking `BaseParent`.**
   `BodyPartAuthoring`'s own header comment says it replaces `BaseParentAuthoring`, but nobody had ever
   actually removed it from `MaleCitizen` — it baked a second, redundant `BaseParent` and would have
   collided with `BodyPartAuthoring`'s own add the same way. Stripped from all 32 parts; it was dead
   weight even before this (no system reads a bare `BaseParent` without a paired `BodyPartInfo`, which
   only the toolkit's own rig-target parts ever had).

**Before assuming a facing gap is "just missing content," check for both authorings already on the
GameObject and grep for `BaseParentAuthoring`/other legacy predecessor scripts your target class's own
header comment names as superseded** — a "replaces X" comment is not proof X was removed.

### A direct `EnabledRefRW/RO<T>` query parameter collides with a writable `ComponentLookup<T>` of the same T, in either direction

Fixing the above gave `CameraVisibilitySystem.CameraVisibilityJob` real `BodyPart` buffers to iterate
for the first time in this project's history, and it threw immediately:
`InvalidOperationException: ... two containers may not be the same (aliasing)`, naming the job's own
`__CameraVisible_RW_ComponentTypeHandle` (RW) — then, after switching the query parameter to
`EnabledRefRO`, the **same** exception against the `_RO_` handle. Not the documented `in T` +
`EnabledRefRW<T>` trap above — this job iterates the ROOT's own `CameraVisible` while ALSO holding a
writable `ComponentLookup<CameraVisible>` to propagate to the PARTS, and the query-level handle
(RW or RO, either one) shares a slot with the lookup's own registration. **Fix: don't take the type as
an Execute parameter at all when a writable lookup of the same type is also a job field.** Use
`[WithAll(typeof(T))]` for presence-only filtering (no handle of its own) and read/write the current
entity's own value through the SAME lookup, e.g. `partVisibleLookup.IsComponentEnabled(rootEntity)` /
`.SetComponentEnabled(rootEntity, ...)`, exactly like every other entity the lookup touches. Found
2026-09-07, G3.

### Two overlapping narrative events share one `CutsceneActiveTag`, and the first to finish unlocks input for both — then the second re-locks it forever

`NarrativeEventManager.ExecuteEventAsync` sets `CutsceneActiveTag` on entry (when `blockPlayerInput`)
and clears it in its `finally`. The tag is a single enabled-bit on the singleton, not a refcount, so
two events in flight are two writers to one flag. Repeat-firing the same event every frame — which is
exactly what `CutsceneDebugTrigger` did after a missing pair of braces put `FireNarrativeEvent` outside
its `if (wasPressedThisFrame)` — starts a new locker every frame, so the flag is re-set true after
every release and `PlayerMoveSystem` clamps `Movement.targetPosition` to the player's own position
forever. The symptom reads as "the cutscene ended but WASD is dead", nowhere near the trigger.

Two things to check when player input never comes back after a cutscene: whether the event is being
fired more than once (`OnNarrativeEvent` re-enabled while `ActiveNarrativeEvent` is still on), and
only then the cutscene teardown itself. `CutsceneDebugTrigger.FireNarrativeEvent` now drops a press
while either bit is set. Found 2026-09-07.

**Not** a cause of this, checked and cleared while hunting it: `ClearResolvedMarkJob` needs
`CutsceneMarkIssued`, which only `UnitBakingUtil` bakes and the player never gets, so it cannot pin
the player's `targetPosition`; and `MovementAPI.HaltPathing`'s `PathfindingMode.Stop` is self-clearing
(`PathRequestSystem` disables `PathRequest` the same frame it handles Stop), so the halt
`CutsceneStartSystem` applies to a bound actor cannot outlive the cutscene.

### A cutscene actor was gated off its AI but left fully damageable, so hostiles killed bound NPCs mid-scene (fixed 2026-09-07)

`CutsceneActor` is a one-way gate: it suppresses awareness, `WinnerSelection` and
`MinionActionSelection`, so a puppeted unit can neither flee nor fight back. Nothing made it a bad
target or an invalid victim, so during the G3 acceptance run a wandering zombie simply killed both
bound actors while the cutscene played. The cutscene then completed and released two corpses —
and the symptom that surfaces hours later is **"the NPC can't walk any more"**, because `DeathSystem`
disables `Movement` and `UnitMoverJob` takes `ref Movement` (enabled-only), so a corpse is skipped by
the mover entirely. Nothing in the cutscene teardown looks wrong, because nothing in it is wrong.

Fixed in two places: `DamageEventSystem` drops any event whose target has `CutsceneActor` enabled
(the chokepoint every producer funnels through — attacks, thrown items, hazards, AOE), and
`EnemyAwarenessSystem`'s candidate loop plus `PlayerAttackSystem`'s target filter skip such a target
so nobody stands there swinging at an invulnerable actor on camera.

**When a unit "can't move" and no gate looks stuck, check `Dead` before the gates** — press `;` in
Play mode (`CutsceneDebugTrigger`) for the one-line-per-actor dump of every flag that can stop a unit,
including `hp`/`killedBy`. A staged on-camera death now has to be an authored narrative action that
runs after the release, not damage during the scene.

### Reverting a `[BurstCompile]` file to its exact original text can re-serve stale Burst code

Proving a new test can fail means reverting the fix, watching it go red, and putting the fix back.
On `DamageEventSystem` the put-back — byte-identical to the text that had just passed — kept failing
across four runs and three domain reloads, including a forced full refresh that visibly advanced
`last_domain_reload_after_unix_ms`. The C# source was verified correct against `git diff` each time.
Rewriting the same condition in a different shape (hoisting it into a named `bool` instead of an
inline `&&`) fixed it on the next run, 10/10.

So the revert-and-restore cycle can leave a Burst entry keyed to a hash it has already seen and
poisoned — the same family as the standing BC0101/BC1055 hash errors above. **If restored code still
behaves like the reverted version, do not go hunting in your own logic: change the expression's shape
to force a fresh hash, or restart the Editor.** Recompiling alone does not clear it.

### `AssetDatabase.SaveAssets()` flushes every dirty asset in the project, not just the one you touched

Called it via `execute_code` after editing one field on `RendezvousAndDepart.asset` (a cutscene
duration fix). It also silently persisted an unrelated, already-dirty-in-memory change on
`NewRig.asset` (a billboard root entry someone had set up in the Editor but never explicitly saved) —
correct, wanted data in this case, not a corruption, but it could just as easily have been someone
else's in-progress edit. **Before calling `SaveAssets()` from `execute_code`, `git status` first** so
an incidental flush doesn't surprise you in the diff; if something unexpected shows up, read the diff
before assuming it's yours to commit.

### A same-frame skip-check that only reacts to *this frame's* state can be one frame too late

`CutsceneTimelineSystem.ApplyPose` skipped root-lane sampling while a slot's `attachedHostSlotIndex`
was live, which correctly suppressed it during a ride — but the flag flips back to `-1` the instant
`ProcessAttachMarkers` queues the Detach op, one frame *before* the deferred structural change
(`ApplyPendingAttachOps`) actually removes `Parent`. A same-frame-only fix (skip sampling only when a
Detach was queued *this specific frame*) stops the immediate double-transform corruption but not the
frame after, and the one after that — the slot has no further legitimate root-lane data post-ride, so
every subsequent frame kept re-snapping it back to the stale pre-ride key. **When "attached" or
similar is a boolean that flips at the same moment a deferred structural op is queued, a consumer
gating on that boolean needs a *permanent, monotonic* flag ("has this ever ended"), not a check of the
current instant** — the current-instant check is exactly one frame stale relative to when the real
state changes. Cost two attempts here; verify a detach/release-style fix by watching several frames
after the transition, not just the one where it fires.

### `AnimationToolkitCameraData` has no writer anywhere in the project — billboarding silently never runs

Confirmed live (`execute_code`, zero entities carrying the singleton, in Play mode, cutscene or not):
`BillboardResolveSystem` requires this singleton to run at all (`RequireForUpdate`), and nothing in
`Assets/_Scripts/` ever wrote it. Flagged as a known gap in `verify-billboarding.md` back on
2026-08-17 (the sample writer `ToolkitCameraSync` was deleted with the demo scenes it served) and
never closed when `MaleCitizen` was migrated onto the toolkit's rig — so every `BillboardRootElement`
on every actor has sat at its baked default (`resolvedRotation = identity`) the whole time, silently,
with `AnimVisible`/`CameraVisible` both green and no console warning. Fixed by
`AnimationToolkitCameraBridge` (`MonoBehaviours/Managers/`), writing from `Camera.main` every
`LateUpdate`. **A toolkit system whose `OnCreate` does `RequireForUpdate<SomeHostWrittenSingleton>()`
can look completely inert — no error, no warning, just nothing happening — check whether that
singleton actually exists at runtime before debugging anything downstream of it.**

### A cutscene's locomotion owns Base until `CutsceneEndSystem` clears `CutsceneActor`

`UnitAnimationAssignmentJob` (G6-P2) returns immediately whenever `CutsceneActor` is enabled on the
bound unit — the toolkit's own `CutsceneTimelineSystem` auto locomotion (A73 §3.3) is Base's only
writer for that whole window, driven by the actor's real displacement, not by `Movement.isMoving`.
Adding a *third* idle/walk writer anywhere for a unit mid-cutscene (a behavior command, a debug menu,
anything that calls `PlaybackApi.PlayAnimation` on the locomotion layer) will fight it silently —
there is no error, just a clip that keeps getting re-picked out from under whichever writer expected
to own it. Gate any new Base-layer writer on the same flag, or wait for `CutsceneEndSystem` to clear
it and hand the layer back.

## Camp loop — resources, workstations, summons

### `ResourceLedger.Get` includes the stores at camp; `GetHeldHere` does not
A negative `Add` on the player's ledger is paid by `CampStore`s at camp first (`ResourceStack.inCampStores`, settled by
`CampStoreSettleSystem`). Code that means "physically in this caravan or store" needs `GetHeldHere` and `AddToHolderOnly`, or it
checks one place and charges another. Zombies go through `CampStorage`, which already does this.

The caravan's shared cargo limit (OS-D37) is a `StorageCapacity` row under `CargoSpace.SHARED_LIMIT_ROW`, and `ResourceChangeSystem` does
**not** enforce it: a plain `QueueAdd` overfills the caravan. That is deliberate for one-off rewards, so they are never lost. Anything
that moves or gathers goods must ask `CargoSpace.RoomFor` first (`CampStorage` in jobs, `PlayerCargo` on the main thread). It answers in
units of the resource, not in space: a body takes 3 (`CargoSpace.SpacePerUnit`), so two free spaces are room for 0 bodies and 2 wood.

### ResourceLedger spends read the LIVE ResourceStack, not pending deltas
Two spends in one frame can both pass the affordability check. `WorkstationSummonSystem` therefore processes one request per frame, and `WorkstationCraftSystem` computes the affordable count up front rather than checking per craft.

### Resource save/load mirrors run every frame
`ResourceLoadSyncSystem` only writes rows that differ, so the per-frame mirror is idempotent. Ordering is what stops the two directions fighting: save runs before `PersistentSaveSystem`, load runs after `PersistentLoadSystem`.

### A query over a usually-disabled enableable request needs IgnoreComponentEnabledState
An `EnabledRefRW` in the query alone filters to enabled entities, so a request that is normally DISABLED (e.g. `WorkstationFurnaceToggleRequest` in `WorkstationFurnaceSystem`) is never matched and the system silently skips everything. Add `.WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)`. Caught by `WorkstationFurnaceCraftTests`.

### Revert-to-fail in PlayMode tests can run stale Burst code
After a mutation or a revert, Burst can keep serving the old compiled code, so the test passes or fails for the wrong reason. Switch Burst off (`Unity.Burst.BurstCompiler.Options.EnableBurstCompilation = false`, via execute_code), run the test, then switch it back on.

### Summoned minions bypass UnitSpawner
`UnitSpawner` places units out of camera view at random points. Summoned minions therefore do not go through it, so the camera-view rule does not apply to them. See CL-A6 in [[CampLoop_System]].

### `*Singleton*` query APIs throw on enableable components
`EntityQuery.HasSingleton/TryGetSingletonEntity/GetSingletonEntity<T>()` throw `InvalidOperationException` when `T` is `IEnableableComponent` — even on a `WithPresent` / `IgnoreComponentEnabledState` query. The gate and unit tests do not catch it (it fires at runtime, from Burst as an abort). Read `query.ToEntityArray(Allocator.Temp)[0]` instead (`WorkstationDestroyedSystem`, `CampLoopGameOverUI` — the disabled `CampLoopGameOver` singleton).

### UI Toolkit buttons ignore the custom unit-control cursor
`UnitSelectionCursorUI` hides the OS cursor in the Player, Vehicle and ControlUnits maps and draws its own image. Since 2026-11-08 it sits exactly on the real mouse position (a gamepad stick in ControlUnits moves it away until the mouse moves again), and the Menu/MapUI maps hand back the OS cursor. With the stick, UI Toolkit never sees a pointer there. Panels used in Control Units mode must hit-test `CursorScreenPosition` themselves (`RuntimePanelUtils.ScreenToPanel` with Y flipped + `panel.Pick`) and register with `VirtualCursorUiRouter` so `UnitSelectionManager` swallows the click instead of commanding minions (`WorkstationMenuUI`).

### A new UnitType needs its own BrainSO
The brain library is indexed by `UnitType`; a type with no `BrainSO` in `_BrainLibrary` has no actions, so move/attack orders resolve to action def -1 and the unit silently ignores them (PlayerZombieBrute/Runner, 2026-10-13). `UnitBrainCoverageTests` now fails for any player-controllable unit without a brain, and `MinionActionSelectionSystem` warns `cannot Move: no Wander action`.

### A leaned camera view matrix drops shadows unless culling stays upright
`CameraWorldLean` leans the world through `camera.worldToCameraMatrix`. If `camera.cullingMatrix` is left to follow that leaned matrix, URP culls shadow casters wrongly and tall objects lose their shadows with no warning. The component sets the culling matrix from the upright view with a widened frustum (`cullingMargin`). Found in the 2026-10-15 lean study. Anything that lean-tilts sprites itself (a screen-aligned billboard) leans them twice, which is why `VisualBillboardSystem` is upright now.

### Units and gather nodes must be scene ROOT objects in a subscene
A unit or ResourceNode authored under a parent GameObject bakes with `Parent`, so its `LocalTransform` is parent-relative. Movement, awareness, leash and gather maths all read `LocalTransform.Position` as a world position, so a parented unit walks to the wrong points and mis-measures distances. In CampLoop the bandits under `BanditCamp` "walked off the map" and never noticed the player, because they were offset by the camp's ~27 m. Group with naming, not hierarchy. Static dressing (tents) can stay parented.

### Motivation considerations only see x = 0.5–1
`ConsiderationScoringSystem.GetMotivationRatio` is `(value+100)/200`, but motivations live in 0..100, so a need's curve input only spans **0.5 (empty) to 1.0 (full)**. A curve authored over 0..1 (like the original SitAction, 1 at x=0) peaks around 0.5 when starving, so need-driven actions lose to distance-only Wander. Author need curves from x=0.5 (urgent) to x=1 (satisfied). Sit, EatFromSupplies and ListenToMusic were re-curved on 2026-10-17; Eat, Drink and UseHealingItem still use the old shape.

### ActionRequest was never turned off; ThinkRate is what throttles it now
Before 2026-10-17 no runtime system ever disabled `ActionRequest`, so every `[WithAll(ActionRequest)]` awareness job (Enemy, Item, Interaction, Navigation, Social, Throw) ran every frame for every brain unit. `ThinkScheduleSystem` now enables it for units with `ThinkRate` (from `UnitSO.thinkInterval`) only when idle or every interval, staggered. Do not gate needs or anything time-integrated on ActionRequest: `MotivationDecaySystem` was un-gated for this reason. Something that must force an immediate re-think should set `ThinkRate.timeUntilNextThink = 0`; enabling ActionRequest directly is overwritten next frame.

### A pickable item needs PlayerInteractable or it can never fly
`ThrownItemSystem` / `ThrownItemHitSystem` query `EnabledRefRW<PlayerInteractable>`, and the throw paths toggle it. Items without the component (every `ItemAuthoring` item before 2026-10-17) were thrown but never moved. `ItemAuthoring` now bakes it. An item also has `EquipBy.owner == Null` while airborne, so AI item scans must skip items with `ThrownItemRequest` enabled.

### Rock used to sit on ItemType slot 2 (MedKit)
`Rock.asset` and the DOTSTestScene rocks were serialized as `itemType: 2`, which is `MedKit` in today's enum, so `ItemAuthoring` gave them a `MedKit` component. They are now `ItemType.Rock` (appended). The other item SOs' ints (6–9) also don't match their names; check the serialized int before trusting an item's enum name.

## Unity can silently drop one `.cs` from an assembly's compile list (2026-10-20)
`IntoxicationSystem.cs` compiled in the offline gate (144 files) but Unity's `CompilationPipeline` listed 143. The system was simply never created at runtime, with no error anywhere: not in the console, not in `Editor.log`. A ForceUpdate reimport, a clean-cache recompile and deleting the `.meta` (Unity reused the cached GUID) all failed. **Renaming the file fixed it.**
- Detect: compare `grep -c '\.cs"' Library/Bee/artifacts/*.dag/<Assembly>.rsp` with the file count on disk (or `CompilationPipeline.GetAssemblies()[...].sourceFiles.Length`). A system that is "NOT CREATED" in `World.GetExistingSystem` despite compiling is the symptom.
- Suspected trigger: the file was edited while Unity was mid-compile in the same minute it was created. Not confirmed.
- **Second occurrence 2026-10-24:** `Utils/CaravanDoorControl.cs`. Two files were written into `StitchPunk.Utils` in the same second and only one was dropped. The symptom was CS0103 in every *caller*, in both the gate and the Editor, which reads like the stale-DLL gotcha below but survives recompiles. `LoadAssetAtPath<MonoScript>` returned null at first. Renaming the file (`CaravanDoorStateMachine.cs`, class name unchanged) fixed it again. **Check the `.rsp` before chasing a "missing" new type.**

### `SystemAPI.Query` takes at most 7 type arguments (2026-10-23)
`Entity` from `.WithEntityAccess()` doesn't count toward that limit. Past seven, read the extra components with `SystemAPI.GetComponent`/`IsComponentEnabled` inside the loop, but **never on a type the same query holds read-write**: use another source (e.g. `CollisionWorld.Bodies[...]` for a position) or move that type out of the query.

### A new type in an upstream assembly breaks the offline gate and Burst until Unity recompiles (2026-10-23)
`devloop gate` compiles the named assembly from source but links its references against Unity's last-built DLLs, so a new type or field in `StitchPunk.Components`/`Data` shows up as CS0246/CS0117 in every downstream gate. That's a stale reference, not a bug: refresh the Editor once and re-gate. Burst can also log "Error while generating hash ... Could not find type <hash> in assembly `Burst.Compiler.IL.AssemblyNameReferenceAndMetadata`" for **any** Burst method that touches a type newly added to an upstream assembly (2026-10-23: the new `VfxType` in `StitchPunk.Data`, through `VfxUtil.Play` and through the `VfxRequest.type` field alike). Every DLL on disk had the type: the stale copy is Burst's JIT cache. It survives forced recompiles; **only an Editor restart clears it** (see the Burst JIT cache memory). Meanwhile the method runs managed, so play still works. Find the method with `Module.ResolveMethod(<token>)` / `ResolveMember` via execute_code, and don't "fix" the code.

### A main-thread `ComponentLookup` write throws while another system's job touches that type (2026-10-23)
`SystemAPI.Query` completes the jobs for its own query types, but writing through a `ComponentLookup` on the main thread waits for nothing. `SpawnStateInitSystem` and `SpawnInitCleanupSystem` threw `InvalidOperationException ... must call JobHandle.Complete() on the job ZombifyJob / PersonalityRollJob` **every frame**. Each throw aborted the system partway through, so `NewlySpawned` never switched off, pooled units were only half reset, and the stack-trace logging cost ~5 ms a frame. The Entities error can name the wrong component (`NativeText.ReadOnly`); trust the job name. Fix: `state.CompleteDependency()` before the writes. A lookup registered in `OnCreate` already folds those jobs into the incoming dependency.
- Detect: `grep -c '^InvalidOperationException' Editor.log`, or `Missing Profiler.EndSample ... <System>` (the throw skips the marker's end, so later systems show up nested under it in the Profiler).

### The player prefab draws nothing (2026-10-23)
`PlayerUnit.prefab`'s `Visual` child holds only a Transform; the one mesh under `BaseUnit` is the selection ring at scale 0. Anything visual aimed at "the player's body" (roll squash/spin, afterimages) needs a renderer under `Visual` first.

## `PlayerPickupJob` clears the E press for everyone (2026-10-28)

`OnInteractPlayerInput` is a one-frame flag with no owner, and `PlayerPickupJob` (`ItemEquipSystemGroup`) sets it false every frame it is set, whatever the target is. Any system that reads the E press must run before `ItemSystemGroup` (`WorkstationInputSystemGroup` is the precedent); a reader in a later feature group such as `TradeSystemGroup` sees the flag already cleared and silently never fires. Found by play-testing the Trade pigeon, which no compile gate or unit test could catch. Trade's Phase 3 hand-over needs this.

## `SystemAPI.GetSingleton<T>` threw in a system that also had a `Query` (2026-10-29)

`PigeonFlightSystem` died every frame with "GetSingleton() ... but there are 0" and "required component type was not declared in the EntityQuery" on `GetSingleton<TradePigeonSettings>()` while the entity existed, after a `SystemAPI.Query<RefRO<LocalToWorld>>().WithAll<PigeonArmTarget>()` was added to it. `GetSingletonEntity<T>()` + `GetComponent<T>(entity)` in the same system fixed it. Cause unproven (a source-generator query mix-up is the suspect); if a Burst system's singleton read throws impossibly, switch to that pair before debugging the data.

## PlayMode test runs swap the open scene (2026-10-29)

`run_tests` in PlayMode leaves the Editor on a temporary `InitTestScene<guid>.unity`. Entering Play mode after it runs an empty world (no Player, no subscene entities), and every singleton query fails. Reload your scene (`manage_scene load`) before any in-scene Play check, and note the subscene is closed again until you reopen it.

## On foot there is no pointer: UI that opens on foot must be modal (2026-10-30)

The virtual cursor (`CursorPlayerInput`/`CursorScreenPosition`) and the Select/Command clicks exist only in the `ControlUnits` action map, i.e. while mounted at the workstation. The Player (on foot) map has no cursor, so a UI Toolkit panel that appears on foot is unclickable and cannot be closed unless it takes over input. `WorkstationMenuUI` gets away with `VirtualCursorUiRouter` only because it is shown while mounted. Anything that can appear on foot (the trade letter) uses `PlayerInputManager.OpenModalUi`, which reuses the pause menu's UI-map mode without taking Esc from the pause menu. Gameplay keys are `PlayerControls.inputactions` actions polled through `PlayerInputManager`, never `Keyboard.current`. Found by the owner in play; the first Phase 2 version routed clicks through the virtual cursor and was dead on foot.

## Saving a buffer: mirror it into a `FixedList` on an `IPersist` snapshot (2026-10-30)

The generic save only copies `IComponentData` structs (no buffers). `FixedList512Bytes<T>` / `FixedList4096Bytes<T>` of unmanaged elements round-trip through the raw-byte encoder (checked by `TradeSaveTests.TheSnapshotsSurviveTheGenericSaveEncoder`; copy it for the next one), so a buffer is saved by a sync system that fills a snapshot component before `PersistentSaveSystem` and refills the buffer after `PersistentLoadSystem`. A snapshot can only be restored into a component the entity already has, so add it to the entity from the first frame. Make the load side compare snapshot with live state: a save frame leaves the snapshot flagged "pending" but equal to live, and must not re-apply (it would re-queue side effects).

## UI Toolkit panels got no mouse/key/pad input at all: the scene's EventSystem had no input module (2026-10-30)

`CampLoop` has an `EventSystem` on the Main Camera but no `InputSystemUIInputModule`. With an EventSystem present UI Toolkit's own fallback input is switched off, so real pointer, key and pad presses never reached any UITK panel (the trade letter could not be clicked or closed). `PlayerInputManager.ConfigureUiInputModule` now adds a module at startup and feeds it THIS PlayerInput's `UI` map, so UI input flows exactly while that map is current (pause menu, modal panels). **Do not trust a UITK panel test that sends `NavigationSubmitEvent`/`ClickEvent` straight at a button**: that bypasses the whole input path and passed while the panel was dead in the game. Check `EventSystem.current.currentInputModule` is not null, and that the module's `point`/`leftClick` actions are enabled in the map you expect.
- **It bit again on 2026-11-18 with the title screen:** the PlayerInput sat on the gameplay `Player` map, so the UI-map module was dead and nothing on the title could be pressed. `BootFlow.Start` now calls `PlayerInputManager.BeginTitleScreenInput()` (switches to `UI`, and blocks `UI/Cancel` from opening pause). `FinishTitle` calls `EndTitleScreenInput()`, which restores the player entity's own `PlayerActionMap`. Any new full-screen UI shown outside the pause/modal paths needs the same handoff.

## A fixed-size UITK panel can run off the screen: lay it out with max-height and a ScrollView (2026-10-30)

The trade letter used `top: 50%; margin-top: -260px` and grew with its offers; four cards made it 926 px tall at y=280, so Close sat at y=1148 on a 1080 px screen. Anchor from the top, set `max-height: 92%`, put the variable list in a `ScrollView` and pin the title/footer/Close buttons with `flex-shrink: 0`. Measure `worldBound` against `Screen.height` when a panel's content count can vary.

## Terrain streaming (2026-10-31) — full list in [[Terrain]]

- Unload tile subscenes only inside the fixed step, before physics (`TerrainStreamingSystemGroup`). Anywhere else leaves a stale physics world holding a freed collider blob and `UnitGravityJob` throws "BlobAssetReference is not valid" from a Burst job.
- `SceneSystem.LoadSceneAsync` / `UnloadScene` are structural changes: re-fetch every `DynamicBuffer` from `SystemAPI.GetBuffer` after them, or the buffer is invalidated and the system silently stops working.
- The first streaming update must load the ring with `BlockOnImport | BlockOnStreamIn`; units simulate from frame one and fall through ground that is still streaming.
- A new `.cs` whose `.meta` is written after Unity's compile started can be left out of its assembly for good, with no error. `AssetDatabase.MoveAsset` re-registers it.
- A test that creates GameObjects in the ACTIVE scene can leak them into `CampLoop.unity` on the next `SaveScene(active)` (it once grew 100k lines). Run such tests in `EditorSceneManager.NewPreviewScene()` and check `git diff --stat Assets/Scenes/CampLoop.unity` afterwards.

## Some classes are never mentioned anywhere and still run: "unreferenced" does not mean unused (2026-12-15)
- Entities finds every `Baker<T>` by type, and Unity starts every `[RuntimeInitializeOnLoadMethod]` by itself. No code, scene or GUID names them, so a search for references finds nothing.
- The 2026-12-12 cleanup (`3bdbf507`) deleted four of them that way. `TerrainTileHeightFieldBaker` gave every terrain tile its ground heights: without it `CaravanGroundingSystem` and `TerrainFloorSafetySystem` never run and grass cards skip every spot, all with no error. `PaintedDecalBaker` (behind `#if PAINTED_ENTITIES`, which is set) gave each subscene decal its own atlas tile and tint. `SaveThumbnailCapture` was the only writer of a save's `thumb.png`. `UnitInspectorPanel` was the window of the unit inspector. All restored on `spec/wagon-crew-ground`.
- What it looked like: wagons stayed at their authored y = 0 on a hill 0.9 m high, so their crews spawned under the ground and fell forever. Where the ground was near 0 nothing was wrong.
- Before deleting a class, check for `Baker<`, `ISystem`, `SystemBase`, `[BakingType]`, `[RuntimeInitializeOnLoadMethod]`, `[InitializeOnLoad]`, `AssetPostprocessor` and `[MenuItem]`. A baker nested in its own unused authoring is safe; a baker for somebody else's component is not.

## Every Baker and baking system carries `[BakingVersion]`: bump it when baked output changes (2026-11-11)
- Without the attribute Unity keys every subscene import on the assembly's module id. 16 baking systems live in `StitchPunk.Systems`, so any system edit re-imported every subscene. With it (`[BakingVersion("stitchpunk", N)]` on all of them), a subscene re-bakes only when its own content, a type it uses, or a version number changes.
- The trap this buys: edit a `Bake` body and forget to bump N, and every cached subscene keeps the OLD bake with no error. `devloop lint` rule `baking-version` flags a changed baker file whose version line did not change, and any baker that lacks the attribute (one unversioned baker puts the whole assembly back on rebake-on-every-change, with a console warning).
- "Its own version number" is wrong in one way (audit 2026-12-12): Entities folds **every** `[BakingVersion]` in the project into one global hash (`TypeDependencyCache.cs:255-282`, `RegisterCustomDependency(SystemsVersion, hash)`), so bumping any baker's N re-imports **every** subscene, all 121 `_BigWorld` tiles included (~1.5 s each on the import workers). It cannot be scoped per subscene; batch bumps where you can. The edit-mode preview shows the strategic stand-in while they re-import (`TerrainEditorTileResidency`).
- Never hash editor-persisted state with `System.HashCode`: it is seeded per process, so the value changes on every Editor restart (`TerrainNavBaker.BlockerHashOf` uses a hand-rolled combine).

## A SingleChannel texture imports as Alpha8 unless you set `singleChannelComponent = Red` (2026-11-27)
`TextureImporterType.SingleChannel` defaults to the Alpha component, and an Alpha8 texture reads 0 from `.r` in HLSL. The terrace corner-level texture did this from PT3 on: every corner decoded to level -3, so no terrace rim art ever drew (the "ink is painted under the wall" theory was wrong). Set it through `TextureImporterSettings.singleChannelComponent`, and probe a texture's real values with a Blit + ReadPixels before trusting a shader path.

## `Shader.SetGlobalColor` does not gamma-convert (2026-11-27)
Unlike `Material.SetColor`, a global colour arrives in the shader as given. Inspector colours are sRGB, so push `colour.linear` or they render far too light (0.2 showed as 0.47).

## Terrain / Grass (2026-12-02, Grass + Weather run; ledger `Specs/GrassWeather_Run_Ledger.md`)

### Tile data coordinate (0,0) on every tile collapses height fields and cover grids onto one tile
`TerrainTileHeightFieldBaker.cs:52` bakes the coordinate from `TerrainTileData.coordinate`. All nine sandbox tiles held (0,0), so every height field claimed tile (0,0) and plateau grass was planted inside the mesh (-0.03 m); nine cover grids collapsed into one. Fix: real coordinates (patched in place). Why the builder wrote zero is still NOT found (2026-12-03: no code path re-imports the data asset); since then `EnsureTileData` sets the coordinate BEFORE `CreateAsset`, so the first file on disk already carries it and a reload from disk cannot hand back (0,0); `GrassSandboxSceneBuilder` now reports `tileCoordinatesDistinct` and errors if it is not the tile count.

### `TerrainTileCreator.ConvertToTileScene` leaves the SubScene object in the wrong scene
It makes a temporary scene active and closes it, so the SubScene object lands in whichever scene Unity falls back to (a tile landed in `BiomeWorld`, dirtying it). Fix: move the object into the target scene afterwards and check foreign scenes for strays.

### `NewSceneMode.Additive` fails while the only open scene is untitled
Run builders with a saved non-world scene open (`Scenes/SubScenes/DOTSTestScene.unity` works).

### `_SplatMap` holds a signed distance, not coverage
0.5 is the border. A tone overlay that reads it as coverage draws wrong bands; threshold around 0.5.

### sRGB colours through `SetGlobalVectorArray` are not converted
Same family as `SetGlobalColor` above: pass `colour.linear`, or the result renders about twice as bright and washed out.

### `Sprite.textureRect` is the trimmed mesh bounds and differs per sprite
Slicing a shape set with it gives uneven regions. Use `sprite.rect` (`GrassCardShapeSetBuilder.cs`).

### Plateau added after a tile baked: stale height field (partly proven)
Proven: height fields and cover grids refresh only for tiles whose subscene is open. NOT proven: that staleness, rather than the (0,0) coordinate bug above, caused the plateau-top grass fault. Re-bake open tiles first, then re-check.

### Cover grid must be re-baked after ground or road changes
Only open tile subscenes re-bake; a road bake re-bakes cover for affected tiles, a ground edit does not. Open the tiles, then rebake.

### Two bakers adding the same component to one object throw a baking error
`GrassTrampleStamp` was added by both `UnitAuthoring` and `PlayerControllerAuthoring` on the player (found on first play, not by the gate). One baker per object adds it (`GrassTrampleStampAuthoring.cs` holds both paths).

### A ScriptableObject class that shares another class's file makes a script-less asset (2026-12-03)
`WeatherLibrarySO` lived at the bottom of `WeatherPresetSO.cs`. `CreateAsset` wrote `m_Script: {fileID: 0}`, the asset loaded as null after a reimport, the baker saw no library, and `WeatherLibrary.library.IsCreated` stayed false, so every `WeatherChangeRequest` was dropped without a word. One ScriptableObject or MonoBehaviour per file, named after the class.

### No weather in a scene is three separate things, each silent
`WeatherShaderBridge` only pushes values. Presets need a `WeatherAuthoring` (with the library) baked in the world's gameplay subscene, or there is no `WeatherState` and the bridge falls back to its own defaults. Cloud shadow needs a `TerrainGradeApplier` WITH a preset: the cloud strength, size and base speed live on `TerrainGradePreset`, and weather only multiplies them. All three shipped presets have `cloudSpeedMetresPerSecond: 0`, so clouds never drift whatever the weather says. Menu `Stitch Punk/Terrain/Grass/Add Weather Presets To Open World` does the first two. Since Weather Phase 1 a missing `WeatherAuthoring` also means no weather schedule, no rain from `WeatherState` and no saved weather: `WorldAtmosphereDriver` quietly falls back to its own `WeatherKind` roll. A preset asset with the new look fields left at their defaults (rain 0, light 1) gives a Storm with wind but no rain or lightning.

### Editing a `.cs` while play mode runs kills the ECS world
A focused Editor auto-refreshes, recompiles and reloads the domain mid-play; `Application.isPlaying` stays true but `World.DefaultGameObjectInjectionWorld` is null. Finish edits and compile before entering play for a capture run.

### Editor frame time is pinned to the display refresh
`Time.unscaledDeltaTime` sat at 16.6 ms with `vSyncCount` 0 and no target frame rate, so an on/off frame-time comparison reads zero until the frame goes over budget. Compare `FrameTiming.cpuMainThreadFrameTime - cpuMainThreadPresentWaitTime` and `cpuRenderThreadFrameTime` instead, in short alternating on/off blocks, and take the median of the per-round differences (`GrassLookCapture.BeginBudget`).

### `ShaderMessage` lives in `UnityEditor`, not `UnityEditor.Rendering`
The wrong namespace is CS0246 in spike runners.

### Edit-mode `camera.Render()` of a world scene draws only the active scene's own objects
Tile-scene renderers (and unrelated URP/Lit ones) were missing from three scripted renders of `BiomeWorld`. Capture in Play mode.

### `devloop gate` cannot check `Assembly-CSharp-Editor`
Exit 2 (unknown assembly). Editor scripts outside a package need the Editor compile pass (`read_console`).

### Road tool `HandleDrag` returned silently when no heightmap was under the mouse
`Editor/Terrain/Roads/TerrainRoadTool.cs` `HandleDrag(Event)`: `TryGroundUnderMouse` found no loaded tile, so knots could not be dragged and nothing said why. Now falls back to a horizontal plane at the knot height. Cause read from code, not reproduced.

- **`Assertion failed on expression: 'IsNormalized(dir, 0.0001f)'` with no stack, several per rendered camera, in edit mode too** = a shadow-casting light whose saved rotation is not unit length (2026-12-04: the sun's prefab override in eight world scenes held a quaternion rounded to five digits, length 0.999915). Print `transform.forward.magnitude` for every Light; fix the saved rotation. It is not a script writing a bad direction.
- **`Logs/Editor.log` in the project can be days stale** while the live log is `%LOCALAPPDATA%/Unity/Editor/Editor.log`. Check the modified time of both before reading either as "the" log.

### A job that writes `MaterialMeshInfo` must be complete before the frame renders (2026-12-06)
Entities Graphics' culling callback runs during rendering, outside the system dependency chain, and schedules `FrustumCullingJob` reading `MaterialMeshInfo`. A system job still writing it (enabled bit included) throws `InvalidOperationException: The previously scheduled job ... writes to ... MaterialMeshInfo` every frame. Each throw aborts culling half way: its TempJob filter is never freed (console: `TempJob leak`, `JobTempAlloc ... 4 frames old`), `SelectLodEnabled` is orphaned, and later `CompleteAllTrackedJobs` or structural changes throw too. `FarViewSmallThingCullSystem` did this while zoomed out and the Editor reached 83 GB. Call `CompleteDependency()` in the same `OnUpdate` that schedules the job. Check: zoom out for a minute and grep the Editor log for `previously scheduled job`.

### A merged citizen shows only Base-layer body clips, and `Once` lets the head pop back (2026-12-07, A115)
A merge group draws one profile layer. A death clip on Action left the body standing; a `Once` death on Base dropped the sampled head back to rest when the layer finished. Deaths are on Base with `LoopMode.Hold`. Details: [[Systems_Animation]], "Death tiers and merged citizens".

### An animation's `ragdollTrigger` fires no matter who queued the command (2026-12-07, A115)
Any system that wants a unit dead **without** the live ragdoll must remove the queued Death `PlayAnimation` command before `CommandApplySystem` runs, as `DeathTierSelectionSystem.RemoveQueuedDeathAnimation` does. Filtering `RagdollLaunchInitSystem` alone is not enough.

### Setting `Health.healthAmount = 0` by hand does not kill a unit (2026-12-07)
`DeathJob` runs on `Dead`. A test or tool must also enable `Dead`.

### Turning one main-thread sync point into a job moves the wait, it does not remove it (2026-12-08)
The benchmark build agreed with the Editor (ledger entry 19), so the four conversions were reverted; they are in commit `46f56289` for the day the whole chain is converted.
`PlayerMoveSystem`, `PlayerBodyBlockSystem`, `WorkstationMountPinSystem` and `ItemAttachSystem` became jobs and dropped out of the profile, and the frame stayed the same: the next system that touched `Movement` / `LocalTransform` on the main thread took the whole wait (`FlowFieldFollowerSystem`, `SetupUnitMoverDefaultPositionSystem`, `ThrownItemSystem`, each near zero before). Follow a chain to its end before expecting a gain, and re-measure after each link.
- Measure: `ProfilerCaptureJobWaitReport.WriteReport(rawPath)` from `execute_code` on a profiler `.raw` (the benchmark's, or one recorded in play with `Profiler.logFile` + `enableBinaryLog`). It writes `<capture>_job_waits.tsv`, wait and total per system.
- A `ProfilerRecorder` found by marker name can pick a dead handle: `ProfilerRecorderHandle.GetAvailable` returned 37 handles for 24 system marker names in the Editor. Record every handle with the name and add them up.
- `FixedStepSimulationSystemGroup`'s own marker wraps all of a frame's steps; count steps on a system inside it (`BuildPhysicsWorld`).

## Simulation tiers run (2026-12-08)

### A job cannot be scheduled with a native container that was never created
"The UNKNOWN_OBJECT_TYPE JobData.spotEntityById has not been assigned or constructed" at `Schedule`, even though a `bool` guards every use inside the job. A `default` container from a missing optional singleton is not allowed. Pass an empty one allocated from `state.WorldUpdateAllocator` (`CrowdActivitySystem`). The offline gate cannot see it.

### A `ScheduleParallel` job that matches nothing still costs about 0.35 ms summed over 19 workers
Measured twice on 300 citizens: thirteen awareness jobs cost 4.2 ms with 47 brains thinking and 4.5 ms with every brain off. Turning units off does not make a parallel job free. A job that does almost nothing per unit belongs on `.Schedule` (`CrowdMoverCollisionModeJob` went from 0.3 ms to nothing that way).

### `TerrainNavFocus` only exists in terrain worlds
TestArea and MarketStreet have no nav focus, so a system that returns when there is none silently does nothing there. The tier, crowd, population and mob systems fall back to the `Player` entity; copy that.

### `SwapBrainSystem` rebuilds far more than the brain
It rewrites `UnitData.unitType` and `Faction` and clears and refills `AttackFaction`, `AvailableAttack` and `Motivation` from the unit library entry. Anything appended to those buffers at run time is gone after any swap (zombify, mob join, mob disband). A new swap target needs a `UnitSO` in `_UnitLibrary` and a `BrainSO` in `_BrainLibrary`.

### Every unit is an interaction "spot" too
`MaleCitizen.prefab` carries `InteractionAuthoring(Talk)`, so each unit bakes an `InteractionSpot`, and spawned units share their prefab's id. `InteractionSpotRegistrySystem` therefore registers schedule spots only. Never treat "has `InteractionSpot`" as "is a place".

### A hero post's ids come from baked positions
`InteractionAuthoring.SpotIdFor(position, actionType)`: moving a stall or a door re-keys it, and the household slot recorded under the old id is orphaned (a new household moves in).

### `SwapBrainRequest` alone does nothing: enable `ActionInterruptRequest` with it
`SwapBrainJob` takes `EnabledRefRW<ActionInterruptRequest>` without a `[WithPresent]`, so it only matches units whose interrupt request is ALREADY enabled. Revive and zombify enable both, which is why it always worked. The first mob (2026-12-08) had 40 members with the request pending for ever and their citizen brains still on. Whoever enables `SwapBrainRequest` enables `ActionInterruptRequest` on the same unit. A fixture cannot catch this unless it runs `SwapBrainSystem`.

### A pooled body resumed its old behaviour
`SpawnStateInitSystem` never reset `StateMachine`. A filler recycled while walking into a door came back still targeting it, and was recycled again the frame it spawned at a door (found on the market street: a district that could not refill). `PopulationSpawnResetSystem` now resets it to idle on every arrival.

### A horde's flow field moves only the members that ask to follow it (2026-12-08)
`HordeUtils.SetHordeTarget` sets the target and `HordeSystem` finds or requests ONE field through one member; nothing puts the other members on it. Each member needs its own `PathRequest` with `requestedMode = FlowField` for the same target (`MobSteeringSystem.SendFarMembersAlongTheSharedField`). And a request for a trip under `NavGridSettings.crowdMinimumTravelDistance` (20 m) stays on A* whatever mode it asks for, so a small test scene never shows the field in the profile.

### `PopulationSnapshot` is on two entities: never read it as a singleton
The save keeps a copy on the GameData entity. The live one is `WithAll<PopulationSnapshot>().WithNone<GameDataTag>()`. The copy was on the Player until the first player build with it crashed at start-up: see the next entry.

### The Player entity is 9.3 KB of a 16 KB chunk before the save mirrors: never add a 4 KB component to it
`TradeBoardSnapshot` (4.6 KB) and `HarvestedNodeLedgerSnapshot` (4.1 KB) already ride on the Player, which leaves about 2.3 KB. A third 4 KB mirror throws "Entity archetype component data is too large" in the Editor (easy to miss among the scene's standing errors) and is a native crash in a player build, inside `EntityManager.AddComponent`. It only shows in a world that has trade, so a test scene passes. New save mirrors go on the GameData entity, which the progress save writes the same way (`SaveRoles.GameData`).

### A held item does nothing to a melee hit unless its asset says so
`ItemSO.weaponAttack` was read for guns only. `meleeUsesWeaponAttack` makes the holder's melee swings use it (`RequestCommands.RunRequestAttack`); a brawl stays fists on purpose.

### A seed that includes the time, inside a command that runs every frame, is a new answer every frame
`RunApproach` scattered a wander waypoint with `Random(entityIndex * timestamp)`. The branch runs every frame of the walk, so the goal moved every frame and each unit ran a full A* search every frame (780 a frame at 1,000 units, the largest job in the game). Nothing looked wrong on screen. Seed per-walk choices from stable things (unit index, target entity), and when `AStarPathJob` is high, count goal-node changes before tuning the search. Fixed 2026-12-08 (ledger entry 20).

### Two game units fit one chunk, and one more does not buy frame time
A unit is about 4.4 KB over 114 sized components, each array padded to 64 bytes. Capacity 3 was reached by shrinking five buffers and benchmarked: no gain (ledger entry 20), reverted. Do not spend a pass on unit chunk density again without a new reason.

### An `EnabledRefRO/RW<T>` parameter only visits entities where T is enabled
Without `[WithPresent(typeof(T))]` (or `.WithPresent<T>()` on a foreach) the query treats the parameter as an enabled-only filter, so a job meant to switch T back on never sees the entities it should. `AnimVisibleMirrorJob` did nothing for months this way: off-screen units were never switched off. Any job that copies or flips an enabled bit needs `WithPresent` on every enableable type it names (2026-12-08, ledger entry 21).

### The camera view circle (`CameraView`) is not "on screen"
It is a circle around the ground point under the camera, clamped to 120 m. In the close view it holds ten times the units the screen does; in the far views the player is outside it. Presentation culling uses `CameraSidePlanes`; margins there are measured square to the plane, and the close view's top and bottom planes are shallow to the ground, so a few metres of margin is many metres of ground.

### GPU time in the Editor: read a pass with `Recorder.gpuElapsedNanoseconds`, not `FrameTimingManager`
`FrameTimingManager.gpuFrameTime` reads about 0.8 ms in the Editor whatever is drawn. `UnityEngine.Profiling.Recorder.Get("DrawOpaqueObjects")` (also `MainLightShadow`, `ExecuteRenderGraph`) with `enabled = true` gives real per-pass GPU milliseconds in play mode, unfocused, and matched the player build to within a millisecond (ledger entry 25). Other URP sampler names return 0 without an error, so check the number moves before trusting a name.

### `Shader.PropertyToID` in a field initializer throws on every frame, not once
A class that holds `static readonly int` shader ids is fine until a MonoBehaviour creates it in a field initializer (`private Foo foo = new Foo();`). Unity then refuses `TagToID`/`PropertyToID` ("not allowed to be called from a MonoBehaviour constructor"), the type initializer fails, and every later touch of the class throws `TypeInitializationException`. Create it in `OnEnable` or lazily in the first update. Hit by `CachedSunShadowCache` in `StrategicRigDriver` (2026-12-09).

### A compare sample of a texture ARRAY does not compile inside the sprite Shader Graph
`SAMPLE_TEXTURE2D_ARRAY_SHADOW` in an include pulled into `Shader Graphs/2DPaintedShader` fails with "cannot map expression to ps_4_0 instruction set", and everything using that graph turns magenta. The hand-written terrain shaders compiled it fine, so the gate and the ground looked right. Use one `TEXTURE2D_SHADOW` per slice (`StitchCachedShadow.hlsl` has four). After any change to `PaintedGroundCore.hlsl` or what it includes, check every shader for errors, not only the terrain ones (2026-12-09).

### A still renderer no longer carries the Default rendering layer while cached shadows run
`CachedShadowInvalidationSystem` moves every renderer without `LocalTransform` (or with `Static`) from rendering layer Default to bit 7, so the sun's cascades skip it and the cached rings draw it. Anything that filters by rendering layer (a decal, a light's `renderingLayerMask`, a renderer feature) must include bit 7 or it stops touching trees, buildings and ground. The Directional Light in `_BigWorld` already has every layer (2026-12-09).

### Gathering a query into a list every frame costs worker time that the main thread then waits for
`ToEntityListAsync` / `ToComponentDataListAsync` over every unit cost 1.2 ms of worker time a frame at 1,000 units (`GatherEntitiesJob`, `GatherComponentDataJob`). With a crowd the main thread's wait is the length of the whole job chain, so that is 1.2 ms of frame. Scan with one single-threaded `IJobEntity` that keeps its best candidate in a `NativeReference` instead (`PlayerCombatTargetingSystem`). Ledger entry 26.

### Each outline renderer feature draws the scene again
`RobertsCrossRenderFeature` and `SilhouetteOutlineFeature` each redraw their layers, so their cost grows with what is loaded and in view: 0.3 ms at ground level, 5 ms at zoom mix 0.30 in the big world once more tiles are loaded. `StrategicRigDriver` stops them at `StrategicZoomProfile.outlinesGoneAtMix01`; a fade that only lowers their strength saves nothing. Ledger entry 26.

### Entities pins every object a streamed section ever referenced (Editor memory)
`AsyncLoadSceneOperation.s_UnityObjectsRefs` (Unity.Scenes, internal static) gets every Unity object id a section references added on load and nothing ever removes them; the list marks them as asset-unload roots until the next domain reload. With `TerrainClosedTilePreview` streaming all 100 `_BigWorld` tiles in edit mode, that left 221 terrain meshes (1.2 GB CPU plus the same on the GPU) loaded after leaving the scene. `SubsceneAssetPinRelease` (Editor/DevLoop) empties the list once no section is mid-load, on scene open and on leaving Play; menu `Stitch Punk/Diagnostics/Release Subscene Asset Pins` does it by hand. No managed or serialized reference search finds this holder: it is a native id list. Whether the player build is affected is read from the benchmark table's `loaded_meshes` column.

### Unity leaks its OS fallback fonts on every reload (Editor memory)
Unity 6.5's text system builds the OS fallback fonts lazily (a hidden `Arial - Regular SDF` whose fallback table lists Segoe UI Emoji, Nirmala UI, MS Gothic, Malgun Gothic, Microsoft YaHei, Microsoft Sans Serif and Arial Unicode MS) and holds them only in non-serialized fields, so every domain reload builds a fresh set and the old one stays alive: 16 FontAssets a reload, 1,616 copies (144 MB, mostly atlases) after one session on 2026-12-14. `Editor/Diagnostics/LeakedFallbackFontCleanup.cs` frees, 10 s after each reload, copies that existed before the reload, are in that set, and are unreachable from any `TextSettings` or text-system static. Hidden Inter, Roboto Mono and Verdana fonts are reused across reloads and are never touched. Off: Stitch Punk > Dev > Free Leaked Fallback Fonts.

### "Leak Detected: Persistent allocates N" on reload is a subscene load cancelled at Play exit (Editor memory)
In stack-trace mode Unity printed only the count until Burst was off (Burst-compiled allocations carry no managed stack). With Burst off and `NativeLeakDetection.Mode = EnabledWithStackTrace`, all 30 allocations on 2026-12-14 came from `SerializeUtility.BeginDeserializeWorld`: the read buffers, blob buffer and chunks of four section loads per Play session. The cause is an Entities 6.5 bug: `AsyncLoadSceneOperation.Dispose` frees that state only from `WaitingForEntitiesLoad` on, not from `WaitingForUnityObjectReferencesLoad`. The Play world starts its next four section loads in the last frames after exit is requested, and `SubScene.OnDisable` cancels them while they wait for their objects. A check at `playModeStateChanged(ExitingPlayMode)` or polling on `EditorApplication.update` sees nothing: the loads do not exist yet at the event, and in edit mode several player loops run per editor update. Only a player-loop step caught them. `Editor/Diagnostics/CancelledSubSceneLoadRescue.cs` is that step: while a Play-mode switch is pending, it finishes the object load and moves the load to `WaitingForEntitiesLoad`, so Entities' own Dispose frees it. Delete it once an Entities upgrade fixes `Dispose`; it warns if the internal names change.

### Unity Search re-reads the whole Editor.log on every domain reload (Editor memory)
`UnityEditor.Search.Providers.LogProvider.CreateProvider` starts a thread on each reload that reads every line of `Logs/Editor.log` into the static `s_Logs` (a trimmed and a lowercased copy of each). On 2026-12-14 a 240 MB, 1.6 M-line log held about 1 GB of managed memory there, and the Mono heap never shrinks, so log volume sets the Editor's managed high-water mark. Keep the log small: `Log` stack traces are off in Player settings (warnings and errors keep theirs), the `[TerrainRebake] startup event` logs sit behind `Stitch Punk/Terrain/Dev/Log Startup Rebake Events`, and `[TerrainLoad]` behind `.../Log Load Times`. A restart starts a fresh log. Measured per event that day: a domain reload leaves 16 TextCore OS-fallback `FontAsset`s behind (Unity's, not ours); a `_BigWorld` Play enter/exit 14 to 87 MB.

### A baked reference to a merged-away piece makes live baking warn "guid-to-patch-to does not exist"
`MergedPieceStripBakingSystem` tags the pieces a merged rig replaces `BakingOnlyEntity`, so they never reach the output world. A buffer that still names one (`BodyPart`, `FakeRagdollLimb`) made live baking log `PatchEntities<...> but entity with guid-to-patch-to does not exist` per entry: about 6,000 warnings on 2026-12-14. Closed subscenes silently write `Entity.Null` there instead. `CharacterRigBakingSystem` now leaves stripped pieces out of `BodyPart` and rebuilds `FakeRagdollLimb` each pass from `FakeRagdollLimbBakingSource`; a new post-bake reference to a rig piece should skip `BakingOnlyEntity` the same way. Toolkit 0.77.2 does the same for `BillboardRootElement` (`MergedPieceStripBakingSystem` drops roots on stripped nodes).

### Save mirrors live on GameData, not the Player (chunk budget)
The Player archetype is about 7 KB before save mirrors and a chunk holds at most 16,320 bytes per entity. With `TravellingCaravanSnapshot`, `HarvestedNodeLedgerSnapshot` and `TradeBoardSnapshot` (about 4 KB each) all on the Player, the last one added threw `Entity archetype component data is too large` every frame (17 k exceptions in one session). `WorldClockSnapshot`, `TradeBoardSnapshot` and `HarvestedNodeLedgerSnapshot` now ride on GameData (with `PopulationSnapshot`, about 13 KB together); `TravellingCaravanSnapshot` stays on the Player. Neither entity has room for another 4 KB mirror: a new one needs a slimmer layout or a new save role. GameData since carries `RaidAndRivalSnapshot` too (524 B, CampLoop CL8; its fixture asserts it stays under 2 KB), and `WeatherSnapshot` (16 B, Weather Phase 1), so budget from about 13.8 KB. Saves from before 2026-12-14 are read through `LegacyPlayerHostedSnapshots`.

### `UnitPoolReturnSystem` takes any `PoolOwner` unit over 200 m from the player
It adds `Disabled` and the body is handed to the next spawner. A unit that must live far from the player (an NPC caravan's crew) must not carry `PoolOwner`; it is then destroyed on death instead of pooled. Found 2026-12-10 when caravan passengers were left behind asleep.

### A unit's `Health` set to 0 by hand does not kill it
Death comes from the damage event path. A test or script that wants a unit dead enables `Dead`.

### A closed subscene's baker cannot see the main scene
`TerrainRoadGraphAuthoring` sits in the subscene and the `TerrainRoad` splines in the main scene, so its bake found no roads. It now stores `capturedRoadPolylines` (filled by `CaptureRoadsFromLoadedScenes`, which the caravan setup command calls); re-run the command after moving a road.

### Extra components on a citizen root count against `UnitEntityLayoutRatchet`
The limit is 3,200 bytes and plain citizens already reach it at runtime. A seated caravan driver is scaled through `LocalTransform.Scale` (set by `CaravanDriveSystem`, reset by `CaravanCrewSystem`) instead of `StrategicSizeTag` + `PostTransformMatrix`, which cost 80 bytes.

### A unit pinned while abstract never moves again (2026-12-10)
`AbstractTransitionSystem` skips `PinnedActive` units. A caravan crew body spawned on an unloaded tile went abstract (`Movement`, `Gravity`, brain off, `AbstractSimulation` on), was then seated and pinned, and after stepping out stood still for good with its brain on and a target chosen. Anything that pins a unit must first clear `AbstractSimulation` and re-enable `Movement` and `Gravity` (`CaravanCrewSystem.WakeFromTheAbstractTier`). Symptom: `StateMachine.action` is an attack, `Movement` is disabled.

### A prefab instantiated in the step that first saves it lands at the origin (2026-12-10)
`TravellingCaravanWorldSetup` made a prefab variant with `SaveAsPrefabAsset` and instantiated it into the subscene in the same loop: that one instance ignored `SetPositionAndRotation` and baked at (0,0,0). Create the assets before opening the scene they go into.

### The player's E press goes to the nearest interactable, which is usually a person (2026-12-10)
`Target` is the nearest thing, so with a crew crowding the player E never reaches the wagon behind them. `CaravanTakeoverSystem` falls back to the nearest Abandoned wagon within 4.5 m when the target is not a wagon. In `execute_code` probes, setting `Target` by hand is overwritten before the next system reads it, and a `WorkstationMounted` player is snapped back to their caravan every frame.

### A global `AABB` from Rive shadows `Unity.Mathematics.AABB` (2026-12-11)
`Packages/app.rive.rive-unity/Runtime/Component.cs` declares `public struct AABB` in the global namespace. Game code is in the global namespace too, so in any assembly that references Rive a bare `AABB` is Rive's, `using Unity.Mathematics` or not (CS1061 on `.Min`). Write `Unity.Mathematics.AABB` in full.

### An asmdef edit makes the offline gate stale until the Editor compiles (2026-12-11)
Adding a reference to an `.asmdef` gives `GATE STALE` (exit 2) for that assembly. Refresh the Editor through Unity MCP, then gate again.

- `Graphics.RenderMesh` from `EditorApplication.update` piles up when no camera renders (Editor unfocused, screen off or locked): the queued draws are only released by a render. `GrassCarpetRenderer` grew the Editor to 109 GB this way and crashed it (2026-12-11; crash stack `MemoryPool::AllocNewBubble` under `GraphicsScripting::RenderMesh`, `ALLOC_DEFAULT` 96 GB, loaded object count flat). Any update-driven draw in edit mode must queue at most one batch per camera render (`editModeDrawsAwaitACameraRender`, cleared in `RenderPipelineManager.endCameraRendering`). Play mode and builds render every frame, so they are not exposed. Not yet reproduced live after the fix.

### Player Combat traps (2026-12-12)
- **Player damage is rewritten between `DamageResolutionSystem` and `DamageEventSystem`** (`PlayerDamageRulesSystem`: hearts, i-frames, parry). A damage producer that bypasses `DamageBus.resolved` skips all of it.
- **`BodyPartFlash` has exactly one writer, `WindUpPresentationSystem`.** A new flash goes into its priority chain, never a second writer.
- **`DamageSource` indexes the attack library blob** (append-only enum). An out-of-range source falls back silently instead of erroring.
- **Move-speed modifiers (bandage, scope, charge) multiply and divide back** and patch `PlayerRoll`/`PlayerLunge.restoreMoveSpeed` while those run. Never store an absolute speed.
- **`devloop gate` surfaces source-generator errors (`SGSG####`) since `856ecc48`.** Before that they showed as "no output assembly". Gate with `devloop.py gate game` (all assemblies); a single-assembly gate compiles against Unity's stale build.
- **One-frame player inputs are expired at the top of `PlayerInputManager`'s poll** (`ExpireLastFrameCombatPresses`). A consumer that runs only some frames can miss them.

### Editor-loaded subscene entities draw the source assets, so a domain reload re-reads every tile (2026-12-12)
In edit mode a loaded SubScene's `RenderMeshArray` resolves to the real `Mesh`/`Material` assets (here each tile's `_Data.asset` sub-assets, up to 41 MB of YAML). After a domain reload the unused-asset sweep unloads them (`Unloading 695 unused Assets / (130 MB)` on `_BigWorld`) and every tile re-reads its YAML. To keep them, hold references from a `HideAndDontSave` ScriptableObject (it survives the reload, and its serialized references count as uses). Do not set `DontUnloadUnusedAsset` on a persistent asset: the flag can be written into its file. Seen in `TerrainEditorGroundKeepAlive`.

### The profiler shows scene-open time as one `Integrate` block with nothing inside it (2026-12-12)
`Application.LoadLevelAsync Integrate` held 10 s of a `_BigWorld` open with no child markers, and every lifecycle hook timed on already-loaded objects came out cheap. The cause only showed up when the scene was bisected: save probe copies with groups of roots deleted, time `EditorSceneManager.OpenScene` on each, then put a stopwatch in the suspect `OnEnable`. The cause was `TerrainPlateau.OnEnable` building detailed outlines (see `Terrain.md`, Seamless Editor).

### Catmull-Rom smoothing overshoots a polygon's own bounds by metres (2026-12-12)
`SmoothControlPolygonWithCatmullRom` (centripetal) pushes a 40×30 m rectangle 4.6 m past its corners. A bound taken from the raw control points is therefore too small. Bound from the smoothed polygon instead (`TerrainOutlineDetail.BuildSmoothedControlPolygon`).

### With scene reload off, `ExecuteAlways` scripts do not re-`Awake` on Play enter (2026-12-12)
`m_EnterPlayModeOptions: 3` keeps the edit-mode scene objects alive into Play. State built in `Awake`/`OnEnable` in edit mode carries into Play, and Play-only setup that relied on a fresh scene load does not run again. The Play exit still reloads `Temp/__Backupscenes/0.backup`. If a hybrid MonoBehaviour misbehaves only in Play, check this first.

### `[RequireMatchingQueriesForUpdate]` is ignored once a system calls `RequireForUpdate`, and blind to `EntityManager` queries (2026-12-14)
`SystemState.ShouldRunSystem` (entities package, `SystemState.cs` ~665) checks `RequireForUpdate` gates first and returns before it reads the attribute, so on such a system the attribute does nothing. The attribute counts only queries registered on the system (`SystemAPI.Query`, `IJobEntity`, `SystemAPI` singleton calls, `state.GetEntityQuery`). A query built with `EntityManager.CreateEntityQuery` is not registered, so a system whose only queries are built that way **never runs** with the attribute, and neither does a system with no queries at all (for example one that polls a static). A disabled enableable component still counts as a match, so the attribute skips a system only when no entity carries the component at all. Phase 6 (2026-12-14) found 214 of 268 game systems already gated by `RequireForUpdate`; only 37 could take the attribute.

### `Debug.LogError` for an expected state halts the owner's play (2026-12-15)
The Editor's Error Pause stops Play on the first `Debug.LogError`. A state the game can be in on purpose or while it is still loading (a subscene still streaming, a scene without dialogue, an empty ledger) gets `Debug.LogWarning` or nothing. `NarrativeEventManager` and `DialogueUIManager` logged their 5 s "still no ... entity" timeouts as errors, and the timer starts at the first `Update`, before a subscene that is (re)importing has streamed in; both are warnings since OWS1b. Keep `LogError` for a broken invariant that needs a code or scene fix.

### A UXML root that is visible by default never hides if the presenter only restyles on change (2026-12-15)
`WorkstationMenuUI` set `display` only when `shouldShow != wasVisible`, with `wasVisible = false` at start, while `WorkstationMenu.uxml` had no `display: none`. On foot the menu showed until the first mount and dismount. Apply the initial state in `OnEnable` (or author the root hidden).

### The offline gate fails one assembly against a sibling's new type; gate `game` instead (2026-12-15)
`devloop gate StitchPunk.Authoring` compiles against Unity's Library copy of `StitchPunk.Components`, so a type added to Components in the same change reads as CS0246. `devloop gate game` compiles the game assemblies in dependency order and chains the fresh ref.dlls. In a worktree, junction the stage's `Library` and backdate the checkout's asmdef mtimes (`touch -d`) or every assembly reads GATE STALE; remove the junction with `cmd /c rmdir` before reporting.
Error Pause is on in the owner's Editor, so any `Debug.LogError` pauses Play. Use it only for a real bug; a state the game can reach in normal play (no target, locked squad, missing optional scene object) gets a `CommandFeedback` toast, a `LogWarning`, or nothing. Same family as the singleton trap above: never call `GetSingleton`/`TryGetSingletonEntity`/`HasSingleton` on a query that holds an enableable component (`*Singleton*` query APIs throw on enableable components).

### The offline gate in a source-only worktree: junction the stage's `Library`, age the asmdefs, gate `game` (2026-12-15)
`devloop gate` prints GATE UNAVAILABLE in a worktree with no `Library`. `mklink /J <worktree>\Library <stage>\Library` fixes that, but every checked-out `.asmdef` is newer than the harvested rsp, so it then says GATE STALE: `touch -d 2020-01-01` the worktree's asmdefs (content unchanged, git ignores mtime). A single-assembly gate compiles against the stage's prebuilt upstream DLLs, so a new field in Components reads as missing in Systems; run `gate game`, which chains fresh ref DLLs in dependency order. Remove the junction with `cmd /c rmdir`, never a recursive delete.

### `worktree.py claim` refuses when the director already named the branch `spec/<id>` (2026-12-15)
`claim` renames the current branch to `spec/<id>` and refuses if that branch exists, even when it is the branch you
are on (the director created the worktree with its final name). Move to a temporary name first —
`git branch -m spec/<id>-preclaim` — then claim; claim renames it back and binds the lead. Git Bash also mangles
`mklink /J` (the `/J` becomes a path): create the `Library` junction from PowerShell.
### A main-thread lookup write in SpawnInit threw every spawn: raised zombies kept `UtilityBrain` (2026-12-15)
`PlayerMinionSpawnInitSystem` wrote `Undead`/`Minion`/`PlayerUnitBrain`/`UtilityBrain` through `ComponentLookup`s with no `state.CompleteDependency()`. `PopulationSpawnResetSystem` runs just before it and *schedules* `PopulationSpawnResetJob`, which writes `UtilityBrain`, so the `UtilityBrain` lookup threw `InvalidOperationException ... must call JobHandle.Complete() on the job PopulationSpawnResetJob` on every spawn. The throw came after `PlayerUnitBrain` went on and before `UtilityBrain` went off and the ECB removing `SpawnAsPlayerMinion` played back; `SpawnInitCleanupSystem` then switched `NewlySpawned` off as normal. Symptom: raised units with `UtilityBrain` on and `SpawnAsPlayerMinion` still attached, so every `[WithDisabled(UtilityBrain)]` order job (gather, Follow/Hold) skipped them, while running the system by hand between frames (no jobs in flight) worked. A fixture that calls the systems one by one cannot see it; run the real `SpawnInitSystemGroup` (`SpawnBrainBitsTests`). The error is in `%LOCALAPPDATA%\Unity\Editor\Editor.log`, not the stale project `Logs/Editor.log`. Rule: any SpawnInit system that writes through a lookup on the main thread calls `state.CompleteDependency()` first.
### `StitchPunk.UI` has no UGUI reference: tint a UGUI `Image` through its `CanvasRenderer` (2026-12-15)
`UnitSelectionCursorUI` cannot name `UnityEngine.UI.Image` (the asmdef does not reference `UnityEngine.UI`), so the squad tint goes through `CanvasRenderer.SetColor`, which multiplies the Graphic's own colour. It only reads as the squad colour on a white sprite: the cursor sprite is `Textures/UI/MusicNotes/CursorNoteTintable.png` (white note, dark baked outline for light ground), not the light-blue `FollowNote1`. Swap it back and yellow multiplies into olive.

- **A `[MaterialProperty("_Name")]` the material's shader does not declare is dropped silently** (2026-12-15). The selection ring's
  `SelectionColor` pointed at `_SelectionColor` while its `Selected` material is URP/Lit, so every ring colour ever written (by order
  type, then by squad) drew as the material's blue. URP/Lit's per-instance colour is `_BaseColor`. Check the live material
  (`RenderMeshArray.GetMaterial(MaterialMeshInfo)` then `HasProperty`) before trusting a colour that is "set" in the component.

## Adding a field to an `IPersist` struct throws away what old saves held in it (2026-12-16)

`SaveSerialization.ApplyEntity` skips a component whose saved size differs, with only a warning. One new `int` on `PlayerResourcesSnapshot` would have emptied every stock in every existing save.
Mark the struct `IPersistMayGrow` and add fields **at the end only**: the saved part loads and the new fields start at zero.

## A hit queued from outside a frame never lands (2026-12-16)
`DamageBusSystem` empties both damage queues at the start of every frame, so a `DamageEvent` enqueued by `execute_code` or an editor callback is thrown away without an error. Enqueue it, then update `DamageResolutionSystem`, `PlayerDamageRulesSystem`, `VehicleDamageSystem` and `DamageEventSystem` by hand in the same call. Setting `Health` to 0 does not kill either: only `DamageEventSystem` enables `Dead`.

## A load breaks every link between bodies and scene objects (2026-12-16)
`MomentSnapshot.Commit` destroys each `MomentPersist` body and brings in a saved copy. Links from the copy to a wagon or a camp come back as `Entity.Null`, and a wagon's or camp's links to its people point at destroyed bodies. Found as a trader dead for good and a bandit camp unlocking its loot after a load. Anything that keeps such a link needs a step that mends it.
Two traps while mending. **A destroyed body still `Exists` for a frame** with only its cleanup components: ask `HasComponent<LocalTransform>` instead. **`SystemAPI.Query<RefRO<T>>` skips a disabled `T`**: `CaravanCrewMember` is normally off, so add `WithPresent<T>()`.

## A person far away does not decide anything (2026-12-16)
Outside the Full and Puppet rings `UtilityBrain` is off, so nobody there starts their shift. Raise a `TierPromotionRequest` (held 10 s) for someone who must act, and set their pending action if it matters which: woken and left to choose, they preferred a stroll nearby to a post across town.

## A unit that loses its target claim every frame stands frozen (2026-12-16)
`TargetReservationSystem` resets a loser to Idle and makes it think again at once. With only one target it will accept (a post holder's own post) it loses again next frame, forever, with nothing in the console. The sign is `StateMachine` Idle with a full `UtilityActions` buffer and `ThinkRate.timeUntilNextThink` at exactly 0. Posts with a `HeroPost` are therefore kept out of `scheduleSpotCells`. Home doors can still do it at night.

## A tag marked `IPersist` made every save fail in the Editor (2026-12-16)

`Minion` has no fields, and reading the value of a zero-sized component throws when the collection checks are on: in the Editor, not in a release build. So `PersistentSaveSystem` threw, and nothing was written, whenever the player owned a living zombie. `SaveSerialization` now saves only the enabled bit of a tag.

## Changes queued in the frame of a load play back on destroyed bodies (2026-12-16)

The moment commit runs in `SaveSystemGroup`, before `EndSimulationEntityCommandBufferSystem`. A destroyed body lives on as a shell while it has cleanup components (`Child` is one), so a queued `SetComponentEnabled` on it throws *"has not been added to the entity"* and every later change in that buffer is lost. It was rare: one load in a dozen. `MomentSnapshotCommitSystem` now plays the buffers back first.

## No `GameMenuManager` in a scene: Escape froze the game (2026-12-16)

Escape over an open panel handed time back to a pause menu that was not there (Market Street). `PlayerInputManager.OpenMenu` now does nothing without one.

## A rebaked mesh drew without its last triangles (2026-12-16)

`EditorUtility.CopySerialized` onto a mesh asset changes `vertexCount` but leaves the old graphics buffers, and neither `UploadMeshData` nor reimporting updates them. A shape set that outgrew its old budget lost the cards added last (the stalls had no sign) until the Editor restarted. `ShapeSetBakeBuilder` now sets `mesh.vertices` to itself after the copy, which rebuilds the buffers. Compare `mesh.GetVertexBuffer(0).count` with `vertexCount` to spot it.

### A lookup stored on a system does not wait for the job that writes it
`BufferLookup`/`ComponentLookup` used on the **main thread** does not finish the jobs writing that type (`SystemAPI.Query` and `SystemAPI.GetComponent`
do). With no writer job before it in the frame it works; the day one is added it throws every frame in Play while single-system tests pass
(`WorkstationFurnaceSystem` against `PowerGridJob`, 2026-12-16). Call `state.EntityManager.CompleteDependencyBeforeRW<T>()` before using it.

### A river only counts in the main scene
`RiverCoursePublisher` finds `TerrainRiver` GameObjects. Put one in a subscene and it is baked away: no water wheel can be placed and nothing says why.

## A load left the player without a caravan (2026-12-16)

The player is `MomentPersist`, so a quickload gives them a new body. The caravan is not, and `Workstation.ownerPlayer` went on pointing at the old one: `CaravanLinkSystem` skips a caravan that has an owner, so it could not be boarded and the loaded stock sat on the player while the caravan kept its own. `CampRestoreSystem` now clears the owner and the caravan's ledger, and `CaravanLinkSystem` links them again next frame.
The same trap waits for anything outside the moment set that points at the player or a zombie. **A snapshot that needs an owned caravan must stay pending until `CaravanLinkSystem` has run**: behind the title screen it has not (the lightning rod was lost that way).

## F5 and F9 worked in the first Play only (2026-12-16)

Scene reload is off, so a scene `MonoBehaviour` and its private fields outlive Play. An `InputAction` kept in such a field is enabled the next time but has no controls (`action.controls.Count == 0`), and nothing is logged. Make code-built actions in `OnEnable` and dispose of them in `OnDisable`, as `QuicksaveInput` does. The same goes for a cached `EntityQuery` or a "created" flag: it belongs to a world that is gone.
