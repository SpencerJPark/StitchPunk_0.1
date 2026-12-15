# The Cutouts tab

**Window ▸ DOTS Animation Toolkit ▸ DOTS Animator** — the Cutouts tab, right
after Flipbooks.

Builds a tight mesh around a flipbook's or an image's art, so a part stops
paying for the empty corners of its quad.

---

## Why a tighter mesh

A flipbook part renders on a quad, and every transparent pixel of that quad
still runs the fragment shader. The shipped `ToolkitSpriteUnlitArray` is
opaque plus alpha clip: one texture sample and one discard per empty pixel, in
every pass. Each part is already one instanced draw across the whole crowd, so
a tighter mesh adds no draws and cuts fragment work in proportion to the area
it removes. The asset bar's "41% of quad" readout is that saving.

## The sidebar

Three modes:

- **Cutouts** — the saved cutouts.
- **Flipbooks** — pick one to start a cutout. Picking a flipbook that already
  has a cutout opens it instead of starting a second.
- **Images** — any texture: a single image, or a whole atlas sheet. An image is
  a one-frame source, so the frame stepper and All frames are hidden.

One shape over every layer of an array is **Union** mode, the default: every
layer of an array is the same size, so one outline serves them all. To cut a
slice into several named pieces, switch to **Cuts** (see **Cuts per slice**
below). An image opened from the sidebar is a whole-image cutout (UVs 0–1). To
cut many pieces from one atlas, use the Sheet card (see **Sheets** below);
those pieces each keep their own rect of the sheet and share its one material.

## The canvas

A 2D front view in world units: a 1-unit major grid with a 0.1 minor grid. The
grid is a fixed ruler; the art sits on it at a **Location**, the world position
of its origin. Location is editor-only and is never baked into the mesh.

View: the wheel zooms at the cursor, middle-drag or Alt+drag pans, and **F**
frames the art. The rail toggles show or hide the shape, the origin and the
reference.

**Size** is Pixels / unit, Unity's sprite meaning (default 100). The shape is
stored in the frame's pixel space, so it stays on the art when you rescale.

**All frames** draws every frame's art as a ghost. The footer names any frame
whose art pokes outside the shape, and by how many pixels.

## Object mode

The default. The outline is drawn thin, with no vertex handles and no
wireframe.

- **Move the art:** drag its body. Ctrl snaps to the 0.1 grid.
- **Scale the art:** drag a corner of its frame. The opposite corner stays put.
  This is Pixels / unit, and the mesh scales with the art because it is cut to
  it. Ctrl rounds to a whole number.
- **Move the pivot:** drag the ⊕ origin. Only the pivot moves; the art and the
  grid stay still. The origin can go anywhere, even off the art.

**Zero** (Origin card) puts the origin back on the grid's centre, carrying the
art with it, like zeroing an object's location in Blender.

## Reference image

Any `Texture2D`, drawn under the art with an opacity slider. In Object mode,
drag it to move it where the art is not, and drag its top-right corner (or use
the Position and Size fields) to size it. It keeps its world size when you
change Pixels / unit, so matching the art to the reference is how you size the
art. It is stored on the cutout and never baked into the mesh.

## Editing the shape

The shape starts as the full quad. Turn on **Edit mesh** in the rail (or press
**Tab**) to show the triangle wireframe and a **Vertex | Edge** switch in the
canvas header (keys **1** / **2**).

**Vertex**

- Drag a vertex to move it.
- Double-click the outline to add a vertex.
- Select a vertex and press Delete to remove it. A shape never drops below 3.
- Points snap to whole pixels. Hold Ctrl to snap to the 0.1 grid instead.

**Edge**

- Drag from one vertex to another to draw an edge. The triangles must follow
  it, so it is how you force a seam through a concave shape.
- Click a drawn edge and press Delete to remove it. Outline edges are the shape
  and cannot be removed.
- An edge that leaves the shape, crosses the outline or crosses another drawn
  edge is refused, and the footer says why. An edge that a later vertex move
  invalidates is kept but ignored, with a warning in the footer.
- Adding a vertex renumbers the edges, deleting one drops its edges, and Fit to
  art clears them. The Shape card shows the **Edges** count and **Clear edges**.

Concave shapes are fine; the rest of the shape is ear clipped around your
edges. An outline that crosses itself is not, and it blocks Save with the
reason in the footer.

**Fit to art** traces every frame's alpha, takes the convex hull, grows it by
**Padding** (default 2 px, enough for bilinear and mip bleed) and reduces it to
the **Vertex budget** (default 8). Treat it as a starting point and edit by
hand from there. Hand edits may go concave.

## Origin

The origin is the mesh's (0, 0, 0), so the part rotates about it. Put it on the
joint. Drag the ⊕ in Object mode or type values: **Pivot (px)** is the origin
in the frame's pixels, **Location** is where it sits on the grid, and
**Preset** places the pivot at the centre, bottom centre or a corner. The saved
mesh's (0, 0, 0) is always the origin; Location never reaches it.

## Facing and normals

