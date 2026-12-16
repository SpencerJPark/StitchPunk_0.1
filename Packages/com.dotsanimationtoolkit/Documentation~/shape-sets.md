# Shape sets

**Create ▸ DOTS Animation Toolkit ▸ Shape Set** — an asset you fill from the
Assemblies and Cutouts tabs, then bake.

A shape set holds several shapes that share one template mesh and one
material, so the whole set is one draw. You build the set, bake it and preview
it here, then draw it with a Shape Set Renderer.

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

## Merging two sets

Two sets on the same array can become one draw. Open the set to keep, and pick
the other one in its **Merge** card. The card shows the vertices before and
after. Red means most of the merged set would be padding, so keep them apart.

**Merge in** copies the shapes, bakes, and points every prefab and clip at the
kept set. Scenes are not changed; the card lists the ones that still name the
old set. Two shapes may not share a name, because clips and code find shapes by
name.

## Triangle budget

Every shape is padded to the same triangle count, T.

- By default T is the triangle count of the largest shape.
- **Set by hand** pins T yourself. A value below the largest shape refuses the
  bake.

The inspector lists each shape's count against T. The shape that sets T is
marked **Sets T**. Any shape over T is marked too.

## Bake

Bake writes three assets beside the set:

- `<SetName>_TemplateMesh.asset`
- `<SetName>_ShapeTable.asset`
- `<SetName>_Material.mat`, made once; later bakes only update its textures

A re-bake rewrites them in place. Their GUIDs and the references to them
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

## Drawing a shape in a scene

1. Bake the set. The first bake also makes `<SetName>_Material.mat`, and every
   bake puts the set's array, its table and the array's read mode on it.
2. Add **DOTS Animation Toolkit ▸ Shape Set Renderer** to an object in a
   subscene.
3. Pick the set, then pick the shape by name.

Objects using one set share one draw, whatever shape each shows. Keep it that
way by changing the set's own material rather than making another. Objects with
moving parts form a second draw beside the ones without, because they carry
extra data.

A missing shape, or a set that was never baked, is an error that names the
object. It never falls back to the first shape.

**Slice offset** adds a number to every slice the object samples. Use it for
another paint of the same shape, such as a rusted variant further down the
array.

### Own colours

Tick **Own colours** to give an object its own colours in place of the
material's. On a distance field array:

| Colour | Layer |
| --- | --- |
| Base | red, the main fill |
| Second layer | green |
| Third layer | blue |

The black outline stays black. The alpha of the second and third colours is
their strength, so 0 hides that layer. On plain art, Base multiplies the art
and the other two do nothing.

Use own colours on every object of a set, or on none. Objects with them and
objects without them are two draws.

From code, write `ShapeBaseColourProperty`, `ShapeSecondColourProperty` and
`ShapeThirdColourProperty`. The values are linear.

### Unlit or Lit

The material starts on `ToolkitShapeSetUnlit`. Switch its shader to
`ToolkitShapeSetLit` for a set that should take light and shadow. Both draw
both faces, and both cast the shadow of the shape they show.

## Changing shape from code

| Component | Shader property | Does |
| --- | --- | --- |
| `ShapeIndexProperty` | `_ShapeIndex` | the shape drawn |
| `ShapeBlendTargetProperty` | `_ShapeIndexB` | the shape a blend moves toward |
| `ShapeBlendProperty` | `_ShapeBlend` | 0 = the shape, 1 = the target |

They are plain data. Any system may write them.

Look the index up by name, once, and keep it:

```csharp
ref ShapeSetLookupBlob lookup = ref shapeSetLookup.Value.Value;
if (ShapeSetLookupApi.TryFindShape(ref lookup, "Forge Lv2", out int shapeIndex))
{
    shapeIndexProperty.Value = shapeIndex;
}
```

To blend: set the target, move the blend from 0 to 1, then write the target
into `ShapeIndexProperty` and put the blend back to 0. Positions and normals
move smoothly. The texture switches halfway. A blend of 0 skips the second
read, so a still object pays nothing for it.

## Changing shape from a clip

A **Shape** track keys which shape a part draws, the way a Flipbook track keys
frames.

1. In the actor's prefab, put a Shape Set Renderer on the object and make that
   object a part of the rig.
2. On the Clips tab, select the part and press **Add Component ▸ Shape**. The
   track finds the part's shape set by itself.
3. Move the playhead and pick a shape. That adds a key there.

A shape holds until the next key, then snaps to it. Tick **Morph To Next** on a
key to blend across the gap instead. A morph moves triangle 1 to triangle 1, so
it is clean between two poses of one assembly. Between two cuts traced
separately it tears halfway.

- Keys store names. A clip plays on any part whose set has the same names. A
  name the set does not have changes nothing, and the clip warns about it (V43).
- A part no playing clip drives keeps the shape it has. A door stays open after
  its clip ends, and your own code can still set the shape.
- In a crossfade the shape switches halfway, as frames do.
- A Flipbook track on the same part drives its slice offset, if the rig part's
  kind is Flipbook Plane.

## Moving parts

A fused part can still move on its own: an arm on its shoulder, a door on its
hinge.

1. Give the object a child transform where the part should pivot.
2. Under **Moving parts**, press **Add part**, pick the part, and assign the
   child.
3. Move the child with anything: a clip, physics, a system. The part follows,
   measured from where the child stood when baked.

**Part reach** grows the object's bounds. If it is too small, the object
vanishes at the edge of the screen while a part is still in view.

- An object with moving parts holds one row of the shared pose texture, the
  same rows ragdolls use. When they run out, the parts stay at rest.
- Only the first 64 parts of a shape can move.
- If two shapes of a set share a part name, it must be the same part number in
  both. The inspector says so when it is not.

## Swapping one part's drawing

Either add **Rig Slot Tracks** beside the renderer, so clips drive it, or tick
**Part frames from code** and write `SlotFramesAProperty` to
`SlotFramesDProperty`. Each holds four parts, 16 in all, by part number.

The value is an offset added to that part's slice. 0 changes nothing. Unlike a
merge group, a negative number does not hide the part.

## Your own shader

Use the **Shape Set Fetch** node in the vertex stage, fed by UV1. Carry its uv
and slice to the fragment stage in custom interpolators, and round the slice
there. **Slice Read Mode** turns the sample into colour and alpha for plain
colour and distance field arrays alike.
