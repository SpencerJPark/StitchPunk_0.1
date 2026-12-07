---
title: Unit Part Sheets (a repeatable recipe for a character drawn from sheet slices)
status: spec, not built
created: 2026-12-07
area: units, shaders, animation toolkit
parent: CitizenEntityLayout_System.md
---

# Unit Part Sheets

## 1. Context

Phase 4 of the Citizen Entity Layout plan put the male citizen's head on one entity and one draw
(`Assets/Shaders/Units/MergedHead.shader`, `MergedHeadBuilder`). It proved the idea but it is one fixed
head: slot list, textures and quad positions are written into the shader and the mesh, there is one view,
and every citizen has the same face.

The owner wants this to be a process that can be repeated for other characters, including non-humans:

- A character gets a random variant of each part (a slice of that part's sheet).
- Six views: forward, left side, back left, back, back right, right side.
- Per view the quads move, change order, flip or hide. The head needs a second ear.
- Some parts are live animated (eyes, mouth); the rest keep their chosen slice.
- Easy to animate, and easy to set up for the next character.

It does not have to be universal. It has to be the same steps each time.

## 2. Owner decisions (2026-12-07, settled, do not re-ask)

- **UPS-D1 Sheet layout (corrected by the owner the same day, after the sheets were read).** Parts do
  not all have four drawings. Each part has its own number of drawings per variant, and a view chooses which
  drawing to show and where to put it. The head has two drawings; the views are made by moving the head,
  neck and mask and choosing a drawing. See the table in section 4.0.
- **UPS-D2 Authoring.** One posed prefab per character part object, with a child group per drawn view. The
  owner moves quads in the Scene view; a builder button turns them into data. No new editor window.
- **UPS-D3 Eyes and mouth.** They become slots inside the head. Clips change their slice. They cannot be
  moved or rotated by a clip on their own.
- **UPS-D4 Scope.** Non-humans must fit from the start, so the slot list, the sheets and the number of
  drawn views are data, not code.

- **UPS-D5 Flexibility (owner, later the same day).** Characters differ in what parts they have: a female
  character has no mustache, a rabbit has fewer parts and fewer variants. A set lists only the slots that
  character has, each with its own variant count. Nothing assumes the human list.
- **UPS-D6 Same quads in every view.** A view never adds or removes a quad. Every view uses the same quads,
  moved, flipped or hidden. The head has two ears (`EarNear`, `EarFar`): both show from the front and the
  back, one is hidden from the sides.

- **UPS-D7 The workflow is the product (owner, 2026-12-07).** Drawing to character must be approachable and
  repeatable for the owner, through clear editor UI, working left to right across the Animation Toolkit
  tabs. This replaces the "no new editor window" half of UPS-D2: posing still happens by moving quads in a
  view, but inside the toolkit window, not by a bare prefab and a menu item. Section 7A is the design.

Calls made by the planner (architecture, recorded here):

- Game-side first (`Assets/_Scripts/`, `Assets/Shaders/Units/`). Only one small toolkit change (section 6).
- No new system group and no new request type. Variants and tints are written where design is already
  applied (`ChangeDesignRequest` path); the view is written by one system in `AnimationSystemGroup`.

## 3. Skills needed

`shader-edit` (before touching `Assets/Shaders/`), `dots-authoring-baker`, `dots-system-scaffold`,
`dots-test`. Read `Shaders.md`, `Systems_Animation.md`, `Components.md`, `Authoring.md` first.

## 4. Data model

### 4.0 What the sheets hold today (read 2026-12-07 from `Assets/Textures/Units/Arrays/`)

| Sheet | Slices | Drawings per variant | Variants | Notes |
|---|---|---|---|---|
| Head | 64 | 2 | 32 | second colour area is the mask (mouth and chin region) |
| Hair | 64 | 4 (front, three-quarter, side, back) | 16 | one block is empty = bald |
| Facial hair | 64 | 2 | 32 | first pair empty = none |
| Ear | 16 | 2 (ear from the front, ear from behind) | 8 | |
| Eyebrow | 16 | 2 | 8 | |
| Nose | 16 | 1 | 16 | |
| Eye | 64 | 2 (far eye small, near eye large) | 32 pairs | owner: head-on both eyes use the large one, one flipped; at a side angle the far eye uses the small one. Pairs are also states: open, angry, squint, shut, dead, heart |
| Mouth | 64 | 1 | none | 64 free shapes; no variant blocks |

So the number of drawings is a fact of each slot, and "which drawing in this view" is part of the posed
layout, not a global rule.

### 4.1 The part sheet set (one asset per character part object)

`PartSheetSet` ScriptableObject, `Assets/_Scripts/Data/Units/PartSheetSet.cs`. Built by the builder, never
typed by hand except the fields marked "owner".

- `sheets[]`, at most 8: texture array, kind (`Colour`, `SdfRecolor`, `SdfSwitch`).
- `slots[]`, at most 16 ← DECISION UPS-Q1 (is 16 enough for the busiest character?):
  - name (matches the quad's name in the posed prefab)
  - sheet index
  - tint role: `None`, `Skin`, `Hair`, `Accent`, `Second` (owner)
  - `variantCount` (owner): how many variants the sheet holds for this slot
  - `drawingsPerVariant`: 1, 2, 4, ... read from the sheet (owner)
  - `statesPerVariant`: 1 for a still part; 6 for eyes; 64 for the mouth (owner)
  - `variantSource`: `RandomAtDesign` or `GameState` (eyes)
  - `clipDriven`: the slice comes from a clip instead (mouth; eyes ← DECISION UPS-Q2)
  - `canBeEmpty` (owner): a random pick may choose "none" (no mustache)
- `drawnViewCount`: 4 for humans. A simple creature may have 1 or 2.
- `facingMap[6]`: for each of the six facings, which drawn view and whether the whole object is mirrored.
  Humans: forward (0), left side (1), back left (2), back (3), back right (2, mirrored), right side
  (1, mirrored).
- `layout[drawnView][slot]`: centre, size, depth, flipped, hidden, **and which drawing of the variant to
  show**. All read from the posed prefab: in each view group the owner sets the quad's preview slice to the
  drawing wanted there.

### 4.2 Slice rule (one rule for every slot)

`slice = variant * (statesPerVariant * drawingsPerVariant) + state * drawingsPerVariant + drawing`

- `variant`: the character's own choice for the slot. Random at design for most slots; **set by game state
  for eyes** (owner 2026-12-07: black = human, red = zombie, white = hypnotised human), so zombifying a
  character writes one number.
- `state`: picked by a clip (eye open, angry, squint, shut; mouth shape). 0 and `statesPerVariant = 1` for
  still parts.
- `drawing`: picked by the posed layout for the current view.

Eyes are two slots, `EyeNear` and `EyeFar`, reading the same sheet: 6 states x 2 drawings = 12 slices a
look, as the sheet is laid out today (slices 0-11 black, 12-23 red, 24-35 white). Slices 36 and up (dripping
eyes, dead crosses, hearts) do not follow that block and need a call ← DECISION UPS-Q7. Mouth: one variant,
64 states, one drawing.

### 4.3 Per-instance data on the part object's entity

| Component | Material property | Written by |
|---|---|---|
| `PartSheetVariants` (16 values, four `float4`) | `_SlotVariantsA..D`, -1 hides the slot | design apply |
| `PartSheetFrames` (16 values) | `_SlotFramesA..D` | toolkit sprite tracks (section 6) |
| `PartSheetView` (drawn view, mirror sign) | `_PartView` | `PartSheetViewSystem` |
| existing `BodyPartTint` and friends, plus `PartSheetHairTint` | `_BaseColor`, `_HairColor`, ... | design apply |

About 150 bytes on one entity, against the 6 to 9 entities it replaces.

## 5. Shader and mesh

`Assets/Shaders/Units/PartSheet.shader` replaces `MergedHead.shader`.

- The mesh is N unit quads, one per slot, slot number in `UV1.x`. It holds no positions. One mesh per slot
  count can be shared by every character with that many slots.
- The material holds the layout table as vector arrays (`_SlotLayout[view * 16 + slot]`: centre and size;
  a second array: depth, sheet, kind, tint role, block size). Filled by the builder with
  `Material.SetVectorArray` at load ← DECISION UPS-Q3 (arrays are not saved in a material asset; a small
  runtime component must push them once, or the table goes in a tiny data texture that is saved).
- Vertex shader: place the quad from the table for the instance's drawn view; negative width is a flip;
  size 0 hides; mirror the whole object in X when the facing is a mirrored one.
- Pixel shader: as today, one sheet read per pixel, SDF or colour by the slot's kind, tint by role.

## 6. Toolkit change (the only one)

**A116, "slot frame tracks".** Today a sprite track writes a slice to a part entity
(`SpriteSliceProperty`). Add: a rig target may name a slot index on its owner part; its sprite track then
writes that slot's frame into the owner's `PartSheetFrames`-shaped buffer instead. Blink and mouth clips keep
working and stay authored in the Clip Editor. Spec goes in `Tasks/AnimationPackage/A116_SlotFrameTracks_Spec.md`
before Phase 4. The toolkit owns only "a part has N numbered frame slots"; it knows nothing about sheets.

## 7. Authoring: the recipe for a new character

1. Draw the sheets to the block rule (UPS-D1) and import them as 2D Array with rows x columns.
2. Copy `PartSheetTemplate.prefab`. It has one child group per drawn view (`Front`, `Side`, `BackSide`,
   `Back`). In each, one quad per slot, named by slot, with a preview material showing that view's slice.
3. In the Scene view move, scale, reorder (Z), flip (negative X scale) or disable each quad per view. Add
   the second ear as its own slot (`EarFar`) and disable it where it is hidden.
4. Fill the owner fields on the set: tint role, variant count, can-be-empty.
5. Press Build (menu and a button on the prefab's inspector). It writes the set, the material and the mesh,
   and it **validates**: slot names match across views, sheet depth is at least
   `variantCount * drawingsPerVariant`, no more than 8 sheets or 16 slots. It refuses to write on a failure and
   says which quad.
6. The builder renders a contact sheet: six facings across, three random variants down, to
   `Logs/PartSheets/<set>.png`. That picture is the acceptance check.
7. Put the mesh and material on the character's part object and add `PartSheetAuthoring` pointing at the set.

The written recipe goes in `Docs/Units/PartSheets_Recipe.md` at Phase 5, tested by making the second
character from it without help.

## 7A. Workflow and editor UI (UPS-D7)

Built to `Docs/AnimationToolkit/EditorStyleGuide.md` (R01-R22), judged by captures, never by a green gate.
Section 7 above stays as the data steps; this section is how the owner does them.

**Tab order today, left to right:** Texture Packer, Flipbooks, Cutouts, Assemblies, Materials, Rigs,
Clip Sets, Events, Clip Editor, Retarget, VAT Bake, Actor Editor, Ragdoll, Cutscenes, Capture, Stats, Health.
The part sheet steps go into tabs that already sit in the right place. No new tab unless the probe in
Phase U0 shows Assemblies cannot hold it.

| Step | Tab | What the owner does there |
|---|---|---|
| 1. Describe the sheet | Flipbooks | Says once, on the sheet, how it is laid out: drawings per look, states per look, a name for each drawing (Front, Side, Near, Far). The grid shows the blocks as coloured bands so a wrong count is seen at once. |
| 2. Choose the parts | Assemblies | A part list on the left (Head, Hair, EarNear, EarFar, ...). Add a part by dragging a sheet onto the list. Per part: tint role, can be empty, random or game state. |
| 3. Pose each view | Assemblies | The character in the viewport. A six-way direction picker on the viewport rail. Drag a quad to move it; the inspector shows the drawings of that part as thumbnails to click, plus flip and hide. "Copy from view" and "mirror of left" fill a new view from an existing one. |
| 4. Try it | Assemblies | A dice button shuffles random looks; a looks strip shows human, zombie, hypnotised. Turning the picker spins the character. One primary action: Build. |
| 5. Animate | Clip Editor | Eye and mouth tracks pick a state from thumbnails, not a slice number. |
| 6. Check | Health | Short sheet, part with no pose in a view, more than 16 parts: each with a button that jumps to the fix. |

**Rules taken from references (read 2026-12-07):**

- *Unity Sprite Library Editor.* Parts and their looks are a category list with a thumbnail grid of labels;
  dragging art in creates the entries; a variant asset inherits a main one and marks what it overrides.
  Take: thumbnail grids, never slice numbers; drag a sheet in to make a part; a character type can inherit
  another's part list (female from male, drop the mustache) and show only what differs.
- *Spine skins and slots.* Slots own draw order and are separate from the art put in them; animate
  against a template so swapping art never breaks a clip. Take: clips name states, never slices; the pose
  per view belongs to the part, not to a look, so every look of a part shares one pose.
- *Stepper guidance (GitLab, PatternFly, Visa, ServiceTitan design systems).* Steps suit linear related work,
  three to six of them, always show where you are, let the user go back and edit a finished step, and the
  stepper is not the only way to move. Take: a thin progress strip under the tab bar for the selected
  character (Sheets, Parts, Views 2 of 4, Clips, Build) where each item is a status and a link to its tab.
  Tabs stay free to click in any order.
- House rules already in force: one primary action per tab (R12), empty states say what to do (R13), status
  in the footer (R14), direct manipulation in the view first and panels second, no tab that is only a form.

**UI phases (run beside the data phases in section 10):**

- **U0 Probe.** Read the Flipbooks and Assemblies tabs as built; capture both; decide whether Assemblies holds
  parts and views or a sibling mode is needed. One page in the build log before any UI code.
- **U1 Sheet description** in Flipbooks (with data Phase 1).
- **U2 Parts and view posing** in Assemblies (with data Phase 2). Owner checkpoint: pose the side view of the
  male head with no help.
- **U3 Try it** strip and dice (with data Phase 3).
- **U4 State thumbnails** in the Clip Editor (with data Phase 4, A116).
- **U5 Progress strip and Health checks**, then the recipe document, then the second character made from it.

Each UI phase: brief names the guide and rule ids, before and after captures of every touched tab at real
docked size, audit against R01-R21 in the log.

## 8. Systems

- `PartSheetViewSystem`, `AnimationSystemGroup`, after the toolkit's facing re-pick: when `ActorFacing`
  changes, write `PartSheetView` on that actor's part sheet entities. Change-filtered; scheduled job.
- Design apply (existing): for each slot pick a variant from the character's design seed, honouring
  `canBeEmpty`; write tints. Saved in `PersistedDesign` so a loaded character keeps its face.
- Nothing runs per frame for a still head.

## 9. File manifest

| File | New or changed |
|---|---|
| `Assets/Shaders/Units/PartSheet.shader` | new (replaces `MergedHead.shader`) |
| `Assets/_Scripts/Data/Units/PartSheetSet.cs` | new |
| `Assets/_Scripts/Components/Units/PartSheetComponents.cs` | new |
| `Assets/_Scripts/Authoring/Units/PartSheetAuthoring.cs` | new |
| `Assets/_Scripts/Systems/AnimationSystemGroup/PartSheetViewSystem.cs` | new |
| `Assets/_Scripts/Editor/ContentAuthoring/PartSheetBuilder.cs` | new (replaces `MergedHeadBuilder.cs`) |
| design apply (`DesignApplyUtil`), `PersistedDesign` | changed |
| `Assets/Prefabs/Units/PartSheets/PartSheetTemplate.prefab`, `MaleHeadSheet.prefab` | new |
| `Assets/Prefabs/Units/MaleCitizen.prefab` | changed |
| `Packages/com.dotsanimationtoolkit` (A116) | changed, own spec |
| `Assets/_Scripts/Tests/PartSheetSliceRuleTests.cs`, `Tests/PlayMode/PartSheetViewTests.cs` | new |

## 10. Build phases

1. **Table-driven, same picture.** `PartSheet.shader`, `PartSheetSet`, builder reading one view (today's
   `MaleHead` layout). Gate: the picture matches today's head within the 1.3% already measured; motion
   sheets unchanged.
2. **Views, flip, second ear.** Four posed views, `facingMap`, `PartSheetViewSystem`. The owner poses the
   views; until then side = a test pose made by the builder. Gate: six-facing contact sheet; turning a
   live citizen changes the head with no mesh or batch change.
3. **Variants and tints.** Design apply picks variants and tints; saved and loaded. Gate: 500 citizens, a
   contact sheet of 24 random faces, same face after save and load.
4. **Animated slots (A116).** Eyes, mouth and eyebrows become slots; blink and mouth clips drive frames.
   Citizen 15 to 12 entities. Gate: Blink sheet shows the blink; motion sheets otherwise unchanged.
5. **Second character.** One non-human made from the recipe document only. What was hard goes back into
   the recipe and the builder's messages.
6. **Body, separate spec.** Jacket, trousers, feet and hands as one baked draw with several sheets
   (12 to 9), then empty transforms (to about 7). Toolkit bake work; owner call needed first because it
   reverses D5 of the parent plan.

After each phase: layout dump, 500-citizen profile, motion sheets, log in section 12, commit, push.

## 11. Verification

- Edit mode: the slice rule (section 4.2) for still, view-following and animated slots, including the last
  variant and an empty pick. The builder's validation refuses a short sheet.
- Play mode: facing change writes the right drawn view and mirror; a saved design restores the same variants.
- By capture, judged by the orchestrator: parity picture (Phase 1), six-facing contact sheet (Phase 2),
  random faces (Phase 3), Blink sheet (Phase 4).
- Owner: turn a citizen through six facings in `TestArea`; make the second character from the recipe.

## 12. Build log

(empty)

## Open decisions

- [ ] **UPS-Q1** Is 16 slots and 8 sheets per object enough for the busiest character planned?
- [x] **UPS-Q2** Eyes answered by the owner 2026-12-07: pairs are far eye (small) and near eye (large); see 4.0.
      Looks answered too: black human, red zombie, white hypnotised.
- [ ] **UPS-Q3** Layout table storage: pushed to the material at load (simple, one small runtime
      component) or a tiny saved data texture (no runtime step, harder to inspect). Planner leans to the
      data texture; decide at Phase 1 after a probe.
- [ ] **UPS-Q4** Eyebrows are baked animation today. As a slot they change by frame only. Acceptable, or do
      brows need to keep moving smoothly?
- [ ] **UPS-Q5** Does the neck join the head object as a slot, or stay its own posed part?
- [ ] **UPS-Q6** Phase 6: may the body become one draw (reverses D5)?
- [ ] **UPS-Q7** Eye slices 36 and up (dripping, dead crosses, hearts) are not in 12-slice look blocks.
      Re-lay them as looks, or let a clip name those slices directly as an override?
