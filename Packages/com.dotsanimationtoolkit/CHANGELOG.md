# Changelog




All notable changes to the DOTS Animation Toolkit are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Fixed
- Baking a saved shape set with a bigger shape than before drew that shape without its last triangles until the Editor
  restarted. The template mesh's graphics buffers now grow with it.

## [0.82.0] — Own colours on shape sets (Array Shapes AS7)

### Added
- **Own colours** on the Shape Set Renderer: a base, second and third colour for each object, so one distance field set
  can draw a wood store and an ore store in the same draw.
- `ShapeBaseColourProperty`, `ShapeSecondColourProperty` and `ShapeThirdColourProperty` change them from code.
- **Merge** on a Shape Set's inspector joins another set on the same array, after showing what the join costs in
  vertices, and points prefabs and clips at the kept set.
- **Draw families** on the Stats tab: draws, objects and padding for each shape set in the running world, also in the
  snapshot. `ShapeSetDrawApi` gives the same counts to your own tools.

## [0.81.0] — Shapes on the timeline (Array Shapes AS6)

### Added
- **Shape track.** Clips key which shape of its shape set a part draws, by name: a door shut, ajar, half and open. A
  shape holds and then snaps at the next key; **Morph To Next** on a key blends toward the next one instead. Copy and
  paste, retag, retarget, mirror, undo and the Actors preview all know the new track.
- The Clips and Actors previews draw a part that has a Shape Set Renderer with its real shape.
- `ShapeTrackSampler` samples shape tracks; `ShapeSetLookupApi.HashShapeName` and `TryFindShapeByHash` match names
  without comparing strings.
- **V43** (Warning): a shape key has no shape, or asks for one its shape set does not have.

### Changed
- Choosing or clearing a part's cut on the Assemblies tab leaves the art where it is in every view. Only the point it
  turns about changes.
- Clip registries bake with schema version 11, so every subscene with clips bakes again once.

## [0.80.0] — Shape sets draw at runtime (Array Shapes AS5)

### Added
- **Shape Set Renderer.** Puts one shape of a set on an object, picked by name. Every object using the set shares its
  mesh and material, so all of them are one draw.
- `ShapeIndexProperty`, `ShapeBlendTargetProperty` and `ShapeBlendProperty` change or blend the shape from code;
  `ShapeSetLookupApi` finds shapes and parts by name.
- **Moving parts.** A child transform can move one fused part, through the shared pose-row texture.
- `ToolkitShapeSetUnlit` and `ToolkitShapeSetLit` graphs, with the Shape Set Fetch and Slice Read Mode nodes.

### Changed
- Baking a set also makes its material and keeps the array, table and read mode on it current. A set baked before this
  version reports a stale bake until it is baked again, and needs its shapes fused again before parts can move.

### Fixed
- Selecting a shape set no longer hangs the editor: its preview grew taller on every repaint.
- The shape set inspector shows its status colours and button icons again, and its shape rows and preview controls fit
  an Inspector-width column.
- The shape set preview draws distance-field arrays with the baked material's tints, not the raw channels.
- Assemblies: a part selected in 2D keeps its handles when switching to 3D, the handles draw over the art, and a 3D
  problem line is no longer hidden behind the tool strip.
- Cutouts: a cut's problem wraps as a status line instead of spilling out of a badge.

## [0.79.0] — 3D assemblies and shape sets (Array Shapes AS3, AS4)

### Added
- **Assemblies in 3D.** A **2D | 3D** switch on the Assemblies canvas. 3D mode shows the same view in an orbit
  viewport with move (W) and rotate (E) handles, snapping to 0.05 units and 15° (Ctrl for free), and click to pick a
  piece. Poses gain `forward`, `pitchDegrees` and `yawDegrees`; old assemblies open unchanged in 2D.
- **Parts from cuts.** A part can be a named cut (`slice/cut`) of a cutout in Cuts mode; a cut that no longer
  resolves is a part problem, never slice 0.
- `SheetAssemblyPieceBuilder`: the one place a view's parts become 3D pieces; the viewport draws them and Fuse
  writes them, so what is posed is what is fused.
- **Shape sets.** `ShapeSetAsset` holds fused shapes that share one array and one triangle budget T. "Fuse into shape
  set…" on the Assemblies inspector and "Add to shape set…" on the Cutouts tab add shapes. Bake pads every shape to T
  with zero-area triangles and writes a template mesh (3T unshared vertices, corner index in UV1.x, union bounds) and
  a shape table (RGBAFloat, three texels per corner, VAT layout with shape = frame), both rewritten in place. The set's
  inspector lists each shape's triangles against T and previews a blend between any two shapes.

## [0.78.1] — Array recipes start as distance fields

### Changed
- A new array recipe starts on the **Distance field layers** profile (linear, uncompressed).
- In Arrays mode, Pack Output's distance-field toggle now switches the array's profile (on = Distance field
  layers, off = Colour) instead of being forced back.

### Added
- Double-clicking a `TextureArrayRecipeAsset` opens the Texture Packer tab in Arrays mode with it loaded.

## [0.78.0] — Array recipes in the Texture Packer, many cuts per slice (Array Shapes AS1, AS2)

### Added
- **Texture Packer: Arrays mode** (`Images | Recipes | Arrays`). A `TextureArrayRecipeAsset` holds the array's
  settings and an ordered list of slices; each slice has its own four channels, edited in the existing graph. The
  slice list reorders, renames, duplicates and deletes in place, and dropping images makes one slice each. Bake
  composes every slice, rewrites the grid PNG in place (GUID kept), writes the importer's array settings on every
  bake, and writes `<Array>_Flipbook.asset` beside it with the slice names. Names are unique and may not contain `/`.
- `FlipbookReadMode.Data`: linear, uncompressed data layers, previewed raw.
- **Cutouts: cuts per slice.** A cutout over an array has a slice strip and a **Union | Cuts** mode. In Cuts mode
  each slice holds named cuts: Find islands (one traced Outline per alpha island), drawn polygons and rectangles,
  rename, split, merge, Outline or Hull, and Save mesh per cut. Merging pieces that do not touch makes one cut with
  several shapes; nothing between them is filled. A cut whose slice is gone can be moved to another slice.
  `CutoutCutLookupApi` resolves `slice/cut` for the Assemblies tab.
- The asset bar shows vertices, triangles and % of quad for the union shape, the selected cut, or the slice total.

### Unchanged
- Union mode and every existing cutout asset behave as before (old assets gain the new fields at their defaults on
  their next save).

## [0.77.2] — A merged actor's stripped billboard node leaves the billboard list

### Fixed
- When a merged body hangs straight from its actor, the objects between them are stripped, and a billboard root
  on one of them pointed at an entity the game never gets. It did nothing at runtime, but live baking logged
  `PatchEntities ... guid-to-patch-to does not exist` for it on every bake pass. `MergedPieceStripBakingSystem`
  now drops those roots from the actor's `BillboardRootElement` buffer. Parts that named the root get the same
  fallback as before (`BillboardApi.TryGetFrame` returns false and the identity frame).

## [0.77.1] — A head no longer drops to the feet between sample ticks

### Fixed
- A part that follows a merged bone **and** has its own animated pose (a head on the neck) was only put on
  the bone on frames its body sampled. On the other frames it showed at its own local pose, at the actor's
  feet, which was visible on any actor at a lower animation detail level. It is now re-posed from the last
  sampled bone every visible frame. A follower with no pose of its own still steps only on the body's ticks.

## [0.77.0] — Layered tints per colour region (A117)

### Changed
- **A colour region is one texture with a tint mode.** *Texture Colours* draws what is painted in it.
  *Tinted Layers* reads the texture as three distance-field layers (R, G, B; A is the outline, 0.5 on the
  edge, 4 texels of spread) and gives each layer its own colour per character. The material's main colour
  is the tint over the whole body in both modes.
- The **Region Layers** shader node (`ToolkitRegionLayers`) replaces Region Colour. It takes the texture
  sample and returns colour and alpha.
- `RegionTintsAProperty` to `RegionTintsDProperty` (`_RegionTintsA` to `_RegionTintsD`) replace the three
  region colour components. Each holds a region's three layer colours, one float each (`PackedTintMath.Pack`),
  and the mode in `w`: 16 bytes more an instance than one flat colour a region.
- A sheet with layered textures must be imported with sRGB off and no compression.

## [0.76.0] — Colour regions in a merge group (A117)

### Added
- **Colour regions.** A merge group can name up to four colour regions (jacket, trousers, skin), each a list
  of its pieces. The whole group still bakes to one mesh and one draw; every vertex carries its region in
  `UV3.x`, and each region takes its own per-instance colour. A piece listed in no region belongs to the first.
- **Region Colour** shader node (`ToolkitRegionColour`): picks the colour for a vertex from the material's
  main colour (region A) and `_RegionColorB`, `_RegionColorC`, `_RegionColorD`. A mesh without the channel
  reads region A, so one graph draws both kinds.
- `RegionColourBProperty`, `RegionColourCProperty`, `RegionColourDProperty` on a group entity that has regions,
  and the baking-only `MergedGroupColourRegionAnchor` buffer naming one stripped piece per region, so a host
  baker can read which of its colours each region takes.
- **Merged body hangs from actor** on the Actor component. When ticked on a rig with one merged mesh, the
  mesh's entity is parented straight to the actor and the empty objects between them are not baked.

### Changed
- A rig with exactly one merged mesh no longer bakes a separate "Merged Root" entity. The mesh's entity is the
  root: `MergedRig.visualRoot` names it and bone followers are parented to it. A host that moved the old root
  moves this entity instead. Rigs with several merged meshes are unchanged.

## [0.75.0] — Slot frame tracks (A116)

### Added
- **Slot frame tracks.** A rig target's sprite track can now pick the frame of one numbered slot inside
  another part, so a part that only swaps drawings (eyes, mouth) needs no object and no entity of its own.
  Add `RigSlotTracksAuthoring` to the part that draws the slots and list which target animates which slot.
  One target may feed several slots (both eyes blink from one track); one slot takes one target.
- `SlotFramesAProperty` to `SlotFramesDProperty` (`_SlotFramesA` to `_SlotFramesD`): the frames reach the
  owning part's material as four per-instance vectors, slots 0 to 15.
- A sheet assembly part has **Animated by** (the rig target's name) and a **rest state** (shown while no
  clip picks another), so a host can write the routes at build without anyone typing a slot number.

### Changed
- A target routed to a slot must not also have its own part object; the bake reports it and keeps the object.

## [0.74.0] — Sheet assembly preview colours, lift and light

### Added
- `ISheetAssemblyHost.PreviewOptions`: the project names swatch rows and switches (skin colour, zombie) that
  show over the sheet canvas and change the preview only. **A host must now implement this property.**
- A part's **Lift** (how far it sits in front of the character's plane, per view) beside Turn, and
  **Shaded** / **Shadow** switches a part.
- `FlipbookAsset.readMode` (**Read as** on the Flipbooks tab): Colour, Distance field, or Two shapes. Thumbnails and the
  contact sheet draw a distance-field sheet as the shape it holds, and a host reads the mode instead of guessing.
- **Bake SDF** on the Flipbooks tab: a colour sheet, or images picked in the Images list, bake to a distance-field
  copy beside the source (`<name>Sdf`), from plain art or from packed masks, at full, half or quarter size. A baked
  sheet gets a flipbook with the source's layout, read as a distance field.
  The button opens a compare window first: one frame as drawn beside the same frame as a distance field at the
  chosen source kind and size, with nothing written until Bake is pressed.
- The Flipbooks tab is now **Textures**, with three lists in the order of work: Images (every image in the project),
  Textures (every array, plus images marked with Use as texture or baked here) and Flipbooks (flipbooks only; a texture
  becomes one with Make flipbook). An image opens in a large viewer; a texture shows its layers.
- The Cutouts sidebar reads Textures, Flipbooks, Cutouts. It lists what the Textures tab lists, so a raw image
  is cut only after it is marked as a texture.
- The Assemblies sidebar reads Cutouts, Assemblies: one list, where an assembly is posed for each view and drawn
  from a table. A cutout dragged onto it adds a part from the flipbook it was cut from. The older rig-built list
  shows only while a project still holds such assets.
- An assembly chooses how many views it has: 1, 2, 4, 6 or 8 (the Views row in its inspector). A view keeps its
  pose when the new count has the same direction.
- An assembly part can take a cutout as its **Shape**: the built mesh then carries the cutout's trimmed outline
  in place of a whole square, so empty corners are not drawn. A cutout dragged onto the canvas sets it.
- **Removed:** the older rig-built Cutout Assembly (asset, canvas, inspector, layered and merged writers). There is
  one assembly kind.
- Cutouts tab, **Bones**: place a chain of joints on a cutout and drag a bone to bend the art live. Save Mesh then
  writes a skinned mesh and a `_Bendable` prefab with the bone chain.
- Assemblies canvas: a click grabs the part whose **drawing** is under the pointer, not its empty square, and only
  the selected part shows a frame. **Flip** (X) mirrors the selected part; **All** (Shift+X) mirrors the whole view.
- Window review: the tab strip is split into stages by thin dividers and **Ragdoll** sits beside **Rigs**.
- Rigs tab: **Targets** and **Merge groups** each take the full column behind one switch, in place of two short lists.
- Texture Packer: a start hint while the canvas has no images, and a 256 px output preview.
- Fixes: garbled separators in the Materials preview hint, a clipped Space dropdown on Ragdoll, the Assemblies list
  inset, the Views row moved under the Parts header, a one-colour Bones icon, and the VAT Bake empty-state wording.
- A **State** strip for a part whose sheet has states (blink steps, mouth shapes): click one to preview it.

### Fixed
- The sheet canvas preview had no depth buffer, so parts drew in part order instead of by depth and the
  part list disagreed with the picture.
- Parts on one plane now list in the order they draw (the later part on top).
- Baking merge groups threw "Not allowed to access vertex data" once a non-readable piece mesh had been
  drawn in the Editor; the baker now reads such a mesh through a readable copy.

## [0.73.0] — Sheet assemblies on the Assemblies tab

### Added
- **Sheet assembly**, a second kind of assembly: a character part (a head) as quads over flipbooks, posed once
  a view. The Assemblies tab lists them under Sheets, shows a six-way view picker on the viewport, and lets a
  part be moved, sized and turned by dragging. A view can be copied from another or be a mirror of the
  opposite side.
- `ISheetAssemblyHost`: the project registers a preview renderer and a builder, so the canvas draws the
  character with the project's own shader. Without a host the canvas shows plain thumbnails.
- The list can fold away from a rail button to give the canvas the room.

## [0.72.0] — Sheet layout on the Flipbooks tab

### Added
- A flipbook can say how its layers repeat: `FlipbookAsset.drawingsPerLook`, `statesPerLook` and `drawingNames`
  (for example a hair sheet of 16 looks, each drawn Front, Angled, Side, Back). Set them on the Flipbooks tab in the
  row above the frame list; Save keeps them, for an imported array too.
- The contact sheet groups thumbnails into one band a look, keeps a state's drawings on one line and captions each
  thumbnail with its drawing name. A count that does not divide the sheet shows a warning badge and a short last band.
  Hovering a frame reads "Look 3 · Side" instead of a layer number.

### Changed
- Flipbooks tab: the Import settings card folds (folded by default, remembered), the frame list starts narrower so
  the contact sheet gets the width, and the header badge shows the layer size only (the frame count is in the list
  header).

## [0.71.0] — Cheaper sampling for merged citizens

### Changed
- Parts that ride a merged bone (a head on a merged neck) now share one sample of that bone per actor, taken on the
  actor's own sample ticks (SampleSettings rate, phase and AnimLod), so at a reduced sample rate they step on the
  same frames as the merged body instead of every frame. At the default rate nothing changes on screen. An actor on
  a ragdoll pose row, or with its ragdoll on, keeps the old every-frame path. A follower of a hidden actor
  (AnimVisible off) holds still. New data: `FollowedBonePose` buffer and `FollowedBoneSampleState` on the actor,
  `SocketFollow.followedBoneSlot` (-1 = sample directly). Rebake subscenes that hold merged actors.
- VAT material properties (`VatFrameAProperty`, `VatFrameBProperty`, `VatBlendProperty`) are written only when their
  value changes, so off-tick frames no longer mark VAT chunks changed. Values written are identical to before.
- Ragdoll revive and release no longer write `RagdollState` on standing actors every frame, so their chunks keep
  their change version.

## [0.70.0] — Merge groups, merged ragdolls and recorded deaths

### Added
- **Merge groups.** Pieces of a cutout character that share a material can be merged into one mesh on one entity,
  moved by a baked bone texture instead of being sampled part by part. Make groups in the Rigs tab's new
  **Merge groups** section (Suggest groups, Add group, Add piece, or pick pieces in the preview) and bake them from
  the Bake tab's **Merge Groups** card. See `Documentation~/merged-groups.md`.
- **A merged actor ragdolls without splitting up.** Each ragdoll body writes one bone into a row of a shared
  pose-row texture, and the first ragdoll frame matches the frame before it. Parts that hang off a merged bone
  (a head on a merged neck) follow through the fall.
- **Ragdolls switch off.** `RagdollConfig.maxAwakeSeconds` (default 4) freezes a ragdoll that is still awake: the
  solver, probes and pose rewrite skip it until `RagdollActor` is switched off. A merged corpse at rest holds its
  row and costs almost nothing.
- **Recorded deaths.** The Bake tab's **Deaths** card drops the character through its own ragdoll and writes each
  fall as a clip (`Death_<direction>_<variant>`), for deaths beyond the number of live ragdolls a game can afford.
- **`LoopMode.Hold`**: play once and stay active on the last frame. `Once` still ends its layer.

### Changed
- The three ragdoll buffers no longer reserve chunk space (`InternalBufferCapacity(0)`), which took 5.5 KB off
  every ragdoll actor's archetype.
- The physics contact probe ignores the colliders of ragdoll actors, so a unit's own collider no longer shoves
  its ragdoll bodies.

### Known limits
- A merge group draws one layer of the actor profile (its VAT driving layer). A clip on another layer does not
  move merged pieces.
- The Bake tab's preview does not play merge groups yet.
- Recorded deaths come from the 2D ragdoll and fall left or right only.
- A merged mesh ignores a source mesh's submesh base vertex.

## [0.69.0] — Distance-field baking in the Texture Packer

### Added
- **The Pack Output node can bake a signed distance field.** Turn **Distance field** on and every wired channel is
  written as its own field (0.5 is the edge, four texels of spread) instead of a plain mask. Flat vector art with
  hard edges stays sharp at any zoom from a texture half the size or smaller. **Cells** sets the flipbook grid so
  the field never bleeds from one cell into the next; **Source scale** (1x, 2x, 4x) says how much larger the source
  art is than the baked field. The node's footer shows the resulting cell size and warns when a cell is under
  32 px or the size does not divide evenly by the cells. The preview shows the sharpened result, not the grey field.
- A new distance-field output is imported linear, Bilinear, with mips, clamped and high-quality compressed. As
  before, import settings are only stamped the first time the file is created.
- Recipes save the three new settings. Existing recipes load with the feature off and bake exactly as before.
- The bake fits each field to the way the GPU reads it back (bilinear), so corners and points stay close to the
  source art instead of rounding off. Edges land within about half a source pixel at half resolution.
- **Compression moves the edges.** A sheet that packs several shapes into one texture and is block-compressed can
  shift an edge by a texel where two channels' edges run close together. If a shape looks off, set the baked
  texture's Compression to None before raising its size.

### Fixed
- The first recipe opened in a session now keeps its saved size. Loading it used to replace the size with the largest
  source's, which went unnoticed while recipes baked at source size and broke any recipe that bakes smaller.

## [0.68.1] — Assemblies sidebar modes

### Changed
- The Assemblies tab's sidebar switches between **Assemblies | Cutouts** like the Cutouts tab's sidebar, instead of
  stacking both lists. Open an assembly in Assemblies mode, then switch to Cutouts and drag pieces onto the canvas.

## [0.68.0] — Assemblies get their own tab

### Changed
- **Assemblies is its own tab**, between Cutouts and Rigs, with its own drawn glyph. The sidebar lists assemblies
  (+ to create, double-click or right-click to rename or delete) above the cutouts to drag onto the canvas; the
  canvas and the Layered | Merged inspector work as before. The Cutouts tab loses its Assemble rail toggle and
  its Assemblies section and only cuts. A new assembly starts with the last mesh folder as its output folder.

### Fixed
- Re-cutting a sheet blanked the name of every piece it re-saved in place (an unnamed template was copied over the
  asset); a Merged rebuild did the same to its mesh.

## [0.67.1] — Sheet pieces follow their real shape

### Fixed
- **Cut N pieces cut badly on a packed atlas.** Each piece was fitted with an 8-point convex hull, which on a tree
  is a blob that swallows its neighbours' art (and the mesh samples the shared sheet, so that art showed). Pieces
  now get a traced concave outline of their own silhouette, closed first so a few points wrap spiky foliage
  instead of slicing through it, from a mask holding only that piece's island. Default budget 24 points.
- **Two trees became one piece.** Find pieces defaulted to Threshold 0.1, where soft anti-aliased edges join
  neighbouring art; it now defaults to 0.5, and Cut N uses the same threshold Find pieces used.
- Fit to art on an opened sheet piece uses the same traced outline.

## [0.67.0] — Cutout sheets: many pieces from one atlas, sheet flipbooks, rotation, assemblies

### Added
- **Sheets in the Cutouts tab.** Open an atlas image and **Find pieces**: islands are found by alpha (Threshold,
  Join, Min size) and outlined on the canvas, grey for stills and one colour per suggested flipbook. Islands of
  matching size on a row or grid pitch are suggested as one flipbook; click, Shift-click or rubber-band to select,
  then **Group**, **Split** or **Merge**. **Cut N pieces** writes one `CutoutAsset` + `Mesh` per still and per
  flipbook into `<Folder>/<Sheet>/`, re-saved in place by name (GUIDs kept). The origin preset defaults to bottom
  centre; **Prefab per still** optionally writes a MeshFilter/MeshRenderer prefab for each still.
- **Sheet flipbooks stay on the sheet.** A flipbook cut from a sheet carries its first cell's sheet UVs and plays
  through the existing AtlasRect path; no texture array, no runtime or shader change. The new `SheetFlipbookAsset`
  (Authoring) holds the cells; in the Clip Editor an AtlasRect track accepts it in the Flipbook field and its
  frame popup writes the key's atlas rect by frame name.
- **Rotation.** Rotation (°) in the Origin card with ⟲90 / ⟳90, and a ring around the origin in Object mode that
  snaps to 90° (Ctrl for a free angle). The rotation is baked into the mesh's vertices; the transform stays at
  identity. The canvas draws the art rotated, so what you see is what bakes.
- **Assemble mode** (rail toggle beside Edit) with an **Assemblies** section in the sidebar. Drag cutouts onto the
  canvas, move and rotate them, `[` / `]` for draw order, drag one origin onto another piece to parent it.
  **Build prefab** writes either a **Layered** set (a prefab with one node per piece plus a `RigAsset`: Quad for
  stills, FlipbookPlane for sheet flipbooks; draw order becomes a 0.001-unit z offset) or a **Merged** mesh (one
  skinned mesh, one bone per piece weighted 100%, a `RigAsset` with a VatMesh target, ready for the VAT Bake tab).
  The material is picked, never authored. Merged takes still pieces only and names any sheet flipbook it refuses:
  a separate part cannot follow a VAT bone at runtime, so animated faces belong in a Layered set.

### Fixed
- A fitted outline can no longer end up outside its frame: the second edge-removal pass could push a corner a few
  pixels out, which put mesh UVs outside a sheet piece's rect.

## [0.66.0] — Materials tab: a per-part input check

### Changed
- **The Materials tab checks each rig part against what its animations drive.** For the shared Rig and Clip Set
  it lists every part with ✓ / ✗: a slice sprite track needs `_ImageIndex` and `_MainTexArray`, an atlas sprite
  track `_AtlasFrame`, a VAT track or VAT source `_VatFrameA/B`, `_VatBlend`, `_VatBoneTex` and `_VatTexelParams`.
  The selected part shows each input with the clips that ask for it, its materials, shaders and GPU instancing,
  and warnings (no texture array, VAT not baked). Wiring the inputs stays in the shader; the tab never edits a
  material. Columns: Parts | Preview | Part.
- **3D preview of the rig** in the middle column: parts missing inputs are washed red over their art, the selected
  part is boxed, billboarding is off. The camera is sized to the rig; left-drag orbits, right-drag + WASD/QE
  flies, middle-drag pans, **Return** (or F) frames it again.
- The bar's per-target **Create and assign** (0.49.0) is gone; the tab no longer creates materials.

### Added
- **VAT Bake writes the bone texture onto each baked part's material** (`_VatBoneTex`, `_VatTexelParams`) when its
  shader declares them, one report line per part. It never swaps a shader; a material shared by two baked parts is
  refused and named; a vertex-flavour bake leaves materials alone.
- shader-contract.md: "Your own shader" — which properties each kind of track needs.

## [0.65.0] — Cutouts from images

### Added
- **Images** in the Cutouts sidebar (Cutouts | Flipbooks | Images): start a cutout from any texture — a single image
  or a whole atlas sheet. It is a one-frame source spanning the whole texture, so the frame stepper and All frames
  hide; Fit to art, overhangs and Save work as for flipbooks.

### Changed
- Fit to art and Clear edges moved from the Shape card's header to a row under Padding.
- Tab order: Materials now follows Cutouts, then Rigs, then Clip Sets (ids unchanged).

