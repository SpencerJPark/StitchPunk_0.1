---
title: Array Shapes — array recipes, cuts per slice, 3D assemblies and one-draw shape sets
status: "✅ spec ready 2026-12-15 (rev 3): owner answers in §5; next step AS0 probe, then AS1 and AS2 in parallel"
created: 2026-12-15
area: code
---

# Array Shapes

## Goal

A lot of the game's animation and world objects will be driven from **texture arrays**. The owner wants to stop
hand-managing arrays and meshes, and spend their time drawing the slices. The pipeline, end to end:

1. **Array recipes in the Texture Packer.** Make an array, add slices, and set each slice's R, G, B and A inputs
   with the packer's existing channel graph. Bake it into one `Texture2DArray`.
2. **Cuts per slice.** Cut **several meshes out of each slice** (by alpha island or by hand), each with a name.
3. **Assemblies in 2D and 3D.** Place cuts together on the Assemblies tab, which today is 2D only. A **2D/3D
   switch** lets you pose pieces in real 3D space, because in the end everything lives in 3D.
4. **Fuse into shape sets.** An assembly fuses its pieces into one mesh. Fused meshes with the **same triangle count**
   (smaller ones padded), the same array and the same material form a shape set. One mesh and one material draw every shape in the set in
   **one draw call**: each instance picks a shape (and can blend toward another) and its array slices.
5. **Take it as far as it goes:** shapes keyed from animation clips, sets merged into draw families (every camp
   building in one draw, OS-D21), world props moved over, and a report of draws saved against vertices wasted.

## Skills Needed

`ui-uitk` (toolkit panels, to `EditorStyleGuide.md`), `shader-edit` (the fetch node and graphs),
`dots-authoring-baker` (shape set renderer), `dots-system-scaffold` (shape sampling), `dots-test`.

## 1. What exists (inventory 2026-12-15)

Package paths are relative to `Packages/com.dotsanimationtoolkit/`.

| Piece | Today | Reuse |
|---|---|---|
| Texture Packer | `TexturePackRecipeAsset`: `PackChannel[4]` (source GUID, source channel, invert, default), resolution, distance-field options. Bakes **one** linear `Texture2D` PNG in place (GUID kept); importer settings stamped only on first bake | `TexturePackMath.ComposePixels` per slice, unchanged; the graph edits one slice at a time; distance-field path with cells = 1×1 |
| Arrays | Textures tab (`FlipbooksPanel`, code name Flipbooks): `FlipbookBaker` stacks **whole images** into a grid PNG imported as `Texture2DArray`, rewritten in place (GUID kept). `FlipbookAsset` holds frame names, `readMode` and sheet layout | Grid placement (`FlipbookBaker.cs:116-131`), in-place rewrite, `ApplyImportSettings`; a `FlipbookAsset` beside the array so every picker sees slice names |
| Composing one slice from several images | **Nothing.** The game's `TerrainBakeSetBaker` has an array kind and a packed-channels kind but never combines them | New: this spec |
| Cutouts | A `CutoutAsset` over an array **unions all layers into one shape** (`cutouts.md:30`). The vertex budget is a ceiling (4–32), not exact. Ear clipping gives a triangle list that **depends on the shape**. Mesh vertex N = outline point N. **`CutoutIslandFinder` + `CutoutSheetBatchWriter` already split a `Texture2D` sheet into one cutout per alpha island** (join distance, alpha threshold, budget 24) | Per-layer blit read (`CutoutAlphaTracer.cs:19-34`), the island finder per slice, the simplifiers, GUID-stable mesh save |
| Assemblies | Assemblies tab (`Editor/SheetAssemblies/`): `SheetAssemblyAsset` = parts (a flipbook, optionally trimmed by a cutout outline, may be empty) + views of **2D poses** (centre, size, depth as a draw-order lift of 0.001 a step, flip, roll, drawing) + 1–8 facings. The canvas is 2D; the game renders it through `ISheetAssemblyHost` | The asset, parts, poses and inspector; 3D adds fields, not a new asset |
| 3D viewport | Clip Editor's orbit camera rig (`ClipEditorWindow.CameraNavigation.cs`, "the viewport camera is an orbit rig") | The 3D mode's camera |
| VAT | `ToolkitVat.hlsl`: element *e* of frame *f* at column `e % width`, row `f*rowsPerFrame + e/width`. `VatVertexFetch` reads a position by a vertex index **carried in a UV channel** (vertex id is not available in every pass). No shipped mesh or graph uses the vertex flavour yet | The addressing math and fetch node: a shape set is "VAT where the frames are shapes" |
| Merge groups | `MergeGroupMeshBuilder` concatenates pieces into one mesh, one draw; region index per vertex in UV3.x | The concatenation step of fuse |
| PartSheet | `Assets/Shaders/Units/PartSheet.shader`: one mesh of N unit quads, UV1.x = slot, a `_SlotLayoutTable` read with `Load` places each quad, per-instance values pick the slice, a negative variant collapses a quad | The working prototype of a fused shape set (quads only, 2D per view) |
| Per-instance data | Entities Graphics `[MaterialProperty]` → Hybrid Per Instance properties (`_ImageIndex` for slices, `_RegionTints*`). Textures are material-level on purpose: one material, one batch | `_ImageIndex` as is; new `_ShapeIndex` the same way |
| Custom BatchRendererGroup / GraphicsBuffer draws | None, except grass trampling | Not needed: stay on Entities Graphics |

