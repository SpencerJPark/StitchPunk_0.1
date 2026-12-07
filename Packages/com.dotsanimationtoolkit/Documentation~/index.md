# DOTS Animation Toolkit — Documentation

A DOTS-native animation toolkit for Unity Entities projects: 2.5D cutout
transform-track animation, flipbook sprite animation, and vertex/bone
animation textures (VAT) for crowd-scale instancing. Clips are authored as
ScriptableObjects, baked into blob-asset registries, and sampled by
Burst-compiled systems. Root C# namespace: `DotsAnimationToolkit`
(`.Authoring` and `.Editor` sub-namespaces).

New here? Start with [`getting-started.md`](getting-started.md) for an
end-to-end first-run walkthrough. This page is the map.

## Concept model

```
RigAsset ──defines──> Targets (stable-id'd named slots)
   ▲                        ▲
   │ scoped to              │ tracks bind to targets by TargetId
ClipAsset ──contains──> TransformTracks / SpriteTracks / EventMarkers / (optional) VatSource
   ▲
   │ registered in
ClipSetAsset ──references──> RigAsset + N ClipAssets + (optional) VatTextureSetAsset
   ▲                                                        ▲
   │ named by                                               │ produced by the VAT bake window from
ActorProfileAsset ──defines──> Layers (ordered) + named, per-direction Animations
   ▲
   │ named by
ActorAuthoring (prefab root) ── children ──> RigTargetAuthoring parts (quads / VAT meshes / flipbook quads)
```

- **`RigAsset`** — the skeleton of *slots*, not bones: named, stable-id'd
  **targets** (the parts an actor can animate). Also carries the left/right
  mirror-pair table the Mirror Clip utility uses.
- **`ClipAsset`** — one authored animation against a specific rig: duration,
  loop mode, blend-in/out defaults, transform tracks, sprite tracks, event
  markers, and (optionally) a source `AnimationClip` to bake into VAT.
- **`ClipSetAsset`** — the registry: one rig, the clips authored against it,
  and (if any clip has a VAT source) the baked `VatTextureSetAsset`. This is
  what a profile references and what the bake turns into one
  `BlobAssetReference<ClipRegistryBlob>`.
- **`ActorProfileAsset`** — what an actor *has*: the rig and clip sets its
  registry is built from, how many directions it turns through, and ordered
  **layers** (compositing priority — index *is* meaning, so reordering layers
  is a content edit, not a rename) of named, playable animations. See
  [`actor-profiles.md`](actor-profiles.md).
- **`ActorAuthoring`** (on a prefab root) — bakes to the runtime actor entity:
  the shared registry and profile blobs, one `PlaybackLayer` per profile
  layer, the command and event buffers, and the actor-space rest bounds.
- **`RigTargetAuthoring`** (on each animatable child) — binds that child to
  one of the rig's targets by stable id and bakes its rest pose and technique
  components.

Identity throughout is a **stable, random, folded-GUID id** — never a name, a
list position, or an enum ordinal — so renaming, reordering, or moving an
asset never breaks a reference. See the rig/clip/set source files under
the package's `Authoring` folder for the exact fields.

## Choosing a technique

An actor is built from **parts**, and each part picks its own technique — a
VAT torso and a flipbook face can coexist on one actor. The two runtime
techniques:

| | Transform tracks | VAT (vertex animation texture) |
|---|---|---|
| What's authored | Keyed 3D position/rotation/scale per target, in the Clip Editor | A source `AnimationClip` on a skinned mesh, baked offline into a texture |
| What plays it | `TransformSampleSystem` / `TransformApplySystem` | `VatMaterialSystem` + a VAT-aware shader (`ToolkitVat.hlsl`) |
| Best for | Anything keyed part-by-part — 2.5D paper-doll characters, and 3D props and vehicles alike, since position, rotation and scale are all three-axis; cheap, precise, blends properly | Organic or skinned motion at crowd scale — hundreds to thousands of instances in one draw |
| Cost shape | Per-part transform writes, scales with part count | One texture read per bone/vertex influence in the vertex shader; instance count is nearly free once baked |
| Blend quality | Proper keyframe interpolation and crossfade | Linear frame-to-frame lerp — correct within one clip, can look "rubbery" across very different poses in a long crossfade |

Flipbook sprite frames (`Texture2DArray` slice or atlas rect) are a third,
lighter option for parts that are just swapping a 2D image — a face, an icon,
a simple creature — and compose with either technique on other parts of the
same actor. Billboarding is an orthogonal render modifier rather than a
technique of its own — it can sit on top of any of the above — and it is a
property of the rig hierarchy: any node can be a billboard root, and everything
beneath it inherits that root unless it declares one of its own. See
[`billboarding.md`](billboarding.md).

## Windows and inspectors