### Fixed
- Every segmented control had a wider inset on its right end than its left (the last segment kept the 2px gap
  meant for between segments, doubling the track's padding); both ends now match.

## [0.64.0] — Cutouts: object and edit modes

### Changed
- **The Cutouts grid is a fixed ruler.** The art has a Location on it: drag the art to move it, drag a frame corner
  to scale it (Pixels / unit, opposite corner held), and drag the origin to move only the pivot — it can sit anywhere,
  and **Zero** puts it back on grid centre, carrying the art. The saved mesh's (0,0,0) is still the origin.
- **Edit mesh** (rail toggle or Tab) shows the triangle wireframe with a **Vertex | Edge** switch (1 / 2): move, add
  (double-click) and delete outline vertices, or drag from vertex to vertex to draw the edges the triangles must
  follow. Invalid edges are refused with the reason in the footer; edges a later edit invalidates are ignored with a
  warning. Fit to art clears drawn edges; the Shape card counts them and has Clear edges.
- Output has a **Name** above the Folder: the mesh is `<Name>.asset`, the cutout `<Name>_Cutout.asset`. Renaming a
  saved cutout moves its mesh asset on Save, keeping the GUID.

## [0.63.0] — Cutouts tab

### Added
- **Cutouts tab** (after Flipbooks): draw a flat mesh tight around a flipbook's art instead of rendering it on a
  full quad, so transparent pixels stop costing a fragment sample and a discard in every pass. Pick a flipbook (or a
  saved cutout), flip through its frames over a world-unit grid, size the art against a reference image with
  Pixels / unit, then drag, insert and delete outline vertices — or press **Fit to art** for a padded convex outline
  over every frame within a vertex budget — place the origin on the joint, choose −Z/+Z facing with flat or rounded
  normals, and **Save Mesh**. The asset bar shows the vertex count and the area as a percentage of the quad; the
  footer names any frame whose art pokes outside the shape. UVs come from position, so one mesh fits every slice.
- `CutoutAsset` (editor-only) keeps the flipbook, pixels per unit, outline, origin, facing, normals and reference
  placement; reopening it restores the session, and saving again rewrites the same Mesh asset (GUID kept).
- Drawn **Cutouts** tab glyph. User guide: `Documentation~/cutouts.md`.

## [0.62.0] — Empty lists and empty previews

### Changed
- **Breaking, source only:** `PlaybackApi`'s `EnabledRefRW<AnimationCommandPending>` parameter is renamed
  `commandPendingEnabled` → `animationCommandPendingEnabled` on all seven methods, matching the project's
  component-plus-`Enabled` naming rule. Callers passing it positionally — which is every normal call — are
  unaffected; only a named argument (`commandPendingEnabled:`) needs updating.
- **An empty list keeps its list tone and offers the action that fills it** — title, one line of why, and a
  button (New Profile, New Clip Set, New Rig, New Flipbook, New Recipe, New Event Key, New Clip, Add Body), or a
  file picker where the list is an import (Import Image on Texture Packer's Images, Add Image on Flipbook frames).
- **Empty previews still show their 3D stage**: Actor Profiles and the Clip Editor draw the grid behind the
  empty-state card instead of a blank panel.
- Actor Profiles' Clip Set and Rig pickers use the shared asset-bar field, spaced like VAT Bake's; the Layers and
  Flipbook Frames headers use the window grey like every other column.
- Add Event wears the outlined style of Snap and Auto Key; Health's first fix button no longer touches "How to fix";
  Ragdoll's search sits 4px under its header.

### Fixed
- A grey strip between the Cutscenes viewport and inspector (the viewport's list-surface pull-back overhung its column).

## [0.61.0] — Consistency pass 3

Every tab, against the owner's circled captures (A109): one button height, one header-action idiom, and no
greyed-out control without a reason.

### Changed
- **Primary buttons are 24px**, the same height as the buttons beside them (Bake, Scan project, Open in Clip
  Editor, Create and assign, New).
- **Pane-header actions are boxed icon squares** on every tab — New, Refresh, Hide, Save, +, trash, Edit, link —
  24×24 with a tooltip; delete squares carry a red glyph. The Clip Editor's left pane included.
- **Destructive word buttons are outlined** with red text instead of a borderless red word (Clear, Remove,
  Remove Slot, Health's Delete).
- 8px under every detail header and asset bar; status badges and their buttons share one centred row.
- Cutscene cast: Add Actor and Add Prop are a figure and a cube; the stage status sits under the header.
- Ragdoll: the pose source is a Rest / Clip segmented control beside the ground control.
- Retarget: column captions sit in their own row, aligned with the cells.
- Validation placeholders ("No profile", "No clip set") are neutral badges; the count badges open Health.
- VAT Bake disables Bake while a source problem stands, and the badge and footer say what it is.

### Added
- **Flipbooks: imported arrays can be set up.** Import settings write to the array's importer, and **Make
  editable** copies every layer out as a PNG frame into a new flipbook that can be reordered, renamed, trimmed
  and baked. The source array is never touched.
- A disabled control's tooltip says why it is disabled.
- Events: a hint on Int value names — one key per kind of event, the int param picks the variant.

### Fixed
- Clipped footers, headers and segmented controls on Events, VAT Bake, Flipbooks, Health and Cutscenes.
- Actor inspector: Blend In, hidden while "use clip default" was on, never came back when it was turned off.
- Rigs: the target summary was a half-sentence.

## [0.60.0] — Timeline tabs pass

The Clip Editor, Actor Profiles and Cutscenes tabs, to the approved editor style guide (A107).

### Changed
- **Actor Profiles has a real asset bar.** The Clip Set and Rig fields no longer sit stacked above the Profiles
  list; they run across the tab in one 36px row, and all four column headers now land on a single baseline.
- **Animation rows are hover play.** A row shows its name and one play icon that appears on hover and while that
  animation plays. Stop lives in the preview transport, and an animation's speed moved to an Animation card in the
  Actor Inspector. A layer header carries its eye toggle, live dot, name, default-animation dropdown and a ghost
  trash.
- The Actor Inspector groups into Profile and Clip Sets cards over an aligned label column.
- The preview's validation chip is an outline badge, and the direction row no longer repeats the resolved
  direction when it matches the pick.
- The preview's "no actor" message is a designed empty state on its own surface instead of text drawn over a live
  actor render.
- Clip Editor: pane-header actions are ghost icon buttons with tooltips and Delete disables without a selection;
  Attachment Points is a card with a header action; All / Selected is one segmented control.
- Cutscenes: the Cast pane's actions are ghost icon buttons over a designed empty state, the inspector has a real
  empty state with its own New Cutscene action, and the four icon+word buttons A108 left behind now carry their
  intended variants.

### Fixed
- The Cutscenes viewport's empty message no longer sits at low contrast over the darkened scene render.

## [0.59.0] — Preview tabs pass

Retarget, VAT Bake, Capture, Ragdoll, Stats and Health, to the approved editor style guide (A106).

### Changed
- **Every preview tab shares one frame:** a 36px asset bar with the primary action at its right, 32px pane headers
  on one baseline, a viewport with the standard rail and a centred empty state, one transport row, one footer.
- **VAT Bake:** Bake moved to the asset bar; Settings and Output are cards of property rows; "Fallback Samples /
  Second" is now "Sample rate" with the full name in its tooltip; Output Folder gained a picker; the bake warning
  moved to the footer behind an Issue badge; and an unbaked preview shows "Nothing baked yet" with the transport
  and clip picker hidden until a texture set exists.
- **Capture:** the Capture action moved to the asset bar, Width and Height joined into one Size row, and the
  Background and Format radio groups became segmented controls with the Colour field shown only when it applies.
- **Ragdoll**, judged against the style guide's reference image: the add-body dropdown is gone in favour of a
  header action, a search field sits under the Bodies header, rows carry muted meta, the viewport controls
  collapsed into one toolbar, damping labels shortened with tooltips, and the clip-set notice reads as a footer
  status line with a warning dot.
- **Health:** the severity counts are a filter rather than three buttons, a finding's code is a meta badge instead
  of part of its title, Affected entries are flat rows, the severity is a badge, and Scan project moved right.
- **Stats** shows its cards at rest with muted values out of Play mode, draws the sparkline's baseline at rest, and
  disables Snapshot until Play.

### Fixed
- **Pane headers now share one baseline.** `.toolkit-pane-header` carried no height at all, so a header was only as
  tall as its content and a column with an extra action grew taller than its neighbours — three `MakePaneHeader`
  calls produced three different heights on the Ragdoll tab. The shared rule now sets `min-height: 32px`.
- The H06 health message no longer repeats itself ("…is unbaked: Not baked: …"), pinned by a new fixture.

## [0.58.0] — Asset tabs pass

Texture Packer, Flipbooks, Clip Sets, Rigs, Materials and Events, to the approved editor style guide (A105).

### Changed
- **Texture Packer never requires a recipe.** The tab opens on a working unsaved setup with the Pack Output node
  centred, the header reads "Unsaved setup", Bake in the asset bar bakes that setup directly, and Save as recipe is
  an optional secondary action. An open recipe shows its name and a modified badge when the graph differs.
- The Pack Output node lost its duplicate Bake button and its saturated violet header in favour of neutral card
  chrome with a status badge.
- **Rigs:** ticked target rows carry Kind and Tag chips, the Target card gained a Faces direction row, the Targets
  header carries a count badge, and the targets list takes the darker surface tone so the column reads as two tones.
- **Clip Sets:** Name and Folder are property rows on one label column, the ticked count sits beside its toggle in
  the card header, and the undo hint moved to the status footer.
- **Materials:** the inspector splits into Shader, Usage and Contract cards, and no longer states twice that no rig
  target uses a material.
- **Flipbooks:** the header reads as a detail title with a meta badge, frame rows keep the index in the tooltip, and
  Zoom moved into the frames toolbar with its hint in the footer.
- **Events:** empty panes are designed empty states with their action wired, the key footer reads as badges rather
  than a wrapping sentence, and a key's meta reads number first.

### Added
- `ClipRowFolderResolver`, extracted so the rule deciding when a clip row shows its folder is testable, with a
  fixture that fails when the rule is reverted.

## [0.57.0] — Chrome consistency pass 2

### Added
- `ToolkitChrome.MakeSecondaryAction`, `MakeGhostAction` and `MakeDestructiveAction`, mirroring `MakePrimaryAction`.
- `ToolkitGlyphs`: fifteen drawn tab glyphs on one optical grid at one stroke weight — Rigs is a bone, Ragdoll is a
  body — replacing Unity's built-in asset icons in the compact tab strip, which were multi-hue and read as the same
  smudge at 16px. A glyph whose shape does not resolve still falls back to its word.

### Changed
- Actor Profiles' layers column and the Actor Inspector inset their cards 12px from the column's edges, inside the
  dark list surface, so the surface still reaches the column edge.
- `ToolkitIcons.MakeIconTextButton` applies the Secondary variant unless the caller names one, so a call site that
  names none can no longer produce an unstyled control. Icon-only buttons in toolbars and rails read as ghosts, with
  the shared 5px radius. A run of header actions now shares one height — 28px when it carries the tab's primary,
  24px otherwise — so a tall primary no longer sits beside a short square neighbour.
- A button's glyph is tinted to the colour its own control resolved, which is what makes a dark glyph legible on the
  light primary fill — measured at 15:1. The six call sites whose editor icon was multi-hue (four Bake buttons, both
  Ragdoll preview toggles) now use drawn glyphs, because a tint multiplies and can never desaturate. Each glyph's ink
  is centred in its 28px tab to the pixel.

### Fixed
- A compact tab's glyph sat left of centre, because hiding only the toggle's word left its input holding
  `flex-grow: 1` and eating the rest of a 28px tab.
- The Health tab stayed 104px wide in compact mode — its `flex-basis`, which reserves room for the issue count in
  word mode, beat the compact width rule — so the strip ended in a gap.
- The glyph on the light primary fill blended into it. The stylesheet had carried a
  `-unity-background-image-tint-color` rule for exactly this since 0.52.0, and it never did anything: a
  `UnityEngine.UIElements.Image` draws `image` as content, and that property only tints a *background-image*.

## [0.56.0] — Style foundation

The shared layer every Clip Editor tab draws from, built to the owner-approved editor style guide
(`Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`).

### Added
- `Editor/ClipEditor/Shared/ToolkitTokens.uss` and `Editor/ClipEditor/Shared/ToolkitComponents.uss`, loaded after the
  window sheet by both `ClipEditorWindow` and `VatBakeWindow`. The tokens alias Unity's theme variables
  (`--unity-colors-*`), so the light skin follows without a second palette.
- `ToolkitChrome` builders: `MakeSegmentedControl`, `SetSegmentedSelection`, `StyleButton` with
  `ToolkitButtonVariant`, `MakeCard`, `MakeBadge`, `MakeEmptyState`, `MakePropertyRow` and `AddToolkitStyleSheets`.
  `ToolkitStatusTone` gains `Ok`.
- `Editor/ClipEditor/Preview/PreviewSurfaceMaterialResolver.cs`, a neutral grey preview material from the first
  available pipeline shader (URP Unlit, then URP Lit, then Sprites/Default).
- `PreviewSurfaceMaterialResolverTests`, and `Conformance_J`: the component sheet draws only from tokens and the
  11/12/13/16px type scale, the token sheet defines every token name, and the window sheet's colour-literal and
  off-scale font-size counts are a shrink-only ratchet.

### Changed
- The window tab strip is a tab list: a muted track with a raised active pill, and tabs tall enough for their own
  descenders, so "Rigs" no longer reads as "Rias".
- In-pane modes (Flipbooks \| Images, Images \| Recipes) are a segmented control, so navigation and modes no longer
  look alike.
- The primary button is a light neutral fill with secondary, ghost and destructive variants and a 40% disabled
  state; Unity's blue is now selection and focus only.
- Catalog and slot rows are flat 22px lines, name left and muted meta right, with the full name and path in the
  tooltip instead of a truncated second line.
- Preview proxy quads and socket markers draw the neutral material instead of the built-in Standard material, which
  URP renders magenta. Whoever creates such a material destroys it.
- The window stylesheet drops the rules the shared layer supersedes: 151 → 139 colour literals and 5 → 0 font sizes
  off the type scale.

## [0.55.0] — Unified authoring and VAT preview

### Added
- Clip Editor viewport: **Baked VAT** rail toggle (off by default, available only while the open clip set has a VAT texture set). Draws each baked VAT part from its textures at the playhead, at the skeleton root, in place of the live skinned mesh; turning it off restores the skinned meshes.
- **VAT binding** inspector component (`VatBindingComponentElement`, `ClipComponentKind.VatBinding`) on every node the bake resolves as a VAT part: Source clip and Loop safe, with a length-mismatch line. Writes the part's `vatTracks` row, or `vatSource` for a one-mesh rig; clearing Source removes the binding.
- Timeline: read-only imported-clip rows (one per animated node, hollow dimmed keys) for `vatSource` and every `vatTracks` source, placed by the clip's duration; keys past the duration are counted in the tooltip. They hide under a focus selection and count toward "track(s) hidden".
- VAT Bake preview plays every baked part, lists clips by name, and gains **VAT parts** and **Other parts** rail toggles (both on by default) beside Ghost; Other parts poses quads and flipbooks from the clip set on the source copy's real nodes, in local space.
- `RegistryTargetPoser`: the preview registry build and per-target pose loop shared by the Clip Editor and the VAT Bake preview. `VatPreviewFrameResolver` mirrors the runtime VAT frame rule for editor previews.
- `ToolkitIcons.VatPartsGlyph` and `ToolkitIcons.CutoutPartsGlyph`.

### Changed
- A rig with no targets now builds a preview registry like any other; the "declares no targets" status is gone. When nothing in the set keys bones or names a VAT source the status line says so, as information.
- `VatPreviewElement.Show` takes the rig as its third parameter.

### Verified
- Driven on the stage 2026-09-15 with in-memory assets only: a zero-target rig previews a bone-track clip (three scrub times, three poses); Baked VAT renders three distinct frames and restores the skinned mesh when turned off; the VAT Bake preview's four toggle states render four distinct images without moving the playhead; a VAT binding survives a reload from disk as one `vatTracks` row.

## [0.54.0] — Release readiness

### Changed
- **Conformance_A is green.** The Editor assembly's `Unity.RenderPipelines.Universal.Runtime` reference (used by the cutscene viewport and capture source; `package.json` has always depended on URP) is now in the expected reference list and the architecture record. A package EditMode run has no standing failure, so any red conformance test is real.
- `package.json` description: the "remaining before 1.0" sentence is replaced by the release checks below.

### Added
- **`SamplesCompileConformanceTests`.** `Samples~` is excluded from Unity compilation, so the suite now checks on disk that every sample has exactly one asmdef referencing only assemblies the package defines or references, and that every sample `using` directive resolves in the assemblies its asmdef references (package namespaces matched exactly).
- getting-started gains **Importing into another project**: the `file:` and git `?path=` manifest forms, the URP pipeline-asset requirement, and the Camera Sync sample.
- `README.md` gains a **Verified** section; its sample list now names all four shipped samples.

### Verified
- Release checks run 2026-09-15 on Unity 6000.5.0f1: all four samples compiled as copied assemblies with zero errors; a Windows64 development player build of the host game finished with zero errors; a clean project referencing the package by `file:` path resolved its dependencies and compiled Runtime, Authoring and Editor with zero errors.

## [0.53.1] — Ragdoll after Actor Profiles

### Changed
- **Ragdoll** now sits right after **Actor Profiles** in the Clip Editor's tab strip, ahead of Cutscenes and Capture. `ClipEditorTab` declarations follow the strip; every tab number is unchanged, so a docked or reloaded window keeps its active tab.

## [0.53.0] — Stats tab

### Added
- **Stats tab**, after Ragdoll in the Clip Editor's tab strip: in Play mode it reads the default world four times a second and shows what the toolkit is doing and costing. **Actors**: actors, playback layers, actors ragdolling, cutscene players, and a LOD 0–3 histogram (every actor bucketed; past 100,000 actors a 1,024-actor sample, marked "sampled"). **Events / frame**: a 15-second sparkline with now and peak, actors with pending events, actors with an event window open. **VAT**: parts bound, distinct textures and their runtime memory. **Timing (ms)**: the toolkit's system group and its Binding, Logic, Presentation and Ragdoll groups, read from the systems' own profiler markers, so the Profiler window does not need to be open. **Snapshot** copies the same numbers as a Markdown table, with the package version, time and world, to the clipboard. In Edit mode every value is a dash.
- `ToolkitStatsCollector`, `ToolkitStatsSample`, `SparklineElement`, `StatsSnapshotFormatting` and `StatsPanel` in `Editor/Stats/`. Documentation: `stats-tab.md`.

### Changed
- Nothing in the runtime: the tab only reads, and adds no components or counters to any system.

## [0.52.1] — Flipbooks and Cutscenes

### Changed
- The Sprite Sheets tab is now **Flipbooks**, and its data follows: `SpriteSheetAsset` → `FlipbookAsset`, `SpriteSheetFrame` → `FlipbookFrame`, `SpriteTrack.sheet` → `SpriteTrack.flipbook` (`[FormerlySerializedAs("sheet")]`, so saved clips keep their binding), `ClipEditorTab.SpriteSheets` → `ClipEditorTab.Flipbooks` (still id 1), and every `SpriteSheet*` editor class, test and the `Editor/SpriteSheets/` folder. Script GUIDs are unchanged, so existing assets load as flipbooks. The create menu reads **DOTS Animation Toolkit ▸ Flipbook**, new assets default to `NewFlipbook`, and saving names over a bare array writes `<ArrayName>_Flipbook.asset`. Documentation: `sprite-sheets.md` is `flipbooks.md`.
- The Cutscene Director tab is now **Cutscenes**.

### Removed
- The `DotsAnimationToolkit.SpriteSheets.SheetFolder` preference and the `SpriteSheets.Frames` / `SpriteSheets.Sidebar` split keys, renamed under `Flipbooks`; the remembered folder and dividers reset once.

## [0.52.0] — Editor chrome consistency

### Changed
- Every Clip Editor tab now shares one chrome: a subject bar across the top (Retarget, Capture, VAT Bake, Materials, Cutscene Director, Ragdoll, Health), columns with the same padding and a titled header each (Health's findings and finding, Events' Used by, Capture's Preview and Settings, VAT Bake, Sprite Sheets' frames), one accent-filled primary action per tab (Scan, Capture, Bake, Create and assign, Open in Clip Editor, Use in Clip Editor), dim hints, and results in a status line at the foot of the column. The Clip Editor and Texture Packer tabs, the reference look, are unchanged apart from the Texture Packer's Bake button taking the primary fill and its recipe name taking the pane-title weight.
- Cutscene Director: with no cutscene loaded the timeline draws its ruler and striped empty lanes like the Clip Editor, with the message in the status line; empty lanes also fill below the last row. Its three pane dividers are remembered across sessions. The transport reads Length · transport · Time · Speed · Zoom, Continue and New carry icons, and "+ Part Track" is an icon button.
- Materials gained Rig and Clip Set pickers in its bar (writing the shared selection), so the subject changes without leaving the tab. Retarget's preview is a real viewport with the shared camera rail and a play/pause transport; Space toggles it. Sprite Sheets' two catalogs are Sheets | Images modes of one sidebar, like the Texture Packer's, and its import settings sit in a box under the header.
- Health's toolbar is the shared subject bar; a finding's list row is one boxed line (code and title) over the asset, its detail panel is a titled header, a large title and boxed Affected / How to fix sections.
- Every viewport (Actor Profiles, Capture, VAT Bake, Rigs, Retarget, Ragdoll) is one shared frame-and-rail element; every "…" path button is one shared path row with a folder icon; every catalog and list row uses one shared boxed-row slot.
- Colour literals in chrome are gone: the playhead, the box-select band and the validation badge read the palette; warnings, errors and dim text are classes.

### Added
- `ToolkitChrome`, `ViewportFrameElement`, `CatalogSidebarElement`, `PathPickerRowElement` in `Editor/ClipEditor/Shared/`; palette tokens `playhead`, `box-select-fill`, `box-select-outline`; stylesheet classes for columns, the subject bar, the primary action, status footers, text tones, list rows, chips, severity dots, path rows and sidebar modes.
- `EditorStyleConformanceTests` (`Conformance_I`): an editor source may not set a colour, opacity, font, border or radius inline unless the line ends with `// colour from data`; files not yet converted sit in a shrink-only allowlist that the test also checks for stale entries.

### Removed
- The `clip-editor__hint`, `clip-editor__heading`, `clip-editor__toolbar`, `clip-editor__toolbar-label` and `clip-editor__object-field` classes, renamed `toolkit-hint`, `toolkit-heading`, `toolkit-asset-bar`, `toolkit-asset-bar__label` and `toolkit-asset-bar__field`. The `SpriteSheets.Catalogs` split key.

## [0.51.0] — A99 — Ragdoll tab

### Added
- **Ragdoll tab** in the Clip Editor: a bodies column over the selected rig's `ragdollBodies` with add and delete, a viewport with the box handles and a Drop / Reset transport over the scenery props, and an inspector for the selected body's collider, mass, damping, friction and joint limits followed by the rig-wide ragdoll settings. The tab follows the window's shared Rig selection.
- `RagdollBodySummaryResolver` reports "6 bodies · 5 joints" and flags a body whose node no longer resolves; a joint is a body with another body above it in the addressed hierarchy.
- The viewport's pose row drops from the rig's rest pose by default, or from a bound clip at a time, with the caveat stated in the tooltip: the preview measures each joint's limit against the pose on screen when the drop starts.

### Changed
- The ragdoll box-handle drag math moved out of `ClipEditorWindow.RagdollHandles.cs` (447 → 85 lines) into `RagdollBoxDragSession`, shared by the Clip Editor's viewport and the new tab. No behaviour change: the same undo group per gesture, the same clamping, the same handles.
- `RigAssetEditor`'s ragdoll section is now an "Edit in the Ragdoll tab" button (which focuses the tab) plus the body summary. The ragdoll validation badges stay on the inspector.
- Nothing about limit defaults, solver parameters or launch behaviour changed.

## [0.50.0] — A97F — Retarget: a Skipped row can add its tag to a rig part

### Added
- **Retarget: a Skipped row can add its tag to a rig part.** A Skipped row means the rig has no part wearing that track's tag, and until now the only fix was clip-side. The row's menu now also offers `Add tag to rig part…`, which opens a second menu of the rig's parts — untagged first, then parts that already wear a tag shown as `Torso (wears Chest)` — and writes the track's tag onto the part you pick, turning the row Bound. The rig changes, the clip does not, and it is one undo step. Picking a part that already wears another tag confirms first, naming the tag it would lose and how many clip references use it; a tag another part already wears is refused, so a rig never holds two wearers of one tag. The item appears only on Skipped rows carrying a tag — Dangling rows and bone tracks, which bind by name, do not get it. New `RetargetRemapEditing.AddTagToRigPart` and `RetargetPanel.AddTagToRigPart`, the latter free of the modal dialog so a drive can call it.

## [0.49.0] — A96F — Materials: Create also assigns

### Changed
- Materials tab: the header button is now **Create and assign**. After writing `M_<Rig>_<Target>.mat` beside the rig's prefab it also puts the new material on the renderer at the target's Source Node Path inside the rig's Source Prefab, through `PrefabUtility.LoadPrefabContents` / `SaveAsPrefabAsset` — an immediate, non-undoable asset write, the same one every rig structure edit makes. A single-slot renderer has its slot replaced; a multi-slot renderer has the slot holding the catalog's selected material replaced when that material is on this renderer, otherwise slot 0, and the result line names the slot: "Created M_NewRig_BaseHead.mat and assigned it to BaseHead (replaced BaseHead.mat)."
- A missing node, a node with no Renderer, or a Source Prefab that is not a saved asset skips the assignment without losing the material — the line reads "Created M_NewRig_BaseHead.mat; not assigned: node 'BaseHead' has no Renderer." The replaced material stays on disk, so the edit is undone by assigning it back.

### Added
- `MaterialTemplateUtility.TryAssignToTargetRenderer` and `MaterialsPanel.LastAssignedDescription`.

## [0.48.1] — Tab strip order and fill

### Changed
- Clip Editor tab strip order: Texture Packer, Sprite Sheets, Clip Sets, Rigs, Materials, Events, Clip Editor, Retarget, VAT Bake, Actor Profiles, Cutscene Director, Capture, Health. `ClipEditorTab` numbers are unchanged; only the declaration order follows the strip.
- The tabs fill the whole bar: each starts from its text width and shares the remaining space equally, with its label centred. Health has a fixed basis wide enough for "Health (999)", so its error count coming and going never shifts the other tabs.

## [0.48.0] — A98 — Capture tab

Owner checkpoint T13 accepted 2026-09-14 ("uncompressed is fine").

### Added
- **Capture tab** in the Clip Editor window: renders a clip (shared Clip Set and Rig), a profile animation (by name, at a chosen facing) or a cutscene (in its open scene) over a frame range to a PNG sequence (optionally transparent) or a looping GIF, framed with the preview orbit camera. Size presets 256, 512, 1024 square and 1920 x 1080; FPS 1–60; range as a fraction of the source with an exclusive end; output `<folder>/<name>_0001.png` or `<folder>/<name>.gif`, default folder `Assets/Generated/DotsAnimationToolkit/Captures/<name>`; one overwrite confirm; Cancel keeps written PNGs; PNGs import uncompressed without mipmaps. The camera pose is remembered per source.
- `ICaptureSource`, `ClipCaptureSource`, `ProfileAnimationCaptureSource`, `CutsceneCaptureSource`, `FrameCaptureRunner` (one frame per editor update, usable without the panel), `PngSequenceWriter`, `GifEncoding` (self-contained GIF89a encoder, no dependency), `CaptureSettings`, `CaptureViewportElement`, `CapturePanel`.
- `ClipPreviewController.RenderCaptureFrame` renders without grid, selection, bone handles or socket markers, cleared to a capture background.
- Documentation: `capture-tab.md`.

## [0.47.0] — A97 — Retarget tab

Owner checkpoint T11 answered 2026-09-14 ("yes"): a Skipped row should offer "add this tag to the rig"; reworked as A97F (`0.50.0`).

### Added
- Retarget tab: pick a clip set, a clip and a rig to see every track as a row — Bound (the part it lands on), Skipped (the rig has no part wearing the tag) or Dangling (the tag is gone from the project's tag list).
- A row's remap menu rewrites that track's tag in this clip, with undo; a tag another track already uses merges the two. "Remap in every clip…" runs the project-wide replace.
- Roster strip: bound/total coverage for the clip on every rig in the project; click a rig to switch to it.
- Preview poses the clip on the picked rig, so skipped tracks show as holes.
- `RetargetBindingResolver.Resolve(ClipAsset, RigAsset, TargetTagRegistry)` for the same answer from code.

## [0.46.0] — A96 — Materials tab

Owner checkpoint T13 answered 2026-09-14 ("assign yes"): Create should also assign the new material to the part's renderer; reworked as A96F (`0.49.0`).

### Added
- Clip Editor Materials tab (after Health). For the shared rig it lists every material on the source prefab's renderers, which parts use each, and which shader-contract properties each has and lacks per target kind, plus GPU instancing and a sprite-sheet check (a sheet-bound part whose material has no `_MainTexArray`). Read-only; Select in Inspector pings the material.
- Create for target: a material from the package's shader graph for the target's kind (Quad → ToolkitSpriteUnlit, Flipbook Plane → ToolkitSpriteUnlitArray, VAT Mesh → ToolkitVatCrowdUnlit), instancing on, saved beside the rig's prefab as `M_<Rig>_<Target>.mat` without overwriting. It is not assigned to the renderer.
- `MaterialContractValidation` (Authoring): the contract as data. A Flipbook Plane needs `_ImageIndex` or `_AtlasFrame`; a VAT Mesh needs `_VatFrameA`, `_VatFrameB`, `_VatBlend`; no kind requires `_BillboardParams`.
- `RigMaterialResolver`, `MaterialTemplateUtility`, and the documentation page `materials-tab.md`.

### Changed
- Entity bake: a VAT Mesh part whose material has the VAT texture slot also logs one warning listing missing contract properties or instancing off.

## [0.45.0] — A95F — Sprite Sheets over existing arrays

Owner checkpoint T10 accepted 2026-09-14 ("these look good for now").

### Changed
- Sprite Sheets lists every Texture2DArray in the project beside the sprite sheets. A bare array's row reads "N frames · W×H · imported, unnamed", and a sheet that wraps an imported array reads "· imported". Rename and Delete appear on sheet rows only, through the new `CatalogColumnOptions.rowAllowsRenameAndDelete`.
- Opening an array builds a names-only working copy: frames are named 0…n-1, the thumbnails are GPU layer copies (`SpriteSheetLayerThumbnailCache`, `Graphics.CopyTexture`), and Bake, the output path, adding images, reorder and removal are disabled. Filter, wrap, mips and linear show the array's own importer values, read-only.
- Double-click a frame's name to rename it; names stay unique. For a bare array, Save is enabled once any name differs from its number. The first Save writes `<ArrayName>_Sheet.asset` beside the array (`SpriteSheetAssetUtility.GetOrCreateSheetForArray`).
- Opening a names sheet whose array changed depth appends numeric frames, or drops the trailing ones with a warning.
- The Clip Editor's sprite-track Sheet field accepts a Texture2DArray too. Dropping one reuses or creates its names sheet.
- Bake writes a grid PNG, `T_<Sheet>_Array.png`, row-major from the top-left with transparent padding cells, and imports it as a Texture2DArray. New "Match import settings of" (`SpriteSheetAsset.importSettingsSource`) copies a reference array's importer settings and per-platform overrides, keeping the grid's rows and columns. With no reference, Bake uses the project arrays' shared defaults (Compressed, mips on, Point, Clamp, sRGB, max 2048, no crunch). Re-bakes keep the GUID. The uncompressed `.asset` array output is gone, and `SpriteSheetAsset.generateMips` now defaults to true.

### Added
- `SpriteSheetAsset.IsImportedArray`, `SpriteSheetAssetUtility.CreateWorkingCopyForArray` and `ReconcileFramesWithArrayDepth`, and `SpriteSheetArrayNamesTests`.

## [0.44.0] — A94F — Health tab rework

Owner checkpoint T12 accepted 2026-09-14 ("these look good for now").

### Changed
- Health tab reworked: a large "Scan project" button with last-scan status, three severity chips that count and filter, and a findings list beside a detail panel (title, explanation, affected assets with ping and Open, and one button per fix).
- Findings carry several actions. H02 Remove missing, H06 Rebake and H09 Save are unchanged in behaviour; every finding gains Locate actions.
- The Clip Editor tab strip reads "Health (n)" in red while there are Error findings; the panel is built at window creation so the count is there before the tab is opened. Committed clip edits request a debounced rescan.
- H06 no longer reads "on rig 'no rig'" for a never-baked set.

### Added
- Delete actions behind a confirmation that names the asset path and what still references it: H01 Delete clip (`ClipAssetUtility.TrashClip`), H05 Delete rig, H06 Delete VAT textures (`VatTextureSetAssetUtility.TrashTextureSet`; part textures and runtime meshes no other VAT set uses go with it, decided by `VatTextureOwnershipResolver`).
- H11: each actor profile's clip sets bind-validated against its rig (V08, V36 and V41 skipped, reported by H06, H07 and H08). H12: shared clips still bound by target id.
- `HealthPanel.ErrorCount` and `HealthPanel.RequestRescan()`.

### Removed
- The Clip Editor toolbar's validation badge and its message panel (`validation-badge-slot`); Health reports everything it caught. The Actor Profiles badge stays.
- `HealthFinding.fix` and `fixLabel` (replaced by actions).

## [0.43.0] — A93F — Events tab rework

Owner checkpoint T10 accepted 2026-09-14 ("these look good for now").

### Changed
- Events tab right column is now **Used by** (`EventUsageColumn`): boxed Clips, Cutscenes and Profiles groups with counts, one two-line row per asset (name, then `@0.35, 0.60` for clips, seconds for cutscenes, `Layer ▸ animation` for profile ragdoll events). Click pings; the open button raises `EventsPanel.OpenOwnerRequested`, which the window routes to the Clip Editor, Cutscene tab or Actor Editor. Refreshes on key selection and 500 ms after `AssetReferenceIndex.Dirtied`.
- `EventKeyInspectorColumn` keeps the entry fields, payload schema and preview clip; its usage list and `RefreshUsage` are gone.
- `EventsPanel.Routes` is replaced by `EventsPanel.Usage`; the panel no longer listens to `AssetReferenceIndex.Rebuilt`.

### Added
- `AnimEventBufferApi` (Runtime, Burst-compatible): `ContainsEvent`, `TryFindEvent`, `TryFindNextEvent(in DynamicBuffer<AnimEventOutput>, uint, ref int, out AnimEventOutput)`; a `while` loop over `TryFindNextEvent` visits every same-key event in a frame.
- `ClipEditorWindow.FocusClip(ClipAsset)`.

### Removed
- Event routing: `AnimEventRoutingAsset`, `AnimEventRoute`, `AnimEventRouteKind`, `AnimEventRoutingAuthoring` and `AnimEventRoutingBaker`, `AnimEventRoutingBuilder`, `AnimEventRoutingBlob`, `AnimEventRouteBlob`, `AnimEventRouting`, `AnimEventRoutingApi`, `AnimEventRoutingAssetUtility`, `AnimEventConsumerStubBuilder`, `EventRoutesColumn`, and the fixtures `AnimEventRoutingApiTests`, `AnimEventRoutingBuilderTests`, `AnimEventConsumerStubBuilderTests`. No migration: no routing asset or `AnimEventRoutingAuthoring` existed in the project. Events stay on the per-actor `AnimEventOutput` buffer; the package ships no handler.

## [0.42.0] — A95 — Sprite Sheets tab

### Added
- Sprite Sheets tab: stacks same-size frames from the Images catalog into one Texture2DArray (uncompressed RGBA32, optional mips, Point/Clamp defaults) and names every layer in a new `SpriteSheetAsset`. Drag or double-click images into Frames, drag rows to reorder (list order is layer order); Bake writes `T_<Sheet>_Array.asset` beside the sheet or overwrites the chosen array in place; the sheet is written only by Save, with the unsaved marker and discard prompt. The contact sheet shows every layer as a thumbnail, names it on hover and selects its row on click.
- Clip Editor sprite key inspector: a Sheet field per sprite track and Frame / Base Frame dropdowns that pick by name. Absolute keys store the frame's layer, RelativeToBase keys the layer minus the base; the raw index stays visible but read-only while a sheet is bound. AtlasRect tracks show the Sheet field disabled ("sheets bind Slice tracks").
- `SpriteTrack.sheet` (authoring-only, never baked: the clip blob and content hash are unchanged; a missing field deserializes to null).
- Documentation: `sprite-sheets.md`; `cutout-characters.md` points at the tab.

### Notes
- No atlas or grid PNG builder: slice keys address Texture2DArray layers, and an atlas rect only remaps UVs on a fixed quad.

## [0.41.0] — A94 — Health tab

### Added
- Health tab: one project-wide list of cross-asset problems, sorted by severity, each row locating its asset and, where the fix is one click, offering it. Scan on demand; rescans about half a second after toolkit assets change.
- Ten rules: H01 clip in no set, H02 clip set lists a missing clip (Remove missing), H03 profile animation not in the Animation Names registry, H04 profile rig differs from the rig a listed set's VAT textures were baked for, H05 rig used by no profile, H06 VAT texture set stale or unbaked (always listed first; Rebake, Locate), H07 track tag not in the Target Tags registry, H08 event key not in the Event Keys registry, H09 unsaved stable id (Save), H10 clip whose tags the profile's rig has no target for.
- `AssetReferenceIndex` exposes its six cached asset lists read-only and raises `Dirtied` whenever the index is marked dirty.
- `VatSourceHashResolver.FindRigByStableId`; the Clip Sets tab's baked-rig lookup now uses it.
- Documentation: `health-tab.md`.

## [0.40.0] — A93 — Events tab

### Added
- Events tab in the Clip Editor (after Cutscene Director), three columns:
  - Keys: the project event registry as a searchable catalog with a 64-key maskable budget line (amber when full). New mints the next free maskable key, then pulse-only. Right-click for Rename, Delete (confirms quoting usage, asks twice when used), Generate Constants and Merge into….
  - Middle: the event's fields, payload schema with a marker preview, preview clip, and "Used by" rows that ping each clip, cutscene or profile.
  - Routes: the key's routes (kind, route id in hex, note, display asset), plus Generate consumer stub….
- `AnimEventRoutingAsset` (Authoring) and `AnimEventRoute`: project routing data, created at `Assets/Generated/DotsAnimationToolkit/AnimEventRouting.asset` (the one project folder the package owns, beside the generated vocabulary constants) on the first added route; opening the tab never creates it.
- `AnimEventRoutingAuthoring` + `AnimEventRoutingBaker` ("DOTS Animation Toolkit/Anim Event Routing"), baking through `AnimEventRoutingBuilder` into the `AnimEventRouting` singleton (`AnimEventRoutingBlob`: routes sorted by key, kind and route id, plus `keys` and `keyStarts`).
- `AnimEventRoutingApi.TryGetRoutes(ref AnimEventRoutingBlob, uint, out int, out int)`: Burst binary search.
- `AnimEventConsumerStubBuilder`: writes a host `partial struct <Name>AnimEventSystem : ISystem` with an IJobEntity over `AnimEventOutput` gated by `AnimEventsPending` and one `switch` case per used route kind.
- `AnimEventRoutingAssetUtility` (FindDefault, GetOrCreateDefault, RoutesForKey, AddRoute, RemoveRoute, Persist, RoutingChanged).
- Documentation: `events-tab.md`.

### Notes
- The package never handles a route. Routes are data; the stub is host code.

## [0.39.0] — A92 — project-wide refactor operations

### Added

- `RefactorEditing`: `RekeyEvent`, `MergeEventKeys` and `ReplaceTrackTag`, each with a `Preview…` built on the
  Asset Reference Index. Each operation is one undo group across every clip, cutscene and profile it touches,
  and saves only those assets (never the whole project).
- Re-keying changes every clip marker, cutscene marker and ragdoll-trigger event (animations that have a ragdoll
  trigger) from one event to another; merging also removes the old event from the list.
- Replacing a tag moves every clip transform and sprite track and every cutscene part track from one tag to
  another. Rig targets keep their tags; billboard and untagged tracks are never touched.
- Entry points, all behind a confirm dialog listing what will change: event pin right-click "Change key
  everywhere…" (clip and cutscene timelines), event registry row "Merge into…", tag registry row "Replace in
  clips with…", and the Rigs tab Tag button right-click "Move clip tracks to another tag…".
- `RefactorTargetResolver` (pure per-asset matching) and `RefactorPromptEditing` (shared pick and confirm flow).
- A merge between events whose payloads are described differently warns in the dialog and leaves every marker's
  int and float values as they are.

### Changed

- `EventMarkerContextMenu.Populate` takes a `changeKeyEverywhere` action after `openKeyPicker`.

## [0.38.0] — A88 — layered event preview in the Actor Editor

### Added

- Actor Editor: a collapsible **Layer Events** strip under the Preview column's transport. One row
  per layer shows the playing clip's event pins, a playhead and `t / duration`; a stopped layer's
  row is dimmed and a crossfading-out clip's pins are hollow. Crossings while playing or stepping
  flash the pin and play the event's preview sound. The expanded state is remembered per machine.
- `ActorPreviewComposer.LayerCount` and `ActorPreviewComposer.Layer(int)`, returning a copy of a
  layer's `PlaybackLayer`.
- `LayerEventRowResolver`, the pure row model: whether a layer emits (`Active` or
  `FinishedThisFrame`, as `EventEmissionSystem` gates), whether its crossfade source is ghosted
  (the `Blending` flag), and its loop-resolved playhead.
- `actor-profiles.md`: "Layer events" and "Which layers emit events" paragraphs.

## [0.37.0] — A90 — missing camera data warning and the Camera Sync sample

### Added

- `CameraDataMissingWarningSystem`: when billboarded rigs, or `AnimLod` actors with distance LOD
  enabled, have waited 120 frames for an `AnimationToolkitCameraData` singleton, the console logs one
  warning per world. It says what is not running and names the fix, then the system disables itself.
  It stays silent once the singleton exists, and for `AnimLod` actors while distance LOD is off.
- **Camera Sync** sample: `ToolkitCameraSync` writes the singleton every frame from `Camera.main` or
  an assigned camera. It finds the entity again after the default world is recreated.

### Changed

- `AnimationToolkitCameraData`'s comment now names both systems that wait for it. It previously named
  only `AnimLodDistanceSystem`, and a sample that did not exist.
- `billboarding.md` states what happens without camera data: rig billboards do not turn and distance
  LOD does not run. It names the warning and the sample, and notes that the shader billboard path reads
  `_ToolkitCameraForward` instead.

### Fixed

- Clip Editor: an event pin that is selected now flashes when the playhead crosses it. The selection
  outline used to hide the 120 ms flash; the flash now shows first, then the selection outline returns.

## [0.36.0] — A91 — animation name errors at profile save and player build

### Added

- `ProfileP2Scan` (editor): returns the P2 findings for one actor profile, or for every profile in
  the project. P2 covers an entry with no animation name and an entry naming an animation missing
  from the Animation Names registry. When no registry is passed, the scan uses the project's.
- `ActorProfileSaveValidation` (editor): saving an actor profile logs one console warning per P2
  finding, naming the profile, layer and entry. Clicking the warning pings the profile. The save
  is never blocked.
- `ActorProfileBuildValidation` (editor): a player build fails, listing every P2 finding across
  the project.
- Project Settings ▸ DOTS Animation Toolkit ▸ Animation Names: **Fail player builds on profile
  name errors**. On by default, stored per machine.

### Changed

- `ActorProfileBuilder` and `actor-profiles.md` now state what the bake checks. A zero
  `animationKey` fails the bake; registry membership is not checked there. Both previously said
  P2 was judged "at entity bake".

## [0.35.0] — A89 — stale VAT bake detection

### Added

- `VatSourceHashResolver` (editor): computes a clip set + rig's VAT source hash without baking,
  and `Resolve` reports a `VatTextureSetAsset` as `Fresh`, `Stale` (the reason says "rig changed"
  or "clips changed") or `Unbaked`.
- `VatFreshnessBadgeElement` (editor): a dot and a word, with the reason on hover.
- `VatSourceImportWatcher` (editor): raises `AssetsImported` once after each import batch. The
  badges refresh on it, because `EditorApplication.projectChanged` does not fire when an existing
  asset is saved.
- VAT Bake tab: the badge sits beside the line under the Rig.
- Clip Sets tab: a new read-only **VAT Textures** row names the set's texture set and carries the
  same badge. Both refresh on selection, on save or import, and after a bake.
- `VatTextureSetAsset.sourceRigStructureHash`: the rig half of `sourceHash`, stored so a stale
  set can say which side moved.
- Clip Sets tab: a **Rebake** button on the VAT Textures row, shown whenever the set is not Fresh.
  It opens the VAT Bake tab with the set and the rig it was baked for already selected. It does
  not bake by itself.
- VAT Bake tab: the line under the Rig now also refreshes after a save or import.
  - The refresh is skipped while nothing it shows has changed.
  - The preview's copy of the rig is rebuilt only when the mesh being baked changed.
- A stale VAT bake is now hard to miss in the validation badges.
  - The badge summary leads with "VAT stale", and the V08 row sorts first.
  - The V08 row names the set, the rig and what changed.
  - The Actor Editor's badge now checks for a stale bake too.

### Changed

- **`VatTextureSetAsset.sourceHash` now covers every part and more inputs.** It used to store
  only the first part's hash, so an edit that touched only a second part never changed it.
  - New inputs: the rig's stable id, source prefab, and each target's path and kind; bone
    sockets; each authored bone track's key data; and each source AnimationClip's GUID and saved
    content (dependency hash).
  - A clip name is now hashed stably instead of with `string.GetHashCode()`.
  - **Every set baked before 0.35.0 reads Stale once. Rebake it.**
- The Clip Editor's validation badge now runs the stale-bake rule V08 whenever a rig and a VAT
  texture set are both present. Before this, nothing in the editor ever supplied the recomputed
  hash, so V08 could not fire.

### Notes

- Not hashed: part display names, the bake's fallback sample rate (every clip carries its own
  frame rate), and Full Precision.
- An unsaved edit to an imported AnimationClip counts once it is saved.
- `VatBakeResult.sourceHash` is still computed per part and logged, but it is no longer what the
  set stores.

## [0.34.0] — A87 — scrub crossings and sound on scrub

### Added

- Event Names registry rows gain a **Preview Clip** field (an `AudioClip`, stored as
  `previewClip`) under the row's Payload foldout, so an event name can carry a sound to preview
  in the editor. The registry lives under `ProjectSettings/` and is authoring-only — a player
  build never carries the reference.
- `AnimEventKeyRegistry.FindPreviewClip(uint)`: looks up the preview clip assigned to an event
  key.
- Crossing an event marker's pin now flashes it, outlined in its own color for 120 ms, and plays
  its event's preview clip if one is assigned. This fires while dragging the playhead on the
  ruler, stepping frames, clicking a key to jump to it, and during playback.
- `ScrubEventCrossingResolver` (editor, pure): given the previous and current playhead position,
  returns the marker indices crossed between them.
- `EditorEventPreviewPlayer` (editor): plays a clip through Unity's editor audio preview on a
  crossing.

### Notes

- Preview playback is an editor scrubbing aid, not a sound system: one clip plays at a time (a
  second crossing in the same instant replaces the first), there is no volume control, and the
  same clip will not replay more than once within 40 ms so a fast drag does not stutter. A jump
  of more than half the clip while paused (clicking far along the ruler) is treated as a seek and
  plays nothing; switching clips or dragging a marker plays nothing either.

## [0.33.0] — A86 — one event editing surface for clips and cutscenes

### Added

- `EventMarkerInspectorElement`: one inspector for both a clip's event marker and a cutscene's
  event marker, editing either through `IEventMarkerAccessor` (`ClipEventMarkerAccessor`,
  `CutsceneEventMarkerAccessor`). Rows are Event, a read-only Time (seconds, plus frame for a clip
  marker), the payload fields from the event's payload schema, then `Window (frames)` on a clip
  marker only and `Fire On Skip` / `Hold Until Released` on a cutscene marker only — a field the
  selected marker type doesn't have is hidden rather than disabled. A host's
  `ICutsceneEventInspectorProvider` still owns the payload fields for the keys it claims; the
  schema rendering applies to every other key.
- `EventMarkerContextMenu`: right-click an event marker on either timeline for Rename key…, Change
  key…, Duplicate marker, Delete marker, Copy payload, and Paste payload.
- `AnimEventValidation`: one rule set for event markers, shared by clip validation and the
  inspectors on both clip and cutscene markers. Adds **V41** (Error — a marker's key is not in the
  event name registry) and **V42** (Warning — `intParam` is outside the named values the event's
  payload schema declares).

### Changed

- Clip validation's event rules (V09, V19, V20) now live in `AnimEventValidation` with identical
  messages; the cutscene event inspector shows the same findings (it had no event validation before).
- The cutscene Events row draws the same pin as the Clip Editor's event lanes (`EventLaneStyle`),
  coloured by event name; a marker holding the clock (Hold Until Released) is outlined in the hold
  color instead of a thicker ring.
- The cutscene event inspector now renders the payload schema's dropdown and labels instead of raw
  Int Param / Float Param fields, and its Time field is read-only — drag the marker on the lane to
  retime it.

- The Cutscene Director's Events row splits into one row per event name, coloured by name, like the
  Clip Editor's Events lanes. Add an event with the **+** button on the Events group row, **Add event
  at playhead…** on its right-click menu, or a double-click on the group row — each opens the event
  picker first, so a new cutscene event always has a name (it used to be created with key 0). A
  name's row header has **Add marker at playhead**, **Select all markers**, **Change event…** and
  **Delete row**.
- Every Cutscene Director row takes the Clip Editor's row look: lanes alternate shade with no divider
  lines, headers use the default text instead of small grey text on a boxed cell, and markers sit
  centred in their row.

## [0.32.0] — A85 — event payload schema: a key says what its parameters mean

### Added

- `AnimEventKeyEntry` gains four fields — `intParamLabel`, `intParamValueNames` (index = value,
  empty = any integer), `floatParamLabel`, `floatParamUnit` (display suffix only) — edited under a
  collapsed **Payload** foldout per row in the registry inspector (**Project Settings → DOTS
  Animation Toolkit → Event Names**) or the picker's **Edit…** window. Existing registries need no
  migration; empty fields mean no schema, today's behaviour.
- `EventPayloadFieldBuilder`: the Clip Editor's event inspector renders from the schema — a
  dropdown over named values, a labelled `IntegerField`/`FloatField` for a label-only parameter, or
  a hidden field for an unlabelled one (shown as "(unused)" in the warning colour if a marker still
  stores a non-zero value there). A stored int outside the named range shows its raw number in the
  dropdown in the warning colour; it is never clamped.

### Changed

- `ConstantsGenerator` gives a key with a schema its meaning in the generated constant's XML doc,
  and a key with named int values a nested `<Key>Values` class of named `const int`s. Value names
  are sanitized and de-duplicated the same way row names are.

## [0.31.0] — A84 — asset reference index: "where is this used"

### Added

- `AssetReferenceIndex` (Editor/ClipUtilities): one editor service that scans every toolkit asset
  once (clips, clip sets, rigs, actor profiles, cutscenes, VAT texture sets — one combined
  `AssetDatabase.FindAssets` call), stays current through an `AssetPostprocessor` that marks it
  dirty on any `.asset` import, delete or move, and answers `ReferencesToRig / Clip / ClipSet /
  Profile / VatTextures / EventKey / Tag`, each as a list of (owner, kind, detail). Editor-only,
  in-memory, no serialized cache.
- `TrackTargetMatchResolver.TrackBindsTarget` — the one tag-aware rule for "does this track
  animate this rig target": by tag when the track carries one, by raw target id only when it
  does not.

### Changed

- Delete confirmations on the Rigs, Clip Sets and Actor Profiles catalogs open with what the
  index found ("Referenced by 2 profiles, 1 cutscene." then the names, ten at most, then "+N
  more"). The delete itself is unchanged: OS trash, then rescan.
- The Clip Editor hierarchy's "animated" bold now uses the tag-aware rule, so a tag-bound track
  marks the target wearing that tag rather than only a raw-id match.
- `AnimEventBindingUtility`'s project-wide counts read the index and now include cutscene event
  markers, not only clip markers.

## [0.30.0] — A83 — the Clip Editor window is four panes

### Changed

- **No user-visible change.** The Clip Editor's four dock panes — the clip list, the hierarchy,
  the inspector and the timeline — are now four elements under `Editor/ClipEditor/Panes/`
  (`ClipListPane`, `RigHierarchyPane`, `ClipInspectorPane`, `TimelinePane` with its view
  partial), each bound to the window's shared `ActiveAssetSelection` and a new
  `ClipEditorSession` (selected clip, key selection, playhead, hierarchy selection). The window
  keeps the tab strip, session state, docking, the transport, the viewport and its gizmo, and the
  validation badge. `ClipEditorWindow.cs` went from 9,365 lines to 4,268. Methods kept their
  names when they moved; the UXML did not change.

## [0.29.0] — A82 — one catalog column, remembered dividers

### Added

- **Dividers are remembered per tab.** Drag the divider on the Rigs, Clip Sets, VAT Bake, Actor
  Editor or Texture Packer tab, switch away and back, close and reopen the window: it is where
  you left it. The VAT Bake form is a draggable pane for the first time.
  Every cover-pane split is now a `CoverPaneSplitView`, which stores the dragged width in
  `EditorPrefs` (`DotsAnimationToolkit.Split.<tab>.<pane>`) when the drag line is released and
  re-applies it after the zero-width layout pass a hidden tab produces — the pass that used to
  floor every divider at its pane's minimum width.
- `ToolkitCatalogColumn<TAsset>`, one element behind the Rigs, Clip Sets, Actor Profiles and
  Recipes catalogs: search, New, Refresh, boxed two-line rows, right-click Rename and Delete. A
  host supplies the second line, an optional tooltip and an optional scan, and owns every write.

### Changed

- `RigCatalogColumn`, `ActorProfileCatalogColumn` and `RecipeCatalogColumn` are thin hosts over
  the shared column, and `ClipSetsPanel` no longer carries its own copy; their public surfaces
  are unchanged, and so are the rows, search fields and context menus. The Images sidebar keeps
  its own element: its rows are texture records with lazy thumbnails, multi-select and drag-out,
  not catalog assets.

## [0.28.0] — A81 — texture packer tab

### Added

- **The Texture Packer tab**, first in the DOTS Animator's tab strip. The channel packer node
  graph moves in whole: source nodes with R/G/B/A output ports feeding one Pack Output node, an
  invert and default toggle per channel, and a bake that writes over the output texture in place,
  preserving its GUID.
- **An Images sidebar** listing every `Texture2D` under the project's `Assets` folder with a
  thumbnail, a search field, and drag-to-canvas or double-click-to-add; a ✓ marks a row already on
  the canvas, a 👁 toggle hides it from the list. Dragging straight from the Project window still
  works — the graph reads the same drag payload either way.
- **A Recipes sidebar.** New asks for a name and folder first; a recipe is renamed and deleted in
  place, loaded by clicking it, and its asset opens the tab on a Project-window double-click. A
  recipe is written only by the sidebar's Save button — baking never writes one — and the graph
  header carries a trailing ● while the canvas differs from what was last loaded or saved.
  Switching recipes, New, or Clear with unsaved changes asks first, Discard or Cancel.
- **Per-source R G B A channel chips** under each source node's thumbnail, previewing that channel
  alone in greyscale.
- **A Presets ▾ menu** beside the output resolution field, including Match Largest Source.
- Dropping a texture on a Pack Output channel row adds the source and wires its R channel into
  that slot; dropping one on an existing source node swaps its image in place with every wire
  intact.
- `TexturePackMath`, a pure and tested home for channel routing, invert, default fill, and
  resampling, plus `TexturePackBaker`, `TexturePackRecipeAsset`, and
  `TexturePackRecipeAssetUtility` in the Editor assembly.

### Changed

- **`ClipEditorTab` gains a first entry** for the new tab, so every other tab's enum value shifts
  up by one. The session's remembered tab index is not migrated — it persists within one session
  only, so a shifted number costs at most one wrong tab after the first reload.

## [0.27.0] — A80 — one selection, every tab

### Changed

- **The top bar is just tabs and the validation badge now.** The Clip Set and Rig fields that used
  to sit in front of the tab strip are gone from there; the Clips pane and the Rig Hierarchy pane in
  Clip Editor each grew their own field at the top, right above the list the field feeds.
- **Every tab shares one Clip Set and one Rig.** Click a set on the Clip Sets tab or a rig on the
  Rigs tab and it becomes the editor's current selection everywhere; change either one from any tab
  and every other tab picks up the change immediately. "Open in Clip Editor" and "Use in Clip
  Editor" now just switch to that tab — the switch is the only thing left for them to do.
- **VAT Bake's Clip Set and Rig fields are live pickers again**, not read-only ghosts. The line
  telling you to go change them in the top bar is gone, because there is no longer a top bar field to
  send you to. The standalone VAT Bake window is unaffected and keeps its own independent pair.
- **Actor Profiles is four resizable columns.** A Profiles catalog on the left — search, New,
  Refresh, right-click Rename and Delete, with the same shared Clip Set and Rig fields sitting above
  the list — followed by Layers, Preview, and the Actor Inspector, replacing the old header's single
  Profile field. Picking a profile still sets the rig for you; it never touches the clip set.

### Added

- **`ActiveAssetSelection`**, one per editor window, holding the Clip Set and Rig every tab now
  reads from and writes to.
- **A profiles catalog** on the Actor Profiles tab, with its own create, rename, and trash
  utilities.
- Creating a new Clip Set or Rig from its own tab now also makes that new, empty asset the active
  one everywhere else.

### Removed

- The two object fields that used to live in the top bar ahead of the tab strip.
- The VAT Bake hint line pointing at the (now gone) top bar fields.
- The Actor Editor header's Profile field, replaced by the Profiles catalog column.
- `SetSource` on `RigsPanel`, `ClipSetsPanel`, and `VatBakePanel` — hosts call `Bind` and
  `RescanProject` instead.

## [0.26.0] — A78 — the rig says what to bake, and the bake does every VAT part

### Changed

- **The VAT Bake tab's Skinned Mesh field is gone.** The rig already knows which of its parts become
  VAT textures, so the bake asks the rig instead of asking you twice. Under the Rig is a read-only
  line saying what the bake resolved to — `VatSampleTentacle ▸ TentacleMesh · 12 bones` for one part,
  or `baking 2 of 3 VAT parts · Cape, Hair` for several — and clicking it pings the source prefab.
- **The bake samples the rig's Source Prefab, so your character no longer has to be in an open
  scene.** It poses a throwaway copy that belongs to no scene and has no prefab link, which means a
  bake can no longer write the last sampled frame into your `.prefab` on disk. A rig with no Source
  Prefab now refuses with a message naming the field to set.

### Added

- **Every VAT part of a rig bakes in one run, each into its own texture and its own runtime mesh.**
  A `VatTextureSetAsset` now carries a list of parts rather than a single texture, mesh and set of
  addressing numbers, and each part's frames are numbered from its own frame 0. A part resolves its
  own textures by target id, falling back to the untargeted part, so a set baked before this release
  keeps working unchanged.
- **A part nothing animates is skipped by name**, with a warning saying which part and which clip
  set, and the other parts still bake. A clip set that animates no part at all creates nothing
  rather than an empty texture.
- **A Kind button on every target row in the Rigs tab**, beside the Tag. This is what marks a part as
  a VAT mesh, and it matters: a VAT part left as `Quad` gets no VAT components at bake and renders at
  run time as a motionless clump with no error.
- **`VatPartTextureBinding`** on each VAT part entity, carrying that part's own baked textures. The
  actor-level `VatTextureBinding` keeps its set key and loses its two texture references, because
  with several parts there is no one actor-level texture.
- Material validation now compares each VAT part against **its own** baked texture and names the part
  in every message, instead of measuring every part against one texture. When a target has no baked
  part at all, it now says so.

### Fixed

- `VatTextureSetAsset.schemaVersion` was `0` on every set the baker had ever produced; it is now
  stamped.

## [0.25.0] — A77 — clip sets create like rigs, and everything renames

### Added

- **Right-click a rig → Rename or Delete.** Delete confirms first and moves the asset to the OS
  trash rather than deleting it, because a rig is referenced by actor profiles and by every clip
  track bound to one of its targets. Deleting the selected rig clears the selection before the
  catalog rescans, so the editor column is never left pointing at a trashed asset.
- **Right-click a clip set → Rename**, beside the Delete it already had.
- **Right-click a clip in the Clip Sets picker → Rename.**
- **Inline renaming**, shared by all three lists: the row's title becomes a text field in place,
  Enter commits, Escape cancels, clicking away commits.
- A **Name** field in the Clip Sets editor column, matching the one the Rigs tab gained in 0.24.0.
  Both commit on blur or Enter, never per keystroke.

### Changed

- **Clip Sets' New creates an empty set and selects it**, exactly as Rigs' New does — the name
  field, folder picker, "Will create …" path preview, Create button and Load toggle are gone.
  Repeated presses give `NewClipSet`, `NewClipSet 1`, … and nothing is overwritten.
- The Clip Sets folder row now means **where the next New set is created**, not where the open one
  lives.
- Creating a clip set no longer loads it into the Clip Editor; **Open in Clip Editor** is the only
  path to the toolbar field, matching how rigs already behaved.

## [0.24.0] — A76 follow-up — one way to make a rig

### Changed

- **New creates the rig immediately and selects it.** The catalog's New button writes an empty
  `RigAsset` into a remembered folder — uniquified, so repeated presses give `NewRig`, `NewRig 1`,
  `NewRig 2` and nothing is ever overwritten — then selects it so you edit it in place: set a
  source prefab, then tick targets. **Create mode is gone**, along with the "Create Rig" button,
  the "Load this rig into the editor" toggle, and the save dialog.
- **The targets column gained Name and Folder rows.** Name renames the asset, committed on blur or
  Enter rather than per keystroke. Folder chooses where the *next* New rig is created and is
  remembered in `EditorPrefs`, defaulting beside the rigs already in the project.
- A rig with no source prefab shows the "assign a source prefab" hint instead of an empty
  "0 renderer-bearing node(s)" count.

### Fixed

- **The Rigs tab came back as nothing but the preview** after switching away and returning. Hiding
  a cover pane resets both split views' stored dimension, and the outer split's fixed pane is the
  inner split view, which had no width floor of its own to be re-laid against.
- Creating a rig no longer implies loading it into the Clip Editor; **Use in Clip Editor** is now
  the only path to the toolbar's Rig field.

## [0.23.0] — A76 — rigs tab

### Added

- **The Rigs tab browses every rig in the project.** A catalog column, styled like the Clip Sets
  one, lists each `RigAsset` with its target count and folder, above **New** and **Refresh** and a
  search field. The tab is now three columns — catalog, targets, preview — over two draggable
  dividers, the left pair starting at 640px of which the catalog takes 280.
- **A selected rig is editable in place.** The middle column lists every renderer-bearing node in
  that rig's prefab with its current targets ticked. Ticking adds a target, unticking removes one,
  the Tag button retags, and changing Source Prefab repoints the rig — each an immediate write to
  the asset, undoable with Ctrl+Z, with the ticks following an undo.
- **Unticking a target that clips animate asks first**, naming up to three of them. Proceeding is
  allowed: a track whose binding a rig no longer carries is skipped, not an error.
- **A target whose node the prefab no longer has** shows as a warning row rather than disappearing,
  so a rig cannot lose a part silently.
- **Use in Clip Editor** puts the selected rig in the toolbar's Rig field.

### Changed

- `NewRigPanel` is now `RigsPanel`, and `ClipEditorTab.NewRig` is `ClipEditorTab.Rigs`. The UXML
  element names (`tab-new-rig`, `new-rig-pane`) are unchanged. "New Rig" survives as the targets
  column's create-mode title.
- `RigAssetUtility` gained `AddTargetToRig`, `RemoveTargetFromRig`, `SetTargetTag` and
  `SetRigSourcePrefab`.

## [0.22.0] — A75 — clip sets tab

### Added

- **Clip Sets is a tab**, in the strip beside New Rig — the toolbar's "New Set" button is gone.
  A catalog column lists every clip set in the project; selecting one opens it for editing on the
  right, and a **New** button starts a create flow instead.
- **Editing a set applies each tick immediately.** A searchable, check-boxed list of every clip in
  the project sits beside the open set; ticking adds the clip, unticking removes it, each as one
  undo step, with a **Ticked only** filter to narrow the list to the set's own members.
- **Creating a set** names it, resolves a live "Will create …" path as you type, and starts from
  whatever clips you tick before pressing Create — the save folder is remembered across sessions
  (`EditorPrefs`, validated against the project on read).

## [0.21.0] — New Rig source preview

### Added

- **The New Rig tab shows the prefab you are cutting the rig from.** The form moves into a
  fixed-width column on the left and a viewport fills the rest, rendering an inert copy of the
  assigned prefab on the toolkit's shared preview camera — orbit, pan, look and fly, dolly, wheel
  zoom, `F`, double-click reset, and a rail Reset Camera button.
- **The target list and the picture are the same choice.** A ticked node renders as authored; an
  unticked one greys back to a translucent shell, and a rail toggle drops it from the view entirely
  so only what the rig will carry is left. Clicking a row boxes that node in the viewport and makes
  `F` frame it, which is how a path like `Visual/MaleUnitVisual/Pelvis/Torso` becomes a part you can
  point at.

### Fixed

- **The VAT bake preview is released when its host window closes.** Neither host disposed the panel,
  so every close leaked a `PreviewRenderUtility` and a copy of the source hierarchy, and a tick
  arriving after disposal could build a second one.
- **A long node path no longer pushes the New Rig tag button out of its row**, and with it the
  horizontal scrollbar under the whole target list. The path truncates and the full one is in the
  row's tooltip.

## [0.20.0] — A74 — preview viewports

### Added

- **The Actor Editor viewport has the Clip Editor's camera.** Left-drag orbit, middle-drag pan,
  right-drag look with W/A/S/D + Q/E flying (Shift faster), Alt + right-drag dolly, wheel zoom, `F`
  frames, double-click and a rail Reset Camera button return to head-on. The gesture state machine
  moved out of the Clip Editor window into a standalone `PreviewCameraNavigation`, driving any
  `IPreviewCameraRig`, so three viewports (Clip Editor, Actor Editor, VAT Bake) now share one
  implementation instead of three.
- **A matching icon rail on the Actor Editor viewport** — Reset Camera, Billboard, Ragdoll — reusing
  the Clip Editor's own overlay classes. No gizmo modes: there is nothing to move, rotate or scale
  in this tab. The Ragdoll toggle is now a manual override alongside the composer's own trigger, and
  snaps back off with the reason shown when a preview refuses to ragdoll.
- **A live preview in the VAT Bake panel.** The form moves to a fixed-width column; a new pane beside
  it renders the baked `runtimeMesh` through the package's own VAT shader, driven by the texture set
  just written, with its own camera rail, a transport, a clip picker and a frame readout — a wrong
  bake is seen, not inferred from a log line. A translucent **source ghost** — the real skinned mesh,
  posed independently on a preview-scene copy — overlays it so a drift between the bake and the
  source shows as a double image. Space/Home/End/arrow keys work on both the standalone `VatBakeWindow`
  and the Clip Editor's own VAT Bake tab.
- **Create Sample Tentacle.** One button in the VAT Bake panel writes a small procedural tentacle
  rig, clip, clip set and rig asset, so the preview above has something to bake and show inside a
  minute on a project with no VAT content of its own.

### Changed

- **The VAT Bake preview shows the source before anything is baked.** Assigning a Skinned Mesh puts
  the subject on screen at rest; baking and pressing play moves the *baked* mesh; the **Ghost** toggle
  lays the still-at-rest source over it, so how far the bake moves reads against a pose that does not.
  The ghost no longer animates in lockstep with playback.

### Fixed

- **The VAT Bake preview opens where every other viewport in the package does.** It used to frame
  `VatClipRange.bounds`, which no bake has ever written, so a zero-sized box slammed the camera to
  its minimum orbit distance at the origin — inside the mesh. The preview now frames the runtime
  mesh that is actually drawn whenever the range's box is unmeasured, and `PreviewOrbitCameraRig`
  carries the Clip Editor's own opening pose: aimed at chest height rather than at the floor, and
  backed off far enough to hold what the lift pushed down the frame. Changing clip no longer
  re-frames, so an orbit set up to compare two clips survives the switch.
- **The preview pane draws its grid and backdrop before anything is baked.** Its per-frame tick used
  to return early with no texture set loaded, leaving the viewport blank — a working 3D view read as
  a broken pane.
- **The transport row holds still while the frame counter counts.** The row is `space-evenly`, so a
  readout that gained a digit re-spaced every control beside it; counting readouts now reserve a
  fixed width.
- **Bone-flavour VAT skinned wrongly through the shipped crowd shader.** `VatMeshPreparer` packed two
  influences into `UV1` as `(index0, index1, weight0, weight1)`, but `ToolkitVatCrowdUnlit` wires
  `UV1` into the VAT Bone Skin node's Bone Indices and `UV2` into its Bone Weights — so the shader
  read two weights as bone indices and its weights from a channel the mesh did not have, rendering a
  mesh that inflates with distance from the root. Indices now go to `UV1` and weights to `UV2`, four
  influences each. **Re-bake any bone-flavour texture set made before this.**
- **Baking left the source rig posed.** The bake sampled inside `AnimationMode`, and stopping
  animation mode did not restore the rig — every bone stayed at the last sampled pose, a silent edit
  to the user's scene. The baker now snapshots each transform's local position, rotation and scale
  before it starts and reapplies them last, so a bake is a read of the scene and nothing more.
- **The preview stranded a copy of the source rig on every domain reload.** The overlay copy is a
  `HideAndDontSave` object, which survives a reload while the reference to it does not. Copies are
  now tracked and unowned ones swept.
- **The sample tentacle had no material** and rendered magenta as soon as the preview drew it. It now
  ships with a URP Lit material, saved as an asset alongside its mesh so the prefab keeps both.
- **Scrubbing a bone-only clip moved nothing.** The preview's whole pose step returned early unless a
  baked clip registry existed, and the bone posing sat after that guard — so a skinned rig with no
  cutout targets, which builds no registry at all, scrubbed a timeline full of keys while the rig
  stood still. Bone tracks are authoring data that never enters the registry, and now pose without
  one. The window's render loop gated the sample call on the same registry, so it had to be ungated
  in two places before anything moved on screen. Socket markers moved after the bone pose as well,
  where they had been reading a skeleton that had not been posed yet.
- **The sample clip showed no keyframes in the Clip Editor.** Its motion lived in an imported
  `AnimationClip` behind `vatSource`, which the timeline does not draw — only authored tracks appear
  there. The wave is now authored as `boneTracks` (12 lanes, 11 keys), so it opens as real editable
  keys and still bakes: authored bone tracks are a VAT source in their own right.
- **A clip animated only from bone tracks never got its loop-safe frame.** The baker read `loopSafe`
  only when an imported clip was also named, so a fully authored clip baked one frame short and the
  shader had nothing to interpolate into across the loop point.
- **The sample's rig had no source prefab**, so dropping it into the Clip Editor's Skinned Source
  field produced an empty viewport and an empty Rig Hierarchy with no error — that field takes a rig,
  and the editor previews `rig.sourcePrefab`. The sample generator now writes the prefab first and
  mints the rig through `RigAssetUtility.CreateRig`, which points it at that prefab, and it leaves no
  object behind in whatever scene happened to be open.
- **The preview's Reset Camera button shows its icon.** The `Image` was built and styled but never
  parented, so the button rendered empty — and because the icon texture resolved, the text fallback
  never fired either. The **Ghost** toggle moves off the transport row and back into that rail, with
  a drawn ghost glyph of its own, and stops reading as lit after the preview is reloaded.

## [0.19.0] — profile-driven cutscenes: layers, auto locomotion, keyed-or-auto facing, marks that wait (A73)

### Breaking

- `CutsceneSlot.rig`/`.clipSets`/`.directionSet` are gone, replaced by `CutsceneSlot.profile:
  ActorProfileAsset` (`ResolvedRig`/`ResolvedClipSets` are the accessors every reader goes through).
  A cutscene keeps no copy of an actor's rig or clip sets any more — assign the same profile the
  actor plays in-game.
- `CutsceneClipBlock.clipId` is renamed `animationKey` and now names an `AnimationNameRegistry`
  entry, not a raw clip id; the entry's layer is derived from the bound actor's profile at play
  time, never authored on the block. `CutsceneClipBlock.loop` is now a `LoopMode` (was `bool`);
  `UseClipDefault` defers to the profile entry's own loop.
- `CutscenePlay.layerIndex` and `CutsceneApi.TopLayer` are removed, not deprecated. Both
  `CutsceneApi.CreatePlayRequest`/`CreatePlayRequestFromStage` drop their `layerIndex` parameter — a
  block now plays on whichever layer its own name resolves to.
- `CutsceneDirectionVariantsBlob`/`CutsceneClipBlockBlob.directionVariants` and the per-block
  direction-variant re-pick are gone; turning is the bound actor's profile's job now
  (`ActorFacingRepickSystem`), the same re-pick every other `PlayAnimation` already goes through.
  `CutsceneFacingVariants.Resolve`/`.SelectVariantClipId` are deleted (`AngleDegreesFromTravel`
  folded into `CutsceneBlobSampler`).
- Blob schema bumped to 6. No migration path — a pre-existing cutscene's slots need a `profile`
  assigned and their blocks re-authored by name; there is no automatic conversion from raw clip ids.

### Added

- **Layer rows.** One row per profile layer (`Base`…`Override`) replaces the single clip lane; a
  block plays by name on its entry's own layer, and two blocks on different layers never blend into
  each other. A row header's **+**/**■** icons add a block or a layer-stop key at the playhead; a
  stop key hands the row back to auto locomotion. Blocks whose key the profile lacks collect on a
  trailing **Unresolved** row instead of silently vanishing.
- **Auto locomotion.** `CutsceneLocomotion` (Enabled, Standing/Moving animation names, speed
  threshold) on every Actor slot: the Moving entry plays while the bound entity is actually
  displaced, the Standing entry once it stops, unless a block already claims that layer — authored
  always beats auto, and only an explicit stop key hands a layer back.
- **Keyed-or-auto facing.** `CutsceneFacingKey.mode` (`Fixed`/`Auto`, default `Auto`): facing derives
  from the mark being walked to or root travel unless a `Fixed` key pins it, and an `Auto` key hands
  control back. A resolved mark's arrival facing latches until the actor moves again or a `Fixed` key
  takes over — "auto while walking to the mark, keyed when they get there" is one beat. The resolved
  angle is now also written straight into `ActorFacing.facing` (folded onto the profile's own
  `turnDirections`), not only `CutsceneFacing` — a host with no facing system of its own still gets a
  turning actor.
- **Marks that wait.** `CutsceneMarkKey.waitUntilReached` derives a rendezvous hold at the mark's own
  issue time with no `CutsceneHoldMarker` to author by hand; the Marks row's new **+** button is the
  one-click "walk here and wait" default (position from the bound object, else the root lane sampled
  at the playhead, else the origin). The Mark inspector gained **Set From Scene View Pivot** and is
  re-ordered around the new field.
- `ActorProfileAsset.MaxLayerCount`-sized `CutsceneApi.LayersPerSlot`, a new internal
  `CutsceneSlotLayerState` buffer tracking each (slot, layer)'s active block, and
  `Runtime/Sampling/CutsceneLocomotionMath.cs` (`IsMoving`), shared by the runtime and the preview.
- Editor preview (`CutscenePreviewController.ComposeLayers`) reconstructs a `PlaybackLayer` array
  per scrub from the same per-row block-or-stop resolution the runtime uses
  (`Authoring/Build/CutsceneLayerStateResolver.cs`) and composites through the runtime's own
  `ClipSampler.CompositeLayers` — no second animation pipeline in the preview either.

## [0.18.0] — editor visual unification: one transport, one palette, boxed lists (A72)

### Added

- `ToolkitPalette` / `--toolkit-color-*` — one set of state, lane, marker and event colours shared
  by every tab, mirrored between C# and the stylesheet by `ToolkitPaletteTests`. Each event name
  gets its own colour (a hash of its registry key) in both the Clip Editor and Cutscene Editor
  timelines; selection is blue everywhere, yellow means holding.
- `ToolkitIcons` — the one place an icon button is built, with a text fallback for any icon that
  leaves Unity's set.
- `ITransportTarget` and `TransportCoreElement` — the ⏮ ◀ ▶ ■ ▶ ⏭ ⟳ run every transport bar
  inserts, behind one interface the Clip Editor, Cutscene Editor and Actor Editor implement. Space,
  ← →, Home and End now drive whichever tab is showing (they used to drive the hidden Clip Editor
  from every tab). Stop returns the playhead to where Play was pressed on every tab.
- `CaptionDragHandle` — the transport's caption-drags-the-field helper, shared.
- `toolkit-box` — boxed peers: actor layers (with an **eye** that writes `defaultActive`), cast
  rows, direction slots, New Rig candidates. Pane titles on every side pane.

### Changed

- **Cutscene Editor** takes the Clip Editor's shape: the transport is the middle strip on the
  timeline (Time and Speed as caption+field pairs, Zoom with All/Playhead beside them), a status
  row under it carries Key, Auto Key and Skip Holds, the top bar keeps only the asset, New and
  scene status, `+ Actor` / `+ Prop` moved into the Cast pane header, and the viewport's controls
  run down a left-edge rail (Move/Rotate/Scale, Frame, Shot, Drive Scene View). `Home`/`End` jump;
  `F`/`Shift+F` frame.
- **Actor Editor**: titled Layers / Preview / Actor Inspector panes, the transport under the
  preview (step and stop only; ⏮ is the old Reset), `+ Layer` in the Layers header, each layer a
  box with icon play/stop rows.
- **Clip Editor**: the transport words became the shared icon run with a new ■; Add Event carries
  its icon; Auto Key lights red while on; selected event pins keep their colour and take a blue
  stroke.

### Removed

- Per-tab transport styling (`cutscene-editor__transport*`, `actor-editor__layer-row*`) and the
  `defaultActive` checkbox — the eye is that field.

## [0.17.0] — Actor Editor: layers, animations, direction and ragdoll, mixed live (A71)

### Added

- **Actor Editor tab** (Clip Editor, alongside New Rig · Clip Editor · VAT Bake · Cutscene Editor),
  replacing the 2D Direction Sets pane: a layers column (bookended `Base`/`Override`, `+ Layer`,
  Up/Down reorder, a starter picker, `+ Animation` through the name picker, ▶/■ triggers, live
  dots, per-row scrub), an inspector column (profile/layer/animation blocks, a direction-dimension
  toggle with the slot queue and coverage readout, loop/speed/blend-in, a ragdoll trigger with an
  at-event picker), and a composited preview (every layer, mirrored west facings) with a header
  (profile field, validation badge, Reset, transport, direction slider). Double-clicking an
  `ActorProfileAsset` opens the tab with it loaded.
- **`ActorPreviewComposer`** (`Editor/ClipEditor/ActorEditor/`) — advances every active layer,
  detects marker crossings for at-event ragdoll triggers, re-picks directional layers on a facing
  change, and drives the ragdoll preview from the profile's own `Start`/`Stop` entries.
- **`ClipPreviewController.SetClipSets`** (many clip sets, replacing the single-set `SetClipSet`
  path) and **`SampleCompositedPose`** — poses the preview from a composited multi-layer buffer
  instead of one clip, with the same west-facing mirror `TransformSampleSystem` applies at runtime.
- **`PlaybackTimeMath`/`PlaybackCommandMath`** (`Runtime/Sampling/`) — the layer-advance and
  play/stop-command logic extracted out of `PlaybackTimeSystem`/`CommandApplySystem` so the editor
  preview and the runtime share one implementation; parity between them is a pinned test.
- **`DirectionSetAsset` inspector** — a plain property drawer over its `DirectionSlots`, reusing
  the direction-queue view the Actor Editor also uses.
- **Cutscene cast panel "Fill from Profile"** — one button per Actor slot writes an
  `ActorProfileAsset`'s rig and clip sets onto the slot.

### Removed

- The 2D Direction Sets pane (`DirectionSetsPanel`), its "Unit Context" seam
  (`IDirectionSetContextProvider`, `DirectionSetContextEntry`,
  `DirectionSetsPanel.SetContextProvider`), and `DirectionSetAssetOpener` — the profile *is* the
  context now. The host's `UnitDirectionSetContextProvider` no longer compiles until G5, on top of
  A70's existing red.

### Changed

- `ClipEditorTab.DirectionSets` → `ClipEditorTab.ActorEditor`; UXML element names
  `tab-direction-sets`/`direction-sets-pane` → `tab-actor-editor`/`actor-editor-pane`.

## [0.16.0] — actor profiles: layers, named animations, per-animation direction, ragdoll triggers (A70)

### Breaking — rig layers move to the actor profile

- `RigAsset.layers` / `LayerDefinition` / `RigAsset.MaxLayerCount` are gone. A new
  `ActorProfileAsset` (a new authoring asset) owns ordered playback layers
  instead, with `layers[0]` fixed to `Base` and `layers[^1]` fixed to `Override`
  (`EnsureBookends()`), and `MaxLayerCount = 8` moved onto it.
- `ActorAuthoring.rig` / `.clipSets` / `.startingLayers` (`StartingLayerState`) are gone, replaced
  by one `ActorAuthoring.profile` field naming an `ActorProfileAsset`. `RigTargetAuthoring.rig ==
  null` now inherits `profile.rig`.
- `DirectionSetAsset`'s five clip fields and its coverage methods moved onto a new
  `DirectionSlots` class, referenced as `DirectionSetAsset.slots` — `directionSet.southEast` is now
  `directionSet.slots.southEast`, and likewise for `GetSlot`/`SetSlot`/`TryGetEffectiveDirections`.
- `ClipRegistryBlob.layerCount` and its hash term are removed (registry schema bumps; the golden
  content hash in `ClipRegistryDeterminismTests` changes with it) — a registry is per (rig, clip
  sets) now, and layer count is per profile.
- `CutsceneApi.CreatePlayRequest`'s default `layerIndex` is now `CutsceneApi.TopLayer` instead of
  `0`, resolved per bound actor to that actor's own last playback layer.
- No migration path (directive): a project's rigs and actors need their layers, clip sets, and
  starting animations re-authored by hand onto an `ActorProfileAsset`. The game side of this
  cutover is tracked separately (G5) and is expected to fail until it lands — see `HANDOFF.md` §7.

### Added — Actor Profiles: layers, named animations, per-animation direction, ragdoll triggers (A70)

`Documentation~/actor-profiles.md` is the full reference; summary of what shipped:

- **`ActorProfileAsset`** (T3): rig, clip sets, `turnDirections`, and the fixed-bookend layer list
  above, each layer holding named `ActorAnimationDefinition` entries (clip or per-direction
  `DirectionSlots`, loop/speed/blend, an optional ragdoll trigger). `ActorProfileValidation` P1-P7
  judges layer shape, name identity, fill-pattern legality, and clip/ragdoll/starting-animation
  warnings.
- **`DirectionSlots` extraction** (T1): the five east-side clip slots and their fold/mirror logic
  moved out of `DirectionSetAsset` into a standalone, reusable class.
- **`AnimationNameRegistry`** (T2): a third `IVocabularyRegistry`, shaped like `TargetTagRegistry`,
  with its own settings page (**Project Settings ▸ DOTS Animation Toolkit ▸ Animation Names**) and
  generated `AnimNames` constants — an animation is always played by name, never by raw id.
  Game code plays by name.
- **`ActorProfileBlob` + `ActorProfileBuilder` + `ActorProfileApi.TryResolve`** (T4): the profile
  bakes to a blob sorted by animation key for binary-search resolve; the game's own
  `DirectionSetBlob.ResolveSlot` fold moved into the package as `DirectionSlotsBlob.ResolveSlot`.
- **`ActorBaker` seeds layers from the profile** (T5): `PlaybackLayer` buffer sized from
  `profile.layers.Count`, each layer optionally seeded by `startingAnimationKey` through the same
  resolve path `PlayAnimation` uses at runtime; adds `ActorProfile`, `ActorFacing`, and a disabled
  `ActorRagdollRequest` to every actor.
- **`PlaybackApi.PlayAnimation` / `StopAnimation` / `IsAnimationPlaying`** (T6): new
  `CommandKind.PlayAnimation`/`StopAnimation`, `AnimationCommand.animationKey`, and
  `PlaybackLayer.animationKey` (0 = a raw `Play`). `CommandApplySystem` resolves a named entry
  against `ActorFacing` and routes it to whichever layer the entry lives on; `StopAnimation` is a
  no-op unless that layer is still playing the named key.
- **`ActorFacingRepickSystem`** (T7): when host-written `ActorFacing.facing` changes, swaps a
  directional entry's clip in place (same time, no crossfade) on every layer currently playing it,
  and writes `appliedFacing`. `PartFacing` is untouched.
- **`ActorRagdollTriggerSystem` + `AnimEventOutput.animationKey`** (T8): honours a profile entry's
  `ragdollTrigger` at play or at a named event marker, only where `RagdollActor` is present; never
  adds `RagdollActor` to a rig that lacks it.
- **`CutsceneApi.TopLayer`** (T9): resolves per bound actor to that actor's own last playback
  layer, so a cutscene always targets the actor's top layer regardless of its profile's layer count.

### Changed — breaking (A69)

One suffix per static-class role across the public API, and the doc-comment volume cut from 25%
of source lines to under 6% (`<remarks>`, `<para>`, `<strong>`, `<em>`, and every architecture
section/amendment/Phase citation removed from shipped sources). Renames, old → new:

| Old | New |
|---|---|
| `AnimationCommandUtil` + `PlaybackQuery` | `PlaybackApi` (merged into one file) |
| `BillboardQuery` | `BillboardApi` |
| `ClipRegistryUtil` | `ClipRegistryApi` (`ResolveTargetIndex` → `TryResolveTarget`) |
| `CutscenePlaybackApi` | `CutsceneApi` |
| `ToolkitWorldControl` | `ToolkitWorldApi` (moved `Runtime/Systems/` → `Runtime/Api/`) |
| `StableIdUtility` | `StableIdMinting` |
| `RagdollTransformUtil` | `RagdollTransformMath` (moved `Runtime/Systems/` → `Runtime/Sampling/`) |
| `AnimationLodPolicy` | `AnimationLodResolver` (`LevelForDistanceSq` → `ResolveLevelForDistanceSq`) |
| `CutsceneSceneBindingUtility` (editor) | `CutsceneSceneBinding` |

Also: `PlaybackQuery.FinishedThisFrame` → `PlaybackApi.HasFinishedThisFrame` (a `bool`-returning
method with no `out` parameter reads as a predicate, not a `Try…`).

### Changed — Edit Prefab moved to the Rig Hierarchy header and became **Prefab**

It opened the rig's prefab but sat in the top bar, a row away from the tree it acts on and reading
as one more toolbar control among the clip set, the rig field and the tabs. It now sits beside the
**Edit** toggle in the Rig Hierarchy pane's header, next to the rows it opens, and the word "Edit"
in front of it was doing nothing the neighbouring toggle did not already say.

- The button chrome the Rig Hierarchy header gives its controls — a Toolbar type outside a Toolbar
  draws no background and no border — is now `.clip-editor__pane-chrome`, worn by both controls
  rather than baked into the rig-edit toggle's own rule. `.clip-editor__rig-edit-toggle` is down to
  the orange :checked tint that is actually about rig edit mode.
- **Prefab** is disabled whenever the rig has no source prefab, which is most of the time, so the
  chrome carries a `:disabled` background: the opaque one it paints would otherwise survive the
  dimming Unity applies to the label alone, and a disabled button would look pressable.

### Added — Cutscene visual authoring: clip blocks preview, a transport, and a cast panel (A58)

The Cutscene Editor previewed root motion and hand-keyed parts but **nothing of the clip lane**,
so a bound actor slid around the scene in its rest pose. The gap had been recorded as needing "the
baked clip registry a real actor bake produces"; that was wrong — `ClipRegistryBuilder.Build` has
always been callable in the editor, as the Direction Sets pane proves.

- **Clip blocks play in the Scene view.** Each actor slot builds its own `ClipRegistryBlob` from
  its `(rig, clip sets)` bind and samples every part through `ClipSampler.SamplePose`, composing
  against a rest pose taken by the same `RestPoseCapture` the bake uses. Loop phase, seam
  crossfades with the outgoing clip still advancing, sprite frames through `_ImageIndex` /
  `_AtlasFrame`, and part-track overrides layered on top. Registries are preview-scoped and
  disposed on exit; captured property blocks are un-written with the poses.
- **`CutsceneBlockTiming`** (new, `Runtime/Sampling/`): the one copy of the clip-block timing rules
  — seam blend duration, blend weight, local clip time, loop phase. `CutsceneTimelineSystem`
  derives its Play command's `blendDuration` through it, so the preview and the runtime player
  cannot disagree about what a block shows.
- **An editor play transport** with Play / Pause / Stop / Speed / Loop / Skip Holds. A hold marker
  stops the elastic clock and names the hold id it waits on until **Continue** — while the actors'
  own clips keep running under it, so looping clips keep cycling and the camera holds its shot.
- **A cast panel** beside the timeline: one row per slot with its binding state and Place / Bind /
  Select / Frame. `CutsceneSlot` gains `actorPrefab`, and **Place** instantiates it at the Scene
  view pivot and binds it in one Undo step, so an empty scene can be staged without leaving the
  tool. Selection syncs both ways with Unity's Hierarchy.
- **Facing is applied, not just displayed**: the resolved angle runs through `FacingResolver`
  against the slot's direction set to pick the east-side variant and the mirror flag, and the
  mirror is the same three negations `TransformSampleSystem` applies for `PartFacing.mirrorX`. A
  block is re-picked only when it already names a member of the direction set.

### Fixed — a clip added to a set mid-preview left the cutscene registry stale

The Cutscene Editor's registry rebuild guard compared clip-set references only, so dragging a clip
into a set while the tab was open left the registry one clip short and a block naming that clip
previewed nothing, with no error anywhere. It now compares the clips inside each set as well.

### Added — "New" button creates a Cutscene asset from the tab

The Cutscene Editor tab's toolbar now has a **New** button beside the Cutscene field, mirroring
`ClipEditorWindow.CreateClipSet`'s shape: asks where to save, creates the asset, and loads it —
so starting a cutscene no longer requires the Project window's Create menu.

### Added — Cutscene docs and Prop slot coverage (Phase G7)

`Documentation~/cutscenes.md` (linked from `index.md`): concept model, authoring workflow, scene
binding and Scene-view preview, baking, the runtime API, and recorded gaps. Prop slots — a bare
transform target with no rig and no clip lane — were already wired through every layer since G1;
G7 adds the one PlayMode fixture that had been missing, proving a Prop entity with no
`AnimationCommand`/`RigPartRef` at all still gets root motion through the runtime player.

**Phase G (multi-actor cutscenes) is feature-complete as of this release**: data model, the
Cutscene Editor tab, non-destructive Scene-view preview and keying, a camera lane with scrub
preview, baking to a `CutsceneBlob`, and the runtime player. Not yet judged by eye — see
`HANDOFF.md`.

### Added — Cutscene runtime player (Phase G6)

`CutsceneTimelineSystem` and `CutscenePartOverrideSystem` play a baked `CutsceneBlob`: clip blocks
become `AnimationCommand` Play requests (overlap = crossfade, exactly as authored), root/prop
transforms and the camera lane write directly, part-track overrides compose as an Override layer on
`TargetPose` between clip sampling and the transform write, and events emit through the same
`AnimEventOutput` shape a clip's own events use. Pause, speed, skip, and hold-release are host-driven
through `CutsceneControl`/`CutsceneHoldRelease`; `CutsceneApi.CreatePlayRequest` stands up a
request with its internal bookkeeping correctly sized. Skip jumps straight to the final segment's
final instant and fires every remaining `fireOnSkip` event, so a skipped cutscene leaves the exact
same world state as a fully played-through one — proved by a PlayMode test comparing both end states
directly rather than by inspection.

Also fixes a real correctness bug the two pose samplers shared: rotation was slerped between keys
through quaternions, which `ClipSampler`'s own documented reasoning already rules out for this
package (a slerp disagrees with the per-component Euler lerp the curve editor shows). Both samplers
now lerp Euler components and convert to a quaternion only at the point a consumer actually needs
one.

### Added — Cutscene bake (Phase G5)

`CutsceneBlobBuilder` bakes a `CutsceneAsset` to a `CutsceneBlob`, split into segments at hold
points so the runtime clock is `(segmentIndex, timeInSegment)` rather than one elastic value. No
embedded clip registry — a clip block's id resolves against whichever registry the bound actor
already carries from its own bake. A clip block is assigned to its start segment only and is never
clipped across a hold (decision G-D8), so a looping block's phase survives a hold release intact.
Unresolved clip/tag references warn and still bake, matching rules T2/T6's lenient philosophy.

### Added — Cutscene Editor camera scrub preview (Phase G4)

Scrubbing now moves the Scene view's own camera to the cutscene camera lane's pose ("Preview Shot"
toolbar toggle). Cut markers split the lane into independent interpolation windows (decision G-D7)
rather than blending across the cut. Placing the Scene view camera at an exact world position
needed its pivot/size relationship solved backwards — confirmed empirically against this Editor
version rather than assumed from memory.

### Added — Cutscene Editor Scene-view preview and keying (Phase G3)

Non-destructive scrub preview: scrubbing the cutscene timeline poses the real bound scene
GameObjects (root motion + tag-addressed part-track overrides), never a mirror, so Unity's own
Move/Rotate/Scale gizmo works on a selected actor for free. Entering preview captures every
affected transform; leaving it (tab switch, scene save, closing the panel, loading a different
cutscene) restores every one exactly. A "Key" button reads the live transform of whatever is
selected and writes it as a key at the playhead. Clip-lane playback and a real sprite-flip facing
preview are not previewed yet — both need the baked blob G5 introduces.

### Added — Cutscene Editor tab (Phase G2)

`Editor/ClipEditor/Cutscene/CutsceneEditorPanel` replaces the Cutscene Editor tab's placeholder: a
slot/lane timeline (clip blocks, root motion, facing overrides, tag-addressed part tracks, camera
keys and cut markers, events, holds) plus an inspector, everything routed through a
`SerializedObject` for Undo. Scene remember/open/warn flow and per-scene GameObject bindings.
v1 ships single-item drag only (no box-select) and a horizontally-scrolling header column rather
than a frozen one — see the panel's own remarks and `HANDOFF.md` for what that leaves for later.

### Added — Cutscene data model (Phase G1)

`CutsceneAsset` (new file in `Authoring/Assets`): named actor/prop slots, clip blocks, root
motion and facing-override keys, tag-addressed per-part keyed tracks, a camera lane, an event
lane, hold markers, and per-scene GameObject bindings. Data model only — no editor UI, no bake, no
runtime player yet; those are Phase G's later steps (`Vault/Archive/AnimationToolkit/Phase_G_Cutscene_Spec.md`).

### Fixed — Ctrl+Z undoes what you just did, in three places it did not

- **Undo was dropped whenever a field had focus.** The window checked "is someone typing?" before
  it looked at the keystroke, and a focused UI Toolkit window keeps the key — so declining it there
  was not deferring to a better handler, it was throwing the key away. A UI Toolkit field has no
  undo of its own, so Ctrl+Z did nothing at all right after any value typed into the inspector,
  which is exactly when it gets reached for. Undo and redo are now answered before that check. A
  running grab or scale still claims Ctrl+Z first, where it means "cancel this".
- **Moving a rig part wrote the prefab where undo could not follow.** With prefab mode closed, the
  edit went through a copy in a temporary scene that was thrown away before the undo stack could
  refer to it. A pose edit now writes the asset's own transform through the serialization layer,
  which does record — verified by reading the value back, so a refused write still falls through to
  the old route rather than silently leaving the part where it was. The viewport follows the undo
  too, where before it kept showing the pose that had just been undone.
- **A move made before keying is on the stack.** With Auto Key off a move is held, not written, so
  nothing on the undo stack described it and Ctrl+Z could not take it back — the one edit in the
  window undo could not reach. The held value now lives in an object the undo system can record, so
  a drag or a typed value is a step like any other, and Revert is one too.

### Fixed — an event's description is what the event picker shows on hover

Hovering an event in the picker showed the event's name a second time, under the name the row was
already displaying. It now shows the event's **Description** — the free-text note written beside it
in the registry — which is what that field was for and what the documentation has always said it
did; nothing read it before. An event with no description written yet says so, and gives its key.

### Changed — New Rig is a toggle, like VAT Bake

The toolbar's **New Rig** button is now a toggle that covers and uncovers the editor exactly as
**VAT Bake** does, and the panel's **Cancel** button is gone — pressing the toggle again is what
closes the page.

Nothing is torn down on the way out either: the source prefab you scanned, the nodes you ticked and
the tags you gave them are still there when you come back, where before every opening started from
an empty panel. Creating a rig still closes the flow and unticks the toggle.

### Changed — retagging a part in the inspector brings its animation along

Picking a tag on a part in the Clip Inspector's selection heading used to assign straight to the
field, so the timeline never moved and the part's keys were left on a tag it no longer wore. It is
now a real edit:

- **The keys follow the tag.** Every row keyed against the part's old tag — in *every clip of the
  open clip set*, not just the one on screen — moves onto the new tag, so the part keeps its
  animation under its new name. Where a clip already has a row on the destination tag, the two
  merge under the same rules the timeline's own retag uses: the arriving key wins a same-time
  collision, and a flipbook row whose frame settings differ stays put instead of being retuned.
  The whole sweep is one undo step, and a notification says how many rows moved.
- **The timeline updates**, so you watch it happen instead of seeing nothing.
- **A tag stays unique per rig (rule T1).** Giving a part a tag another part already wears now takes
  it off that part. It was possible to leave two parts wearing one tag, which every "which part
  wears this tag" lookup in the toolkit resolves by picking whichever it reaches first.

The timeline row's own part half is unchanged and deliberately does not carry keys: there you are
placing a row's tag on a part, and its keys are already where they belong.

Clip sets *other* than the open one are not rewritten. A second set keyed against the old tag on the
same rig will read `(no tagged part)` until it is retagged in its own window.

### Changed — the transport bar's groups are separated by space, not by rules

The vertical lines between the transport bar's groups are gone; the spacing is unchanged.

### Changed — the track name column is readable at any width

A row's name no longer has to fit in 170 pixels to be read:

- **Drag the strip between the names and the lanes** to widen or narrow the name column. Where it
  is left is remembered per user, the way the window's dock splits already are, and a narrowed
  window borrows width back from the column rather than squeezing the lanes to nothing.
- **A name too wide for the column wraps** onto a second line, `→ Part` reading as its own line
  under the tag, instead of being cut off mid-word. A wrapped row is exactly two lanes tall, so its
  keys stay beside it and every row below it stays on its own lane.

### Changed — the timeline row is the binding surface (amendment A56)

A track header now reads `tag → rig part`, and both halves are pickers rather than labels:

- **Click the tag** to move the whole row — its keys — to another tag. Picking a tag another keyed
  track of the same kind already binds merges this row into that one (same-time collisions keep the
  moved key; a flipbook merge is refused when the two tracks' frame settings differ). The
  inspector's track-tag button routes through the same operation, so the two surfaces agree.
- **Click the part** to choose which part of the open rig wears the row's tag. This edits the
  *rig*: the old wearer is untagged (a tag is unique per rig, rule T1) and every clip set sharing
  the rig follows the keys to the new part.
- **A keyed row without a tag is no longer possible.** Creating a Transform or Flipbook track on an
  untagged part now tags the part first — reusing the registry tag named like the part, or minting
  `Name`, `Name 2`, … — whether the track comes from Add Component, the first key, or a paste.
  Tracks from older assets that still carry `tagId == 0` read `(assign tag)` and both halves open
  the tag picker until one is assigned; the track-binding picker's "(none)" row is gone, since a
  keyed track has nothing legal to clear to. A rig *part* may still be untagged until keyed.
- The `T `/`S `/`B ` kind prefixes are gone from row names; the kind moved into the row tooltip.
- Select a track's keys from the row's empty background (binding rows) — the halves now pick.

### Changed — a timeline row is named by its tag, and only keyed tracks get one

The Clip Editor's track headers now read **tag first, rig part second**, the part dimmed beside it:
the tag is what the clip stores its keys against, and the part is only where that tag lands on the
rig currently open. A track's channels or flipbook mode moved into the row tooltip to make room.

- A **track with no keys gets no row.** It writes nothing at any time, so it is a component waiting
  for its first key rather than a curve — make that key from the part's own **Key** button in the
  inspector, which never needed a lane. The status line counts what is hidden and says so.
- A tag **no part of the open rig carries** still gets its row and its keys, marked `(no tagged
  part)` — it plays on a rig that does tag a part that way (rule T2 is skip, not fail).
- A **target-bound track** (the `tagId == 0` sentinel) keeps its row beside the part it drives.
  Its keys are real and play, so hiding it would take authored work off screen. (A56 above renamed
  its tag half from `(untagged)` to `(assign tag)` and made the state impossible to create.)
- **Focus mode now resolves a tag-bound track through its tag**, via the same
  `ClipComponentModel.FindTargetByTag` the component stack and keying already share, instead of
  reading the track's stale `targetId`. Selecting a part whose tag a track binds no longer hides it.

## [0.15.0] — cutscene correctness, marks, attach, holds, editor polish, docs (A61–A68)

### Added

- `CutsceneStageAuthoring`/`CutsceneStageBaker` bind a `CutsceneAsset`'s scene cast to entities in
  one baked `CutsceneStage` + `CutsceneStageBinding` buffer; `CutsceneApi.TryFindStage`/
  `CreatePlayRequestFromStage` are the host's read side (A61).
- An attach lane: `CutsceneAttachMarker`/`CutsceneDetachSignal`, socket or root attach with both
  mechanisms cleared before either applies, a host-space detach impulse, and hide-while-attached
  rendering via `DisableRendering` (A63).
- Marks and rendezvous holds: `CutsceneMoveToMark` orders a host's own movement toward a position
  and judges arrival itself; a hold auto-releases once every ordered slot has arrived, and a mark
  also merges into its slot's root lane so editor rehearsal and runtime playback agree (A64).
- Holding events (`CutsceneEventMarker.holdUntilReleased`, `CutsceneApi.TryGetCurrentHoldId`),
  `ICutsceneEventInspectorProvider` for host-authored event payload editors, `CutsceneFacing` (a
  host-mapped facing angle plus per-clip direction-set variants), and per-block `speed`/
  `clipStartOffsetSeconds` (A65).
- Cutscene Editor polish: multi-select/multi-drag/box-select via `CutsceneItemAddress`, a clipboard
  (`CutsceneKeyClipboard`), Auto Key, a shared curve editor for transform/camera keys (A66); viewport
  click-select, an in-tab transform gizmo, a frozen timeline header column, and navigation parity
  with the Clip Editor (A67).
- `Documentation~/cutscenes.md` rewritten for the shipped feature, a new
  `Documentation~/cutscene-api.md` member reference, and a `Samples~/Cutscene` host sample (A68).

### Fixed

- Six runtime/editor-preview disagreements surfaced by a two-segment (multi-hold) cutscene: motion
  into a hold being lost, an unkeyed root lane teleporting to the world origin, a crossfade losing
  its blend across a hold, `CutsceneControl.speed`/`.paused` not reaching bound actors' clip layers,
  a block authored at a hold's release firing one frame late, and `CutsceneCameraPose` unable to say
  "not driven this frame" (A62).
- A mirror point now flips its whole tagged subtree instead of a nested one cancelling it, and
  root-travel facing is measured from +X toward +Z to match every consumer instead of from +Z (A65).
- Bound inspector fields rebuilding the timeline directly from their own change event, which ended a
  drag on a cutscene inspector number field after about a pixel (A66).

## [0.13.0] — rig-centric binding (Phase F)

**Breaking. There is no migration, and none is planned** — the data hierarchy was upside down and
this corrects it before real animation content exists. Old serialized `ClipSetAsset.rig` and
`ClipSetAsset.eventKeys` values silently drop on load, and every actor must be re-pointed by hand.

### Changed — clips, sets and rigs are independent; only an actor pairs them

A clip set used to pin one rig, a clip recorded the rig it was authored against, and an actor derived
its rig from its one set. All three couplings are gone. An actor names its **rig** directly and a
**list of clip sets**, and that is the only place in the data model where motion and skeleton meet.
Which dense target a track drives is resolved at bake against that actor's rig; everywhere else a
track is simply a tag and some keys.

- **`ActorAuthoring`** gains `rig` (required) and replaces `clipSet` with `clipSets`. Its inspector
  offers the rig, the set list, and a starting-layer clip dropdown drawn from the merged union.
- **`ClipSetAsset.rig` is gone, with no editor-only replacement.** A set records nothing about any
  rig — not even which one it was last opened on.
- **`ClipAsset.rig` is gone.** A clip records no rig either. It lines up with whatever rig it is
  played on, by tag.
- **The Clip Editor's two toolbar pickers are independent.** Its **Rig** is window state, written to
  no asset and surviving a domain reload and a re-dock the way the open clip set does. Swapping the
  set no longer swaps the rig, and swapping the rig no longer empties the clip list — pointing one
  set at a second rig to see which of its tracks line up is now a normal thing to do.
- **`ClipSetAsset.eventKeys` is gone.** The `ProjectSettings/` vocabulary has been canonical since
  A52; a per-set override was a second source of truth with no remaining reason.
- **The registry is built per (rig, set-list) bind**, from the union of every bound set's clips —
  deduplicated by asset, sorted by clip id, with the set list canonicalised so its order can never
  matter. `ClipRegistryBlob.setKey` now holds the bind key: the rig's stable id XOR-folded with every
  bound set's.
- **`SchemaVersion` → 9.** The layout does not change shape, but a version-8 blob's `setKey` and a
  version-9 bind key are different identities for the same bytes.

### Changed — an id-bound track that does not resolve is now a skip, not a failure (rule T6)

The exact mirror of T2 on the id-bound half. A set applied to a second rig legitimately carries
tracks only its home rig declares, so a hard error at bake would ban the scenario this release
exists for: the track is skipped with a warning naming the clip, the track, the id and the rig
(**V38**). It cannot be an error: with no rig recorded on a clip, "wrong id" is not a fact anything
can establish — only "does not line up with the rig in hand".

- **V02 narrows to VAT tracks.** VAT is the one binding that cannot be lenient, because a VAT texture
  encodes one mesh's vertex motion and cannot retarget, so a VAT track naming a target the bound rig
  does not declare is still an error.
- **V24** (billboard tracks) is judged against the bound rig, and skipped when there is none.
- **`ClipValidation.ValidateClip` judges no binding at all**, and a null rig passed to `ValidateBind`
  means "unbound", not "broken" — a set inspected on its own reports only what a set can answer
  alone, because having no rig is its ordinary state.
- **V06 is retired.** There is no set rig for a clip's rig to disagree with. The rule number is not
  reused.
- **V05 and V11 now span the union.** Two independently authored sets meeting on one actor is the
  first time a clip-id collision across sets is possible; it is an error (V05), and one clip
  registered by two bound sets is a warning (V11).
- Phase F's spec calls the new rule "T4"; that name was taken by the existing V37, so it ships as
  **T6**.

### Changed — new tracks default to tag-bound on a tagged part

Under the rig-centric model tag-binding is the primary authoring intent, so a track created on a part
that already carries a tag binds by that tag; one created on an untagged part still binds by target
id. A creation default only — nothing already authored is rewritten, and the binding button still
flips either way.

### Changed — the Mirror Clip action takes its rig from the Clip Editor

`Create Mirrored Clip` used to read the mirror-pair table off `clip.rig`. It now takes the rig an
open Clip Editor is showing, and refuses with a message when none is open — mirroring against a rig
nobody chose rebinds every track to ids that rig does not have, and the result opens, plays, and
animates nothing.

### Added — VAT textures are stamped with the rig they were baked from

A VAT texture encodes one skinned mesh's vertex motion and cannot retarget, so it is the one thing a
set cannot share. `VatTextureSetAsset` gains `sourceRigKey`, written by the VAT bake, and the bake
panel gains an explicit **Rig** field (offered from the Clip Editor's, when one is open) now that no
asset names one.

- Binding a set whose textures name a different rig is an error (**V40**), not a skip: a wrong-mesh
  VAT is never wanted, and the failure it causes is invisible to tests and obvious to a player.
- A key of 0 — anything baked before this field existed — passes, consistent with no migration.
- Two bound sets each supplying a VAT texture set is an error (**V39**); a registry addresses one.

## [0.12.0] — target tags and shared clips (amendment A51)

### Added — clips can now travel between characters that tag their parts the same way

Until now, a clip's tracks bound rig parts by their random per-rig stable id, so a face animation
authored against one character could never play on another — its ids meant nothing there, and the
part simply did not animate, with no warning anywhere. A track can now bind by **tag** instead: a
project-wide vocabulary of roles (`Jaw`, `EyeL`, `WeaponHand`) that any rig's targets can claim, so a
clip authored once against a role plays on every rig that tags a part the same way.

- **`TargetTagRegistry`** — the project's tag vocabulary, modelled on the existing event-key
  registry: a stable id that a track binds to, paired with a freely renameable label. Renaming a tag
  never repoints a clip; deleting one does, loudly (rule T3), because a dangling reference is a
  different fact from a rig that simply lacks the part (rule T2, a warning, not an error — one
  "reactions" clip can cover a roster of rigs that genuinely differ).
- **Zero setup.** Both the tag registry and the event-key registry now auto-create under
  `ProjectSettings/` the moment anything asks for one — no asset to create, no field to wire up
  first.
- **No registry to assign, for either vocabulary.** Every hand-assigned `TargetTagRegistry` field
  (the Clip Editor toolbar, the rig inspector's Target Tags section, the New Rig wizard) is gone —
  `VocabularyRegistryProvider`'s project-wide instance is the only source. Add, rename and remove
  rows from **Project Settings → DOTS Animation Toolkit → Target Tags** / **Event Names**, the same
  list the picker's own **Edit tags…** / **Edit events…** row opens.
- **One searchable picker for both vocabularies.** Selection only, never free text: a filtered list,
  an inline **Create tag "…"** / **Create event "…"** row guarded against case-insensitive
  near-duplicates, and an **Edit tags…** / **Edit events…** row into the registry itself. A tag or an
  event name is typed in exactly one place — the registry — and picked everywhere else.
- **Generated constants.** Each registry's inspector has a **Generate … Constants** button, writing
  a `public const` C# file so game code says `TargetTags.Jaw` / `AnimEvents.Footstep` rather than a
  magic number — the same pattern `ClipSetAsset`'s clip-id constants already used. A rename
  deliberately breaks compilation for anything still referencing the old name: loud and located,
  instead of a silent repoint.
- **Tagging lives on the rig hierarchy you're already looking at**, in the Clip Editor, not only in
  a separate list in the `RigAsset` inspector — map the rig, then tag the parts, without leaving the
  view you author clips in.
- **The Events lane is now one lane per event name.** Same-time events with different names used to
  pile into one row with click-cycling to reach the one you wanted; `Footstep` and `Damage` landing
  on the same frame now draw as two rows.
- **No editor surface shows a raw tag id or event key any more**, except one deliberate exception: a
  dangling reference after its row was deleted renders as `(unresolved 0x1A2B3C4D)`, because that
  number is the only thing left that makes the row findable.
- **Bake-time only, no runtime change.** A tag-bound track resolves to the same dense target index a
  target-bound one always has — the bake decides how a binding is expressed; the runtime never asks.
  No blob layout change, no new component, no PlayMode archetype change.
- Validation gains T1 (a tag used twice on one rig), T2 (a tag-bound track whose tag no target on
  this rig carries — a warning, surfaced in the Clip Editor's validation badge), T3 (a tag id the
  registry no longer names — an error), T4 (a clip shared by more than one clip set that still binds
  by target id, so it will not travel — a warning), and T5 (registry tag ids unique and non-zero).

See [`sharing-clips.md`](Documentation~/sharing-clips.md) for the authoring workflow.

### Changed — the part tag moves to the clip inspector; the picker's Edit affordance is now a pinned button

Owner directive, reversing where the previous entry put the part-tag control. Retargeting is
something you read in the clip inspector, beside the clip's own tracks, not in the structural
hierarchy tree — so the tag button moves from each hierarchy row onto the far edge of the same
part's selection heading in the inspector, one per selected part. The hierarchy tree goes back to
being labels only.

- **`RigAssetEditor`**'s Target Tags section and the searchable tag/event picker are unaffected —
  same popup, same rig-level `RigTargetDefinition.tagId` it always wrote. Only the hierarchy-row
  entry point is gone.
- **The picker's Edit… button is now pinned beside the search field**, not the last row of the
  list. A long vocabulary used to push it further down the panel with every entry; it is now one
  fixed target regardless of vocabulary size, and the row list scrolls inside a capped-height area
  instead of growing the panel past the window.

### Changed — vocabulary constants regenerate automatically; no button, no save dialog (amendment A54)

Owner directive: *"I don't wanna have to barely do that... auto deal with all that stuff for me."*
The **Generate … Constants** button and its save-file dialog are gone. The first time a row is
added, removed, or a name field loses focus, the constants file is written to a fixed path under
`Assets/Generated/DotsAnimationToolkit/` and kept in sync automatically after every such edit from
then on — nothing to click, nothing to ask where.

- A same-content rewrite is skipped, so an edit that changed nothing does not touch the file's
  timestamp or trigger an `AssetDatabase.Refresh` on every keystroke.
- If the fixed destination is ever wrong for a project, set
  `IVocabularyRegistry.GeneratedConstantsPath` directly on the registry asset — there is no UI for
  it any more.

### Fixed — a project vocabulary's name field silently refused every keystroke

`VocabularyRegistryProvider`'s auto-created registry instances used `HideFlags.HideAndDontSave`,
which also marks the object not editable — every bound `PropertyField` rendered but rejected every
click and keystroke. Changed to `HideFlags.DontSave` (`HideInHierarchy | DontSaveInEditor |
DontSaveInBuild`), which keeps the instance out of the scene and the asset database without making
it read-only.

- **`VocabularyPicker`'s row list now stays live** while a separate `VocabularyQuickEditWindow` or
  the Project Settings page edits the same registry, via a new
  `VocabularyRegistryProvider.RegistryChanged` event — including an add or remove, which has no
  field to bubble a rename's `FocusOutEvent` from.
- ~~**Clip preview render no longer clobbers an in-progress UI Toolkit drag.** `ClipPreviewController`'s
  render call now saves and restores `GUIUtility.hotControl` around `BeginPreview`/`EndPreview`.~~
  **Reverted — this change was itself the bug.** Assigning `GUIUtility.hotControl` releases the mouse
  capture rather than merely recording a value, and UI Toolkit's pointer capture is synced through
  it. Restoring the pre-render value 30 times a second dropped the captured pointer within ~33ms of
  any gesture starting: buttons stopped firing `clicked` (so pickers never opened) and every drag
  ended the instant it began. See the comment now standing in its place.

### Added — every number on the transport bar scrubs

Length, FPS, Frame, Time and Speed are dragged by their captions: press on the word and pull. The
captions are standalone labels rather than the fields' own — the bar is a compact strip, and a
`BaseField` label carries an inspector's width — which meant these five numbers had no drag zone at
all, since a field's dragger lives on its own label. Each caption is now handed to a real
`FieldMouseDragger`, so the sensitivity, the acceleration and the shift/alt modifiers are Unity's
own rather than an imitation, and the caption shows the slide cursor to say so.

- **FPS and Frame step whole numbers.** Frame already did; **FPS is now an `IntegerField`**, which is
  what the value has always meant — the frame count it defines is rounded to an integer
  (`ClipAsset.FrameCount`) and a VAT bake turns it into a whole number of texture rows. A clip
  carrying a fractional rate reads back rounded, and is rounded the first time the field writes it.
- **Length and FPS keep their delayed typing.** A delayed field's drag writes only the displayed text
  and commits on release, so `isDelayed` is lifted for the length of a drag and restored after —
  typing "0.5" still cannot collapse the clip to a millisecond between two keystrokes.
- **A drag on either is one undo step**, not one per mouse move, and no longer rebuilds the timeline
  on every move.
- The Frame and Time readouts no longer overwrite themselves while being typed into.

### Fixed — dragging a number field in the Clip Editor died after about a pixel

A drag on any numeric field's label started, moved once, and stopped; the viewport did not follow it
until the drag ended; and with auto-key off it never followed at all. Three separate faults, all now
fixed.

- **The field was being destroyed under the mouse.** A drag handle captures the pointer on the
  element itself, so removing that element from the panel releases the capture and ends the gesture.
  Several fields rebuilt the pane they live in from their own value-changed callback — the part and
  bone transform blocks and the flipbook index fields rebuilt the inspector outright; a socket's
  offset and layer fields rebuilt the hierarchy, whose selection notification then rebuilt the
  inspector. Those rebuilds are now refreshes in place where a refresh suffices, and every remaining
  one is deferred until the gesture ends. The guard is central rather than per-field, so a field
  added later cannot bring the bug back by forgetting.
- **The preview could not refresh during a drag.** The registry rebuild was debounced on a trailing
  edge alone, and a drag re-stamped the timer faster than it could elapse — so the settle never
  arrived until the drag stopped. It now also refreshes on a max wait, giving a live viewport while
  still collapsing a finished gesture into one last rebuild.
- **A held, unkeyed edit reached nothing.** With auto-key off the value is held rather than written,
  and the preview samples the built registry, which knows only committed keys — so the numbers moved
  and the character did not. The held pose is now applied on top of the sampled one, composed exactly
  as an Override transform track composes (section 5.11).
- **Two stale-capture bugs found alongside.** The billboard block's fields and the transform blocks
  each closed over sibling values sampled when the block was built, so editing one channel wrote a
  stale value back over another that had been changed since. Both now read their siblings off the
  fields on screen.
- Editing a socket's offset no longer destroys and recreates every socket marker on each mouse move;
  markers are re-placed, which is all an offset change invalidates.

### Changed — event authoring reaches tag parity (amendment A55)

Event authoring had fallen behind target-tag authoring. Closed the gap by routing events through the
exact same surfaces tags already use:

- **Add Event opens a searchable picker** instead of guessing which event to place — pick an
  existing one, or type a name and choose **Create event "…"**. Works correctly on an empty registry
  for the first time; there is no more `(unresolved 0x…)` lane from a guessed key.
- **The event registry's inspector now hand-builds its rows**, matching the target-tag registry: an
  inline rename field, the key shown alongside a maskable/pulse-only note, and a **Remove** button
  behind a confirmation naming how many markers use it. Unlike a tag delete, this can never fail a
  bake — the dialog says the key becomes unresolved, not that anything breaks.
- **Event lane headers gained a right-click menu**: add a marker to that lane at the playhead, select
  every marker on it, re-point the whole lane to a different event at once, or delete the lane.

No change to `EventMarker`, the blob, `ClipRegistryBuilder`, or any runtime code. Names are
authoring-only; a rename or delete cannot invalidate a baked clip.

## [0.11.0] — the ragdoll (amendment A50)

### Added — ragdolls, authored on the rig hierarchy and falling in the billboard plane

A ragdoll is a **box per bone**, added as a component in the Clip Editor to any
node the hierarchy shows — an authored part, a bare grouping transform, or an
imported skinned bone. There is no second hierarchy: a body's parent is its
nearest ragdolled ancestor, so the rig you already have *is* the articulation,
and there are no joint objects to place.

**The default mode falls inside the character's own plane of existence, and that
is the point of the feature.** A billboarded cutout has no meaningful world-space
"down" — orbit the camera and world gravity would drag it sideways out of its own
plane and edge-on into invisibility. `Planar2D` therefore constrains translation
to the billboard plane and rotation to that plane's normal, and takes gravity
from the frame `BillboardResolveSystem` resolved *this frame* via
`BillboardQuery`. The character falls down the screen, and keeps falling down the
screen as the camera orbits, because the frame turns with it. The ragdoll and the
renderer cannot disagree about facing, because there is one answer and both read
it — the reason A44 published `resolvedRotation` in the first place.

- **Authoring** — `RagdollBodyDefinition` rows on `RigAsset`, beside
  `billboardRoots` exactly as that field's own doc comment predicted. Box centre,
  size and rotation in node-local space; mass, damping, restitution and friction;
  a hinge range for `Planar2D` and swing/twist for `Spatial3D`, both always
  stored so switching modes to look never destroys tuning. Inertia is derived
  from the mass and the box rather than authored, because a box has a closed form
  and asking anyone to type an inertia tensor is asking for a wrong one.
- **Clip Editor** — a rig-scoped `Ragdoll` component with the full field stack,
  wireframe boxes for every body with centre/face/rotation handles on the
  selected one, and the toolbar's **Ragdoll** toggle finally wired: it captures
  the pose, freezes the playhead, simulates, and restores the pose exactly when
  switched off. Editor-only test scenery lives in Project Settings, never on the
  rig, so a shipped rig never carries somebody's test box.
- **Solver** — an XPBD solver in `Runtime/Sampling`, pure static Burst functions
  taking plain structs, exactly as `ClipSampler` and `BillboardMath` are. That is
  what lets the editor preview call the *same* functions the runtime job calls,
  and `RagdollPreviewParityTests` keeps them honest.
- **Runtime** — five systems in a new `AnimationToolkitRagdollSystemGroup`,
  ordered after `BillboardResolveSystem` (the gravity frame must be this frame's)
  and before `SocketResolveSystem` (or a sword in a ragdolling hand lags a
  frame). One enableable `RagdollActor` is the entire public control surface;
  an optional `RagdollLaunch` throws it.
- **World collision is optional and costs non-users nothing.** Contacts arrive
  through a buffer a *provider* fills. `DotsAnimationToolkit.Runtime.Physics` is
  a separate assembly that Unity excludes wholesale when `com.unity.physics` is
  absent, so **the package still declares no physics dependency** — and the core
  solver names no physics type at all, which is also what lets it run in the
  editor preview where no physics world exists. Without the package the world is
  one plane at `RagdollConfig.fallbackGroundHeight`.

**Corrections made during the build, recorded because each was a real defect:**

- **A contact must re-derive its penetration on every solver iteration.**
  Re-applying the probe's once-measured `distance` across all six iterations
  *injects* energy instead of removing it — a body climbed from −0.16 to +89
  units/s over ~200 frames and never settled. Nothing in the solver's own test
  suite could see it: determinism, joint limits and the plane invariant all hold
  perfectly while energy is being pumped in. It took a runtime settle test.
- **The plane projection runs last in each iteration, not third.** Contacts
  introduce a small out-of-plane component, so projecting before them holds the
  planar invariant only on average.
- Three fields the design omitted outright and the implementation could not do
  without: a joint's `parentAnchorOffset`, a contact's `bodyIndex`, and the
  plane's `planeOrigin`.

### Limitations

- **A VAT/skinned actor does not ragdoll at run time**, and this is structural
  rather than unfinished: its skeleton exists only as texels, so there is no bone
  entity to move. It authors and previews fully — which is where the boxes and
  limits are judged — and keeps playing its baked clip in game. A bone-addressed
  body therefore *never* resolves at bake, and is reported at info level rather
  than as an error, precisely so it is not confused with a genuinely broken
  address. `rigged-characters.md` no longer says "no ragdoll blending" flatly.
- Self-collision is box-vs-box only; contact response is linear (no spin from a
  corner landing); a ragdoll has no timeline and cannot be keyed or baked.
- The shipped physics probe casts along gravity, so a wall a body is drifting
  sideways into does not register.
- The preview derives rest-relative orientation from the on-screen pose rather
  than the authored rest pose, so toggling on mid-animation can show a first-frame
  limit correction the runtime would not produce.
- **`Spatial3D` is present in the solver and the data model but is not
  finished** — its editor surface is incomplete and the axis twist is measured
  about is still an open question. Treat it as unfinished.

### Breaking — `BillboardNodeAddress` is now `RigNodeAddress` (Phase D0, the ragdoll work)

The billboard-root address struct is generalised to name a third kind of node: a
skinned bone by name, which the ragdoll body list needs and billboarding never
did.

- **`BillboardAddressKind` → `RigNodeAddressKind`**, gaining `Bone = 2` beside
  the existing `RigTarget = 0` and `HierarchyPath = 1`, whose numeric values are
  unchanged. **`BillboardNodeAddress` → `RigNodeAddress`**, gaining a
  `boneName` field; `kind`, `targetId` and `hierarchyPath` keep their names.
  `BillboardRootDefinition.address` keeps its field name — only the type's name
  changed under it.
- **This is a public API break for anything compiling against 0.10.0** — any
  code naming the old types by name fails to compile until it picks up the new
  names.
- **Existing serialized rigs are unaffected.** Unity writes a plain
  `[Serializable]` struct inline as its fields; the type name only reaches the
  YAML for a `UnityEngine.Object` subclass or a `[SerializeReference]` field,
  and `RigNodeAddress` is neither. No `.asset` needs re-saving and no migration
  runs.
- A billboard root that authors the new `Bone` kind is rejected at validation
  (rule V25 / the ragdoll spec's V-R8, `Error`): billboarding has no bone path.

### Fixed — validation errors sat on top of the 3D preview, twice

A clip set part-way through being built is *supposed* to be invalid, so the
window spent its most-wanted space on saying so. Two separate renderings of one
rule set, neither of them optional:

- `ClipRegistryBuilder` throws a `ClipValidationException` whose message is every
  offending rule on its own line, the preview controller put that whole dump in
  `StatusMessage`, and the status line is a wrapping label immediately above the
  viewport. Three findings meant four lines of pane the rig no longer had —
  permanently, with no way to dismiss it.
- The validation badge listed the same findings again, in different words and a
  different order, stacked under its button inside a `Toolbar` that is one
  control tall.

**Now there is one list, it is off by default, and it is over the preview rather
than above it.** The badge's summary button is its switch and shows a pressed
state, the list hangs in a corner of the viewport frame capped at 60% of it and
scrolls past that, and the scene stays visible and orbitable everywhere the panel
is not. The status line says one sentence naming the problem and pointing at the
button; anything thrown that *isn't* a validation failure still reports in full,
because nothing else in the window would surface it. The status line also
collapses when it has nothing to say, instead of holding an empty row open.

### Fixed — a box select could not be started in the empty half of the timeline

A band begins on whatever element the pointer went down on, and under the last
track row there was no element: the lane column stopped where the tracks
stopped, and everything below it was the scroll view's own background. So the
part of the timeline with the most room to drag a box out in was the one part
that would not start one. On a clip with three rows that was most of the pane.

- **The key area now fills itself with ghost rows** down to the bottom edge —
  empty rows, striped in the tracks' own alternation so the reading of the grid
  carries on, and shaded past the clip's ends by the same code the lanes use so
  the clip boundary is one line all the way down.
- **They are selection targets, not decoration.** Pressing one clears the
  selection and scrubs exactly as pressing empty lane space does, and dragging
  from one draws a band. There is no track underneath to key, so a double click
  there scrubs rather than adding a key nothing could show.
- The strip is sized against the scroll view's *viewport*, never against the
  lane stack it sits in — the stack is as tall as its own contents, so measuring
  it would have the rows making room for themselves, one scrollbar at a time.

### Fixed — Edit Prefab was disabled from the moment the window opened

The button is enabled only when the toolbar's Rig field holds a prefab, and that
state was computed at bind time — when the field is empty — and then never
again. Assigning a rig left a button that swallowed clicks in silence.

**The failure locked itself in.** The only other refresh runs after returning
from a prefab round trip, which is exactly what the dead button prevented, so
nothing in an ordinary session could ever re-enable it.

- `OnSkinnedSourceChanged` now refreshes it. That handler is the only place the
  rig field changes, and the field is the only thing the state depends on.

### Changed — one spacing rule for every run of buttons

The top bar had drifted into per-control inline padding and a hand-placed margin
here and there, and those margins read as deliberate grouping when they were
only leftovers: the gap before VAT Bake said "these two belong apart" about two
controls that belong together.

- **`.clip-editor__bar-action` is now the only thing that sizes a control in a
  run of them** — one padding, no gap, no inline overrides. It is shared by the
  top bar and by Snap / Auto Key at the head of the key area, so the two rows
  cannot drift apart from each other.
- **A run is a segmented strip with one hairline between controls, and the same
  hairline capping each end.** Removing the margin alone was not enough: flush
  neighbours drew their borders side by side, and the doubled line looked like
  the spacing that had just been removed. Each control now borders both edges
  and overlaps its neighbour by a pixel, so the two borders land in the same
  column. The ends need no hand-placed cap and stay right through a control
  being added, reordered, or — like Quantize Keys — hidden.
- **Edit Prefab is a `ToolbarButton`.** It was a plain `Button` wearing the
  pane-action class among ToolbarToggles, so it carried a different height,
  border and hover state from everything beside it. `Q<Button>` still resolves
  it, because `ToolbarButton` is one. Quantize Keys moved the same way.
- The section labels keep a wider left margin — it separates *groups* of
  controls rather than two controls — and that now lives in the stylesheet, so
  both labels cannot drift apart from each other. Fields stay out of the runs
  for the same reason: an object field or the pivot dropdown carries its own
  frame, which inside a flush strip would read as a seam.

### Changed — Quantize Keys sits with Snap and Auto Key

It was in the transport bar, among the controls that answer "when". It does not
answer "when": it rewrites authored key times, and it appears at all only when
some key is off the frame grid — which is the same kind of statement Snap and
Auto Key make about what an edit will do next.

- **It is now the first control of the status row's group**, at the head of the
  key area it edits. Leading the group rather than trailing it matters because
  it comes and goes: right-aligned, it grows leftwards into the status line's
  slack, and Snap, Auto Key and the pivot hold their place instead of sliding
  out from under the pointer when the count changes.

### Added — the Clip Editor's views are reachable from the prefab stage

Edit Prefab docks the Clip Editor into the Scene view's tab group on the first
trip, on purpose: a floating window sits above everything and has to be dragged
aside. The cost is that the Scene view coming forward puts the Clip Editor
behind it, top bar and all — so switching back meant hunting for the tab.

- **A Scene view overlay, "Clip Editor"**, with two buttons: back to the
  timeline, or straight to the VAT bake tab. Both leave the prefab stage open,
  so they switch context rather than ending it.
- **Navigation only, never state.** Mirroring a toggle into the Scene view would
  put its value in two places, and the copy out there is the one nobody would
  think to update.
- A prefab stage is a scene the Scene view opens and no window of ours can hold
  one, so "keep the top bar visible while editing the prefab" has to mean
  putting the bar's exits where the user already is.

### Added — the VAT bake panel is a tab of the Clip Editor

Authoring a clip and baking it were two windows, which meant the loop of bake,
look, adjust, bake was a window-management exercise. It is now a toolbar toggle.

- **`VatBakePanel` is a `VisualElement`**, carrying the UI and the bake that used
  to live in `VatBakeWindow.CreateGUI`. `VatBakeWindow` is what is left: a menu
  entry and a host. The Clip Editor hosts the same panel, so a bake produced from
  either is the same bake — the only arrangement in which that stays true.
- **The tab covers the dock rather than replacing it.** Hiding a
  `TwoPaneSplitView` gives it a geometry pass at zero by zero, and a split that
  clamps its fixed pane against a height of nothing keeps that number: you would
  come back to a collapsed pane with no handle to drag it out. Covering touches
  nothing, so the playhead, the selection and all three split boundaries are
  where you left them. That is what makes switching back and forth worth doing.
- The panel is built the first time the tab is opened, not at window bind time.
- **The open clip set is offered to the panel's Clip Set field, not imposed on
  it.** Only an empty field is filled. A host that pushed its selection in on
  every switch would make that field impossible to hold against it.
- `VatTextureSetAsset`'s "Open VAT Baker" button and the menu entry are unchanged.

### Added — a Ragdoll toggle in the toolbar, not yet wired to anything

A place for dropping the previewed rig under its own physics — ground contact,
self-collision — to check whether a pose still reads on impact.

**Nothing reads it yet, and the tooltip says so.** The toolkit cannot borrow a
host game's ragdoll: the conformance scan forbids a package naming a host's
namespaces, and a package that only worked inside one project would not be one.
Previewing a drop means the toolkit growing its own simulation in the preview
scene, so the toggle lands first and the simulation follows.

### Changed — Snap and Auto Key move down beside the scale pivot

The scale pivot moved to the status row over the key area for a reason that
applies just as well to these two: it says what an edit *here* will do, so it
belongs where the editing happens rather than in the bar that identifies the
clip set and the rig. Snap and Auto Key were the two left behind.

- **Both toggles now sit on the timeline's status row**, in the order Snap,
  Auto Key, scale pivot, in a group held against the right edge. The auto left
  margin that used to be on the pivot alone moved onto the group, so the three
  travel together instead of the pivot drifting away from them.
- The group does not shrink; the status line beside it is what gives way as the
  pane narrows, exactly as it already did for the pivot on its own.
- They are still bound in `BindToolbar` — `Q` searches the whole tree, and every
  toggle in the window being resolved in one place is worth more than each
  binding sitting in a method named after the row it landed in.

### Changed — the transport bar spans the timeline instead of clustering in the middle

The bar was centred on its own contents, which left every group in one dense
clump with dead space either side of it, and at that width the separators
between groups were carrying the whole job of telling them apart.

- **The bar stretches the width of the pane** and distributes its groups with
  `space-evenly`, so the end gaps match the ones between groups: the set still
  reads as centred, but each group has room of its own.
- The two inline `align-self` overrides in `ClipEditorWindow.uxml` are gone.
  Layout for this window lives in `ClipEditorWindow.uss` and an inline style is
  the one thing there that cannot be overridden from it.

### Changed — Billboard goes on anything, with nothing to satisfy first

Adding a Billboard was refused unless the rig could already "address the node",
which meant a previewed prefab hierarchy had to be loaded to read a path
against. The reasoning was that an empty path silently names the prefab root, so
a root added without a hierarchy would billboard the wrong node.

Two things wrong with that. A hierarchy-node row **only exists when a hierarchy
is loaded** — the tree is built from the previewed instance — so the condition
could never be false for anything selectable, and the gate only ever fired in a
hand-built unit test. And an empty path is an address rather than a missing one:
it names the prefab root, and billboarding the whole actor is an ordinary thing
to want.

- **`ClipObjectRef.billboardAddressable` is gone**, along with the check in
  `CanAdd`. Put Billboard on an object and that object faces the viewer;
  everything beneath it comes along, because everything beneath it is a
  transform child riding on the parent it was already riding on. There is
  nothing further to decide, so there is nothing further to refuse.
- `ClipObjectRef.Bone` loses its trailing `billboardAddressable` argument.


### Changed — keys copy and paste between objects, bringing their components with them

The key clipboard held the *index of the track* each key came from and pasted
them straight back into the track at that index. That made copy/paste a way to
duplicate keys in place and nothing else: pasting onto a different object was
not something the buffer could express, and pasting into a clip whose tracks
were authored in a different order landed the keys on whatever part happened to
be sitting at that index.

- **The buffer holds objects and components now.** What is copied is "this
  object's transform" and "its second flipbook", not "track 4". Paste resolves
  those against the hierarchy selection, so Ctrl+C on one part and Ctrl+V with
  another selected moves the animation across. With nothing selected the keys go
  back where they came from, which is what Ctrl+D has always meant.
- **A destination missing a component gets one.** The components are what the
  keys need in order to exist, so paste creates them — including declaring an
  unclaimed hierarchy node a rig part, exactly as the Add Component menu does.
  `ClipKeyPasteResult.touchedRig` reports when a paste wrote the rig so the
  window records undo on both assets rather than half the edit.
- **A created track inherits the source's settings** — a sprite track's mode,
  slice space and base index, a transform track's blend op and channel mask. A
  relative sprite key pasted onto a track based at 0 when it was authored
  against 32 addresses a different block of the texture array. Settings are
  never stamped onto a track that already existed, which would retune animation
  the paste was not asked to touch.
- **Poses cross between the two transform kinds.** A part is keyed on a
  transform track and a node by name, so `ClipKeyConversion` (new) converts a
  pose either way — Euler degrees to quaternion and back — and the destination
  decides which. `ClipComponentModel`'s promotion path uses the same converter.
- **Bone keys are copyable at all**, which they were not: the buffer knew about
  transform, sprite and event keys only, so a selection of bone keys copied as
  nothing.
- **Both halves report what they did.** Copy says how many keys from how many
  objects; paste says how many landed, how many components it added, and how
  many keys were dropped because a component could not be created. A paste that
  silently writes fewer keys than were copied shows up much later as a channel
  nobody remembers losing.
- `ClipComponentModel.CollectInstancesOfKind` is public, for callers that want
  one kind rather than the whole stack. Adopting a part no longer blanks its
  `sourceNodePath` when the caller has no previewed hierarchy to offer one.


### Changed — every object has a transform, and any component goes on any object

Three things the component stack got wrong. Transform was an add-on you could
forget to add, though posing is the main way both cutout parts and skinned bones
get animated. Flipbook was refused on anything the rig had not already declared
a part — so a plane sitting in the prefab hierarchy could not take one, for a
reason that is about the data model rather than about animating. And the Add
Component menu printed each kind's description beside it, turning a list of five
choices into a wall of prose to re-read every time.

- **Transform is intrinsic.** Every object's stack opens with its transform,
  keyed or not, and it carries no remove button — there is no state in which an
  object has no transform. Which kind it gets follows the object: a part is posed
  on a `TransformTrack`, anything else on a `BoneTrack`
  (`ClipComponentModel.TransformKindFor`). The track is minted by the first key,
  the way a part's already was; the header reads "not keyed" until then.
  Add Component now offers Flipbook, Billboard and Socket, and nothing else.
- **Any add-on goes on any object.** Adding a part-bound component to a node the
  rig declares no part for declares one — `ClipComponentModel.PromoteToRigTarget`
  mints a `RigTargetDefinition`, names it after the node, and records the node in
  the new `RigTargetDefinition.sourceNodePath`. The node's row then *is* that
  part: it shows the part's components, its tracks find it in the timeline, and
  the flat rig-target row is suppressed so one part never appears as two rows.
- **A part already named after the node is adopted rather than duplicated**, which
  is the link a rig authored before `sourceNodePath` existed has. Bone keys on a
  promoted node are carried onto its transform track, converted from quaternion to
  the Euler degrees a transform key stores. When the part it adopted is already
  keyed they cannot be merged safely, so the bone track is left alone and shown as
  a second block on the stack — a track that animates the object with no way to see
  it would be worse than a stack with two transform blocks in it.
- **Descriptions moved onto hover.** `ClipComponentPicker` (new,
  `Editor/ClipEditor/Components/`) replaces the `GenericDropdownMenu`: a list of
  names, with a card beside it showing what the hovered kind does, and why it
  cannot be added when it cannot. Unavailable kinds stay listed and dimmed. The
  selected object's own description ("skinned bone", "rig target") moved onto the
  heading's tooltip for the same reason.
- **`RigTargetDefinition.sourceNodePath`** (new) is authoring data for the editor
  only — no bake or runtime path reads it, exactly like `RigAsset.mirrorPairs`.
  The scene binding is still `RigTargetAuthoring.targetStableId`. Existing rigs
  leave it empty and behave exactly as before.


### Changed — the clip inspector is a component stack

Selecting an object used to produce a fixed panel: a transform block, then every
flipbook track, whether or not the object had either. It now lists what the
object actually carries, as components you add and remove.

- **`ClipComponentModel`** (new, `Editor/ClipEditor/Components/`) — the rules:
  which kinds an object can carry, which it already has, and what adding or
  removing one does to the asset. Pure over `ClipAsset`/`RigAsset`, no window
  state, no undo — the caller owns both — so the rules are testable without a
  panel. `ClipComponentModelTests` covers them.
- **Presence is derived, never stored.** An object has a Transform component
  exactly when a transform track is bound to it. No list to keep in step with
  the tracks, no serialized schema change, and no migration: a clip authored
  before this opens showing precisely what it animates.
- **Kinds:** Transform, Bone Transform, Flipbook, Billboard, Socket. Flipbook and
  Socket may repeat on one object; the rest are one to an object, because two of
  either is a validation error whichever wins the bake. A kind that does not fit
  is listed disabled with the reason rather than omitted.
- **Adding is separate from keying.** Add Transform and the object has an empty
  transform track — valid, bakeable, and unkeyed. Tracks used to appear the first
  time somebody happened to drag a field.
- **Removing deletes the track**, after a prompt that names the key count. An
  empty track goes silently; a socket always asks, because it is rig structure
  something in a scene may be attached to.
- **Easing stays out of the stack** — it belongs to a key, not an object. A
  selected key now shows its object's stack, then the key's own block.

### Changed — sockets are components of what they follow

- A socket is added to the bone or part that is its source, from that object's
  **Add Component** menu, and edited there. Its binding is stated rather than
  offered: rebinding is removing it and adding one where it belongs.
- **Socket rows are gone from the hierarchy tree.** Clicking a socket's marker in
  the viewport selects its source and puts the gizmo on that socket; **Move in
  View** does the same from the component.
- **The clip inspector lists every socket on the rig** with what it follows.
  Resolvable ones offer Select Source; an unresolved socket has no object to live
  on, so this list is where it is rebound or deleted — the one thing removing the
  rows could otherwise have hidden.
- **+ Socket** in the hierarchy header still exists and now routes through the
  same call, so there is one set of rules about what a socket may hang off.

### Added — billboard tracks are authorable, as a component

- **`ClipBillboardEditing`** (new) — read and write a billboard track at a time,
  with the split the data model requires: angle and blend weight eased between
  keys, `enabled` held from its key the way a flipbook index is (A43). Covered by
  `ClipBillboardEditingTests`.
- **The Billboard component is the billboard root**, not a track on one. Adding
  it declares the node a root; its body animates how much, creating the track on
  the first edit the way a flipbook makes its first key; removing it clears the
  root and takes the tracks that addressed it, since a track bound to a root the
  rig no longer declares fails V24 and animates nothing. Rig-scoped, and badged.
- **Billboard keys still have no timeline row** — they are authored in the
  component, and the block says so rather than implying the dopesheet shows them.

### Removed — the hierarchy pane's + Socket and + Billboard buttons

Both were the only way to create things that are now components, and a second
door with its own rules. `Add Component ▸ Socket` and `Add Component ▸ Billboard`
on the object itself replace them; the row's context menu keeps `Billboard/Add`
and `Billboard/Remove`, routed through the same calls so there is one rule set
and one confirmation. The rig asset's own inspector still lists and edits sockets
as it did.

### Changed — key easing is a curve with presets

The clip inspector's **Interpolation** enum is now a **Curve** dropdown over
named presets plus the curve itself, always on screen.

- **Presets:** Linear (the default, and the enum's default, so an untouched key
  and a key set to linear are the same key), Hold (Step), Ease In, Ease Out,
  Ease In Out, Smooth, Snap, and Custom.
- **Picking a preset writes the cheapest representation of its shape** — a fixed
  `Interpolation` where one exists, a Bézier where it does not — so the runtime
  keeps evaluating a switch rather than a solve wherever it can.
- **Dragging a handle turns any preset into a custom Bézier**, seeded from the
  cubic that matches the shape already drawn, so the curve follows the pointer
  instead of jumping. A fixed mode's handles are drawn dimmed until then.
- **The widget plots every mode through `ClipSampler.Ease`**, not just Bézier, so
  the drawn curve is the played curve for all of them. Step is drawn as a hold
  and a riser rather than sampled, because the sampler short-circuits it.
- **The key's raw `interpolation` and handle fields no longer appear twice.** The
  generic property drawer's copies are skipped; the curve is the one control.
- **Fixed:** a key inserted inside a hand-shaped Bézier segment inherited the
  mode but not the handles, and an all-zero handle pair reads as linear — so
  keying inside a custom curve silently flattened it. Handles now travel with
  the inherited mode.
- `BezierCurveEditorElement` is now `EasingCurveEditorElement`, and the new
  `EasingPresets` table is covered by `EasingPresetTests`.

### Changed — every shader is a Shader Graph now (amendment A46)

The package shipped three hand-written `.shader` files and no graphs. It now
ships three graphs and no `.shader` files, plus the reflection-node library
they are built from.

- **`Shaders/Nodes/`** — six Shader Graph nodes over the package's own
  standalone includes: `ToolkitBillboardVertex`, `ToolkitVatBoneSkin`,
  `ToolkitVatVertexFetch`, `ToolkitFlipbookSliceUV`,
  `ToolkitFlipbookSliceIndex`, `ToolkitFlipbookAtlasUV`. They search under
  **DOTS Animation Toolkit**.
- **`ToolkitSpriteUnlit.shadergraph`** — atlas flipbook + billboard, alpha
  clipped. Replaces the hand-written sprite shader.
- **`ToolkitSpriteUnlitArray.shadergraph`** — the `Texture2DArray` slice-mode
  variant. A separate graph rather than a keyword branch, which is how the host
  keeps `2DShader` and `2DArrayShader` apart.
- **`ToolkitVatCrowdUnlit.shadergraph`** — bone-matrix VAT skinning.
- **Removed:** `ToolkitSpriteUnlit.shader`, `ToolkitVatCrowdUnlit.shader`,
  `ToolkitCompositeExample.shader`.

**Section 6.3's displacement rule is now satisfied by construction.** Shader
Graph emits one vertex description and every pass calls it, so a pass cannot
silently skip the displacement the way a hand-written one could. The sprite
graph displaces in all eight passes — including GBuffer, MotionVectors and the
two picking passes, which the hand-written shader never declared at all.

`ShaderConformanceTests` was rewritten rather than repointed. It used to count a
helper's name in the shader *source*, which proved the author had typed the call.
It now reads each pass's real generated code through the public
`ShaderUtil.GetShaderData` and asserts the displacement is present in every one —
what actually ships, not what was written.

**Migration:** materials keep working. Reference names are unchanged
(`_MainTex`, `_BaseColor`, `_AtlasFrame`, `_BillboardParams`, `_Cutoff`,
`_ImageIndex`, `_MainTexArray`, `_VatBoneTex`, `_VatTexelParams`, `_VatFrameA`,
`_VatFrameB`, `_VatBlend`) and the per-instance ones are still per-instance, now
via Shader Graph's hybrid declaration rather than a hand-written
`UNITY_DOTS_INSTANCING_START` block. A material bound to a deleted `.shader`
must be rebound to the corresponding graph.

**`ToolkitCompositeExample` is gone without a replacement, deliberately.** Its
purpose was to demonstrate the hand-written DOTS instancing block and
displacement-in-every-pass. Shader Graph does both automatically, so the example
had nothing left to teach; the contract it documented lives in
`shader-contract.md`.


### Added — billboarding is a hierarchical rig feature (amendment A44, phases D3-D6)

Billboarding is now an authorable, inheritable property of the rig hierarchy.
Any node can be a billboard root; everything beneath it inherits that root
unless it declares one of its own — so a character can billboard as a whole
while the item in its hand billboards independently. See
`Documentation~/billboarding.md`.

- **Roots reach entities.** `ActorBaker` resolves the rig's roots against the
  prefab hierarchy into a `BillboardRootElement` buffer on the actor, ordered
  shallowest first. Parts get a `BillboardMember` naming their nearest ancestor
  root by id. A rig that declares no roots bakes nothing.
- **`BillboardResolveSystem`** turns each root after the pose is applied, reading
  rest orientations through live transforms so a nested root sees its ancestor's
  freshly written rotation and cancels it rather than composing on top of it.
- **`BillboardQuery`** exposes the resolved world-space frame in one hop, and
  `ToBillboardSpace` maps world gravity into it. This is what the ragdoll work
  consumes instead of recomputing facing.
- **Keyable on the timeline** — angle offset, blend weight, and enable/disable,
  as a fifth track kind. The highest active layer carrying a track for a root
  wins.
- **Clip Editor** — right-click a hierarchy row to make or clear a billboard
  root. Roots are marked in the tree and inheriting nodes are marked more
  faintly, with the source root named on hover. The viewport shows billboarding
  live against its orbitable camera, calling the same function the runtime does;
  a toolbar toggle turns it off so the authored pose can still be inspected.
- **Rig asset** — a Billboarding section for tuning roots once they exist.

**Breaking:** `ActorBillboardSystem` and the `ActorBillboard` component are
removed. The whole-actor billboard is now a root at depth 0, and
`ActorAuthoring`'s billboard checkbox still bakes one — unless the rig already
declares a root for the actor root, in which case the rig wins.

**Behaviour change:** the billboard facing sign is corrected in both the CPU and
shader paths. The facing vector is now the direction a node's local +Z must
point — *away* from the viewer — matching the host game and Unity's
`PrimitiveType.Quad`, whose visible normal is on -Z. Content already using
`Full` or `ScreenAligned` will render the other way round from before. This is
the one item in A44 no test can settle, because whether a quad shows its face or
its back depends on a mesh the package cannot see.

**Evaluation order, stated because it decides what animated rotation means:**
pose is composited, pose is applied, billboarding applies on top. At full blend
weight the billboard replaces a node's animated rotation outright.

### Added — billboard orientation maths (amendment A44, phase D2)

`BillboardMath` is the whole of billboard orientation as pure functions, and the
single implementation the runtime job, the Clip Editor preview and the billboard
frame query all share. Nothing calls it yet; D4 wires it to a system.

- **`BillboardSettings`** — one parameter block carrying a root's configuration
  and the two channels a clip can key. A default-constructed value is inert, so
  a block nobody filled in leaves the pose alone.
- **`BillboardMath.TryResolve`** — facing, axis constraint, angle offset, snap
  wheel, arc clamp and blend, in that fixed order. Returns false when there is
  nothing to apply, and the caller then leaves the transform alone.
- **Snapping and clamping are measured from the node's rest orientation**, not
  from the world, so both travel with an animation that turns the node — which is
  what eight-direction sprite art means. Only the rotation *about the reference
  axis* is quantised or limited; a tilted rest pose survives untouched.
- **The clamp outranks the wheel.** At the arc boundary the result may sit off a
  snap step: the clamp is a constraint, the snap is a look.

**The facing sign is corrected here**, per A44: the facing vector is the
direction the node's local +Z must point — *away* from the viewer, matching the
host game and Unity's `PrimitiveType.Quad`, whose visible normal is on −Z. The
package previously used the negation. `ScreenAligned` now reproduces
`quaternion.LookRotation(cameraForward, up)` exactly, and there is a test that
says so. **This changes how existing `Full` / `ScreenAligned` content looks**;
the shader path still carries the old sign until D4.

### Added — billboarding becomes a rig property (amendment A44, phase D1)

Billboarding is being generalised from one flag on an actor into an authorable,
inheritable property of the rig hierarchy, so a character can billboard as a
whole while a held item billboards independently. This entry covers the
authoring data model only; resolution, the runtime system and the keyable clip
tracks land in later phases.

- **`RigAsset.billboardRoots`** — the nodes of a rig that turn to face the
  viewer, and how. Billboard configuration lives on the rig so it travels with
  it and is shared by every actor instanced from it. Empty for a rig that never
  billboards, which bakes nothing and costs nothing.
- **`BillboardRootDefinition`** — mode, constraint axis, angle offset, optional
  snapping (`snapSteps`, `snapOffsetDegrees`) and optional arc clamping
  (`clampArcDegrees`), plus its own `BillboardRootId`. Clip billboard tracks
  will bind to that id rather than to the addressed node, so re-pointing a root
  at a different node keeps the animation authored against it intact.
- **`BillboardNodeAddress`** — addresses a node either by a rig target's stable
  id or by hierarchy path. Two kinds because the rig has two kinds of node and
  only one has an id: `RigAsset.targets` is flat, and the hierarchy a billboard
  inherits down is the authoring prefab's transforms. A grouping node that is
  nobody's animatable part has no id to offer.
- **`BillboardMode.AxisConstrained`** — turn about an arbitrary authored axis.
  `Upright` is exactly this mode with the axis `(0, 1, 0)` and keeps its own
  value. Existing mode numbers are unchanged; they are shared with
  `_BillboardParams.x` so the CPU and shader paths cannot drift.
- **Validation V21, V22, V23** — an address that names nothing, two roots on one
  node, and an axis-constrained root with no axis. Path addresses are resolved by
  the entity bake, which holds the prefab; rig-scope validation cannot judge them
  and does not pretend to.

`RigAsset.EnsureStableIds` now identifies each of its id-bearing lists
independently. It previously returned early on the first null list, which would
have let a rig with no sockets ship billboard roots that no clip could bind to.


### Added — event windows: events that are a *state*, not just a pulse

An event marker can now hold a window open for a duration, so gameplay can ask
"is this actor inside its damage frames right now?" on any frame, not only on the
one frame the marker fired.

The two channels come off the same authored marker and answer different
questions:

| Channel | Component | Answers | Use for |
|---|---|---|---|
| Pulse (existing) | `AnimEventOutput` buffer | "it just happened", with `intParam` / `floatParam` | Footstep and impact **sounds**, spawning a projectile, VFX one-shots |
| Window (new) | `AnimEventMask` component | "it is happening now" | Damage/hit frames, invulnerability, "is committed", parry windows |

- **`EventMarker.windowSeconds`** — 0 (the default, and what every existing clip
  carries) keeps a marker pulse-only. Above 0 it opens the event's bit in
  `AnimEventMask` for that long.
- **`AnimEventMask`** — an enableable component holding one bit per event key.
  The key/bit mapping is arithmetic (`bit n` is key `16 + n`), so keys 16–79 can
  hold windows and keys above 79 stay pulse-only. Test it with
  `AnimEventMaskKeys.IsOpen(mask, key)`; the component is disabled whenever
  nothing is open, so consumers chunk-skip idle actors for free.
- **`EventWindowSystem`** rebuilds the mask from scratch every frame from each
  layer's current time. Nothing is accumulated or counted down, which is what
  makes an interrupt close its windows with no cancel path: a Play command swaps
  the clip, the next rebuild reads the new clip's markers, and the interrupted
  swing's damage window is simply not set again. Scrubbing, reverse playback and
  PingPong reflection stay correct for the same reason.
- **`AnimEventKeyRegistry`** — an optional, authoring-only asset naming a
  project's event keys, assigned on the clip set. With one, the Clip Editor picks
  events by name (`ApplyDamage`) instead of by number; without one it edits raw
  keys exactly as before. It is never baked, so renaming or reordering events
  cannot invalidate a baked clip.

### Added — the Clip Editor authors all of it

- Event keys draw larger than pose keys, and a translucent bar behind each one
  shows how long its window runs, so a hit frame's duration lines up visibly
  against the poses around it.
- Selecting an event marker now gets purpose-built fields — event name/key,
  window **in frames**, and the two payload params — instead of the generic
  struct drawer. The window edits in frames at the registry's reference rate and
  stores seconds, so a window lasts the same wall-clock time on every machine.

### Fixed

- Placing an event marker on the timeline no longer creates it with `eventKey`
  0. That is the reserved "invalid" key, so a marker placed and left alone failed
  validation rule V09 — the clip broke at bake purely for having been authored.
  New markers take the clip set's first registered event, or key 16.

### Fixed — the shipped sample did not compile, and produced invalid assets

Both defects were invisible for the same reason: **`Samples~` is excluded from
compilation**, so nothing in the project ever built the sample and no test could
have caught either. Found by copying it into a temporary assembly under the
project's asset root and compiling it, then running it and validating what it
produced.

- `QuickStartActorBuilder` still wrote `scale = new float2(1f, 1f)`. Schema 6
  made `TransformKey.scale` a `float3`, so the only sample the package ships had
  been a compile error since that change landed.
- Its asmdef was missing a `Unity.Collections` reference, which any assembly
  referencing `Unity.Entities` needs — a second compile error behind the first.
- The generated rig's **target ids were all 0**, so the sample produced a clip
  set failing validation rules V02 and V05. `CreateInstance` runs the asset's
  lifecycle hooks while `targets` is still empty and `AssetDatabase.CreateAsset`
  fires none of them, so nothing ever minted them.

### Changed — `RigAsset.EnsureStableIds()` is public

The id-minting gap above could not be closed from a sample, and cannot be closed
by a user's build script either: the method was `internal`, and the package's
`InternalsVisibleTo` list is contracted to the Editor and test assemblies only.
Any script that builds a rig from code — `CreateInstance`, assign `targets`,
save — needs to mint the row ids itself. It is idempotent and safe to call twice.

Rig targets and sockets are the only identities in the package that live inside a
list a caller populates after construction, so this is the one authoring asset
that needs a public entry point.

### Added — a `Composite Actor` sample

Generates an actor using **two techniques at once**: cutout limbs on transform
tracks and a flipbook face on sprite tracks, from one clip on one timeline, plus
a socket and an event marker carrying a window. Quick Start shows how to get
something on screen; this shows the claim the package's design is actually built
around and that a reader is most likely to disbelieve.

The flipbook's `Texture2DArray` is generated too, so the sample ships no binary
fixtures. Verified by running it: the generated clip set validates clean and
bakes to a schema-7 registry carrying both a transform track and a sprite track.

### Added — the VAT baker has tests

`VatTextureBaker` shipped with **no coverage at all**, despite being the piece
that turns a skinned mesh into the texture the whole VAT path reads. Sixteen
EditMode fixtures now build procedural skinned meshes — the approach §9's C6 row
asks for, and the only one available, since an imported FBX cannot be committed
as a package fixture anyone can diff or regenerate.

They pin the two things that are checkable exactly and had nothing holding them:

- **The layout contract with `ToolkitVat.hlsl`** — three rows per bone frame, one
  per vertex frame, a power-of-two width covering the element count, clips laid
  end to end without overlap, the loop-safe duplicate frame, and a targeted C10
  range occupying its own block rather than aliasing the untargeted one.
- **The failure contract** (§8 M2, "never throws past the API") — a boneless
  mesh, a null renderer, a zero sample rate and an empty clip list each report a
  message instead of throwing, because a baker that throws cannot be driven over
  a content library.

Plus the one that matters most: **a bake of an animated clip writes different
matrices on different frames.** The baker's own source warns that sampling
through the wrong API poses nothing and yields "a texture full of identical,
entirely valid-looking matrices" — and every other fixture here passes against
exactly that bug. Mutation-checked by disabling the sampling call: one failure,
that fixture, out of 345.

### Added — coverage for two paths nothing exercised

- **A socket driven through a real playback frame.** Every socket fixture until
  now ran `SocketResolveSystem` alone against a hand-seeded part, so none could
  say whether the pose it composes from is the one the rest of the toolkit
  produces. Two PlayMode fixtures now run the whole chain — `Play` command,
  clip sampled, `TransformApplySystem` writing the part, socket resolved from
  that same frame's transform. Mutation-checked by resolving ahead of the
  apply: both fail with the unrotated reading, nothing else does.
- **`RigBindingSystem` bound from a populated buffer**, the shape `ActorBaker`
  actually leaves behind. The existing fixtures all started from an empty one —
  a state production never presents — which §5.3 recorded as owed after C4.9.
  Mutation-checked by deleting `partRefs.Clear()`: the new fixture fails on the
  *first* bind, the path every spawn takes.

### Fixed — documentation that had drifted from the code

- The README claimed a clip may carry only one VAT source, so a torso and a
  cape could not come from different source animations. Per-target VAT sources
  (`ClipAsset.vatTracks` → `ClipBlob.vatTargetRanges`) have in fact shipped,
  with five PlayMode fixtures covering them, and never had a changelog entry.
- The README's "not battle-tested" note said no integration test drives a
  socket through a real playback frame. That is now true only of the VAT bake.

### Changed

- **Blob schema version 6 → 7.** `EventMarkerBlob` gained `windowSeconds`.
  Existing subscenes must be re-baked.
- Two new validation rules: **V19** (error) a negative window; **V20** (warning)
  a window authored on a key outside the maskable range, where it can never be
  observed.

## [0.9.0] - 2026-08-15

The editor release. Everything below is authoring surface: the runtime, the blob
layout and the bake are unchanged from 0.8.0 except where a fix says otherwise,
and the one behaviour change affecting content already authored — flipbook step
timing — has its own entry saying what it means for existing clips.

### Added — the editor logic that had no coverage now has some

Six fixtures, each pinning something whose failure is silent and expensive.
The routing one is the important one: **Rig Edit must never produce a keyframe**,
whatever Auto Key is set to. That rule was previously spread across the branches
of an event handler, so it was true but not readable; it now lives in
`GizmoDragRouting` as a table, and the fixture asserts it for both Auto Key
states rather than the one that happens to be set.

The others cover hierarchy path round-tripping (a wrong path reparents the wrong
object in a prefab asset), the reparent guards that refuse cycles before anything
is written, and the claim that a socket marker sits where `SocketResolveSystem`
will put it — asserted with the followed part *rotated*, since an offset added
without rotating into its space is correct while everything is unrotated, which
is exactly the state a rig is authored in.

Both load-bearing fixtures were mutation-checked: inverting the Rig Edit rule and
dropping the rotation from the socket composition each produced exactly one
failure, in the fixture aimed at it.

### Fixed — the shader contract was linked but never shipped

`README.md`, `Documentation~/index.md` and `Documentation~/getting-started.md`
all linked `Documentation~/shader-contract.md`, and the 0.8.0 changelog claimed
it had been mirrored there. It had not: the file existed only outside the
package, so every one of those links was dead for anyone who installed it, and
`rigged-characters.md` reached it through a `../../../` path that only resolves
inside this repository. The document is now actually in `Documentation~`, and the
VAT Bake window's own "see the shader contract" message points at the copy a user
has rather than one they do not.

### Changed — documentation is split by what you are building

`rigged-characters.md` had become the home for material that has nothing to do
with rigs: the Clip Editor's selection model, keying, dopesheet, socket placement
and prefab-authoring round trip all apply just as much to a cutout character, and
a cutout author had no reason to open a page about bone VAT to find them.

- **`clip-editor.md`** is new: the window's own reference, split out whole.
- **`cutout-characters.md`** is new, and fills the obvious gap — there was an
  end-to-end guide for rigged characters and none for the paper-doll workflow
  the toolkit is equally built for, including how a flipbook's two independent
  retargeting bases differ and what each is for.
- `rigged-characters.md` keeps what is genuinely about bones and VAT, and points
  at the editor reference for the rest.
- `index.md` now routes by what you are building rather than listing files.

### Added — sockets are placed, tracked and previewed in the Clip Editor

Sockets existed end to end — runtime resolve, blob, and a VAT bake that captures
bone-socket motion — but they could only be *authored* by typing numbers into the
rig asset's inspector, against a character you could not see and a pose you could
not scrub. The numbers are the same numbers; they are now next to the thing they
move.

- **Socket rows in the hierarchy**, listed after the rig's parts, labelled with
  what each one follows and marked `(unresolved)` when that matches nothing. An
  unresolved binding is otherwise a play-mode discovery: an attachment pinned to
  the actor's feet with no obvious cause.
- **An inspector** for name, what it follows (a dropdown of the rig's parts, or
  of the prefab's bone names — a typed name that resolves to nothing is the
  failure this whole feature exists to make visible), playback layer, and offset.
  **+ Socket** creates one pre-bound to whatever is selected; delete is confirmed.
- **Click a socket in the viewport** to select it, including clicking its
  attachment — a hit walks up to the socket it belongs to, so a sword is not an
  unselectable object sitting on an unreachable marker.
- **Gizmos place sockets.** With one selected, W/E move and rotate it and the
  result is written back as an offset in the followed part's space — the inverse
  of the composition the runtime performs. Writing the dragged numbers raw would
  look correct until the rig rotated.

**Bone sockets are previewed now, which they were not.** They used to draw
nothing, on the stated grounds that the bone they follow "exists only inside a
VAT texture". That stopped being true when the preview began instantiating the
rigged prefab and posing its skeleton (A42/B4) — the bone is right there, posed,
every frame.

**Preview attachments.** Each socket takes an optional prefab that the preview
hangs off it, so "does the sword sit in the hand through the whole swing" is a
question you answer by scrubbing. Editor-only and inside `UNITY_EDITOR`, so the
reference cannot drag a weapon mesh into a player build; nothing reads it at run
time, where what to attach is the game's decision via `SocketAttachmentAuthoring`.

**Baking is unchanged and already covered this**, which is worth stating plainly:
the VAT bake captures bone-socket motion into `VatTextureSetAsset.socketTracks`,
`SocketRegistryBuilder` folds it into the blob, and `SocketResolveSystem` reads
it. Rig-target sockets are deliberately never baked — their motion *is* their
part's transform, resolved live. A socket authored in the window is an ordinary
rig socket and flows through untouched. What is new is that the socket inspector
now *reports* bake state, so an unbaked bone socket is visible before play rather
than after.

### Fixed — a socket added from the window had no stable id

`RigAsset` mints ids in `OnValidate`, which does not run in time for code that
adds a socket and then addresses it. The socket came back with id 0 — and 0 is
the sentinel for "no socket selected", so the thing you had just created was
unselectable and its marker unfindable. Minted explicitly on add.

### Changed — moving between animating and authoring is a mode switch, not a window juggle

Opening prefab mode put the Scene view behind a floating Clip Editor, leaving the
user to drag the window aside and drag it back. The window was always dockable —
it was simply never docked, and a floating window sits above the main window
whatever has focus, so no amount of focusing the Scene view could get it out of
the way.

- **New windows dock beside the Scene view.** The two are alternatives, never
  wanted at the same instant: animating uses the Clip Editor's own viewport,
  authoring structure uses the Scene view. Sharing a tab group makes the switch a
  tab change that Unity's layout system performs by itself.
- **An existing floating window docks itself** on the first trip into prefab
  mode, carrying its clip set, clip, playhead, selection and mode across the one
  re-creation that requires. One-time: it stays docked afterwards.
- **Entering** focuses the hierarchy and then the Scene view, in that order —
  each brings its window to the front of its tab group, and the last also takes
  keyboard focus, which belongs to the Scene view because that is where the user
  is about to click.
- **Exiting** brings the Clip Editor back on its own, with the playhead and
  selection already restored by the round-trip reload.

**Not a layout swap.** `EditorUtility.LoadWindowLayout` destroys and recreates
every editor window including this one, which would take the preview's render
utility and its `Persistent`-allocator registry blob with it, along with the very
playhead and selection the round trip exists to preserve — and it would
rearrange windows this feature was never asked to touch. Sending one window
behind another has a smaller blast radius and fails gracefully: the worst case is
a window that did not come forward, not a rebuilt editor.

### Added — prefab authoring is reachable from the Clip Editor, and the round trip is handled

Structural edits — parenting, adding parts, moving meshes — belong in Unity's
prefab mode, which already does them correctly. The Clip Editor's job is to make
that one click away and to stay honest when the user comes back.

**Getting there.** An **Edit Prefab** button in the hierarchy header, a
right-click menu on every row with **Open Prefab Here** / **Ping in Project** /
**Select in Scene**, and double-click on a row. All of them open prefab mode with
the object selected and framed. Objects are addressed by hierarchy path, because
the preview holds one instance of the prefab and prefab mode opens another —
there is no reference that spans the two.

**Coming back.** The window subscribes to `PrefabStage.prefabSaved` and
`prefabStageClosing`, filtered to the prefab it actually has loaded so an
unrelated save elsewhere in the project does not disturb it. On return the
preview is reinstantiated, the hierarchy tree is rebuilt, and the playhead and
selection are restored — selection by *name*, since the tree ids are indices into
a hierarchy the edit just invalidated.

**Reconciliation, scoped to what actually breaks.** A restructure cannot break a
transform or sprite track: those bind to a rig target's stable id, which is never
derived from a name and which no prefab edit touches. Reporting them would be
noise that teaches the user to dismiss the panel unread. Three bindings *are*
name-based and do break, and those are surfaced:

| Binding | What breaking costs |
|---|---|
| `BoneTrack.boneName` | The track stays authored but bakes nothing |
| A socket with `mode = Bone` | The attachment bakes at the origin |
| A rig target's `displayName` | Tracks still play; the preview has no rest pose for that part |

Each row offers a dropdown of names that exist — not a text field, since a typo
is how you get this problem — plus **Remap**, and **Delete** for the two
track-like kinds. A rig target is deliberately not deletable from the panel: it
carries the id every track in every clip binds to. Deleting a track is confirmed
and states the key count, because "delete this track" and "delete these forty
keys" are different decisions. **Dismiss** hides the panel without changing
anything, and the next save reports the same findings again.

### Added — Rig Edit mode

An explicit toggle for editing the rig's base setup rather than the clip. The two
must never be confusable: the same gizmo drag writes a keyframe in one mode and
the prefab asset in the other, neither is recoverable by doing the other, and a
user who mistook one would find out much later.

So the mode is stated three times — the toolbar toggle is tinted, the viewport
frame is bordered in the same colour, and a banner across the viewport says in
words what a drag will do. Keying is also switched off in behaviour and not only
in signage: **Auto Key** is visibly disabled, and every route into keying is
refused at the single function they all pass through.

In Rig Edit, gizmo drags write the prefab's base pose on release, and hierarchy
rows accept drag-to-reparent. Both go through Unity's prefab APIs. If a prefab
stage for that asset is open the edit lands there — undoable, visible, saved by
the stage. If not, `LoadPrefabContents` / `SaveAsPrefabAsset` writes the asset
directly, which is **not undoable**; that is a real limitation of editing an
asset with no open instance, and the reason the stage route is preferred whenever
one exists.

### Changed — the camera frames the rig instead of staring at the origin

Placing the rig and aiming the camera are separate questions, and conflating
them is why the view opened looking at the ground between a character's feet.
The origin is where the rig is *placed* — it is what the floor grid is drawn
for — but a character stands on the floor, so none of it is near 0,0,0.

The camera now orbits the middle of the rig's bounds and backs off a distance
derived from its bounding sphere and the vertical field of view, so a
two-metre character and a twenty-metre vehicle are both framed without either
being guesswork. Framing happens once, on the first render after the rig or the
loaded prefab changes; after that the camera is yours and no later render will
fight an orbit. Double-clicking the viewport reframes, as it always did.

Both mirrors count towards the bounds: the cutout parts are the rig for a
paper-doll set, and the instantiated prefab is the rig for a skinned one, whose
targets are a handful of quads at rest that would otherwise frame nothing. An
extra in the prefab that is not really part of the character — a health bar
above its head — widens the frame slightly; guessing which children "count" by
name would be wrong in ways nobody could predict.

### Added — a floor, a visible origin, and the rig standing on it

The viewport had one grid, in the XY plane at z = 0, which works as graph paper
behind a cutout rig and does nothing at all for a 3D prop or vehicle.

- **A floor grid in the XZ plane at y = 0**, beside the backdrop rather than
  replacing it. The two answer different questions: the backdrop is what you
  measure a flat rig against without orbiting, the floor is what says which way
  is down and whether a character's feet are on the ground or sunk through it.
  It is drawn a shade darker so the place where the two planes cross stays
  readable.
- **The origin is drawn**, as three short axis stubs in the usual X-red,
  Y-green, Z-blue convention. 0,0,0 is now a place you can see rather than one
  you infer from where lines happen to cross — and it is the point everything
  else is measured from: the camera orbits it, the grids centre on it, and the
  rig is laid out around it.
- **Both preview roots are planted on the origin explicitly** — the part
  collection and the instantiated prefab. A prefab whose own root transform sat
  ten metres out used to put the whole preview somewhere the camera never looks.

### Fixed — a part's rest pose is measured from the prefab root, not its parent

Rest poses were read from each transform's `localPosition`/`localRotation`/
`localScale`, which is wrong the moment a prefab nests — and a cutout character
nests deeply (pelvis → torso → neck → head → eyes). The mirror parents every
part under one flat root, so taking each part's offset from its own parent piled
the character back onto the origin one link at a time: a head at "y = 0.11 above
the neck" landed at y = 0.11 instead of y = 1.85.

Parts are now placed by the transform composed into the prefab root's space,
which is the space the flat mirror root actually stands in, and survives any
nesting depth. On `BaseUnit` that is the difference between every part inside
half a metre of the floor and a figure standing from feet at y ≈ 0.18 to hair at
y ≈ 2.33.

### Fixed — the preview starts from the prefab's transforms, and stops rebuilding itself

Two faults with one visible symptom: parts in the preview were the wrong size
and in the wrong place, and they moved when you edited something unrelated.

- **A part's rest pose is now the loaded prefab's transform, not the origin.**
  The preview sampled every clip against a hard-coded identity rest pose, so
  every part was a unit quad stacked on the origin and what you saw was the
  authored *offsets* rather than the character. It also made the preview
  disagree with the runtime for no reason — `TransformApplySystem` composes
  against the entity's real rest pose, so a clip that looked right in the editor
  would not look right in play. Targets bind to prefab transforms by name (a rig
  target's `displayName` is the only thing it and a prefab transform share); an
  unmatched target falls back to identity, which is the old behaviour and what a
  cutout set with no prefab loaded still gets.

  The composition rules are what make this correct rather than cosmetic:
  position and rotation are additive against the rest pose and scale is
  multiplicative, so a part with no track — or a track authored at zero offset
  and unit scale — now sits exactly where the prefab has it. **No authored data
  changes.** A key of "no offset" finally means no offset.

- **Editing a clip no longer rebuilds the part objects.** Every edit refreshed
  the preview, and the refresh destroyed and recreated all thirty-odd part
  quads. A fresh quad is a unit quad at the origin until the next pose lands on
  it, so an edit with nothing to do with transforms — keying a flipbook index,
  say — made the whole rig visibly jump and resize. Parts are a function of the
  rig, not of the clip being edited, so they now survive an edit to the clip;
  only the registry built from the clip is rebuilt.

A freshly built mirror is also posed to rest immediately, so a rig with no clip
selected shows the character standing as the prefab has it rather than a heap of
unit quads.

### Fixed — a flipbook index now changes *on* its key

`ClipSampler.SampleSpriteTrack` chose between the two keys surrounding the
playhead by which was nearer, so a frame change landed at the **midpoint of the
segment** rather than on the key that caused it. On an evenly spaced flipbook
that is the entire animation playing half a frame-step out of time with the
timeline it was authored on, and it made the last key before a gap appear to
change early.

The key at or before the time now holds until the next key's own time is
reached — a hard step, which is the only thing a frame index can do. The editor's
`ClipSpriteEditing.FindEffectiveKeyIndex` carries the same rule, so what the
inspector shows while scrubbing is still what the runtime plays.

This changes playback of existing clips: a flipbook frame that used to appear at
the midpoint between two keys now appears at the later key. Nothing about the
authored data changes, so no re-bake or migration is needed — but a clip tuned
against the old timing will read as half a segment slower on each change, and is
worth a look.

Cross-clip blending is untouched: `LerpPose` still snaps the frame at the blend
midpoint, because a crossfade has no key to land on.

### Added — timeline focus and multi-select

Selecting a part now filters the timeline to that part's tracks. A busy clip is
readable again, and it works as a focus rather than a mode — the status line
names what is being shown and how many rows are hidden, and deselecting brings
them all back. Event rows stay visible throughout: they belong to the clip rather
than to any one part, and hiding them would make event authoring impossible the
moment anything was selected.

Selecting several parts (ctrl- or shift-click in the hierarchy) shows all of
their tracks together, and gives each one its own labelled block in the
inspector — its own live transform, its own flipbook indices — so with two parts
on screen there is never a question of whose numbers are whose. One block is
marked **(active)**: the one the viewport gizmo and outline are on, which can
only be in one place. The active row is the one most recently added to the
selection, found by diffing against the previous selection rather than by taking
the last of the tree's `selectedIndices` — that enumerable is ordered by row, not
by when each row was clicked.

A held (unkeyed) transform edit now belongs to the part it was made on, so the
other blocks keep showing their own sampled values. Starting an edit on a second
part keys the first rather than dropping it.

### Fixed — selection could recurse until the stack ran out

Rebuilding the timeline refreshes the hierarchy tree to redraw its "animated"
marks, and that refresh re-resolves the tree's selection, which can notify that
the selection changed, which rebuilds the timeline. With the timeline now
rebuilding on selection change, the two called each other until the stack
overflowed. Guarded against re-entry.

### Changed — the inspector shows one value, and it is live

The right-hand pane was a snapshot wearing a live panel's clothes, and in places
it was a list of keys. Both are fixed.

- **It updates as the playhead moves.** The fields were only refilled when the
  selection changed, so scrubbing left them showing a value from whenever you had
  last clicked something. They now track the playhead. In place rather than by
  rebuilding the pane — a rebuild destroys the very field you are typing into —
  and a focused field is skipped rather than overwritten, because half-typed text
  is a value being authored, not a stale one to stamp over.
- **No more key lists.** A flipbook track showed a row per key and a bone track
  rendered its whole key array through a property drawer. Both are gone. The pane
  now shows either the value at the playhead, or the selected key's own data —
  nothing else. Keys live on the timeline, which is where they can be moved and
  selected; repeating them here made a long track unreadable and put the same
  data in two places that could disagree.
- **The flipbook index is a live field.** One `Index` per track showing the value
  at the playhead, with its `Index Mode`, the resolved reading (`+5 → 37`) and the
  track's `Base Index` beside it. Editing it keys at the playhead — always, unlike
  a transform edit, because a frame index has no in-between to hold and a
  held-but-unkeyed value would just be a number that vanished on the next scrub.
- **Bones get a live transform too**, sampled through `BoneTrackPoser` — the same
  function the preview and the VAT bake use — with rotation exchanged as signed
  Euler degrees over the stored quaternion. A joint at −30° reads as −30, not the
  +330 `eulerAngles` would give.
- A selected flipbook key gets purpose-built fields rather than the generic
  property drawer, because its stored number is only meaningful beside its mode
  and its track's base — three fields the drawer renders as three unrelated
  numbers.

### Changed — transform data is 3D (schema version 6)

**Breaking, and the reason for a full re-bake.** A transform key's rotation is now
three Euler angles rather than one z angle, and its scale is a `float3` rather
than a `float2`. Everything animated in this system is treated as 3D data: a
vehicle keyed here needs pitch and yaw as much as roll, and a 2.5D cutout simply
leaves the axes it does not use at their identity and pays nothing for them.

- `TransformKey`, `TransformKeyBlob`, `TargetPose` and `TargetRestPose` all carry
  `float3 rotation` (degrees when authored, radians once baked) and `float3 scale`.
- Euler rather than a quaternion, because these are the numbers an author types
  and drags — three readable fields with a sign and a magnitude. Bone tracks keep
  quaternions, because nobody types those; they arrive from a bake or a solver.
  Angles are ZXY, matching `Transform.eulerAngles`, so a value typed here means
  what it would mean anywhere else in Unity.
- Sampling lerps the angles per component, which is how a keyed rotation curve
  behaves everywhere an author has met one. Slerping a quaternion rebuilt from
  them would take a different path between the same two keys and quietly disagree
  with the curve editor.
- `AnimatedChannels.RotationZ` → `Rotation` and `LayerZ` → `PositionZ`. The bit
  values are unchanged, so existing masks keep their meaning — an enum serializes
  as its number, not its name.
- **Existing clips migrate on load, and the migration is verified rather than
  assumed.** `ClipAsset.OnAfterDeserialize` moves a legacy `rotationZ` onto the z
  component and completes a 2D scale's missing z to 1. Both triggers are "this
  field was never written" rather than "this field is zero": a rotation is only
  adopted when the 3D one is still all zeros, and a scale is only corrected when
  its z is exactly 0, which no author chooses because it collapses the part to
  nothing. The legacy field is retained solely to make that possible and can go
  once no project in flight still has unmigrated assets.
- The gizmos gained the axes to match: three rotation rings, coloured like the
  axis each turns about, and a z arm on the scale gizmo.
- **Baked bounds now include a key's z displacement.** They did not while z meant
  draw-layer order; a box that ignored it would cull a vehicle the moment it drove
  away from the origin plane. `ClipRegistryBuilderTests` asserted the old
  behaviour and now asserts the new one, with the reason written down.
- Mirroring reflects the y and z angles and leaves x alone: a roll about the
  mirror axis survives a reflection, a yaw and a pitch reverse.
- Schema 5 → 6 with the golden hash re-recorded in the same commit. A version-5
  blob read as version 6 would be reading differently-shaped structs, so the gate
  matters more here than for any previous bump.
- Six new tests exercise the axes nothing else touches. Almost every existing
  fixture leaves x and y at zero and would still pass if the new axes were dropped
  on the way to the blob, which is exactly why they needed their own coverage.

### Added — keying, scrubbing, gizmos and a dopesheet

- **The transform block is always visible for the selected part**, whether or not
  a key sits at the playhead, and it updates as you scrub. It samples the
  *authored* keys through `ClipSampler.Ease` — the runtime's own easing — so what
  the fields show while scrubbing is the curve that will play.
  - Three states, carried on the block's left edge as well as in words: **on a
    key** (editing changes that key), **between keys** (the value is sampled, not
    stored), and **modified, not keyed** (it will be lost if you do not key it).
  - Rotation is shown in degrees, as the authored key stores it. The bake
    converts once (§4.5); an editor showing radians would be the only surface in
    the toolkit that did.
- **Auto Key** in the toolbar. On, an edit writes a key at the playhead; off, the
  change is held and drawn as modified until **Key** is pressed. A held edit is
  dropped when the playhead or the selection moves, because it describes one part
  at one instant and neither survives the other changing.
- **Move / rotate / scale gizmos** on the selected part, with **W / E / R**.
  Dragging writes through the *same* method the numeric fields call, so a drag
  and a typed number produce the same key by construction rather than by
  agreement. The key is written on release, so a drag is one key and one undo
  step rather than one per pointer move.
  - The rotate gizmo is a single Z ring and the scale gizmo is XY only, because a
    cutout part's authored rotation is one angle about z and its scale is a
    `float2`. Handles for axes the data does not have would write nowhere.
  - The gizmo's pivot follows the authored value, not the mirrored quad — the
    quad follows the built registry, which is rebuilt on a debounce, so a gizmo
    anchored to it would lag its own drag.
- **The timeline expands into per-channel rows.** A transform track opens into
  Position X/Y/Z, Rotation Z and Scale X/Y; a bone track into position, rotation
  and scale; a flipbook track into its index. **These rows read the same keys**,
  because one `TransformKey` carries every channel — dragging a key on any row
  retimes the one underlying key. Independent per-channel curves would mean
  splitting the key struct, which changes the blob, the sampler and every baked
  clip.
- **Box select**: drag across empty lane space to band-select keys, with shift to
  add. A press only becomes a band once the pointer has travelled, so a plain
  click still just moves the playhead.
- **Interpolation is editable per key**, including `Bezier` with **draggable
  tangent handles**. The curve widget plots through `ClipSampler.EaseBezier`, the
  function the runtime evaluates, so the shape drawn is the shape that plays.
  Switching a key to Bézier writes the diagonal handles rather than leaving the
  zeros the sampler reads as linear.
- **Dragging a key past a neighbour reorders it; it does not clamp.** Keys move
  freely for the gesture and the list is sorted on release. Clamping would have
  been easier but makes the commonest retiming edit — pulling a pose earlier than
  the one before it — impossible without first moving the other key aside.
- Every one of these is an undo step: gizmo drags, keying, interpolation changes
  and tangent edits each collapse to one entry.
- Fixed, found by the new tests: the closest-point solve behind gizmo dragging had
  its sign inverted, which put a drag the right distance on the *wrong side* of
  the pivot and made handle picking miss entirely. It is the kind of error that
  looks equally plausible either way on the page.

### Added — rig parts are selectable, and flipbook tracks are editable

- **The hierarchy pane now lists the rig's parts** alongside the previewed
  prefab's transforms, and the cutout part quads are pickable in the viewport.
  Before this a flipbook track had no object in the UI to belong to: tracks bind
  to rig targets, the pane showed only prefab bones, and the part quads were
  deliberately excluded from picking because they had no row to select into.
  Selecting a part outlines it in the viewport exactly as selecting a bone does.
- **A flipbook section on the selected part**, listing every track that drives
  it — several are expected, since that is how one texture array holds
  independent feature sets — with **Add Flipbook Track** and per-track removal.
- **`baseIndex` is editable per track**, and moving it retargets every relative
  key at once. Verified: sliding a track's base from 0 to 32 moved the resolved
  indices from 0/5 to 32/37 while the stored values stayed exactly `0,5,12`.
- **Each key shows both numbers**: the stored value it holds and the index it
  resolves to, in the `+5 → 12` form, with `no change` spelled out for the
  absolute −1 sentinel. Showing one without the other is how "+5" and "12" become
  the same confusing number in a bug report. A relative key that resolves below
  zero is coloured as the error rule V18 reports.
- **The mode toggle is lossless in the sense that matters** — the frame the key
  shows does not move. Relative(5, base 32) → Absolute stores 37; back again
  recovers the offset 5; Absolute(12) → Relative stores −20 and still resolves to
  12. Both directions go through `SpriteIndexResolver`, so the conversion cannot
  drift from the resolution the sampler performs.
- Every one of these edits is one undo step, recorded explicitly because the rows
  edit `SpriteTrack` objects directly rather than through `SerializedProperty` —
  a key's stored number is only interpretable beside its mode and its track's
  base, which no property drawer can relate.
- Fixed: the hierarchy pane was rebuilt only when the previewed prefab changed,
  which was enough while it listed nothing else. It now rebuilds when the clip set
  changes too, since the rig targets come from the set.

### Added — flipbook base indices and Bézier easing (schema version 5)

The data model behind the keying/dopesheet rework. The editing surface that
renders it lands in later phases; this is what it renders.

- **Flipbook tracks gain a per-track `baseIndex` and a per-key
  `SpriteIndexMode`** (`Absolute` / `RelativeToBase`). A relative key stores its
  **offset and nothing else**, so moving `baseIndex` retargets every relative key
  at once and no offset is recomputed or lost — the same mouth set slid onto a
  different character's block by editing one number. Storing the resolved index
  instead would make `baseIndex` a one-shot edit that quietly consumed itself.
  - **Two bases now compose, and both survive.** The per-key mode resolves
    against the track's authored `baseIndex` first, producing the track's value;
    `SpriteSliceSpace` (amendment A37) then decides whether that value replaces
    the pose's slice or is added to the rest slice the character's variant chose.
    Collapsing them would have cost one of the two retargeting behaviours — an
    authored base that moves a whole track, and a runtime base that follows the
    character's skin.
  - Several tracks may drive one target from different bases, which is how a
    single texture array holds independent feature sets: a mouth track based at 0
    and an eye track based at 32 animate the same part without either knowing the
    other exists.
  - `SpriteIndexResolver` is the only thing that resolves an index, shared by the
    Burst sampler, validation and (from the next phase) the editor's "+5 → 12"
    display. Three implementations of that arithmetic would eventually disagree,
    and the number an author reads would stop matching the frame that plays.
  - Rule **V14** is now scoped to absolute keys. A relative key's number is a
    displacement, so −3 is three frames back, not a malformed index; warning on it
    would have trained authors to ignore the rule.
  - New rule **V18**: a relative key that resolves below zero. The −1 "no change"
    sentinel belongs to absolute keys only, so there is nothing else it could mean.
- **`Interpolation.Bezier`**, shaped by two editable handles stored per key and
  evaluated in the Burst sampler — what you author is what plays, rather than an
  editor curve the bake approximates. The curve warps the segment's blend weight,
  as the four fixed curves already do, so one key still drives position, rotation
  and scale together.
  - Solved with Newton plus a bisection fallback, so the solve is bounded rather
    than merely usually fast.
  - An all-zero handle pair reads as **linear**, not as a degenerate curve. That
    is the value a key deserializes to when these fields did not exist, and the
    same defensive reading `BoneKey.localRotation` needs for an all-zero
    quaternion.
  - New rule **V17**: handles are confined to the unit square. x outside it makes
    the curve non-functional; y outside it is overshoot, which is well defined but
    breaks the bake's bounds union — section 4.6 unions the keys on the argument
    that every interpolation mode is monotonic between them, so a curve that
    travelled past its own keys would bake a box too small and cull parts that are
    still visible. **Overshoot is therefore not available yet**; lifting the limit
    means teaching `ComputeOffsetBounds` about curve extrema.
- **Schema version 4 → 5**, with the golden content hash re-recorded in the same
  commit. A version-4 blob read as version 5 would resolve every relative key
  against a base of zero and ease every Bézier key as linear.
- `sliceSpace` is in the content hash **for the first time**. It never was, which
  meant two clips differing only in whether their keys were absolute or
  rest-relative hashed identically — so flipping it left every consumer's baked
  registry looking current. Fixed here because a schema bump is the one moment it
  costs nothing.

### Changed — the clip editor is a persistent dock (§7.1)

- **Three zones over a timeline**, declared in `ClipEditorWindow.uxml` as nested
  `TwoPaneSplitView`s: a left column (clips over a hierarchy of the loaded rig's
  transforms), the viewport, and an inspector, above the timeline at roughly
  75/25. Every boundary is draggable and every position is stored in
  `EditorPrefs`, so the layout follows the person rather than resetting each
  time the window opens. The first open derives the timeline's height from a
  proportion of the window — a pixel default only lands on a quarter at one
  window size — and stores the result, after which it is an ordinary remembered
  position.
- **The viewport no longer depends on selection.** It initialises and renders
  when the window opens and keeps rendering through every selection change,
  showing a reference grid when there is no clip set, no rig, or nothing
  selected. Previously `Render` bailed out when no rig mirror existed and the
  window blanked the image whenever no clip was selected, which made an
  unselected editor indistinguishable from a preview that had failed to start.
  Selection now decides only two things: what the inspector shows, and where the
  selection marker sits. Double-clicking the viewport reframes the camera, which
  a camera that persists across selections needs and did not have.
- **The rig hierarchy replaces the bone-name dropdown.** A `TreeView` of the
  assigned prefab's transforms is the picker for bone tracks; bones the selected
  clip animates are bold, and selecting one offers **Add Bone Track** for that
  exact bone. A flat sorted name list could not distinguish two bones with
  similar names, which is the case where a typo silently bakes a bone at rest.
  The typed field remains for sets with no rig assigned.
- **All sizing and spacing moved to `ClipEditorWindow.uss`.** The window, ruler,
  lanes, playhead and validation badge no longer set inline layout styles —
  an inline style beats every rule in a stylesheet, so a leftover `style.height`
  is a value the sheet cannot override. Colours stay in C# where they encode
  state. The ruler's height and the track-header spacer's height are one USS
  custom property, because those two must agree for the header column and the
  lane column to line up.
- The timeline scrolls, since a quarter-height pane cannot show a deep clip's
  tracks; headers and lanes share one scroller so they cannot drift apart.
- Duplicate-bone-track warnings now go to the timeline's status line instead of
  the viewport's, which the preview tick overwrote thirty times a second.

### Added — clip and clip-set lifecycle in the editor

- **New** in the Clips pane creates a `ClipAsset` beside the set on disk, gives
  it the set's rig, appends it to the set as one undo step, and selects it. The
  rig is inherited rather than left empty because validation rule V06 only lets a
  clip join a set whose rig is the same asset — a clip created with a null rig is
  born failing validation.
  - The button is **disabled until a set is assigned**. A clip is only meaningful
    inside a set, so "no set" is not a case to invent a home for.
  - The creation itself moved into `ClipAssetUtility`, shared with
    `ClipSetAssetEditor`'s existing "new clip in set" button, which now calls it.
    A clip made from the window and one made from the inspector have to be
    indistinguishable — same folder, same inherited rig, same id minting, same
    undo entry — and two implementations would agree only until one was edited.
  - The asset write is not undoable and deliberately is not made so: Ctrl+Z does
    not delete a file. The append to the set's clip list is, under the name
    "Create Clip In Set".
- **Delete** in the Clips pane asks before it does anything, and offers both
  outcomes rather than making one word on a button carry the difference:
  - **Delete Asset** sends the clip file to the OS trash and un-registers it.
    Trash rather than `AssetDatabase.DeleteAsset`, because undo does not bring a
    file back and the trash is the only recovery a mis-click has.
  - **Remove From Set** un-registers it and leaves the asset on disk. A
    two-button dialog would have made this reachable only from the clip set's
    inspector, so anyone who meant "take it out of the set" would have had to
    confirm a deletion to get there.
  - **Delete Asset is deliberately not undoable, and the dialog says so.** An
    undoable removal would restore a set entry pointing at a file now in the
    trash — a missing reference that no validation rule reports. Remove From Set
    destroys nothing and stays undoable.
  - The set edit is applied before the file is trashed, so the set never holds a
    reference to an asset that no longer exists.
  - Deleting selects the neighbouring clip, so deleting several in a row does not
    need a manual re-select between each one.
- **New Set** in the toolbar creates a `ClipSetAsset` and loads it into the
  window. The location is asked for rather than derived: a clip is created beside
  its set because the set is a natural anchor, but a set is the root of the graph
  and has none, and a package guessing a folder is how projects end up with
  assets scattered wherever a tool felt like putting them. The rig is left empty
  for the same reason — inheriting whatever the window had open would bind a new
  set to a rig nobody chose, and validation prompts for it immediately.
- `ClipCreationUtility` became `ClipAssetUtility`, since it now covers the whole
  clip lifecycle rather than creation alone. It also absorbs the
  `DeleteArrayElementAtIndex` quirk `ClipSetAssetEditor` documented first — on an
  array of object references the first call only *nulls* the element and a second
  is needed to remove the slot — so the next caller does not rediscover it by
  shipping a set that reports one more clip than it shows.
- **A Name field in the clip inspector**, so a clip can be renamed where it was
  created. A clip's name is not cosmetic — the set's id-constant generator turns
  it into a C# identifier — and without this the flow was "create here, go to the
  Project window to name it". The field is delayed, because committing per
  keystroke would rename the asset on disk once per character typed. An illegal
  or already-taken name is refused and the field snaps back to the asset's real
  name rather than showing one it does not have.

### Added — click-to-select in the viewport

- **Clicking the preview selects the object under the cursor**, and selection is
  bidirectional: the viewport drives the hierarchy tree, the tree drives the
  viewport outline, and grabbing a bone key on the timeline drives both. A
  viewport click works by setting the tree's selection rather than by acting on
  its own, so the three surfaces cannot drift into meaning different things.
  - Picking resolves the **child** under the cursor, never the prefab root.
  - **Alt- or shift-click cycles** through overlapping hits, nearest first. The
    cycle only advances when the same click lands on the same candidates again;
    anything else resets to the nearest, so a modified click somewhere new does
    not open on whatever ordinal the last one left behind.
  - Hits are cast on pointer **down**, from the press position, and applied on
    release only if the pointer did not travel — a drag in the viewport orbits,
    and selecting on press would make every orbit reselect whatever the camera
    started over.
- **Bone handles.** Every joint of a `SkinnedMeshRenderer` gets an octahedral
  handle linked to its parent, drawn as one dynamic line mesh and rewritten each
  frame so it tracks the pose. The drawn radius and the clickable radius are one
  number, read from one place, because a click target that is not where the
  marker is reads as broken picking rather than as two constants disagreeing.
  Joints are ordered **ahead of** geometry rather than merged with it by
  distance: a bone sits inside the mesh it deforms, so sorting purely by depth
  would make it unclickable, which is the one thing handles exist to prevent.
- **Physics queries do not work in a preview scene** — `PhysicsScene.Raycast`
  against one returns nothing, verified rather than assumed, because the scene is
  never simulated. `Collider.Raycast` does work, since it tests one collider's
  shape instead of querying a broadphase, so colliders are walked individually.
  Renderer hits are bounds-level; `PreviewPickHit.isExact` records which kind a
  hit was, and per transform an exact hit always replaces an approximate one
  regardless of distance, since the two describe the same object and only one of
  them knows where its surface is.
- The selection highlight is now an **oriented box around the selected object**,
  built from the renderer's local bounds so it follows the object's rotation
  instead of swinging about as a world-axis-aligned box would. Transforms with no
  geometry — bones, empties — keep a fixed screen-relative box matching the joint
  handle that was clicked.
- The hierarchy tree is built from the preview's **live instance** rather than
  from the prefab asset, and takes its item ids from the preview's own transform
  index. A picked object is therefore literally a node of the tree's own source,
  and selection is identified by index rather than by name — a rig with two bones
  called `Hand` would otherwise have a tree row that selects the wrong one. Bone
  *tracks* still bind by name; that is a separate contract with the bake.
- The inspector names the selected object and says what it is (skinned bone,
  renderer, or plain transform), since the hierarchy lists every transform and
  only a skinned bone moves the mesh when a bone track drives it.

### Added

- `ClipEditorLayoutTests`: the UXML element names are a contract `Q<T>(name)`
  cannot check — a rename returns null and silently empties a pane — so the
  suite asserts every slot the window resolves, and that each split's fixed pane
  is the one the window stores and restores.

## [0.8.0]


### Added — attachment, authoring surface and packaging

- **Sockets.** Named attachment points that resolve to a world transform every
  frame. `RigTarget` sockets follow a part and need no baked data — the sampler
  already computes that transform. `Bone` sockets follow a bone of the VAT
  source rig, whose motion exists only inside a texture at runtime and so is
  sampled into `SocketRegistryBlob` at bake time.
  - Sockets live in their **own blob**, not `ClipRegistryBlob`. Folding them in
    would bump the clip schema and invalidate its golden content hash for every
    project, including those that never attach anything.
  - Baked samples rather than a second VAT texture: an attachment is an entity
    with a `LocalTransform`, so the consumer is the CPU, and reading a texture
    from the CPU means a readback that is slow, async, and unavailable when the
    texture is not marked readable in a build.
  - Attachments are transform **roots, not children** — the resolve system
    writes a world transform into `LocalTransform`, and parenting as well would
    apply the actor matrix twice.
- **Clip editor preview** (§7.3). A GameObject mirror posed by `ClipSampler` —
  the runtime's own functions — out of a registry built by the baker's own
  builder, so it cannot drift from what ships. Doubles as a validation surface:
  a set that fails to build shows the reason instead of rendering nothing.
  Rig-target sockets draw as markers so offsets are authorable rather than
  guesswork.
- **Clip editor transport, ruler, playhead, keyboard map, copy/paste and
  context inspector.** Undo is scoped per gesture, so one drag is one Ctrl+Z.
- **`FacingResolver`** — amendment A38's direction tables. Every direction set
  is closed under mirroring, so a facing is served by an east-side clip plus a
  mirror flag; a four-direction character costs two locomotion clips per state
  rather than four.
- **Mirror Clip utility** — duplicate a clip and flip it, for facings that must
  deviate from a pure reflection. Never combine with runtime `mirrorX` on the
  same facing: that is a double reflection, which is no reflection at all.
- **Inspectors** for `RigAsset` (with socket authoring and bone-name dropdowns),
  `ClipSetAsset` (clip roster, validation column, clip-id constant generation),
  `VatTextureSetAsset` and `ActorAuthoring`.
- **`VatMeshPreparer`** and its wiring into the bake window. Closes a real hole:
  `VatTextureSetAsset.runtimeMesh` was a field nothing in the package ever
  wrote, so a bake produced textures and no usable mesh. A mesh without bone
  influences in `UV1` does not error — it renders as a motionless clump.
- **`Vault/Archive/AnimationToolkit/shader-contract.md`** — the integration contract for
  the four standalone HLSL includes, so they are usable by someone other than
  their author.
- **Quick Start sample**, as a generator rather than shipped assets: committed
  `.asset` files carry baked-in stable ids and could collide with a project
  already using the package.
- **Disk round-trip test tier** (§11.1), closing amendment A36's debt — the
  serializer is part of the authoring contract, and a suite that builds every
  input in memory has no coverage of it.

### Fixed

- `FacingResolver.FromMovement` took a `float2` by value on a `[BurstCompile]`
  static. A Burst-compiled static is an external entry point and cannot take a
  struct by value, which failed Burst compilation for the entire Runtime
  assembly rather than just that method.

### Known limitations

- A clip may carry only **one** VAT source, so a torso and a cape cannot come
  from different source animations in the same clip. Note that hybrid
  flipbook + VAT on one actor *does* already work — VAT and sprite parts
  compose per part.
- Sockets, the clip preview and the VAT runtime-mesh step have not been
  exercised by PlayMode integration tests.

## Build history — C4 through C7, shipped in 0.8.0

Kept below the release entries rather than folded into them: this is the
step-by-step record of how 0.8.0 was built, not a separate release. It was
previously headed "Unreleased", which had stopped being true the moment 0.8.0
went out above it.

Phase C build steps C4 through C7 (core), reconstructed from
`Vault/Archive/AnimationToolkit/` and the package's own shipped tree rather than from
dated releases — see the note at the end of this section for what is and is
not verified.

### Added — C4: the systems slice

- `AnimationToolkitSystemGroup` and its three child groups
  (`AnimationToolkitBindingSystemGroup`, `AnimationToolkitLogicSystemGroup`,
  `AnimationToolkitPresentationSystemGroup`) plus `ToolkitWorldControl`, the
  supported way for a host to enable/disable the whole toolkit in a world.
- `RigBindingSystem` — re-resolves a spawned actor's part bindings.
- `CommandApplySystem` + `PlaybackTimeSystem` — the `AnimationCommand` → layer
  state machine: play, queue (one deep), stop, set-speed, set-time, crossfade,
  loop/ping-pong/reverse time mapping, finish signaling.
- `EventEmissionSystem` — wrap-correct event marker emission into
  `AnimEventOutput`, gated by the `AnimEventsPending` enableable.
- `TransformSampleSystem` + `TransformApplySystem` — the transform-track
  (2D cutout) technique end to end, including `PostTransformMatrix`-based
  scale/flip.
- `SpriteMaterialSystem` — the flipbook technique: `_ImageIndex` (array slice)
  and `_AtlasFrame` (atlas rect) per-instance properties.
- `RenderBoundsUpdateSystem` — updates `RenderBounds` on clip change only, via
  the `BoundsDirty` enableable, not every frame.
- `AnimationLodPolicy` + `AnimLodDistanceSystem` — an opt-in
  (`AnimLod`-gated), distance-based sampling-rate/freeze policy with three
  levels.
- `ActorBillboardSystem` and the `ActorBillboard` component.
- A re-runnable smoke scene, generated into the host project by
  **Tools ▸ DOTS Animation Toolkit ▸ Build Smoke Scene**, used as the
  human-verification step for on-screen clip playback.

### Added — C5/C6: shaders and VAT

- `Shaders/Includes/`: `ToolkitBillboard.hlsl`, `ToolkitFlipbook.hlsl`,
  `ToolkitVat.hlsl`, `ToolkitInstancing.hlsl` — standalone HLSL with no
  `#include`s of their own, each usable independently in a host's own shader.
  Full contract in `Vault/Archive/AnimationToolkit/shader-contract.md`, mirrored into
  the package as `Documentation~/shader-contract.md` this cycle.
- Reference shaders: `ToolkitSpriteUnlit.shader`, `ToolkitVatCrowdUnlit.shader`,
  `ToolkitCompositeExample.shader` (billboard + flipbook composed in one
  hand-written shader).
- `Editor/VatBaking/VatTextureBaker.cs` — bakes a skinned mesh's clips into a
  bone-matrix or vertex-position VAT texture; point-filtered, clamped,
  loop-safe (duplicates the first frame after the last for seamless looping).
- `VatMaterialSystem` — layers → `_VatFrameA`/`_VatFrameB`/`_VatBlend`
  per-instance properties, including the two-frame crossfade path.
- `ShaderConformanceTests` — structural, source-level checks: the billboard
  include never reads `UNITY_MATRIX_V`/`UNITY_MATRIX_I_V` (the shadow-facing
  hazard), every declared render pass calls the shared displacement function,
  the includes stay standalone (no cross-include `#include`s), no legacy
  built-in-pipeline code (`CGPROGRAM`/`CGINCLUDE`/`UnityCG.cginc`) anywhere in
  the package.

### Added — C7: editor tooling

- `ClipEditorWindow` (**Window ▸ DOTS Animation Toolkit ▸ Clip Editor**) — a
  UI Toolkit timeline: track lanes, time ruler, playhead, transport, clip
  browser, context inspector, and a live preview pane sampled through the
  runtime's own `ClipSampler` (not a separate editor implementation) so
  preview and play mode cannot drift apart. Undo is per-gesture (one drag is
  one Ctrl+Z), via `TimeRulerElement`, `PlayheadElement`, `TrackLaneElement`,
  `ClipKeyClipboard`.
- `VatBakeWindow` (**Window ▸ DOTS Animation Toolkit ▸ VAT Bake**) — a wizard
  over `VatTextureBaker.Bake`: source prefab, clip list, flavor/sample-rate
  settings, validation preflight, bake log.

### Added, not yet compile/test-verified in this environment

The following were written in a development session without a connected
Unity Editor (see the project's own toolkit handoff note, "C8 — built blind").
They are present in the shipped source tree but have not
been through this project's own compile-and-test gate as of this entry — do
not treat them as confirmed working until a session reports a clean compile
and a green test run against them:

- The socket system (`Runtime/Identity`, `Blobs`, `Components`, `Systems`;
  `Authoring/Assets`, `Build`, `Baking`; `Editor/VatBaking`) — named
  attachment points that resolve to a world transform every frame, either by
  following a rig part directly (no bake needed) or by sampling a baked bone
  of the VAT source rig.
- `FacingResolver` and its tests — 2/4/8-direction facing tables (which clip
  to play, mirrored or not, given a facing) and their mirror derivation.
- The Mirror Clip editor utility (`Editor/ClipUtilities/MirrorClipUtility.cs`)
  and its context-menu entry.
- Custom inspectors for `RigAsset`, `ClipSetAsset`, `VatTextureSetAsset`, and
  `ActorAuthoring`.
- `ValidationBadgeElement`, surfacing `ClipValidation` results in the Clip
  Editor toolbar.
- A disk-round-trip EditMode test tier, closing a gap that had let a
  shipping-blocking serialization defect through 221 purely in-memory
  fixtures (that defect — clip-level VAT-source detection reading every saved
  clip as VAT-sourced — is itself already fixed; this tier exists so its class
  of bug cannot recur unnoticed).

## [0.4.0] - Unreleased

Phase C build step C3: entity baking — the M2 slice, excluding the VAT texture
baker. Actors and their parts now bake to entities; no system drives them yet.

### Added

- `ActorAuthoring` + `ActorBaker`: builds the registry blob from the referenced
  clip set and registers it with `AddBlobAssetWithCustomHash`, produces the whole
  architecture section 5.2 root archetype with its contractual enableable states,
  and seeds authored starting layers with clip ids already resolved to dense
  indices. Uses the probe/store-hit/build/register pattern, so a store hit costs
  no persistent allocation and leaves nothing to dispose.
- `RigTargetAuthoring` + `RigTargetBaker`: the part archetype, rest pose captured
  from the authoring transform, and technique material-property components per
  `TargetKind`, including the material-versus-texture-set validation of section
  4.4.
- `RigBindingBakingSystem`: resolves each part's target id to its dense index and
  records the binding on both ends. The resolve job is scheduled single-threaded
  because it writes into other entities' buffers, which would race in parallel.
- `ActorRestBounds` is now produced, in actor space, by walking each part's full
  transform chain.
- PlayMode baking tests. Run them from the Test Runner's PlayMode tab in the
  Editor; Unity's baking pipeline has no player-side equivalent, so a player test
  build cannot execute them (architecture amendment A25, superseding A17).
- `PlayModeAssemblySmokeTest` asserts that the suite is genuinely running in
  PlayMode — `Application.isPlaying`, plus a yielded frame advancing
  `Time.frameCount`. Both are false in EditMode, so a future platform
  restriction fails loudly instead of moving the whole suite's mode in silence.

### Fixed

- **The PlayMode test suite ran in EditMode and nothing noticed.** Amendment A17
  had set `includePlatforms: ["Editor"]` on the PlayMode test assembly, intending
  to declare honestly that a player build cannot run baking tests. But an
  editor-only assembly is classified by Unity's Test Framework as an *EditMode*
  assembly, so the restriction did not narrow the suite's platforms — it moved
  all 27 tests out of PlayMode entirely. A project-wide PlayMode run discovered
  zero tests and reported `Passed`, which is indistinguishable from success.
  Amendment A25 supersedes A17: `includePlatforms` is `[]`, the suite runs in
  PlayMode again, and the smoke test now asserts the mode rather than the
  assembly's name.

### Changed

- `RigPartBakeLink` and `ActorBakeFailed` are `internal`, not `public`. Both are
  bake-time-only types with no consumer contract, reachable from the tests
  through the package's contracted `InternalsVisibleTo`.
- `RigPartBakeLink` carries the authoring object's hierarchy path as a
  `FixedString128Bytes` instead of a hash of it, and every one of
  `RigBindingBakingSystem`'s diagnostics now names the part: `Rig part
  'Rig/Torso/LeftArm' claims target id 100, which another part …` in place of
  `Rig part entity 41:1 (authoring path hash 2463534242) …`. The job stays
  Burst-pure — a `FixedString` is blittable — and the entity index, which is not
  stable between bakes, is gone from the messages (architecture amendment A21).
  `AuthoringPathHash.Of` remains for `SampleSettings.phase01`, which needs a
  number rather than text.
- A part whose actor bailed out of its own bake no longer restates that failure.
  A missing or invalid clip set produced one actionable error from `ActorBaker`
  and then one unactionable copy per part, burying it.
- `ActorBaker`'s sample phase takes bits 8–31 of the path hash rather than the
  low 24. FNV-1a's last step is a multiply, so its low bits carry the least
  avalanche. No observable behaviour changes: the path walk hashes the leaf
  first, so a distinguishing character is mixed by every remaining node before
  the final multiply, and both derivations were measured to spread sibling names
  identically at 200 container positions. A defensible micro-improvement, not a
  bug fix — an earlier draft of this entry claimed it corrected sibling names
  "landing on adjacent phases", which was never demonstrated and is not true.

- No baked value derives from `Object.GetInstanceID` or `Object.GetEntityId` any
  longer. Both are session-local, so baking either made the same prefab produce
  different bytes every session. Per-object numbers now come from
  `AuthoringPathHash`, keeping bakes reproducible (amendment A18).
- `SampleSettings` carries `[System.Serializable]` so it can be an inspector
  field on `ActorAuthoring` (amendment A20).

### Fixed

- **`TargetRestPose` could go stale under incremental baking.** `RigTargetBaker`
  read `authoring.transform` directly, which does not register a bake dependency,
  so moving a part in the Editor moved its rendered position — transform baking
  tracks its own components — while the rest pose kept the value captured at the
  last full bake. Every animated pose is composed as an offset from that value,
  so the part animated around a stale origin until something unrelated forced a
  rebake. The transform now comes from `GetComponent<Transform>`, matching what
  `ActorBaker` already did.
- **Baking threw on non-ASCII GameObject names.** The diagnostic path builder
  budgeted 110 *characters* against a `FixedString128Bytes` capacity of 125 UTF-8
  *bytes*, then used the throwing `FixedString128Bytes(string)` constructor. A
  hierarchy of roughly 42 CJK characters stayed under the character guard while
  exceeding the byte capacity, so `CheckCopyError` threw out of
  `RigTargetBaker.Bake` and the part lost its rest pose, output pose and
  technique components — a hard bake failure caused purely by naming objects in a
  non-Latin script. The budget is now counted in UTF-8 bytes, truncation steps
  whole characters so a surrogate pair is never split, and the copy goes through
  `CopyFromTruncated`, which cannot throw. Covered by `AuthoringPathTests`.
- **An actor that lost its registry could fail silently.** `RigBindingBakingSystem`
  said nothing whenever a part's actor carried no `ClipRegistry`, which was
  correct only because each of `ActorBaker`'s bail-outs happened to log first —
  a coupling nothing asserted or enforced. `ActorBaker` now writes an
  `ActorBakeFailed` baking tag when it stops, and the binding pass suppresses
  only on that tag; an unexplained missing registry is reported instead of
  passing in silence (amendment A22).
- **Ancestor edits did not retrigger the bake.** Both hierarchy-path walks read
  ancestor names straight off `Transform`, registering no dependency, so renaming
  or reparenting an ancestor left `SampleSettings.phase01` and a part's recorded
  authoring path at their previous values — an incremental bake and a clean bake
  of the same scene produced different bytes. Names now come from
  `IBaker.GetName` and the chain from `IBaker.GetParents`. Sibling reordering
  remains untracked, since Entities exposes no dependency for it; it affects only
  the sampling phase (amendment A18).

### Changed (C3 re-review)

- The unknown-target-id error is now normatively `RigTargetBaker`'s, which can
  name the object, the rig and the id and attach a click-to-select context, and
  which withholds `RigPartBakeLink` so the Bursted pass never sees the part. The
  binding pass keeps the two failures only it can see. Recorded as **amendment
  A22**; the previous split had moved silently, leaving the architecture, three
  doc comments and the code each stating something different. Two guards that
  had become unreachable by construction were deleted.
- `AnimLod` is documented as opt-in and its absence as the conformant baseline
  archetype (**amendment A23**); `ActorRestBounds` and `ClipBlob.offsetBounds`
  are documented as combined at runtime rather than at bake (**amendment A24**),
  resolving a contradiction between architecture sections 4.6 and 5.8.
- `ClipRegistryBuilder.BuildInvocationCount`, a test seam, is now behind
  `#if UNITY_EDITOR` and incremented atomically. The Authoring assembly compiles
  into player builds, so the counter previously shipped and the public `Build`
  mutated it there.
- The baking test harness suppresses `LogAssert` for the duration of a bake — the
  host's own baking systems log into the same window — and now replaces the
  guarantee that removed: every acceptance test is held to zero unexpected
  toolkit errors unless it declares otherwise.
- `Tests/PlayMode/VatMaterialProbe.shader` retargeted from the built-in pipeline
  to URP. It is never rendered, but section 6 makes this package URP-only, and
  the file ships in the tarball unless `Tests/` is excluded — so a consumer
  project imports and variant-compiles a built-in-pipeline shader out of a
  URP-only package. A new packaging conformance test now fails on `CGPROGRAM`,
  `CGINCLUDE` or `UnityCG.cginc` anywhere in the package.

## [0.3.0] - Unreleased

Phase C build step C2: the M1 authoring slice — the authoring ScriptableObjects,
stable identity generation, the validation rule set, and `ClipRegistryBuilder`,
the deterministic ScriptableObject-graph-to-blob bake. Entity baking, systems,
shaders, and editor tooling still do not ship; those land in build steps C3
through C8.

### Added

- The architecture section 3.1 to 3.3 authoring assets: `RigAsset` (with
  `RigTargetDefinition`, `LayerDefinition` and `MirrorPair`), `ClipAsset` (with
  `TransformTrack`, `TransformKey`, `SpriteTrack`, `SpriteKey`, `EventMarker`
  and `VatClipSource`), `ClipSetAsset`, and the generated `VatTextureSetAsset`
  (with `VatClipRange`). Rigs, clips and sets are creatable from the
  **Assets ▸ Create ▸ DOTS Animation Toolkit** menu.
- `StableIdUtility`: the architecture section 3.4 identity generator. Ids are
  folded GUIDs — random, never name-derived — so a rename, a list reorder, or an
  asset move can never change identity, and 0 stays reserved as none/invalid.
  Every identity-bearing asset self-assigns on creation and on deserialization.
- `ClipValidation` plus `ValidationMessage`, `ValidationCode`,
  `ValidationSeverity` and `ValidationStage`: the single authoritative
  implementation of the architecture section 3.5 rule table V01 to V14, shared by
  the inspectors, the clip editor and the bake. Rule V08 (stale VAT source hash)
  is an editor-only rule: detecting it requires recomputing the hash from the
  current sources, which needs the Editor-side VAT baker, so a bake cannot
  evaluate it and does not claim to (architecture amendment A12).
- `ClipRegistryBuilder.Build`: the architecture section 4.2/4.5/4.6 bake. It
  applies the canonical ordering (clips by ascending clip id, targets by
  ascending target id defining the dense index, tracks by dense target index with
  authoring order breaking ties, keys and markers by normalized time), the
  canonical value conversions (degrees to radians, resolved loop mode, blend
  defaults clamped to the clip duration, duplicate clip entries deduplicated),
  the conservative per-clip bounds, and the `xxHash3` content hash that becomes
  the `BlobAssetStore` dedup key. A set carrying validation errors throws
  `ClipValidationException` listing the offending rule codes instead of baking.
- 86 new EditMode tests — 192 in the suite: one fixture per validation rule that asserts the rule fires
  and nothing else does, id generation and stability across rename, reorder,
  duplication and a serialization round trip, canonical ordering and value
  conversion, and determinism fixtures comparing both the content hash and a
  field-by-field signature of the built blob across repeated and shuffled builds.

### Changed

- **Blob layout (schema version 2).** `clipIndexById` is removed: the canonical
  ordering sorts clips by ascending id, so a clip's dense index is its position
  in `sortedClipIds` and the indirection was the identity map in every blob the
  package can emit. `ClipRegistryUtil.TryResolveClip` returns the binary-search
  position directly (architecture amendment A11).
- **`ClipBlob.localBounds` renamed to `offsetBounds`** to name the space it is
  actually computed in. Transform keys are local offsets and rest poses live on
  the prefab, which the authoring assembly cannot read, so the bake's union is
  offset space — not actor space. The entity baker combines it with rest poses
  into the new `ActorRestBounds` component (architecture amendment A13).

### Fixed

- **The content hash did not cover the whole blob.** `sortedTargetIds`,
  `targetBoundsExtents`, all four `vatInfo` fields and `ClipBlob.debugName` were
  absent from the hashed stream that keys the `BlobAssetStore`, so an edit
  confined to them returned a stale blob — rebaking VAT textures to a new
  `textureWidth` with unchanged frame ranges being the concrete case. The stream
  now visits every field, with each array preceded by its element count, and new
  fixtures assert the general property that a blob which differs must hash
  differently (architecture amendment A10).
- Documented `ClipRegistryBuilder`'s hash mechanism as the `xxHash3` streaming
  state it has always used. The architecture's `UnsafeAppendBuffer` formulation
  cannot be implemented in the Authoring assembly, which is not permitted unsafe
  code; the two are byte-for-byte equivalent (architecture amendment A5).
- Added `TryComputeContentHash`, so a baker can probe the `BlobAssetStore` before
  deciding to build instead of allocating a blob it may immediately discard.

## [0.2.0] - Unreleased

Phase C build step C1: the M3 data slice — identity types, the baked blob
schema, the runtime component inventory, and the pure sampling/composition
math. No systems, authoring assets, bakers, shaders, or editor tooling ship in
this step; those land in build steps C2 through C8.

### Added

- Identity types `ClipId` (64-bit stable clip identity) and `TargetId` (32-bit
  rig-target identity) from architecture section 3.4, both reserving 0 as
  "none/invalid" and ordered for binary search.
- The architecture section 4.2 blob schema: `ClipRegistryBlob` with its
  `ClipBlob`, `TransformTrackBlob`, `TransformKeyBlob`, `SpriteTrackBlob`,
  `SpriteKeyBlob`, `EventMarkerBlob` and `VatTextureInfoBlob` payloads. Blobs
  store metadata and keys only — never textures or other Unity objects.
- The architecture section 5.2 runtime components: the actor-root set
  (`ClipRegistry`, `PlaybackLayer`, `AnimationCommand`, `AnimEventOutput`,
  `RigPartRef`, `SampleSettings`, `AnimLod`, `VatTextureBinding` and the
  enableable tags), the per-part set (`RigPartBinding`, `TargetRestPose`,
  `TargetPose`, `VatDriven`), and the world singletons.
- The six `[MaterialProperty]` components carrying animation state into
  DOTS-instanced draws, bound to the architecture section 6.2 shader property
  names (`_ImageIndex`, `_AtlasFrame`, `_VatFrameA`, `_VatFrameB`, `_VatBlend`,
  `_BillboardParams`).
- `ClipSampler`: easing, loop-mode resolution, Once/Loop/PingPong time mapping
  including negative (reverse) time, transform and sprite track sampling, pose
  blending, bottom-up layer composition with Override masking and additive
  stacking, and per-entity phased sample-rate quantization.
- `EventWrapMath.CollectCrossings`: wrap-correct event collection across
  forward, reverse, single-wrap, multi-wrap and ping-pong-reflection cases.
- `ClipRegistryUtil`: binary-search clip-id and target-id resolution through the
  registry's sorted-id / dense-index indirection.
- 98 new EditMode tests — 106 in the suite — covering the sampling and event math
  and asserting the blob and component layouts against the architecture by
  reflection.

### Changed

- Added `Unity.Mathematics.Extensions` to all four non-Editor assembly
  definitions. `Unity.Mathematics.AABB` is defined there, and architecture
  section 5.9's bounds system must write `RenderBounds.Value`, so without the
  reference that system could not compile.

## [0.1.0] - Unreleased

Phase C build step C0: the package skeleton. No runtime, authoring, editor, or
shader features ship in this step; those land in build steps C1 through C8.

### Added

- `package.json` with the architecture section 1.1 identity: package id
  `com.dotsanimationtoolkit`, display name "DOTS Animation Toolkit",
  Unity `6000.5` minimum, and pinned dependencies (Entities 6.5.0,
  Entities Graphics 6.5.0, Burst 1.8.29, Collections 6.5.0, Mathematics 1.4.0,
  URP 17.5.0). The samples list is empty until build step C8.
- The five assembly definitions from architecture section 1.3:
  `DotsAnimationToolkit.Runtime` (unsafe code enabled for blob-building
  helpers), `DotsAnimationToolkit.Authoring`,
  `DotsAnimationToolkit.Editor` (Editor platform only),
  `DotsAnimationToolkit.Tests.EditMode` (Editor platform only), and
  `DotsAnimationToolkit.Tests.PlayMode`.
- `InternalsVisibleTo` grants from the Authoring assembly to the Editor assembly
  and both test assemblies (architecture section 8 M1: internal `stableId`
  fields are read by editor tooling and tests).
- Packaging conformance tests (a) through (e) from architecture section 8 M6 in
  the EditMode test assembly, plus supplementary package-manifest identity,
  dependency-pinning, and unsafe-code-flag checks.
- A PlayMode smoke fixture proving the PlayMode test assembly compiles and
  loads under its contracted name.
- `Documentation~/index.md` describing the toolkit, its current pre-release
  state, installation, and how to run the conformance tests.
- `LICENSE.md` proprietary notice and this changelog.
