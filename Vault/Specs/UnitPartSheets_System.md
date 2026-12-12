---
title: Unit Part Sheets (a repeatable recipe for a character drawn from sheet slices)
status: Phase 1 and U1 built 2026-12-07; U2 built 2026-12-07; the owner poses the head views next (UPS-Q7 still open). Hide per view replaced by rotate (owner, 2026-12-07)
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
working and stay authored in the Clip Editor. Spec goes in `Specs/AnimationPackage/A116_SlotFrameTracks_Spec.md`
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

Built to `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md` (R01-R22), judged by captures, never by a green gate.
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

### U0 probe, 2026-12-07: what Flipbooks and Assemblies are today, and where the part sheet steps go

Captures at the real docked size (873 x 475 points, the owner's remote display):
`Captures/UnitPartSheets/U0/Flipbooks_before.png`, `Assemblies_before.png`. No flipbook asset and no
assembly asset exists in the project; the unit sheets are plain imported arrays.

**Flipbooks as built** (`Editor/Flipbooks/FlipbooksPanel.cs`, `FlipbookPreviewElement.cs`,
`Authoring/Assets/FlipbookAsset.cs`). An imported array opens as a working copy with one numbered frame a
layer. Save writes a names asset beside the array (`GetOrCreateFlipbookForArray`), so the tab already has a
place to keep facts about a sheet. The contact sheet is a flat wrap of thumbnails with no grouping, and the
frame list names layers by number. At docked size the Import settings card takes a third of the height and
the contact sheet is two thumbnails wide (sidebar 280 + frame list 300 leave it about 190 points).

Verdict: Flipbooks can hold step 1. The sheet layout is three fields on `FlipbookAsset` and one control row
above the frame list and contact sheet. The contact sheet groups thumbnails into one band a look, so a wrong
count shows as bands that cut across the drawings. It must not be another full card: there is no height.

**Assemblies as built** (`Editor/Cutouts/CutoutAssembliesPanel.cs`, `CutoutAssemblyCanvasElement.cs`,
`CutoutAssemblyInspector.cs`, `CutoutAssemblyAsset.cs`). An assembly is a list of pieces. A piece is a
`CutoutAsset` (a traced mesh over one flipbook frame) with a position, a rotation, a draw order and a parent
piece. There is one pose. Output is a layered prefab plus rig, or one merged mesh.

| Needed for part sheets | In Assemblies today |
|---|---|
| Canvas with pan, zoom, drag a piece, draw order, selection | yes |
| List on the left, inspector on the right, viewport rail, status footer, empty states | yes |
| A piece that is a sheet slot (sheet + which drawing), not a traced mesh | no: a piece must be a `CutoutAsset` |
| A pose per view, with a view picker | no: one pose, no view idea anywhere |
| Flip and hide per view | no |
| Drag a sheet in to make a part | no: the sidebar's second mode lists cutouts only |
| Looks strip, dice, Build to a part sheet set | no: Build writes a prefab and a rig |
| Rotation ring, parent bones, traced outlines | yes, and part sheets do not want them |

Verdict: **the tab position and its frame are right; the cutout assembly asset and its canvas are not.** No
new tab. Assemblies gets a second kind of assembly, a sheet assembly, that shares the tab's list, viewport
frame, rail, inspector column and footer:

- The left list shows both kinds (cutout assemblies and sheet assemblies), each with a kind glyph. The
  sidebar's second mode becomes Cutouts or Sheets by the kind that is open.
- A sheet assembly opens its own canvas element inside the same `ViewportFrameElement`. The cutout canvas
  (832 lines of polygon painting, rotation ring and parent drops) is left alone. The six-way picker goes on
  the shared rail.
- The inspector column swaps its body by kind: part list on top, the selected part's drawings as thumbnails,
  flip, hide, tint role under it. Build is the one primary action in both kinds.
- The toolkit owns a neutral asset: parts over flipbooks, one pose a view (centre, size, depth, flip, hidden,
  drawing). It knows nothing about tints or game state. The game's builder turns it into `PartSheetSet`, the
  layout table and the mesh, so `PartSheetSet` stays game-side as section 2 says.

Risk seen in the capture: at docked size the Assemblies canvas is about 270 x 330 points between a 280
point sidebar and a 320 point inspector. Posing in that is cramped. U2 must let the sidebar fold away while
posing, and must be captured at this size, not a large floating window.

This costs more toolkit work than section 6 planned ("only one small toolkit change"). It follows from
UPS-D7. It is U2 work, not Phase 1.

### Phase 1 and U1, 2026-12-07: table-driven head, same picture; sheet layout on the Flipbooks tab

**Built (data).**

- `Assets/Shaders/Units/PartSheet.shader`. Unit quads, slot in `UV1.x`, placed in the vertex shader from a
  table texture for the instance's drawn view. Eight sheet slots (`_Sheet0` to `_Sheet7`), kinds Colour,
  SdfRecolor, SdfSwitch, tint by role, a lit flag a slot. Per-instance `_SlotVariantsA..D`, `_SlotFramesA..D`,
  `_PartView` exist in the shader now; nothing writes them until Phases 2 to 4, so the material's values draw.
- `Assets/_Scripts/Data/Units/PartSheetSet.cs`: the set, `SliceFor` (the 4.2 rule), `FindFirstProblem`
  (validation), and `PartSheetLayoutTable` (the table's rows).
- `Assets/_Scripts/Editor/ContentAuthoring/PartSheetBuilder.cs` (Stitch Punk/Content/Build Male Head Part
  Sheet). Reads one view from `MaleHead.prefab`, writes
  `ScriptableObjects/Units/PartSheets/MaleHead_PartSheetSet.asset` (table as a sub-asset),
  `Models/Units/PartSheets/MaleHead_PartSheet.asset`, `Materials/Units/MaleHead_PartSheet.mat`, and puts mesh
  and material on `MaleCitizen`'s `BaseHead`. Five slots: HeadShape, Hair, Ear, Nose, Mustache.
- Deleted: `MergedHead.shader`, `MergedHeadBuilder.cs`, `MaleMergedHead.mat`, `MaleMergedHead.asset`,
  `MaleCitizenHead.asset`. The eye and mouth meshes stay and are rebuilt by the new builder.
- Test: `Assets/_Scripts/Tests/PartSheetSliceRuleTests.cs` (slice rule on the hair and eye layouts; a short
  sheet is refused). The eye and short-sheet tests were watched failing with the rule and the check broken on
  purpose. A mouth test that could not fail that way was deleted.

**UPS-Q3 settled: data texture.** Probe: a material with `SetVectorArray` set was written to a file and the
array was not in it. So arrays would need a runtime component to push them on every load, for every material.
The table is an RGBAFloat, point-filtered texture, 16 wide, 2 rows of slot facts plus 2 rows a view, saved as a
sub-asset of the set and read with `Load`. It worked under Entities Graphics in Play with no runtime step.

**Gate: same picture.** Old head mesh and material against the new, same camera, 768 px: **0.22% of head
pixels differ** (limit 1.3%). All of it is the ear outline: the `MaleHead` ear quad is turned 0.56 degrees and
the table holds no rotation. `Logs/UnitMotionCapture/partsheet_p1/reference_merged_head.png`,
`part_sheet.png`, `diff.png`.

**Gate: motion sheets unchanged.** 35 sheets, `Logs/UnitMotionCapture/partsheet_p1_motion/`, compared with
`p4_head`: **coverage difference 0.0000 on every clip** (`compare_p4_head_partsheet_p1_motion.md`). The colour
column reads 0.156 on every clip for two reasons that are not the head: the capture tool picks each part's
debug colour from its material name, which changed, and the scene background differs from the earlier run.

**Layout dump.** 15 entities, 13 in the hierarchy, 11,227 bytes a unit, root 4,190 bytes at capacity 3. Same as
before. The head entity is 614 bytes.

**Profile, 501 citizens, `TestArea`, workers 0, 200 frames.** Frame 22.9 ms (and 23.3 ms on the run before it),
SimulationSystemGroup 12.31, PresentationSystemGroup 0.74. Before, from the Citizen Entity Layout log: 22.1,
12.17, 0.67. That is inside the run-to-run noise noted there (0.9 ms). There was no same-session A/B because the
old head assets were already deleted; the four other markers did not read (name lookup returned a marker that
stayed at zero).

**Built (UI, U1).** Guide `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`; toolkit 0.72.0.

- `FlipbookAsset`: `drawingsPerLook`, `statesPerLook`, `drawingNames`. The game builder reads them per sheet
  (`PartSheetBuilder.FindSheetLayout`), so a slot's drawings and states come from what the owner set here.
- Flipbooks tab: a counts row (Drawings, States, looks badge) and a names row above the frame list. The contact
  sheet draws one band a look, keeps a state's drawings on one line, and captions each thumbnail with its
  drawing name. Hover reads "Look 3 · Side". A count that does not divide the sheet shows an amber badge.
- Eight sheets seeded from table 4.0 (`<Array>_Flipbook.asset` beside each array). The eye sheet shows the amber
  badge on purpose: 64 layers do not divide by 12, which is UPS-Q7.

**Captures, docked at 873 x 475 points.** Before: `Captures/UnitPartSheets/U0/Flipbooks_before.png`.
After: `Captures/UnitPartSheets/U1/Flipbooks_after_hair.png`, `_eyes.png`, `_ear.png`.

| Rule | Audit of the after captures |
|---|---|
| R01 no clipped text | Pass after two fixes. Four names beside the counts clipped ("Anglec"), so names moved to their own row. The header wrapped to two rows; the badge now shows the size only. |
| R02 four text styles | Pass: labels 12, captions 11. |
| R03 say it once | Pass: the layer count was in the header badge and the frame list header; the badge lost it. |
| R04, R05 spacing, one inset | Pass: both rows use the 12 inset and 4 gaps. |
| R07 control row 24 high | Pass. |
| R09 no nested cards | Pass: the layout is rows, not a card. |
| R10 only content grows | Pass, and the point of the pass: the Import settings card now folds (folded by default), and the frame list starts at 180 instead of 300, so the contact sheet went from 4 thumbnails on screen to 9 or more. |
| R12 one primary | Pass: Bake. |
| R15, R16 colour | Pass: band strips use the marker data colours, backgrounds use Unity variables; amber only on the warning badge. Conformance_I and the other style tests pass (34 tests run). |
| R13, R14, R17 to R21 | Unchanged by this pass. |

**Weak points left, judged from the captures.**

- At the default zoom a four-drawing look wraps three and one at the docked width. Zooming down one step fits
  it. A fit-a-look-per-row default would be better.
- The frame list still names layers 0, 1, 2. It should read "Look 1 · Front" once a layout is set.
- The layout is typed counts with live bands. Dragging a look's edge in the contact sheet would be more direct.
- The first capture showed the bands squeezed to one row of two thumbnails; that is what forced the fold and
  the narrower list. Nobody has used this by hand yet.

**Process notes.** Two Sonnet workers built the contact sheet and the control row in parallel; the offline gate
could not check them (stale Authoring DLL after the new fields), so the Editor compile was the gate. The Editor
held a stale copy of `MaleCitizen.prefab` until a forced refresh.

**Not done in Phase 1, by plan.** No second ear, no views, no `PartSheetViewSystem`, no components, no design
apply, eyes and mouth still their own entities, body groups untouched.

**Phase 2 needs the owner.** Pose the views (U2 gives the tool), and answer UPS-Q1 (16 slots, 8 sheets
enough?), UPS-Q4 (eyebrows by frame only?), UPS-Q5 (neck a slot or its own part?), UPS-Q7 (eye layers 36 and
up). One new question from this phase: **UPS-Q8** a quad cannot be rotated by the table; is move, scale, flip,
hide enough, or do views need a turn (the ear already has a small one)?

### Owner calls after Phase 1, 2026-12-07: rotate replaces hide; neck stays on the body

**These override every earlier mention of "hide" or "hidden" per view in this spec** (sections 1, 4, 5, 7A and
the U0 table). A pose is now centre, size, depth, flip, turn, drawing. There is no hide control to build in U2.
The second ear in a side view is posed behind the head by the owner. A slot can still be empty by variant
(-1, no mustache); that is design data, not a pose.

- `PartSheetSlotPose.hidden` removed, `rotationDegrees` added (about the quad's centre). It rides in the free
  third channel of the second view row, so the table did not grow.
- Shader: the corner offset is turned before it is added to the centre. A mirrored facing negates the turn.
  Not yet seen on screen: nothing writes a mirrored facing until Phase 2.
- Builder reads the turn from the posed prefab; bounds use half the diagonal.
- **Picture gate again:** with the ear's 0.56 degree turn carried, **1 pixel of 129,143 differs** from the old
  head (was 282). `Logs/UnitMotionCapture/partsheet_p1/part_sheet_with_turn.png`.
- UPS-Q5: the neck is part of the main body and stays out of the head object.

Still open for Phase 2: pose the views, UPS-Q4, UPS-Q7. (UPS-Q1 settled the same day: the limits stay.)

### U2, 2026-12-07: parts and view posing on the Assemblies tab (toolkit 0.73.0)

Guide `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`. Before: `Captures/UnitPartSheets/U0/Assemblies_before.png`.
After, docked at 873 x 475 points: `Captures/UnitPartSheets/U2/Assemblies_front.png`,
`_front_selected.png`, `_side_unposed.png`, `_list_unfolded.png`.

**Built (toolkit, `Editor/SheetAssemblies/`).**

- `SheetAssemblyAsset`: parts over flipbooks, one pose a part a view (centre, size, depth, flip, turn, drawing),
  six facings that each own a view, mirror another, or are not posed. It knows nothing about the game.
- `ISheetAssemblyHost` / `SheetAssemblyHostApi.Current`: the project supplies colour names, a preview renderer
  and a builder. With no host the canvas shows plain thumbnails.
- Assemblies tab: a Sheets list beside Assemblies and Cutouts; `SheetAssemblyCanvasElement` (drag to move,
  corners to size, knob to turn, click again to reach the part underneath, arrows nudge, undo);
  `SheetAssemblyFacingPicker` (six-way, over the canvas); `SheetAssemblyInspector` (parts in draw order with
  forward, back and remove; drawings as thumbnails; flip; turn; look stepper; colour; can be empty; look set by).
  The list folds away from a rail button and opens folded for a sheet assembly.
- A facing with no view offers Copy from, Mirror of the other side, or Start empty. A mirror offers Make its own.

**Built (game).** `PartSheetAssemblyHost` draws the canvas with `PartSheet.shader` from an in-memory set
(nothing saved), and Build writes `<Name>_PartSheetSet`, mesh and material. `MaleHead_SheetAssembly.asset` was
seeded from the built head: five parts, Front posed, the other five facings empty. **The assembly is now the
source for the head; the old prefab-reading menu still exists and should not be used once views are posed.**

**Checked.** Compile clean; style and packaging conformance pass (20 tests). By simulated pointer events:
click picks the top part, a second click reaches the one under it, a drag moves it, undo restores it. Build on
a throwaway copy with four views and two mirrors: "Built: 5 parts, 4 views", table 10 rows, mirrors mapped. A
mirrored preview draws the ear on the other side with its turn reversed. **Not checked:** a real mouse (the
owner is remote), corner sizing, the turn knob, key nudge, rename, add and remove from the menu.

**Found.** URP in this project draws nothing on layer 31 through `SubmitRenderRequest`; the preview object is on
the default layer at a far origin instead.

| Rule | Audit of the after captures |
|---|---|
| R01 no clipped text | Pass with the list folded. Fails with the list unfolded: the footer hint clips at a 270 point canvas. |
| R02, R05, R07 | Pass: one inset, 24 point rows, captions on the type scale (a 10 px literal was caught by the ratchet and fixed). |
| R09 no nested cards | Pass: list, divider, detail. |
| R10 only content grows | Pass: the canvas takes 550 of 873 points with the list folded. |
| R12 one primary | Pass: Build, disabled with the reason as its tooltip until every facing is posed. |
| R13 empty states | Pass: "Left side is not posed" with the actions under it. |
| R15, R16 colour | Pass: selected blue, part purple, amber only for the warning footer. |
| R19 direct manipulation | Pass in principle; see Not checked. |

**Weak points.** Opening a sheet does not switch the list to Sheets. Unfolding the list does not re-frame the
canvas, so the picker can sit over the head. Hair and nose share a depth in the seeded view. The asset bar and
the "Canvas" header spend 60 points of a 475 point tab on two labels. The picker's unposed rings are plain
white circles; they read, but they do not say which way the character faces.

**Owner next: pose the head** (steps given in the session). Then Phase 2 data: `PartSheetViewSystem`,
components, facing writes.

### U2 follow-up: draw order, preview colours, lift and light (2026-12-07, toolkit 0.74.0)

Owner feedback after first use (10 parts posed, eyes, eyebrows and mouth included).

- **Draw order fault fixed.** The canvas preview texture had no depth buffer, so parts drew in part order, not
  by depth; the mustache drew over the nose though listed under it. The texture now has one. Parts on one
  plane list in the order they draw (later part on top).
- **Preview colours.** `ISheetAssemblyHost.PreviewOptions`: the game gives Skin and Hair swatch rows (from the
  palettes) and a Zombie switch (skin's zombie colour, bloody mouth layer at full strength). Shown over the
  canvas; kept on the assembly; preview only.
- **Lift.** A field beside Turn: the part's distance in front of the character's plane, in thousandths of a
  unit, a view. Same lift = same plane. The list arrows still swap order.
- **Light.** Two switches a part: Shaded (off = flat, takes no shadow; replaces the kept-by-name lit flag) and
  Shadow (off = casts none). Carried in table row 1, third channel (1 = casts none), so old tables still cast.
- **Checked:** captures in `Captures/UnitPartSheets/U2b/` (zombie + skin + hair; eyes with shadow off);
  conformance + slice tests 20/20. **Not checked:** the shadow switch in Play; the Lift field by hand.
- **Data fault found:** `HairColors.asset` was saved in an old shape and loaded as six blacks; its six colours
  are restored. Still wrong and left for the owner: `Blood.asset` is typed Hair and `HairColors.asset` is typed
  Shirts, while parts ask for Blood (3) and Hair (4).
- Eyes, eyebrows and mouth are now in the owner's assembly ahead of Phase 4. A **State strip** (same day)
  previews a part's states: eye 6, mouth 64. `SheetAssemblyPart.previewState`; the host writes it to the
  frame vectors for the preview only. The eye sheet still shows 5 looks of 12 with 4 layers over (UPS-Q7).


### Owner call 2026-12-07: one assembly, not two pipelines (UPS-D9)

The owner ruled that "Assemblies" (cutout meshes on a rig) and "Sheets" (flipbook quads placed by a table) are one idea and must be one tool. Settled, do not re-ask:

- **One kind, called Assembly.** Its parts come from cutouts, so a part keeps its trimmed shape (less overdraw), and the shader still places and textures each part from the table (looks, states, per-view poses, colours, light).
- **The number of views is per assembly:** 1, 2, 6 or 8. Six is not a rule. A one-view assembly is a fixed stack.
- **The eye sheet is 2 drawings by 32 states, one look (answers UPS-Q7).** Blink runs and special eyes are states; a character gets a start state; named state runs come with the animated-slots phase.
- **The pipeline reads left to right in every sidebar:** Images, Textures, Flipbooks (Textures tab); Textures, Flipbooks, Cutouts (Cutouts tab); Cutouts, Assemblies (Assemblies tab). A flipbook is only made by hand.

Facts found while answering (2026-12-07): the project holds no `CutoutAssemblyAsset` at all, only `MaleHead_SheetAssembly`; views are already a list, only `FacingCount = 6` is fixed (`SheetAssemblyAsset`, `PartSheetSet`, the facing picker); the built mesh is one unit quad a slot (`PartSheetBuilder.BuildUnitQuadMeshInMemory`); every existing cutout points at a bare array, not a flipbook; the merged writer refuses only atlas-cell flipbooks (`CutoutAsset.IsSheetFlipbook`), not array flipbooks.

**Build order (M phases, after the owner finishes posing the head; poses carry over):**

| Phase | What | Done when |
|---|---|---|
| M1 | Sidebar shows Cutouts, Assemblies. The rig-built list shows only if a project still has such assets. **Built 2026-12-07.** | Capture of the sidebar |
| M2 | Views per assembly: 1, 2, 4, 6 or 8 (`SheetAssemblyAsset.SupportedFacingCounts`; each count is a named set with its own ring positions, six leans to the back). A facing keeps its pose when the new set has the same direction; the rest are dropped behind a confirm. The picker draws that many, the built facing map is that long. **Built 2026-12-07**; no game system reads the facing map yet (Phase 2). | Head still draws the same; a 1-view and an 8-view test assembly build |
| M3 | A part remembers its cutout. Build writes each part's trimmed outline into the mesh (vertex = position inside the part's unit square, plus the slot number) in place of a unit quad; the shader maps that square through the table as it does now. Canvas outlines show the trimmed shape. | **Built 2026-12-07.** No shader change was needed: `PlacePartQuad` already treats a vertex as a place in the unit square. `SheetAssemblyPart.cutout` + `TryBuildTrimmedShape`, `PartSheetSlot.trimOutline/trimTriangles`, `PartSheetBuilder.FillPartMesh`. On a copy of the head with all ten parts trimmed the front view is the same picture and covers 49% of the area the squares did. The owner's own head has no cutouts assigned yet (Shape row a part); Head and Hair cutouts were cut from the colour arrays and trim the distance-field sheets by the same outline. Canvas outlines still draw the square. |
| M4 | Fold the rig build in as a build choice of the one asset (for limbs that need bones), then delete `CutoutAssemblyAsset`, its canvas, inspector and writers. | No second asset type left in the package **Built 2026-12-07 as a removal.** The project held no `CutoutAssemblyAsset`, so the asset, its list, canvas, inspector, both writers and the writer test are deleted and the Assemblies sidebar is Cutouts and Assemblies only. The bone-a-part rig build was NOT carried into the one asset: a sheet part has a size and its own sheet, which the old writers (one material, no scale) cannot express. Bones come back through M5; a rig build of a whole assembly is open follow-up work. |
| M5 | **Bendable part (owner ask 2026-12-07):** one cutout, such as a whole arm or leg drawn as a single piece, gets joints placed along it **on the Cutouts tab** (where the owner already adds vertices; moving a bone there must bend the mesh live) and becomes a skinned mesh that bends, instead of being cut into upper and lower pieces. Needs inner vertices along the limb, a weight a vertex, and a way for the part to follow bones; where it sits against the table-driven parts is the open design question for this phase. | An arm drawn as one image bends at the elbow in the preview **First pass built 2026-12-07.** `CutoutAsset.jointPixels` (one chain), `CutoutSkinMath` (nearest bone, shared with the neighbour over 35% of a bone at each joint), `CutoutBonesOverlay` on the Cutouts canvas (rail toggle Bones: click adds a joint, drag a joint moves it, drag a bone swings it and bends the art live; the bend is never saved), `CutoutSkinBuilder` (Save Mesh writes bone weights and bind poses into the mesh and a `<name>_Bendable.prefab` with the bone chain and a SkinnedMeshRenderer, material kept if one was set). Capture `Logs/UnitPartSheets/M5/bent_0.png`. Open: only outline vertices exist, so a limb needs vertices added by hand near each joint (no inner vertices yet); one chain only; how a bendable piece sits inside an assembly beside table-driven parts is not designed; pointer gestures not tried by hand. |

M3 keeps the shader change small: a unit quad is the special case where the outline is the square's four corners, so the table and every per-part value stay as they are.

## Open decisions

- [x] **UPS-Q1** Owner, 2026-12-07: 16 slots and 8 sheets per object is the right size. Do not raise either.
- [x] **UPS-Q2** Eyes answered by the owner 2026-12-07: pairs are far eye (small) and near eye (large); see 4.0.
      Looks answered too: black human, red zombie, white hypnotised.
- [x] **UPS-Q3** Settled at Phase 1 by probe: a saved data texture. `Material.SetVectorArray` values are not
      written to the material file, so arrays would need a push on every load. See the Phase 1 log.
- [x] **UPS-Q4** Owner, 2026-12-07: eyebrows get their design by index (a look picked for the character, like
      hair) and are then posed by frames (a clip picks the state).
- [x] **UPS-Q5** Owner, 2026-12-07: the neck is part of the main body. It never becomes a head slot.
- [ ] **UPS-Q6** Phase 6: may the body become one draw (reverses D5)?
- [ ] **UPS-Q7** Eye slices 36 and up (dripping, dead crosses, hearts) are not in 12-slice look blocks.
      Re-lay them as looks, or let a clip name those slices directly as an override?
- [x] **UPS-Q8** Owner, 2026-12-07: no hide per view; a pose has a turn instead. The owner hides a quad by posing
      it behind another. Built the same day, see the log.

### Owner calls 2026-12-09: a unit draws as two entities (head, body)

Settled, do not re-ask:

- **UPS-D10 Two drawn entities a unit.** Target is root + design + head + body. This reverses D5 of the parent
  plan ("head only"): the body becomes one draw (Phase 6 here is now wanted, not optional).
- **UPS-D11 Bulge is part of the trousers**, never its own entity or material.
- **UPS-D12 Neck is part of the torso.** The head rides the torso's neck bone; the neck is not sampled on its own.
- **UPS-D13 The empty transform levels go** (E3 of the parent plan).
- Eyes and mouth as head slots (UPS-D3) is confirmed again; the owner expects blink to keep working.
- **Owner wish:** no hand-written shader per character. A new character gives a part count and sheets and the
  builder produces mesh and material against a shared shader.

Open, to explore with the owner before A116 is specced: how a clip track is routed to a slot of a merged part
("slot frame tracks", section 6), shown to him in plain terms first.

### Progress 2026-12-09 (14 to 10 entities)

- **Eyes and mouth are head slots** (A116, toolkit 0.75.0): 14 to 12.
- **Neck bakes into the Jacket group, bulge into the Trousers group** (UPS-D11, D12): 12 to 10. Done by adding `Neck` and `Buldge` to the garment lists in `CitizenFillerSheets.cs`, then Pack, Write Merge Groups and `VatTextureSetBuilder.WriteSet`. The head became a bone follower of the neck bone with no code change: any unmerged child of a merged node follows its nearest bone.
- **Correction (same day): no real colour changed.** The colours in the motion sheets are debug tints the capture tool (`UnitMotionCapture.ApplyDebugTints`) paints per drawn entity. In the game no citizen piece has a design part (`unitPartDef` is empty on all of them), so the body draws untinted before and after the merge. The commit message of 9ceb1251 says otherwise and is wrong.
- **Body is one draw** (A117, toolkit 0.76.0): 10 to 7. One merge group `Body` with four colour regions (Jacket, Trousers, Feet, Hands). The mesh carries the region per vertex in `UV3.x`; the body entity carries `_BaseColor` (region A, `BodyPartTint`) and `_RegionColorB/C/D`; the shader node `ToolkitRegionColour` picks one. No shader per character: any graph that has the node draws any body. `CitizenFillerSheets.cs` packs every piece into one `Body` sheet and writes the group; the four old garment sheets, materials, meshes and VAT assets are deleted.
- **The three empty transforms are gone**: 7 to 4 (main, design, body, head). A rig with one merged mesh no longer bakes a separate `Merged Root`: the body entity is the root (`MergedRig.visualRoot`) and followers hang from it. With `ActorAuthoring.mergedBodyHangsFromActor` ticked (it is, on `MaleCitizen`) the body hangs straight from the actor and `Visual` and `MaleUnitVisual` are not baked. The game side (`CharacterRigBakingSystem.BillboardMergedBodiesThatHangFromTheirActor`) puts `VisualBillboard` on the body and repoints `FakeRagdollRig.visual` at it, since both were authored against `Visual`. Bytes a unit: 7307.
- **Seen:** motion sheets for melee, walk, idle and every death clip match the 10-entity sheets pose for pose, head included. **Not seen:** a real knock-down or kill in play (the topple now rides the body entity), design colours on regions (no citizen piece has a design part yet, so the body is still white in game), and the cost in a benchmark.
- **Body textures are SDF layers with tints** (owner, 2026-12-09; toolkit 0.77.0). Each region is one texture. It either draws its own colours or is tinted: three layers drawn as distance fields, a tint each, plus one tint over the whole body (`BodyPartTint`). All four citizen regions are set to tinted. A design part's primary, secondary and tertiary colour go to layers 1, 2 and 3. The twelve tints cost 64 bytes a unit (packed one float a colour). **The body has no drawn art:** every piece was a white rectangle, so `CitizenFillerSheets` generates a stand-in layered texture per piece (whole piece, centre stripe, small disc). Real layered art replaces those cells. Seen: debug capture shows all twelve layers in their own colours, poses unchanged, 4 entities, 7,323 bytes a unit.
- **Capture tool trap:** `UnitMotionCapture` must be started while its unit is on the game camera or it must force `AnimVisible` on (it now does): an off-screen unit stops animating, so its head froze while the baked body played on, which looked like a broken head.
- **Found, not fixed:** an `ObjectDisposedException` on `ComponentLookup<CutsceneActiveTag>` fires every frame in the Editor in TestArea. It predates today's changes (first seen in the log before any of them).