**Facing** is −Z (toward a default camera, like Unity's built-in Quad) or +Z.
Whether the back face draws is a material setting, not a mesh one.

**Normals** are Flat, or Rounded with a **Roundness** of 0–1. At 1, each
outline normal bends 45° away from the shape's centre so a lit part shades like
a soft form. Every vertex is on the outline, so the middle of the face is
interpolated; there are no interior vertices.

UVs come from position (pixel ÷ frame size). Nothing stretches, and the same
UVs work for every slice of the array.

## Saving

The Output card has a **Name** above a **Folder**. **Save Mesh** writes the
`Mesh` asset to `<Folder>/<Name>.asset` and a `CutoutAsset` beside it as
`<Name>_Cutout.asset`. The default Name is the flipbook's name; the Folder is
remembered per machine. The cutout holds the flipbook, Pixels / unit, outline,
drawn edges, origin, location, facing, normals and reference, so reopening it
restores the session.

Saving again rewrites the same mesh asset and keeps its GUID, so every
`MeshFilter` using it updates. Renaming a saved cutout moves the mesh asset on
the next Save and keeps the GUID, so those MeshFilters keep working.

## Cuts per slice

A cutout over an array (a flipbook, or a bare `Texture2DArray`) has a mode in
the canvas header: **Union | Cuts**. Union is the original: one shape over
every layer. Old cutouts open in Union and behave exactly as before.

A strip of thumbnails under the canvas header picks the slice the canvas shows,
in both modes. A badge shows how many cuts a slice has. A red **!** marks a
slice with a problem.

In Cuts mode each slice holds any number of named cuts, addressed
`slice/cut`, for example `Arm/Hand`. Cuts key by slice **name**, so reordering
the array keeps every cut on its art. If a cut's slice name is gone, the Cuts
card and the footer list it as an error. It is never quietly moved to the first
slice. Such cuts are listed under **Missing slice** in the Cuts card, whatever
slice is shown. Select them, pick a slice in the strip, and press **Move to this
slice**: they keep their outline, pivot and saved mesh, take a unique name on
that slice, and count as drawn (Find islands will not replace them). Renaming
the slice back, or deleting the cut, also clears it.

Slice names come from the flipbook's frame names. A bare array has none, so the
cutout writes `Layer_00`, `Layer_01` and so on, once, and stores them on the
cutout so they stay put.

**Find islands** (the canvas header icon, or the Cuts card: this slice / All
slices) makes one cut per island of art, traced Outline, named `<slice>_1`,
`<slice>_2` and so on in reading order. It uses the sheet batch's alpha
threshold (0.5) and join distance (3 px), drops islands under 16 opaque pixels,
and uses 24 points. Running it again replaces only the cuts it made before on
that slice. Drawn cuts are never replaced.

**Draw** on the canvas:

- **Polygon:** click points. Click the first point, double-click or press
  Enter to close. Backspace removes the last point.
- **Rectangle:** drag a box. It is a 4-point cut.
- **Split:** drag a line across the selected cut to split it in two. A line
  that crosses the shape more than twice is refused.

Escape or right click cancels. Click a cut to select it. A selected cut is
edited like the shape in Union mode: Edit mesh, vertices, edges, and dragging
the origin to set the cut's pivot.

The **Cuts card** lists the slice's cuts.

- Double-click a name to rename it. Names are unique within the slice and
  cannot contain `/`.
- Ctrl or Shift-click two cuts, then **Merge**. Cuts that touch or overlap
  merge into the traced outline of both. Separate pieces merge into one cut with
  several shapes (both eyes as one `Eyes` cut): one name, one mesh with separate
  islands, nothing filled between them, so no empty alpha is meshed. **Split by
  islands** on such a cut gives its shapes back as separate cuts. Point editing
  on the canvas edits the first shape; a re-trace (Vertices, Kind) re-traces
  every shape.
- **Split by islands** makes one cut per separate piece of art inside the cut.
- **Vertices** re-traces the cut from the art inside it.
- **Kind** is Outline or Hull. **Pivot** sets the origin. **Delete** removes
  the cut.
- **Save mesh** and **Save all meshes** write the meshes.

The badges in the asset bar show vertices, triangles and the share of the
quad the shape covers. In Union mode they count the union shape. In Cuts mode
they count the selected cut, or, with none or several selected, the total over
the shown slice's cuts (`5 cuts · 96 verts`). A simple outline of n points
makes n − 2 triangles; inner edges change which triangles, not how many. A cut
with several shapes counts the sum over its shapes.

Save mesh writes the cut's own `Mesh` to
`<Folder>/<Name>_<slice>_<cut>.asset`, using the Output card's Folder and Name.
It rebuilds the asset in place, so its GUID survives. Renaming the cut moves
the mesh and keeps the GUID. It then saves the cutout. Deleting a cut leaves
its mesh asset on disk.

Cuts are what the Assemblies tab picks as parts now: **Add part → Cut**.

## Sheets

For an atlas or character sheet: open the image, then in the **Sheet** card
press **Find pieces**. Every island of opaque pixels is outlined on the canvas.
**Threshold** is the alpha that counts as opaque, **Join** merges islands closer
than that many pixels (a hand drawn apart from its arm), and **Min size** drops
specks. Stills are grey; islands of the same size on a regular row or grid are
suggested as one flipbook and share a colour.

Click an island to select it, Shift-click to add, drag a rubber band for many.
**Group** turns the selected stills into one flipbook (frames in reading order),
**Split** breaks a flipbook back into stills, **Merge** fuses islands into one
piece. **Cut N pieces** writes one `CutoutAsset` and mesh per still and per
flipbook into `<Folder>/<Sheet name>/`. Cutting again re-saves them in place,
so references survive. **Origin** sets every new piece's pivot (bottom centre by
default, for things that stand); **Prefab per still** also writes a prefab
with a MeshFilter and MeshRenderer for each still, ready to place in a scene.

