# Shape sets

**Create ▸ DOTS Animation Toolkit ▸ Shape Set** — an asset you fill from the
Assemblies and Cutouts tabs, then bake.

A shape set holds several shapes that share one template mesh and one
material, so the whole set is one draw. This phase builds the set, bakes it,
and previews it. Drawing a set in a scene comes later (see **Not yet here**).

---

## What a shape is

A shape is one of two things:

- **A fused assembly view.** In the Assemblies inspector, press
  **Fuse into shape set…**. Every piece of the view is merged into one mesh.
- **A single cut.** On the Cutouts tab, switch to Cuts mode, select one cut,
  and press **Add to shape set…**. The tool saves the cutout first, because a
  set refers to the saved cutout.

Both open a small popup where you pick the set.

Fusing uses the pose you see in the Assemblies tab. What is posed there is
what is fused. Triangles are ordered by part, so a blend between two shapes
moves each piece toward its own counterpart.

Each corner keeps its position, uv, slice, normal and part id. The part id is
the part's index. A cut has part id 0.

A standalone cut is flat. Its pivot is the cut's pivot, and one unit is the
slice height.

Fuse the same view or cut again and its shape updates in place. The name and
the stable id stay the same.

If a part cannot be built (a missing cut, no sheet), the fuse is refused and
the reason names the part. The part is never dropped quietly.

## One texture array

Every shape in a set draws from the set's one Texture2DArray. The first shape
sets it. A piece on a different array is refused, and the message names the
part.

## Triangle budget

Every shape is padded to the same triangle count, T.

- By default T is the triangle count of the largest shape.
- **Set by hand** pins T yourself. A value below the largest shape refuses the
  bake.

The inspector lists each shape's count against T. The shape that sets T is
marked **Sets T**. Any shape over T is marked too.

## Bake

Bake writes two assets beside the set:

- `<SetName>_TemplateMesh.asset`
- `<SetName>_ShapeTable.asset`

A re-bake rewrites both in place. Their GUIDs and the references to them
survive. The inspector tells you when a bake is stale: it hashes the shapes
and T.

### Padding

A shape with fewer than T triangles is padded with zero-area triangles. All
three corners of a padding triangle sit on the centre of the shape's bounds.
A blend into padding therefore collapses toward the middle of the shape.

### The template mesh

- 3T vertices, none shared. The index list is 0 to 3T−1.
- UV1.x is the corner index.
- The rest positions, normals and uvs are shape 0's. UV2.x is shape 0's slice.
- The bounds are the union of every shape.

### The shape table

An RGBAFloat texture. Linear, point filtered, no mips, uncompressed.

Each corner takes three texels:

| Texel | Holds |
| --- | --- |
| 0 | position xyz, part id |
| 1 | uv xy, slice |
| 2 | normal xyz |

Texel k of corner c in shape s is element `c*3 + k` of row-block `s`:

- column = element % width
- row = s × rowsPerShape + element / width

This is the layout `ToolkitVatTexelUV` expects, with the shape as the frame.

Sizes:

- width = min(1024, next power of two of T×9)
- rowsPerShape = ceil(T×9 / width)
- height = shapes × rowsPerShape

The table asset records `tableWidth`, `tableHeight`, `tableRowsPerShape`,
`tableTexelsPerCorner`, `bakedTriangleBudget` and `bakedShapeCount`. It also
holds `TableTexelParams` = (width, height, rowsPerShape, T×9). That is the
`vatTexelParams` a runtime fetch passes to `ToolkitVatTexelUV`.

## The preview

The inspector shows two shapes, A and B, and a blend slider. Drag to orbit.

The blend runs on the CPU. Positions and normals interpolate. The texture
switches from A to B at halfway. The preview draws with the editor-only
`Hidden/DotsAnimationToolkit/ShapeSetPreview` shader.

## Not yet here

These come in the next phase: the runtime fetch node, shape set shader graphs,
`ShapeSetRendererAuthoring`, and the `_ShapeIndex` component.