## 2. Decided

- **AS-D1 The array editor lives in the Texture Packer** (owner): a third sidebar mode, `Images | Recipes | Arrays`.
- **AS-D2 A slice is a channel pack.** Each slice has its own four `PackChannel`s, edited in the existing graph.
  Resolution, colour space, compression and mips belong to the **array**, because every layer shares them.
- **AS-D3 The array declares what its channels mean** (a profile: Colour, DistanceFieldLayers,
  DistanceFieldTwoShapes, Data), written to `FlipbookAsset.readMode`. Colour art is compressed and sRGB; distance
  fields and data are linear and **uncompressed**, because block compression breaks packed channels.
- **AS-D4 Everything is referenced by name, baked to indices.** Slices, cuts and shapes have names. Reordering
  is allowed; dependents re-resolve on bake. A missing name is a validation error, never a silent index 0.
- **AS-D5 Many cuts per slice** (owner). A slice can be cut into any number of named meshes: automatically, one
  per alpha island, or drawn by hand. A rectangle is just a 4-point cut, so cuts replace the "regions" idea.
- **AS-D6 Assemblies switch between 2D and 3D** (owner). It is one asset and one pose per piece. 2D mode is the
  front view of that pose, edited as today. 3D mode shows the same pieces in an orbit viewport, with move and
  rotate handles on all three axes. Old assemblies open unchanged: their 3D extras are zero.
- **AS-D7 Fuse = one mesh per assembly view** (owner). However many cuts went in, the assembled result is
  **one mesh**. Packing is judged **per mesh**, not per piece: meshes with the same triangle count, texture array,
  material and shader share one draw.
- **AS-D8 Triangle-list topology makes "same count" enough.** A set's template mesh is T **unshared triangles**
  (3T vertices, index list 0..3T−1, with the vertex index in UV1.x). Any fused mesh fits as long as it has at most
  T triangles. The builder writes its triangles' corners into the table and pads the rest with zero-area triangles.
  - No shared index list has to match, so piece structure, cut kind and triangulation do not matter. Outline cuts
    are as safe as Hull.
  - The cost is no vertex sharing: about 3× the vertices of an indexed mesh, which is trivial at these sizes
    (a 60-triangle building is 180 vertices).
  - When two shapes come from assemblies with the same parts, the builder orders triangles by part, so a blend
    between them morphs piece to piece instead of scrambling.
- **AS-D9 Shape table = a texture read with `Load`, VAT addressing.** No compute buffers. It works in every pass,
  batches with the SRP Batcher, and reuses `ToolkitVatTexelUV`. The vertex index rides in **UV1.x** of the set's
  template mesh.
- **AS-D10 Culling bounds are the union of every shape in the set**, so an instance that changes shape is never
  culled wrongly.
- **AS-D11 Stay on Entities Graphics.** One material plus one template mesh is already one batch with
  per-instance properties. A custom BatchRendererGroup is out of scope unless AS0 measures a real reason.

## 3. Design

### 3.1 Array recipes (Texture Packer, Arrays mode)

- **Asset:** `TextureArrayRecipeAsset` (new; the single-texture recipe is untouched). It holds the array settings
  (resolution, profile, colour space, compression, mips, filter, wrap, output path) and an ordered list of
  `TextureArraySliceRecipe { stableId, name, PackChannel[4], sourceLayouts }`.
