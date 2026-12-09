---
title: A116 Slot Frame Tracks (a clip animates one picture inside a merged part)
status: Wave 1 building 2026-12-09
created: 2026-12-09
area: Animation Toolkit runtime + bake, Unit Part Sheets
parent: ../Plans/UnitPartSheets_System.md (Phase 4, UPS-D3, UPS-D10)
prefix: SF
---

# A116 Slot Frame Tracks

## 1. What this is, in plain terms

Today every animated picture is its own entity. The eyes are an entity, the mouth is an entity, and a clip
track writes one number (which picture to show) onto that entity.

The head is now one entity that draws many pictures (head shape, hair, ears, nose, eyes, mouth). Each
picture is a **slot** of the head. This spec lets a clip track write its number into **a slot of another
part** instead of onto an entity of its own. The eyes and mouth entities can then be deleted and blink still
works.

Three writers, three columns, never the same column:

| Who writes | What | When |
|---|---|---|
| Design | which look a slot has (which hair, which eye colour) | when the character is designed, or on a game state change |
| **A clip (this spec)** | which state a slot shows (eye open or shut, mouth shape) | while a clip plays |
| Facing | which drawing of that state to show, and where the quad sits | when the character turns |

The shader combines them per slot: `picture = look block + state + drawing`.

## 2. Owner decisions that bind this spec (do not re-ask)

- UPS-D3: eyes and mouth are slots inside the head. A clip changes their picture. A clip cannot move or
  rotate them on their own.
- UPS-D10: a unit draws as two entities, head and body.
- Owner, 2026-12-09: "make sure this is human readable and feels natural to work with." A slot is always
  shown by name and picture, never by a bare number, anywhere the owner sees it.

## 3. Design

### 3.1 What the toolkit knows

Only this: **a part can have up to 16 numbered frame slots, and a rig target can be routed to one or more of
them.** The toolkit knows nothing about sheets, looks or heads.

A routed rig target is still an ordinary rig target. Its clips, its sprite track and its keys are authored in
the Clip Editor exactly as before. Only where the sampled number lands changes.

### 3.2 Names (exact)

Runtime, `Packages/com.dotsanimationtoolkit/Runtime/Components/`:

- `RigSlotRef : IBufferElementData` on the actor root, `[InternalBufferCapacity(0)]`:
  `Entity ownerPart; int targetIndex; byte slotIndex; int restFrame;`
- `SlotFramesAProperty`, `SlotFramesBProperty`, `SlotFramesCProperty`, `SlotFramesDProperty`
  (`MaterialPropertyComponents.cs`), each `float4 Value`, bound with `[MaterialProperty("_SlotFramesA")]`
  to `"_SlotFramesD"`. Slot `n` lives in group `n / 4`, lane `n % 4`. A part carries only the groups it uses.

Authoring, `Packages/com.dotsanimationtoolkit/Authoring/Baking/`:

- `RigSlotTracksAuthoring : MonoBehaviour` on the owner part's GameObject (the same object that has
  `RigTargetAuthoring`). One field: `List<RigSlotTrackEntry> slotTracks`.
- `RigSlotTrackEntry` (serializable): `uint targetStableId; int slotIndex; int restFrame; string slotLabel;`
  `slotLabel` is for people only (the assembly part name, for example "Eye"); the bake never reads it.
- `RigSlotBakeLink : IBufferElementData` (bake only, internal, on the owner part entity):
  `Entity actorRoot; uint targetId; byte slotIndex; int restFrame; FixedString128Bytes authoringPath;`
- `RigSlotTracksBaker` writes the bake links and the `SlotFrames*Property` components for the groups in use,
  each lane seeded with its slot's `restFrame`.
- `RigBindingBakingSystem` gains a second pass that clears and rebuilds each actor's `RigSlotRef` buffer from
  the bake links, the same way it rebuilds `RigPartRef`.

### 3.3 Rules

- One target may feed several slots (the two eyes share the "Eyes" target). One slot takes at most one
  target; a second claim is a bake error that names both objects.
- A target that is routed to a slot must not also have its own part object on the same actor. If both exist
  the bake reports it and the slot route wins nothing: the part keeps the target, the slot stays at rest.
- The sampled number is the composed sprite track value across playback layers, the same composition a part
  gets today (`ClipSampler.CompositeLayers`). So blink on an upper layer keeps working: the "merged parts
  draw the Base layer only" limit is about bone textures, not about this.
- Slots are sampled in the same job, on the same tick, under the same visibility and level-of-detail rules as
  the actor's parts. A slot can never be a tick ahead of or behind the head it sits on.
- A slot target ignores position, rotation and scale keys (UPS-D3). The Clip Editor says so on the track.
- No facing term is applied by the toolkit. Which drawing a view shows is the shader's layout table.

### 3.4 Game side (Stitch Punk)

- `PartSheet.shader` already reads `_SlotFramesA..D` and treats the number as the slot's **state**. No shader
  change.