Each piece's outline is traced from its own silhouette (24 points by default):
it follows the shape, concave where the art is, and ignores any neighbour's
art that falls inside its rectangle. If two pieces come out as one, raise
**Threshold** (soft edges touching) or lower **Join**.

Each piece's mesh carries UVs inside its own rect of the sheet, so a whole sheet
is one texture and one material. A flipbook's mesh shows its first cell; its
`SheetFlipbookAsset` lists the cells, and in the Clip Editor an AtlasRect sprite
track accepts it and picks frames by name. All cells of a flipbook are grown to
one size, centred on each island.

Opening a cut piece shows only its own art. A flipbook piece steps through its
cells with the frame stepper.

## Rotation

Atlases pack pieces sideways. **Rotation (°)** in the Origin card turns the
piece about its origin; ⟲90 and ⟳90 step it. In Object mode, drag the ring
around the origin: it snaps to 90°, hold Ctrl for a free angle. The rotation is
baked into the mesh's vertices, so the piece stands the right way up in game
with its transform at identity. The origin stays where you put it; set it again
after rotating if you want it at the new bottom.

## Assemblies (its own tab)

The **Assemblies** tab, right after Cutouts, poses several cutouts together
into one character. Its sidebar has two modes, **Assemblies | Cutouts**: press
**+** in Assemblies mode to start one, then switch to Cutouts and drag pieces
onto the canvas.

- Drag a piece to move it; drag its ring to rotate it (90° snap, Ctrl for free).
- `[` and `]` change draw order; Delete removes the piece.
- Drag a piece's origin dot onto another piece to parent it (forearm under upper
  arm); drop it on empty grid to unparent. Bone lines show the hierarchy.

The inspector lists the pieces with their draw order and parent, and picks the
output:

- **Layered**: a prefab with one node per piece, nested as parented, each with
  a MeshFilter and MeshRenderer, plus a `RigAsset` (Quad for stills,
  FlipbookPlane for sheet flipbooks). Animate it with transform and sprite
  tracks, as in [`cutout-characters.md`](cutout-characters.md). Draw order
  becomes a small step toward the camera.
- **Merged**: the still pieces welded into one skinned mesh with one bone per
  piece, weighted fully, plus a `RigAsset` whose target is a VAT mesh. Animate
  the bones in Unity's Animation window and bake in the VAT Bake tab. Merged
  takes stills only and names any sheet flipbook it refuses; put a blinking head
  in a Layered set.

**Material** is picked, not made: the build assigns it to every renderer.

### Cuts as parts, and posing in 3D

A part can be a cut. In the inspector's **+** menu, the **Cut** submenu lists
every cutout in Cuts mode, grouped cutout, then slice, then cut. Picking one
sets the part's cutout, its cut (`slice/cut`) and its flipbook: the cutout's
flipbook, or one found over its bare array. If there is none, the footer warns
you; make one on the Textures tab.

The **Cut** row under **Shape** switches to another cut, or goes back to the
union outline. If a cut no longer exists, the part shows a problem under the
Cut row and Build stops. It is never quietly drawn as slice 0.

A **2D | 3D** control sits on the canvas, bottom right beside the rail. 2D is
unchanged. 3D shows the same view (the selected facing) in an orbit viewport,
and the inspector adds **Forward**, **Pitch** and **Yaw** fields. **Turn** (roll)
and **Lift** (draw order) stay. The choice is remembered, and the inspector
follows it.

| Gesture | Does |
| --- | --- |
| Left-drag | Orbit |
| Middle-drag | Pan |
| Right-drag, then W A S D / Q E | Fly |
| Alt + right-drag | Dolly |
| Wheel | Zoom |
| F or double-click | Frame the assembly |
| Click a piece | Select it |
| W / E, or the Move / Rotate control | Switch handles |

Move arrows sit on x, y and z (z edits Forward); rotate rings turn about x, y
and z. Moves snap to 0.05 units and turns to 15°; hold Ctrl for free. Every
handle drag is one undo step. Mirrored facings are view-only, with no handles.
A floor grid of 1-unit squares and a 1-unit wire cube beside the assembly show
scale.

**Fuse into shape set...** in the inspector header hands the facing to the
shape set tools. It stays hidden until those tools are installed.

## What this tab does not do

It does not assign the mesh to a rig part; the Materials tab owns part
renderers. It does not subdivide for bending or paint smooth skin weights; a
Merged assembly is rigid, one bone per piece.