- **UI:**
  - The sidebar lists array recipes.
  - The middle column is the **slice list**: thumbnail, name, drag to reorder, rename in place, delete, duplicate.
  - The graph canvas edits the **selected slice's** channels, exactly as a single recipe today.
  - Dropping several images on the list makes one slice per image, with RGBA wired straight through.
- **Bake:**
  1. Compose each slice with `ComposePixels`, using the per-slice distance field when the profile asks.
  2. Stack the slices into the grid PNG and rewrite it in place, so the GUID is kept.
  3. **Write the importer's array settings on every bake**, because rows and columns change with the slice count.
  4. Write or refresh `<Array>_Flipbook.asset` with the slice names and `readMode`.
- Only Save writes the recipe; Bake writes the texture (the packer's existing rule).

### 3.2 Cuts per slice (Cutouts tab)

- A cutout over an array gets a **slice strip** (thumbnails) and a mode: **Union** (today's single shape) or
  **Cuts**.
- In Cuts mode each slice holds a list of named cuts:
  - **Find islands** runs `CutoutIslandFinder` on the selected slice (or every slice) and makes one cut per island
    (traced Outline by default, AS-Q3), using the same join distance and alpha threshold as the sheet batch.
  - **Draw** adds a cut by clicking points or dragging a rectangle.
  - A cut can be renamed, split or merged with another, have its vertex count set, and switch between Outline
    and Hull.
- Cuts are stored on the array's cutout asset, as a list of `{ name, slice name, kind, outline points, pivot }`.
  They are addressed as `slice/cut`, and appear in the Assemblies part picker.
- Each cut can still save as its own mesh (today's GUID-stable `CutoutMeshWriter` path) for anything that wants a
  plain mesh.

### 3.3 Assemblies in 2D and 3D (Assemblies tab)

- **Parts become cuts.** A part points at `slice/cut`, or at a whole slice (today's behaviour) as a 4-point cut.
- **Pose grows to 3D.** Today's centre, size, roll and drawing stay. New fields: `forward` (a real z offset in
  units, separate from the draw-order `depth`), `pitchDegrees` and `yawDegrees`. 2D mode edits x, y, roll and
  draw order; 3D mode edits all of it.
- **The 3D mode:**
  - A toggle in the canvas header, **2D | 3D**, which shows the same view.
  - The orbit camera rig from the Clip Editor.
  - Each piece drawn as its cut mesh with the slice texture.
  - Move and rotate handles on the selected piece, snapping to a grid and to 15° steps.
  - Pieces picked by clicking them in the viewport.
  - A ground grid and a 1-unit reference, so scale matches the game.
- Facings are unchanged: 3D mode poses whichever view is selected. A building or prop is a 1-facing assembly
  posed in 3D. A character keeps its facings (AS-Q6).
- **Fuse:** a button on the inspector, "Fuse into shape set…", picks or creates a `ShapeSetAsset` and adds or
  updates this view as a shape there.

### 3.4 Shape sets

- **Asset:** `ShapeSetAsset` (Authoring). It holds:
  - The source array and the triangle budget T. T is the largest shape's count, unless the owner sets it.
  - Per shape: name, source assembly and view (or source cut), its triangles' corners (posed position, UV,
    slice, normal and **part id**), and its bounds.
  - The baked outputs: the template mesh, the shape table texture and the union bounds.
- The set shows each shape's triangle count against T, so it is plain which shape is driving the budget.
- **Standalone shapes:** a single cut can also go straight into a set (a one-piece shape). That covers props with no
  assembly: rocks, pickups, a tree's growth stages.
- **Shape table texture** (RGBAFloat, linear, point filtering, no mips, no compression): three texels per corner
  per shape.
  - Texel 0 = position xyz plus the part id.
  - Texel 1 = uv xy and slice index.
  - Texel 2 = normal (pieces turn in 3D).
  - Rows follow the VAT layout with shape = frame. It is tiny: 3 × 100 corners × 32 shapes × 3 texels is about 29 k texels.
- **Template mesh:** 3T vertices with UV1.x = corner index and rest positions = shape 0. It has the trivial
  index list and `RenderBounds` = the union of all shapes.
- **Preview:** scrub through the shapes and blend between any two, in the 3D viewport. A broken shape shows here first.

### 3.5 Runtime

- **Shader:**
  - Node `Shaders/Nodes/ToolkitShapeSetFetch.hlsl` takes UV1.x, `_ShapeIndex`, `_ShapeIndexB` and `_ShapeBlend`.
    It returns position, normal, uv and slice.
  - Positions and normals lerp from A to B; the texture switches from A to B at halfway (AS-Q2).
  - It is wired into new graphs `ToolkitShapeSetUnlit` and `ToolkitShapeSetLit`, which sample `_MainTexArray` at
    the fetched slice plus `_ImageIndex` as a per-instance slice offset. An instance can then swap paint (a rusted
    variant, a team colour sheet) without changing shape.
  - The fetch runs in every pass (shadow, depth, motion vectors), so shapes cast correct shadows.
- **Components** (`[MaterialProperty]`, like `SpriteSliceProperty`): `ShapeIndexProperty` (`_ShapeIndex`) and
  `ShapeBlendProperty` (`_ShapeIndexB`, `_ShapeBlend`). They are **plain data that any system may write** (the
  request model): a building system writes "damaged", a clip writes a frame, a prop spawner writes a variant.
- **Authoring:** `ShapeSetRendererAuthoring { ShapeSetAsset set; string shapeName; }`. The baker assigns the set's
  template mesh and material, the union bounds, and the shape index resolved from the name. It gets
  `[BakingVersion]` from day one (no toolkit baker has one yet, so any toolkit change rebakes every subscene).
- **Shapes by name in code:** a baked blob per set (`ShapeSetLookup`) maps names to indices, so no system
  hard-codes an index.

### 3.6 Pieces stay animatable after fusing

Fusing does **not** freeze the pieces. Every corner keeps its **part id**, so three kinds of animation still run
inside the one draw:

| What moves | How | Existing machinery |
|---|---|---|
| **A piece moves on its own** (an arm swings, a door turns, a head bobs) | Each part id is a bone; the vertex shader applies that bone's per-instance transform | Merge groups and VAT bone flavour: pose rows (`_VatPoseRow`, `ToolkitVatBoneSkinPoseRow`), 64 bones a row, already one mesh and one draw |
| **A piece changes its drawing** (eyes blink, a mouth talks, a flame flickers) | A per-instance frame offset per part, added to that part's slice | PartSheet's `_SlotFramesA-D` pattern; flipbook tracks already key it |
| **The whole mesh changes shape** (damaged building, growth stages) | `_ShapeIndex` and the blend (3.5) | New in this spec |

Shapes and bones combine: the shape gives each piece its rest placement, and the bone moves it from there. A
character's walk cycle is therefore clips on bones, exactly as a merged rig today, while the body is one fused
mesh in one draw.

**Characters move in 3D** (owner 2026-12-15). Even though they are drawn 2D, pieces may move in depth during a
cycle: walking toward or away from the camera, an arm swinging forward of the body. Bones carry full 3D
transforms, so this needs nothing extra beyond 3D posing in the assembly and 3D keys in the clips. Facings stay
for the drawings that change with the view.

### 3.7 Shapes in animation clips

A **Shape track** in the Clip Editor keys shape name and blend over time, the way a Sprite track keys slices.
`ClipRegistryBuilder` bakes it, and a sampling system writes the two components. Examples: a door opening, a
tree growing, a smelter puffing. All of it stays in the same one draw as the still objects.

### 3.8 Draw families (the furthest version)

- **A family is one material plus one template mesh**, so everything in it is one draw (per camera, per pass).
  Two sets can merge into one family when they share an array: the merge raises T to the larger budget and stacks
  the tables.
- **The merge is a tool, not a default.** The Stats tab gets a **Draw families** report: per family, its draws,
  instances, vertices drawn, and vertices wasted on padding and collapsed pieces. A merge that wastes more than it
  saves shows red.
- Targets, in order:
  1. **Every camp building in one draw** (OS-D21).
  2. World props (trees, rocks, graves, trash heaps, salvage) in one draw per array.
  3. Decide whether `PartSheet.shader` characters fold in (AS-Q4).

## 4. Phases

Each phase leaves the toolkit shippable. UI phases follow `EditorStyleGuide.md`, with before and after captures at
the owner's docked size (873 × 475), per CLAUDE.md.

| Phase | Scope | Who | Done when |
|---|---|---|---|
| **AS0 Probe** | Hand-built template mesh, a hand-made shape table, the fetch node in a test graph, 1,000 instances with random `_ShapeIndex` | director (Unity) | Frame Debugger shows one batch; shapes correct in the shadow and depth passes; numbers in the build log |
| **AS1 Array recipes** | Asset, Arrays mode, slice list, per-slice graph, bake, importer every bake, `FlipbookAsset` beside it, docs | lead + workers | An array of 3 packed slices bakes, reorders and re-bakes with the GUID kept; EditMode tests for compose, stack order, rename |
| **AS2 Cuts per slice** | Slice strip, Union / Cuts mode, Find islands per slice, draw / rename / split / merge cuts, Hull and Outline, cut-to-mesh | lead + workers | One slice of 5 drawn parts becomes 5 named cuts; Union mode unchanged |
| **AS3 3D assemblies** | Parts from cuts, 3D pose fields, 2D/3D toggle, orbit viewport, handles, snapping, picking | lead + workers | A 1-facing assembly of 6 cuts posed in 3D reopens identical; old assemblies open unchanged in 2D |
| **AS4 Fuse + shape sets** | `ShapeSetAsset`, fuse from an assembly view, standalone cut shapes, triangle budget and padding, part ids, table and template bake, preview with blend | lead + workers | EditMode: padded triangles have zero area; tables round-trip; two assemblies with different cuts and piece counts fuse into one set |
| **AS5 Runtime** | Fetch node, Unlit/Lit graphs, components, authoring and baker, lookup blob, part-id bones through pose rows, per-part frame offsets, docs | lead; director checks in Play | A fused building swaps shape from a component write in Play; a fused character's arm swings on its bone in the same draw; shadows follow |
| **AS6 Shape track** | Clip Editor track, registry bake, sampling system | lead | A clip animates a door through 4 shapes |
| **AS7 Buildings in one draw** | Game side: CampCrate, Smelter and the Phase 3 buildings as 3D assemblies fused into one building set; the placement ghost draws from the same set | lead; director wires | Every placed building in the slice scene is one draw (Frame Debugger) |
| **AS8 Families + props** | Family merge tool, Stats tab report, world props moved to shape sets | lead; director measures | Report matches the Frame Debugger; prop draws down; numbers in the build log |
| **AS9 Workflow pass** (owner) | One final pass over the whole pipeline once it is built: walk it end to end twice, once as the owner in the editor and once as an agent from the docs. Draw slices, make the array recipe, cut, assemble in 3D, fuse, animate a part, place it in the game, read the Stats report. Fix every place the flow stops, asks the same thing twice, names a thing two ways, or needs a step only a code-reader would know | director + owner | Both walkthroughs reach a fused, animated object in Play with no detours; one user page `Documentation~/array-shapes.md` describes that path; leftover friction is listed in the build log |

AS1–AS4 are package-only and touch no scene, so they can run beside the Open World Slice phases. AS1 and AS2
can run in parallel (two leads). AS3 needs AS2's cuts. AS7 waits on ows1-build's catalog.

## 5. Owner answers (2026-12-15)

The owner said "I'm not 100% sure how all this works; I'm trusting you" and took the recommendations, so these
are settled. Revisit any of them after AS0 or the first fused building if the result looks wrong.

- **AS-Q1 → per mesh.** The assembled result is one mesh, and packing is per mesh (AS-D7, AS-D8). The
  triangle-list topology makes "same triangle count" the only rule.
- **AS-Q2 → the texture switches at halfway** during a blend (one sample).
- **AS-Q3 → traced Outline is the default cut.** Hull was recommended only for swap safety, and AS-D8 removed
  that risk. Outline is tighter, so there is less overdraw. Hull stays as an option, and a rectangle is a 4-point cut.
- **AS-Q4 → `PartSheet.shader` stays as it is for now.** AS8 decides from the Stats report whether characters fold in.
- **AS-Q5 → confirmed:** the Cutouts tab cuts meshes, and the Assemblies tab puts them together.
- **AS-Q6 → 3D for characters too.** Characters are edited in 3D and may move pieces in depth during walk cycles
  (3.6). Facings stay.
- **Owner question, answered in 3.6:** "pieces can't have their own animations if packed, right?" They can. Fusing
  keeps a part id per corner, so bones, per-piece drawings and whole-shape swaps all run inside the one draw.
- **AS2 follow-ups (owner, 2026-12-15).** Cuts are for 2.5D billboarded pieces: their job is easy UVs, correct size
  and trimming as much empty alpha as possible. So merging two cuts that don't touch makes **one cut with several
  shapes** (both eyes as one "Eyes" piece): one name, one mesh with separate islands, nothing filled between them.
  Never a hull. A cut whose slice is gone gets a "Move
  to this slice" action. The slice strip shows in Union mode too. The badges show vertices and triangles: for the
  union shape, the selected cut, or the slice's totals when no single cut is selected.

## 6. Build log

- 2026-12-15: spec drafted from the owner's request and two code inventories: Texture Packer and array pipeline;
  cutouts, VAT, merge groups, PartSheet and per-instance properties.
- 2026-12-15 (rev 2): owner added several cuts per slice and a 2D/3D assembly mode that fuses pieces into one mesh;
  regions folded into cuts; Cards kind folded into fused assemblies.
- 2026-12-15 (rev 3): owner answers. Packing is per fused mesh, so the topology became a triangle list (any mesh
  with at most T triangles fits). Pieces stay animatable through part ids (3.6). Characters are 3D too. Outline is
  the default cut. Owner asked for a final whole-workflow pass at the end (AS9).
- 2026-12-15: AS1 and AS2 started ahead of AS0, from a second session, in worktrees `as1-arrays` and `as2-cuts`
  (run spec `ArrayShapes_P1_Run.md`). No Unity in that run: offline gates only; EditMode runs and UI captures wait
  for the director at integration. AS0 stays with the director.
- 2026-12-15: AS1 code-complete on `spec/as1-arrays` (6 commits, 83adee62..0813a10c) and AS2 on `spec/as2-cuts`
  (5 commits, 49a84c3e..e1146032). Offline package gate and lint green on every wave. Not yet run in Unity: EditMode
  fixtures `TextureArrayRecipeTests`, `CutoutSliceCuts{,Lookup}Tests`, conformance suite, and the capture lists in the
  leads' reports. Each branch merges cleanly into main; together they conflict only on the two appended sections at
  the end of `Vault/Code/AnimationToolkit.md` (keep both).
- 2026-12-15: owner follow-ups on AS2 landed (several shapes per cut, Move to this slice, verts/tris badges). AS1 and
  AS2 merged as toolkit 0.78.0 (integration 26c6e05a), test fixes merged at 34f969ea, pushed with origin/main
  e3c517e2. Director ran DotsAnimationToolkit.Tests.EditMode: 995/995 pass, clean compile. Still open: UI captures of
  the Texture Packer Arrays mode and the Cutouts slice strip / Cuts mode, AS0, and three AS1 owner questions
  (double-click opens Arrays mode, hide Pack Output's distance-field toggle in Arrays mode, confirm on slice delete).
- 2026-12-15: owner answered the AS1 questions (double-click opens Arrays mode; arrays default to distance fields and
  Pack Output's toggle picks the profile; slice delete keeps its confirmation): toolkit 0.78.1.
- 2026-12-15: AS3 and AS4 code-complete in parallel (run spec `ArrayShapes_P2_Run.md`) on a contract the parent
  session wrote first: 3D pose fields, `cutAddress`, `SheetAssemblyPieceGeometry`, `SheetAssemblyFuseHook`. Offline
  gate and lint green combined; toolkit 0.79.0. Not yet run in Unity: EditMode fixtures `SheetAssemblyPieceGeometry`,
  `SheetAssembly3DMath`, `SheetAssembly3DPose`, `ShapeSetFuse`, `ShapeSetTable`, `ShapeSetBake`, and every capture.
- 2026-12-15: AS3 and AS4 merged and pushed as toolkit 0.79.0. Director ran DotsAnimationToolkit.Tests.EditMode:
  1022/1027, then 1027/1027 after fixes, clean console. No captures taken yet.
- 2026-12-15: AS5 code-complete on `spec/as5-runtime`, toolkit 0.80.0. Offline gate and lint pass, both graphs pass the
  graph validator. Three per-instance components instead of one, because `[MaterialProperty]` maps one property each.
- 2026-12-15: AS5 checked in Unity. EditMode 1031/1031. PlayMode 315/316: `BakingAnActor_ProducesTheSection52RootArchetype`
  fails because `028b6386` (2026-12-09) added `RigSlotRef` to actors without updating the test; not an AS5 fault. In Play,
  a component write swaps and blends a shape, a bone swings an arm, and shadows follow.
- 2026-12-15: **AS0 numbers** (no separate probe was built; measured on AS5). +1,000 plain objects mixing two shapes:
  total draw calls 20 to 26, set-pass 16 unchanged. +1,000 figures with their own bones: batcher draws 8 to 10, set-pass
  unchanged; CPU with 1,001 boned figures 0.46 ms to write poses, 0.49 ms to upload (mostly waiting on that job).
  Objects with moving parts are a second draw, because they are a different archetype. Draws per pass were not split out.
- 2026-12-15: Bugs found in Unity and fixed in AS5: a newly taken pose row at rest was never uploaded, so spawned figures
  drew as shards; the shape set preview grew on every repaint and hung the editor (on main since 0.79.0). The main AS1-AS5
  screens were then captured (not each drawing tool by hand), which also fixed the inspector layout, raw channel colours in the preview, lost 3D handles
  after a 2D selection, and clipped problem lines.
- Open, for AS9 or sooner: blending two separately traced cuts tears halfway, because corner N of one is not corner N of the other; it is clean
  between shapes that share a triangle order.
- 2026-12-15: owner decided: shapes snap between keys, with morph as a per-key option; choosing a cut keeps the art where
  it is (done in AS6); fix the old `RigSlotRef` test (done).
- 2026-12-15: **AS6 built** on `spec/as6-shape-track`, toolkit 0.81.0, clip registry schema 11. EditMode 1047/1047,
  PlayMode 321/321. In the Clips tab a door was keyed Shut, Ajar, Half, Open with one morph; the same clip, baked as an
  actor and played in OpenWorldSlice, drew all four shapes with their shadows and stayed open at the end. Not yet merged.
- 2026-12-15: found only by running Unity, after the offline gate passed: a `bool` in `ClipRegistryBlob` broke every clip
  lookup, and the bake read a `BlobArray.Length` before the blob was finished, so shape clips did nothing. Not covered:
  shapes in the cutscene preview.
- 2026-12-15: AS6 merged and pushed (`d9155513`). The owner approved starting AS7.
- 2026-12-15: **AS7 built and play-checked** on `spec/as7-buildings`, toolkit 0.82.0. Crate 10 triangles, smelter 20, wood
  store 20, ore store 24, scrap store 25, in one set. All five were placed in OpenWorldSlice through build mode; the Frame
  Debugger shows them as one ForwardLit draw of 5 instances (375 vertices) and one ShadowCaster draw in each of the three
  cascades they reach. The ghost draws the building's own shape in green or red, so the five `_Ghost` prefabs and the three
  store materials are gone. EditMode 1826/1827, PlayMode 765/770; the six failures are `GroundPlantSetTests.TryGetRow...`
  and five `PlayerRollTests`, all failing before AS7. Known look: stores are drawn full at 0/60, and the smelter's fire is
  drawn lit while idle. A fill level or a lit/unlit smelter is another shape in the set and a component write.
- 2026-12-15: AS7 merged and pushed (`f9a4bd67`).
- 2026-12-15: **AS8 built and play-checked** on `spec/as7-buildings`. Nine ground props, the battery and the burnt ruin joined
  the buildings' set (now `WorldCardSet`, 22 shapes, 25 triangles each). Stores show empty, part full and full; the smelter's
  fire goes cold when it stops. The merge tool moved two shapes between two throwaway sets and repointed a prefab.
- AS8 numbers, ten props in view in OpenWorldSlice, all passes, measured by moving them out of view: 16 extra draws, 88
  instances and 14,408 vertices as cubes and spheres; 8 draws, 40 instances and 2,984 vertices as cards. The 8 are two
  families in four passes: the shared set, and `BanditLootCrate`, whose dollhouse fade is one more instanced property. The
  Stats tab agreed (2 draws for 50 objects). These come from `UnityStats`: the Frame Debugger listed no events that session.
- Trees stay on their own card shader (wind, felling): one draw already for all trees of a kind.
- **AS-Q4 decided: `PartSheet.shader` characters do not fold in.** A crowd is already two families, the merged body and
  the head sheet, so folding saves at most one draw per pass at any crowd size, and needs one array for both. The player is
  the one worth merging: 31 parts, each with its own mesh, so up to 31 draws per pass.
- EditMode 1827/1828 (`GroundPlantSetTests.TryGetRow...`, known), PlayMode 792/792.
- Known look: in OpenWorldSlice each headstone stands between the camera and its grave, so the mound and the open hole are
  mostly hidden. That is where the scene puts them.