| Window / inspector | Menu | What it's for |
|---|---|---|
| Clip Editor | Window ▸ DOTS Animation Toolkit ▸ Clip Editor | Timeline authoring for a `ClipSetAsset`'s clips. A dock of three zones — clips and rig hierarchy on the left, viewport in the middle, inspector on the right — over a timeline. Every boundary drags, and each position is remembered. The viewport renders from the moment the window opens, with or without a selection, and objects and bones can be clicked in it directly. Clip sets are created from the toolbar; clips are created, renamed and deleted from the Clips pane. Transform values are live for the current selection and update as you scrub; W/E/R gizmos and the numeric fields write through one path; keys are box-selectable on per-channel rows with editable easing, including Bézier tangent handles. |
| VAT Bake | Window ▸ DOTS Animation Toolkit ▸ VAT Bake, or the **VAT Bake** toggle in the Clip Editor's toolbar | Wizard over the VAT texture baker: pick a source prefab and a clip set, choose bone or vertex flavour, bake to a `VatTextureSetAsset`. The same panel either way — the toggle covers the Clip Editor with it and uncovers it again, so authoring a clip and baking it is one window. |
| `RigAsset` inspector | Select a `RigAsset` | Target list, mirror-pair table. |
| `ClipSetAsset` inspector | Select a `ClipSetAsset` | Clip roster with a per-clip validation status column. |
| `VatTextureSetAsset` inspector | Select a generated `VatTextureSetAsset` | Read-only bake stats (format, memory, per-clip frame ranges). |
| Actor Editor | Clip Editor's **Actor Editor** tab, or double-click an `ActorProfileAsset` | Layer/animation editor, composited multi-layer preview, direction slider, ragdoll mix, validation badge (P1-P7). See [`actor-profiles.md`](actor-profiles.md). |
| `ActorAuthoring` inspector | Select a GameObject with `ActorAuthoring` | Profile field and presentation settings. |
| Cutouts | Clip Editor's **Cutouts** tab, right after Flipbooks | Draws a tight mesh around a flipbook's art, so a part's quad stops shading empty pixels. See [`cutouts.md`](cutouts.md). |

The clip inspector and clip-set inspector share the same `ClipValidation` rule
set the bake enforces, so a problem you see in the editor is the same one that
would fail the bake.

**The window's look.** Every tab of the Clip Editor window is built from the
same chrome: a bar across the top names the tab's subject — a clip set, a
rig, a clip, a cutscene — and its columns share the same padding and a
titled header each, with one accent-filled primary action per tab, dim
hints, and a status line at the foot of a column. These pieces are shared
elements in the package's Editor code rather than being copied per tab.
Colours, fonts and borders live only in the window's stylesheet as
`toolkit-*` classes, and a conformance test in the package's EditMode suite
fails when an editor source sets one inline instead — a colour that
genuinely comes from data is marked as such on its line.

## Runtime API surface

- **`PlaybackApi`** (Runtime/Api) — one class, both directions. The write
  side (`Play`, `Queue`, `Stop`, `SetSpeed`, `SetTime`) always pairs an
  `AnimationCommand` buffer append with enabling `AnimationCommandPending` —
  that pairing is why you call this instead of writing buffer elements by
  hand. The read side (`IsPlaying`, `NormalizedTime`, `HasFinishedThisFrame`)
  queries a layer's current clip, normalized time, and finished state.
- **`AnimEventOutput` buffer / `AnimEventMask` component** — the two event
  channels: a one-frame pulse carrying a payload, and a sustained "window" bit
  you can test on any frame. `AnimEventMaskKeys.IsOpen(mask, key)` is the
  window query. See [`animation-events.md`](animation-events.md).
- **`ToolkitWorldApi.SetEnabled(world, enabled)`** — the supported way to
  turn the whole toolkit on or off in a world (stops every system, timers
  included). To hide actors while keeping timers running, disable the
  `AnimVisible` enableable on them instead — that's a different question (the
  visibility boundary, not the world switch).
- **`ClipId` / `TargetId`** (Runtime/Identity) — the 64-bit and 32-bit stable
  id types commands and tracks are keyed by.

## Editor tooling not covered above

- **Mirror Clip** (Editor/ClipUtilities) — reflects an authored clip against
  the rig's mirror-pair table, for building a matching opposite-facing clip
  without re-authoring keys by hand.
- **`FacingResolver`** (Runtime/Sampling) — pure functions mapping a movement
  direction to "which clip, mirrored or not" across 2/4/8-direction facing
  sets.
- **Sockets** (Runtime/Identity, Blobs, Components, Systems;
  Authoring/Assets, Build, Baking) — named attachment points that resolve to a
  world transform each frame, following either a rig part directly or a baked
  bone of a VAT source.

The Mirror Clip utility, `FacingResolver`, sockets, and several custom
inspectors are the newest code in this package and have not yet been through
this project's compile-and-test gate — see the **README**'s "Not
battle-tested yet" section and the `CHANGELOG` before depending on them in a
shipping project.

## Further reading

- [`getting-started.md`](getting-started.md) — create a rig, author a clip,
  wire up an actor, play it. Start here.

Then the guide for the kind of character you are building:

- [`cutout-characters.md`](cutout-characters.md) — paper-doll parts driven by
  transform tracks and flipbook indices. No skeleton, no bake.
- [`rigged-characters.md`](rigged-characters.md) — imported skeletons baked to
  VAT, and when bone tracks are worth authoring here instead of in Blender.
- [`actor-profiles.md`](actor-profiles.md) — what an actor has: layers, named
  animations, per-animation direction, starting animations, the `ActorFacing`
  contract, `PlayAnimation`/`StopAnimation`, and ragdoll triggers.

And the two references both of them lean on:

- [`clip-editor.md`](clip-editor.md) — the authoring window itself: selection,
  keying, the dopesheet, sockets, and the route into Unity's prefab mode.
- [`texture-packer.md`](texture-packer.md) — packing greyscale images into
  the channels of one texture, the sidebar's Images and Recipes modes, and
  baking in place.
- [`events-tab.md`](events-tab.md) — the Events tab: the event registry as a
  catalog with its 64-key budget, each key's fields and payload, and a Used by
  column that opens the clips, cutscenes and profiles using the event.
- [`health-tab.md`](health-tab.md) — the Health tab: the project-wide rules
  H01–H12, the findings list and detail panel, each finding's fixes and
  confirmed deletes, and the "Health (n)" error count on the tab.
- [`flipbooks.md`](flipbooks.md) — the Flipbooks tab: stacking
  same-size frames into one `Texture2DArray`, the contact sheet, and picking a
  sprite key's frame by name.
- [`cutouts.md`](cutouts.md) — the Cutouts tab: why a tighter mesh than the
  quad saves fragment work, fitting and hand-editing the shape, origin, facing
  and normals, and saving the mesh asset.
- [`materials-tab.md`](materials-tab.md) — the Materials tab: every material on
  a rig's prefab against the shader contract per target kind, instancing, the
  flipbook check, and Create for a target.
- [`retarget-tab.md`](retarget-tab.md) — the Retarget tab: a clip's tracks on a
  rig as Bound, Skipped or Dangling rows, per-track tag remap, and roster
  coverage across every rig.
- [`capture-tab.md`](capture-tab.md) — the Capture tab: PNG sequences and GIFs
  of a clip, profile animation or cutscene from the orbit preview camera.
- [`stats-tab.md`](stats-tab.md) — the Stats tab: in Play mode, actor and
  layer counts, a LOD histogram, events per frame, VAT texture memory and
  per-group timings, with a Markdown snapshot for bug reports.
- [`animation-events.md`](animation-events.md) — authoring event markers, the
  pulse-vs-window split, naming keys with a registry, and reading both channels
  from a Burst job.
- [`sharing-clips.md`](sharing-clips.md) — target tags: binding a track to a
  project-wide role instead of one rig's part, so a clip authored once plays on
  every rig that tags a part the same way.
- [`billboarding.md`](billboarding.md) — billboard roots and inheritance, the
  six modes, snapping and clamping, what an animated rotation means on a
  billboarded node, and reading the resolved frame at runtime.
- [`merged-groups.md`](merged-groups.md) — merge groups: pieces that share a material become one mesh driven
  by a bone texture, merged ragdolls, recorded deaths, `LoopMode.Hold`.
- [`ragdoll.md`](ragdoll.md) — the Ragdoll tab (bodies, box handles, limits and
  the drop test in one screen), box-collider bodies on the rig hierarchy, why
  the default mode falls *inside the billboard plane* rather than in world
  space, hierarchy-implied joints and limits, self-collision, previewing a
  drop in the Clip Editor, and the one component a game enables to start one.
- [`cutscenes.md`](cutscenes.md) — multi-actor timelines: clip blocks and
  keyframes on one lane per actor, a camera lane, hold points, non-destructive
  Scene-view preview and keying, baking to a `CutsceneBlob`, and the
  `CutsceneApi` that plays one at runtime.
- [`cutscene-api.md`](cutscene-api.md) — member-by-member reference for the
  cutscene runtime and authoring surface: every component, blob struct,
  sampling function, system, and authoring type, plus the host integration
  checklist and the confirmed frame-order diagram.
- [`shader-contract.md`](shader-contract.md) — the full CPU↔GPU per-instance
  property contract, one section per HLSL include, and a troubleshooting
  table for the most common integration mistakes.
- The package `README.md` — feature status, requirements, installation.
- `CHANGELOG.md` — what shipped, phase by phase.

## Running the tests

Open **Window ▸ General ▸ Test Runner**. The **EditMode** tab covers packaging
conformance, sampling/event math, validation, bake determinism, and
shader-source conformance. The **PlayMode** tab covers entity baking and
system/world integration — it is Editor-only by design, because Unity's
baking pipeline (which these fixtures drive directly) has no player-side
equivalent; "Run all tests (Player)" cannot execute it.

Expect the Console to carry toolkit errors and warnings after a PlayMode run:
several acceptance tests deliberately provoke a diagnostic (an unknown target
id, a clip set that fails validation) and assert on its content. Every other
test is held to zero unexpected errors.