- The Assemblies tab already lists Eye, Eye 2 and Mouth as parts of `MaleHead_SheetAssembly`. Each part gets
  one new choice: **Animated by** (none, or a rig target picked by name). Build writes
  `RigSlotTracksAuthoring` onto the head object from those choices, so the owner never types a slot number.
- `MaleCitizen.prefab`: the `Eyes` and `Mouth` child objects and their materials are removed; `BaseHead`
  gains the routes Eyes → Eye, Eyes → Eye 2, Mouth → Mouth.
- Clip keys change meaning from "slice of the eye sheet" to "state of the slot". Existing Eyes keys are
  converted once: `state = (slice / drawingsPerVariant) % statesPerVariant`. Mouth keys are unchanged (one
  drawing, no looks).

## 4. Waves

Each wave: compile gate, touched fixtures only, layout dump, motion sheets. UI waves are judged by capture.

| Wave | Work | Files | Gate |
|---|---|---|---|
| 1 | **Runtime and bake** [parallel-safe pairs marked] | see 4.1 | PlayMode fixture: a routed target's keyed frame reaches the owner's property; revert the sampling loop and watch it fail |
| 2 | **Citizen** | head set rebuilt with eye and mouth slots; routes on `BaseHead`; Eyes and Mouth objects removed; Eyes keys converted | Blink motion sheet shows the blink; layout dump reads 12 entities; other sheets unchanged |
| 3 | **Assemblies tab: Animated by** | toolkit Assemblies panel + `PartSheetAssemblyHost` | captures before and after at 873 x 475; guide rules R01–R22 |
| 4 | **Clip Editor: states as pictures** | a routed target's track shows state thumbnails; the track is labelled with the part and slot it drives | captures; the owner keys a blink without typing a number |
| 5 | **Preview** | the editor preview character shows slot frames while scrubbing | capture of a scrubbed blink |

### 4.1 Wave 1 tasks

- **1A** [parallel-safe] `MaterialPropertyComponents.cs` (four property components) and
  `ActorStateComponents.cs` (`RigSlotRef`).
- **1B** [after 1A] `TransformSampleSystem.cs`: after the part loop, a slot loop. For each `RigSlotRef`:
  compose with a rest pose whose `restSliceIndex` is `restFrame`, take `sliceIndex`, write it to lane
  `slotIndex % 4` of group `slotIndex / 4` on `ownerPart`. `RigSlotRef` is read through a `BufferLookup` so
  actors without slots stay in the query.
- **1C** [parallel-safe with 1B] `RigSlotTracksAuthoring.cs`, `RigSlotBakeLink.cs`, `RigSlotTracksBaker.cs`,
  and the second pass in `RigBindingBakingSystem.cs`.
- **1D** [after 1B] PlayMode fixture `SlotFrameTrackTests` in the toolkit's PlayMode assembly: manual
  `World`, one actor with one clip that keys a sprite track, one `RigSlotRef` for slot 5; after
  `TransformSampleSystem` updates, `SlotFramesBProperty.Value.y` equals the keyed frame; a second test for
  the rest frame when no clip plays.

## 5. Open questions

- **SF-Q1** Eye looks above the regular blocks (dripping eyes, dead crosses, hearts: UPS-Q7) do not follow
  `look block + state`. Until the owner rules, clips can reach only the regular states.
- **SF-Q2** Should a slot route be able to name a state by word ("Shut") in the clip file, so re-ordering a
  sheet does not break clips? Proposed for Wave 4: the Clip Editor shows names and pictures, the file keeps
  the number.

## 6. Build log

### 2026-12-09: Waves 1 and 2 built (toolkit 0.75.0)

- **Wave 1.** Runtime, bake and the PlayMode fixture `SlotFrameTrackTests` (3 tests). Shown to fail with the sampling call removed (slot stayed at -1), then restored.
- **Wave 2.** MaleCitizen: 14 entities to 12 (`Logs/UnitEntityLayout.md`). The Eyes and Mouth objects are gone from the prefab; the head set has 10 slots (Eye 7, Eye 2 8, Mouth 9). Blink keys converted 11, 9, 7, 1 to states 5, 4, 3, 0; DeathFace 1 to 0.
- **How routes get written (differs from the first draft).** Nobody types a slot number. An assembly part carries "Animated by" (a rig target name) and a rest state; `PartSheetSlotRouteSync` runs at the end of Build, finds every prefab object drawing that material and rewrites its `RigSlotTracksAuthoring`. Wave 3 only has to put those two fields on the Assemblies tab.
- **Rest state is its own field.** The first pass reused the posing preview state and the mouth rested open (preview was 6).
- **Seen.** Motion sheets before and after (`Logs/UnitMotionCapture/slots_before_2026-12-09`, `slots_after2_2026-12-09`): body unchanged; eyes and mouth now sit where the assembly's views pose them, which differs slightly from the old objects. In play the eye slots read 5 during a blink. Nobody has watched a blink close up yet: owner look.
- **Open.** Waves 3 to 5 (Assemblies tab fields, Clip Editor state thumbnails, preview). Until Wave 3 the two fields are set in the asset inspector.

